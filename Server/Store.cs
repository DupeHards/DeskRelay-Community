using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text.Json;

namespace DeskRelay.Server;

sealed partial class Store
{
    readonly string file;
    static Store()=>SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    static SqliteConnection Open(string path,SqliteOpenMode mode=SqliteOpenMode.ReadWrite){
        var db=new SqliteConnection(new SqliteConnectionStringBuilder{
            DataSource=path,Mode=mode,Pooling=false,ForeignKeys=true,DefaultTimeout=10
        }.ToString());
        db.Open();
        using var pragma=db.CreateCommand();
        pragma.CommandText="PRAGMA trusted_schema=OFF;";
        pragma.ExecuteNonQuery();
        return db;
    }
    static SqliteCommand Cmd(SqliteConnection db,string sql,params object[] values){
        var c=db.CreateCommand();c.CommandText=sql;
        for(int i=0;i<values.Length;i++)c.Parameters.AddWithValue("@p"+i,values[i]);
        return c;
    }
    public Store(string folder,bool create=false){
        file=Path.Combine(folder,"inventory.db");
        if(create)Directory.CreateDirectory(folder);
        using var db=Open(file,create?SqliteOpenMode.ReadWriteCreate:SqliteOpenMode.ReadWrite);
        if(create){
            using var setup=Cmd(db,"""
                CREATE TABLE IF NOT EXISTS agents(
                    device TEXT PRIMARY KEY, fingerprint TEXT NOT NULL UNIQUE,
                    active INTEGER NOT NULL, changed TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS snapshots(
                    id TEXT PRIMARY KEY, device TEXT NOT NULL REFERENCES agents(device),
                    captured TEXT NOT NULL, received TEXT NOT NULL, digest TEXT NOT NULL, payload BLOB NOT NULL);
                CREATE INDEX IF NOT EXISTS device_time ON snapshots(device,captured DESC);
                CREATE TABLE IF NOT EXISTS events(utc TEXT NOT NULL, action TEXT NOT NULL, device TEXT NOT NULL);
                PRAGMA user_version=1;
                """);
            setup.ExecuteNonQuery();
        }
        Validate(db);
        EnsureConsole(db);
    }
    static void Validate(SqliteConnection db){
        using var version=Cmd(db,"PRAGMA user_version");
        using var check=Cmd(db,"PRAGMA quick_check");
        using var tables=Cmd(db,"SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('agents','snapshots','events')");
        using var fk=Cmd(db,"PRAGMA foreign_key_check");
        if((long)version.ExecuteScalar()! !=1 || (long)tables.ExecuteScalar()! !=3 ||
            !Equals(check.ExecuteScalar(),"ok")||fk.ExecuteScalar()!=null)throw new InvalidDataException("Invalid DeskRelay backup");
    }
    public void Change(Guid device,string? fingerprint){
        if(device==Guid.Empty)throw new ArgumentException("Device ID");
        using var db=Open(file);using var tx=db.BeginTransaction();
        string now=DateTime.UtcNow.ToString("O"),key=device.ToString();
        using var update=fingerprint==null
            ? Cmd(db,"UPDATE agents SET active=0,changed=@p1 WHERE device=@p0",key,now)
            : Cmd(db,"""
                INSERT INTO agents VALUES(@p0,@p1,1,@p2)
                ON CONFLICT(device) DO UPDATE SET fingerprint=excluded.fingerprint,active=1,changed=excluded.changed
                """,key,fingerprint,now);
        update.Transaction=tx;
        if(update.ExecuteNonQuery()!=1)throw new InvalidOperationException("Unknown device");
        using var log=Cmd(db,"INSERT INTO events VALUES(@p0,@p1,@p2)",now,fingerprint==null?"revoke":"register",key);
        log.Transaction=tx;log.ExecuteNonQuery();tx.Commit();
    }
    public bool Registered(string fingerprint){
        using var db=Open(file);
        using var query=Cmd(db,"SELECT 1 FROM agents WHERE fingerprint=@p0 AND active=1",fingerprint);
        return query.ExecuteScalar()!=null;
    }
    public int Receive(string fingerprint,Inventory value,byte[] data){
        using var db=Open(file);using var tx=db.BeginTransaction();
        string device=value.Device.ToString(),id=value.Id.ToString();
        using var allowed=Cmd(db,"SELECT 1 FROM agents WHERE device=@p0 AND fingerprint=@p1 AND active=1",device,fingerprint);
        allowed.Transaction=tx;
        if(allowed.ExecuteScalar()==null)return 403;
        string digest=Convert.ToHexString(SHA256.HashData(data));
        using var existing=Cmd(db,"SELECT digest FROM snapshots WHERE id=@p0",id);
        existing.Transaction=tx;
        if(existing.ExecuteScalar() is string previous)return previous==digest?200:409;
        using var insert=Cmd(db,"INSERT INTO snapshots VALUES(@p0,@p1,@p2,@p3,@p4,@p5)",
            id,device,value.Captured.ToString("O"),DateTime.UtcNow.ToString("O"),digest,data);
        insert.Transaction=tx;insert.ExecuteNonQuery();tx.Commit();return 201;
    }
    public string List(){
        using var db=Open(file);
        using var query=Cmd(db,"""
            SELECT a.device,a.fingerprint,a.active,count(s.id),max(s.received),max(s.captured)
            FROM agents a LEFT JOIN snapshots s ON a.device=s.device GROUP BY a.device ORDER BY a.device
            """);
        using var rows=query.ExecuteReader();
        var result=new List<object>();
        while(rows.Read())result.Add(new{Device=rows.GetString(0),Fingerprint=rows.GetString(1),Active=rows.GetBoolean(2),
            Count=rows.GetInt32(3),LastReceived=rows.IsDBNull(4)?null:rows.GetString(4),LatestCapture=rows.IsDBNull(5)?null:rows.GetString(5)});
        return JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true});
    }
    public byte[] Latest(Guid device){
        using var db=Open(file);
        using var q=Cmd(db,"SELECT payload FROM snapshots WHERE device=@p0 ORDER BY captured DESC,received DESC LIMIT 1",device.ToString());
        return q.ExecuteScalar() as byte[]??throw new InvalidOperationException("No inventory");
    }
    public void Backup(string destination)=>Copy(file,destination,false);
    public static void Restore(string source,string emptyFolder){
        Directory.CreateDirectory(emptyFolder);
        if(Directory.EnumerateFileSystemEntries(emptyFolder).Any())throw new IOException("Restore requires an empty directory");
        Copy(source,Path.Combine(emptyFolder,"inventory.db"),true);
    }
    static void Copy(string source,string destination,bool restore){
        if(File.Exists(destination))throw new IOException("Destination exists");
        var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var src=Open(source,SqliteOpenMode.ReadOnly))
            using(var dst=Open(temp,SqliteOpenMode.ReadWriteCreate)){
                Validate(src);src.BackupDatabase(dst);Validate(dst);
                if(restore){
                    EnsureConsole(dst);
                    using var reset=Cmd(dst,"UPDATE users SET enabled=0, revision=revision+1; UPDATE agents SET active=0; INSERT INTO events VALUES(@p0,'restore-disabled-all','*')",DateTime.UtcNow.ToString("O"));
                    reset.ExecuteNonQuery();
                }
            }
            File.Move(temp,destination);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
