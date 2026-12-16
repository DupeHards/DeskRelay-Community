using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

public static class CabinetGroups {
    public static void Add(Catalog catalog,string name) {
        SettingsStore.CheckName(name,true);
        if(catalog.groups.Any(g=>String.Equals(g,name,StringComparison.OrdinalIgnoreCase)))throw new Exception("Ce groupe/cabinet existe déjà.");
        catalog.groups.Add(name);
    }
    public static void Rename(Catalog catalog,string previous,string name) {
        SettingsStore.CheckName(name,true);
        if(catalog.groups.Any(g=>!String.Equals(g,previous,StringComparison.OrdinalIgnoreCase)&&String.Equals(g,name,StringComparison.OrdinalIgnoreCase)))throw new Exception("Ce groupe/cabinet existe déjà.");
        int index=catalog.groups.FindIndex(g=>g==previous);if(index<0)throw new Exception("Groupe introuvable.");catalog.groups[index]=name;
        foreach(var site in catalog.sites.Where(s=>s.group==previous))site.group=name;
    }
    public static void Delete(Catalog catalog,string name) {
        if(catalog.groups.Count<=1)throw new Exception("Conservez au moins un groupe/cabinet.");
        catalog.sites.RemoveAll(s=>s.group==name);catalog.groups.Remove(name);
    }
    public static void Move(Catalog catalog,int index,string target) {
        if(!catalog.groups.Contains(target))throw new Exception("Groupe de destination introuvable.");
        var site=catalog.sites[index];
        if(catalog.sites.Any(s=>s!=site&&String.Equals(s.group,target,StringComparison.OrdinalIgnoreCase)&&String.Equals(s.name,site.name,StringComparison.OrdinalIgnoreCase)))throw new Exception("Un site du même nom existe déjà dans ce groupe.");
        site.group=target;
    }
}
public partial class MainForm {
    ComboBox groups=new ThemedComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Name="CabinetGroups" };
    bool bindingGroups;
    int CurrentSiteIndex() { return catalog.sites.IndexOf(sites.SelectedItem as SiteConfig); }
    void BuildGroups() { Controls.Add(groups);groups.SelectedIndexChanged+=delegate{if(!bindingGroups)FillGroupSites(null);}; }
    void BindGroups(string group,string site) {
        bindingGroups=true;
        try { groups.Items.Clear();foreach(string item in catalog.groups)groups.Items.Add(item);groups.SelectedItem=group;if(groups.SelectedIndex<0&&groups.Items.Count>0)groups.SelectedIndex=0; }
        finally { bindingGroups=false; }
        FillGroupSites(site);
    }
    void FillGroupSites(string selected) {
        sites.Items.Clear();string group=groups.SelectedItem as string;
        if(catalog!=null)foreach(var site in catalog.sites.Where(s=>s.group==group))sites.Items.Add(site);
        var match=sites.Items.Cast<SiteConfig>().FirstOrDefault(s=>s.name==selected);
        if(match!=null)sites.SelectedItem=match;else if(sites.Items.Count>0)sites.SelectedIndex=0;
        ShowSite();
    }
    bool SaveGroups(Action<Catalog> change,string group,string site) {
        if(running||catalog==null)return false;
        try { var copy=json.Deserialize<Catalog>(json.Serialize(catalog));change(copy);UnifiedStore.SaveCatalog(root,copy,catalog);LoadCatalog();BindGroups(group,site);return true; }
        catch(Exception ex){SettingsError(ex);return false;}
    }
    Form CreateGroupsWindow() {
        var window=new Form { Text="Administration — Groupes / Cabinets",ClientSize=new Size(760,430),MinimumSize=new Size(776,469),StartPosition=FormStartPosition.CenterParent,Font=Font };
        var intro=new Label { Text="Organisez les cabinets, puis rattachez leurs sites dans Base de données > Groupes et sites.",AutoSize=true,Location=new Point(18,18) };
        var list=new ListView { View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false };list.SetBounds(18,55,724,280);list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;list.Columns.Add("Groupe / Cabinet",505);list.Columns.Add("Sites",120);
        Action refresh=delegate { string previous=list.SelectedItems.Count>0?list.SelectedItems[0].Text:null;list.Items.Clear();if(catalog!=null)foreach(var name in catalog.groups){var row=new ListViewItem(new[]{name,catalog.sites.Count(s=>s.group==name).ToString()});list.Items.Add(row);if(name==previous)row.Selected=true;}ImpAppearance.Rows(list); };
        var add=new Button { Text="+ Ajouter" };add.SetBounds(18,357,145,36);add.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
        var rename=new Button { Text="Renommer" };rename.SetBounds(175,357,145,36);rename.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
        var remove=new Button { Text="Supprimer" };remove.SetBounds(332,357,145,36);remove.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
        var close=new Button { Text="Fermer",DialogResult=DialogResult.Cancel };close.SetBounds(597,357,145,36);close.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
        Action<bool> edit=delegate(bool isRename) {
            if(isRename&&list.SelectedItems.Count!=1)return;
            string previous=isRename?list.SelectedItems[0].Text:null;
            using(var dialog=new Form { Text=isRename?"Renommer le groupe / cabinet":"Ajouter un groupe / cabinet",ClientSize=new Size(500,160),StartPosition=FormStartPosition.CenterParent,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false }) {
                var label=new Label { Text="Nom du groupe / cabinet",AutoSize=true,Location=new Point(16,16) };var input=new TextBox { Text=previous??"" };input.SetBounds(16,45,468,30);
                var save=new Button { Text="Enregistrer" };save.SetBounds(190,105,140,36);var cancel=new Button { Text="Annuler",DialogResult=DialogResult.Cancel };cancel.SetBounds(342,105,140,36);
                dialog.Controls.AddRange(new Control[]{label,input,save,cancel});dialog.AcceptButton=save;dialog.CancelButton=cancel;
                save.Click+=delegate{string name=input.Text.Trim();if(SaveGroups(c=>{if(isRename)CabinetGroups.Rename(c,previous,name);else CabinetGroups.Add(c,name);},name,null)){dialog.DialogResult=DialogResult.OK;refresh();}};
                ImpAppearance.Dialog(dialog);dialog.ShowDialog(window);
            }
        };
        add.Click+=delegate{edit(false);};rename.Click+=delegate{edit(true);};list.DoubleClick+=delegate{edit(true);};
        remove.Click+=delegate{if(list.SelectedItems.Count!=1)return;string name=list.SelectedItems[0].Text;int count=catalog.sites.Count(s=>s.group==name);if(MessageBox.Show(window,"Supprimer le groupe « "+name+" » et ses "+count+" site(s) de la configuration ? Les imprimantes Windows ne seront pas désinstallées.","Supprimer le groupe",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes){if(SaveGroups(c=>CabinetGroups.Delete(c,name),null,null))refresh();}};
        window.Controls.AddRange(new Control[]{intro,list,add,rename,remove,close});window.CancelButton=close;refresh();ImpAppearance.Dialog(window);return window;
    }
    void MoveCurrentSite(Form owner) {
        var site=sites.SelectedItem as SiteConfig;if(site==null)return;
        using(var dialog=new Form { Text="Déplacer le site — "+site.name,ClientSize=new Size(500,170),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false }) {
            var label=new Label { Text="Groupe / Cabinet de destination",AutoSize=true,Location=new Point(16,16) };var choose=new ThemedComboBox { DropDownStyle=ComboBoxStyle.DropDownList };choose.SetBounds(16,48,468,30);foreach(string group in catalog.groups)choose.Items.Add(group);choose.SelectedItem=site.group;
            var save=new Button { Text="Enregistrer" };save.SetBounds(190,115,140,36);var cancel=new Button { Text="Annuler",DialogResult=DialogResult.Cancel };cancel.SetBounds(342,115,140,36);
            save.Click+=delegate{string target=choose.SelectedItem as string;if(target!=null&&SaveGroups(c=>CabinetGroups.Move(c,CurrentSiteIndex(),target),target,site.name))dialog.DialogResult=DialogResult.OK;};
            dialog.Controls.AddRange(new Control[]{label,choose,save,cancel});dialog.AcceptButton=save;dialog.CancelButton=cancel;ImpAppearance.Dialog(dialog);dialog.ShowDialog(owner);
        }
    }
}

