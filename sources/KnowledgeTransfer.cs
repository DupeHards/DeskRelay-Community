using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;

public static class KnowledgeTransfer {
    public static readonly string[] Headers={"Id","Groupe","Site","Categorie","Titre","Equipement","Adresse","Port","AETitle","Contact","Procedure","Notes","MiseAJour","TypeFiche","EquipementLieId"};
    public static string Csv(IEnumerable<KnowledgeEntry> entries){
        var text=new StringBuilder(String.Join(";",Headers)+"\r\n");
        foreach(var r in entries){var cells=new[]{r.Id,r.Group,r.Site,r.Category,r.Title,r.Equipment,r.Address,r.Port,r.AeTitle,r.Contact,r.Procedure,r.Notes,r.Updated,UnifiedStore.InferKind(r),r.EquipmentId};text.AppendLine(String.Join(";",cells.Select(s=>"\""+(s??"").Replace("\"","\"\"")+"\"")));}return text.ToString();
    }
    public static List<string[]> ParseCsv(string data,char separator){
        var rows=new List<string[]>();var row=new List<string>();var cell=new StringBuilder();bool quoted=false,closed=false;
        for(int i=0;i<data.Length;i++){
            char c=data[i];if(quoted){if(c=='"'){if(i+1<data.Length&&data[i+1]=='"'){cell.Append('"');i++;}else{quoted=false;closed=true;}}else cell.Append(c);continue;}
            if(c=='"'){if(cell.Length>0||closed)throw new Exception("CSV : guillemet inattendu.");quoted=true;continue;}
            if(c==separator){row.Add(cell.ToString());cell.Clear();closed=false;continue;}
            if(c=='\r'||c=='\n'){if(c=='\r'&&i+1<data.Length&&data[i+1]=='\n')i++;row.Add(cell.ToString());if(row.Any(s=>s.Length>0))rows.Add(row.ToArray());row.Clear();cell.Clear();closed=false;continue;}
            if(closed)throw new Exception("CSV : caractère après un champ entre guillemets.");cell.Append(c);
        }
        if(quoted)throw new Exception("CSV : guillemet de fermeture manquant.");
        if(cell.Length>0||row.Count>0||closed){row.Add(cell.ToString());if(row.Any(s=>s.Length>0))rows.Add(row.ToArray());}return rows;
    }
    public static List<KnowledgeEntry> Read(string path){
        string data=File.ReadAllText(path,new UTF8Encoding(false,true)).TrimStart('\uFEFF');
        if(System.IO.Path.GetExtension(path).Equals(".json",StringComparison.OrdinalIgnoreCase)){
            var rows=data.TrimStart().StartsWith("{")?UnifiedStore.ReadPortable(path).Knowledge:new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.Deserialize<List<KnowledgeEntry>>(data);if(rows==null||rows.Any(r=>r==null))throw new Exception("Le JSON doit contenir une liste de fiches DeskRelay.");return rows;
        }
        string first=data.Split(new[]{'\r','\n'},2)[0];var table=ParseCsv(data,first.Contains(";")?';':',');
        if(table.Count==0)throw new Exception("Le fichier est vide.");var header=table[0].Select(s=>s.Trim()).ToArray();
        if(header.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=header.Length)throw new Exception("CSV : colonnes en double.");
        foreach(string required in new[]{"Groupe","Site","Categorie","Titre"})if(!header.Contains(required,StringComparer.OrdinalIgnoreCase))throw new Exception("Colonne obligatoire absente : "+required+". Utilisez le modèle CSV DeskRelay.");
        var entries=new List<KnowledgeEntry>();for(int i=1;i<table.Count;i++){
            var cells=table[i];if(cells.Length!=header.Length)throw new Exception("CSV : nombre de champs incorrect à l'enregistrement "+(i+1)+".");
            Func<string,string> get=name=>{int j=Array.FindIndex(header,h=>String.Equals(h,name,StringComparison.OrdinalIgnoreCase));return j<0?"":cells[j];};
            entries.Add(new KnowledgeEntry{Id=get("Id"),Group=get("Groupe").Trim(),Site=get("Site").Trim(),Category=get("Categorie").Trim(),Title=get("Titre").Trim(),Equipment=get("Equipement"),Address=get("Adresse"),Port=get("Port").Trim(),AeTitle=get("AETitle"),Contact=get("Contact"),Procedure=get("Procedure"),Notes=get("Notes"),Updated=get("MiseAJour"),Kind=get("TypeFiche"),EquipmentId=get("EquipementLieId")});
        }return entries;
    }
    public static string Key(KnowledgeEntry r){return String.Join("\u001f",new[]{UnifiedStore.InferKind(r),r.Group,r.Site,r.Category,r.Title}.Select(s=>(s??"").Trim().ToUpperInvariant()));}
    public static KnowledgeEntry Match(List<KnowledgeEntry> existing,KnowledgeEntry row){
        var byId=String.IsNullOrWhiteSpace(row.Id)?null:existing.FirstOrDefault(r=>r.Id==row.Id);
        var sameKey=existing.Where(r=>Key(r)==Key(row)).ToList();
        if(byId==null&&sameKey.Count>1)throw new Exception("Plusieurs fiches existantes portent ce titre dans ce site. Renseignez leur Id pour les distinguer.");
        var byKey=byId!=null&&sameKey.Any(r=>r.Id==byId.Id)?byId:sameKey.FirstOrDefault();
        if(byId!=null&&byKey!=null&&byId.Id!=byKey.Id)throw new Exception("Conflit : l'identifiant et le titre désignent deux fiches différentes.");return byId??byKey;
    }
    public static List<KnowledgeEntry> Merge(List<KnowledgeEntry> existing,List<KnowledgeEntry> selected,Catalog catalog,bool update){
        var result=new List<KnowledgeEntry>(existing);var keys=new HashSet<string>();var ids=new HashSet<string>();
        foreach(var row in selected){KnowledgeStore.Validate(row,catalog);if(!keys.Add(Key(row))||!String.IsNullOrWhiteSpace(row.Id)&&!ids.Add(row.Id))throw new Exception("Fiches en double dans la sélection importée.");var match=Match(result,row);if(match!=null&&!update)continue;
            var copy=new JavaScriptSerializer().Deserialize<KnowledgeEntry>(new JavaScriptSerializer().Serialize(row));
            copy.Id=match!=null?match.Id:String.IsNullOrWhiteSpace(copy.Id)?Guid.NewGuid().ToString("N"):copy.Id;
            if(String.IsNullOrWhiteSpace(copy.Updated))copy.Updated=DateTime.Now.ToString("dd/MM/yyyy HH:mm");
            if(match!=null)result.Remove(match);result.Add(copy);
        }return result;
    }
}

