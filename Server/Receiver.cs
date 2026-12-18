using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Data.Sqlite;

namespace DeskRelay.Server;

record Inventory(Guid Id,Guid Device,DateTime Captured)
{
    public static Inventory Parse(byte[] data,Guid key){
        using var doc=JsonDocument.Parse(data,new JsonDocumentOptions{MaxDepth=12,AllowDuplicateProperties=false});
        var r=doc.RootElement;
        var id=r.GetProperty("Id").GetGuid();
        var device=r.GetProperty("DeviceId").GetGuid();
        var m=r.GetProperty("Machine");
        var captured=m.GetProperty("CapturedUtc").GetDateTime();
        if(id!=key || id==Guid.Empty || device==Guid.Empty || r.GetProperty("Schema").GetInt32()!=1 ||
            m.GetProperty("Key").GetGuid()!=device || m.GetProperty("Name").GetString() is not {Length:>0 and <=255} ||
            m.GetProperty("Hardware").ValueKind!=JsonValueKind.Object || m.GetProperty("Software").GetArrayLength()>2000 ||
            captured.Kind!=DateTimeKind.Utc || captured.Year<2000 || captured>DateTime.UtcNow.AddMinutes(10))
            throw new InvalidDataException("Invalid snapshot");
        return new(id,device,captured);
    }
}

static class Receiver
{
    public const int Limit=2097152;
    public static string Fingerprint(X509Certificate2 c)=>c.GetCertHashString(HashAlgorithmName.SHA256);
    public static bool Suitable(X509Certificate2 c,bool server=false){
        var now=DateTime.UtcNow;
        return now>=c.NotBefore.ToUniversalTime() && now<c.NotAfter.ToUniversalTime()
            && !c.Extensions.OfType<X509BasicConstraintsExtension>().Any(b=>b.CertificateAuthority)
            && c.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(e=>e.EnhancedKeyUsages.Cast<Oid>()
                .Any(o=>o.Value==(server?"1.3.6.1.5.5.7.3.1":"1.3.6.1.5.5.7.3.2")));
    }
    public static WebApplication Build(Store store,IPAddress address,int port,X509Certificate2 cert,bool diagnostics=false){
        if(!cert.HasPrivateKey || !Suitable(cert,true))throw new ArgumentException("Valid server certificate with private key required");
        var builder=WebApplication.CreateEmptyBuilder(new WebApplicationOptions{ApplicationName=typeof(Receiver).Assembly.GetName().Name});
        builder.Logging.AddSimpleConsole();
        builder.Logging.SetMinimumLevel(diagnostics?LogLevel.Debug:LogLevel.Warning);
        builder.WebHost.UseKestrelCore().UseKestrelHttpsConfiguration().ConfigureKestrel(options=>{
            options.AddServerHeader=false;
            options.Limits.MaxRequestBodySize=Limit;
            options.Limits.MaxConcurrentConnections=64;
            options.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(15);
            options.Listen(address,port,listen=>listen.UseHttps(https=>{
                https.ServerCertificate=cert;
                https.SslProtocols=SslProtocols.Tls12|SslProtocols.Tls13;
                https.ClientCertificateMode=ClientCertificateMode.RequireCertificate;
                // The locally enrolled leaf certificate is the trust anchor, not an arbitrary enterprise CA.
                https.ClientCertificateValidation=(client,_,_)=>Suitable(client)&&store.Registered(Fingerprint(client));
            }));
        });
        builder.Services.AddRouting();
        var app=builder.Build();
        app.MapPost("/v1/inventory",async (HttpContext http)=>{
            var result=await Handle(http,store);
            await result.ExecuteAsync(http);
        });
        return app;
    }
    internal static async Task<IResult> Handle(HttpContext http,Store store){
            var req=http.Request;
            var client=await http.Connection.GetClientCertificateAsync(http.RequestAborted);
            if(client==null||!Suitable(client))return Results.StatusCode(403);
            if(!req.HasJsonContentType())return Results.StatusCode(415);
            if(req.ContentLength is >Limit)return Results.StatusCode(413);
            if(!Guid.TryParseExact(req.Headers["Idempotency-Key"].ToString(),"D",out var key))return Results.BadRequest();
            using var buffer=new MemoryStream();
            try{await req.Body.CopyToAsync(buffer,http.RequestAborted);}
            catch(BadHttpRequestException e) when(e.StatusCode==413){return Results.StatusCode(413);}
            if(buffer.Length>Limit)return Results.StatusCode(413);
            var data=buffer.ToArray();
            Inventory value;
            try{value=Inventory.Parse(data,key);}
            catch(Exception e) when(e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or InvalidDataException){
                return Results.BadRequest();
            }
            int status;
            try{status=store.Receive(Fingerprint(client),value,data);}
            catch(SqliteException){return Results.StatusCode(503);}
            if(status==200||status==201)http.Response.Headers["X-DeskRelay-Ack"]=key.ToString();
            return Results.StatusCode(status);
    }
}
