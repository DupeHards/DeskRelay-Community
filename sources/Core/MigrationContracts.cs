using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using System.Web.Script.Serialization;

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

public class UserMigrationProfile {
    public string Id {get;set;} public string Sid {get;set;} public string Name {get;set;} public string Root {get;set;}
    public override string ToString(){return Name+" — "+Root;}
}
public class UserMigrationFolder {
    public string Id {get;set;} public string ProfileId {get;set;} public string Kind {get;set;} public string Label {get;set;}
    [ScriptIgnore] public string Source {get;set;}
    [ScriptIgnore] public HashSet<string> ExcludedRoots {get;set;}
}
public class UserMigrationFile {
    public string FolderId {get;set;} public string Relative {get;set;} public bool Directory {get;set;} public long Length {get;set;} public long ModifiedUtc {get;set;} public string Sha256 {get;set;}
    [ScriptIgnore] public string Source {get;set;}
}
public class UserMigrationManifest {
    public string OutlookNotes {get;set;}
    public MigrationInventory Inventory {get;set;}
    public int Version {get;set;} public string Computer {get;set;} public string CreatedUtc {get;set;}
    public List<UserMigrationProfile> Profiles {get;set;} public List<UserMigrationFolder> Folders {get;set;} public List<UserMigrationFile> Files {get;set;} public List<string> Issues {get;set;}
}