public partial class MainForm {
    void OpenKnowledgeTransfer(bool importing){
        List<KnowledgeEntry> source;
        try{knowledgeStore.Load();if(importing){using(var pick=new OpenFileDialog{Title="Importer des fiches",Filter="CSV UTF-8 DeskRelay (*.csv)|*.csv|Base DeskRelay (*.json)|*.json"}){if(pick.ShowDialog(this)!=DialogResult.OK)return;source=KnowledgeTransfer.Read(pick.FileName);}}else source=knowledgeStore.Entries.ToList();}
        catch(Exception ex){MessageBox.Show(this,"Ouverture impossible : "+ex.Message,"Import / Export");return;}
        ShowKnowledgeTransfer(importing,source);
    }
    void ShowKnowledgeTransfer(bool importing,List<KnowledgeEntry> source){
        using(var window=new Form{Text=importing?"Importer des fiches — Aperçu et sélection":"Exporter des fiches — Sélection",ClientSize=new Size(1140,720),MinimumSize=new Size(1156,759),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var intro=new Label{Text=importing?"Cochez les fiches à importer. Les lignes à corriger ne sont pas importables. Les groupes et sites doivent déjà exister.":"Cochez les fiches manuelles à exporter. Format : CSV UTF-8, séparateur point-virgule, compatible Excel et réimportable dans DeskRelay.",AutoSize=true,Location=new Point(18,18)};
            var group=new ThemedComboBox{Name="TransferGroup",DropDownStyle=ComboBoxStyle.DropDownList};group.SetBounds(18,84,280,30);
            var site=new ThemedComboBox{Name="TransferSite",DropDownStyle=ComboBoxStyle.DropDownList};site.SetBounds(312,84,270,30);
            var category=new ThemedComboBox{Name="TransferCategory",DropDownStyle=ComboBoxStyle.DropDownList};category.SetBounds(596,84,180,30);category.FormattingEnabled=true;category.Format+=delegate(object sender,ListControlConvertEventArgs e){if(Equals(e.ListItem,"Autre"))e.Value="Autre...";};category.Items.AddRange(new object[]{"Toutes catégories","PACS","Modalité","Emplacement réseau","Poste Windows","Agent GLPI","Autre"});category.SelectedIndex=0;
            var search=new TextBox{Name="TransferSearch",Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};search.SetBounds(790,84,332,30);
            var all=new Button{Text="Cocher les résultats"};all.SetBounds(18,136,210,36);var none=new Button{Text="Décocher les résultats"};none.SetBounds(240,136,225,36);
            var mode=new ThemedComboBox{Name="TransferMode",DropDownStyle=ComboBoxStyle.DropDownList,Visible=importing};mode.SetBounds(488,136,634,30);mode.Items.AddRange(new object[]{"Fiches existantes : ignorer (conserver la version actuelle)","Fiches existantes : remplacer par la version importée"});mode.SelectedIndex=0;
            var list=new EmptyStateListView{Name="TransferList",View=View.Details,CheckBoxes=true,FullRowSelect=true,ShowItemToolTips=true,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};list.SetBounds(18,190,1104,354);list.Columns.Add("Titre",225);list.Columns.Add("Groupe",150);list.Columns.Add("Site",145);list.Columns.Add("Catégorie",100);list.Columns.Add("Adresse",170);list.Columns.Add("État",360);list.EmptyMessage="Aucune fiche ne correspond aux filtres.";
            var explanation=new TextBox{Name="TransferDetail",ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};explanation.SetBounds(18,558,1104,62);
            var count=new Label{AutoSize=true,Anchor=AnchorStyles.Bottom|AnchorStyles.Left};count.Location=new Point(18,635);
            var commit=new Button{Name="TransferCommit",Text=importing?"Importer la sélection":"Exporter en CSV",Anchor=AnchorStyles.Bottom|AnchorStyles.Right};commit.SetBounds(702,666,250,38);var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};cancel.SetBounds(966,666,156,38);
            window.Controls.AddRange(new Control[]{intro,new Label{Text="Groupe / Cabinet",AutoSize=true,Location=new Point(18,56)},group,new Label{Text="Site",AutoSize=true,Location=new Point(312,56)},site,new Label{Text="Catégorie",AutoSize=true,Location=new Point(596,56)},category,new Label{Text="Rechercher",AutoSize=true,Location=new Point(790,56)},search,all,none,mode,list,explanation,count,commit,cancel});
            var errors=new Dictionary<int,string>();var existing=new Dictionary<int,bool>();var selected=new HashSet<int>();var seenKeys=new HashSet<string>();var seenIds=new HashSet<string>();
            for(int i=0;i<source.Count;i++){
                var row=source[i];try{if(importing){KnowledgeStore.Validate(row,catalog);if(!seenKeys.Add(KnowledgeTransfer.Key(row))||!String.IsNullOrWhiteSpace(row.Id)&&!seenIds.Add(row.Id))throw new Exception("Fiche en double dans le fichier importé.");existing[i]=KnowledgeTransfer.Match(knowledgeStore.Entries,row)!=null;}else existing[i]=false;}
                catch(Exception ex){errors[i]=ex.Message;}
            }
            bool binding=false;
            Action updateCount=delegate{int hidden=selected.Count(i=>!list.Items.Cast<ListViewItem>().Any(item=>(int)item.Tag==i));count.Text=selected.Count+" fiche(s) cochée(s), dont "+hidden+" hors filtre • "+errors.Count+" ligne(s) à corriger";commit.Enabled=selected.Count>0;};
            Action refresh=delegate{if(binding)return;binding=true;list.BeginUpdate();list.Items.Clear();for(int i=0;i<source.Count;i++){var row=source[i];if(group.SelectedIndex>0&&row.Group!=(string)group.SelectedItem||site.SelectedIndex>0&&row.Site!=(string)site.SelectedItem||category.SelectedIndex>0&&row.Category!=(string)category.SelectedItem||!SearchTools.Contains(KnowledgeStore.Text(row),search.Text))continue;
                string state=errors.ContainsKey(i)?"À corriger : "+errors[i]:!importing?"Prête à exporter":existing[i]?(mode.SelectedIndex==0?"Existante — sera ignorée":"Existante — sera remplacée"):"Nouvelle fiche";
                var item=new ListViewItem(new[]{row.Title,row.Group,row.Site,row.Category,row.Address,state}){Tag=i,Checked=selected.Contains(i),ToolTipText=state,ForeColor=errors.ContainsKey(i)?ImpAppearance.Warning:ImpAppearance.Ink};list.Items.Add(item);}
                list.EndUpdate();ImpAppearance.Rows(list);binding=false;updateCount();};
            Action bindSites=delegate{binding=true;site.Items.Clear();site.Items.Add("Tous les sites");foreach(string s in source.Where(r=>group.SelectedIndex<=0||r.Group==(string)group.SelectedItem).Select(r=>r.Site).Where(s=>!String.IsNullOrWhiteSpace(s)).Distinct().OrderBy(s=>s))site.Items.Add(s);site.SelectedIndex=0;binding=false;refresh();};
            group.Items.Add("Tous les groupes / cabinets");group.Items.AddRange(source.Select(r=>r.Group).Where(s=>!String.IsNullOrWhiteSpace(s)).Distinct().OrderBy(s=>s).Cast<object>().ToArray());group.SelectedIndexChanged+=delegate{bindSites();};group.SelectedIndex=0;site.SelectedIndexChanged+=delegate{refresh();};category.SelectedIndexChanged+=delegate{refresh();};search.TextChanged+=delegate{refresh();};mode.SelectedIndexChanged+=delegate{refresh();};
            list.ItemCheck+=delegate(object sender,ItemCheckEventArgs e){if(binding)return;int index=(int)list.Items[e.Index].Tag;if(errors.ContainsKey(index)){e.NewValue=CheckState.Unchecked;explanation.Text=errors[index];return;}if(e.NewValue==CheckState.Checked)selected.Add(index);else selected.Remove(index);updateCount();};
            list.SelectedIndexChanged+=delegate{if(list.SelectedItems.Count==1){int i=(int)list.SelectedItems[0].Tag;explanation.Text=errors.ContainsKey(i)?errors[i]:KnowledgeStore.Text(source[i]);}};
            all.Click+=delegate{foreach(ListViewItem item in list.Items)if(!errors.ContainsKey((int)item.Tag))item.Checked=true;};none.Click+=delegate{foreach(ListViewItem item in list.Items)item.Checked=false;};
            commit.Click+=delegate{
                try{var chosen=selected.OrderBy(i=>i).Select(i=>source[i]).ToList();if(chosen.Count==0)return;
                    if(importing){int replacements=mode.SelectedIndex==1?chosen.Count(r=>KnowledgeTransfer.Match(knowledgeStore.Entries,r)!=null):0;
                        if(replacements>0&&MessageBox.Show(window,replacements+" fiche(s) existante(s) vont être remplacées par les versions sélectionnées. Les champs vides du fichier effaceront les valeurs actuelles correspondantes. Continuer ?","Confirmer le remplacement",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                        int skipped=mode.SelectedIndex==0?chosen.Count(r=>KnowledgeTransfer.Match(knowledgeStore.Entries,r)!=null):0;int before=knowledgeStore.Entries.Count;var result=KnowledgeTransfer.Merge(knowledgeStore.Entries,chosen,catalog,mode.SelectedIndex==1);knowledgeStore.Save(result);MessageBox.Show(window,(result.Count-before)+" nouvelle(s) fiche(s), "+replacements+" mise(s) à jour, "+skipped+" fiche(s) ignorée(s).\r\nSauvegarde précédente : DeskRelay-data.json.bak","Import terminé");
                    }else using(var save=new SaveFileDialog{Title="Exporter les fiches cochées",Filter="CSV UTF-8 (*.csv)|*.csv",DefaultExt="csv",FileName="connaissances-"+DateTime.Now.ToString("yyyyMMdd")+".csv"}){if(save.ShowDialog(window)!=DialogResult.OK)return;CheckDatabaseExport(save.FileName);File.WriteAllText(save.FileName,KnowledgeTransfer.Csv(chosen),new UTF8Encoding(true));MessageBox.Show(window,chosen.Count+" fiche(s) exportée(s).","Export terminé");}
                    window.DialogResult=DialogResult.OK;
                }catch(Exception ex){MessageBox.Show(window,"Opération impossible : "+ex.Message,"Import / Export");}
            };
            explanation.Text="Les cases cochées sont conservées lorsque vous changez les filtres. « Cocher / Décocher les résultats » agit seulement sur les lignes visibles.";
            window.CancelButton=cancel;ImpAppearance.Dialog(window);ImpAppearance.StrongWorkspace(window);ImpAppearance.Primary(commit);window.ShowDialog(this);
        }
    }
    void KnowledgeTransferHelp(){
        MessageBox.Show(this,"IMPORT CSV\r\nUtilisez le modèle DeskRelay, puis enregistrez en CSV UTF-8 dans Excel. Séparateur : point-virgule (virgule également acceptée).\r\n\r\nColonnes obligatoires : Groupe, Site, Categorie, Titre. Les groupes et sites doivent déjà exister. Catégories : PACS, Modalité, Emplacement réseau, Poste Windows, Agent GLPI ou Autre. Pour Agent GLPI, indiquez le tag dans Adresse et Equipment dans TypeFiche.\r\n\r\nAutres colonnes : Id, Equipement, Adresse, Port, AETitle, Contact, Procedure, Notes, MiseAJour. Les champs peuvent rester vides. TypeFiche : Equipment ou Procedure ; EquipementLieId : identifiant du matériel associé à une procédure. Si TypeFiche est vide, le type est déduit des champs techniques. Conservez Id pour mettre à jour les mêmes fiches. Les procédures sur plusieurs lignes sont acceptées dans des cellules entre guillemets.\r\n\r\nLes bases DeskRelay-data.json et les anciennes connaissances.json sont également importables : seules les fiches manuelles sont reprises ici, pas la configuration des sites et imprimantes. Un aperçu permet de filtrer, cocher les fiches et choisir d'ignorer ou de remplacer les fiches existantes.\r\n\r\nEXPORT\r\nCSV UTF-8 compatible Excel, réimportable sans perdre les procédures et notes.","Formats de la base de données");
    }
}





