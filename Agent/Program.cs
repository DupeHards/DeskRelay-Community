#nullable enable
using System.ServiceProcess;
using System.Text.Json;

namespace DeskRelay.Agent;

sealed class InventoryService : ServiceBase
{
    readonly CancellationTokenSource stop=new();
    Task? work;
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"DeskRelayAgent");
    public InventoryService(){ServiceName="DeskRelayAgent";CanShutdown=true;AutoLog=false;}
    protected override void OnStart(string[] args){work=Task.Run(()=>Loop(Root,Policy.Load,stop.Token));}
    protected override void OnShutdown()=>OnStop();
    protected override void OnStop(){
        stop.Cancel();
        try{work?.Wait(TimeSpan.FromSeconds(15));}catch(AggregateException e) when(e.InnerException is OperationCanceledException){}
    }
    internal static async Task Loop(string root,Func<Policy> load,CancellationToken cancel,bool once=false){
        var relay=new Relay(root);
        DateTime captured=DateTime.MinValue,retry=DateTime.MinValue;
        int failures=0,dropped=0;
        string? scope=null;
        while(!cancel.IsCancellationRequested){
            string state="Disabled";
            try{
                if(!Directory.Exists(root) || File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))throw new IOException();
                var p=load().Validate();
                if(p.Enabled){
                    if(scope!=Relay.Scope(p)){scope=Relay.Scope(p);captured=DateTime.MinValue;retry=DateTime.MinValue;}
                    dropped+=relay.Trim(p);
                    if(DateTime.UtcNow-captured>=TimeSpan.FromMinutes(p.Minutes)){
                        var snapshot=Snapshot.Capture(relay.Identity(),p);
                        dropped+=relay.Enqueue(p,snapshot);
                        captured=snapshot.Machine.CapturedUtc;
                    }
                    state=p.Endpoint==""?"LocalOnly":"Ready";
                    if(p.Endpoint!="" && relay.Pending().Length>0){
                        state="RetryPending";
                        if(DateTime.UtcNow>=retry){
                            using var transport=new Transport(p);
                            await relay.Drain(p,transport.Send,cancel);
                            failures=0;state="Acknowledged";
                        }
                    }
                }
            }catch(OperationCanceledException) when(cancel.IsCancellationRequested){break;}
            catch(Exception e){
                state=e.GetType().Name;
                retry=DateTime.UtcNow.AddMinutes(Math.Min(60,1<<Math.Min(failures++,6)));
            }
            try{
                if(Directory.Exists(root)&&!File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
                    relay.Write("status.json",JsonSerializer.SerializeToUtf8Bytes(new{
                        State=state,CheckedUtc=DateTime.UtcNow,LastCaptureUtc=captured==DateTime.MinValue?(DateTime?)null:captured,
                        Pending=relay.Pending().Length,DiscardedSinceStart=dropped}));
            }catch(IOException){}catch(UnauthorizedAccessException){}
            if(once)return;
            await Task.Delay(TimeSpan.FromMinutes(1),cancel);
        }
    }
    static async Task<int> Main(string[] args){
        try{
            if(args is ["--self-test"]){await Checks.Run();return 0;}
            if(args is ["--check"]){
                var p=Policy.Load();
                if(p.Endpoint!=""){using var transport=new Transport(p);}
                Console.WriteLine($"Valid / Valide. Enabled={p.Enabled}, interval={p.Minutes}, capacity={p.Capacity}, HTTPS={p.Endpoint!=""}");
                return 0;
            }
            if(args is ["--status"]){Console.WriteLine(File.ReadAllText(Path.Combine(Root,"status.json")));return 0;}
            if(args.Length!=0 || Environment.UserInteractive){Console.WriteLine("DeskRelay Agent 0.6.0 | --check | --status | --self-test");return 2;}
            ServiceBase.Run(new InventoryService());
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}
    }
}
