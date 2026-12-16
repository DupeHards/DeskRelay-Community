using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

public static class OutlookMigration {
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]static extern int RegLoadAppKey(string file,out SafeRegistryHandle handle,int access,int options,int reserved);
    public static void ReadProfileRegistry(RegistryKey hive,string user,List<string> notes,HashSet<string> paths,CancellationToken token){
        foreach(string path in new[]{@"Software\Microsoft\Office\16.0\Outlook\Profiles",@"Software\Microsoft\Office\15.0\Outlook\Profiles",@"Software\Microsoft\Windows NT\CurrentVersion\Windows Messaging Subsystem\Profiles"}){
            token.ThrowIfCancellationRequested();using(var profiles=hive.OpenSubKey(path))if(profiles!=null)foreach(string name in profiles.GetSubKeyNames()){
                notes.Add(user+" : profil Outlook classique « "+name+" »");using(var profile=profiles.OpenSubKey(name))ReadPstPaths(profile,paths,token,0);
            }
        }
    }
    static void ReadPstPaths(RegistryKey key,HashSet<string> paths,CancellationToken token,int depth){
        if(key==null||depth>16)return;token.ThrowIfCancellationRequested();foreach(string name in key.GetValueNames()){
            object value=key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);string text=value as string;var bytes=value as byte[];
            if(bytes!=null&&bytes.Length<65536){CollectPaths(Encoding.Unicode.GetString(bytes),paths);CollectPaths(Encoding.Default.GetString(bytes),paths);}else if(text!=null)CollectPaths(text,paths);
        }
        foreach(string child in key.GetSubKeyNames())using(var sub=key.OpenSubKey(child))ReadPstPaths(sub,paths,token,depth+1);
    }
    static void CollectPaths(string text,HashSet<string> paths){
        foreach(string part in text.Split(new[]{'\0','\r','\n'},StringSplitOptions.RemoveEmptyEntries)){string candidate=part.Trim();if(candidate.EndsWith(".pst",StringComparison.OrdinalIgnoreCase)&&(candidate.StartsWith(@"\\")||(candidate.Length>3&&Char.IsLetter(candidate[0])&&candidate[1]==':'&&candidate[2]=='\\')))paths.Add(candidate);}
    }
    static void ReadRegistry(UserMigrationProfile profile,List<string> notes,HashSet<string> paths,List<string> issues,CancellationToken token){
        try{
            using(var loaded=Registry.Users.OpenSubKey(profile.Sid??"INVALID")){if(loaded!=null){ReadProfileRegistry(loaded,profile.Name,notes,paths,token);return;}}
            string file=Path.Combine(profile.Root,"NTUSER.DAT");if(!File.Exists(file)){notes.Add(profile.Name+" : registre utilisateur absent ; recherche des PST dans les fichiers uniquement.");return;}
            UserMigrationEngine.CheckRoot(file);SafeRegistryHandle handle;int status=RegLoadAppKey(file,out handle,131097,1,0);if(status!=0){if(handle!=null)handle.Dispose();UserMigrationEngine.AddIssue(issues,profile.Name+" : lecture des profils Outlook impossible (registre, code "+status+"). Recherche des PST maintenue.");return;}
            using(handle)using(var hive=RegistryKey.FromHandle(handle))ReadProfileRegistry(hive,profile.Name,notes,paths,token);
        }catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException||ex is System.Security.SecurityException))throw;UserMigrationEngine.AddIssue(issues,profile.Name+" : profils Outlook non lus — "+ex.Message);}
    }
    public static UserMigrationManifest Scan(List<UserMigrationProfile> profiles,List<UserMigrationFolder> selection,CancellationToken token,IProgress<string> progress){
        var manifest=new UserMigrationManifest{Version=1,Computer=Environment.MachineName,CreatedUtc=DateTime.UtcNow.ToString("o"),Profiles=profiles,Folders=new List<UserMigrationFolder>(),Files=new List<UserMigrationFile>(),Issues=new List<string>()};
        var notes=new List<string>{"MIGRATION OUTLOOK — données locales et aide à la reconnexion", "Les profils sont identifiés en lecture seule. Aucun mot de passe, jeton ni registre Outlook n'est transféré.","OST exclus : reconnectez le compte Microsoft 365 / Exchange / IMAP et attendez la synchronisation.","Les PST restaurés devront être ouverts/importés dans Outlook ; un compte POP doit être reconfiguré avant utilisation.","Recherche : fichiers du profil Windows, Documents redirigés, chemins PST du registre et dossiers supplémentaires choisis. Les autres disques ne sont pas parcourus automatiquement."};
        foreach(var profile in profiles){
            token.ThrowIfCancellationRequested();var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int ost=0,dirs=0;
            ReadRegistry(profile,notes,paths,manifest.Issues,token);
            if(selection.Any(f=>f.ProfileId==profile.Id&&f.Kind=="OutlookSearch")){
                var roots=new List<string>{profile.Root};try{roots.Add(UserMigrationEngine.DestinationFolder(profile,"Documents"));}catch(Exception ex){UserMigrationEngine.AddIssue(manifest.Issues,ex.Message);}
                roots.AddRange(selection.Where(f=>f.ProfileId==profile.Id&&f.Kind=="Custom").Select(f=>f.Source));
                var stack=new Stack<string>(roots.Where(Directory.Exists));while(stack.Count>0){token.ThrowIfCancellationRequested();string current=stack.Pop();if(!visited.Add(Path.GetFullPath(current)))continue;if(++dirs>100000)throw new IOException("Recherche Outlook trop étendue : plus de 100 000 dossiers.");
                    try{UserMigrationEngine.CheckMigrationSource(current);UserMigrationEngine.CheckRoot(current);foreach(string file in Directory.GetFiles(current)){string ext=Path.GetExtension(file);if(ext.Equals(".pst",StringComparison.OrdinalIgnoreCase))paths.Add(file);else if(ext.Equals(".ost",StringComparison.OrdinalIgnoreCase))ost++;}foreach(string child in Directory.GetDirectories(current))stack.Push(child);}
                    catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException||ex is System.Security.SecurityException))throw;UserMigrationEngine.AddIssue(manifest.Issues,"Recherche Outlook incomplète : "+current+" — "+ex.Message);}
                    if(progress!=null&&dirs%100==0)progress.Report(profile.Name+" : recherche Outlook, "+dirs+" dossiers, "+paths.Count+" PST repéré(s)…");
                }
                foreach(string path in paths){token.ThrowIfCancellationRequested();try{
                    UserMigrationEngine.CheckMigrationSource(path);UserMigrationEngine.CheckRoot(path);if((File.GetAttributes(path)&FileAttributes.Offline)!=0)throw new IOException("Fichier cloud non disponible localement.");var info=new FileInfo(path);UserMigrationEngine.CheckRelative(info.Name,false);string id=Guid.NewGuid().ToString("N");
                    manifest.Folders.Add(new UserMigrationFolder{Id=id,ProfileId=profile.Id,Kind="OutlookPst",Label="PST : "+info.Name,Source=info.DirectoryName});manifest.Files.Add(new UserMigrationFile{FolderId=id,Relative=info.Name,Length=info.Length,ModifiedUtc=info.LastWriteTimeUtc.Ticks,Source=info.FullName});notes.Add(profile.Name+" — PST : "+info.FullName);
                }catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException))throw;UserMigrationEngine.AddIssue(manifest.Issues,"PST non accessible : "+path+" — "+ex.Message);}}
                notes.Add(profile.Name+" : "+paths.Count+" chemin(s) PST repéré(s), "+ost+" cache(s) OST exclu(s).");
            }
            if(selection.Any(f=>f.ProfileId==profile.Id&&f.Kind=="OutlookSearchSignatures")){
                try{string source=UserMigrationEngine.DestinationFolder(profile,"OutlookSignatures");if(Directory.Exists(source)){var part=UserMigrationEngine.Scan(new List<UserMigrationProfile>{profile},new List<UserMigrationFolder>{new UserMigrationFolder{Id=Guid.NewGuid().ToString("N"),ProfileId=profile.Id,Kind="OutlookSignatures",Label="Signatures Outlook",Source=source}},token,progress);manifest.Folders.AddRange(part.Folders);manifest.Files.AddRange(part.Files);manifest.Issues.AddRange(part.Issues);}else notes.Add(profile.Name+" : aucune signature locale détectée.");}catch(IOException ex){UserMigrationEngine.AddIssue(manifest.Issues,ex.Message);}
            }
        }
        if(manifest.Files.Count>500000)throw new IOException("Trop de fichiers Outlook sélectionnés.");manifest.OutlookNotes=String.Join("\r\n",notes);return manifest;
    }
    public static string RestoreFolder(UserMigrationProfile target,UserMigrationFolder folder){
        if(folder.Kind=="OutlookPst")return Path.Combine(UserMigrationEngine.DestinationFolder(target,"OutlookPst"),folder.Id);
        return UserMigrationEngine.DestinationFolder(target,folder.Kind);
    }
    public static void RequireClosed(){
        bool found=false;foreach(string name in new[]{"OUTLOOK","olk"})foreach(var process in System.Diagnostics.Process.GetProcessesByName(name)){using(process)found=true;}if(found)throw new IOException("Fermez Outlook (classique et nouveau) et les sessions Outlook des utilisateurs avant de continuer.");
    }
}
