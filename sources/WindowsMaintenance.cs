using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public sealed class MaintenanceRow {
    public string Key, Name, State, Detail, Mode, Path, Quiet, Scope, InstallLocation, DisplayIcon;
    public bool Allowed, Msi;
    public int Revision;
    public RegistryHive Hive;
    public RegistryView View;
    public string[] Cells(){return new[]{Name??"",State??"",Detail??""};}
}
public sealed class MaintenanceCommand {
    public string File, Arguments, Directory;
    public bool Interactive;
    public override string ToString(){return WindowsMaintenance.Quote(File)+(String.IsNullOrEmpty(Arguments)?"":" "+Arguments);}
}
public static class WindowsMaintenance {
    const string UninstallKey=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    public static bool Admin { get { using(var identity=WindowsIdentity.GetCurrent())return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator); } }
    public static void RequireAdmin(){if(!Admin)throw new UnauthorizedAccessException("Cette action nécessite les droits administrateur. Relancez DeskRelay et acceptez la demande de Windows.");}
    public static string Quote(string value){
        var text=new StringBuilder("\"");int slashes=0;
        foreach(char c in value??""){if(c=='\\'){slashes++;continue;}text.Append('\\',c=='"'?slashes*2+1:slashes);slashes=0;text.Append(c);}
        return text.Append('\\',slashes*2).Append('"').ToString();
    }
    public static MaintenanceCommand SystemCommand(string exe,string args,bool interactive=false){
        return new MaintenanceCommand{File=System.IO.Path.Combine(Environment.SystemDirectory,exe),Arguments=args,Interactive=interactive,Directory=Environment.SystemDirectory};
    }
    public static int Run(MaintenanceCommand command,Action<string> output){
        var start=new ProcessStartInfo(command.File,command.Arguments??""){UseShellExecute=command.Interactive,CreateNoWindow=!command.Interactive,WorkingDirectory=command.Directory??Environment.SystemDirectory};
        if(!command.Interactive){
            start.RedirectStandardOutput=start.RedirectStandardError=true;
            try{
                // SFC writes UTF-16LE without a BOM when redirected.
                var encoding=String.Equals(System.IO.Path.GetFileName(command.File),"sfc.exe",StringComparison.OrdinalIgnoreCase)?Encoding.Unicode:Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
                start.StandardOutputEncoding=start.StandardErrorEncoding=encoding;
            }catch(ArgumentException){}
        }
        using(var process=new Process{StartInfo=start}){
            if(!command.Interactive){process.OutputDataReceived+=(s,e)=>{if(e.Data!=null)output(e.Data);};process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)output(e.Data);};}
            if(!process.Start())throw new InvalidOperationException("Windows n'a pas lancé la commande.");
            if(!command.Interactive){process.BeginOutputReadLine();process.BeginErrorReadLine();}
            process.WaitForExit();return process.ExitCode;
        }
    }
    public static void RunChecked(MaintenanceCommand command,Action<string> output){
        output(command.ToString());int code=Run(command,output);
        if(code==3010){output("Opération terminée. Redémarrage nécessaire (3010).");return;}
        if(code==1641){output("Le programme indique qu'il a lancé un redémarrage (1641).");return;}
        if(code!=0)throw new InvalidOperationException("Code de retour : "+code+" (0x"+unchecked((uint)code).ToString("X8")+"). Consultez la sortie et le résultat dans Windows.");
        output("Code de retour : 0. Consultez la sortie pour le bilan de l'opération.");
    }
    static string ServiceState(ServiceControllerStatus status){
        switch(status){case ServiceControllerStatus.Running:return "En cours";case ServiceControllerStatus.Stopped:return "Arrêté";case ServiceControllerStatus.Paused:return "En pause";case ServiceControllerStatus.StartPending:return "Démarrage en cours";case ServiceControllerStatus.StopPending:return "Arrêt en cours";default:return status.ToString();}
    }
    public static List<MaintenanceRow> Services(){
        var result=new List<MaintenanceRow>();var services=ServiceController.GetServices();
        try{foreach(var service in services){
            string mode="Inconnu",path="";
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+service.ServiceName))if(key!=null){
                var start=key.GetValue("Start");if(start is int){switch((int)start){case 2:mode=Convert.ToInt32(key.GetValue("DelayedAutoStart",0))==1?"Automatique (différé)":"Automatique";break;case 3:mode="Manuel";break;case 4:mode="Désactivé";break;}}
                path=Convert.ToString(key.GetValue("ImagePath","",RegistryValueOptions.DoNotExpandEnvironmentNames));
            }
            try{result.Add(new MaintenanceRow{Key=service.ServiceName,Name=service.DisplayName,State=ServiceState(service.Status),Mode=mode,Path=path,Detail=service.ServiceName+"  |  "+mode});}catch(InvalidOperationException){}
        }}finally{foreach(var service in services)service.Dispose();}
        return result.OrderBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public static MaintenanceCommand ServiceCommand(string name,string action){
        if(String.IsNullOrWhiteSpace(name)||name.Length>256||name.Any(c=>Char.IsControl(c)||c=='/'||c=='\\'||c=='"'))throw new ArgumentException("Nom de service invalide.");
        switch(action){case "start":case "stop":case "delete":return SystemCommand("sc.exe",action+" "+Quote(name));case "disable":return SystemCommand("sc.exe","config "+Quote(name)+" start= disabled");default:throw new ArgumentException("Action de service inconnue.");}
    }
    public static void ChangeService(string name,string action,Action<string> output){
        RequireAdmin();ServiceCommand(name,action=="restart"?"start":action);
        using(var service=new ServiceController(name)){
            if(action=="delete"&&service.Status!=ServiceControllerStatus.Stopped)throw new InvalidOperationException("Arrêtez d'abord le service avant de le supprimer.");
            if(action=="restart"){
                if(service.Status!=ServiceControllerStatus.Running)throw new InvalidOperationException("Le service doit être en cours pour être redémarré.");
                using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+name))
                    if(key!=null&&Convert.ToInt32(key.GetValue("Start",-1))==4)throw new InvalidOperationException("Ce service est désactivé. Réactivez son démarrage dans Windows avant de le redémarrer.");
                RunChecked(ServiceCommand(name,"stop"),output);service.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(45));
                RunChecked(ServiceCommand(name,"start"),output);service.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(45));
            }else{
                RunChecked(ServiceCommand(name,action),output);
                if(action=="start")service.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(45));
                if(action=="stop")service.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(45));
                if(action=="delete"){output("Suppression demandée au gestionnaire de services. La disparition peut être différée si un processus détient encore le service.");return;}
            }
            service.Refresh();output("État du service : "+ServiceState(service.Status)+(action=="disable"?" ; démarrage configuré sur Désactivé.":""));
        }
    }
    static string ReadString(RegistryKey key,string name){return (key.GetValue(name,"",RegistryValueOptions.DoNotExpandEnvironmentNames) as string??"").Trim();}
    static MaintenanceRow SoftwareRow(RegistryKey entry,RegistryHive hive,RegistryView view,string id){
        string name=ReadString(entry,"DisplayName");if(name.Length==0||Object.Equals(entry.GetValue("SystemComponent"),1)||ReadString(entry,"ParentKeyName").Length>0)return null;
        Guid product;bool msi=Object.Equals(entry.GetValue("WindowsInstaller"),1)&&Guid.TryParseExact(id,"B",out product);
        string scope=(hive==RegistryHive.CurrentUser?"Utilisateur":"Machine")+" / "+(view==RegistryView.Registry32?"32 bits":"64 bits");
        return new MaintenanceRow{Key=id,Name=name,State=ReadString(entry,"DisplayVersion"),Detail=ReadString(entry,"Publisher")+"  |  "+scope,Scope=scope,Path=ReadString(entry,"UninstallString"),Quiet=ReadString(entry,"QuietUninstallString"),Msi=msi,Hive=hive,View=view,InstallLocation=ReadString(entry,"InstallLocation"),DisplayIcon=ReadString(entry,"DisplayIcon")};
    }
    public static List<MaintenanceRow> Software(){
        var list=new List<MaintenanceRow>();
        foreach(var hive in new[]{RegistryHive.LocalMachine,RegistryHive.CurrentUser})foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            using(var baseKey=RegistryKey.OpenBaseKey(hive,view))using(var uninstall=baseKey.OpenSubKey(UninstallKey))if(uninstall!=null)
                foreach(string id in uninstall.GetSubKeyNames())try{using(var entry=uninstall.OpenSubKey(id)){var row=entry==null?null:SoftwareRow(entry,hive,view,id);if(row!=null)list.Add(row);}}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        return list.GroupBy(r=>new{r.Hive,r.Key,r.Name,r.State,r.Path,r.Quiet}).Select(g=>g.First()).OrderBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public static MaintenanceCommand SoftwareCommand(MaintenanceRow row,bool silent){
        Guid code;
        if(row.Msi&&Guid.TryParseExact(row.Key,"B",out code))return SystemCommand("msiexec.exe","/x "+code.ToString("B").ToUpperInvariant()+(silent?" /qn":"")+" /norestart",!silent);
        string command=Environment.ExpandEnvironmentVariables(silent?row.Quiet??"":row.Path??"").Trim();
        if(command.Length==0)throw new InvalidOperationException(silent?"Ce logiciel ne fournit aucune désinstallation silencieuse.":"Aucun désinstallateur n'est enregistré.");
        var match=Regex.Match(command,@"^(?:""(?<exe>[^""]+\.exe)""|(?<exe>[^""]+?\.exe))(?=\s|$)(?<args>.*)$",RegexOptions.IgnoreCase);
        string exe=match.Success?match.Groups["exe"].Value:"";
        if(!Regex.IsMatch(exe,@"^[A-Za-z]:\\")||exe.IndexOfAny(new[]{'\r','\n','\0'})>=0)throw new InvalidOperationException("Le désinstallateur n'est pas un exécutable local identifiable. Utilisez Applications installées.");
        exe=System.IO.Path.GetFullPath(exe);string file=System.IO.Path.GetFileNameWithoutExtension(exe);
        if(new[]{"cmd","powershell","pwsh","wscript","cscript","mshta","rundll32","regsvr32","msiexec","explorer"}.Contains(file,StringComparer.OrdinalIgnoreCase)||!System.IO.File.Exists(exe))throw new InvalidOperationException("Désinstallateur absent ou commande indirecte non prise en charge. Utilisez Applications installées.");
        return new MaintenanceCommand{File=exe,Arguments=match.Groups["args"].Value.Trim(),Directory=System.IO.Path.GetDirectoryName(exe),Interactive=!silent};
    }
    public static void UninstallSoftware(MaintenanceRow selected,bool silent,Action<string> output){
        using(var baseKey=RegistryKey.OpenBaseKey(selected.Hive,selected.View))
        using(var entry=baseKey.OpenSubKey(UninstallKey+"\\"+selected.Key)){
            var current=entry==null?null:SoftwareRow(entry,selected.Hive,selected.View,selected.Key);
            if(current==null||current.Name!=selected.Name||current.State!=selected.State||current.Path!=selected.Path||current.Quiet!=selected.Quiet||current.Msi!=selected.Msi)throw new InvalidOperationException("L'entrée a changé. Actualisez la liste avant de recommencer.");
            RunChecked(SoftwareCommand(current,silent),output);
        }
        if(Software().Any(row=>row.Hive==selected.Hive&&row.Key==selected.Key&&row.Name==selected.Name))output("L'entrée est toujours présente. Le désinstallateur peut être encore ouvert, avoir différé la suppression ou avoir annulé l'opération.");
        else output("L'entrée n'est plus présente dans la liste des logiciels installés.");
    }
    public static MaintenanceCommand DiskCommand(string drive,bool repair){
        if(!Regex.IsMatch(drive??"", @"^[A-Za-z]:\\?$"))throw new ArgumentException("Sélectionnez un volume local.");
        return SystemCommand("chkdsk.exe",drive.Substring(0,2)+(repair?" /f":""),repair);
    }
}

