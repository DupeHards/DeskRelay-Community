using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;

public sealed class MigrationApplication {
    public string Name, Version, Publisher, Folder, Executable;
    public bool CopyFiles;
}

public sealed class MigrationPrinter {
    public string Name, Driver, Port, Address;
    public string Ip, Share, Tray, Paper;
    public int TcpPort;
}

public sealed class MigrationDataRoot {
    public string Path, Label;
    public bool RootFiles;
}

public sealed class MigrationInventory {
    public List<MigrationApplication> Applications=new List<MigrationApplication>();
    public List<MigrationPrinter> Printers=new List<MigrationPrinter>();
    public List<MigrationDataRoot> DataRoots=new List<MigrationDataRoot>();
    public List<string> Issues=new List<string>();

    public string Report(){
        var report=new StringBuilder("INVENTAIRE DU POSTE SOURCE\r\n\r\nAPPLICATIONS SÉLECTIONNÉES\r\n");
        foreach(var app in Applications)report.AppendLine(app.Name+" "+app.Version+" — "+(app.CopyFiles?"Dossier sélectionné pour la copie":"Inventaire")+
            " — "+(String.IsNullOrWhiteSpace(app.Executable)?"Exécutable à retrouver":app.Executable));
        if(Applications.Count==0)report.AppendLine("Aucune application sélectionnée.");
        report.AppendLine().AppendLine("EXÉCUTABLES À RETROUVER");
        var missing=Applications.Where(app=>String.IsNullOrWhiteSpace(app.Executable)).ToList();
        foreach(var app in missing)report.AppendLine(app.Name+" "+app.Version+" — "+app.Publisher);
        if(missing.Count==0)report.AppendLine("Aucun parmi les applications sélectionnées.");
        report.AppendLine().AppendLine("IMPRIMANTES À RECONFIGURER");
        foreach(var printer in Printers)report.AppendLine(printer.Name+" — "+printer.Driver+" — "+printer.Port+" — "+printer.Address);
        if(Printers.Count==0)report.AppendLine("Aucune imprimante sélectionnée.");
        if(DataRoots.Count>0){report.AppendLine().AppendLine("DISQUES ET DOSSIERS SÉLECTIONNÉS");foreach(var root in DataRoots)report.AppendLine(root.Label+" — "+root.Path);}
        if(Issues.Count>0)report.AppendLine().AppendLine("LIMITES DE L’INVENTAIRE").AppendLine(String.Join("\r\n",Issues));
        return report.ToString();
    }
}

