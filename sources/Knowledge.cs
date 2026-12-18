using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;

public class KnowledgeEntry {
    public string Kind {get;set;} public string EquipmentId {get;set;}
    public string Id {get;set;} public string Group {get;set;} public string Site {get;set;}
    public string Category {get;set;} public string Title {get;set;} public string Equipment {get;set;}
    public string Address {get;set;} public string Port {get;set;} public string AeTitle {get;set;}
    public string Contact {get;set;} public string Procedure {get;set;} public string Notes {get;set;}
    public string Updated {get;set;}
}
public class PrinterKnowledgeEntry : KnowledgeEntry { }
public sealed class KnowledgeStore {
    public readonly string Path;public List<KnowledgeEntry> Entries=new List<KnowledgeEntry>();string snapshot;
    public KnowledgeStore(string path){Path=path;}
    static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=16*1024*1024};}
    static List<KnowledgeEntry> Parse(string value){
        var rows=Serializer().Deserialize<List<KnowledgeEntry>>(value);
        if(rows==null||rows.Any(r=>r==null||String.IsNullOrWhiteSpace(r.Id)||String.IsNullOrWhiteSpace(r.Title)||String.IsNullOrWhiteSpace(r.Group)||String.IsNullOrWhiteSpace(r.Site))||rows.Select(r=>r.Id).Distinct().Count()!=rows.Count)throw new Exception("Format de base de connaissances invalide.");
        return rows;
    }
    bool Unified {get{return String.Equals(System.IO.Path.GetFileName(Path),UnifiedStore.FileName,StringComparison.OrdinalIgnoreCase);}}
    public void Load(){if(Unified){Entries=UnifiedStore.Load(System.IO.Path.GetDirectoryName(Path)).Knowledge;snapshot=UnifiedStore.KnowledgeSnapshot(Entries);return;}string data=File.Exists(Path)?File.ReadAllText(Path,Encoding.UTF8):null;var rows=data==null?new List<KnowledgeEntry>():Parse(data);Entries=rows;snapshot=data;}
    public void Save(List<KnowledgeEntry> rows){
        string data=Serializer().Serialize(rows);Parse(data);
        if(Unified){UnifiedStore.SaveKnowledge(System.IO.Path.GetDirectoryName(Path),rows,snapshot);Entries=rows;snapshot=UnifiedStore.KnowledgeSnapshot(rows);return;}
        using(var guard=new FileStream(Path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            string current=File.Exists(Path)?File.ReadAllText(Path,Encoding.UTF8):null;
            if(current!=snapshot)throw new Exception("La base a été modifiée depuis son ouverture. Cliquez sur Actualiser avant de réessayer.");
            string temp=Path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllText(temp,data,new UTF8Encoding(false));if(File.Exists(Path))File.Replace(temp,Path,Path+".bak");else File.Move(temp,Path);}
            finally{if(File.Exists(temp))File.Delete(temp);}
            snapshot=data;Entries=rows;
        }
    }
    public static void Validate(KnowledgeEntry row,Catalog catalog){
        if(String.IsNullOrWhiteSpace(row.Title))throw new Exception("Indiquez un titre pour la fiche.");
        if(!catalog.sites.Any(s=>s.group==row.Group&&s.name==row.Site))throw new Exception("Choisissez un groupe/cabinet et un site existants.");
        if(!String.IsNullOrWhiteSpace(row.Kind)&&row.Kind!="Equipment"&&row.Kind!="Procedure")throw new Exception("TypeFiche doit être Equipment ou Procedure.");
        if(!new[]{"PACS","Modalité","Emplacement réseau","Poste Windows","Agent GLPI","Autre","Imprimante"}.Contains(row.Category))throw new Exception("Choisissez une catégorie.");
        if(row.Category=="Agent GLPI"){
            if(row.Kind!="Equipment")throw new ArgumentException("Un tag Agent GLPI doit être enregistré comme équipement.");
            row.Address=EquipmentValidation.Tag(row.Address);
        }
        int port;if(!String.IsNullOrWhiteSpace(row.Port)&&(!Int32.TryParse(row.Port,out port)||port<1||port>65535))throw new Exception("Le port doit être compris entre 1 et 65535, ou rester vide.");
        if(row.Category=="Poste Windows"&&row.Kind=="Equipment")row.Address=EquipmentValidation.Target(row.Address);
        if(row.Category=="Emplacement réseau"&&row.Kind!="Procedure")EquipmentEndpoint.NetworkLocation(row.Address);
    }
    public static string Text(KnowledgeEntry row){
        if(row.Category=="Agent GLPI")return "Agent GLPI\r\n"+row.Group+" / "+row.Site+"\r\n\r\nTag : "+row.Address;
        if(row.Kind=="Procedure")return row.Title+"\r\n"+row.Category+" • "+row.Group+" / "+row.Site+"\r\nMise à jour : "+row.Updated+"\r\nContact / support : "+row.Contact+"\r\n\r\nPROCÉDURE / SOLUTION\r\n"+row.Procedure+"\r\n\r\nNOTES\r\n"+row.Notes;
        return row.Title+"\r\n"+row.Category+" • "+row.Group+" / "+row.Site+"\r\nMise à jour : "+row.Updated+"\r\n\r\nÉquipement / logiciel : "+row.Equipment+"\r\nIP / nom / URL : "+row.Address+"\r\nPort : "+row.Port+"\r\nAE Title : "+row.AeTitle+"\r\nContact / support : "+row.Contact+"\r\n\r\nINFORMATIONS TECHNIQUES\r\n"+row.Procedure+"\r\n\r\nNOTES\r\n"+row.Notes;}
}

