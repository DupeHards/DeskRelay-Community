#nullable enable
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace DeskRelay.Agent;

sealed class Relay(string root)
{
    public const int Limit=2*1024*1024;
    public string FileAt(string name)=>Path.Combine(root,name);
    public void Write(string name,byte[] content){
        var path=FileAt(name);
        string temp=path+".tmp";
        using(var file=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)){
            file.Write(content);
            file.Flush(true);
        }
        File.Move(temp,path,true);
    }
    public Guid Identity(){
        const string name="device.id";
        if(!File.Exists(FileAt(name)))Write(name,Encoding.ASCII.GetBytes(Guid.NewGuid().ToString("D")));
        return Guid.Parse(File.ReadAllText(FileAt(name)));
    }
    public string[] Pending()=>Directory.GetFiles(root,"*.snapshot").Order(StringComparer.Ordinal).ToArray();
    public static string Scope(Policy p)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new{p.Endpoint,p.Site,p.Group,p.Software})));
    public int Trim(Policy p){
        int dropped=0;
        var scope=Scope(p);
        foreach(var path in Pending()){
            if(!Path.GetFileName(path).Contains("-"+scope+"-",StringComparison.Ordinal) || new FileInfo(path).Length>Limit){
                File.Delete(path); dropped++;
            }
        }
        var pending=Pending();
        foreach(var path in pending.Take(Math.Max(0,pending.Length-p.Capacity))){File.Delete(path);dropped++;}
        return dropped;
    }
    public int Enqueue(Policy p,Snapshot value){
        var bytes=JsonSerializer.SerializeToUtf8Bytes(value,Snapshot.Json);
        if(bytes.Length>Limit)throw new InvalidDataException("Inventory too large");
        Write($"{value.Machine.CapturedUtc.Ticks:D19}-{Scope(p)}-{value.Id:N}.snapshot",bytes);
        return Trim(p);
    }
    public async Task Drain(Policy p,Func<Guid,byte[],CancellationToken,Task<bool>> send,CancellationToken cancel){
        if(!p.Enabled || p.Endpoint=="")return;
        foreach(var path in Pending().Take(8)){
            cancel.ThrowIfCancellationRequested();
            var name=Path.GetFileNameWithoutExtension(path);
            if(!name.Contains("-"+Scope(p)+"-",StringComparison.Ordinal))continue;
            var id=Guid.ParseExact(name.Split('-')[^1],"N");
            var data=await File.ReadAllBytesAsync(path,cancel);
            if(!await send(id,data,cancel))throw new HttpRequestException("Acknowledgement missing");
            File.Delete(path);
        }
    }
}

sealed class Transport : IDisposable
{
    readonly X509Certificate2 certificate;
    readonly HttpClient client;
    public Transport(Policy p){
        p.Validate();
        using var store=new X509Store(StoreName.My,StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly);
        certificate=store.Certificates.Find(X509FindType.FindByThumbprint,p.Thumbprint,true)
            .OfType<X509Certificate2>().FirstOrDefault(c=>c.HasPrivateKey)
            ??throw new CryptographicException("No valid machine certificate");
        var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=false,
            CheckCertificateRevocationList=true,ClientCertificateOptions=ClientCertificateOption.Manual};
        handler.ClientCertificates.Add(certificate);
        client=new HttpClient(handler){BaseAddress=new Uri(p.Endpoint),Timeout=TimeSpan.FromSeconds(25)};
    }
    public async Task<bool> Send(Guid id,byte[] data,CancellationToken cancel){
        using var request=new HttpRequestMessage(HttpMethod.Post,client.BaseAddress);
        request.Headers.Add("Idempotency-Key",id.ToString("D"));
        request.Content=new ByteArrayContent(data);
        request.Content.Headers.ContentType=new("application/json");
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);
        return response.IsSuccessStatusCode && response.Headers.TryGetValues("X-DeskRelay-Ack",out var values)
            && Guid.TryParse(values.FirstOrDefault(),out var ack) && ack==id;
    }
    public void Dispose(){client.Dispose();certificate.Dispose();}
}