internal static class MigrationInventoryReader {
    public static MigrationInventory Scan(CancellationToken token,IProgress<string> progress,out List<UserMigrationProfile> profiles){
        var inventory=new MigrationInventory();
        progress.Report("1/4 — Scan des applications installées…");
        try{
            foreach(var row in WindowsMaintenance.Software()){
                token.ThrowIfCancellationRequested();
                string folder=SafeFolder(row.InstallLocation),exe=Executable(row.DisplayIcon);
                if(folder==null&&exe!=null)folder=SafeFolder(Path.GetDirectoryName(exe));
                if(exe==null&&folder!=null)try{
                    var executables=Directory.EnumerateFiles(folder,"*.exe").Where(p=>Executable(p)!=null).Take(2).ToArray();
                    if(executables.Length==1)exe=executables[0];
                }catch(IOException){}catch(UnauthorizedAccessException){}
                inventory.Applications.Add(new MigrationApplication{Name=row.Name,Version=row.State,Publisher=row.Detail,Folder=folder,Executable=exe});
            }
        }catch(OperationCanceledException){throw;}catch(Exception ex){inventory.Issues.Add("Applications : "+ex.GetBaseException().Message);}
        token.ThrowIfCancellationRequested();progress.Report("2/4 — Recherche des profils Windows…");
        profiles=UserMigrationEngine.Profiles();
        token.ThrowIfCancellationRequested();progress.Report("3/4 — Inventaire des imprimantes et des ports…");
        try{ReadPrinters(inventory,token);}catch(OperationCanceledException){throw;}catch(Exception ex){inventory.Issues.Add("Détails des imprimantes : "+ex.GetBaseException().Message);}
        if(inventory.Printers.Count==0)try{
            foreach(string name in System.Drawing.Printing.PrinterSettings.InstalledPrinters){token.ThrowIfCancellationRequested();inventory.Printers.Add(new MigrationPrinter{Name=name,Address=name.StartsWith(@"\\")?name:""});}
        }catch(OperationCanceledException){throw;}catch(Exception ex){inventory.Issues.Add("Files d’impression : "+ex.GetBaseException().Message);}
        token.ThrowIfCancellationRequested();progress.Report("4/4 — Repérage des dossiers sur les disques locaux…");
        var profileRoots=profiles.Select(p=>p.Root.TrimEnd('\\')).ToList();
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady)){
            token.ThrowIfCancellationRequested();
            try{
                string root=drive.RootDirectory.FullName;
                if(Directory.EnumerateFiles(root).Any(p=>!UserMigrationEngine.IsPrivateSystemFile(p)))
                    inventory.DataRoots.Add(new MigrationDataRoot{Path=root,Label="Fichiers à la racine de "+drive.Name.TrimEnd('\\'),RootFiles=true});
                foreach(string folder in Directory.EnumerateDirectories(root)){
                    var name=Path.GetFileName(folder);
                    if(name.Equals("Users",StringComparison.OrdinalIgnoreCase)){
                        AddDataRoot(inventory,Path.Combine(folder,"Public"),profileRoots);continue;
                    }
                    if(name=="Documents and Settings"||name=="$GetCurrent"||name=="$SysReset")continue;
                    AddDataRoot(inventory,folder,profileRoots);
                }
            }catch(IOException ex){inventory.Issues.Add("Disque "+drive.Name+" : "+ex.Message);}catch(UnauthorizedAccessException ex){inventory.Issues.Add("Disque "+drive.Name+" : "+ex.Message);}
        }
        return inventory;
    }
    static void AddDataRoot(MigrationInventory inventory,string path,IEnumerable<string> profiles){
        if(profiles.Any(p=>p.Equals(path,StringComparison.OrdinalIgnoreCase)||p.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)))return;
        try{
            UserMigrationEngine.CheckMigrationSource(path);
            if(Directory.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
                inventory.DataRoots.Add(new MigrationDataRoot{Path=path,Label=path});
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }

    static string SafeFolder(string value){
        if(String.IsNullOrWhiteSpace(value))return null;
        try{
            string root=Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
            if(!Path.IsPathRooted(root))return null;
            root=Path.GetFullPath(root).TrimEnd('\\');UserMigrationEngine.CheckMigrationSource(root);UserMigrationEngine.CheckRoot(root);
            var broad=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)};
            if(broad.Any(p=>String.Equals(p,root,StringComparison.OrdinalIgnoreCase)))return null;
            return Directory.Exists(root)?root:null;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(ArgumentException){return null;}
    }

    static string Executable(string value){
        value=Environment.ExpandEnvironmentVariables((value??"").Trim().TrimStart('"'));
        int end=value.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
        if(end<0)return null;
        string exe=value.Substring(0,end+4);
        if(!Path.IsPathRooted(exe)||!File.Exists(exe)||SafeFolder(Path.GetDirectoryName(exe))==null)return null;
        string name=Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
        return name.StartsWith("unins")||name.StartsWith("setup")||name.StartsWith("update")?null:exe;
    }

    static void ReadPrinters(MigrationInventory inventory,CancellationToken token){
        var ports=new Dictionary<string,MigrationPrinter>(StringComparer.OrdinalIgnoreCase);
        try{ReadWmi("SELECT Name, HostAddress, PortNumber, Protocol FROM Win32_TCPIPPrinterPort",token,row=>{
            string address=Convert.ToString(row["HostAddress"]);int port=Convert.ToInt32(row["PortNumber"]);
            ports[Convert.ToString(row["Name"])]=new MigrationPrinter{Ip=Convert.ToInt32(row["Protocol"])==1?address:"",TcpPort=port,Address=address+" : "+port};
        });}catch(ManagementException ex){inventory.Issues.Add("Ports TCP/IP : "+ex.Message);}
        ReadWmi("SELECT Name, DriverName, PortName FROM Win32_Printer",token,row=>{
            string name=Convert.ToString(row["Name"]),port=Convert.ToString(row["PortName"]);
            MigrationPrinter endpoint;ports.TryGetValue(port,out endpoint);
            string share=name.StartsWith(@"\\")?name:"";
            var printer=new MigrationPrinter{Name=name,Driver=Convert.ToString(row["DriverName"]),Port=port,Address=endpoint==null?share:endpoint.Address,
                Ip=endpoint==null?"":endpoint.Ip,Share=share,TcpPort=endpoint==null?0:endpoint.TcpPort};
            if(endpoint!=null&&!String.IsNullOrWhiteSpace(endpoint.Ip))try{
                var settings=new System.Drawing.Printing.PrinterSettings{PrinterName=name};
                if(settings.IsValid){
                    var page=settings.DefaultPageSettings;printer.Tray=page.PaperSource.SourceName;
                    if(page.PaperSize.Kind==System.Drawing.Printing.PaperKind.A4)printer.Paper="A4";
                    if(page.PaperSize.Kind==System.Drawing.Printing.PaperKind.A3)printer.Paper="A3";
                }
            }catch(System.ComponentModel.Win32Exception){}catch(System.Drawing.Printing.InvalidPrinterException){}
            inventory.Printers.Add(printer);
        });
    }
    static void ReadWmi(string query,CancellationToken token,Action<ManagementObject> read){
        using(var search=new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"),new ObjectQuery(query),new EnumerationOptions{Timeout=TimeSpan.FromSeconds(4)}))
        using(var rows=search.Get())foreach(ManagementObject row in rows)using(row){token.ThrowIfCancellationRequested();read(row);}
    }
}
