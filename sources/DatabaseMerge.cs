using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class DatabaseMerge {
    readonly SupportData merged;
    readonly string expected;
    readonly Dictionary<string,KnowledgeEntry> byId;
    readonly Dictionary<Tuple<string,string,string,string,string,string,string>,KnowledgeEntry> byContent;
    readonly HashSet<string> siteIds,printerIds;
    readonly StringBuilder report=new StringBuilder();
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=32*1024*1024};
    int groups,sites,printers,equipment,procedures,duplicates,conflicts,skipped,unlinked;
    public bool HasChanges {get{return groups+sites+printers+equipment+procedures>0;}}

    public DatabaseMerge(string root,IEnumerable<string> paths){
        merged=UnifiedStore.Load(root);
        expected=UnifiedStore.DatabaseSnapshot(merged);
        ValidateIds(merged);
        siteIds=new HashSet<string>(merged.Catalog.sites.Select(s=>s.Id),StringComparer.Ordinal);
        printerIds=new HashSet<string>(merged.Catalog.sites.SelectMany(s=>s.printers).Select(p=>p.Id),StringComparer.Ordinal);
        byId=merged.Knowledge.ToDictionary(r=>r.Id,StringComparer.Ordinal);
        byContent=merged.Knowledge.GroupBy(ContentKey).ToDictionary(g=>g.Key,g=>g.First());
        string active=Path.GetFullPath(UnifiedStore.DataPath(root));
        foreach(string path in paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)){
            if(String.Equals(path,active,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("La base active est déjà incluse. Retirez-la des fichiers sélectionnés.");
            try{
                var source=UnifiedStore.ReadPortable(path);
                ValidateIds(source);
                report.AppendLine(path);
                MergeSource(source);
                report.AppendLine();
            }catch(Exception ex){throw new InvalidDataException("Impossible de préparer la fusion de « "+Path.GetFileName(path)+" » : "+ex.Message,ex);}
        }
        UnifiedStore.CheckedCatalog(merged.Catalog);
        UnifiedStore.DatabaseSnapshot(merged);
    }

    public string Summary {
        get{return String.Format("Ajouts : {0} groupe(s), {1} site(s), {2} imprimante(s), {3} équipement(s) et {4} procédure(s).\r\nIdentiques : {5}  •  Conflits : {6}  •  Fiches ignorées : {7}  •  Liens à réassocier : {8}",groups,sites,printers,equipment,procedures,duplicates,conflicts,skipped,unlinked);}
    }
    public string Report {get{return report.ToString();}}
    public string Commit(string root){
        if(!HasChanges)throw new InvalidOperationException("Aucun ajout à enregistrer.");
        return UnifiedStore.CommitMerge(root,merged,expected);
    }

    static void ValidateIds(SupportData data){
        var catalog=data.Catalog;
        if(catalog.sites.GroupBy(s=>s.Id,StringComparer.Ordinal).Any(g=>g.Count()>1)||
           catalog.sites.SelectMany(s=>s.printers).GroupBy(p=>p.Id,StringComparer.Ordinal).Any(g=>g.Count()>1)||
           data.Knowledge.Any(r=>r.Id.StartsWith("printer:",StringComparison.Ordinal)))
            throw new InvalidDataException("Des identifiants de site, d’imprimante ou de fiche sont ambigus.");
    }
    static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static string NameKey(string value){return (value??"").Trim().ToUpperInvariant();}
    static Tuple<string,string> LocationKey(string group,string site){return Tuple.Create(NameKey(group),NameKey(site));}
    static Tuple<string,string,string,string,string,string,string> ContentKey(KnowledgeEntry row){
        bool agent=row.Kind=="Equipment"&&row.Category=="Agent GLPI";
        bool equipmentWithAddress=row.Kind=="Equipment"&&!agent;
        return Tuple.Create(NameKey(row.Group),NameKey(row.Site),row.Kind,row.Category??"",agent?"":NameKey(row.Title),
            equipmentWithAddress?NameKey(row.Address):"",equipmentWithAddress?NameKey(row.AeTitle):row.Kind=="Procedure"?row.EquipmentId??"":"");
    }
    static string AvailableId(HashSet<string> used,string id){
        while(!used.Add(id))id=Guid.NewGuid().ToString("N");
        return id;
    }
    static string Scope(string group,string site){return group+" / "+site;}
    void MergeSource(SupportData source){
        int before=groups+sites+printers+equipment+procedures;
        var groupNames=merged.Catalog.groups.ToDictionary(g=>g,StringComparer.OrdinalIgnoreCase);
        foreach(string group in source.Catalog.groups)if(!groupNames.ContainsKey(group)){
            merged.Catalog.groups.Add(group);groupNames.Add(group,group);groups++;
        }
        var targets=merged.Catalog.sites.ToDictionary(s=>LocationKey(s.group,s.name));
        var links=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var incoming in source.Catalog.sites){
            var key=LocationKey(incoming.group,incoming.name);
            SiteConfig target;
            if(!targets.TryGetValue(key,out target)){
                target=new SiteConfig{Id=AvailableId(siteIds,incoming.Id),group=groupNames[incoming.group],name=incoming.name,printers=new List<PrinterConfig>()};
                targets.Add(key,target);merged.Catalog.sites.Add(target);sites++;
            }
            var printerNames=target.printers.ToDictionary(p=>p.name,StringComparer.OrdinalIgnoreCase);
            foreach(var printer in incoming.printers){
                string original="printer:"+printer.Id;
                PrinterConfig match;
                if(printerNames.TryGetValue(printer.name,out match)){
                    printer.Id=match.Id;printer.name=match.name;
                    Compare(json.Serialize(match)==json.Serialize(printer),"Imprimante « "+printer.name+" » — "+Scope(target.group,target.name));
                }else{
                    printer.Id=AvailableId(printerIds,printer.Id);
                    target.printers.Add(printer);printerNames.Add(printer.name,printer);printers++;match=printer;
                }
                links.Add(original,"printer:"+match.Id);
            }
        }
        foreach(var row in source.Knowledge.OrderBy(r=>r.Kind=="Equipment"?0:1)){
            SiteConfig site;
            if(!targets.TryGetValue(LocationKey(row.Group,row.Site),out site)){
                skipped++;report.AppendLine("  Site introuvable, fiche ignorée : « "+row.Title+" » — "+Scope(row.Group,row.Site));continue;
            }
            row.Group=site.group;row.Site=site.name;
            if(row.Kind=="Equipment"&&row.Category=="Agent GLPI")try{row.Address=EquipmentValidation.Tag(row.Address);}
            catch(ArgumentException){skipped++;report.AppendLine("  Tag GLPI invalide, fiche ignorée — "+Scope(row.Group,row.Site));continue;}

            string original=row.Id;
            string missingLink=null,mapped;
            if(!String.IsNullOrWhiteSpace(row.EquipmentId)){
                if(links.TryGetValue(row.EquipmentId,out mapped))row.EquipmentId=mapped;
                else{missingLink=row.EquipmentId;row.EquipmentId="";}
            }
            var key=ContentKey(row);
            KnowledgeEntry match;
            bool sameId=byId.TryGetValue(row.Id,out match)&&match.Kind==row.Kind&&Same(match.Group,row.Group)&&Same(match.Site,row.Site);
            if(!sameId)byContent.TryGetValue(key,out match);
            if(match!=null){
                Compare(missingLink==null&&SameContent(match,row),"Fiche « "+row.Title+" » — "+Scope(row.Group,row.Site));
            }else{
                if(byId.ContainsKey(row.Id))do{row.Id=Guid.NewGuid().ToString("N");}while(byId.ContainsKey(row.Id));
                if(missingLink!=null){unlinked++;report.AppendLine("  Lien à réassocier : « "+row.Title+" » — "+Scope(row.Group,row.Site));}
                merged.Knowledge.Add(row);byId.Add(row.Id,row);byContent.Add(key,row);match=row;
                if(row.Kind=="Equipment")equipment++;else procedures++;
            }
            if(row.Kind=="Equipment")links.Add(original,match.Id);
        }
        report.AppendLine("  "+(groups+sites+printers+equipment+procedures-before)+" ajout(s) depuis ce fichier.");
    }
    static bool SameContent(KnowledgeEntry a,KnowledgeEntry b){
        return Same(a.Title,b.Title)&&a.Category==b.Category&&
            Enumerable.SequenceEqual(new[]{a.EquipmentId,a.Equipment,a.Address,a.Port,a.AeTitle,a.Contact,a.Procedure,a.Notes}.Select(v=>v??""),
                                     new[]{b.EquipmentId,b.Equipment,b.Address,b.Port,b.AeTitle,b.Contact,b.Procedure,b.Notes}.Select(v=>v??""),StringComparer.Ordinal);
    }
    void Compare(bool identical,string label){
        if(identical){duplicates++;return;}
        conflicts++;report.AppendLine("  Conflit : "+label+". Version déjà présente conservée.");
    }
}
