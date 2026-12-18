using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace DeskRelay.Server;
static class Checks
{
    static X509Certificate2 Make(bool server){
        using var key=RSA.Create(2048);
        var req=new CertificateRequest(server?"CN=localhost":"CN=TestAgent",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection{new Oid(server?"1.3.6.1.5.5.7.3.1":"1.3.6.1.5.5.7.3.2")},true));
        if(server){var names=new SubjectAlternativeNameBuilder();names.AddIpAddress(IPAddress.Loopback);req.CertificateExtensions.Add(names.Build());}
        using var leaf=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddHours(1));
        return X509CertificateLoader.LoadPkcs12(leaf.Export(X509ContentType.Pfx),"",X509KeyStorageFlags.UserKeySet);
    }
    static void Check(bool valid,string test){if(!valid)throw new Exception(test);}
    public static async Task Run(bool tls){
        var dir=Directory.CreateTempSubdirectory("DeskRelay-Server-Test-");
        try{
            var db=new Store(dir.FullName,true);
            using var server=Make(true);
            using var client=Make(false);
            using var other=Make(false);
            var device=Guid.NewGuid();var id=Guid.NewGuid();
            db.Change(device,Receiver.Fingerprint(client));
            await using var app=Receiver.Build(db,IPAddress.Loopback,0,server,true);
            if(tls)await app.StartAsync();
            var url=tls?app.Urls.Single()+"/v1/inventory":"https://localhost/v1/inventory";
            var peers=new Dictionary<HttpClient,X509Certificate2?>();
            HttpClient Connect(X509Certificate2? cert){
                var handler=new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false};
                if(cert!=null)handler.ClientCertificates.Add(cert);
                handler.ServerCertificateCustomValidationCallback=(_,peer,_,_)=>peer!=null&&Receiver.Fingerprint(peer)==Receiver.Fingerprint(server);
                var http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(10)};
                peers.Add(http,cert);return http;
            }
            byte[] Sample(Guid d,string name)=>JsonSerializer.SerializeToUtf8Bytes(new{
                Schema=1,Id=id,DeviceId=d,AgentVersion="0.4.0",Machine=new{Key=d,Name=name,Hardware=new{},Software=Array.Empty<string>(),CapturedUtc=DateTime.UtcNow}});
            var data=Sample(device,"Test");
            async Task<int> Post(HttpClient web,byte[] payload){
                if(!tls){
                    var context=new DefaultHttpContext{RequestServices=app.Services};
                    context.Connection.ClientCertificate=peers[web];
                    context.Request.ContentType="application/json";
                    context.Request.ContentLength=payload.Length;
                    context.Request.Headers["Idempotency-Key"]=id.ToString();
                    context.Request.Body=new MemoryStream(payload);
                    var result=await Receiver.Handle(context,db);
                    var status=((IStatusCodeHttpResult)result).StatusCode!.Value;
                    Check((status is 200 or 201)==(context.Response.Headers["X-DeskRelay-Ack"]==id.ToString()),"ack");
                    return status;
                }
                using var msg=new HttpRequestMessage(HttpMethod.Post,url);
                msg.Headers.ExpectContinue=payload.Length>Receiver.Limit;
                msg.Headers.Add("Idempotency-Key",id.ToString());
                msg.Content=new ByteArrayContent(payload);
                msg.Content.Headers.ContentType=new MediaTypeHeaderValue("application/json");
                Console.WriteLine($"Testing HTTPS request ({payload.Length} bytes)");
                using var response=await web.SendAsync(msg);
                Console.WriteLine($"HTTP {(int)response.StatusCode}");
                Check(response.IsSuccessStatusCode==(response.Headers.TryGetValues("X-DeskRelay-Ack",out var ack)&&ack.Single()==id.ToString()),"ack");
                return (int)response.StatusCode;
            }
            using var web=Connect(client);
            Check(await Post(web,data)==201,"first");
            Check(await Post(web,data)==200,"retry");
            Check(await Post(web,Sample(device,"changed"))==409,"conflict");
            Check(await Post(web,Sample(Guid.NewGuid(),"other"))==403,"identity");
            Check(await Post(web,"{}"u8.ToArray())==400,"schema");
            Check(await Post(web,new byte[Receiver.Limit+1])==413,"size");
            Check(JsonDocument.Parse(db.List()).RootElement[0].GetProperty("Count").GetInt32()==1,"duplicate");
            Console.WriteLine((tls?"OK HTTPS, mTLS":"OK in-process handler")+", insert, retry, conflict, identity, schema, size");
            foreach(var unknown in new X509Certificate2?[]{null,other}){
                using var denied=Connect(unknown);
                try{Check(await Post(denied,data)==403,"unexpected client");}catch(HttpRequestException){}
            }
            var backup=Path.Combine(dir.FullName,"backup.db");
            db.Backup(backup);
            db.Change(device,null);
            try{Check(await Post(web,data)==403,"revoked");}catch(HttpRequestException){}
            Check(!db.Registered(Receiver.Fingerprint(client)),"revocation");
            if(tls)await app.StopAsync();
            var restored=Path.Combine(dir.FullName,"restored");
            Store.Restore(backup,restored);
            var copy=new Store(restored);
            Check(copy.Latest(device).SequenceEqual(data)&&!copy.Registered(Receiver.Fingerprint(client)),"restore");
            copy.Change(device,Receiver.Fingerprint(other));
            Check(copy.Registered(Receiver.Fingerprint(other)),"rotation");
            Console.WriteLine("OK unknown and missing certificate, revocation, online backup, isolated restore, re-enrollment");
        }finally{
            foreach(var file in dir.GetFiles("*",SearchOption.AllDirectories))file.Delete();
            foreach(var child in dir.GetDirectories())child.Delete();
            dir.Delete();
        }
    }
}
