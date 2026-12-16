using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;

public class SupportData {
    public int Version {get;set;}
    public Catalog Catalog {get;set;}
    public List<KnowledgeEntry> Knowledge {get;set;}
}
public static class UnifiedStore {
    public const string FileName="DeskRelay-data.json";
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=32*1024*1024};}
    public static string DataPath(string root){return Path.Combine(root,FileName);}
    static FileStream Lock(string root){return new FileStream(DataPath(root)+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);}
    public static Catalog CheckedCatalog(Catalog catalog){
        if(catalog==null||catalog.sites==null||catalog.groups==null)throw new Exception("Configuration des groupes et imprimantes invalide.");
        if(catalog.groups.Count==0&&catalog.sites.Count==0)return new Catalog();
        var result=CatalogReader.ReadCatalogLines(SettingsStore.Text(catalog).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries));
        foreach(var site in result.sites){var original=catalog.sites.Single(s=>s.group==site.group&&s.name==site.name);site.Id=String.IsNullOrWhiteSpace(original.Id)?StableId(site.group+"/"+site.name):original.Id;foreach(var printer in site.printers){var p=original.printers.Single(r=>r.name==printer.name);printer.Id=String.IsNullOrWhiteSpace(p.Id)?StableId(site.Id+"/"+p.name):p.Id;}}
        return result;
    }
    static string StableId(string value){using(var hash=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").Substring(0,32).ToLowerInvariant();}
    public static string InferKind(KnowledgeEntry row){return !String.IsNullOrWhiteSpace(row.Kind)?row.Kind:(row.Category=="PACS"||row.Category=="Modalité")&&(!String.IsNullOrWhiteSpace(row.Equipment)||!String.IsNullOrWhiteSpace(row.Address)||!String.IsNullOrWhiteSpace(row.AeTitle)||!String.IsNullOrWhiteSpace(row.Port))?"Equipment":"Procedure";}
    static SupportData Upgrade(SupportData data){
        if(data==null||(data.Version!=1&&data.Version!=2))throw new Exception("Format de base DeskRelay non pris en charge.");
        data.Catalog=CheckedCatalog(data.Catalog);
        if(data.Version==1&&data.Knowledge!=null){var procedures=new List<KnowledgeEntry>();foreach(var row in data.Knowledge){if(row==null)continue;row.Kind=InferKind(row);if(row.Kind=="Equipment"&&!String.IsNullOrWhiteSpace(row.Procedure)){
            var procedure=Json().Deserialize<KnowledgeEntry>(Json().Serialize(row));procedure.Id="procedure-"+row.Id;procedure.Kind="Procedure";procedure.EquipmentId=row.Id;procedure.Title="Procédure — "+row.Title;procedures.Add(procedure);
        }}data.Knowledge.AddRange(procedures);}
        data.Version=2;return data;
    }
    static void Check(SupportData data){
        if(data==null||data.Version!=2)throw new Exception("Format de base DeskRelay non pris en charge.");
        data.Catalog=CheckedCatalog(data.Catalog);
        if(data.Knowledge==null||data.Knowledge.Any(r=>r==null||String.IsNullOrWhiteSpace(r.Id)||String.IsNullOrWhiteSpace(r.Title)||String.IsNullOrWhiteSpace(r.Group)||String.IsNullOrWhiteSpace(r.Site))||data.Knowledge.Select(r=>r.Id).Distinct().Count()!=data.Knowledge.Count)throw new Exception("Fiches de connaissances invalides.");
        if(data.Knowledge.Any(r=>r.Kind!="Equipment"&&r.Kind!="Procedure"))throw new Exception("Type de fiche invalide.");
    }
    public static SupportData ReadPortable(string path){var data=Upgrade(Json().Deserialize<SupportData>(File.ReadAllText(path,Encoding.UTF8)));Check(data);return data;}
    static SupportData ReadFile(string root){return ReadPortable(DataPath(root));}
    static void Write(string root,SupportData data){
        Check(data);string path=DataPath(root),temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,Json().Serialize(data),new UTF8Encoding(false));if(File.Exists(path))File.Replace(temp,path,path+".bak");else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static SupportData Load(string root){
        if(File.Exists(DataPath(root))){var existing=Json().Deserialize<SupportData>(File.ReadAllText(DataPath(root),Encoding.UTF8));if(existing!=null&&existing.Version==2){Check(existing);return existing;}using(Lock(root)){existing=Upgrade(Json().Deserialize<SupportData>(File.ReadAllText(DataPath(root),Encoding.UTF8)));Write(root,existing);return existing;}}
        using(Lock(root)){
            if(File.Exists(DataPath(root)))return ReadFile(root);
            string legacySites=Path.Combine(root,"sites.txt"),legacyKnowledge=Path.Combine(root,"connaissances.json");Catalog catalog;
            if(File.Exists(legacySites))catalog=CatalogReader.ReadCatalog(legacySites);
            else catalog=new Catalog();
            var knowledge=File.Exists(legacyKnowledge)?Json().Deserialize<List<KnowledgeEntry>>(File.ReadAllText(legacyKnowledge,Encoding.UTF8)):new List<KnowledgeEntry>();
            var data=Upgrade(new SupportData{Version=1,Catalog=catalog,Knowledge=knowledge});Write(root,data);return data;
        }
    }
    public static void SaveCatalog(string root,Catalog incoming,Catalog expected){
        Load(root);var catalog=CheckedCatalog(incoming);
        using(Lock(root)){
            var data=ReadFile(root);
            if(expected!=null&&Json().Serialize(CheckedCatalog(data.Catalog))!=Json().Serialize(CheckedCatalog(expected)))throw new Exception("La configuration a changé dans une autre fenêtre ou instance. Actualisez avant de réessayer.");
            foreach(var previous in data.Catalog.sites){var next=catalog.sites.FirstOrDefault(s=>s.Id==previous.Id);if(next==null)continue;foreach(var row in data.Knowledge.Where(r=>r.Group==previous.group&&r.Site==previous.name)){row.Group=next.group;row.Site=next.name;}}
            data.Catalog=catalog;Write(root,data);
        }
    }
    public static string KnowledgeSnapshot(List<KnowledgeEntry> rows){return Json().Serialize(rows);}
    public static string Reset(string root){
        using(Lock(root)){
            string path=DataPath(root),backup=null;
            if(File.Exists(path)){backup=Path.Combine(root,"DeskRelay-avant-reset-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".json");File.Copy(path,backup,false);}
            Write(root,new SupportData{Version=2,Catalog=new Catalog(),Knowledge=new List<KnowledgeEntry>()});return backup;
        }
    }
    public static void Restore(string root,SupportData incoming){Load(root);incoming=Upgrade(incoming);Check(incoming);using(Lock(root))Write(root,incoming);}
    internal static string DatabaseSnapshot(SupportData data){return Json().Serialize(data);}
    internal static string CommitMerge(string root,SupportData incoming,string expected){
        using(Lock(root)){
            if(DatabaseSnapshot(ReadFile(root))!=expected)throw new InvalidOperationException("La base active a changé. Relancez l’aperçu de la fusion.");
            string backup=Path.Combine(root,"DeskRelay-avant-fusion-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".json");
            File.Copy(DataPath(root),backup,false);
            Write(root,incoming);
            return backup;
        }
    }
    public static void SaveKnowledge(string root,List<KnowledgeEntry> rows,string expected){
        Load(root);using(Lock(root)){
            var data=ReadFile(root);
            if(KnowledgeSnapshot(data.Knowledge)!=expected)throw new Exception("La base a été modifiée depuis son ouverture. Cliquez sur Actualiser avant de réessayer.");
            foreach(var row in rows)row.Kind=InferKind(row);data.Knowledge=rows;Write(root,data);
        }
    }
}
