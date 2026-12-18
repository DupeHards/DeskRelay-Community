#nullable enable
namespace DeskRelay.Agent;

static class Checks
{
    static void Check(bool ok){if(!ok)throw new InvalidOperationException("Check failed");}
    public static async Task Run(){
        var dir=Directory.CreateTempSubdirectory("DeskRelay-Test-");
        try{
            var relay=new Relay(dir.FullName);
            var p=new Policy(Capacity:2,Endpoint:"https://example.invalid/inventory",Thumbprint:new string('A',40)).Validate();
            foreach(var bad in new[]{p with{Capacity=0},p with{Minutes=1},p with{Endpoint="http://example.invalid"},p with{Thumbprint=""}}){
                try{bad.Validate();throw new InvalidOperationException("Unsafe configuration");}catch(FormatException){}
            }
            var id=relay.Identity();
            Check(id==new Relay(dir.FullName).Identity());
            var sample=Snapshot.Capture(id,p);
            Check(sample.Machine.Name==Environment.MachineName && sample.Machine.Software.Count==0);
            Console.WriteLine("OK policy, local read-only capture, stable identity");
            var ids=new List<Guid>();
            for(int i=0;i<3;i++){
                var item=sample with{Id=Guid.NewGuid()};
                item.Machine.CapturedUtc=DateTime.UnixEpoch.AddSeconds(i);
                ids.Add(item.Id);
                Check(relay.Enqueue(p,item)==(i==2?1:0));
            }
            Check(relay.Pending().Length==2);
            await relay.Drain(p with{Enabled=false},(_,_,_)=>throw new Exception(),default);
            await relay.Drain(new Policy(),(_,_,_)=>throw new Exception(),default);
            try{await relay.Drain(p,(_,_,_)=>Task.FromResult(false),default);throw new Exception();}
            catch(HttpRequestException){}
            Check(relay.Pending().Length==2);
            var delivered=new List<Guid>();
            await new Relay(dir.FullName).Drain(p,(key,bytes,_)=>{
                using var json=System.Text.Json.JsonDocument.Parse(bytes);
                Check(json.RootElement.GetProperty("Id").GetGuid()==key);
                delivered.Add(key);return Task.FromResult(true);
            },default);
            Check(delivered.SequenceEqual(ids.Skip(1))&&relay.Pending().Length==0);
            relay.Enqueue(p,sample);
            Check(relay.Trim(p with{Site="Other"})==1);
            Console.WriteLine("OK bounded queue, pause, offline mode, missing acknowledgement, restart, ordered retry, scope isolation");
            await InventoryService.Loop(dir.FullName,()=>new Policy(Enabled:false),default,true);
            Check(relay.Pending().Length==0);
            await InventoryService.Loop(dir.FullName,()=>new Policy(),default,true);
            Check(relay.Pending().Length==1 && File.ReadAllText(relay.FileAt("status.json")).Contains("LocalOnly"));
            Console.WriteLine("OK local service cycle and status");
        }finally{
            foreach(var file in dir.GetFiles())file.Delete();
            dir.Delete();
        }
    }
}
