using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;

public partial class MainForm {
    Action openDatabaseSite;
    Panel applicationSettingsWorkspace;

    Button DatabaseButton(FlowLayoutPanel row,string text,int width,Action click){
        var button=new Button{Text=text,Width=width,Height=36,Margin=new Padding(0,0,8,5)};
        button.Click+=delegate{click();};row.Controls.Add(button);return button;
    }
    static FlowLayoutPanel DatabaseRow(){return new BufferedFlowPanel{Dock=DockStyle.Fill,WrapContents=true,Margin=new Padding(0)};}
    static Label DatabaseLabel(string text){return new Label{Text=text,AutoSize=true,Margin=new Padding(0,8,10,4)};}
    static TableLayoutPanel DatabaseTable(Control parent,params int[] heights){
        var table=new BufferedGrid{Dock=DockStyle.Fill,ColumnCount=1,RowCount=heights.Length,Padding=new Padding(16,12,16,8)};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(int height in heights)table.RowStyles.Add(height<0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,height));
        parent.Controls.Add(table);return table;
    }
    static EmptyStateListView DatabaseList(string name,string[] headings,int[] widths){
        var list=new ThemedDetailListView{Name=name,Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false};
        for(int i=0;i<headings.Length;i++)list.Columns.Add(headings[i],widths[i]);return list;
    }
    static T DatabaseSelection<T>(ListView list) where T:class {return list.SelectedItems.Count==1?list.SelectedItems[0].Tag as T:null;}
    bool DatabaseConfirm(string text,string title){return MessageBox.Show(this,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}

    void BuildKnowledgeWorkspace(Panel navigation,Panel printerWorkspace,Button print,Button network){
        knowledgeStore=new KnowledgeStore(UnifiedStore.DataPath(root));
        var nav=new Button{Name="DatabaseNavigation",Text="Base de données",Anchor=AnchorStyles.Bottom|AnchorStyles.Left};nav.SetBounds(14,navigation.ClientSize.Height-158,162,40);navigation.Controls.Add(nav);
        knowledgeWorkspace=new ThemedWorkspace{Name="KnowledgeWorkspace",Visible=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
        knowledgeWorkspace.SetBounds(navigation.Right,0,ClientSize.Width-navigation.Right,ClientSize.Height);Controls.Add(knowledgeWorkspace);
        var layout=DatabaseTable(knowledgeWorkspace,50,31,-1);
        layout.Controls.Add(new Label{Text="Base de données",Font=new Font("Segoe UI",22,FontStyle.Bold),AutoSize=true},0,0);
        layout.Controls.Add(DatabaseLabel("Groupes, sites, équipements, procédures et sauvegardes DeskRelay."),0,1);
        var pages=new ThemedTabs{Name="DatabaseTabs",Dock=DockStyle.Fill,SizeMode=TabSizeMode.Fixed,ItemSize=new Size(200,39),Margin=new Padding(0)};
        layout.Controls.Add(pages,0,2);
        var locations=new BufferedTabPage("Groupes et sites");var equipment=new BufferedTabPage("Équipements");var procedures=new BufferedTabPage("Procédures");var transfer=new BufferedTabPage("Échanges et sauvegardes");
        pages.TabPages.AddRange(new[]{locations,equipment,procedures,transfer});
        Action refreshLocations=null,refreshEquipment=null,refreshProcedures=null;
        bool available=false;
        Action read=delegate{
            available=false;
            try{knowledgeStore.Load();available=catalog!=null;}
            catch(Exception ex){knowledgeStore.Entries.Clear();SettingsError(ex);}
            refreshLocations();refreshEquipment();refreshProcedures();
        };

        var placeGrid=DatabaseTable(locations,46,44,-1,38);
        var placeTools=DatabaseRow();placeGrid.Controls.Add(placeTools,0,0);
        placeTools.Controls.Add(DatabaseLabel("Groupe / cabinet"));
        var group=new ThemedComboBox{Name="DatabaseGroup",DropDownStyle=ComboBoxStyle.DropDownList,Width=276};placeTools.Controls.Add(group);
        DatabaseButton(placeTools,"Gérer les groupes / cabinets",235,()=>{if(running||!available)return;using(var dialog=CreateGroupsWindow())dialog.ShowDialog(this);read();group.SelectedItem=groups.SelectedItem;});
        var placeActions=DatabaseRow();placeGrid.Controls.Add(placeActions,0,1);
        var siteList=DatabaseList("DatabaseSites",new[]{"Site","Imprimantes","Autres équipements","Procédures"},new[]{346,124,166,134});
        placeGrid.Controls.Add(siteList,0,2);
        placeGrid.Controls.Add(DatabaseLabel("Choisissez un groupe pour ajouter un site. Double-cliquez sur un site pour afficher ses équipements."),0,3);
        Action<SiteConfig> showSiteEquipment=null;
        Action<Action> withSite=action=>{var row=DatabaseSelection<SiteConfig>(siteList);if(row==null||running||!available)return;BindGroups(row.group,row.name);action();read();};
        var addSite=DatabaseButton(placeActions,"+ Ajouter un site",154,()=>{if(running||!available||group.SelectedItem==null)return;BindGroups((string)group.SelectedItem,null);ChangeSite(false);read();});
        var renameSite=DatabaseButton(placeActions,"Renommer",117,()=>withSite(()=>ChangeSite(true)));
        var moveSite=DatabaseButton(placeActions,"Déplacer",110,()=>withSite(()=>{MoveCurrentSite(this);group.SelectedItem=groups.SelectedItem;}));
        var removeSite=DatabaseButton(placeActions,"Supprimer le site",146,()=>withSite(()=>{
            var selected=sites.SelectedItem as SiteConfig;if(selected==null)return;
            if(DatabaseConfirm("Supprimer le site « "+selected.name+" » et ses "+selected.printers.Count+" imprimante(s) de la configuration ?","Supprimer le site"))ChangeCatalog(c=>c.sites.RemoveAt(CurrentSiteIndex()),null);
        }));
        var viewSite=DatabaseButton(placeActions,"Voir les équipements",176,()=>{var row=DatabaseSelection<SiteConfig>(siteList);if(row!=null)showSiteEquipment(row);});
        bool bindingPlaces=false;
        Action placeSelection=delegate{bool selected=siteList.SelectedItems.Count==1;addSite.Enabled=available&&group.SelectedIndex>=0;renameSite.Enabled=moveSite.Enabled=removeSite.Enabled=available&&selected;viewSite.Enabled=selected;};
        Action listPlaces=delegate{
            if(bindingPlaces)return;var previous=DatabaseSelection<SiteConfig>(siteList);siteList.Items.Clear();
            if(catalog!=null)foreach(var row in catalog.sites.Where(s=>s.group==(string)group.SelectedItem).OrderBy(s=>s.name)){
                int count=knowledgeStore.Entries.Count(k=>k.Group==row.group&&k.Site==row.name&&k.Kind=="Equipment");
                int notes=knowledgeStore.Entries.Count(k=>k.Group==row.group&&k.Site==row.name&&k.Kind=="Procedure");
                var item=new ListViewItem(new[]{row.name,row.printers.Count.ToString(),count.ToString(),notes.ToString()}){Tag=row};siteList.Items.Add(item);
                if(previous!=null&&row.Id==previous.Id)item.Selected=true;
            }
            siteList.EmptyMessage=group.SelectedIndex<0?"Créez un groupe / cabinet pour commencer.":"Aucun site dans ce groupe. Cliquez sur Ajouter un site.";ImpAppearance.Rows(siteList);placeSelection();
        };
        refreshLocations=delegate{
            string previous=group.SelectedItem as string;bindingPlaces=true;group.Items.Clear();
            if(catalog!=null)group.Items.AddRange(catalog.groups.Cast<object>().ToArray());
            group.SelectedItem=previous??groups.SelectedItem;if(group.SelectedIndex<0&&group.Items.Count>0)group.SelectedIndex=0;bindingPlaces=false;listPlaces();
        };
        group.SelectedIndexChanged+=delegate{listPlaces();};siteList.SelectedIndexChanged+=delegate{placeSelection();};siteList.DoubleClick+=delegate{if(viewSite.Enabled)viewSite.PerformClick();};

        refreshEquipment=BuildDatabaseInventory(equipment,false,()=>available,read,out showSiteEquipment);
        Action<SiteConfig> ignore;
        refreshProcedures=BuildDatabaseInventory(procedures,true,()=>available,read,out ignore);
        Action<SiteConfig> showEquipment=showSiteEquipment;
        showSiteEquipment=site=>{pages.SelectedTab=equipment;showEquipment(site);};
        BuildDatabaseTransfer(transfer,read);

        openKnowledge=delegate{
            printerWorkspace.Hide();toolsWorkspace.Hide();knowledgeWorkspace.Show();knowledgeWorkspace.BringToFront();navigation.BringToFront();
            ImpAppearance.Apply(navigation);ImpAppearance.Primary(nav);read();
        };
        openDatabaseSite=delegate{if(running)return;var site=sites.SelectedItem as SiteConfig;openKnowledge();showSiteEquipment(site);};
        var prior=switchWorkspace;switchWorkspace=delegate(bool tools){knowledgeWorkspace.Hide();prior(tools);};nav.Click+=delegate{openKnowledge();};
        EventHandler theme=delegate{
            knowledgeWorkspace.BackColor=ImpAppearance.Surface;ImpAppearance.Apply(knowledgeWorkspace);ImpAppearance.StrongWorkspace(knowledgeWorkspace);
            if(knowledgeWorkspace.Visible){ImpAppearance.Apply(navigation);ImpAppearance.Primary(nav);}
        };
        ThemeSettings.Changed+=theme;knowledgeWorkspace.Disposed+=delegate{ThemeSettings.Changed-=theme;};theme(null,EventArgs.Empty);
    }

    Action BuildDatabaseInventory(TabPage page,bool procedure,Func<bool> available,Action reload,out Action<SiteConfig> selectSite){
        var grid=DatabaseTable(page,43,43,-1,35);
        var filters=DatabaseRow();grid.Controls.Add(filters,0,0);
        var group=new ThemedComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=216};
        var site=new ThemedComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=218};
        var category=new ThemedComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=154};
        category.Items.AddRange(new object[]{"Toutes catégories","Imprimante","PACS","Modalité","Emplacement réseau","Poste Windows","Autre"});if(!procedure)category.Items.Insert(category.Items.Count-1,"Agent GLPI");category.SelectedIndex=0;
        var search=new TextBox{Width=227,AccessibleName="Rechercher"};filters.Controls.AddRange(new Control[]{group,site,category,DatabaseLabel("Recherche"),search});
        var actions=DatabaseRow();grid.Controls.Add(actions,0,1);
        var split=new SplitContainer{Dock=DockStyle.Fill,SplitterWidth=7,Margin=new Padding(0,0,0,6)};
        split.Size=new Size(920,400);split.SplitterDistance=490;grid.Controls.Add(split,0,2);
        var list=DatabaseList(procedure?"DatabaseProcedures":"DatabaseEquipment",new[]{"Titre","Catégorie","Site","Groupe"},new[]{210,109,138,142});split.Panel1.Controls.Add(list);
        var detail=new RichTextBox{Dock=DockStyle.Fill,ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.FixedSingle};ImpAppearance.Report(detail);split.Panel2.Controls.Add(detail);
        var summary=DatabaseLabel("");grid.Controls.Add(summary,0,3);
        bool binding=false;
        Func<KnowledgeEntry> selected=()=>DatabaseSelection<KnowledgeEntry>(list);
        Func<SiteConfig> context=()=>{
            if(catalog==null||group.SelectedIndex<1||site.SelectedIndex<1)return null;
            return catalog.sites.FirstOrDefault(s=>s.group==(string)group.SelectedItem&&s.name==(string)site.SelectedItem);
        };
        Action update=null;Action render=null;
        Action<KnowledgeEntry> save=entry=>{
            if(entry==null)return;
            try{knowledgeStore.Save(knowledgeStore.Entries.Where(r=>r.Id!=entry.Id).Concat(new[]{entry}).ToList());reload();foreach(ListViewItem item in list.Items)if(((KnowledgeEntry)item.Tag).Id==entry.Id){item.Selected=true;item.EnsureVisible();}}
            catch(Exception ex){SettingsError(ex);}
        };
        Action<bool> edit=modify=>{
            if(running||!available())return;
            var row=modify?selected():null;if(modify&&row==null)return;
            if(procedure){save(EditProcedure(row,group.SelectedIndex>0?(string)group.SelectedItem:null,site.SelectedIndex>0?(string)site.SelectedItem:null));return;}
            if(row!=null&&row.Category=="Agent GLPI"||row==null&&Equals(category.SelectedItem,"Agent GLPI")){
                var target=row==null?context():catalog.sites.FirstOrDefault(s=>s.group==row.Group&&s.name==row.Site);
                if(target==null){MessageBox.Show(this,"Choisissez un groupe et un site pour le tag GLPI.","Agent GLPI");return;}
                var existing=row??knowledgeStore.Entries.FirstOrDefault(r=>r.Kind=="Equipment"&&r.Category=="Agent GLPI"&&r.Group==target.group&&r.Site==target.name);
                save(EditAgentTag(target,existing));return;
            }
            if(row is PrinterKnowledgeEntry||row==null&&Equals(category.SelectedItem,"Imprimante")){
                var target=row==null?context():catalog.sites.FirstOrDefault(s=>s.group==row.Group&&s.name==row.Site);
                if(target==null){MessageBox.Show(this,"Choisissez le groupe et le site de l’imprimante.","Base de données");return;}
                var printer=row==null?null:target.printers.FirstOrDefault(p=>"printer:"+p.Id==row.Id);if(row!=null&&printer==null)return;
                BindGroups(target.group,target.name);EditPrinter(printer);reload();return;
            }
            string type=category.SelectedIndex>1?(string)category.SelectedItem:"PACS";
            save(EditEquipment(row,group.SelectedIndex>0?(string)group.SelectedItem:null,site.SelectedIndex>0?(string)site.SelectedItem:null,type));
        };
        var add=DatabaseButton(actions,procedure?"+ Ajouter une procédure":"+ Ajouter un équipement",210,()=>edit(false));
        var change=DatabaseButton(actions,"Modifier",99,()=>edit(true));
        var delete=DatabaseButton(actions,"Supprimer",109,()=>{
            var row=selected();if(row==null||running||!available())return;
            if(!DatabaseConfirm("Supprimer « "+row.Title+" » de la base DeskRelay ?","Supprimer la fiche"))return;
            if(row is PrinterKnowledgeEntry){
                var target=catalog.sites.FirstOrDefault(s=>s.group==row.Group&&s.name==row.Site);if(target==null)return;
                BindGroups(target.group,target.name);if(ChangeCatalog(c=>c.sites[CurrentSiteIndex()].printers.RemoveAll(p=>"printer:"+p.Id==row.Id),target.name))reload();
            }else try{knowledgeStore.Save(knowledgeStore.Entries.Where(r=>r.Id!=row.Id).ToList());reload();}catch(Exception ex){SettingsError(ex);}
        });
        var copy=DatabaseButton(actions,"Copier la fiche",132,()=>{var row=selected();if(row!=null)try{Clipboard.SetText(KnowledgeStore.Text(row));}catch(Exception ex){SettingsError(ex);}});
        var test=DatabaseButton(actions,"Tester dans Outils réseau",191,()=>{var row=selected();if(row!=null)UseKnowledgeTarget(row,null);});
        DatabaseButton(actions,"Actualiser",105,reload);
        if(!procedure){
            var menu=new ContextMenuStrip();var diagnostic=menu.Items.Add("Diagnostic de l’imprimante");
            menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){e.Cancel=!(selected() is PrinterKnowledgeEntry);};
            diagnostic.Click+=delegate{
                var row=selected() as PrinterKnowledgeEntry;if(row==null||catalog==null)return;
                var target=catalog.sites.FirstOrDefault(s=>s.group==row.Group&&s.name==row.Site);
                var printer=target==null?null:target.printers.FirstOrDefault(p=>"printer:"+p.Id==row.Id);
                if(printer!=null){BindGroups(target.group,target.name);OpenDiagnostic(printer,this);}
            };
            list.ContextMenuStrip=menu;list.Disposed+=delegate{menu.Dispose();};
        }
        update=delegate{
            var row=selected();add.Enabled=available()&&catalog.sites.Count>0;change.Enabled=delete.Enabled=available()&&row!=null;copy.Enabled=row!=null;test.Enabled=false;
            if(row!=null){var target=ResolveKnowledgeTarget(row);try{if(target.Category!="Agent GLPI"){EquipmentEndpoint.Parse(target.Address,target.Port);test.Enabled=true;}}catch{}}
            if(!procedure)add.Text=Equals(category.SelectedItem,"Imprimante")?"+ Ajouter une imprimante":Equals(category.SelectedItem,"Agent GLPI")?"Renseigner le tag GLPI":"+ Ajouter un équipement";
            var linked=row==null||String.IsNullOrWhiteSpace(row.EquipmentId)?null:ResolveKnowledgeTarget(row);
            detail.Text=row==null?"Sélectionnez une fiche pour consulter ses détails.":KnowledgeStore.Text(row)+(linked==null?"":"\r\n\r\nÉQUIPEMENT ASSOCIÉ\r\n"+(linked.Id==null?"Équipement indisponible. Modifiez la procédure pour la réassocier.":KnowledgeStore.Text(linked)));
        };
        render=delegate{
            if(binding)return;var old=selected();list.BeginUpdate();
            try{list.Items.Clear();foreach(var row in (procedure?CurrentKnowledgeEntries():AllEquipmentEntries()).Where(r=>(group.SelectedIndex<=0||r.Group==(string)group.SelectedItem)&&(site.SelectedIndex<=0||r.Site==(string)site.SelectedItem)&&(category.SelectedIndex<=0||r.Category==(string)category.SelectedItem)&&SearchTools.Contains(KnowledgeStore.Text(r),search.Text)).OrderBy(r=>r.Title)){
                var item=new ListViewItem(new[]{row.Title,row.Category,row.Site,row.Group}){Tag=row};list.Items.Add(item);if(old!=null&&old.Id==row.Id)item.Selected=true;
            }}finally{list.EndUpdate();}
            list.EmptyMessage=available()?"Aucune fiche pour les filtres sélectionnés.":"Base indisponible. Cliquez sur Actualiser.";
            summary.Text=list.Items.Count+" fiche(s) • "+(procedure?"Procédures":Equals(category.SelectedItem,"Agent GLPI")?"Un tag par site. Choisissez le groupe et le site pour le renseigner.":"Choisissez une catégorie, un groupe et un site pour ajouter une imprimante ou un tag GLPI.");
            ImpAppearance.Rows(list);update();
        };
        Action<string> fillSites=previous=>{
            site.Items.Clear();site.Items.Add("Tous les sites");
            if(catalog!=null)site.Items.AddRange(catalog.sites.Where(s=>group.SelectedIndex<=0||s.group==(string)group.SelectedItem).Select(s=>s.name).Distinct().OrderBy(s=>s).Cast<object>().ToArray());
            site.SelectedItem=previous;if(site.SelectedIndex<0)site.SelectedIndex=0;
        };
        group.SelectedIndexChanged+=delegate{if(binding)return;binding=true;fillSites(null);binding=false;render();};
        site.SelectedIndexChanged+=delegate{render();};category.SelectedIndexChanged+=delegate{render();};search.TextChanged+=delegate{render();};list.SelectedIndexChanged+=delegate{if(!binding)update();};list.DoubleClick+=delegate{edit(true);};
        selectSite=target=>{
            binding=true;group.SelectedItem=target==null?"Tous les groupes / cabinets":target.group;if(group.SelectedIndex<0)group.SelectedIndex=0;
            fillSites(target==null?null:target.name);category.SelectedIndex=0;search.Clear();binding=false;render();
        };
        return delegate{
            binding=true;string previous=group.SelectedItem as string,previousSite=site.SelectedItem as string;
            group.Items.Clear();group.Items.Add("Tous les groupes / cabinets");if(catalog!=null)group.Items.AddRange(catalog.groups.Cast<object>().ToArray());
            group.SelectedItem=previous;if(group.SelectedIndex<0)group.SelectedIndex=0;fillSites(previousSite);binding=false;render();
        };
    }
    KnowledgeEntry EditAgentTag(SiteConfig target,KnowledgeEntry original){
        using(var window=new Form{Text="Tag Agent GLPI",ClientSize=new Size(530,175),StartPosition=FormStartPosition.CenterParent,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
            var context=new Label{Text=target.group+" / "+target.name,Bounds=new Rectangle(16,14,498,24),AutoEllipsis=true};
            var caption=new Label{Text="Tag GLPI",AutoSize=true,Location=new Point(16,52)};
            var input=new TextBox{Name="GlpiTag",Text=original==null?"":original.Address,MaxLength=80,Bounds=new Rectangle(125,47,389,28)};
            var save=new Button{Text="Enregistrer",Bounds=new Rectangle(204,118,145,36)};
            var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(365,118,149,36)};
            KnowledgeEntry result=null;
            save.Click+=delegate{try{result=new KnowledgeEntry{Id=original==null?Guid.NewGuid().ToString("N"):original.Id,Kind="Equipment",Category="Agent GLPI",Title="Agent GLPI",Group=target.group,Site=target.name,Address=GlpiAgentEngine.Tag(input.Text),Updated=DateTime.Now.ToString("dd/MM/yyyy HH:mm")};window.DialogResult=DialogResult.OK;}catch(ArgumentException ex){MessageBox.Show(window,ex.Message,"Tag GLPI");}};
            window.Controls.AddRange(new Control[]{context,caption,input,save,cancel});window.AcceptButton=save;window.CancelButton=cancel;
            ImpAppearance.Dialog(window);ImpAppearance.StrongWorkspace(window);return window.ShowDialog(this)==DialogResult.OK?result:null;
        }
    }
}


