using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed class MaintenanceWorkspace : ThemedWorkspace {
    readonly ThemedTabs tabs=new ThemedTabs{Name="MaintenanceTabs",Dock=DockStyle.Fill,SizeMode=TabSizeMode.Fixed,ItemSize=new Size(174,38)};
    readonly RichTextBox log=new RichTextBox{Name="MaintenanceLog",ReadOnly=true,DetectUrls=false,ScrollBars=RichTextBoxScrollBars.Vertical,Dock=DockStyle.Fill,WordWrap=true,BorderStyle=BorderStyle.FixedSingle};
    readonly Label elapsed=new Label{Name="MaintenanceElapsed",Text="Temps écoulé : —",AutoSize=true,Margin=new Padding(16,6,0,0)};
    readonly ThemedCheckBox followLog=new ThemedCheckBox{Name="MaintenanceFollowLog",Text="Suivre la sortie",AutoSize=true,Checked=true,Margin=new Padding(15,0,0,0)};
    readonly Stopwatch operationClock=new Stopwatch();
    readonly Timer journalTimer=new Timer{Interval=125};
    readonly Queue<string> pendingLog=new Queue<string>();
    int pendingCharacters;
    bool pendingTruncated;
    const int JournalLimit=140000;
    const string TruncatedNotice="[… sortie précédente tronquée …]\n";
    const int SetRedraw=0x000B,GetFirstVisibleLine=0x00CE,LineScroll=0x00B6;
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr wParam,IntPtr lParam);
    readonly Label status=new Label{AutoSize=true,Text="Prêt. Sélectionnez une rubrique."};
    bool busy; public bool Busy { get { return busy; } }
    readonly Action[] loadTabs=new Action[5];
    readonly bool[] loaded=new bool[5];
    sealed class InventoryPage {
        public TabPage Page;
        public TextBox Filter;
        public ListView List;
        public FlowLayoutPanel Actions;
        public Label Hint;
        public List<MaintenanceRow> Rows=new List<MaintenanceRow>();
        public MaintenanceRow Selected { get{return List.SelectedItems.Count==1?List.SelectedItems[0].Tag as MaintenanceRow:null;} }
    }

    public MaintenanceWorkspace(){
        Name="MaintenanceWorkspace";Font=new Font("Segoe UI",9.5f);
        var layout=new BufferedGrid{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(16,12,16,10)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,66));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,33));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,150));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,28));
        var heading=new BufferedFlowPanel{Dock=DockStyle.Fill,WrapContents=false,FlowDirection=FlowDirection.LeftToRight};
        var title=new Label{Text="Maintenance Windows",Font=new Font("Segoe UI",20,FontStyle.Bold),AutoSize=true,Margin=new Padding(0,3,16,0)};
        var admin=new Label{Text=Environment.MachineName+"  •  "+(WindowsMaintenance.Admin?"Administrateur":"Session standard"),AutoSize=true,Margin=new Padding(0,17,12,0)};
        heading.Controls.AddRange(new Control[]{title,admin});
        var logbar=new BufferedFlowPanel{Dock=DockStyle.Fill,WrapContents=false};
        logbar.Controls.Add(new Label{Text="Journal des opérations",AutoSize=true,Margin=new Padding(0,6,14,0)});
        var copy=Button("Copier le journal",156);copy.Height=26;copy.Margin=new Padding(0,0,0,0);logbar.Controls.Add(copy);
        logbar.Controls.AddRange(new Control[]{followLog,elapsed});
        copy.Click+=delegate{FlushJournal();if(log.TextLength>0)try{Clipboard.SetText(log.Text);}catch(Exception ex){MessageBox.Show(this,ex.Message,"Copie impossible");}};
        followLog.CheckedChanged+=delegate{if(followLog.Checked){log.Select(log.TextLength,0);log.ScrollToCaret();}};
        journalTimer.Tick+=delegate{FlushJournal();if(operationClock.IsRunning)ShowElapsed(false);};
        Disposed+=delegate{journalTimer.Dispose();};
        layout.Controls.Add(heading,0,0);layout.Controls.Add(tabs,0,1);layout.Controls.Add(logbar,0,2);layout.Controls.Add(log,0,3);layout.Controls.Add(status,0,4);Controls.Add(layout);
        BuildServices();BuildUpdates();BuildCleanup();BuildRepair();BuildSoftware();
        tabs.SelectedIndexChanged+=delegate{LoadSelected();};
        VisibleChanged+=delegate{if(Visible&&IsHandleCreated)BeginInvoke((Action)LoadSelected);};
        EventHandler theme=delegate{BackColor=ImpAppearance.Surface;ImpAppearance.Apply(this);ImpAppearance.StrongWorkspace(this);};
        ThemeSettings.Changed+=theme;Disposed+=delegate{ThemeSettings.Changed-=theme;};theme(null,EventArgs.Empty);
    }

    void LoadSelected(){if(IsDisposed||Disposing||!Visible||!IsHandleCreated||busy)return;int index=tabs.SelectedIndex;if(index>=0&&!loaded[index]&&loadTabs[index]!=null)loadTabs[index]();}
    static Button Button(string name,int width){return new Button{Text=name,Width=width,Height=34,Margin=new Padding(0,0,7,4)};}
    static Label Note(string text){return new Label{Text=text,AutoSize=true,MaximumSize=new Size(850,0),Margin=new Padding(0,6,0,8)};}
    void QueueJournal(string line){
        string text=(line??"")+"\n";
        lock(pendingLog){
            int limit=JournalLimit-TruncatedNotice.Length;
            if(text.Length>limit){text=text.Substring(text.Length-limit);pendingTruncated=true;}
            pendingLog.Enqueue(text);pendingCharacters+=text.Length;
            while(pendingCharacters>limit){pendingCharacters-=pendingLog.Dequeue().Length;pendingTruncated=true;}
        }
    }
    void FlushJournal(){
        string batch;
        lock(pendingLog){
            if(pendingLog.Count==0)return;
            batch=(pendingTruncated?TruncatedNotice:"")+String.Concat(pendingLog);
            pendingLog.Clear();pendingCharacters=0;pendingTruncated=false;
        }
        int selection=log.SelectionStart,length=log.SelectionLength;
        bool follow=followLog.Checked&&(!log.Focused||length==0);
        int top=follow?0:log.GetCharIndexFromPosition(new Point(1,1));
        bool redraw=log.Visible&&log.IsHandleCreated;
        if(redraw)SendMessage(log.Handle,SetRedraw,IntPtr.Zero,IntPtr.Zero);
        try{
            int removed=Math.Max(0,log.TextLength+batch.Length-JournalLimit);
            if(removed>0){
                string previous=log.Text;
                removed=Math.Min(removed,previous.Length);
                int endOfLine=previous.IndexOf('\n',removed);
                if(endOfLine>=0&&endOfLine-removed<2048)removed=endOfLine+1;
                log.Text=previous.Substring(removed)+batch;
            }else{log.Select(log.TextLength,0);log.SelectedText=batch;}
            if(follow){log.Select(log.TextLength,0);log.ScrollToCaret();}
            else{
                int start=Math.Max(0,selection-removed),end=Math.Max(start,selection+length-removed);
                log.Select(start,end-start);
                int firstLine=SendMessage(log.Handle,GetFirstVisibleLine,IntPtr.Zero,IntPtr.Zero).ToInt32();
                int desiredLine=log.GetLineFromCharIndex(Math.Max(0,top-removed));
                SendMessage(log.Handle,LineScroll,IntPtr.Zero,(IntPtr)(desiredLine-firstLine));
            }
        }finally{
            if(redraw){SendMessage(log.Handle,SetRedraw,(IntPtr)1,IntPtr.Zero);log.Invalidate();}
        }
    }
    string Duration(){
        var time=operationClock.Elapsed;
        return String.Format("{0:00}:{1:00}:{2:00}",(long)time.TotalHours,time.Minutes,time.Seconds);
    }
    void ShowElapsed(bool finished){
        string text=(finished?"Dernière durée : ":"Temps écoulé : ")+Duration();
        if(elapsed.Text!=text)elapsed.Text=text;
    }
    async Task Work(string title,Action<Action<string>> work,Action success=null,bool timed=true){
        if(busy)return;busy=true;tabs.Enabled=false;status.Text=title+"…";
        if(timed){operationClock.Restart();ShowElapsed(false);}
        QueueJournal("");QueueJournal(DateTime.Now.ToString("HH:mm:ss")+"  "+title);
        FlushJournal();journalTimer.Start();
        try{await Task.Run(()=>work(QueueJournal));if(success!=null)success();status.Text="Terminé. Consultez le journal.";}
        catch(Exception ex){QueueJournal("Échec : "+ex.GetBaseException().Message);status.Text="Action non terminée. Consultez le journal.";}
        finally{
            journalTimer.Stop();
            if(timed){operationClock.Stop();ShowElapsed(true);QueueJournal("Durée : "+Duration());}
            FlushJournal();busy=false;tabs.Enabled=true;
        }
    }
    bool Confirm(string title,string text){return MessageBox.Show(this,text,title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
    bool ConfirmServiceDeletion(MaintenanceRow row){
        using(var prompt=new Form{Text="Supprimer un service Windows",ClientSize=new Size(565,210),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false}){
            var label=new Label{Text="Service : "+row.Name+"\r\nNom exact : "+row.Key+"\r\n\r\nCette action retire son inscription de Windows et peut affecter le logiciel associé. Saisissez le nom exact pour continuer.",Bounds=new Rectangle(16,16,533,102)};
            var input=new TextBox{Bounds=new Rectangle(16,124,533,27)};var ok=Button("Supprimer le service",192);ok.SetBounds(184,164,192,32);ok.DialogResult=DialogResult.OK;ok.Enabled=false;
            var cancel=Button("Annuler",157);cancel.SetBounds(392,164,157,32);cancel.DialogResult=DialogResult.Cancel;
            input.TextChanged+=delegate{ok.Enabled=String.Equals(input.Text,row.Key,StringComparison.Ordinal);};prompt.Controls.AddRange(new Control[]{label,input,ok,cancel});prompt.AcceptButton=ok;prompt.CancelButton=cancel;ImpAppearance.Dialog(prompt);
            return prompt.ShowDialog(this)==DialogResult.OK&&String.Equals(input.Text,row.Key,StringComparison.Ordinal);
        }
    }
    InventoryPage Inventory(string title,string filterHint,string[] columns,int[] widths,string hint){
        var p=new InventoryPage{Page=new BufferedTabPage(title),List=new ThemedDetailListView{View=View.Details,Dock=DockStyle.Fill,FullRowSelect=true,HideSelection=false,MultiSelect=false,EmptyMessage="Cliquez sur Actualiser pour charger la liste."},Filter=new TextBox{Dock=DockStyle.Fill},Actions=new BufferedFlowPanel{Dock=DockStyle.Fill,WrapContents=true},Hint=Note(hint)};
        var grid=new BufferedGrid{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=1,RowCount=4};
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,37));grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));grid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));grid.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
        var filter=new BufferedGrid{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};filter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,170));filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));filter.Controls.Add(new Label{Text=filterHint,AutoSize=true,Margin=new Padding(0,5,0,0)},0,0);filter.Controls.Add(p.Filter,1,0);
        for(int i=0;i<columns.Length;i++)p.List.Columns.Add(columns[i],widths[i]);
        grid.Controls.Add(filter,0,0);grid.Controls.Add(p.List,0,1);grid.Controls.Add(p.Actions,0,2);grid.Controls.Add(p.Hint,0,3);p.Page.Controls.Add(grid);tabs.TabPages.Add(p.Page);
        p.Filter.TextChanged+=delegate{Render(p);};return p;
    }
    static void Render(InventoryPage p){
        p.List.BeginUpdate();try{p.List.Items.Clear();foreach(var row in p.Rows)if(SearchTools.Contains(String.Join(" ",row.Cells())+" "+row.Key+" "+row.Path,p.Filter.Text))p.List.Items.Add(new ListViewItem(row.Cells()){Tag=row});}
        finally{p.List.EndUpdate();}ImpAppearance.Rows(p.List);
        ((EmptyStateListView)p.List).EmptyMessage=p.Rows.Count==0?"Aucune entrée renvoyée par Windows.":"Aucune entrée ne correspond à la recherche.";
    }
    async Task LoadInventory(InventoryPage p,int index,string title,Func<List<MaintenanceRow>> get,bool timed){
        List<MaintenanceRow> rows=null;await Work(title,output=>{rows=get();output(rows.Count+" entrée(s) trouvée(s).");},()=>{p.Rows=rows;loaded[index]=true;Render(p);},timed);
    }
    Button ActionButton(InventoryPage p,string caption,int width){var button=Button(caption,width);p.Actions.Controls.Add(button);return button;}
    void BuildServices(){
        var p=Inventory("Services Windows","Nom du service",new[]{"Service","État","Nom interne / démarrage"},new[]{315,140,385},"Le mode de démarrage et l’état sont distincts : désactiver ne stoppe pas un service déjà en cours.");
        Func<bool,Task> reload=timed=>LoadInventory(p,0,"Lecture des services",WindowsMaintenance.Services,timed);loadTabs[0]=async delegate{await reload(false);};
        ActionButton(p,"Actualiser",105).Click+=async delegate{await reload(true);};
        string[] labels={"Démarrer","Arrêter","Redémarrer","Désactiver","Supprimer"};string[] actions={"start","stop","restart","disable","delete"};
        for(int i=0;i<actions.Length;i++){
            string action=actions[i],label=labels[i];var button=ActionButton(p,label,119);button.Enabled=false;
            p.List.SelectedIndexChanged+=delegate{var row=p.Selected;button.Enabled=WindowsMaintenance.Admin&&row!=null&&(action=="delete"||action=="start"?row.State=="Arrêté":action=="disable"||row.State=="En cours"||action=="stop"&&row.State=="En pause");};
            button.Click+=async delegate{var row=p.Selected;if(row==null||!WindowsMaintenance.Admin||busy)return;
                bool go=action=="delete"?ConfirmServiceDeletion(row):Confirm(label+" le service",label+" « "+row.Name+" » ("+row.Key+") sur "+Environment.MachineName+" ?");
                if(!go)return;await Work(label+" : "+row.Key,output=>WindowsMaintenance.ChangeService(row.Key,action,output));await reload(false);};
        }
    }
    void BuildUpdates(){
        const string installedHint="Catalogue local de Windows Update. Les KB absentes du catalogue peuvent encore apparaître dans l’historique ou dans les Paramètres Windows.";
        var p=Inventory("Windows Update","Rechercher une KB",new[]{"Mise à jour","KB ou date","État / résultat"},new[]{430,153,260},installedHint);bool history=false;
        var remove=ActionButton(p,"Désinstaller la sélection",196);remove.Enabled=false;
        var installed=ActionButton(p,"KB installées",132);var historyButton=ActionButton(p,"Historique",120);
        var settings=ActionButton(p,"Paramètres Windows",174);settings.Click+=delegate{OpenSettings("ms-settings:windowsupdate");};
        Func<bool,bool,Task> reload=async (mode,timed)=>{
            List<MaintenanceRow> rows=null;await Work(mode?"Lecture de l'historique":"Lecture des mises à jour installées",output=>{rows=mode?MaintenanceUpdates.History():MaintenanceUpdates.Installed();output(rows.Count+" entrée(s) trouvée(s).");},()=>{
                history=mode;loaded[1]=true;p.Rows=rows;p.Hint.Text=mode?"Historique local : une mise à jour affichée ici n’est pas nécessairement encore installée.":installedHint;Render(p);remove.Enabled=false;},timed);
        };
        loadTabs[1]=async delegate{await reload(false,false);};installed.Click+=async delegate{await reload(false,true);};historyButton.Click+=async delegate{await reload(true,true);};
        p.List.SelectedIndexChanged+=delegate{remove.Enabled=WindowsMaintenance.Admin&&!history&&p.Selected!=null&&p.Selected.Allowed;};
        remove.Click+=async delegate{var row=p.Selected;if(busy||history||row==null||!row.Allowed||!WindowsMaintenance.Admin)return;
            if(!Confirm("Désinstaller une mise à jour","Désinstaller la mise à jour sélectionnée sur "+Environment.MachineName+" ?\r\n\r\n"+row.Name+"\r\n"+row.State+"\r\n\r\nWindows peut demander un redémarrage."))return;
            await Work("Désinstallation de la mise à jour",output=>MaintenanceUpdates.Uninstall(row,output));await reload(false,false);};
    }
    void OpenSettings(string uri){try{using(var process=Process.Start(new ProcessStartInfo(uri){UseShellExecute=true})){}}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Impossible d'ouvrir les paramètres Windows");}}
    FlowLayoutPanel ActionPage(string title){
        var page=new BufferedTabPage(title);var panel=new BufferedFlowPanel{Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(16,12,12,8)};page.Controls.Add(panel);tabs.TabPages.Add(page);return panel;
    }
    void Command(FlowLayoutPanel panel,string name,string description,Func<MaintenanceCommand> command,bool requireAdmin,bool confirm){
        panel.Controls.Add(Note(description));var button=Button(name,326);panel.Controls.Add(button);button.Enabled=!requireAdmin||WindowsMaintenance.Admin;
        button.Click+=async delegate{
            MaintenanceCommand chosen;try{chosen=command();if(requireAdmin)WindowsMaintenance.RequireAdmin();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Commande indisponible");return;}
            if(confirm&&!Confirm(name,description+"\r\n\r\nPoste : "+Environment.MachineName+"\r\nCommande : "+chosen+"\r\n\r\nContinuer ?"))return;
            await Work(name,output=>{if(requireAdmin)WindowsMaintenance.RequireAdmin();WindowsMaintenance.RunChecked(chosen,output);});
        };
    }
    void BuildCleanup(){
        var panel=ActionPage("Nettoyage");
        Command(panel,"Ouvrir Nettoyage de disque","Sélectionnez les fichiers temporaires, caches, rapports et journaux de diagnostic à supprimer. Pour les résidus Windows Update, utilisez « Nettoyer les fichiers système » si Windows propose cette catégorie.",()=>WindowsMaintenance.SystemCommand("cleanmgr.exe","/d "+Path.GetPathRoot(Environment.SystemDirectory).Substring(0,2),true),false,false);
        Command(panel,"Nettoyer les composants obsolètes","DISM retire les composants Windows remplacés. Cette opération peut prendre du temps. L’option ResetBase n’est pas utilisée.",()=>WindowsMaintenance.SystemCommand("dism.exe","/Online /Cleanup-Image /StartComponentCleanup"),true,true);
    }
    void BuildRepair(){
        var panel=ActionPage("Maintenance système");
        var checks=new BufferedFlowPanel{AutoSize=true,WrapContents=true,MaximumSize=new Size(850,0),Margin=new Padding(0)};
        panel.Controls.Add(Note("SFC contrôle les fichiers protégés. DISM analyse ou répare l’image Windows utilisée par le poste."));
        Action<string,string,MaintenanceCommand,bool> compact=delegate(string label,string description,MaintenanceCommand command,bool confirm){
            var button=Button(label,196);button.Enabled=WindowsMaintenance.Admin;checks.Controls.Add(button);
            button.Click+=async delegate{if(confirm&&!Confirm(label,description+"\r\n\r\nPoste : "+Environment.MachineName+"\r\n"+command))return;
                await Work(label,output=>{WindowsMaintenance.RequireAdmin();WindowsMaintenance.RunChecked(command,output);});};
        };
        compact("Vérifier les fichiers (SFC)","",WindowsMaintenance.SystemCommand("sfc.exe","/verifyonly"),false);
        compact("Réparer les fichiers (SFC)","SFC répare les fichiers système protégés quand c’est possible.",WindowsMaintenance.SystemCommand("sfc.exe","/scannow"),true);
        compact("Analyser l’image (DISM)","",WindowsMaintenance.SystemCommand("dism.exe","/Online /Cleanup-Image /ScanHealth"),false);
        compact("Réparer l’image (DISM)","DISM répare le magasin de composants. Windows peut utiliser la source de réparation configurée, dont Windows Update.",WindowsMaintenance.SystemCommand("dism.exe","/Online /Cleanup-Image /RestoreHealth"),true);
        panel.Controls.Add(checks);panel.Controls.Add(Note("CHKDSK : sélectionnez un volume local. Vérifier ne demande aucune correction ; Réparer ouvre la console Windows et peut proposer de planifier l’intervention au prochain démarrage."));
        var disks=new ThemedComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=155};
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed&&d.IsReady))disks.Items.Add(drive.Name);
        if(disks.Items.Count>0){disks.SelectedItem=Path.GetPathRoot(Environment.SystemDirectory);if(disks.SelectedIndex<0)disks.SelectedIndex=0;}
        panel.Controls.Add(disks);
        Command(panel,"Vérifier le volume (CHKDSK)","Contrôle du système de fichiers, sans option de réparation.",()=>WindowsMaintenance.DiskCommand(disks.SelectedItem as string,false),true,false);
        Command(panel,"Réparer le volume (CHKDSK /f)","Fermez les applications qui utilisent ce volume. Lisez l’invite Windows avant d’accepter un démontage ou une planification.",()=>WindowsMaintenance.DiskCommand(disks.SelectedItem as string,true),true,true);
    }
    void BuildSoftware(){
        var p=Inventory("Logiciels installés","Nom, version, éditeur",new[]{"Logiciel","Version","Éditeur / portée"},new[]{365,140,340},"Inventaire des entrées classiques 32/64 bits. Pour les applications du Microsoft Store, utilisez Applications installées.");
        Func<bool,Task> reload=timed=>LoadInventory(p,4,"Lecture des logiciels installés",WindowsMaintenance.Software,timed);loadTabs[4]=async delegate{await reload(false);};
        ActionButton(p,"Actualiser",100).Click+=async delegate{await reload(true);};
        var normal=ActionButton(p,"Désinstaller",130);var silent=ActionButton(p,"Désinstaller en silence",189);normal.Enabled=silent.Enabled=false;
        ActionButton(p,"Applications installées",190).Click+=delegate{OpenSettings("ms-settings:appsfeatures");};
        p.List.SelectedIndexChanged+=delegate{var row=p.Selected;normal.Enabled=row!=null&&(row.Msi||!String.IsNullOrWhiteSpace(row.Path));silent.Enabled=row!=null&&(row.Msi||!String.IsNullOrWhiteSpace(row.Quiet));};
        Func<bool,Task> remove=async quiet=>{
            var row=p.Selected;if(row==null||busy)return;MaintenanceCommand command;try{command=WindowsMaintenance.SoftwareCommand(row,quiet);}catch(Exception ex){MessageBox.Show(this,ex.Message,"Désinstallation indisponible");return;}
            if(!Confirm("Désinstaller le logiciel","Logiciel : "+row.Name+" "+row.State+"\r\nPortée : "+row.Scope+"\r\n\r\n"+(quiet?"Désinstallation silencieuse fournie par l’éditeur ou Windows Installer.":"Le désinstallateur du logiciel sera ouvert.")+"\r\n\r\nCommande : "+command+"\r\n\r\nContinuer ?"))return;
            await Work("Désinstallation : "+row.Name,output=>WindowsMaintenance.UninstallSoftware(row,quiet,output));await reload(false);
        };
        normal.Click+=async delegate{await remove(false);};silent.Click+=async delegate{await remove(true);};
    }
}