public class EquipmentEndpoint {
    public static string NetworkLocation(string address){
        string value=(address??"").Trim();
        if(!value.StartsWith(@"\\")||value.IndexOf('/')>=0)throw new Exception(@"Indiquez un chemin réseau complet, par exemple \\serveur\sauvegardes.");
        string[] parts=value.Substring(2).Split('\\');
        if(parts.Length<2||String.IsNullOrWhiteSpace(parts[0])||String.IsNullOrWhiteSpace(parts[1])||parts.Any(p=>p=="."||p==".."||p.IndexOfAny(new[]{':','*','?','"','<','>','|'})>=0))throw new Exception("Chemin de partage réseau invalide.");
        NetworkTools.Target(parts[0]);return value.TrimEnd('\\');
    }
    public string Host;public int? Port;
    public static EquipmentEndpoint Parse(string address,string configuredPort){
        var result=new EquipmentEndpoint();string value=(address??"").Trim();Uri uri;
        if(value.StartsWith("http://",StringComparison.OrdinalIgnoreCase)||value.StartsWith("https://",StringComparison.OrdinalIgnoreCase)){
            if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||String.IsNullOrWhiteSpace(uri.Host))throw new Exception("L'URL de la fiche n'est pas valide.");
            result.Host=NetworkTools.Target(uri.DnsSafeHost.Trim('[',']'));result.Port=uri.Port;
        }else if(value.StartsWith(@"\\")){value=NetworkLocation(value);result.Host=NetworkTools.Target(value.Substring(2).Split('\\')[0]);result.Port=445;}
        else result.Host=NetworkTools.Target(value);
        if(!String.IsNullOrWhiteSpace(configuredPort)){int port;if(!Int32.TryParse(configuredPort,out port)||port<1||port>65535)throw new Exception("Le port de la fiche est invalide.");result.Port=port;}
        return result;
    }
}

