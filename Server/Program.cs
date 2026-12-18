using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.ServiceProcess;
using System.Text;

namespace DeskRelay.Server;

sealed class Service(WebApplication app):ServiceBase
{
    protected override void OnStart(string[] args)=>app.StartAsync().GetAwaiter().GetResult();
    protected override void OnStop()=>app.StopAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
}

class Program
{
    public static async Task<int> Main(string[] args){
        try{
            if(args is ["--self-test"]){await Checks.Run(true);return 0;}
            if(args is ["--test-storage"]){await Checks.Run(false);return 0;}
            if(args.Length<2){
                Console.WriteLine("""
                    DeskRelay Server 0.6.0 | Windows x64
                    admin DIR USER | web DIR SERVER_THUMBPRINT IP PORT
                    init DIR | list DIR | latest DIR DEVICE_ID
                    register DIR DEVICE_ID CLIENT.cer | revoke DIR DEVICE_ID
                    backup DIR NEW_FILE | restore EMPTY_DIR BACKUP
                    run DIR SERVER_THUMBPRINT IP PORT | service DIR SERVER_THUMBPRINT IP PORT
                    --test-storage | --self-test
                    """);
                return 2;
            }
            string root=Path.GetFullPath(args[1]);
            if(args is ["restore",_,var backup]){Store.Restore(backup,root);Console.WriteLine("Restored. Register all devices again.");return 0;}
            var db=new Store(root,args is ["init",_]);
            switch(args){
                case ["init",_]:Console.WriteLine("OK "+root);break;
                case ["list",_]:Console.WriteLine(db.List());break;
                case ["latest",_,var id]:Console.WriteLine(Encoding.UTF8.GetString(db.Latest(Guid.Parse(id))));break;
                case ["backup",_,var path]:db.Backup(path);Console.WriteLine("OK");break;
                case ["revoke",_,var device]:db.Change(Guid.Parse(device),null);Console.WriteLine("Revoked");break;
                case ["register",_,var name,var file]:
                    using(var cert=X509CertificateLoader.LoadCertificateFromFile(file)){
                        if(!Receiver.Suitable(cert))throw new ArgumentException("Valid TLS client certificate required");
                        var fingerprint=Receiver.Fingerprint(cert);
                        db.Change(Guid.Parse(name),fingerprint);
                        Console.WriteLine("Registered SHA256 "+fingerprint);
                    }
                    break;
                case ["admin",_,var username]:
                    if(Console.IsInputRedirected)throw new InvalidOperationException("Use an interactive console");
                    string ReadSecret(){
                        var s=new StringBuilder();Console.Write("Password (14-128): ");
                        while(true){
                            var k=Console.ReadKey(true);
                            if(k.Key==ConsoleKey.Enter){Console.WriteLine();return s.ToString();}
                            if(k.Key==ConsoleKey.Backspace && s.Length>0)s.Length--;
                            else if(!char.IsControl(k.KeyChar) && s.Length<129)s.Append(k.KeyChar);
                        }
                    }
                    var password=ReadSecret();
                    if(password!=ReadSecret())throw new ArgumentException("Passwords differ");
                    db.EditUser(null,new(username,"admin",true,password));
                    Console.WriteLine("OK");break;
                case ["run" or "service" or "web" or "web-service",_,var thumb,var ip,var port]:
                    using(var store=new X509Store(StoreName.My,StoreLocation.LocalMachine)){
                        store.Open(OpenFlags.ReadOnly);
                        using var cert=store.Certificates.Find(X509FindType.FindByThumbprint,thumb,true).OfType<X509Certificate2>()
                            .FirstOrDefault(c=>c.HasPrivateKey)??throw new InvalidOperationException("Server certificate missing");
                        if(!int.TryParse(port,out int number)||number is <1 or >65535)throw new ArgumentException("Port");
                        bool web=args[0].StartsWith("web");
                        await using var app=web?Portal.Build(db,IPAddress.Parse(ip),number,cert):Receiver.Build(db,IPAddress.Parse(ip),number,cert);
                        if(args[0].EndsWith("service")){
                            using var service=new Service(app){ServiceName=web?"DeskRelayWeb":"DeskRelayServer",AutoLog=false};
                            ServiceBase.Run(service);
                        }else{
                            Console.WriteLine(web?$"DeskRelay Web | {ip} | {number}":$"DeskRelay Server | {ip} | {number} | /v1/inventory");
                            await app.RunAsync();
                        }
                    }
                    break;
                default:throw new ArgumentException("Unexpected arguments");
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(args is ["--self-test"]?e.ToString():e.GetBaseException().Message);return 1;}
    }
}
