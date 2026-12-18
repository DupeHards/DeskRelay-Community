#nullable enable
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskRelay.Agent;

record Policy(int Minutes=360,int Capacity=48,bool Software=false,string Site="",string Group="",
              string Endpoint="",string Thumbprint="",bool Enabled=true)
{
    public const string Path=@"SOFTWARE\Policies\DeskRelay\Agent";
    public static Policy Load(){
        using var key=Registry.LocalMachine.OpenSubKey(Path);
        string Read(string name,string fallback="") => key?.GetValue(name,fallback,RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString()?.Trim()??fallback;
        int Number(string name,int value) => int.Parse(Read(name,value.ToString()));
        bool Flag(string name,bool value)=> Number(name,value?1:0) switch {0=>false,1=>true,_=>throw new FormatException(name)};
        return new Policy(Number("IntervalMinutes",360),Number("MaxSnapshots",48),Flag("IncludeSoftware",false),
            Read("Site"),Read("Group"),Read("Endpoint"),Read("Thumbprint").Replace(" ","").ToUpperInvariant(),Flag("Enabled",true)).Validate();
    }
    public Policy Validate(){
        if(Minutes is <5 or >10080 || Capacity is <1 or >168 || Site.Length>80 || Group.Length>80)
            throw new FormatException("Invalid interval, queue or scope");
        if(Endpoint!="" && (!Uri.TryCreate(Endpoint,UriKind.Absolute,out var uri) || uri.Scheme!="https" ||
            uri.UserInfo!="" || uri.Fragment!="" || uri.Query!="" || Thumbprint.Length!=40 || !Thumbprint.All(Uri.IsHexDigit)))
            throw new FormatException("HTTPS endpoint and machine certificate required");
        return this;
    }
}

record Snapshot(Guid Id,Guid DeviceId,AuditMachine Machine)
{
    public int Schema=>1;
    public string AgentVersion=>"0.6.0";
    public static readonly JsonSerializerOptions Json=new(){IncludeFields=true,DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull};
    public static Snapshot Capture(Guid device,Policy p){
        var h=new NetworkScanDevice{Name=Environment.MachineName,OS=RuntimeInformation.OSDescription};
        var m=new AuditMachine{Key=device.ToString("D"),Name=h.Name,Site=p.Site,Group=p.Group,Hardware=h,CapturedUtc=DateTime.UtcNow};
        void Read(string part,Action action){
            try{action();}catch(Exception e){m.Issues.Add(part+": "+e.GetType().Name);}
        }
        Read("CPU",()=>h.CPU=Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString",null)?.ToString()??"");
        Read("Model",()=>h.Model=Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS","SystemProductName",null)?.ToString()??"");
        Read("RAM",()=>{if(!GetPhysicallyInstalledSystemMemory(out var kb))throw new IOException();h.RAM=(kb/1024)+" MiB";});
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed))
            Read(drive.Name,()=>h.Disk+=$"{drive.Name} {drive.TotalFreeSpace}/{drive.TotalSize} B free\n");
        if(p.Software){
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
                Read("Software "+view,()=>{
                    using var hive=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view);
                    using var root=hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if(root==null)return;
                    foreach(var sub in root.GetSubKeyNames()){
                        using var item=root.OpenSubKey(sub);
                        var name=item?.GetValue("DisplayName") as string;
                        if(string.IsNullOrWhiteSpace(name))continue;
                        var version=item?.GetValue("DisplayVersion") as string??"";
                        if(!seen.Add(name+"\n"+version))continue;
                        if(m.Software.Count>=2000){m.Issues.Add("Software limit");break;}
                        m.Software.Add([name[..Math.Min(256,name.Length)],version[..Math.Min(80,version.Length)]]);
                    }
                });
        }
        List<string[]>? queues=null;
        Read("Printers",()=>{
            using var printers=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Print\Printers");
            if(printers==null)throw new IOException();
            queues=[];
            foreach(string name in printers.GetSubKeyNames()){
                if(queues.Count>=512){m.Issues.Add("Printers limit");break;}
                using var queue=printers.OpenSubKey(name);
                if(queue==null){m.Issues.Add("Printer unavailable");continue;}
                string Field(string key){
                    var text=queue.GetValue(key) as string??"";
                    return text[..Math.Min(256,text.Length)];
                }
                queues.Add([name,Field("Printer Driver"),Field("Port")]);
            }
        });
        return new Snapshot(Guid.NewGuid(),device,m){SoftwareIncluded=p.Software,Printers=queues};
    }
    public List<string[]>? Printers {get;init;}
    public bool SoftwareIncluded {get;init;}
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalKb);
}
