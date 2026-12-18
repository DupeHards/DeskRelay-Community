using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeskRelay.Server;
record Account(string Name,string Role,long Revision);
record UserEdit(string Name,string Role,bool Enabled,string? Password=null,bool Create=false);
record Login(string Name,string Password);
record Note(Guid Device,string Text);

sealed partial class Store
{
    static readonly PasswordHasher<string> Hasher=new(Microsoft.Extensions.Options.Options.Create(
        new PasswordHasherOptions{IterationCount=220000}));
    static readonly string Dummy=Hasher.HashPassword("dummy",Guid.NewGuid().ToString());
    static void EnsureConsole(SqliteConnection db){
        using var c=Cmd(db,"""
            CREATE TABLE IF NOT EXISTS users(name TEXT PRIMARY KEY COLLATE NOCASE,role TEXT NOT NULL,
                enabled INTEGER NOT NULL,hash TEXT NOT NULL,revision INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS notes(device TEXT PRIMARY KEY REFERENCES agents(device),
                text TEXT NOT NULL,author TEXT NOT NULL,updated TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS last_seen ON snapshots(device,received DESC);
            """);
        c.ExecuteNonQuery();
    }
    public Account? Verify(string name,string password){
        using var db=Open(file);
        using var q=Cmd(db,"SELECT name,role,revision,hash FROM users WHERE name=@p0 AND enabled=1",name);
        using var r=q.ExecuteReader();
        var found=r.Read();
        var match=Hasher.VerifyHashedPassword(name,found?r.GetString(3):Dummy,password);
        return found&&match!=PasswordVerificationResult.Failed?new(r.GetString(0),r.GetString(1),r.GetInt64(2)):null;
    }
    public bool Current(Account a){
        using var db=Open(file);
        using var q=Cmd(db,"SELECT 1 FROM users WHERE name=@p0 AND enabled=1 AND revision=@p1 AND role=@p2",a.Name,a.Revision,a.Role);
        return q.ExecuteScalar()!=null;
    }
    public void EditUser(Account? actor,UserEdit edit){
        if(actor!=null && (actor.Role!="admin"||actor.Name.Equals(edit.Name,StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException();
        if(edit.Name==null||!Regex.IsMatch(edit.Name,@"\A[a-zA-Z0-9._-]{2,48}\z")||
           edit.Role is not ("admin" or "tech" or "view"))throw new ArgumentException("user");
        string? hash=null;
        if(!string.IsNullOrEmpty(edit.Password)){
            if(edit.Password.Length is <14 or >128 || string.IsNullOrWhiteSpace(edit.Password))throw new ArgumentException("password");
            hash=Hasher.HashPassword(edit.Name,edit.Password);
        }
        using var db=Open(file);using var tx=db.BeginTransaction();
        if(actor!=null)Require(db,tx,actor,"admin");
        using var lookup=Cmd(db,"SELECT hash FROM users WHERE name=@p0",edit.Name);
        lookup.Transaction=tx;
        var old=lookup.ExecuteScalar() as string;
        if(actor!=null && edit.Create!=(old==null))throw new ArgumentException("account exists or missing");
        using var save=Cmd(db,"""
            INSERT INTO users VALUES(@p0,@p1,@p2,@p3,1)
            ON CONFLICT(name) DO UPDATE SET role=excluded.role,enabled=excluded.enabled,
                hash=excluded.hash,revision=users.revision+1
            """,edit.Name,edit.Role,edit.Enabled?1:0,hash??old??throw new ArgumentException("password"));
        save.Transaction=tx;save.ExecuteNonQuery();
        Log(db,tx,(actor?.Name??"CLI")+" user "+edit.Role+" "+edit.Enabled,edit.Name);
        tx.Commit();
    }
    static void Require(SqliteConnection db,SqliteTransaction tx,Account actor,params string[] roles){
        using var q=Cmd(db,"SELECT role FROM users WHERE name=@p0 AND revision=@p1 AND enabled=1",actor.Name,actor.Revision);
        q.Transaction=tx;
        if(q.ExecuteScalar() is not string role||!roles.Contains(role))throw new UnauthorizedAccessException();
    }
    static void Log(SqliteConnection db,SqliteTransaction tx,string action,string target){
        using var q=Cmd(db,"INSERT INTO events VALUES(@p0,@p1,@p2)",DateTime.UtcNow.ToString("O"),action,target);
        q.Transaction=tx;q.ExecuteNonQuery();
    }
    public List<object> Users(){
        using var db=Open(file);
        using var q=Cmd(db,"SELECT name,role,enabled FROM users ORDER BY name");
        using var r=q.ExecuteReader();var items=new List<object>();
        while(r.Read())items.Add(new{name=r.GetString(0),role=r.GetString(1),enabled=r.GetBoolean(2)});
        return items;
    }
    public void SaveNote(Account actor,Note note){
        if(note.Text==null||note.Text.Length>2000)throw new ArgumentException("note");
        using var db=Open(file);using var tx=db.BeginTransaction();
        Require(db,tx,actor,"admin","tech");
        using var cmd=Cmd(db,"INSERT OR REPLACE INTO notes VALUES(@p0,@p1,@p2,@p3)",
            note.Device.ToString(),note.Text,actor.Name,DateTime.UtcNow.ToString("O"));
        cmd.Transaction=tx;cmd.ExecuteNonQuery();
        Log(db,tx,actor.Name+" note",note.Device.ToString());tx.Commit();
    }
    public IEnumerable<object> Fleet(){
        using var db=Open(file);
        using var q=Cmd(db,"""
            SELECT a.device,a.active,s.captured,s.payload,
            (SELECT max(received) FROM snapshots WHERE device=a.device),n.text,n.author,n.updated
            FROM agents a LEFT JOIN snapshots s ON s.id=(
                SELECT id FROM snapshots WHERE device=a.device ORDER BY captured DESC,received DESC LIMIT 1)
            LEFT JOIN notes n ON n.device=a.device ORDER BY a.device
            """);
        using var r=q.ExecuteReader();
        while(r.Read()){
            string? Col(int i)=>r.IsDBNull(i)?null:r.GetString(i);
            using var doc=r.IsDBNull(3)?null:JsonDocument.Parse((byte[])r[3]);
            JsonElement? Get(JsonElement? e,string key)=>e is {ValueKind:JsonValueKind.Object} j&&j.TryGetProperty(key,out var v)?v.Clone():null;
            var root=doc?.RootElement;
            yield return new{id=Col(0),active=r.GetBoolean(1),captured=Col(2),seen=Col(4),
                note=Col(5),author=Col(6),updated=Col(7),machine=Get(root,"Machine"),
                agent=Get(root,"AgentVersion"),software=Get(root,"SoftwareIncluded"),printers=Get(root,"Printers")};
        }
    }
}
