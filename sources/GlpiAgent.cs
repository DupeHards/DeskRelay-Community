using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

public sealed class GlpiResult {
    public string State {get;set;}
    public string Version {get;set;}
    public string Detail {get;set;}
}
public static class GlpiAgentEngine {
    public static string Target(string value){
        value=(value??"").Trim();
        if(value=="."||!Regex.IsMatch(value,@"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*\z")||value.Length>253)throw new ArgumentException("Indiquez un nom DNS, une IPv4 ou localhost.");
        IPAddress ip;if(IPAddress.TryParse(value,out ip)&&(ip.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||ip.ToString()!=value))throw new ArgumentException("Utilisez une adresse IPv4 complète.");
        return value.ToLowerInvariant();
    }
    public const string TemplateName="GlpiTemplate.vbs";
    public static byte[] SiteScript(string tag){
        using(var input=typeof(MainForm).Assembly.GetManifestResourceStream(TemplateName))
        using(var buffer=new MemoryStream()){if(input==null)throw new InvalidDataException("Modèle GLPI absent de l’exécutable.");input.CopyTo(buffer);var bytes=buffer.ToArray();if(Encoding.ASCII.GetString(bytes).Contains("glpi.example.invalid"))throw new InvalidOperationException("Configurez le serveur GLPI et recompilez.");return PrepareTemplate(bytes,tag);}
    }
    public static string Tag(string value){
        value=(value??"").Trim();
        if(!Regex.IsMatch(value,@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,79}\z"))throw new ArgumentException("Tag GLPI : 1 à 80 caractères (lettres, chiffres, point, tiret ou underscore). Exemple : SITE_EXEMPLE.");
        return value;
    }
    public static byte[] PrepareTemplate(byte[] data,string tag){
        tag=Tag(tag);if(data==null||data.Length==0||data.Length>256*1024)throw new InvalidDataException("Taille du VBS invalide.");
        Encoding encoding=new UTF8Encoding(false,true);int offset=0;
        if(data.Length>=3&&data[0]==239&&data[1]==187&&data[2]==191)offset=3;
        else if(data.Length>=2&&data[0]==255&&data[1]==254){encoding=new UnicodeEncoding(false,true,true);offset=2;}
        else if(data.Length>=2&&data[0]==254&&data[1]==255){encoding=new UnicodeEncoding(true,true,true);offset=2;}
        string text;try{text=encoding.GetString(data,offset,data.Length-offset);}catch(DecoderFallbackException){if(offset!=0)throw;encoding=Encoding.GetEncoding(1252);text=encoding.GetString(data);}
        if(text.IndexOf('\0')>=0)throw new InvalidDataException("Le VBS est illisible ou contient des octets nuls.");
        var lines=Regex.Matches(text,@"(?im)^[ \t]*SetupOptions[ \t]*=[ \t]*""(?<options>[^""\r\n]*)""[ \t]*\r?$");
        if(lines.Count!=1)throw new InvalidDataException("Le VBS doit contenir exactement une ligne SetupOptions entre guillemets.");
        var options=lines[0].Groups["options"];
        var tags=Regex.Matches(options.Value,@"(?i)(?:^|[ \t])TAG=(?<value>[^ \t]+)");
        if(tags.Count!=1)throw new InvalidDataException("La ligne SetupOptions doit contenir exactement une option TAG=.");
        var old=tags[0].Groups["value"];Tag(old.Value);
        int start=options.Index+old.Index;text=text.Remove(start,old.Length).Insert(start,tag);
        using(var stream=new MemoryStream()){stream.Write(data,0,offset);var body=encoding.GetBytes(text);stream.Write(body,0,body.Length);return stream.ToArray();}
    }
    public static async Task<GlpiResult> Run(string target,bool https,byte[] preparedScript){
        bool install=preparedScript!=null;target=Target(target);
        IPAddress ip;if(!https&&IPAddress.TryParse(target,out ip))return new GlpiResult{State="Non vérifiable",Detail="Utilisez le nom DNS pour Kerberos ou WinRM HTTPS pour une adresse IP avec certificat valide."};
        if(install)WindowsMaintenance.RequireAdmin();
        string script;using(var stream=typeof(MainForm).Assembly.GetManifestResourceStream("GlpiAgent.ps1"))using(var reader=new StreamReader(stream))script=reader.ReadToEnd();
        var json=new JavaScriptSerializer();
        var settings=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(script))){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=Environment.SystemDirectory
        };
        using(var process=Process.Start(settings)){
            var output=process.StandardOutput.ReadToEndAsync();var errors=process.StandardError.ReadToEndAsync();
            // ASCII JSON survives the Windows PowerShell stdin code page.
            string input=json.Serialize(new{Mode=install?"install":"check",Target=target,Https=https,Template=install?Convert.ToBase64String(preparedScript):null});
            var ascii=new StringBuilder();foreach(char c in input)if(c>127)ascii.Append("\\u").Append(((int)c).ToString("x4"));else ascii.Append(c);
            process.StandardInput.Write(ascii.ToString());process.StandardInput.Close();
            if(!install&&await Task.WhenAny(output,Task.Delay(40000))!=output){
                try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}
                return new GlpiResult{State="Non vérifiable",Detail="Délai de vérification dépassé (40 s)."};
            }
            string data=await output;string error=await errors;
            await Task.Run(()=>process.WaitForExit());
            if(process.ExitCode!=0)throw new InvalidOperationException("PowerShell : "+error.Trim());
            return json.Deserialize<GlpiResult>(data.Trim().TrimStart('\uFEFF'));
        }
    }
}