public partial class MainForm {
    MaintenanceWorkspace maintenanceWorkspace;
    void AddMaintenanceNavigation(Panel navigation,Panel printerWorkspace){
        var button=new Button{Name="MaintenanceNavigation",Text="Maintenance Windows"};button.SetBounds(14,396,162,44);navigation.Controls.Add(button);ImpAppearance.Apply(navigation);
        maintenanceWorkspace=new MaintenanceWorkspace{Visible=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
        maintenanceWorkspace.SetBounds(navigation.Right,0,ClientSize.Width-navigation.Right,ClientSize.Height);Controls.Add(maintenanceWorkspace);
        var previousSwitch=switchWorkspace;switchWorkspace=delegate(bool tools){maintenanceWorkspace.Hide();previousSwitch(tools);};
        var previousKnowledge=openKnowledge;openKnowledge=delegate{maintenanceWorkspace.Hide();previousKnowledge();};
        foreach(var nav in navigation.Controls.OfType<Button>().Where(b=>b.Name=="NetworkScanNavigation"||b.Name=="MigrationNavigation"))nav.Click+=delegate{maintenanceWorkspace.Hide();};
        button.Click+=delegate{
            printerWorkspace.Hide();toolsWorkspace.Hide();knowledgeWorkspace.Hide();migrationWorkspace.Hide();networkScanWorkspace.Hide();
            maintenanceWorkspace.Show();maintenanceWorkspace.BringToFront();navigation.BringToFront();ImpAppearance.Apply(navigation);ImpAppearance.Primary(button);
        };
        EventHandler theme=delegate{if(maintenanceWorkspace.Visible){ImpAppearance.Apply(navigation);ImpAppearance.Primary(button);}};
        ThemeSettings.Changed+=theme;FormClosed+=delegate{ThemeSettings.Changed-=theme;};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(maintenanceWorkspace.Busy){e.Cancel=true;button.PerformClick();MessageBox.Show(this,"Attendez la fin de l'opération de maintenance avant de fermer DeskRelay.","Maintenance Windows");}};
    }
}

