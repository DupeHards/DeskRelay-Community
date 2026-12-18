using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

public class MigrationProfileChoice {
    public UserMigrationProfile Profile;
    public override string ToString(){return Profile==null?"Ne pas restaurer ce profil":Profile.ToString();}
}
public partial class MainForm {
    Panel migrationWorkspace;bool migrationBusy;CancellationTokenSource migrationCancellation;UserMigrationArchive migrationArchive;
    MigrationInventory ChooseMigrationInventory(MigrationInventory scanned,MigrationInventory previous){
        using(var window=new Form{Text="Inventaire du poste",ClientSize=new Size(945,580),MinimumSize=new Size(810,470),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var layout=DatabaseTable(window,48,-1,47);
            layout.Controls.Add(DatabaseLabel("Cochez les éléments à conserver. Le bilan liste les exécutables à retrouver avant la reprise."),0,0);
            var tabs=new ThemedTabs{Dock=DockStyle.Fill,SizeMode=TabSizeMode.Fixed,ItemSize=new Size(192,36)};
            var appPage=new BufferedTabPage("Applications");var printerPage=new BufferedTabPage("Imprimantes");var dataPage=new BufferedTabPage("Disques et données");var notesPage=new BufferedTabPage("Limites de l’inventaire");
            tabs.TabPages.AddRange(new[]{appPage,printerPage,dataPage,notesPage});layout.Controls.Add(tabs,0,1);
            var apps=DatabaseList("MigrationApplications",new[]{"Application","Version","Exécutable","Dossier à copier"},new[]{300,115,165,380});
            var printers=DatabaseList("MigrationPrinters",new[]{"Imprimante","Pilote","Port","Adresse / partage"},new[]{240,245,145,220});
            var disks=DatabaseList("MigrationDataRoots",new[]{"Données hors profil","Chemin source"},new[]{360,470});
            apps.CheckBoxes=printers.CheckBoxes=disks.CheckBoxes=true;
            disks.EmptyMessage="Aucun dossier supplémentaire repéré sur les disques locaux.";dataPage.Controls.Add(disks);
            foreach(var item in scanned.DataRoots)disks.Items.Add(new ListViewItem(new[]{item.Label,item.Path}){Tag=item,Checked=previous==null||previous.DataRoots.Contains(item)});
            apps.EmptyMessage="Aucune application recensée.";printers.EmptyMessage="Aucune imprimante recensée.";
            var appLayout=DatabaseTable(appPage,-1,42);appLayout.Controls.Add(apps,0,0);
            var copy=new ThemedCheckBox{Text="Inclure les dossiers applicatifs repérés pour les applications cochées",AutoSize=true,Checked=previous!=null&&previous.Applications.Any(a=>a.CopyFiles)};
            appLayout.Controls.Add(copy,0,1);printerPage.Controls.Add(printers);
            var notes=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
                Text="Les dossiers applicatifs inclus sont restaurés dans le dossier de reprise du profil choisi. Les informations d’impression servent à reconfigurer les files sur le nouveau poste.\r\n\r\n"+
                    (scanned.Issues.Count==0?"Aucune erreur de lecture signalée.":String.Join("\r\n",scanned.Issues))};
            notesPage.Controls.Add(notes);
            for(int i=0;i<scanned.Applications.Count;i++){
                var app=scanned.Applications[i];
                apps.Items.Add(new ListViewItem(new[]{app.Name,app.Version,app.Executable==null?"À retrouver":"Repéré localement",app.Folder??""}){
                    Tag=app,Checked=previous==null||previous.Applications.Any(a=>a.Name==app.Name&&a.Version==app.Version&&a.Publisher==app.Publisher&&a.Folder==app.Folder)});
            }
            foreach(var printer in scanned.Printers)printers.Items.Add(new ListViewItem(new[]{printer.Name,printer.Driver,printer.Port,printer.Address}){
                Tag=printer,Checked=previous==null||previous.Printers.Contains(printer)});
            var actions=DatabaseRow();actions.FlowDirection=FlowDirection.RightToLeft;layout.Controls.Add(actions,0,2);
            var cancel=DatabaseButton(actions,"Annuler",130,()=>window.DialogResult=DialogResult.Cancel);
            DatabaseButton(actions,"Valider la sélection",186,()=>window.DialogResult=DialogResult.OK);
            window.CancelButton=cancel;ImpAppearance.Dialog(window);
            if(window.ShowDialog(this)!=DialogResult.OK)return null;
            return new MigrationInventory{Issues=scanned.Issues,Printers=printers.CheckedItems.Cast<ListViewItem>().Select(i=>(MigrationPrinter)i.Tag).ToList(),
                DataRoots=disks.CheckedItems.Cast<ListViewItem>().Select(i=>(MigrationDataRoot)i.Tag).ToList(),
                Applications=apps.CheckedItems.Cast<ListViewItem>().Select(i=>(MigrationApplication)i.Tag).Select(a=>new MigrationApplication{
                    Name=a.Name,Version=a.Version,Publisher=a.Publisher,Folder=a.Folder,Executable=a.Executable,CopyFiles=copy.Checked&&a.Folder!=null}).ToList()};
        }
    }
    void BuildMigrationWorkspace(Panel navigation,Panel printerWorkspace,Button print,Button network){
        var navigationButton=new Button{Text="Migration de poste",Name="MigrationNavigation"};navigationButton.SetBounds(14,172,162,44);navigation.Controls.Add(navigationButton);
        migrationWorkspace=new ThemedWorkspace{Name="MigrationWorkspace",Visible=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};migrationWorkspace.SetBounds(190,0,ClientSize.Width-190,ClientSize.Height);Controls.Add(migrationWorkspace);migrationWorkspace.Paint+=delegate(object sender,PaintEventArgs e){PaintMatrixBackground(migrationWorkspace,toolsRain,e.Graphics);};
        var title=new Label{Text="Migration de poste",Font=new Font("Segoe UI",22,FontStyle.Bold),AutoSize=true,Location=new Point(28,22)};
        const string workstationSubtitle="Profils, Outlook, fichiers et dossiers applicatifs dans une archive chiffrée, pour repartir sur un Windows sain.";
        var subtitle=new Label{Text=workstationSubtitle,AutoSize=true,Location=new Point(28,78)};
        var pages=new ThemedTabs{Name="MigrationPages",Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};pages.SetBounds(28,122,1108,618);pages.ItemSize=new Size(290,42);pages.SizeMode=TabSizeMode.Fixed;
        var backupPage=new TabPage("Sauvegarder le poste");var restorePage=new TabPage("Restaurer les fichiers");var reportPage=new TabPage("Bilan");var guidePage=new TabPage("Procédure");pages.ItemSize=new Size(250,42);pages.TabPages.AddRange(new[]{backupPage,restorePage,reportPage,guidePage});
        var progress=new Label{Name="MigrationProgress",Text="Prêt. Pour accéder aux autres profils, lancez DeskRelay en tant qu'administrateur.",AutoSize=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};progress.SetBounds(28,762,840,46);
        var cancel=new Button{Name="MigrationCancel",Text="Arrêter",Enabled=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};cancel.SetBounds(936,762,200,40);
        migrationWorkspace.Controls.AddRange(new Control[]{title,subtitle,pages,progress,cancel});
        var profiles=new ThemedDetailListView{Name="MigrationSourceProfiles",View=View.Details,CheckBoxes=true,FullRowSelect=true,MultiSelect=false};profiles.SetBounds(16,44,635,190);profiles.Columns.Add("Profil",170);profiles.Columns.Add("Dossier utilisateur",430);
        var refresh=new Button{Name="MigrationScanPoste",Text="1. Scanner le poste"};refresh.SetBounds(16,248,245,36);
        var review=new Button{Name="MigrationInventoryReview",Text="2. Choisir dans l’inventaire",Enabled=false};review.SetBounds(273,248,378,36);
        MigrationInventory scanned=null,selectedInventory=null;
        var kinds=new CheckedListBox{Name="MigrationFolders",CheckOnClick=true,IntegralHeight=false};kinds.SetBounds(680,44,390,190);
        kinds.Items.AddRange(new object[]{"Bureau, Documents, Téléchargements et médias","Autres fichiers et données du profil (AppData)","Outlook classique : PST et signatures"});
        for(int i=0;i<kinds.Items.Count;i++)kinds.SetItemChecked(i,true);
        var custom=new ThemedDetailListView{Name="MigrationCustomFolders",View=View.Details,FullRowSelect=true,MultiSelect=false};custom.SetBounds(680,286,390,90);custom.Columns.Add("Profil",110);custom.Columns.Add("Dossier supplémentaire",370);
        var extra=new Button{Text="+ Dossier supplémentaire"};extra.SetBounds(680,248,245,34);var removeExtra=new Button{Text="Retirer"};removeExtra.SetBounds(937,248,133,34);
        var output=new TextBox{Name="MigrationOutput"};output.SetBounds(16,324,495,30);var browseOutput=new Button{Text="Choisir l'archive…"};browseOutput.SetBounds(523,322,128,36);
        var password=new TextBox{Name="MigrationBackupPassword",UseSystemPasswordChar=true};password.SetBounds(16,405,300,30);var confirmPassword=new TextBox{Name="MigrationBackupPasswordConfirm",UseSystemPasswordChar=true};confirmPassword.SetBounds(338,405,313,30);
        var analyze=new Button{Name="MigrationAnalyze",Text="Vérifier le volume"};analyze.SetBounds(16,467,245,42);var backup=new Button{Name="MigrationBackup",Text="3. Créer l’archive chiffrée"};backup.SetBounds(273,467,378,42);
        var backupHint=new Label{Text="Archive .deskrelaymig protégée par mot de passe (12 caractères minimum).\r\nConservez ce mot de passe pour la restauration. Fermez les applications avant la sauvegarde.\r\nLes fichiers cloud non disponibles localement, liens et éléments inaccessibles seront signalés.",AutoSize=false};backupHint.SetBounds(680,398,390,126);
        backupPage.Controls.AddRange(new Control[]{new Label{Text="PROFILS À SAUVEGARDER (cochez les profils)",AutoSize=true,Location=new Point(16,15)},profiles,refresh,review,new Label{Text="DOSSIERS POUR CHAQUE PROFIL",AutoSize=true,Location=new Point(680,15)},kinds,extra,removeExtra,custom,new Label{Text="Fichier de sauvegarde (sur un disque ou partage de votre choix)",AutoSize=true,Location=new Point(16,296)},output,browseOutput,new Label{Text="Mot de passe de l'archive",AutoSize=true,Location=new Point(16,377)},password,new Label{Text="Confirmer le mot de passe",AutoSize=true,Location=new Point(338,377)},confirmPassword,analyze,backup,backupHint});
        var archivePath=new TextBox{Name="MigrationArchivePath"};archivePath.SetBounds(16,44,650,30);var browseArchive=new Button{Text="Choisir une archive…"};browseArchive.SetBounds(680,42,390,36);
        var restorePassword=new TextBox{Name="MigrationRestorePassword",UseSystemPasswordChar=true};restorePassword.SetBounds(16,122,390,30);var inspect=new Button{Name="MigrationInspect",Text="Ouvrir et vérifier l'archive"};inspect.SetBounds(422,120,350,38);
        var archiveInfo=new Label{Name="MigrationArchiveInfo",Text="Ouvrez une archive pour choisir les profils et les dossiers à restaurer.",AutoSize=false};archiveInfo.SetBounds(16,176,1054,40);
        var mappings=new Panel{Name="MigrationMappings",AutoScroll=true};mappings.SetBounds(16,248,650,202);
        var restoreFolders=new CheckedListBox{Name="MigrationRestoreFolders",CheckOnClick=true,IntegralHeight=false};restoreFolders.SetBounds(680,248,390,202);
        var restore=new Button{Name="MigrationRestore",Text="Restaurer les fichiers sélectionnés",Enabled=false};restore.SetBounds(16,478,440,42);
        var restorePrinters=new Button{Name="MigrationRestorePrinters",Text="Reprendre les imprimantes…",Enabled=false};restorePrinters.SetBounds(468,478,270,42);
        var restoreApps=new Button{Name="MigrationRestoreApplications",Text="Applications et comptes…",Enabled=false};restoreApps.SetBounds(750,478,320,42);
        restorePrinters.Click+=delegate{if(migrationArchive!=null)OpenMigrationPrinterRecovery(migrationArchive.Manifest.Inventory);};
        restoreApps.Click+=delegate{if(migrationArchive!=null)OpenMigrationApplicationRecovery(migrationArchive.Manifest.Inventory);};
        var restoreHint=new Label{Text="Choisissez un compte local ou AD déjà créé par une première connexion Windows.\r\nAucun mot de passe Windows ni ancien profil système n'est copié. Les fichiers déjà présents sont conservés.\r\nLes dossiers supplémentaires seront placés dans Documents\\DeskRelay-Restauration du profil choisi.",AutoSize=false};restoreHint.SetBounds(16,527,1054,58);
        restorePage.Controls.AddRange(new Control[]{new Label{Text="ARCHIVE DE L'ANCIEN POSTE (.deskrelaymig)",AutoSize=true,Location=new Point(16,15)},archivePath,browseArchive,new Label{Text="Mot de passe de l'archive",AutoSize=true,Location=new Point(16,94)},restorePassword,inspect,archiveInfo,new Label{Text="ANCIEN PROFIL → PROFIL DESTINATAIRE (choix obligatoire)",AutoSize=true,Location=new Point(16,222)},mappings,new Label{Text="DOSSIERS À RESTAURER",AutoSize=true,Location=new Point(680,222)},restoreFolders,restore,restorePrinters,restoreApps,restoreHint});
        var report=new RichTextBox{Name="MigrationReport",ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.FixedSingle,WordWrap=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};report.SetBounds(16,16,1054,475);ImpAppearance.Report(report);
        var copyReport=new Button{Text="Copier le bilan",Anchor=AnchorStyles.Bottom|AnchorStyles.Left};copyReport.SetBounds(16,514,245,38);var saveReport=new Button{Text="Enregistrer le bilan (.txt)",Anchor=AnchorStyles.Bottom|AnchorStyles.Left};saveReport.SetBounds(273,514,320,38);reportPage.Controls.AddRange(new Control[]{report,copyReport,saveReport});
        var guide=new RichTextBox{Name="MigrationGuide",ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.FixedSingle,WordWrap=true,Font=new Font("Segoe UI",11),ScrollBars=RichTextBoxScrollBars.Vertical};
        using(var stream=typeof(MainForm).Assembly.GetManifestResourceStream("MigrationGuide.txt"))using(var reader=new StreamReader(stream,Encoding.UTF8))guide.Text=reader.ReadToEnd();
        var goBackup=new Button{Name="MigrationGuideBackup",Text="1. Sauvegarder sur l'ancien PC"};
        var goRestore=new Button{Name="MigrationGuideRestore",Text="2. Restaurer sur le nouveau PC"};
        guidePage.Controls.AddRange(new Control[]{guide,goBackup,goRestore});
        goBackup.Click+=delegate{pages.SelectedTab=backupPage;};goRestore.Click+=delegate{pages.SelectedTab=restorePage;};
        Action formatGuide=delegate{int start=guide.SelectionStart,length=guide.SelectionLength;guide.SelectAll();guide.SelectionFont=guide.Font;guide.SelectionColor=ImpAppearance.Ink;int offset=0;foreach(string line in guide.Lines){if(line.Length>0&&line==line.ToUpperInvariant()&&line.Any(Char.IsLetter)){guide.Select(offset,line.Length);guide.SelectionFont=new Font(guide.Font,FontStyle.Bold);}offset+=line.Length+1;}guide.Select(Math.Min(start,guide.TextLength),Math.Min(length,guide.TextLength-Math.Min(start,guide.TextLength)));};
        var mappingControls=new Dictionary<string,ComboBox>();
        var backupLocation=new ThemedComboBox{Name="MigrationBackupLocation",DropDownStyle=ComboBoxStyle.DropDownList};
        var restoreLocation=new ThemedComboBox{Name="MigrationRestoreLocation",DropDownStyle=ComboBoxStyle.DropDownList};
        foreach(Control c in backupPage.Controls)if(c.Left<680&&c.Top>=296)c.Top+=70;
        backupPage.Controls.Add(new Label{Text="EMPLACEMENT RÉSEAU ENREGISTRÉ (facultatif)",AutoSize=true,Location=new Point(16,296)});backupLocation.SetBounds(16,322,635,30);backupPage.Controls.Add(backupLocation);
        foreach(Control c in restorePage.Controls)c.Top+=70;
        restorePage.Controls.Add(new Label{Text="EMPLACEMENT RÉSEAU ENREGISTRÉ (facultatif)",AutoSize=true,Location=new Point(16,15)});restoreLocation.SetBounds(16,41,1054,30);restorePage.Controls.Add(restoreLocation);
        bool bindingLocations=false;Action loadLocations=delegate{bindingLocations=true;
            foreach(var combo in new[]{backupLocation,restoreLocation}){var previous=combo.SelectedItem as MigrationNetworkLocation;string selectedId=previous==null?null:previous.Entry.Id;combo.Items.Clear();combo.Items.Add("Choix manuel / aucun emplacement sélectionné");try{knowledgeStore.Load();foreach(var row in knowledgeStore.Entries.Where(r=>r.Kind=="Equipment"&&r.Category=="Emplacement réseau").OrderBy(r=>r.Group).ThenBy(r=>r.Site).ThenBy(r=>r.Title))combo.Items.Add(new MigrationNetworkLocation{Entry=row});}catch(Exception ex){progress.Text="Emplacements réseau non chargés : "+ex.Message;}combo.SelectedIndex=0;if(selectedId!=null)foreach(var option in combo.Items.OfType<MigrationNetworkLocation>())if(option.Entry.Id==selectedId){combo.SelectedItem=option;break;}}
        };
        bindingLocations=false;loadLocations();bindingLocations=false;
        backupLocation.SelectedIndexChanged+=delegate{if(bindingLocations)return;var choice=backupLocation.SelectedItem as MigrationNetworkLocation;if(choice==null)return;try{string folder=EquipmentEndpoint.NetworkLocation(choice.Entry.Address);output.Tag=folder;output.Text=Path.Combine(folder,Environment.MachineName+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".deskrelaymig");progress.Text="Destination sélectionnée. Les droits d'écriture seront vérifiés lors de la sauvegarde.";}catch(Exception ex){MessageBox.Show(this,ex.Message);}};
        restoreLocation.SelectedIndexChanged+=delegate{if(bindingLocations)return;var choice=restoreLocation.SelectedItem as MigrationNetworkLocation;if(choice==null)return;try{archivePath.Tag=EquipmentEndpoint.NetworkLocation(choice.Entry.Address);using(var pick=new OpenFileDialog{Filter="Archive de migration chiffrée (*.deskrelaymig)|*.deskrelaymig",InitialDirectory=EquipmentEndpoint.NetworkLocation(choice.Entry.Address)})if(pick.ShowDialog(this)==DialogResult.OK)archivePath.Text=pick.FileName;}catch(Exception ex){MessageBox.Show(this,"Impossible d'ouvrir cet emplacement : "+ex.Message);}};
        navigationButton.Click+=delegate{loadLocations();bindingLocations=false;};
        Action<IEnumerable<UserMigrationProfile>> loadProfiles=rows=>{var checkedIds=new HashSet<string>(profiles.CheckedItems.Cast<ListViewItem>().Select(item=>((UserMigrationProfile)item.Tag).Id));profiles.Items.Clear();foreach(var p in rows)profiles.Items.Add(new ListViewItem(new[]{p.Name,p.Root}){Tag=p,Checked=checkedIds.Contains(p.Id)});ImpAppearance.Rows(profiles);};
        profiles.EmptyMessage="Scannez le poste pour afficher les profils présents.";
        extra.Click+=delegate{
            if(profiles.SelectedItems.Count!=1){MessageBox.Show(this,"Sélectionnez une ligne de profil pour lui associer un dossier supplémentaire.");return;}
            var p=(UserMigrationProfile)profiles.SelectedItems[0].Tag;using(var browse=new FolderBrowserDialog{Description="Dossier supplémentaire à sauvegarder pour "+p.Name,SelectedPath=p.Root}){if(browse.ShowDialog(this)!=DialogResult.OK)return;string path=Path.GetFullPath(browse.SelectedPath);if(String.Equals(path.TrimEnd('\\'),p.Root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)||path.TrimEnd('\\')==Path.GetPathRoot(path).TrimEnd('\\')){MessageBox.Show(this,"Choisissez un dossier de données précis, pas un profil complet ni la racine d'un disque.");return;}if(custom.Items.Cast<ListViewItem>().Any(i=>((UserMigrationFolder)i.Tag).ProfileId==p.Id&&String.Equals(((UserMigrationFolder)i.Tag).Source,path,StringComparison.OrdinalIgnoreCase)))return;custom.Items.Add(new ListViewItem(new[]{p.Name,path}){Tag=new UserMigrationFolder{Id=Guid.NewGuid().ToString("N"),ProfileId=p.Id,Kind="Custom",Label=Path.GetFileName(path),Source=path}});ImpAppearance.Rows(custom);}
        };
        removeExtra.Click+=delegate{if(custom.SelectedItems.Count==1)custom.Items.Remove(custom.SelectedItems[0]);};
        browseOutput.Click+=delegate{using(var pick=new SaveFileDialog{Filter="Archive de migration chiffrée (*.deskrelaymig)|*.deskrelaymig",DefaultExt="deskrelaymig",InitialDirectory=output.Tag as string,FileName=Environment.MachineName+"-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".deskrelaymig"})if(pick.ShowDialog(this)==DialogResult.OK)output.Text=pick.FileName;};
        browseArchive.Click+=delegate{using(var pick=new OpenFileDialog{Filter="Archive de migration chiffrée (*.deskrelaymig)|*.deskrelaymig",InitialDirectory=archivePath.Tag as string})if(pick.ShowDialog(this)==DialogResult.OK)archivePath.Text=pick.FileName;};
        Func<Tuple<List<UserMigrationProfile>,List<UserMigrationFolder>>> selection=delegate{
            var chosen=profiles.CheckedItems.Cast<ListViewItem>().Select(i=>(UserMigrationProfile)i.Tag).ToList();var folders=new List<UserMigrationFolder>();var errors=new List<string>();
            if(scanned==null)throw new Exception("Cliquez d’abord sur Scanner le poste.");
            foreach(var p in chosen){
                var usual=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if(kinds.GetItemChecked(0))for(int index=0;index<UserMigrationEngine.FolderKinds.Length;index++)try{
                    string kind=UserMigrationEngine.FolderKinds[index],source=UserMigrationEngine.DestinationFolder(p,kind);
                    usual.Add(source.TrimEnd('\\'));usual.Add(Path.Combine(p.Root,kind));
                    if(Directory.Exists(source))folders.Add(new UserMigrationFolder{Id=Guid.NewGuid().ToString("N"),ProfileId=p.Id,Kind=kind,Label=UserMigrationEngine.FolderLabels[index],Source=source});
                }catch(Exception ex){errors.Add(ex.Message);}
                if(kinds.GetItemChecked(1))folders.Add(new UserMigrationFolder{Id=Guid.NewGuid().ToString("N"),ProfileId=p.Id,Kind="ProfileTree",Label="Autres fichiers du profil",Source=p.Root.TrimEnd('\\'),ExcludedRoots=usual});
            }
            if(errors.Count>0)throw new Exception(String.Join("\r\n",errors));folders.AddRange(custom.Items.Cast<ListViewItem>().Select(i=>(UserMigrationFolder)i.Tag).Where(f=>chosen.Any(p=>p.Id==f.ProfileId)));
            if(chosen.Count>0&&selectedInventory!=null){
                foreach(var item in selectedInventory.DataRoots)folders.Add(new UserMigrationFolder{Id=Guid.NewGuid().ToString("N"),ProfileId=chosen[0].Id,Kind=item.RootFiles?"RootFiles":"Custom",Label=item.Label,Source=item.Path});
                foreach(var app in selectedInventory.Applications.Where(a=>a.CopyFiles&&!String.IsNullOrWhiteSpace(a.Folder)).GroupBy(a=>a.Folder,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())){
                    if(folders.Any(f=>f.Kind!="RootFiles"&&(String.Equals(f.Source,app.Folder,StringComparison.OrdinalIgnoreCase)||app.Folder.StartsWith(f.Source.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))))continue;
                    folders.Add(new UserMigrationFolder{Id=Guid.NewGuid().ToString("N"),ProfileId=chosen[0].Id,Kind="Custom",Label="Application "+app.Name,Source=app.Folder});
                }
            }
            if(chosen.Count==0||folders.Count==0&&!kinds.GetItemChecked(2))throw new Exception("Cochez au moins un profil et des données à sauvegarder.");return Tuple.Create(chosen,folders);
        };
        IProgress<string> updates=null;
        Func<Func<CancellationToken,Task>,Task> run=async delegate(Func<CancellationToken,Task> action){
            if(migrationBusy)return;updates=new Progress<string>(text=>{progress.Text=text;});migrationBusy=true;migrationCancellation=new CancellationTokenSource();backupPage.Enabled=restorePage.Enabled=false;cancel.Enabled=true;progress.ForeColor=ImpAppearance.Ink;progress.Text="Préparation…";
            try{await action(migrationCancellation.Token);}catch(OperationCanceledException){progress.Text="Opération arrêtée. Aucune archive finale incomplète n'a été publiée.";report.AppendText("\r\nOpération arrêtée. Les fichiers déjà restaurés sont conservés.\r\n");pages.SelectedTab=reportPage;}
            catch(Exception ex){progress.Text="Opération non terminée. Consultez le bilan.";report.AppendText("\r\nERREUR : "+ex.Message+"\r\n");pages.SelectedTab=reportPage;MessageBox.Show(this,ex.Message,"Migration de poste",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            finally{backupPage.Enabled=restorePage.Enabled=true;cancel.Enabled=false;migrationCancellation.Dispose();migrationCancellation=null;migrationBusy=false;}
        };
        review.Click+=delegate{if(scanned!=null){var choice=ChooseMigrationInventory(scanned,selectedInventory);if(choice!=null)selectedInventory=choice;}};
        refresh.Click+=async delegate{
            await run(async token=>{
                List<UserMigrationProfile> found=null;
                var result=await Task.Run(()=>MigrationInventoryReader.Scan(token,updates,out found));
                scanned=result;selectedInventory=null;review.Enabled=true;loadProfiles(found);
                progress.Text="Scan terminé • "+found.Count+" profil(s) • "+result.Applications.Count+" application(s) • "+result.Printers.Count+" imprimante(s). Cochez les profils et ouvrez l’inventaire.";
            });
        };
        analyze.Click+=async delegate{Tuple<List<UserMigrationProfile>,List<UserMigrationFolder>> choices;try{choices=selection();}catch(Exception ex){MessageBox.Show(this,ex.Message);return;}bool includeOutlook=kinds.GetItemChecked(2);await run(async token=>{var plan=await Task.Run(()=>UserMigrationEngine.ScanWorkstation(choices.Item1,choices.Item2,includeOutlook,token,updates));long bytes=plan.Files.Where(f=>!f.Directory).Sum(f=>f.Length);report.Text="ANALYSE — "+DateTime.Now.ToString("dd/MM/yyyy HH:mm")+"\r\nProfils : "+plan.Profiles.Count+"\r\nDossiers : "+plan.Folders.Count+"\r\nFichiers : "+plan.Files.Count(f=>!f.Directory)+"\r\nVolume : "+UserMigrationEngine.Size(bytes)+"\r\nPrévoir environ deux fois ce volume sur le disque de sauvegarde pour la préparation.\r\n\r\n"+String.Join("\r\n",plan.Issues)+"\r\n\r\n"+plan.OutlookNotes;progress.Text="Analyse terminée. "+plan.Issues.Count+" élément(s) à vérifier.";pages.SelectedTab=reportPage;});};
        backup.Click+=async delegate{
            Tuple<List<UserMigrationProfile>,List<UserMigrationFolder>> choices;string path=output.Text.Trim(),secret=password.Text;
            bool includeOutlook=kinds.GetItemChecked(2);
            try{choices=selection();if(selectedInventory==null)throw new Exception("Validez le choix des applications et des imprimantes dans l’inventaire.");if(secret.Length<12||secret!=confirmPassword.Text)throw new Exception("Le mot de passe doit contenir au moins 12 caractères et les deux saisies doivent être identiques.");if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path))throw new Exception("Choisissez le fichier de sauvegarde.");if(File.Exists(path))throw new Exception("Choisissez un nouveau nom d'archive pour conserver le fichier existant.");}catch(Exception ex){MessageBox.Show(this,ex.Message);return;}
            var inventory=selectedInventory;
            await run(async token=>{
                var plan=await Task.Run(()=>UserMigrationEngine.ScanWorkstation(choices.Item1,choices.Item2,includeOutlook,token,updates));
                plan.Inventory=inventory;
                token.ThrowIfCancellationRequested();
                var preview=MigrationPlan.Describe(plan);
                string summary=preview.Summary()+"\r\n\r\nDestination : "+path;
                if(MessageBox.Show(this,summary+"\r\n\r\nCréer l’archive ?", "Avant sauvegarde",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                    progress.Text="Sauvegarde annulée avant écriture.";
                    return;
                }
                var result=await Task.Run(()=>UserMigrationEngine.Backup(plan,path,secret,token,updates));
                report.Text=summary+"\r\n\r\n"+result.Report()+(inventory==null?"":"\r\n\r\n"+inventory.Report());progress.Text="Archive vérifiée : "+result.Copied+" fichier(s), "+result.Failed+" élément(s) non sauvegardé(s).";if(result.Failed>0)progress.ForeColor=ImpAppearance.Warning;pages.SelectedTab=reportPage;password.Clear();confirmPassword.Clear();});
        };
        inspect.Click+=async delegate{
            string path=archivePath.Text.Trim(),secret=restorePassword.Text;if(!File.Exists(path)){MessageBox.Show(this,"Choisissez une archive existante.");return;}
            await run(async token=>{
                restore.Enabled=restorePrinters.Enabled=restoreApps.Enabled=false;mappingControls.Clear();foreach(Control c in mappings.Controls.Cast<Control>().ToArray())c.Dispose();restoreFolders.Items.Clear();if(migrationArchive!=null){migrationArchive.Dispose();migrationArchive=null;}
                migrationArchive=await Task.Run(()=>UserMigrationEngine.OpenArchive(path,secret,token,updates));var manifest=migrationArchive.Manifest;var destinations=UserMigrationEngine.Profiles();int y=8;
                foreach(var old in manifest.Profiles){var label=new Label{Text=old.Name+" ("+manifest.Computer+")",AutoSize=true,Location=new Point(4,y)};var choose=new ThemedComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Name="MigrationTarget_"+mappingControls.Count};choose.SetBounds(4,y+26,610,30);choose.Items.Add(new MigrationProfileChoice());foreach(var p in destinations)choose.Items.Add(new MigrationProfileChoice{Profile=p});choose.SelectedIndex=0;mappingControls.Add(old.Id,choose);mappings.Controls.AddRange(new Control[]{label,choose});y+=78;}
                foreach(var folder in manifest.Folders){var old=manifest.Profiles.Single(p=>p.Id==folder.ProfileId);restoreFolders.Items.Add(new MigrationFolderChoice{Folder=folder,ProfileName=old.Name},true);}
                archiveInfo.Text="Ancien poste : "+manifest.Computer+" • "+manifest.Profiles.Count+" profil(s) • "+manifest.Files.Count(f=>!f.Directory)+" fichier(s) • "+UserMigrationEngine.Size(manifest.Files.Where(f=>!f.Directory).Sum(f=>f.Length))+(manifest.Inventory==null?"":" • Inventaire disponible dans Bilan");
                restoreHint.Text=manifest.OutlookNotes!=null?"PST : Documents\\DeskRelay-Outlook (sous-dossiers distincts). Signatures : dossier du profil choisi.\r\nFermez Outlook avant de restaurer. Reconnectez les comptes et ouvrez les PST dans Outlook après restauration.\r\nAucun mot de passe ni réglage de compte transféré. Les fichiers existants sont conservés.":"Choisissez un compte Windows déjà créé par une première connexion. Les fichiers existants sont conservés.\r\nDossiers supplémentaires : Documents\\DeskRelay-Restauration du profil choisi.";report.Text="ARCHIVE VÉRIFIÉE\r\n"+archiveInfo.Text+"\r\n\r\n"+manifest.OutlookNotes+"\r\n\r\nÉLÉMENTS NON SAUVEGARDÉS SUR LE POSTE SOURCE\r\n"+(manifest.Issues==null||manifest.Issues.Count==0?"Aucun signalé.":String.Join("\r\n",manifest.Issues));ImpAppearance.Apply(mappings);ImpAppearance.StrongWorkspace(migrationWorkspace);restore.Enabled=true;progress.Text="Archive vérifiée. Associez les profils avant de lancer la restauration.";restorePassword.Clear();
                if(manifest.Inventory!=null)report.AppendText("\r\n\r\n"+manifest.Inventory.Report());
                restorePrinters.Enabled=manifest.Inventory!=null&&manifest.Inventory.Printers.Count>0;
                restoreApps.Enabled=true;
            });
        };
        restore.Click+=async delegate{
            if(migrationArchive==null)return;var targets=new Dictionary<string,string>();
            try{
                var assigned=new Dictionary<string,UserMigrationProfile>();foreach(var pair in mappingControls){var choice=pair.Value.SelectedItem as MigrationProfileChoice;if(choice!=null&&choice.Profile!=null)assigned.Add(pair.Key,choice.Profile);}
                if(assigned.Count==0)throw new Exception("Choisissez au moins un profil destinataire dans la liste. Le compte doit avoir ouvert une session une première fois.");
                if(assigned.Values.Select(p=>p.Root).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=assigned.Count)throw new Exception("Associez chaque ancien profil à un profil destinataire distinct.");
                foreach(MigrationFolderChoice item in restoreFolders.CheckedItems){UserMigrationProfile target;if(!assigned.TryGetValue(item.Folder.ProfileId,out target))continue;string rootFolder;
                    if(item.Folder.Kind=="ProfileTree")rootFolder=target.Root;
                    else if(item.Folder.Kind=="Custom"||item.Folder.Kind=="RootFiles"){string label=new string((item.Folder.Label??"Dossier").Where(c=>Char.IsLetterOrDigit(c)||c==' '||c=='-'||c=='_').Take(45).ToArray()).Trim();if(label.Length==0)label="Dossier";rootFolder=Path.Combine(UserMigrationEngine.DestinationFolder(target,"Documents"),"DeskRelay-Restauration",label+"-"+item.Folder.Id.Substring(0,8));}
                    else rootFolder=OutlookMigration.RestoreFolder(target,item.Folder);
                    targets.Add(item.Folder.Id,rootFolder);
                }
                if(targets.Count==0)throw new Exception("Choisissez au moins un dossier d'un profil associé.");
                string summary=String.Join("\r\n",assigned.Select(p=>migrationArchive.Manifest.Profiles.Single(old=>old.Id==p.Key).Name+" → "+p.Value.Root))+"\r\n\r\nDossiers destinataires :\r\n"+String.Join("\r\n",targets.Values.Distinct());
                if(MessageBox.Show(this,"Restaurer les fichiers avec ces associations ?\r\n\r\n"+summary+"\r\n\r\nLes fichiers déjà présents seront conservés. Consultez le bilan pour la reprise des applications et des imprimantes.","Confirmer la restauration",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Migration de poste");return;}
            await run(async token=>{var result=await Task.Run(()=>UserMigrationEngine.Restore(migrationArchive,targets,token,updates));report.Text=result.Report();if(result.Failed>0||result.Conflicts>0||result.Cancelled)progress.ForeColor=ImpAppearance.Warning;progress.Text=result.Cancelled?"Restauration arrêtée. Consultez le bilan.":"Restauration terminée : "+result.Copied+" fichier(s), "+result.Identical+" identique(s), "+result.Conflicts+" conflit(s), "+result.Failed+" erreur(s).";pages.SelectedTab=reportPage;});
        };
        cancel.Click+=delegate{if(migrationCancellation!=null)migrationCancellation.Cancel();};
        foreach(var page in new[]{backupPage,restorePage}){page.AutoScroll=true;page.AutoScrollMinSize=new Size(1090,678);}
        Action layout=delegate{
            int w=migrationWorkspace.ClientSize.Width,h=migrationWorkspace.ClientSize.Height;pages.SetBounds(28,110,w-56,Math.Max(380,h-204));progress.SetBounds(28,h-80,w-290,54);cancel.SetBounds(w-244,h-80,216,40);
            foreach(TabPage page in pages.TabPages)page.Size=pages.DisplayRectangle.Size;
            report.SetBounds(16,16,Math.Max(400,reportPage.ClientSize.Width-32),Math.Max(200,reportPage.ClientSize.Height-88));copyReport.Top=saveReport.Top=reportPage.ClientSize.Height-56;
            guide.SetBounds(16,16,Math.Max(400,guidePage.ClientSize.Width-32),Math.Max(200,guidePage.ClientSize.Height-88));goBackup.SetBounds(16,guidePage.ClientSize.Height-56,310,38);goRestore.SetBounds(338,guidePage.ClientSize.Height-56,320,38);
        };
        migrationWorkspace.Resize+=delegate{layout();};pages.SelectedIndexChanged+=delegate{layout();};layout();
        copyReport.Click+=delegate{if(report.TextLength>0)try{Clipboard.SetText(report.Text);}catch(Exception ex){MessageBox.Show(this,ex.Message);}};
        saveReport.Click+=delegate{using(var pick=new SaveFileDialog{Filter="Bilan texte (*.txt)|*.txt",FileName="Migration-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".txt"})if(pick.ShowDialog(this)==DialogResult.OK)try{File.WriteAllText(pick.FileName,report.Text,new UTF8Encoding(true));}catch(Exception ex){MessageBox.Show(this,ex.Message);}};
        var oldSwitch=switchWorkspace;switchWorkspace=delegate(bool tools){migrationWorkspace.Hide();oldSwitch(tools);};var oldKnowledge=openKnowledge;openKnowledge=delegate{migrationWorkspace.Hide();oldKnowledge();};
        navigationButton.Click+=delegate{printerWorkspace.Hide();toolsWorkspace.Hide();knowledgeWorkspace.Hide();migrationWorkspace.Show();migrationWorkspace.BringToFront();navigation.BringToFront();ImpAppearance.Apply(navigation);ImpAppearance.Primary(navigationButton);};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(migrationBusy){e.Cancel=true;if(migrationCancellation!=null)migrationCancellation.Cancel();MessageBox.Show(this,"Arrêt de la migration en cours. Attendez le bilan avant de fermer la fenêtre.");}};
        EventHandler appearance=delegate{ImpAppearance.Apply(migrationWorkspace);ImpAppearance.StrongWorkspace(migrationWorkspace);title.ForeColor=ImpAppearance.Ink;ImpAppearance.Primary(backup);ImpAppearance.Primary(restore);if(migrationWorkspace.Visible){ImpAppearance.Apply(navigation);ImpAppearance.Primary(navigationButton);}};
        ThemeSettings.Changed+=appearance;EventHandler guideAppearance=delegate{formatGuide();};ThemeSettings.Changed+=guideAppearance;FormClosed+=delegate{ThemeSettings.Changed-=appearance;ThemeSettings.Changed-=guideAppearance;if(migrationArchive!=null)migrationArchive.Dispose();};appearance(null,EventArgs.Empty);formatGuide();
    }
}
public class MigrationFolderChoice {
    public UserMigrationFolder Folder;public string ProfileName;
    public override string ToString(){return ProfileName+" — "+Folder.Label;}
}
public class MigrationNetworkLocation {
    public KnowledgeEntry Entry;
    public override string ToString(){return Entry.Group+" / "+Entry.Site+" — "+Entry.Title+" — "+Entry.Address;}
}





