using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

public class UserMigrationResult {
    public int Copied,Existing,Identical,Conflicts,Failed;public long Bytes;public bool Cancelled;public string Archive;
    public readonly List<string> Details=new List<string>();
    public string Report(){return "MIGRATION DE POSTE — DeskRelay\r\nDate : "+DateTime.Now.ToString("dd/MM/yyyy HH:mm")+"\r\n"+(Cancelled?"Opération arrêtée. Les fichiers déjà restaurés sont conservés.\r\n":"")+"Fichiers sauvegardés / restaurés : "+Copied+"\r\nDéjà identiques (SHA-256) : "+Identical+"\r\nConflits conservés : "+Conflicts+"\r\nErreurs / fichiers non traités : "+Failed+"\r\nVolume : "+UserMigrationEngine.Size(Bytes)+"\r\n"+(Archive==null?"":"Archive : "+Archive+"\r\n")+"\r\n"+String.Join("\r\n",Details);}
}
public sealed class UserMigrationArchive : IDisposable {
    public UserMigrationManifest Manifest;public string ZipPath,Stage;
    public void Dispose(){UserMigrationEngine.CleanStage(Stage);Stage=null;ZipPath=null;}
}
public static class UserMigrationEngine {
    public static readonly string[] FolderKinds={"Desktop","Documents","Downloads","Pictures","Music","Videos","Favorites"};
    public static readonly string[] FolderLabels={"Bureau","Documents","Téléchargements","Images","Musique","Vidéos","Favoris (dossier Windows)"};
    static readonly string[] FolderNames={"Desktop","Documents","Downloads","Pictures","Music","Videos","Favorites"};
    static readonly string[] RegistryNames={"Desktop","Personal","{374DE290-123F-4565-9164-39C4925E467B}","My Pictures","My Music","My Video","Favorites"};
    const int Iterations=200000,HeaderLength=60,TagLength=32,ManifestLimit=192*1024*1024;static readonly byte[] Magic=Encoding.ASCII.GetBytes("DSKRLYM1");
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)] static extern int RegLoadAppKey(string file,out SafeRegistryHandle handle,int access,int options,int reserved);
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=ManifestLimit,RecursionLimit=128};}
    public static string Size(long bytes){return bytes>=1073741824?((double)bytes/1073741824).ToString("0.##")+" Gio":bytes>=1048576?((double)bytes/1048576).ToString("0.##")+" Mio":bytes+" octets";}
    public static List<UserMigrationProfile> Profiles(){
        var result=new List<UserMigrationProfile>();
        try{using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"))if(key!=null)foreach(string sid in key.GetSubKeyNames()){
            if(!sid.StartsWith("S-1-5-21-")||sid.EndsWith(".bak",StringComparison.OrdinalIgnoreCase))continue;
            try{using(var profile=key.OpenSubKey(sid)){string path=Environment.ExpandEnvironmentVariables(Convert.ToString(profile.GetValue("ProfileImagePath")));if(!System.IO.Directory.Exists(path))continue;result.Add(new UserMigrationProfile{Id=sid,Sid=sid,Name=Path.GetFileName(path),Root=Path.GetFullPath(path)});}}catch(UnauthorizedAccessException){}
        }}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}catch(IOException){}
        string current=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!result.Any(p=>String.Equals(p.Root,current,StringComparison.OrdinalIgnoreCase)))result.Add(new UserMigrationProfile{Id=WindowsIdentity.GetCurrent().User.Value,Sid=WindowsIdentity.GetCurrent().User.Value,Name=Environment.UserName,Root=current});
        return result.GroupBy(p=>p.Root,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).OrderBy(p=>p.Name).ToList();
    }
    static string ShellFolder(UserMigrationProfile profile,string name){
        const string sub=@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
        try{using(var user=Registry.Users.OpenSubKey(profile.Sid+"\\"+sub))if(user!=null)return Convert.ToString(user.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames));}catch(UnauthorizedAccessException){}
        try{SafeRegistryHandle handle;int status=RegLoadAppKey(Path.Combine(profile.Root,"NTUSER.DAT"),out handle,131097,1,0);if(status!=0){if(handle!=null)handle.Dispose();return null;}using(handle)using(var hive=RegistryKey.FromHandle(handle))using(var key=hive.OpenSubKey(sub))return key==null?null:Convert.ToString(key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames));}catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    public static string DestinationFolder(UserMigrationProfile profile,string kind){
        if(kind=="OutlookSignatures"){
            string roaming=ShellFolder(profile,"AppData");
            if(String.IsNullOrWhiteSpace(roaming))roaming=Path.Combine(profile.Root,"AppData","Roaming");
            else{roaming=roaming.Replace("%USERPROFILE%",profile.Root).Replace("%userprofile%",profile.Root).Replace("%USERNAME%",profile.Name).Replace("%SystemDrive%",Path.GetPathRoot(profile.Root).TrimEnd('\\'));if(roaming.Contains("%")||!Path.IsPathRooted(roaming))throw new IOException("Dossier AppData redirigé non résolu pour "+profile.Name);}
            return Path.Combine(roaming,"Microsoft","Signatures");
        }
        if(kind=="OutlookPst")return Path.Combine(DestinationFolder(profile,"Documents"),"DeskRelay-Outlook");
        int index=Array.IndexOf(FolderKinds,kind);
        if(index<0)return Path.Combine(profile.Root,"Documents","DeskRelay-Restauration");
        string configured=ShellFolder(profile,RegistryNames[index]);
        if(!String.IsNullOrWhiteSpace(configured)){
            configured=configured.Replace("%USERPROFILE%",profile.Root).Replace("%userprofile%",profile.Root).Replace("%USERNAME%",profile.Name).Replace("%SystemDrive%",Path.GetPathRoot(profile.Root).TrimEnd('\\'));
            if(configured.Contains("%"))throw new IOException("Chemin redirigé non résolu pour "+profile.Name+" / "+FolderLabels[index]+" : "+configured);
            if(Path.IsPathRooted(configured))return Path.GetFullPath(configured);
        }
        return Path.Combine(profile.Root,FolderNames[index]);
    }
    public static void AddIssue(List<string> issues,string text){if(issues.Count<20000)issues.Add(text);else if(issues.Count==20000)issues.Add("Bilan limité à 20 000 détails ; d'autres éléments peuvent être concernés.");}
    static bool Link(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
    public static void CheckRoot(string root){
        if(!Path.IsPathRooted(root))throw new IOException("Chemin absolu attendu.");string current=Path.GetFullPath(root);
        while(!String.IsNullOrWhiteSpace(current)){if((System.IO.Directory.Exists(current)||File.Exists(current))&&Link(current))throw new IOException("Lien, jonction ou dossier cloud non parcouru : "+current);var parent=Path.GetDirectoryName(current.TrimEnd(Path.DirectorySeparatorChar));if(parent==current)break;current=parent;}
    }
    internal static void CheckMigrationSource(string path,bool volumeRoot=false){
        string full=Path.GetFullPath(path).TrimEnd('\\');
        string drive=Path.GetPathRoot(full+"\\").TrimEnd('\\');
        if(String.Equals(full,drive,StringComparison.OrdinalIgnoreCase)&&!volumeRoot)throw new IOException("Choisissez un dossier précis sur "+drive+".");
        var excluded=new[]{Environment.GetFolderPath(Environment.SpecialFolder.Windows),Path.Combine(drive+"\\","Windows"),Path.Combine(drive+"\\","Windows.old"),Path.Combine(drive+"\\","Recovery"),Path.Combine(drive+"\\","System Volume Information"),Path.Combine(drive+"\\","$Recycle.Bin"),Path.Combine(drive+"\\","Boot"),Path.Combine(drive+"\\","EFI"),Path.Combine(drive+"\\","$WinREAgent"),Path.Combine(drive+"\\","$WINDOWS.~BT"),Path.Combine(drive+"\\","$WINDOWS.~WS")};
        if(excluded.Any(root=>root.Length>0&&(String.Equals(full,root,StringComparison.OrdinalIgnoreCase)||full.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))))
            throw new IOException("Dossier système exclu : "+full);
    }
    internal static bool IsPrivateSystemFile(string path){
        string name=Path.GetFileName(path);
        return name.StartsWith("NTUSER.DAT",StringComparison.OrdinalIgnoreCase)||name.StartsWith("UsrClass.dat",StringComparison.OrdinalIgnoreCase)||
            new[]{"pagefile.sys","swapfile.sys","hiberfil.sys","bootmgr","bootnxt","bootsect.bak","DumpStack.log","DumpStack.log.tmp","Login Data","Login Data For Account","Cookies","Cookies-journal","Web Data"}.Contains(name,StringComparer.OrdinalIgnoreCase)||
            Path.GetExtension(name).Equals(".ost",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool IsPrivateSystemDirectory(string path){
        string value=path.Replace('/','\\').TrimEnd('\\');
        return new[]{@"\Microsoft\Credentials",@"\Microsoft\Protect",@"\Microsoft\Crypto",@"\Microsoft\Vault",@"\Microsoft\TokenBroker",@"\Microsoft\Ngc",@"\AppData\Local\Temp",@"\Microsoft\OneAuth",@"\Microsoft\IdentityCache",@"\Start Menu\Programs\Startup"}.Any(suffix=>value.EndsWith(suffix,StringComparison.OrdinalIgnoreCase));
    }
    public static void CheckRelative(string relative,bool directory){
        if(directory&&relative=="")return;
        if(String.IsNullOrWhiteSpace(relative)||relative.IndexOf('\\')>=0||Path.IsPathRooted(relative))throw new IOException("Chemin d'archive invalide.");
        foreach(string part in relative.Split('/')){
            if(part.Length==0||part=="."||part==".."||part.EndsWith(".")||part.EndsWith(" ")||part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)throw new IOException("Chemin d'archive interdit : "+relative);
            string device=part.Split('.')[0].ToUpperInvariant();if(new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(device))throw new IOException("Nom réservé dans l'archive.");
        }
    }
    static string Under(string root,string relative,bool directory){
        CheckRelative(relative,directory);string fullRoot=Path.GetFullPath(root).TrimEnd('\\')+"\\";string result=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));
        if(!String.Equals(result.TrimEnd('\\'),fullRoot.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)&&!result.StartsWith(fullRoot,StringComparison.OrdinalIgnoreCase))throw new IOException("Chemin hors du dossier destinataire.");CheckRoot(root);CheckRoot(Path.GetDirectoryName(result));return result;
    }
    public static UserMigrationManifest Scan(List<UserMigrationProfile> profiles,List<UserMigrationFolder> folders,CancellationToken token,IProgress<string> progress){
        if(folders.Any(f=>f.Kind=="OutlookSearch"||f.Kind=="OutlookSearchSignatures"))return OutlookMigration.Scan(profiles,folders,token,progress);
        return ScanFolders(profiles,folders,token,progress);
    }
    public static UserMigrationManifest ScanWorkstation(List<UserMigrationProfile> profiles,List<UserMigrationFolder> folders,bool includeOutlook,CancellationToken token,IProgress<string> progress){
        UserMigrationManifest outlook=null;
        if(includeOutlook){
            if(progress!=null)progress.Report("Recherche des PST et signatures Outlook…");
            var outlookChoices=profiles.SelectMany(p=>new[]{"OutlookSearch","OutlookSearchSignatures"}.Select(kind=>new UserMigrationFolder{ProfileId=p.Id,Kind=kind})).ToList();
            outlook=OutlookMigration.Scan(profiles,outlookChoices,token,progress);
            foreach(var folder in folders){
                if(folder.ExcludedRoots==null)folder.ExcludedRoots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var signatures in outlook.Folders.Where(f=>f.Kind=="OutlookSignatures"))folder.ExcludedRoots.Add(signatures.Source.TrimEnd('\\'));
            }
        }
        if(progress!=null)progress.Report("Analyse des profils, données et dossiers applicatifs sélectionnés…");
        if(folders.Count==0&&outlook!=null)return outlook;
        var plan=ScanFolders(profiles,folders,token,progress,outlook!=null);
        if(outlook==null)return plan;
        var known=new HashSet<string>(outlook.Files.Where(f=>!f.Directory).Select(f=>f.Source),StringComparer.OrdinalIgnoreCase);
        plan.Files.RemoveAll(f=>!f.Directory&&known.Contains(f.Source));
        plan.Folders.AddRange(outlook.Folders);plan.Files.AddRange(outlook.Files);
        if(plan.Files.Count>500000)throw new IOException("Limite de 500 000 éléments dépassée. Réduisez la sélection.");
        foreach(string issue in outlook.Issues)AddIssue(plan.Issues,issue);
        plan.OutlookNotes=outlook.OutlookNotes;
        return plan;
    }
    static UserMigrationManifest ScanFolders(List<UserMigrationProfile> profiles,List<UserMigrationFolder> folders,CancellationToken token,IProgress<string> progress,bool allowEmpty=false){
        if(profiles.Count==0||folders.Count==0)throw new Exception("Choisissez au moins un profil et un dossier.");
        var manifest=new UserMigrationManifest{Version=1,Computer=Environment.MachineName,CreatedUtc=DateTime.UtcNow.ToString("o"),Profiles=profiles,Folders=new List<UserMigrationFolder>(),Files=new List<UserMigrationFile>(),Issues=new List<string>()};
        foreach(var folder in folders){
            token.ThrowIfCancellationRequested();if(!profiles.Any(p=>p.Id==folder.ProfileId))throw new Exception("Profil de dossier inconnu.");
            try{bool rootFiles=folder.Kind=="RootFiles";CheckMigrationSource(folder.Source,rootFiles);CheckRoot(folder.Source);if(!System.IO.Directory.Exists(folder.Source)){AddIssue(manifest.Issues,"Dossier absent : "+folder.Source);continue;}manifest.Folders.Add(folder);var stack=new Stack<string>();stack.Push(folder.Source);
                while(stack.Count>0){token.ThrowIfCancellationRequested();string current=stack.Pop();try{if(folder.ExcludedRoots!=null&&folder.ExcludedRoots.Contains(current.TrimEnd('\\'))||IsPrivateSystemDirectory(current))continue;if(Link(current)){AddIssue(manifest.Issues,"Lien / jonction ignoré : "+current);continue;}string relative=current.Length==folder.Source.Length?"":current.Substring(folder.Source.TrimEnd('\\').Length+1).Replace('\\','/');CheckRelative(relative,true);manifest.Files.Add(new UserMigrationFile{FolderId=folder.Id,Relative=relative,Directory=true});
                    if(!rootFiles)foreach(string child in System.IO.Directory.GetDirectories(current))stack.Push(child);
                    foreach(string path in System.IO.Directory.GetFiles(current)){
                        token.ThrowIfCancellationRequested();try{if(IsPrivateSystemFile(path))continue;if(Link(path)){AddIssue(manifest.Issues,"Lien ou fichier cloud ignoré : "+path);continue;}if((File.GetAttributes(path)&FileAttributes.Offline)!=0){AddIssue(manifest.Issues,"Fichier non disponible localement ignoré : "+path);continue;}var info=new FileInfo(path);string rel=path.Substring(folder.Source.TrimEnd('\\').Length+1).Replace('\\','/');CheckRelative(rel,false);manifest.Files.Add(new UserMigrationFile{FolderId=folder.Id,Relative=rel,Length=info.Length,ModifiedUtc=info.LastWriteTimeUtc.Ticks,Source=path});}catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException))throw;AddIssue(manifest.Issues,"Non analysé : "+path+" — "+ex.Message);}
                    }
                }catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException))throw;AddIssue(manifest.Issues,"Dossier non analysé : "+current+" — "+ex.Message);}
                if(manifest.Files.Count>500000)throw new Exception("Limite de 500 000 éléments dépassée. Réduisez la sélection.");
                }
            }catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException))throw;AddIssue(manifest.Issues,"Dossier inaccessible : "+folder.Source+" — "+ex.Message);}
            if(progress!=null)progress.Report("Analyse : "+manifest.Files.Count(f=>!f.Directory)+" fichier(s) • "+Size(manifest.Files.Where(f=>!f.Directory).Sum(f=>f.Length)));
        }
        if(manifest.Folders.Count==0&&!allowEmpty)throw new Exception("Aucun dossier lisible dans la sélection. Vérifiez les accès et les chemins redirigés.");return manifest;
    }
    static string Stage(string parent){
        string path=Path.Combine(parent,"DeskRelay-migration-"+Guid.NewGuid().ToString("N"));var security=new DirectorySecurity();security.SetAccessRuleProtection(true,false);var inherit=InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit;
        security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User,FileSystemRights.FullControl,inherit,PropagationFlags.None,AccessControlType.Allow));security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),FileSystemRights.FullControl,inherit,PropagationFlags.None,AccessControlType.Allow));System.IO.Directory.CreateDirectory(path,security);return path;
    }
    public static void CleanStage(string stage){if(String.IsNullOrWhiteSpace(stage))return;try{if(!Path.GetFileName(stage).StartsWith("DeskRelay-migration-")||Link(stage))return;foreach(string name in new[]{"payload.zip","restored.zip"}){string path=Path.Combine(stage,name);if(File.Exists(path))File.Delete(path);}System.IO.Directory.Delete(stage,false);}catch(IOException){}catch(UnauthorizedAccessException){}}
    static string EntryName(UserMigrationFile file){return "data/"+file.FolderId+"/"+file.Relative;}
    static string CopyHash(Stream input,Stream output,CancellationToken token,out long length){
        using(var hash=SHA256.Create()){byte[] buffer=new byte[131072];length=0;int read;while((read=input.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();if(output!=null)output.Write(buffer,0,read);hash.TransformBlock(buffer,0,read,buffer,0);length+=read;}hash.TransformFinalBlock(new byte[0],0,0);return BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant();}
    }
    static byte[] RandomBytes(int n){var bytes=new byte[n];using(var random=RandomNumberGenerator.Create())random.GetBytes(bytes);return bytes;}
    static byte[] Keys(string password,byte[] salt){if(String.IsNullOrEmpty(password)||password.Length<12)throw new Exception("Choisissez un mot de passe d'au moins 12 caractères pour l'archive.");using(var derive=new Rfc2898DeriveBytes(password,salt,Iterations))return derive.GetBytes(64);}
    static byte[] Mac(Stream stream,long length,byte[] key,CancellationToken token){
        using(var hmac=new HMACSHA256(key)){byte[] buffer=new byte[131072];stream.Position=0;while(length>0){token.ThrowIfCancellationRequested();int read=stream.Read(buffer,0,(int)Math.Min(buffer.Length,length));if(read==0)throw new IOException("Archive tronquée.");hmac.TransformBlock(buffer,0,read,buffer,0);length-=read;}hmac.TransformFinalBlock(new byte[0],0,0);return hmac.Hash;}
    }
    static void Copy(Stream source,Stream destination,CancellationToken token){byte[] buffer=new byte[131072];int count;while((count=source.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();destination.Write(buffer,0,count);}}
    static void Encrypt(string zip,string output,string password,CancellationToken token){
        byte[] salt=RandomBytes(32),iv=RandomBytes(16),keys=Keys(password,salt);try{
            using(var target=new FileStream(output,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                target.Write(Magic,0,8);byte[] iterations=BitConverter.GetBytes(Iterations);target.Write(iterations,0,4);target.Write(salt,0,salt.Length);target.Write(iv,0,iv.Length);
                using(var aes=Aes.Create()){aes.KeySize=256;aes.Key=keys.Take(32).ToArray();aes.IV=iv;aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;using(var crypto=new CryptoStream(new LeaveOpenStream(target),aes.CreateEncryptor(),CryptoStreamMode.Write))using(var input=File.OpenRead(zip)){Copy(input,crypto,token);crypto.FlushFinalBlock();}}
                target.Flush();long size=target.Length;byte[] tag=Mac(target,size,keys.Skip(32).ToArray(),token);target.Position=size;target.Write(tag,0,tag.Length);target.Flush(true);
            }
            using(var check=File.OpenRead(output)){
                VerifyTag(check,keys,token);
            }
        }finally{Array.Clear(keys,0,keys.Length);}
    }
    sealed class LeaveOpenStream : Stream {
        readonly Stream inner;public LeaveOpenStream(Stream stream){inner=stream;}public override bool CanRead{get{return inner.CanRead;}}public override bool CanWrite{get{return inner.CanWrite;}}public override bool CanSeek{get{return false;}}public override long Length{get{return inner.Length;}}public override long Position{get{return inner.Position;}set{throw new NotSupportedException();}}public override void Flush(){inner.Flush();}public override int Read(byte[] b,int o,int n){return inner.Read(b,o,n);}public override void Write(byte[] b,int o,int n){inner.Write(b,o,n);}public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}public override void SetLength(long n){throw new NotSupportedException();}
    }
    sealed class LimitedReadStream : Stream {
        readonly Stream inner;long remaining;public LimitedReadStream(Stream stream,long length){inner=stream;remaining=length;}public override bool CanRead{get{return true;}}public override bool CanSeek{get{return false;}}public override bool CanWrite{get{return false;}}public override long Length{get{throw new NotSupportedException();}}public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}public override int Read(byte[] b,int o,int n){if(remaining==0)return 0;int read=inner.Read(b,o,(int)Math.Min(n,remaining));if(read==0)throw new IOException("Archive tronquée.");remaining-=read;return read;}public override void Flush(){}public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}public override void SetLength(long n){throw new NotSupportedException();}public override void Write(byte[] b,int o,int n){throw new NotSupportedException();}
    }
    static void VerifyTag(FileStream input,byte[] keys,CancellationToken token){
        if(input.Length<HeaderLength+TagLength+16)throw new IOException("Archive invalide ou tronquée.");
        long signedLength=input.Length-TagLength;
        byte[] actual=Mac(input,signedLength,keys.Skip(32).ToArray(),token),expected=new byte[TagLength];
        int total=0;
        while(total<expected.Length){
            int n=input.Read(expected,total,expected.Length-total);
            if(n==0)throw new IOException("Signature tronquée.");
            total+=n;
        }
        int difference=0;
        for(int i=0;i<TagLength;i++)difference|=actual[i]^expected[i];
        if(difference!=0)throw new CryptographicException("Mot de passe incorrect ou archive endommagée. Aucun fichier n'a été restauré.");
    }
    public static UserMigrationResult Backup(UserMigrationManifest plan,string output,string password,CancellationToken token,IProgress<string> progress){
        if(plan.Folders.Any(f=>f.Kind.StartsWith("Outlook",StringComparison.Ordinal)))OutlookMigration.RequireClosed();
        if(!plan.Files.Any(f=>!f.Directory))throw new IOException("Aucun fichier transférable dans la sélection. Consultez l’analyse des dossiers.");
        if(File.Exists(output))throw new IOException("Choisissez un nouveau fichier d'archive : aucun fichier existant ne sera remplacé.");string full=Path.GetFullPath(output),parent=Path.GetDirectoryName(full);CheckRoot(parent);
        long required=MigrationPlan.Describe(plan).RequiredBytes;string driveRoot=Path.GetPathRoot(full);if(driveRoot.Length==3){var drive=new DriveInfo(driveRoot);if(drive.AvailableFreeSpace<required)throw new IOException("Espace libre insuffisant. Prévoir environ "+Size(required)+" pour l'archive et sa préparation temporaire.");}
        string stage=Stage(parent),zipPath=Path.Combine(stage,"payload.zip"),partial=full+"."+Guid.NewGuid().ToString("N")+".partial";var result=new UserMigrationResult();
        try{
            var written=new List<UserMigrationFile>();using(var zip=ZipFile.Open(zipPath,ZipArchiveMode.Create))foreach(var file in plan.Files){
                token.ThrowIfCancellationRequested();if(file.Directory){written.Add(file);continue;}ZipArchiveEntry entry=null;
                try{CheckRoot(file.Source);using(var input=new FileStream(file.Source,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    var info=new FileInfo(file.Source);if(info.Length!=file.Length||info.LastWriteTimeUtc.Ticks!=file.ModifiedUtc)throw new IOException("Le fichier a changé depuis l'analyse ; relancez une sauvegarde après fermeture des applications.");
                    entry=zip.CreateEntry(EntryName(file),CompressionLevel.Optimal);using(var destination=entry.Open()){long length;file.Sha256=CopyHash(input,destination,token,out length);if(length!=file.Length)throw new IOException("Taille du fichier modifiée.");}
                }written.Add(file);result.Copied++;result.Bytes+=file.Length;
                }catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException))throw;if(entry!=null)throw new IOException("Erreur pendant l'écriture de l'archive. Aucune archive finale n'a été publiée.",ex);result.Failed++;AddIssue(result.Details,"Non sauvegardé : "+file.Source+" — "+ex.Message);}
                if(progress!=null&&(result.Copied%20==0))progress.Report("Sauvegarde : "+result.Copied+" fichier(s) • "+Size(result.Bytes));
            }
            if(result.Copied==0)throw new IOException("Aucun fichier sauvegardé. Vérifiez les accès aux fichiers avant de réessayer.");
            plan.Files=written;foreach(string issue in plan.Issues)AddIssue(result.Details,issue);result.Failed+=plan.Issues.Count;
            plan.Issues=result.Details.ToList();using(var zip=ZipFile.Open(zipPath,ZipArchiveMode.Update)){var manifest=zip.CreateEntry("manifest.json",CompressionLevel.Optimal);using(var writer=new StreamWriter(manifest.Open(),new UTF8Encoding(false)))writer.Write(Json().Serialize(plan));}
            using(var validation=ZipFile.OpenRead(zipPath))ValidateManifest(plan,validation);
            if(progress!=null)progress.Report("Chiffrement et protection de l'archive…");Encrypt(zipPath,partial,password,token);token.ThrowIfCancellationRequested();File.Move(partial,full);result.Archive=full;AddIssue(result.Details,"Archive chiffrée AES-256, intégrité vérifiée par relecture HMAC-SHA256. Conservez son mot de passe.");if(!String.IsNullOrWhiteSpace(plan.OutlookNotes))result.Details.Add("\r\n"+plan.OutlookNotes);return result;
        }finally{if(File.Exists(partial))File.Delete(partial);CleanStage(stage);}
    }
    public static UserMigrationArchive OpenArchive(string archive,string password,CancellationToken token,IProgress<string> progress){
        string stage=Stage(Path.GetTempPath()),zip=Path.Combine(stage,"restored.zip");byte[] keys=null;try{
            if(progress!=null)progress.Report("Vérification du mot de passe et de l'intégrité de l'archive…");
            using(var input=new FileStream(archive,FileMode.Open,FileAccess.Read,FileShare.Read)){
                string tempRoot=Path.GetPathRoot(stage);if(tempRoot.Length==3&&new DriveInfo(tempRoot).AvailableFreeSpace<input.Length)throw new IOException("Espace temporaire insuffisant pour ouvrir l'archive : prévoir au moins "+Size(input.Length)+" sur "+tempRoot);
                if(input.Length<HeaderLength+TagLength+16)throw new IOException("Archive DeskRelay invalide ou tronquée.");byte[] header=new byte[HeaderLength];int offset=0;while(offset<header.Length){int read=input.Read(header,offset,header.Length-offset);if(read==0)throw new IOException("En-tête incomplet.");offset+=read;}
                if(!header.Take(8).SequenceEqual(Magic)||BitConverter.ToInt32(header,8)!=Iterations)throw new IOException("Format d'archive non pris en charge.");keys=Keys(password,header.Skip(12).Take(32).ToArray());long signedLength=input.Length-TagLength;VerifyTag(input,keys,token);
                input.Position=HeaderLength;using(var aes=Aes.Create()){aes.Key=keys.Take(32).ToArray();aes.IV=header.Skip(44).Take(16).ToArray();aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;using(var crypto=new CryptoStream(new LimitedReadStream(input,signedLength-HeaderLength),aes.CreateDecryptor(),CryptoStreamMode.Read))using(var output=new FileStream(zip,FileMode.CreateNew,FileAccess.Write,FileShare.None))Copy(crypto,output,token);}
            }
            UserMigrationManifest manifest;using(var payload=ZipFile.OpenRead(zip)){var item=payload.GetEntry("manifest.json");if(item==null||item.Length>ManifestLimit)throw new IOException("Descriptif de migration absent ou trop volumineux.");using(var reader=new StreamReader(item.Open(),new UTF8Encoding(false,true)))manifest=Json().Deserialize<UserMigrationManifest>(reader.ReadToEnd());ValidateManifest(manifest,payload);}
            return new UserMigrationArchive{Manifest=manifest,ZipPath=zip,Stage=stage};
        }catch{CleanStage(stage);throw;}finally{if(keys!=null)Array.Clear(keys,0,keys.Length);}
    }
    public static void ValidateManifest(UserMigrationManifest manifest,ZipArchive zip){
        if(manifest==null||manifest.Version!=1||manifest.Profiles==null||manifest.Folders==null||manifest.Files==null||manifest.Profiles.Any(p=>p==null||String.IsNullOrWhiteSpace(p.Id))||manifest.Folders.Any(f=>f==null||String.IsNullOrWhiteSpace(f.Id))||manifest.Files.Any(f=>f==null))throw new IOException("Descriptif de migration invalide.");
        if(manifest.Files.Count>500000||manifest.Profiles.Select(p=>p.Id).Distinct().Count()!=manifest.Profiles.Count||manifest.Folders.Select(f=>f.Id).Distinct().Count()!=manifest.Folders.Count)throw new IOException("Éléments en double ou archive trop volumineuse.");
        foreach(var folder in manifest.Folders){Guid id;if(!manifest.Profiles.Any(p=>p.Id==folder.ProfileId)||!Guid.TryParseExact(folder.Id,"N",out id))throw new IOException("Dossier de migration invalide.");if(!FolderKinds.Contains(folder.Kind)&&!new[]{"Custom","ProfileTree","RootFiles","OutlookPst","OutlookSignatures"}.Contains(folder.Kind))throw new IOException("Type de dossier non pris en charge.");}
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var expected=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"manifest.json"};
        var foldersById=manifest.Folders.ToDictionary(f=>f.Id,StringComparer.Ordinal);
        foreach(var file in manifest.Files){
            UserMigrationFolder folder;if(!foldersById.TryGetValue(file.FolderId,out folder))throw new IOException("Dossier inconnu dans le descriptif.");
            CheckRelative(file.Relative,file.Directory);if(!names.Add(file.FolderId+"/"+file.Relative))throw new IOException("Chemin en double dans le descriptif.");
            if(folder.Kind=="ProfileTree"){
                string relative=file.Relative;int separator=relative.IndexOf('/');
                while(separator>=0){if(IsPrivateSystemDirectory("/"+relative.Substring(0,separator)))throw new IOException("Emplacement protégé présent dans le profil archivé.");separator=relative.IndexOf('/',separator+1);}
                if(file.Directory?IsPrivateSystemDirectory("/"+relative):IsPrivateSystemFile(relative))throw new IOException("Élément protégé présent dans le profil archivé.");
            }
            if(folder.Kind=="RootFiles"&&(file.Directory?file.Relative.Length!=0:file.Relative.Contains("/")))throw new IOException("Arborescence inattendue pour les fichiers à la racine.");
            if(file.Directory)continue;
            if(folder.Kind=="OutlookPst"&&!file.Relative.EndsWith(".pst",StringComparison.OrdinalIgnoreCase))throw new IOException("Un dossier PST ne peut contenir que des fichiers PST.");
            if(file.Length<0||file.ModifiedUtc<0||file.ModifiedUtc>DateTime.MaxValue.Ticks||file.Sha256==null||file.Sha256.Length!=64||file.Sha256.Any(c=>!Uri.IsHexDigit(c)))throw new IOException("Métadonnées de fichier invalides.");string name=EntryName(file);var entry=zip.GetEntry(name);if(entry==null||entry.Length!=file.Length)throw new IOException("Fichier absent ou taille incorrecte : "+file.Relative);expected.Add(name);
        }
        if(zip.Entries.Count()!=expected.Count||zip.Entries.Any(e=>!expected.Contains(e.FullName))||zip.Entries.Select(e=>e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=zip.Entries.Count())throw new IOException("Contenu inattendu ou chemins en double dans l'archive.");
    }
    public static UserMigrationResult Restore(UserMigrationArchive archive,Dictionary<string,string> targets,CancellationToken token,IProgress<string> progress){
        if(archive.Manifest.Folders.Any(f=>targets.ContainsKey(f.Id)&&f.Kind.StartsWith("Outlook",StringComparison.Ordinal)))OutlookMigration.RequireClosed();
        if(targets.Count==0)throw new Exception("Associez au moins un ancien profil à un profil destinataire.");
        var selected=archive.Manifest.Files.Where(f=>targets.ContainsKey(f.FolderId)).ToList();if(selected.Count==0)throw new Exception("Aucun dossier choisi à restaurer.");
        var required=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);var targetPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var file in selected){string path=Under(targets[file.FolderId],file.Relative,file.Directory);if(!targetPaths.Add(path))throw new IOException("Deux éléments aboutissent au même chemin destinataire. Choisissez des dossiers et profils distincts.");if(!file.Directory&&!File.Exists(path)){string drive=Path.GetPathRoot(path);if(!required.ContainsKey(drive))required[drive]=0;required[drive]=checked(required[drive]+file.Length);}}
        foreach(var need in required)if(need.Key.Length==3&&new DriveInfo(need.Key).AvailableFreeSpace<need.Value)throw new IOException("Espace libre insuffisant sur "+need.Key+" : "+Size(need.Value)+" nécessaires pour les fichiers sélectionnés.");
        var result=new UserMigrationResult();try{using(var zip=ZipFile.OpenRead(archive.ZipPath))foreach(var file in selected){
            token.ThrowIfCancellationRequested();string target=Under(targets[file.FolderId],file.Relative,file.Directory),temp=null;
            try{if(file.Directory){System.IO.Directory.CreateDirectory(target);CheckRoot(target);continue;}if(File.Exists(target)||System.IO.Directory.Exists(target)){
                    CheckRoot(target);
                    bool same=false;
                    if(File.Exists(target)&&new FileInfo(target).Length==file.Length){
                        using(var existing=File.OpenRead(target)){
                            long length;
                            string digest=CopyHash(existing,null,token,out length);
                            same=length==file.Length&&String.Equals(digest,file.Sha256,StringComparison.OrdinalIgnoreCase);
                        }
                    }
                    result.Existing++;
                    if(same)result.Identical++;
                    else {
                        result.Conflicts++;
                        AddIssue(result.Details,"Conflit — original conservé, à comparer : "+target);
                    }
                    continue;
                }string parent=Path.GetDirectoryName(target);System.IO.Directory.CreateDirectory(parent);CheckRoot(parent);temp=Path.Combine(parent,".deskrelay-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var input=zip.GetEntry(EntryName(file)).Open())using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){long length;string hash=CopyHash(input,output,token,out length);if(length!=file.Length||!String.Equals(hash,file.Sha256,StringComparison.OrdinalIgnoreCase))throw new IOException("Vérification SHA-256 échouée.");output.Flush(true);}
                CheckRoot(parent);File.SetLastWriteTimeUtc(temp,new DateTime(file.ModifiedUtc,DateTimeKind.Utc));File.Move(temp,target);temp=null;result.Copied++;result.Bytes+=file.Length;
            }catch(Exception ex){if(!(ex is IOException||ex is UnauthorizedAccessException||ex is InvalidDataException))throw;result.Failed++;AddIssue(result.Details,"Non restauré : "+target+" — "+ex.Message);}finally{if(temp!=null&&File.Exists(temp))File.Delete(temp);}
            if(progress!=null&&(result.Copied+result.Existing+result.Failed)%20==0)progress.Report("Restauration : "+result.Copied+" fichier(s), "+result.Existing+" déjà présent(s), "+result.Failed+" erreur(s)");
        }}catch(OperationCanceledException){result.Cancelled=true;}
        if(archive.Manifest.Issues!=null&&archive.Manifest.Issues.Count>0){AddIssue(result.Details,"\r\nÉLÉMENTS NON SAUVEGARDÉS SUR L'ANCIEN POSTE");foreach(string issue in archive.Manifest.Issues)AddIssue(result.Details,issue);}
        if(!String.IsNullOrWhiteSpace(archive.Manifest.OutlookNotes))result.Details.Add("\r\n"+archive.Manifest.OutlookNotes+"\r\nPST restaurés dans Documents\\DeskRelay-Outlook (un sous-dossier par fichier). Ouvrez-les dans Outlook et reconnectez les comptes. Signatures locales restaurées dans AppData\\Roaming\\Microsoft\\Signatures ; fichiers existants conservés.");
        if(archive.Manifest.Inventory!=null)AddIssue(result.Details,archive.Manifest.Inventory.Report());
        return result;
    }
}
