using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Diagnostics;
using System.Management;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Globalization;
using System.Runtime.InteropServices;

public class NetworkScanDevice {
    public string Name="",IP="",CPU="",RAM="",Memory="",Disk="",Serial="",MAC="",Model="",OS="",Domain="",BIOS="",Adapters="",State="",Detail="";
    public string SystemRole="";
    public bool Detected,Hardware,AccessDenied;
    public string[] Cells(){return new[]{Name,IP,State,CPU,RAM,Serial,MAC,Model,Memory,Disk,OS,Domain,BIOS,Adapters,Detail};}
    public string Report(){return String.Join("\r\n",Cells().Select((value,i)=>NetworkScanEngine.Headers[i]+" : "+(String.IsNullOrWhiteSpace(value)?"Non disponible":value)));}
}
public static class NetworkScanEngine {
    public static readonly string[] Headers={"Nom","IP","État","Processeur","RAM totale","N° de série","MAC (IP cible)","Fabricant / modèle","Détail RAM","Stockage","Système","Domaine / groupe","BIOS","Interfaces réseau","Détails / limites"};
    public static uint Number(string value){var ip=IPv4(value);var b=ip.GetAddressBytes();return ((uint)b[0]<<24)|((uint)b[1]<<16)|((uint)b[2]<<8)|b[3];}
    public static IPAddress IPv4(string input){var parts=(input??"").Trim().Split('.');byte n;if(parts.Length!=4||parts.Any(p=>p.Length==0||p.Length>3||p.Any(c=>c<'0'||c>'9')||!Byte.TryParse(p,out n)))throw new ArgumentException("Adresse IPv4 attendue (ex. 192.0.2.1).");return IPAddress.Parse(String.Join(".",parts.Select(p=>Byte.Parse(p).ToString())));}
    public static List<string> ParseRange(string input){
        var parts=(input??"").Trim().Split('-');if(parts.Length<1||parts.Length>2)throw new ArgumentException("Format : 192.0.2.1-254 ou 192.0.2.1-192.0.2.254.");
        var start=IPv4(parts[0]);string last=parts.Length==1?parts[0]:parts[1].Trim();byte octet;if(parts.Length==2&&Byte.TryParse(last,out octet)&&last.All(Char.IsDigit)){var b=start.GetAddressBytes();last=b[0]+"."+b[1]+"."+b[2]+"."+octet;}
        uint a=Number(start.ToString()),z=Number(last);if(z<a||(ulong)z-a+1>4096)throw new ArgumentException("Choisissez une plage croissante de 4 096 adresses maximum.");
        var result=new List<string>();for(ulong i=a;i<=z;i++){if((i>>24)==0||(i>>24)>=224)throw new ArgumentException("Les adresses non spécifiées, multicast et de diffusion ne sont pas des cibles d'inventaire.");result.Add(String.Format("{0}.{1}.{2}.{3}",(i>>24)&255,(i>>16)&255,(i>>8)&255,i&255));}return result;
    }
    static void Observe(Task t){t.ContinueWith(done=>{var ignored=done.Exception;},TaskContinuationOptions.OnlyOnFaulted);}
    static async Task<bool> Port(string ip,int port,CancellationToken token){token.ThrowIfCancellationRequested();using(var client=new TcpClient()){try{var connect=client.ConnectAsync(ip,port);Observe(connect);if(await Task.WhenAny(connect,Task.Delay(750,token))!=connect){token.ThrowIfCancellationRequested();return false;}await connect;return true;}catch(SocketException){return false;}catch(ObjectDisposedException){token.ThrowIfCancellationRequested();return false;}}}
    static async Task<bool> PingHost(string ip,CancellationToken token){token.ThrowIfCancellationRequested();using(var ping=new Ping()){try{var reply=await ping.SendPingAsync(ip,750);token.ThrowIfCancellationRequested();return reply.Status==IPStatus.Success;}catch(PingException){return false;}}}
    public static bool IsLocal(string ip){return IPAddress.IsLoopback(IPv4(ip))||NetworkInterface.GetAllNetworkInterfaces().SelectMany(n=>n.GetIPProperties().UnicastAddresses).Any(a=>a.Address.ToString()==ip);}
    [DllImport("iphlpapi.dll",ExactSpelling=true)]static extern int SendARP(uint destination,uint source,byte[] mac,ref int length);
    public static bool SameSubnet(IPAddress a,IPAddress b,IPAddress mask){var x=a.GetAddressBytes();var y=b.GetAddressBytes();var m=mask.GetAddressBytes();return x.Length==4&&y.Length==4&&m.Length==4&&Enumerable.Range(0,4).All(i=>(x[i]&m[i])==(y[i]&m[i]));}
    static string LocalMac(string ip){
        try{var target=IPv4(ip);foreach(var card in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback))foreach(var address in card.GetIPProperties().UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork)){
            if(address.Address.ToString()==ip)return FormatMac(card.GetPhysicalAddress().GetAddressBytes());
            if(address.IPv4Mask==null||!SameSubnet(address.Address,target,address.IPv4Mask))continue;byte[] mac=new byte[8];int len=mac.Length;if(SendARP(BitConverter.ToUInt32(target.GetAddressBytes(),0),BitConverter.ToUInt32(address.Address.GetAddressBytes(),0),mac,ref len)==0&&len==6&&mac.Take(6).Any(b=>b!=0))return FormatMac(mac.Take(6).ToArray());
        }}catch(Exception ex){if(!(ex is NetworkInformationException||ex is SocketException))throw;}return "";
    }
    static string FormatMac(byte[] bytes){return String.Join(":",bytes.Select(b=>b.ToString("X2")));}
    internal static async Task<NetworkScanDevice> DiscoverPrinter(string ip,bool identify,CancellationToken token){
        if(!await Port(ip,9100,token))return null;
        if(identify){
            try{
                var result=await Snmp(ip,"public",token);
                if(result.Detected){result.State="TCP 9100 + SNMP";return result;}
            }catch(OperationCanceledException){throw;}catch(Exception){/* A malformed SNMP response must not hide an open print port. */}
        }
        return new NetworkScanDevice{IP=ip,Name=await Name(ip,token),Detected=true,State="TCP 9100 : modèle à confirmer"};
    }
    static async Task<string> Name(string ip,CancellationToken token){try{var task=Dns.GetHostEntryAsync(ip);Observe(task);if(await Task.WhenAny(task,Task.Delay(1500,token))!=task){token.ThrowIfCancellationRequested();return "";}return (await task).HostName;}catch(SocketException){return "";}}
    public static async Task<NetworkScanDevice> Scan(string ip,bool hardware,bool snmp,string community,CancellationToken token){
        IPv4(ip);var row=new NetworkScanDevice{IP=ip,State="Sans réponse",Detail="Aucune réponse ICMP ni connexion TCP sur 135, 445, 80, 443, 9100, 104, 22, 3389, 5985 ou 5986. Un filtrage peut masquer un équipement allumé."};
        var ping=PingHost(ip,token);int[] ports={135,445,80,443,9100,104,22,3389,5985,5986};var tasks=ports.Select(p=>Port(ip,p,token)).ToArray();var portResults=await Task.WhenAll(tasks);bool icmp=await ping;token.ThrowIfCancellationRequested();bool local=IsLocal(ip);
        row.MAC=await Task.Run(()=>LocalMac(ip));token.ThrowIfCancellationRequested();
        if(!local&&!icmp&&!portResults.Any(p=>p)&&row.MAC.Length==0&&!snmp)return row;
        var evidence=new List<string>();if(local)evidence.Add("Poste local");if(icmp)evidence.Add("ICMP : réponse");for(int i=0;i<ports.Length;i++)if(portResults[i])evidence.Add("TCP "+ports[i]+" ouvert");
        row.Detected=local||icmp||portResults.Any(p=>p)||row.MAC.Length>0;row.Detail="";if(row.MAC.Length>0&&!local&&!icmp&&!portResults.Any(p=>p))evidence.Add("Réponse ARP seule : présence de la cible à confirmer (proxy ARP possible)");
        if(snmp){var info=await Snmp(ip,community,token);if(info.Detected){row.Detected=true;row.Name=info.Name;row.Model=info.Model;row.Serial=info.Serial;evidence.Add(info.Detail);}}
        if(!row.Detected)return new NetworkScanDevice{IP=ip,State="Sans réponse",Detail="Aucune réponse aux vérifications ICMP / TCP / SNMP sélectionnées. Cela ne prouve pas que l'équipement est éteint."};
        if(String.IsNullOrWhiteSpace(row.Name)){row.Name=await Name(ip,token);if(row.Name.Length>0)evidence.Add("Nom issu du DNS inverse");}
        if(row.MAC.Length>0)evidence.Add("MAC locale / ARP du même sous-réseau (peut refléter un proxy ARP)");
        if(hardware&&(local||portResults[0])){var inventory=await ProbeProcess(ip,token);row.Hardware=inventory.Hardware;foreach(var field in typeof(NetworkScanDevice).GetFields().Where(f=>f.FieldType==typeof(string)&&f.Name!="IP"&&f.Name!="State"&&f.Name!="Detail")){var value=(string)field.GetValue(inventory);if(!String.IsNullOrWhiteSpace(value))field.SetValue(row,value);}evidence.Add(inventory.Detail);row.State=inventory.State;}
        else{row.State="Détecté — inventaire indisponible";evidence.Add(hardware?"WMI non interrogé : port RPC 135 non accessible. Les détails matériels nécessitent WMI et les droits Windows appropriés.":"Inventaire matériel désactivé.");}
        if(row.Hardware&&row.State=="Inventorié")evidence.Add("Inventaire WMI en lecture seule");
        if(row.MAC.Length==0)evidence.Add("MAC non disponible : WMI inaccessible ou cible hors du sous-réseau local.");row.Detail=String.Join(" | ",evidence.Where(t=>!String.IsNullOrWhiteSpace(t)));return row;
    }
    static async Task<NetworkScanDevice> Snmp(string ip,string community,CancellationToken token){return await Task.Run(()=>{var row=new NetworkScanDevice{IP=ip};try{using(var client=new PrinterSnmp(ip,community)){token.ThrowIfCancellationRequested();var description=client.Query("1.3.6.1.2.1.1.1.0");if(description==null||description.Tag!=4)return row;row.Detected=true;row.Model=description.Text;row.Detail="Identification SNMP v2c reçue (modèle = description système déclarée)";token.ThrowIfCancellationRequested();var name=client.Query("1.3.6.1.2.1.1.5.0");if(name!=null&&name.Tag==4)row.Name=name.Text;token.ThrowIfCancellationRequested();var serial=client.Walk("1.3.6.1.2.1.43.5.1.1.17",2);row.Serial=String.Join(" ; ",serial.Where(v=>v.Tag==4).Select(v=>v.Text));}}catch(OperationCanceledException){throw;}catch(Exception ex){if(!(ex is SocketException||ex is IOException||ex is ArgumentException))throw;}return row;},token);}
    public static async Task<NetworkScanDevice> ProbeProcess(string ip,CancellationToken token){
        var row=new NetworkScanDevice{IP=ip,State="Inventaire indisponible"};var start=new ProcessStartInfo(typeof(MainForm).Assembly.Location,"--network-scan-probe "+IPv4(ip)){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        using(var process=new Process{StartInfo=start}){bool started=false,timedOut=false;try{token.ThrowIfCancellationRequested();process.Start();started=true;process.StandardInput.Close();var output=process.StandardOutput.ReadToEndAsync();var errors=process.StandardError.ReadToEndAsync();var clock=Stopwatch.StartNew();while(!process.HasExited){if(token.IsCancellationRequested||clock.ElapsedMilliseconds>=25000){timedOut=!token.IsCancellationRequested;process.Kill();break;}await Task.Delay(60);}
            // Only our own read-only worker is stopped; wait a bounded interval for pipe closure.
            if(!process.WaitForExit(2500))throw new IOException("Le processus d'inventaire ne s'est pas arrêté.");token.ThrowIfCancellationRequested();string text=await output;await errors;var serializer=new JavaScriptSerializer{MaxJsonLength=1024*1024};foreach(string line in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){try{var current=serializer.Deserialize<NetworkScanDevice>(line);if(current!=null&&current.IP==ip)row=current;}catch(ArgumentException){}catch(InvalidOperationException){}}
            if(timedOut){row.State=row.Hardware?"Inventaire partiel":"Inventaire indisponible";row.Detail+=" | Délai WMI de 25 s atteint ; dernières informations reçues conservées.";}else if(process.ExitCode!=0||String.IsNullOrWhiteSpace(row.Detail)&&!row.Hardware)row.Detail+=" | WMI n'a pas fourni d'inventaire. Vérifiez les droits, le pare-feu et le service distant.";
        }catch(OperationCanceledException){throw;}catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException||ex is System.ComponentModel.Win32Exception))throw;row.Detail="Inventaire impossible : "+ex.Message;}finally{if(started)try{if(!process.HasExited){process.Kill();process.WaitForExit(2500);}}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}}return row;
    }
    static string Value(ManagementBaseObject row,string key){try{return Convert.ToString(row[key],CultureInfo.InvariantCulture).Trim();}catch(ManagementException){return "";}}
    static ulong Num(ManagementBaseObject row,string key){ulong number;return UInt64.TryParse(Value(row,key),out number)?number:0;}
    static string Size(ulong bytes){return bytes==0?"":(bytes/1073741824.0).ToString("0.##",CultureInfo.GetCultureInfo("fr-FR"))+" Gio";}
    static void Read(ManagementScope scope,string title,string query,Action<List<ManagementObject>> fill,List<string> errors,NetworkScanDevice device,Action<NetworkScanDevice> publish){
        var rows=new List<ManagementObject>();try{using(var search=new ManagementObjectSearcher(scope,new ObjectQuery(query),new EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),ReturnImmediately=false}))using(var values=search.Get())foreach(ManagementObject value in values)rows.Add(value);if(rows.Count==0)errors.Add(title+" : information non fournie");else{fill(rows);device.Hardware=true;}}
        catch(Exception ex){if(!(ex is ManagementException||ex is UnauthorizedAccessException||ex is COMException||ex is TimeoutException))throw;if(ex is UnauthorizedAccessException||(ex is ManagementException&&((ManagementException)ex).ErrorCode==ManagementStatus.AccessDenied)||(ex is COMException&&((COMException)ex).ErrorCode==unchecked((int)0x80070005)))device.AccessDenied=true;errors.Add(title+" : "+ex.Message);}finally{foreach(var row in rows)row.Dispose();}device.Detail=String.Join(" | ",errors);device.State=device.AccessDenied&&!device.Hardware?"Accès WMI refusé":errors.Count==0?"Inventorié":"Inventaire partiel";publish(device);
    }
    public static NetworkScanDevice Probe(string ip,Action<NetworkScanDevice> publish){
        IPv4(ip);var device=new NetworkScanDevice{IP=ip,State="Inventaire indisponible"};var errors=new List<string>();
        try{bool local=IsLocal(ip);var options=new ConnectionOptions{Impersonation=ImpersonationLevel.Impersonate,Authentication=AuthenticationLevel.PacketPrivacy,EnablePrivileges=true,Timeout=TimeSpan.FromSeconds(4)};var scope=new ManagementScope(local?@"\\.\root\cimv2":@"\\"+ip+@"\root\cimv2",options);scope.Connect();
            Read(scope,"Identification","SELECT Name,Manufacturer,Model,TotalPhysicalMemory,Domain FROM Win32_ComputerSystem",rows=>{var x=rows[0];device.Name=Value(x,"Name");device.Model=(Value(x,"Manufacturer")+" "+Value(x,"Model")).Trim();device.RAM=Size(Num(x,"TotalPhysicalMemory"));device.Domain=Value(x,"Domain");},errors,device,publish);
            Read(scope,"Processeur","SELECT Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed FROM Win32_Processor",rows=>device.CPU=String.Join(" ; ",rows.Select(x=>Value(x,"Name")+" / "+Value(x,"NumberOfCores")+" cœurs / "+Value(x,"NumberOfLogicalProcessors")+" logiques / "+Value(x,"MaxClockSpeed")+" MHz")),errors,device,publish);
            Read(scope,"RAM","SELECT DeviceLocator,Capacity,Manufacturer,PartNumber,SerialNumber,Speed,ConfiguredClockSpeed,SMBIOSMemoryType FROM Win32_PhysicalMemory",rows=>device.Memory=String.Join(" ; ",rows.Select(x=>{ulong type=Num(x,"SMBIOSMemoryType");string kind=type==26?"DDR4":type==34?"DDR5":type==24?"DDR3":type==30?"LPDDR4":type==35?"LPDDR5":"type "+type;return Value(x,"DeviceLocator")+" : "+Size(Num(x,"Capacity"))+" "+kind+" / "+Value(x,"Manufacturer")+" "+Value(x,"PartNumber")+" / SN "+Value(x,"SerialNumber")+" / vitesse déclarée "+(Num(x,"ConfiguredClockSpeed")==0?Value(x,"Speed"):Value(x,"ConfiguredClockSpeed"));})),errors,device,publish);
            Read(scope,"BIOS / SN","SELECT SerialNumber,SMBIOSBIOSVersion FROM Win32_BIOS",rows=>{device.Serial=String.Join(" ; ",rows.Select(x=>Value(x,"SerialNumber")));device.BIOS=String.Join(" ; ",rows.Select(x=>Value(x,"SMBIOSBIOSVersion")));},errors,device,publish);
            Read(scope,"Système","SELECT Caption,Version,BuildNumber,OSArchitecture,ProductType FROM Win32_OperatingSystem",rows=>{
                var os=rows[0];device.OS=Value(os,"Caption")+" "+Value(os,"OSArchitecture")+" / "+Value(os,"Version")+" / build "+Value(os,"BuildNumber");
                switch(Num(os,"ProductType")){case 1:device.SystemRole="Poste";break;case 2:device.SystemRole="Contrôleur de domaine";break;case 3:device.SystemRole="Serveur";break;}
            },errors,device,publish);
            Read(scope,"Disques","SELECT Model,SerialNumber,Size,InterfaceType FROM Win32_DiskDrive",rows=>device.Disk=String.Join(" ; ",rows.Select(x=>Value(x,"Model")+" / "+Size(Num(x,"Size"))+" / "+Value(x,"InterfaceType")+" / SN "+Value(x,"SerialNumber"))),errors,device,publish);
            Read(scope,"Volumes","SELECT DeviceID,Size,FreeSpace,FileSystem FROM Win32_LogicalDisk WHERE DriveType=3",rows=>device.Disk+=" ; Volumes : "+String.Join(" ; ",rows.Select(x=>Value(x,"DeviceID")+" / "+Value(x,"FileSystem")+" / "+Size(Num(x,"Size"))+" / libre "+Size(Num(x,"FreeSpace")))),errors,device,publish);
            Read(scope,"Réseau","SELECT Description,MACAddress,IPAddress,DefaultIPGateway,DNSServerSearchOrder FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=True",rows=>{device.MAC=String.Join(" ; ",rows.Where(x=>((x["IPAddress"] as string[])??new string[0]).Contains(ip)).Select(x=>Value(x,"MACAddress")));device.Adapters=String.Join(" ; ",rows.Select(x=>Value(x,"Description")+" / IP "+String.Join(", ",(x["IPAddress"] as string[])??new string[0])+" / MAC "+Value(x,"MACAddress")+" / passerelle "+String.Join(", ",(x["DefaultIPGateway"] as string[])??new string[0])+" / DNS "+String.Join(", ",(x["DNSServerSearchOrder"] as string[])??new string[0])));},errors,device,publish);
            try{var storage=new ManagementScope(local?@"\\.\root\Microsoft\Windows\Storage":@"\\"+ip+@"\root\Microsoft\Windows\Storage",options);storage.Connect();Read(storage,"SSD / HDD","SELECT FriendlyName,MediaType,Size,BusType FROM MSFT_PhysicalDisk",rows=>device.Disk+=" ; Types de stockage : "+String.Join(" ; ",rows.Select(x=>Value(x,"FriendlyName")+" / "+(Num(x,"MediaType")==4?"SSD":Num(x,"MediaType")==3?"HDD":"type non renseigné")+" / "+Size(Num(x,"Size"))+" / bus "+Value(x,"BusType"))),errors,device,publish);}catch(Exception ex){if(!(ex is ManagementException||ex is UnauthorizedAccessException||ex is COMException))throw;errors.Add("Type SSD/HDD non disponible : "+ex.Message);}
            if(String.IsNullOrWhiteSpace(device.Name)||String.IsNullOrWhiteSpace(device.CPU)||String.IsNullOrWhiteSpace(device.RAM))errors.Add("Certaines informations principales n'ont pas été fournies par WMI.");device.State=device.Hardware?(errors.Count==0?"Inventorié":"Inventaire partiel"):device.AccessDenied?"Accès WMI refusé":"Inventaire indisponible";device.Detail=String.Join(" | ",errors);
        }catch(UnauthorizedAccessException ex){device.State="Accès WMI refusé";device.Detail=ex.Message;}catch(COMException ex){device.State=ex.ErrorCode==unchecked((int)0x80070005)?"Accès WMI refusé":"Inventaire indisponible";device.Detail=ex.Message;}catch(ManagementException ex){device.State=ex.ErrorCode==ManagementStatus.AccessDenied?"Accès WMI refusé":"Inventaire indisponible";device.Detail=ex.Message;}
        publish(device);return device;
    }
}



