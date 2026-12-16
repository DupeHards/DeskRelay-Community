using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

public class EquipmentLink {
    public string Id,Name;
    public override string ToString(){return Name;}
}
public partial class MainForm {
    KnowledgeEntry ResolveKnowledgeTarget(KnowledgeEntry row){
        if(String.IsNullOrWhiteSpace(row.EquipmentId))return row;
        return AllEquipmentEntries().FirstOrDefault(e=>e.Id==row.EquipmentId)??new KnowledgeEntry{Title=row.Title,Group=row.Group,Site=row.Site,Category=row.Category};
    }
    KnowledgeEntry EditProcedure(KnowledgeEntry original,string initialGroup,string initialSite){
        using(var window=new Form{Text=original==null?"Ajouter une procédure":"Modifier la procédure",ClientSize=new Size(880,760),MinimumSize=new Size(896,799),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var group=new ThemedComboBox{Name="ProcedureGroup",DropDownStyle=ComboBoxStyle.DropDownList};var site=new ThemedComboBox{Name="ProcedureSite",DropDownStyle=ComboBoxStyle.DropDownList};var category=new ThemedComboBox{Name="ProcedureCategory",DropDownStyle=ComboBoxStyle.DropDownList};category.Items.AddRange(new object[]{"PACS","Modalité","Imprimante","Emplacement réseau","Poste Windows","Autre"});category.SelectedItem=original==null?"Autre":original.Category;category.FormattingEnabled=true;category.Format+=delegate(object sender,ListControlConvertEventArgs e){if(Equals(e.ListItem,"Autre"))e.Value="Autre...";};var title=new TextBox{Name="ProcedureTitle",Text=original==null?"":original.Title};var link=new ThemedComboBox{Name="ProcedureEquipment",DropDownStyle=ComboBoxStyle.DropDownList};var contact=new TextBox{Text=original==null?"":original.Contact};
            Control[] fields={group,site,category,title,link,contact};string[] names={"Groupe / Cabinet *","Site *","Catégorie *","Titre de la procédure *","Équipement associé","Contact / support"};for(int i=0;i<fields.Length;i++){window.Controls.Add(new Label{Text=names[i],AutoSize=true,Location=new Point(18,22+i*42)});fields[i].SetBounds(210,16+i*42,650,30);fields[i].Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;window.Controls.Add(fields[i]);}
            Action links=delegate{link.Items.Clear();link.Items.Add(new EquipmentLink{Id="",Name="Aucun — procédure générale du site"});foreach(var e in AllEquipmentEntries().Where(e=>e.Group==(string)group.SelectedItem&&e.Site==(string)site.SelectedItem))link.Items.Add(new EquipmentLink{Id=e.Id,Name=e.Category+" — "+e.Title});link.SelectedIndex=0;};
            group.Items.AddRange(catalog.groups.Cast<object>().ToArray());group.SelectedIndexChanged+=delegate{site.Items.Clear();foreach(var s in catalog.sites.Where(s=>s.group==(string)group.SelectedItem))site.Items.Add(s.name);if(site.Items.Count>0)site.SelectedIndex=0;links();};site.SelectedIndexChanged+=delegate{links();};group.SelectedItem=original==null?initialGroup:original.Group;if(group.SelectedIndex<0&&original==null&&group.Items.Count>0)group.SelectedIndex=0;site.SelectedItem=original==null?initialSite:original.Site;if(original==null&&site.SelectedIndex<0&&site.Items.Count>0)site.SelectedIndex=0;links();
            if(original!=null&&!String.IsNullOrWhiteSpace(original.EquipmentId)){var match=link.Items.Cast<EquipmentLink>().FirstOrDefault(e=>e.Id==original.EquipmentId);if(match==null){match=new EquipmentLink{Id=original.EquipmentId,Name="Équipement indisponible — à réassocier"};link.Items.Add(match);}link.SelectedItem=match;}
            var content=new TextBox{Name="ProcedureContent",Multiline=true,ScrollBars=ScrollBars.Vertical,AcceptsReturn=true,Text=original==null?"":original.Procedure,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};content.SetBounds(18,306,842,242);var notes=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,Text=original==null?"":original.Notes,Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};notes.SetBounds(18,588,842,96);
            var save=new Button{Text="Enregistrer",Anchor=AnchorStyles.Bottom|AnchorStyles.Right};save.SetBounds(530,710,160,36);var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};cancel.SetBounds(704,710,156,36);window.Controls.AddRange(new Control[]{new Label{Text="Procédure / solution",AutoSize=true,Location=new Point(18,280)},content,new Label{Text="Notes",AutoSize=true,Anchor=AnchorStyles.Bottom|AnchorStyles.Left,Location=new Point(18,562)},notes,save,cancel});window.CancelButton=cancel;
            KnowledgeEntry result=null;save.Click+=delegate{var target=link.SelectedItem as EquipmentLink;var row=new KnowledgeEntry{Kind="Procedure",Id=original==null?Guid.NewGuid().ToString("N"):original.Id,Group=group.SelectedItem as string,Site=site.SelectedItem as string,Category=category.SelectedItem as string,Title=title.Text.Trim(),EquipmentId=target==null?"":target.Id,Contact=contact.Text.Trim(),Procedure=content.Text,Notes=notes.Text,Updated=DateTime.Now.ToString("dd/MM/yyyy HH:mm")};try{KnowledgeStore.Validate(row,catalog);result=row;window.DialogResult=DialogResult.OK;}catch(Exception ex){SettingsError(ex);}};ImpAppearance.Dialog(window);ImpAppearance.StrongWorkspace(window);return window.ShowDialog(this)==DialogResult.OK?result:null;
        }
    }
}



