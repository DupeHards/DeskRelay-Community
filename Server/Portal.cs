using System.Collections.Concurrent;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;

namespace DeskRelay.Server;
static class Portal
{
    const string Cookie="__Host-DeskRelay";
    record Session(Account User,DateTime Until);
    public static WebApplication Build(Store store,IPAddress address,int port,X509Certificate2 certificate){
        if(!certificate.HasPrivateKey||!Receiver.Suitable(certificate,true))throw new ArgumentException("Server certificate");
        var builder=WebApplication.CreateEmptyBuilder(new WebApplicationOptions{ApplicationName=typeof(Portal).Assembly.GetName().Name});
        builder.Logging.AddSimpleConsole();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.UseKestrelCore().UseKestrelHttpsConfiguration().ConfigureKestrel(o=>{
            o.AddServerHeader=false;
            o.Limits.MaxRequestBodySize=16384;
            o.Limits.MaxConcurrentConnections=100;
            o.Listen(address,port,l=>l.UseHttps(h=>{h.ServerCertificate=certificate;h.SslProtocols=SslProtocols.Tls12|SslProtocols.Tls13;}));
        });
        builder.Services.AddRouting();
        var app=builder.Build();
        var sessions=new ConcurrentDictionary<string,Session>();
        var throttle=PartitionedRateLimiter.Create<HttpContext,string>(c=>RateLimitPartition.GetFixedWindowLimiter(
            c.Connection.RemoteIpAddress?.ToString()??"local",_=>new FixedWindowRateLimiterOptions{
                PermitLimit=10,Window=TimeSpan.FromMinutes(1),QueueLimit=0,AutoReplenishment=true}));
        app.Lifetime.ApplicationStopped.Register(throttle.Dispose);
        app.Use(async (ctx,next)=>{
            var h=ctx.Response.Headers;
            h.CacheControl="no-store";h["X-Content-Type-Options"]="nosniff";
            h["Content-Security-Policy"]="default-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'; form-action 'self'";
            h["Referrer-Policy"]="no-referrer";
            if(ctx.Request.Method!="GET" && (ctx.Request.Headers["X-DeskRelay"]!="1"||!ctx.Request.HasJsonContentType())){
                ctx.Response.StatusCode=403;return;
            }
            if(ctx.Request.Path.StartsWithSegments("/api")&&ctx.Request.Path!="/api/login"){
                var token=ctx.Request.Cookies[Cookie]??"";
                if(!sessions.TryGetValue(token,out var session)||session.Until<DateTime.UtcNow||!store.Current(session.User)){
                    sessions.TryRemove(token,out _);ctx.Response.StatusCode=401;return;
                }
                ctx.Items["account"]=session.User;
                ctx.Items["until"]=session.Until;
            }
            try{await next(ctx);}
            catch(UnauthorizedAccessException){ctx.Response.StatusCode=403;}
            catch(Exception e) when(e is ArgumentException or System.Text.Json.JsonException or InvalidDataException){ctx.Response.StatusCode=400;}
        });
        static Account Actor(HttpContext c)=>(Account)c.Items["account"]!;
        foreach(var (route,file,type) in new[]{("/","index.html","text/html"),("/app.js","app.js","text/javascript"),("/style.css","style.css","text/css"),("/favicon.ico","favicon.ico","image/x-icon")}){
            app.MapGet(route,()=>Results.Stream(typeof(Portal).Assembly.GetManifestResourceStream("Web/"+file)!,type));
        }
        app.MapPost("/api/login",(HttpContext c,Login login)=>{
            using var permit=throttle.AttemptAcquire(c);
            if(!permit.IsAcquired)return Results.StatusCode(429);
            if(login.Name is not {Length:>=2 and <=48}||login.Password is not {Length:>=1 and <=128})return Results.Unauthorized();
            var actor=store.Verify(login.Name,login.Password);
            if(actor==null)return Results.Unauthorized();
            foreach(var pair in sessions)if(pair.Value.Until<=DateTime.UtcNow)sessions.TryRemove(pair.Key,out _);
            if(sessions.Count>=1000)return Results.StatusCode(503);
            var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            sessions[token]=new(actor,DateTime.UtcNow.AddMinutes(30));
            c.Response.Cookies.Append(Cookie,token,new CookieOptions{Secure=true,HttpOnly=true,SameSite=SameSiteMode.Strict,Path="/",MaxAge=TimeSpan.FromMinutes(30)});
            return Results.Ok();
        });
        app.MapPost("/api/logout",(HttpContext c)=>{
            sessions.TryRemove(c.Request.Cookies[Cookie]??"",out _);
            c.Response.Cookies.Delete(Cookie,new CookieOptions{Secure=true,Path="/"});return Results.Ok();
        });
        app.MapGet("/api/fleet",(HttpContext c)=>Results.Json(new{user=Actor(c),expiresIn=(int)(((DateTime)c.Items["until"]!)-DateTime.UtcNow).TotalSeconds,devices=store.Fleet()}));
        app.MapGet("/api/users",(HttpContext c)=>Actor(c).Role=="admin"?Results.Json(store.Users()):Results.StatusCode(403));
        app.MapPost("/api/users",(HttpContext c,UserEdit edit)=>{store.EditUser(Actor(c),edit);return Results.Ok();});
        app.MapPost("/api/notes",(HttpContext c,Note note)=>{store.SaveNote(Actor(c),note);return Results.Ok();});
        return app;
    }
}
