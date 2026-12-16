using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

public sealed class AuditMachine {
    public string Key, Name, Site;
    public string Group="";
    public DateTime CapturedUtc;
    public NetworkScanDevice Hardware;
    public List<string[]> Software=new List<string[]>(), Services=new List<string[]>(), Updates=new List<string[]>();
    public List<string> Issues=new List<string>();
}

public sealed class AuditSession {
    public string Id, Name;
    public DateTime CreatedUtc;
    public DateTime? ClosedUtc;
    public List<AuditMachine> Machines=new List<AuditMachine>();
    public List<AuditNetworkScan> NetworkScans=new List<AuditNetworkScan>();
    public override string ToString(){return Name+" — "+CreatedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm")+(ClosedUtc.HasValue?" — Terminé":" — En cours");}
}

public sealed class AuditNetworkScan {
    public string Id, Range, Scanner;
    public DateTime StartedUtc, CompletedUtc;
    public int AddressCount;
    public bool Wmi, Snmp;
    public List<NetworkScanDevice> Rows=new List<NetworkScanDevice>();
}

public static class AuditStore {
    const string Extension=".deskrelayaudit";
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=Int32.MaxValue};}
    static string Document(string folder,string id){return Path.Combine(folder,Guid.ParseExact(id,"N").ToString("N")+Extension);}
    static FileStream Lock(string path){return new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);}
    static AuditSession ReadFile(string path){
        AuditSession audit;
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var reader=new StreamReader(stream,Encoding.UTF8))audit=Json().Deserialize<AuditSession>(reader.ReadToEnd());
        if(audit==null||audit.Id!=Path.GetFileNameWithoutExtension(path)||String.IsNullOrWhiteSpace(audit.Name)||audit.Machines==null)
            throw new InvalidDataException("Fichier d’audit invalide : "+Path.GetFileName(path));
        if(audit.NetworkScans==null)audit.NetworkScans=new List<AuditNetworkScan>();
        return audit;
    }
    static void Write(string path,AuditSession audit){
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temp,Json().Serialize(audit),new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
    public static List<AuditSession> List(string folder){
        Directory.CreateDirectory(folder);
        return Directory.EnumerateFiles(folder,"*"+Extension).Select(ReadFile).OrderBy(a=>a.ClosedUtc.HasValue).ThenByDescending(a=>a.CreatedUtc).ToList();
    }
    public static AuditSession Create(string folder,string name){
        name=(name??"").Trim();
        if(name.Length==0||name.Length>100||name.Any(Char.IsControl))throw new ArgumentException("Indiquez un nom d’audit de 1 à 100 caractères.");
        Directory.CreateDirectory(folder);
        var audit=new AuditSession{Id=Guid.NewGuid().ToString("N"),Name=name,CreatedUtc=DateTime.UtcNow};
        Write(Document(folder,audit.Id),audit);
        return audit;
    }
    public static AuditSession Add(string folder,string id,AuditMachine machine){
        string path=Document(folder,id);
        using(Lock(path)){
            var audit=ReadFile(path);
            if(audit.ClosedUtc.HasValue)throw new InvalidOperationException("Cet audit est déjà terminé.");
            var previous=audit.Machines.FindIndex(m=>String.Equals(m.Key,machine.Key,StringComparison.OrdinalIgnoreCase));
            if(previous>=0){
                if(audit.Machines[previous].CapturedUtc>=machine.CapturedUtc)return audit;
                audit.Machines[previous]=machine;
            }else audit.Machines.Add(machine);
            Write(path,audit);
            return audit;
        }
    }
    public static AuditSession Finish(string folder,string id,string output){
        if(!String.Equals(Path.GetExtension(output),".xlsx",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Choisissez un fichier .xlsx.");
        string path=Document(folder,id);
        using(Lock(path)){
            var audit=ReadFile(path);
            if(audit.Machines.Count==0&&audit.NetworkScans.Count==0)throw new InvalidOperationException("Inventoriez une machine ou ajoutez un scan réseau.");
            bool closing=!audit.ClosedUtc.HasValue;
            if(closing)audit.ClosedUtc=DateTime.UtcNow;
            Export(audit,output);
            if(closing)Write(path,audit);
            return audit;
        }
    }
    public static bool AddNetworkScan(string folder,string id,AuditNetworkScan scan){
        if(scan==null||String.IsNullOrWhiteSpace(scan.Id)||scan.Rows==null||scan.AddressCount<=0||scan.Rows.Count!=scan.AddressCount)
            throw new ArgumentException("Attendez la fin du scan complet avant de l’ajouter à l’audit.");
        string path=Document(folder,id);
        using(Lock(path)){
            var audit=ReadFile(path);
            if(audit.ClosedUtc.HasValue)throw new InvalidOperationException("Cet audit est déjà terminé.");
            if(audit.NetworkScans.Any(item=>item.Id==scan.Id))return false;
            audit.NetworkScans.Add(scan);
            Write(path,audit);
            return true;
        }
    }
    static string Time(DateTime date){return date.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");}
    static void Export(AuditSession audit,string output){
        var machines=audit.Machines.OrderBy(m=>m.Group,StringComparer.CurrentCultureIgnoreCase).ThenBy(m=>m.Site,StringComparer.CurrentCultureIgnoreCase).ThenBy(m=>m.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        string subtitle=machines.Count+" machine(s) relevée(s) localement | "+audit.NetworkScans.Count+" scan(s) réseau | Ouvert le "+Time(audit.CreatedUtc)+" | Clôturé le "+Time(audit.ClosedUtc.Value);
        Func<AuditMachine,string[]> identity=m=>new[]{m.Group,m.Site,m.Name,m.Hardware.IP};
        var sheets=new List<InventorySheet>{
            new InventorySheet{Name="Machines",Title=audit.Name,Subtitle=subtitle,
                Columns=new[]{"Groupe / cabinet","Site","Machine","IPv4","Type","Système","Modèle","N° de série","Processeur","RAM","Domaine / groupe","BIOS","Collecte","Date de relevé","Limites"},
                Widths=new[]{25,22,24,19,26,54,38,22,49,16,27,25,25,25,90},
                Rows=machines.Select(m=>identity(m).Concat(new[]{m.Hardware.SystemRole,m.Hardware.OS,m.Hardware.Model,m.Hardware.Serial,m.Hardware.CPU,m.Hardware.RAM,m.Hardware.Domain,m.Hardware.BIOS,m.Issues.Count==0?"Terminé":"Partiel",Time(m.CapturedUtc),String.Join("\n",m.Issues)}).ToArray())},
            new InventorySheet{Name="Matériel et réseau",Title=audit.Name+" — Matériel et réseau",Subtitle=subtitle,
                Columns=new[]{"Groupe / cabinet","Site","Machine","IPv4","MAC (IPv4 affichée)","Barrettes de RAM","Stockage et volumes","Interfaces réseau"},Widths=new[]{25,22,24,19,25,75,85,92},
                Rows=machines.Select(m=>identity(m).Concat(new[]{m.Hardware.MAC,m.Hardware.Memory,m.Hardware.Disk,m.Hardware.Adapters}.Select(v=>(v??"").Replace(" ; ","\n"))).ToArray())},
            new InventorySheet{Name="Logiciels",Title=audit.Name+" — Logiciels installés",Subtitle=subtitle,
                Columns=new[]{"Groupe / cabinet","Site","Machine","IPv4","Logiciel","Version","Éditeur / portée"},Widths=new[]{25,22,24,19,64,22,66},
                Rows=machines.SelectMany(m=>m.Software.Select(r=>identity(m).Concat(r).ToArray()))},
            new InventorySheet{Name="Services",Title=audit.Name+" — Services Windows",Subtitle=subtitle,
                Columns=new[]{"Groupe / cabinet","Site","Machine","IPv4","Nom affiché","Nom système","État","Démarrage"},Widths=new[]{25,22,24,19,52,37,23,28},
                Rows=machines.SelectMany(m=>m.Services.Select(r=>identity(m).Concat(r).ToArray()))},
            new InventorySheet{Name="Mises à jour",Title=audit.Name+" — Mises à jour installées",Subtitle=subtitle,
                Columns=new[]{"Groupe / cabinet","Site","Machine","IPv4","Mise à jour","KB"},Widths=new[]{25,22,24,19,100,36},
                Rows=machines.SelectMany(m=>m.Updates.Select(r=>identity(m).Concat(r).ToArray()))}};
        if(audit.NetworkScans.Count>0){
            var scans=audit.NetworkScans.OrderBy(scan=>scan.StartedUtc).ToArray();
            sheets.Add(new InventorySheet{Name="Scans réseau",Title=audit.Name+" — Scans réseau",Subtitle=subtitle,
                Columns=new[]{"Scan","Plage IPv4","Poste de scan","Début","Fin","Adresses contrôlées","Détectées","Inventaires Windows","Sans réponse","Erreurs de contrôle","WMI activé","SNMP activé"},
                Widths=new[]{12,32,24,25,25,22,15,22,18,22,15,15},
                Rows=scans.Select((scan,index)=>new[]{(index+1).ToString(),scan.Range,scan.Scanner,Time(scan.StartedUtc),Time(scan.CompletedUtc),scan.Rows.Count.ToString(),
                    scan.Rows.Count(r=>r.Detected).ToString(),scan.Rows.Count(r=>r.Hardware).ToString(),scan.Rows.Count(r=>r.State=="Sans réponse").ToString(),
                    scan.Rows.Count(r=>r.State=="Erreur de contrôle").ToString(),scan.Wmi?"Oui":"Non",scan.Snmp?"Oui":"Non"})});
            sheets.Add(new InventorySheet{Name="Résultats réseau",Title=audit.Name+" — Résultats réseau",Subtitle="Toutes les adresses contrôlées, y compris les adresses sans réponse et les erreurs.",
                Columns=new[]{"Scan","Plage IPv4","Fin du scan"}.Concat(NetworkScanEngine.Headers).ToArray(),
                Widths=new[]{12,32,25,27,18,32,48,15,27,26,42,65,85,50,28,27,80,90},
                Rows=scans.SelectMany((scan,index)=>scan.Rows.OrderBy(r=>NetworkScanEngine.Number(r.IP))
                    .Select(row=>new[]{(index+1).ToString(),scan.Range,Time(scan.CompletedUtc)}.Concat(row.Cells()).ToArray()))});
        }
        NetworkScanExport.SaveWorkbook(output,sheets.ToArray());
    }
}

public static class AuditCollector {
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);

    public static async Task<AuditMachine> Capture(string site,string group=""){
        string name=Environment.MachineName;
        string ip=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
            .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address)
            .Where(a=>a.AddressFamily==AddressFamily.InterNetwork).Select(a=>a.ToString())
            .OrderBy(a=>a.StartsWith("169.254.",StringComparison.Ordinal)).FirstOrDefault();
        var machine=new AuditMachine{Name=name,Group=(group??"").Trim(),Site=(site??"").Trim(),CapturedUtc=DateTime.UtcNow};
        using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography")){
            var id=key==null?null:key.GetValue("MachineGuid") as string;
            machine.Key=String.IsNullOrWhiteSpace(id)?name:name+"|"+id;
        }
        machine.Hardware=await NetworkScanEngine.ProbeProcess(ip??"127.0.0.1",CancellationToken.None);
        if(ip==null)machine.Hardware.IP="";
        if(!String.IsNullOrWhiteSpace(machine.Hardware.Detail))machine.Issues.Add("WMI : "+machine.Hardware.Detail.Trim(' ','|'));
        else if(!machine.Hardware.Hardware)machine.Issues.Add("WMI : inventaire indisponible.");
        if(machine.Issues.Count>0)Read(machine,"Collecte locale de secours",()=>Supplement(machine.Hardware));
        Read(machine,"Logiciels",()=>machine.Software=WindowsMaintenance.Software().Select(r=>r.Cells()).ToList());
        Read(machine,"Services",()=>machine.Services=WindowsMaintenance.Services().Select(r=>new[]{r.Name,r.Key,r.State,r.Mode}).ToList());
        Read(machine,"Mises à jour",()=>machine.Updates=MaintenanceUpdates.Installed().Select(r=>new[]{r.Name,r.State}).ToList());
        return machine;
    }
    static void Read(AuditMachine machine,string section,Action read){
        try{read();}catch(Exception ex){machine.Issues.Add(section+" : "+ex.GetBaseException().Message);}
    }
    static string RegistryText(string path,string name){
        using(var key=Registry.LocalMachine.OpenSubKey(path))return key==null?"":(key.GetValue(name) as string??"").Trim();
    }
    static string Capacity(double bytes){return (bytes/1073741824d).ToString("0.##",CultureInfo.GetCultureInfo("fr-FR"))+" Gio";}
    static void Supplement(NetworkScanDevice hardware){
        const string bios=@"HARDWARE\DESCRIPTION\System\BIOS";
        const string version=@"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        if(String.IsNullOrWhiteSpace(hardware.Model))hardware.Model=(RegistryText(bios,"SystemManufacturer")+" "+RegistryText(bios,"SystemProductName")).Trim();
        if(String.IsNullOrWhiteSpace(hardware.BIOS))hardware.BIOS=RegistryText(bios,"BIOSVersion");
        if(String.IsNullOrWhiteSpace(hardware.Serial))hardware.Serial=RegistryText(bios,"SystemSerialNumber");
        if(String.IsNullOrWhiteSpace(hardware.CPU)){
            string cpu=RegistryText(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString");
            if(cpu.Length>0)hardware.CPU=cpu+" / "+Environment.ProcessorCount+" processeurs logiques visibles";
        }
        if(String.IsNullOrWhiteSpace(hardware.RAM)){
            ulong memory;if(GetPhysicallyInstalledSystemMemory(out memory)&&memory>0)hardware.RAM=Capacity(memory*1024d);
        }
        if(String.IsNullOrWhiteSpace(hardware.OS)){
            string edition=RegistryText(version,"EditionID"),build=RegistryText(version,"CurrentBuildNumber");
            hardware.OS="Windows "+edition+" ("+(Environment.Is64BitOperatingSystem?"64 bits":"32 bits")+")"+(build.Length==0?"":" / build "+build);
        }
        if(String.IsNullOrWhiteSpace(hardware.SystemRole))switch(RegistryText(@"SYSTEM\CurrentControlSet\Control\ProductOptions","ProductType")){
            case "WinNT":hardware.SystemRole="Poste";break;
            case "LanmanNT":hardware.SystemRole="Contrôleur de domaine";break;
            case "ServerNT":hardware.SystemRole="Serveur";break;
        }
        if(String.IsNullOrWhiteSpace(hardware.Disk))hardware.Disk=String.Join(" ; ",DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)
            .Select(d=>d.Name+" / "+d.DriveFormat+" / "+Capacity(d.TotalSize)+" / libre "+Capacity(d.AvailableFreeSpace)));
        if(String.IsNullOrWhiteSpace(hardware.Adapters)||String.IsNullOrWhiteSpace(hardware.MAC)){
            var adapters=new List<string>();
            foreach(var card in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)){
                var config=card.GetIPProperties();
                var addresses=config.UnicastAddresses.Select(a=>a.Address.ToString()).ToArray();
                string mac=String.Join(":",card.GetPhysicalAddress().GetAddressBytes().Select(b=>b.ToString("X2")));
                if(String.IsNullOrWhiteSpace(hardware.MAC)&&addresses.Contains(hardware.IP))hardware.MAC=mac;
                adapters.Add(card.Description+" / IP "+String.Join(", ",addresses)+" / MAC "+mac+
                    " / passerelle "+String.Join(", ",config.GatewayAddresses.Select(g=>g.Address.ToString()))+
                    " / DNS "+String.Join(", ",config.DnsAddresses.Select(d=>d.ToString())));
            }
            if(String.IsNullOrWhiteSpace(hardware.Adapters))hardware.Adapters=String.Join(" ; ",adapters);
        }
    }
}