public partial class MainForm {
    List<KnowledgeEntry> CurrentKnowledgeEntries(){return knowledgeStore.Entries.Where(r=>r.Kind!="Equipment").ToList();}
    List<KnowledgeEntry> AllEquipmentEntries(){
        var result=new List<KnowledgeEntry>(knowledgeStore.Entries.Where(r=>r.Kind=="Equipment"&&r.Category!="Agent GLPI"));
        if(catalog!=null)foreach(var site in catalog.sites)foreach(var printer in site.printers){
            bool shared=!String.IsNullOrWhiteSpace(printer.share);
            string address=shared?printer.share.TrimStart('\\').Split('\\')[0]:printer.ip;
            result.Add(new PrinterKnowledgeEntry{
                Kind="Equipment",Id="printer:"+printer.Id,Group=site.group,Site=site.name,Category="Imprimante",Title=printer.name,
                Equipment=String.IsNullOrWhiteSpace(printer.model)?printer.driver:printer.model,Address=address,Port=shared?"445":printer.port.ToString(),AeTitle="",Contact="",Updated="Configuration actuelle des imprimantes",
                Procedure="Installation : espace Imprimantes.\r\nTests : bouton Tester dans Outils réseau.\r\nPour modifier cette configuration, ouvrez Base de données > Équipements.",
                Notes="Fiche liée automatiquement à la configuration des imprimantes.\r\nS/N : "+printer.serial+"\r\nEmplacement : "+printer.location+"\r\nPilote : "+printer.driver+"\r\nBac : "+printer.tray+"\r\nFormat : "+printer.paper+"\r\nPartage : "+printer.share
            });
        }
        return result;
    }
    Panel knowledgeWorkspace;KnowledgeStore knowledgeStore;Action openKnowledge;
    void UseKnowledgeTarget(KnowledgeEntry row,int? chosenPort){
        if(toolBusy){MessageBox.Show(this,"Terminez ou arrêtez le test en cours avant de changer de cible.","Outils réseau");return;}
        row=ResolveKnowledgeTarget(row);if(row.Category=="Agent GLPI")return;
        try {
            var endpoint=EquipmentEndpoint.Parse(row.Address,row.Port);int? port=chosenPort??endpoint.Port;
            if(!port.HasValue){
                using(var prompt=new Form{Text="Choisir le port TCP",ClientSize=new Size(490,165),StartPosition=FormStartPosition.CenterParent,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false}){
                    var hint=new Label{Text="La fiche ne précise aucun port. Choisissez le port à tester :",AutoSize=true,Location=new Point(16,16)};
                    var input=new NumericUpDown{Minimum=1,Maximum=65535,Value=104,Location=new Point(16,53),Width=145};var ok=new Button{Text="Utiliser cette cible",DialogResult=DialogResult.OK};ok.SetBounds(252,106,220,36);prompt.Controls.AddRange(new Control[]{hint,input,ok});ImpAppearance.Dialog(prompt);if(prompt.ShowDialog(this)!=DialogResult.OK)return;port=(int)input.Value;
                }
            }
            toolTarget.Text=endpoint.Host;toolPort.Value=port.Value;toolsWorkspace.Controls.OfType<ComboBox>().Single().SelectedIndex=0;
            switchWorkspace(true);toolResults.AppendText("\r\nCible sélectionnée : "+row.Group+" / "+row.Site+" • "+row.Category+" • "+row.Title+"\r\nAdresse : "+endpoint.Host+" • port TCP : "+port.Value+"\r\nChoisissez une vérification pour interroger cet équipement.\r\n");
        }catch(Exception ex){MessageBox.Show(this,"Impossible de reprendre cet équipement : "+ex.Message,"Outils réseau");}
    }
    void OpenEquipmentPicker(){
        if(toolBusy){MessageBox.Show(this,"Terminez ou arrêtez le test en cours avant de changer de cible.");return;}
        try{knowledgeStore.Load();}catch(Exception ex){MessageBox.Show(this,"La base de connaissances ne peut pas être ouverte : "+ex.Message);return;}
        using(var window=new Form{Text="Choisir un équipement — Base de données",ClientSize=new Size(950,570),MinimumSize=new Size(966,609),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var group=new ThemedComboBox{Name="EquipmentGroup",DropDownStyle=ComboBoxStyle.DropDownList};group.SetBounds(18,45,430,30);
            var site=new ThemedComboBox{Name="EquipmentSite",DropDownStyle=ComboBoxStyle.DropDownList};site.SetBounds(470,45,460,30);site.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            var search=new TextBox{Name="EquipmentSearch",Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};search.SetBounds(140,94,790,30);
            var list=new EmptyStateListView{Name="EquipmentList",View=View.Details,FullRowSelect=true,MultiSelect=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};list.SetBounds(18,144,912,290);list.Columns.Add("Équipement",250);list.Columns.Add("Catégorie",95);list.Columns.Add("Adresse",270);list.Columns.Add("Port",75);list.Columns.Add("Site",180);list.Columns.Add("Groupe",180);
            var port=new NumericUpDown{Name="EquipmentPort",Minimum=1,Maximum=65535,Value=104,Anchor=AnchorStyles.Bottom|AnchorStyles.Left};port.SetBounds(140,452,120,30);
            var hint=new Label{Text="Choisissez une fiche renseignée dans la base de connaissances.",AutoSize=true,Anchor=AnchorStyles.Bottom|AnchorStyles.Left};hint.Location=new Point(280,457);
            var use=new Button{Text="Utiliser cette cible",Enabled=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};use.SetBounds(540,514,220,38);var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};cancel.SetBounds(774,514,156,38);
            window.Controls.AddRange(new Control[]{new Label{Text="Groupe / Cabinet",AutoSize=true,Location=new Point(18,17)},group,new Label{Text="Site",AutoSize=true,Location=new Point(470,17)},site,new Label{Text="Rechercher",AutoSize=true,Location=new Point(18,99)},search,list,new Label{Text="Port TCP à tester",AutoSize=true,Anchor=AnchorStyles.Bottom|AnchorStyles.Left,Location=new Point(18,457)},port,hint,use,cancel});
            bool binding=false;Action filter=delegate{if(binding)return;list.Items.Clear();foreach(var row in AllEquipmentEntries().Where(r=>r.Category!="Agent GLPI"&&!String.IsNullOrWhiteSpace(r.Address)&&catalog!=null&&catalog.sites.Any(s=>s.group==r.Group&&s.name==r.Site)&&(group.SelectedIndex<=0||r.Group==(string)group.SelectedItem)&&(site.SelectedIndex<=0||r.Site==(string)site.SelectedItem)&&SearchTools.Contains(KnowledgeStore.Text(r),search.Text)).OrderBy(r=>r.Title))list.Items.Add(new ListViewItem(new[]{row.Title,row.Category,row.Address,row.Port,row.Site,row.Group}){Tag=row,ForeColor=ImpAppearance.Ink});list.EmptyMessage=AllEquipmentEntries().Any(r=>r.Category!="Agent GLPI"&&!String.IsNullOrWhiteSpace(r.Address))?"Aucun équipement ne correspond aux filtres.\r\nVérifiez le groupe, le site et la recherche.":"Aucun équipement disponible pour le moment.\r\nAjoutez une fiche dans Base de données, avec une adresse IP, un nom ou une URL.";ImpAppearance.Rows(list);use.Enabled=false;use.Text=list.Items.Count==0?"Aucun équipement disponible":"Sélectionnez un équipement";hint.Text=list.Items.Count+" équipement(s) avec une adresse renseignée.";};
            group.Items.Add("Tous les groupes / cabinets");if(catalog!=null)group.Items.AddRange(catalog.groups.Cast<object>().ToArray());group.SelectedIndexChanged+=delegate{binding=true;site.Items.Clear();site.Items.Add("Tous les sites");if(catalog!=null)foreach(string name in catalog.sites.Where(s=>group.SelectedIndex<=0||s.group==(string)group.SelectedItem).Select(s=>s.name).Distinct())site.Items.Add(name);site.SelectedIndex=0;binding=false;filter();};site.SelectedIndexChanged+=delegate{filter();};search.TextChanged+=delegate{filter();};group.SelectedIndex=0;
            list.SelectedIndexChanged+=delegate{use.Enabled=false;use.Text="Sélectionnez un équipement";if(list.SelectedItems.Count!=1)return;var row=(KnowledgeEntry)list.SelectedItems[0].Tag;try{var endpoint=EquipmentEndpoint.Parse(row.Address,row.Port);port.Value=endpoint.Port??104;hint.Text=endpoint.Port.HasValue?"Adresse et port repris de la fiche.":"Port absent de la fiche : choisissez le port à tester.";use.Enabled=true;use.Text="Utiliser cette cible";}catch(Exception ex){use.Text="Adresse / port à corriger";hint.Text=ex.Message;}};
            KnowledgeEntry selected=null;use.Click+=delegate{if(list.SelectedItems.Count==1){selected=(KnowledgeEntry)list.SelectedItems[0].Tag;window.DialogResult=DialogResult.OK;}};list.DoubleClick+=delegate{if(use.Enabled)use.PerformClick();};window.CancelButton=cancel;ImpAppearance.Dialog(window);ImpAppearance.StrongWorkspace(window);
            if(window.ShowDialog(this)==DialogResult.OK&&selected!=null)UseKnowledgeTarget(selected,(int)port.Value);
        }
    }
    KnowledgeEntry EditEquipment(KnowledgeEntry original,string initialGroup,string initialSite,string initialType="PACS"){
        using(var window=new Form{Text=original==null?"Ajouter un équipement":"Modifier un équipement",ClientSize=new Size(850,760),MinimumSize=new Size(866,799),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var group=new ThemedComboBox{Name="EntryGroup",DropDownStyle=ComboBoxStyle.DropDownList};var site=new ThemedComboBox{Name="EntrySite",DropDownStyle=ComboBoxStyle.DropDownList};var category=new ThemedComboBox{Name="EntryCategory",DropDownStyle=ComboBoxStyle.DropDownList};category.FormattingEnabled=true;category.Format+=delegate(object sender,ListControlConvertEventArgs e){if(Equals(e.ListItem,"Autre"))e.Value="Autre...";};category.Items.AddRange(new object[]{"PACS","Modalité","Emplacement réseau","Poste Windows","Autre"});category.SelectedItem=original==null?initialType:original.Category;
            var title=new TextBox{Name="EntryTitle"};var equipment=new TextBox();var address=new TextBox();var port=new TextBox();var ae=new TextBox();var contact=new TextBox();
            Control[] fields={group,site,category,title,equipment,address,port,ae,contact};string[] captions={"Groupe / Cabinet *","Site *","Catégorie *","Titre *","Équipement / logiciel","IP / nom / URL","Port TCP","AE Title","Contact / support"};
            for(int i=0;i<fields.Length;i++){var label=new Label{Text=captions[i],AutoSize=true,Location=new Point(18,20+i*39)};fields[i].SetBounds(196,16+i*39,630,30);fields[i].Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;window.Controls.Add(label);window.Controls.Add(fields[i]);}
            if(original!=null){title.Text=original.Title;equipment.Text=original.Equipment;address.Text=original.Address;port.Text=original.Port;ae.Text=original.AeTitle;contact.Text=original.Contact;}
            var addressCaption=window.Controls.OfType<Label>().Single(l=>l.Text=="IP / nom / URL");
            Action networkFields=delegate{bool share=(string)category.SelectedItem=="Emplacement réseau";addressCaption.Text=share?"Chemin UNC *":"IP / nom / URL";ae.Enabled=!share;if(share&&String.IsNullOrWhiteSpace(port.Text))port.Text="445";};category.SelectedIndexChanged+=delegate{networkFields();};networkFields();
            group.Items.AddRange(catalog.groups.Cast<object>().ToArray());group.SelectedIndexChanged+=delegate{site.Items.Clear();foreach(var s in catalog.sites.Where(s=>s.group==(string)group.SelectedItem))site.Items.Add(s.name);if(site.Items.Count>0)site.SelectedIndex=0;};group.SelectedItem=original==null?initialGroup:original.Group;if(group.SelectedIndex<0&&original==null&&group.Items.Count>0)group.SelectedIndex=0;site.SelectedItem=original==null?initialSite:original.Site;if(original==null&&site.SelectedIndex<0&&site.Items.Count>0)site.SelectedIndex=0;
            var procedure=new TextBox{Name="EntryProcedure",Multiline=true,ScrollBars=ScrollBars.Vertical,AcceptsReturn=true,Text=original==null?"":original.Procedure};procedure.SetBounds(18,404,808,156);procedure.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            var notes=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,AcceptsReturn=true,Text=original==null?"":original.Notes};notes.SetBounds(18,594,808,91);notes.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;
            window.Controls.AddRange(new Control[]{new Label{Text="Informations techniques / fonctionnement",AutoSize=true,Location=new Point(18,378)},procedure,new Label{Text="Notes complémentaires",AutoSize=true,Location=new Point(18,568)},notes});
            var save=new Button{Text="Enregistrer",Anchor=AnchorStyles.Bottom|AnchorStyles.Right};save.SetBounds(510,710,150,36);var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};cancel.SetBounds(674,710,152,36);window.Controls.AddRange(new Control[]{save,cancel});window.CancelButton=cancel;
            KnowledgeEntry result=null;save.Click+=delegate{var row=new KnowledgeEntry{Kind="Equipment",Id=original==null?Guid.NewGuid().ToString("N"):original.Id,Group=group.SelectedItem as string,Site=site.SelectedItem as string,Category=category.SelectedItem as string,Title=title.Text.Trim(),Equipment=equipment.Text.Trim(),Address=address.Text.Trim(),Port=port.Text.Trim(),AeTitle=ae.Text.Trim(),Contact=contact.Text.Trim(),Procedure=procedure.Text,Notes=notes.Text,Updated=DateTime.Now.ToString("dd/MM/yyyy HH:mm")};try{KnowledgeStore.Validate(row,catalog);result=row;window.DialogResult=DialogResult.OK;}catch(Exception ex){MessageBox.Show(window,ex.Message,"Fiche incomplète");}};
            ImpAppearance.Dialog(window);ImpAppearance.StrongWorkspace(window);return window.ShowDialog(this)==DialogResult.OK?result:null;
        }
    }
}




