using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

public partial class MainForm {
    Panel auditWorkspace;
    string auditFolder;

    void BuildAuditWorkspace(Panel navigation,Panel printing){
        var nav=new Button{Name="AuditNavigation",Text="Audit",Bounds=new Rectangle(14,228,162,44)};
        navigation.Controls.Add(nav);
        auditWorkspace=ProductWorkspace(navigation,"AuditWorkspace");
        var layout=DatabaseTable(auditWorkspace,51,32,44,43,43,44,-1,42);
        layout.Controls.Add(new Label{Text="Audit",AutoSize=true,Font=new Font("Segoe UI",22,FontStyle.Bold)},0,0);
        layout.Controls.Add(DatabaseLabel("Inventoriez les postes et serveurs Windows au fil de la visite, puis exportez le rapport Excel."),0,1);
        auditFolder=Path.Combine(root,"Audits");
        var folders=DatabaseRow();layout.Controls.Add(folders,0,2);
        var folderInput=new TextBox{Name="AuditFolder",Text=auditFolder,Width=500,Margin=new Padding(0,7,8,0)};
        folders.Controls.Add(DatabaseLabel("Dossier des audits"));
        folders.Controls.Add(folderInput);
        var projects=DatabaseRow();layout.Controls.Add(projects,0,3);
        var selection=new ThemedComboBox{Name="AuditSelection",Width=480,DropDownStyle=ComboBoxStyle.DropDownList};
        projects.Controls.AddRange(new Control[]{DatabaseLabel("Audit"),selection});
        var location=DatabaseRow();layout.Controls.Add(location,0,4);
        var group=new ThemedComboBox{Name="AuditGroup",Width=260,DropDownStyle=ComboBoxStyle.DropDownList};
        var site=new ThemedComboBox{Name="AuditSite",Width=285,DropDownStyle=ComboBoxStyle.DropDownList};
        location.Controls.AddRange(new Control[]{DatabaseLabel("Groupe / cabinet"),group,DatabaseLabel("Site de ce PC (facultatif)"),site});
        Catalog locations=null;
        Func<ComboBox,string> choice=box=>box.SelectedIndex>0?(string)box.SelectedItem:"";
        Action<string> fillSites=selectedSite=>{
            string groupName=choice(group);
            site.Items.Clear();site.Items.Add("Aucun site sélectionné");
            if(groupName.Length>0&&locations!=null)site.Items.AddRange(locations.sites.Where(s=>s.group==groupName)
                .OrderBy(s=>s.name,StringComparer.CurrentCultureIgnoreCase).Select(s=>(object)s.name).ToArray());
            site.SelectedIndex=Math.Max(0,site.Items.IndexOf(selectedSite));
            site.Enabled=site.Items.Count>1;
        };
        bool loadingGroups=false;
        group.SelectedIndexChanged+=delegate{if(!loadingGroups)fillSites("");};
        Action refreshLocations=delegate{
            string previousGroup=choice(group),previousSite=choice(site);
            locations=UnifiedStore.Load(root).Catalog;
            loadingGroups=true;
            try{
                group.Items.Clear();group.Items.Add("Aucun groupe sélectionné");
                group.Items.AddRange(locations.groups.OrderBy(name=>name,StringComparer.CurrentCultureIgnoreCase).Cast<object>().ToArray());
                group.SelectedIndex=Math.Max(0,group.Items.IndexOf(previousGroup));
                group.Enabled=group.Items.Count>1;
            }finally{loadingGroups=false;}
            fillSites(previousSite);
        };
        var actions=DatabaseRow();layout.Controls.Add(actions,0,5);
        var list=DatabaseList("AuditMachines",new[]{"Machine","Groupe / cabinet","Site","Type","IPv4","Système","Relevé local","Collecte"},new[]{125,135,125,133,110,175,125,85});
        var views=new ThemedTabs{Dock=DockStyle.Fill,SizeMode=TabSizeMode.Fixed,ItemSize=new Size(183,36)};
        var machinePage=new BufferedTabPage("Relevés locaux");machinePage.Controls.Add(list);
        var scanPage=new BufferedTabPage("Scans réseau");
        var scans=DatabaseList("AuditNetworkScans",new[]{"Plage IPv4","Poste de scan","Date du scan","Contrôlées","Détectées","Inventaires Windows","Sans réponse","Erreurs"},new[]{184,135,145,105,100,145,105,90});
        scanPage.Controls.Add(scans);views.TabPages.AddRange(new[]{machinePage,scanPage});layout.Controls.Add(views,0,6);
        scans.EmptyMessage="Ajoutez les résultats depuis Scan Réseau après avoir terminé un scan.";
        var status=DatabaseLabel("");layout.Controls.Add(status,0,7);
        Button add=null,finish=null;
        bool busy=false,loading=false;
        Func<AuditSession> selected=()=>selection.SelectedItem as AuditSession;
        Action render=delegate{
            if(loading)return;
            var audit=selected();list.BeginUpdate();list.Items.Clear();
            try{
                if(audit!=null)foreach(var m in audit.Machines.OrderBy(m=>m.Group).ThenBy(m=>m.Site).ThenBy(m=>m.Name)){
                    list.Items.Add(new ListViewItem(new[]{m.Name,m.Group??"",m.Site,m.Hardware.SystemRole,m.Hardware.IP,m.Hardware.OS,m.CapturedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),m.Issues.Count==0?"Terminé":"Partiel"}){Tag=m});
                }
            }finally{list.EndUpdate();}
            scans.BeginUpdate();scans.Items.Clear();
            try{
                if(audit!=null)foreach(var scan in audit.NetworkScans.OrderBy(s=>s.StartedUtc)){
                    scans.Items.Add(new ListViewItem(new[]{scan.Range,scan.Scanner,scan.CompletedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),scan.Rows.Count.ToString(),
                        scan.Rows.Count(r=>r.Detected).ToString(),scan.Rows.Count(r=>r.Hardware).ToString(),scan.Rows.Count(r=>r.State=="Sans réponse").ToString(),scan.Rows.Count(r=>r.State=="Erreur de contrôle").ToString()}));
                }
            }finally{scans.EndUpdate();}
            list.EmptyMessage=audit==null?"Choisissez un audit ou cliquez sur « Nouvel audit »." : "Cliquez sur « Inventorier ce PC » pour ajouter un relevé local.";
            add.Enabled=!busy&&audit!=null&&!audit.ClosedUtc.HasValue;
            finish.Enabled=!busy&&audit!=null&&(audit.Machines.Count>0||audit.NetworkScans.Count>0);
            finish.Text=audit!=null&&audit.ClosedUtc.HasValue?"Réexporter l’Excel":"Terminer l’audit";
            list.Invalidate();scans.Invalidate();ImpAppearance.Rows(list);ImpAppearance.Rows(scans);
            status.Text=audit==null?"Sur plusieurs PC, ouvrez le même dossier partagé pour retrouver l’audit.":audit.Machines.Count+" poste(s) • "+audit.Machines.Count(m=>m.Issues.Count>0)+" partiel(s) • "+audit.NetworkScans.Count+" scan(s) réseau";
        };
        Action<string> refresh=id=>{
            var audits=AuditStore.List(auditFolder);
            loading=true;
            try{
                selection.Items.Clear();selection.Items.AddRange(audits.Cast<object>().ToArray());
                selection.SelectedItem=audits.FirstOrDefault(a=>a.Id==id)??audits.FirstOrDefault();
            }finally{loading=false;}
            render();
        };
        Action<Exception> error=ex=>MessageBox.Show(this,ex.GetBaseException().Message,"Audit",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        Action<string> changeFolder=value=>{
            string previousFolder=auditFolder;
            try{
                string path=value.Trim();
                if(path.Length<3||!(path.StartsWith(@"\\",StringComparison.Ordinal)||Path.IsPathRooted(path)&&path[1]==':'&&(path[2]=='\\'||path[2]=='/')))
                    throw new ArgumentException("Indiquez un chemin complet, par exemple C:\\Audits ou \\\\serveur\\partage\\Audits.");
                auditFolder=Path.GetFullPath(path);refresh(null);folderInput.Text=auditFolder;
            }catch(Exception ex){auditFolder=previousFolder;folderInput.Text=auditFolder;error(ex);}
        };
        var open=DatabaseButton(folders,"Ouvrir ce dossier",155,()=>changeFolder(folderInput.Text));
        folderInput.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;open.PerformClick();}};
        DatabaseButton(folders,"Parcourir…",115,()=>{
            using(var dialog=new FolderBrowserDialog{Description="Choisissez le dossier commun des audits.",SelectedPath=Directory.Exists(auditFolder)?auditFolder:root,ShowNewFolderButton=true}){
                if(dialog.ShowDialog(this)==DialogResult.OK)changeFolder(dialog.SelectedPath);
            }
        });
        DatabaseButton(actions,"Nouvel audit",145,()=>{
            string name=AskAuditName();if(name==null)return;
            try{var audit=AuditStore.Create(auditFolder,name);refresh(audit.Id);}catch(Exception ex){error(ex);}
        });
        add=DatabaseButton(actions,"Inventorier ce PC",165,async ()=>{
            var audit=selected();if(audit==null||audit.ClosedUtc.HasValue||busy)return;
            string targetFolder=auditFolder,groupName=choice(group),siteName=choice(site);
            busy=true;folders.Enabled=projects.Enabled=location.Enabled=actions.Enabled=false;
            status.Text="Inventaire en cours sur "+Environment.MachineName+"…";
            try{
                var machine=await Task.Run(()=>AuditCollector.Capture(siteName,groupName));
                await Task.Run(()=>AuditStore.Add(targetFolder,audit.Id,machine));
                refresh(audit.Id);
                status.Text=machine.Name+" enregistré • "+(machine.Issues.Count==0?"Collecte terminée.":"Collecte partielle. Double-cliquez sur la ligne pour voir les limites.");
            }catch(Exception ex){error(ex);status.Text="L’inventaire n’a pas été enregistré. Actualisez l’audit avant de réessayer.";}
            finally{busy=false;folders.Enabled=projects.Enabled=location.Enabled=actions.Enabled=true;add.Enabled=selected()!=null&&!selected().ClosedUtc.HasValue;finish.Enabled=selected()!=null&&(selected().Machines.Count>0||selected().NetworkScans.Count>0);}
        });
        finish=DatabaseButton(actions,"Terminer l’audit",163,async ()=>{
            var audit=selected();if(audit==null||busy)return;
            string targetFolder=auditFolder;
            var partial=audit.Machines.Where(m=>m.Issues.Count>0).ToList();
            if(partial.Count>0){
                string names=String.Join("\r\n",partial.Take(8).Select(m=>m.Name+" — "+m.Issues.Count+" anomalie(s)"));
                if(partial.Count>8)names+="\r\n…";
                if(MessageBox.Show(this,partial.Count+" relevé(s) incomplet(s) :\r\n"+names+"\r\n\r\nExporter quand même ? Choisissez Non pour vérifier les détails par double-clic.","Audit partiel",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            }
            string suggested=String.Concat(audit.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c)).TrimEnd('.',' ');
            using(var dialog=new SaveFileDialog{Filter="Classeur Excel (*.xlsx)|*.xlsx",DefaultExt="xlsx",AddExtension=true,FileName="Audit - "+suggested+".xlsx"}){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                string output=dialog.FileName;
                busy=true;folders.Enabled=projects.Enabled=location.Enabled=actions.Enabled=false;status.Text="Création du rapport Excel…";
                try{
                    await Task.Run(()=>AuditStore.Finish(targetFolder,audit.Id,output,audit));refresh(audit.Id);
                    status.Text="Rapport enregistré : "+output;
                }catch(Exception ex){error(ex);status.Text="Clôture à vérifier. Actualisez l’audit pour consulter son état.";}
                finally{busy=false;folders.Enabled=projects.Enabled=location.Enabled=actions.Enabled=true;add.Enabled=selected()!=null&&!selected().ClosedUtc.HasValue;finish.Enabled=selected()!=null&&(selected().Machines.Count>0||selected().NetworkScans.Count>0);}
            }
        });
        Action reload=delegate{
            try{refreshLocations();refresh(selected()==null?null:selected().Id);}catch(Exception ex){error(ex);}
        };
        DatabaseButton(actions,"Actualiser",114,reload);
        selection.SelectedIndexChanged+=delegate{render();};
        list.DoubleClick+=delegate{
            var machine=DatabaseSelection<AuditMachine>(list);if(machine==null)return;
            string detail=machine.Hardware.Report()+"\r\n\r\n"+machine.Software.Count+" logiciel(s) • "+machine.Services.Count+" service(s) • "+machine.Updates.Count+" mise(s) à jour";
            if(machine.Issues.Count>0)detail+="\r\n\r\n"+String.Join("\r\n",machine.Issues);
            using(var window=new Form{Text="Audit — "+machine.Name,ClientSize=new Size(720,535),StartPosition=FormStartPosition.CenterParent}){
                window.Controls.Add(new TextBox{Text=detail,Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical});
                ImpAppearance.Dialog(window);window.ShowDialog(this);
            }
        };
        nav.Click+=delegate{
            HideProductWorkspaces(printing);ActivateProductWorkspace(auditWorkspace,navigation,nav);
            if(!busy)reload();
        };
        var previous=switchWorkspace;switchWorkspace=tools=>{auditWorkspace.Hide();previous(tools);};
        var previousKnowledge=openKnowledge;openKnowledge=()=>{auditWorkspace.Hide();previousKnowledge();};
        foreach(var button in navigation.Controls.OfType<Button>().Where(b=>b!=nav))button.Click+=delegate{auditWorkspace.Hide();};
        EventHandler theme=delegate{ImpAppearance.Apply(auditWorkspace);ImpAppearance.StrongWorkspace(auditWorkspace);if(auditWorkspace.Visible)ActivateProductWorkspace(auditWorkspace,navigation,nav);};
        ThemeSettings.Changed+=theme;auditWorkspace.Disposed+=delegate{ThemeSettings.Changed-=theme;};theme(null,EventArgs.Empty);render();
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy){e.Cancel=true;MessageBox.Show(this,"Attendez la fin de l’opération d’audit avant de fermer DeskRelay.","Audit");}};
    }

    void AttachNetworkScan(AuditNetworkScan scan){
        string folder=auditFolder;
        try{
            var audits=AuditStore.List(folder).Where(a=>!a.ClosedUtc.HasValue).Cast<object>().ToArray();
            if(audits.Length==0){
                MessageBox.Show(this,"Aucun audit en cours dans le dossier sélectionné. Ouvrez Audit pour en créer un ou choisir un autre dossier.","Ajouter à l’audit");return;
            }
            using(var window=new Form{Text="Ajouter à l’audit",ClientSize=new Size(650,190),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false}){
                var pick=new ThemedComboBox{Name="ScanAuditSelection",DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(16,61,618,30)};
                pick.Items.AddRange(audits);
                var apply=new Button{Text="Ajouter à l’audit",DialogResult=DialogResult.OK,Enabled=false,Bounds=new Rectangle(325,137,165,36)};
                var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(502,137,132,36)};
                pick.SelectedIndexChanged+=delegate{apply.Enabled=pick.SelectedIndex>=0;};
                if(audits.Length==1)pick.SelectedIndex=0;
                window.Controls.AddRange(new Control[]{new Label{Text="Scan "+scan.Range+" • "+scan.Rows.Count+" adresse(s) contrôlée(s), filtres ignorés.",AutoSize=true,Location=new Point(16,16)},
                    new Label{Text="Audit en cours",AutoSize=true,Location=new Point(16,40)},pick,
                    new Label{Text=folder,AutoEllipsis=true,Bounds=new Rectangle(16,101,618,24)},apply,cancel});
                window.CancelButton=cancel;ImpAppearance.Dialog(window);
                if(window.ShowDialog(this)!=DialogResult.OK||pick.SelectedItem==null)return;
                var audit=(AuditSession)pick.SelectedItem;
                bool saved=AuditStore.AddNetworkScan(folder,audit.Id,scan);
                MessageBox.Show(this,saved?"Scan ajouté à « "+audit.Name+" ».":"Ce scan figure déjà dans « "+audit.Name+" ».","Ajouter à l’audit",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        }catch(Exception ex){MessageBox.Show(this,ex.GetBaseException().Message,"Ajout du scan impossible",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }

    string AskAuditName(){
        using(var window=new Form{Text="Nouvel audit",ClientSize=new Size(475,142),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false}){
            var field=new TextBox{Text="Audit "+DateTime.Now.ToString("yyyy-MM-dd"),MaxLength=100,Bounds=new Rectangle(16,44,443,28)};
            var confirm=new Button{Text="Créer l’audit",DialogResult=DialogResult.OK,Bounds=new Rectangle(164,92,155,34)};
            var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(327,92,132,34)};
            window.Controls.AddRange(new Control[]{new Label{Text="Nom de l’audit",AutoSize=true,Location=new Point(16,17)},field,confirm,cancel});
            window.AcceptButton=confirm;window.CancelButton=cancel;window.ActiveControl=field;field.SelectAll();
            ImpAppearance.Dialog(window);
            return window.ShowDialog(this)==DialogResult.OK?field.Text:null;
        }
    }
}
