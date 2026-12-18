using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.ComponentModel;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Net.Sockets;
using System.Threading.Tasks;

public partial class MainForm : Form {
    readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    ComboBox sites = new ThemedComboBox();
    ListView printers = new ListView();
    TextBox log = new TextBox();
    Button install = new Button(), reload = new Button(), edit = new Button(), selectAll = new Button(), selectNone = new Button();
    readonly Button discoverPrinters=new Button{Name="DiscoverPrinters",Text="Découvrir les imprimantes"};
    Label status = new Label();
    TabControl tabs = new ThemedTabs();
    ListView networkList = new ListView();
    ListView webList = new ListView();
    Button checkStatus = new Button();
    Label networkSummary = new Label();
    int statusGeneration;
    Catalog catalog; bool running; string jobFolder;
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    public MainForm() {
        ThemeSettings.Initialize();
        Text = "DeskRelay"; ClientSize = new Size(1000, 680);
        MinimumSize = new Size(900, 620); StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10); BackColor = Color.FromArgb(246, 248, 251);
        var title = new Label { Text = "Installer les imprimantes d'un site", Font = new Font(Font.FontFamily, 18, FontStyle.Bold), AutoSize = true, Location = new Point(24, 22) };
        var subtitle = new Label { Text = "Choisissez un site, puis cochez les imprimantes à installer.", AutoSize = true, Location = new Point(26, 64) };
        sites.Location = new Point(26, 101); sites.Size = new Size(660, 30); sites.DropDownStyle = ComboBoxStyle.DropDownList; sites.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        edit.Text = "Modifier le TXT"; edit.SetBounds(700, 99, 150, 34); edit.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        reload.Text = "Actualiser"; reload.SetBounds(862, 99, 110, 34); reload.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        selectAll.Text = "Tout sélectionner"; selectAll.SetBounds(26, 143, 165, 30);
        selectNone.Text = "Tout décocher"; selectNone.SetBounds(202, 143, 150, 30);
        printers.SetBounds(26, 185, 946, 220); printers.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        printers.View = View.Details; printers.FullRowSelect = true; printers.GridLines = true; printers.CheckBoxes = true;
        printers.Columns.Add("Imprimante", 390); printers.Columns.Add("Adresse IP", 145); printers.Columns.Add("Pilote", 320); printers.Columns.Add("Port TCP", 85);
        printers.Columns.Add("Bac", 130); printers.Columns.Add("Format", 80); printers.Columns.Add("Partage", 300);
        printers.Columns.Add("S/N référencé", 160); printers.Columns.Add("Emplacement", 210); printers.Columns.Add("Modèle", 230);
        install.Text = "Installer la sélection"; install.SetBounds(26, 422, 270, 42);
        install.BackColor = Color.FromArgb(32, 91, 190); install.ForeColor = Color.White; install.FlatStyle = FlatStyle.Flat;
        status.SetBounds(310, 429, 662, 36); status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        log.SetBounds(26, 484, 946, 170); log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.BackColor = Color.White;
        Controls.AddRange(new Control[] {title, subtitle, sites, edit, reload, selectAll, selectNone, printers, install, status, log});
        title.Text = "DeskRelay";
        title.Font = new Font(Font.FontFamily, 17, FontStyle.Bold);
        var brand = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        brand.SetBounds(748, 12, 224, 78);
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using(var stream=typeof(MainForm).Assembly.GetManifestResourceStream("DeskRelay.ico"))
        using(var logo=new Icon(stream,128,128))brand.Image=logo.ToBitmap();
        Controls.Add(brand);
        var help = new Button { Text = "? Aide", Anchor = AnchorStyles.Top | AnchorStyles.Right };
        help.SetBounds(652, 56, 84, 32);
        help.Click += delegate { if(openHelp!=null)openHelp(); };
        Controls.Add(help);
        FormClosed += delegate { brand.Image.Dispose(); };
        subtitle.Text = "Installez les imprimantes ou consultez leur état réseau.";
        tabs.SetBounds(16, 143, 968, 521);
        tabs.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        var installationTab = new TabPage("Installation");
        var statusTab = new TabPage("Statut");
        tabs.TabPages.AddRange(new TabPage[] { installationTab, statusTab });
        installationTab.Size = statusTab.Size = tabs.DisplayRectangle.Size;
        discoverPrinters.Click+=delegate{OpenPrinterDiscovery();};
        foreach (Control control in new Control[] { selectAll, selectNone, discoverPrinters, printers, install, status, log }) {
            int x = control.Left - 16, y = control.Top - 143;
            installationTab.Controls.Add(control); control.Location = new Point(x, y);
        }
        checkStatus.Text = "Actualiser les statuts"; checkStatus.SetBounds(12, 12, 210, 34);
        networkSummary.SetBounds(235, 19, 680, 30);
        networkSummary.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        networkList.SetBounds(12, 60, 932, 365);
        networkList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        networkList.View = View.Details; networkList.FullRowSelect = true; networkList.GridLines = true;
        networkList.Columns.Add("Imprimante", 370); networkList.Columns.Add("Adresse IP", 150);
        networkList.Columns.Add("Port TCP", 90); networkList.Columns.Add("État", 300);
        var indicators = new ImageList(); indicators.ImageSize = new Size(16, 16); indicators.ColorDepth = ColorDepth.Depth32Bit;
        foreach (Color color in new Color[] { Color.Gray, Color.ForestGreen, Color.Firebrick }) {
            var dot = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(dot)) using (var brush = new SolidBrush(color)) {
                graphics.Clear(Color.Transparent); graphics.FillEllipse(brush, 2, 2, 12, 12);
            }
            indicators.Images.Add(dot);
        }
        networkList.SmallImageList = indicators;
        var explanation = new Label { Text = "Vert : port d'impression joignable. Rouge : injoignable (éteinte, réseau ou filtrage).", AutoSize = true, Location = new Point(12, 442), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        statusTab.Controls.AddRange(new Control[] { checkStatus, networkSummary, networkList, explanation });
        var webTab = new TabPage("Administration web");
        tabs.TabPages.Add(webTab);
        webTab.Size = tabs.DisplayRectangle.Size;
        var openWeb = new Button { Text = "Ouvrir l'interface HTTPS" };
        openWeb.SetBounds(12, 12, 230, 34);
        var webHint = new Label { Text = "Sélectionnez une imprimante ou double-cliquez sur sa ligne.", AutoSize = true, Location = new Point(255, 21) };
        webList.SetBounds(12, 60, 932, 365);
        webList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        webList.View = View.Details; webList.FullRowSelect = true; webList.GridLines = true; webList.MultiSelect = false;
        webList.Columns.Add("Imprimante", 370); webList.Columns.Add("Adresse IP", 150); webList.Columns.Add("Lien HTTPS", 380);
        var webNote = new Label { Text = "L'accès HTTPS dépend de la configuration de l'imprimante. Les identifiants sont ceux de son interface web.", AutoSize = true, Location = new Point(12, 442), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
        webTab.Controls.AddRange(new Control[] { openWeb, webHint, webList, webNote });
        openWeb.Enabled = false;
        webList.SelectedIndexChanged += delegate { openWeb.Enabled = webList.SelectedItems.Count == 1; };
        openWeb.Click += delegate { OpenPrinterWeb(); };
        webList.DoubleClick += delegate { OpenPrinterWeb(); };
        Controls.Add(tabs);
        BuildSettings();
        BuildSearch(installationTab, statusTab, webTab, webHint);
        BuildGroups();
        checkStatus.Click += delegate { RefreshNetworkStatus(); };
        tabs.SelectedIndexChanged += delegate { if (tabs.SelectedIndex == 1) RefreshNetworkStatus(); };
        sites.SelectedIndexChanged += delegate { ShowSite(); };
        reload.Click += delegate { LoadCatalog(); };
        edit.Text = "Gérer le site";
        edit.Click += delegate { if(openDatabaseSite!=null)openDatabaseSite(); };
        install.Click += delegate { InstallSite(); };
        selectAll.Click += delegate { foreach (ListViewItem item in printers.Items) item.Checked = CatalogReader.PrinterPendingReason((PrinterConfig)item.Tag) == null; };
        selectNone.Click += delegate { foreach (ListViewItem item in printers.Items) item.Checked = false; };
        printers.ItemCheck += delegate(object sender, ItemCheckEventArgs e) {
            var p = printers.Items[e.Index].Tag as PrinterConfig;
            if (p != null && e.NewValue == CheckState.Checked && CatalogReader.PrinterPendingReason(p) != null) e.NewValue = CheckState.Unchecked;
        };
        printers.ItemChecked += delegate { UpdateSelection(); };
        timer.Interval = 600; timer.Tick += delegate { ReadLog(); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) { if (running) { e.Cancel = true; MessageBox.Show("Attendez la fin de l'installation."); } };
        LoadCatalog();
        Modernize(title,subtitle,brand,help);
    }
    public static Catalog ReadCatalog(string path) {
        return CatalogReader.ReadCatalog(path);
    }
    void LoadCatalog() {
        string previousSite = sites.SelectedItem == null ? null : sites.SelectedItem.ToString();
        string previousGroup = groups.SelectedItem == null ? null : groups.SelectedItem.ToString();
        statusGeneration++; networkList.Items.Clear(); webList.Items.Clear(); networkSummary.Text = "";
        install.Enabled = false; sites.Items.Clear(); printers.Items.Clear(); catalog = null;
        try {
            catalog = UnifiedStore.Load(root).Catalog;
            BindGroups(previousGroup, previousSite);
            log.Text = "Utilisez les pilotes Windows ou vos fichiers INF.\r\nCochez les imprimantes souhaitées, puis cliquez sur Installer la sélection.\r\nLes lignes grises attendent l'identification du pilote.\r\nGérez les sites et imprimantes dans Base de données.";
            if(catalog.groups.Count==0)log.Text="Bienvenue dans DeskRelay. La base est vide.\r\nOuvrez Base de données > Groupes et sites pour créer un groupe / cabinet, puis un site et ses équipements.";
        } catch (Exception ex) { log.Text = "Configuration : " + ex.Message; status.Text = "Vérifiez DeskRelay-data.json puis actualisez."; }
    }
    void ShowSite() {
        printers.Items.Clear(); var s = sites.SelectedItem as SiteConfig;
        if (s == null) { UpdateSelection(); PopulateNetworkStatus();  if (!running) log.Text = "Ce groupe/cabinet ne contient aucun site. Ajoutez un site dans Base de données > Groupes et sites."; return; }
        if (!running) log.Text = "Sélectionnez les imprimantes à installer pour le site " + s.name + ".";
        foreach (var p in s.printers) {
            var item = new ListViewItem(new string[] {p.name, String.IsNullOrWhiteSpace(p.ip) ? "À renseigner" : p.ip, !String.IsNullOrEmpty(p.share) ? "Pilote du partage Windows" : String.IsNullOrWhiteSpace(p.driver) ? "À identifier" : p.driver, String.IsNullOrEmpty(p.share) ? p.port.ToString() : "SMB", String.IsNullOrEmpty(p.tray) ? "Automatique" : p.tray, p.paper, p.share, p.serial, p.location, p.model});
            item.Tag = p;
            if (CatalogReader.PrinterPendingReason(p) != null) item.ForeColor = Color.Gray;
            printers.Items.Add(item);
        }
        UpdateSelection();
        PopulateNetworkStatus();
        
        RefreshRows();
        if (tabs.SelectedIndex == 1) RefreshNetworkStatus();
    }
    void PopulateNetworkStatus() {
        statusGeneration++; networkList.Items.Clear(); webList.Items.Clear(); checkStatus.Enabled = true;
        var site = sites.SelectedItem as SiteConfig;
        if (site == null) return;
        foreach (var printer in site.printers) {
            var item = new ListViewItem(new string[] { printer.name, printer.ip, printer.port.ToString(), "Non vérifiée" }, 0);
            item.Tag = printer; networkList.Items.Add(item);
            string url = String.IsNullOrEmpty(printer.share) ? PrinterWebUrl(printer.ip) : null;
            var webItem = new ListViewItem(new string[] { printer.name, printer.ip, url ?? (String.IsNullOrEmpty(printer.share) ? "Adresse IP à renseigner" : "Partage Windows — pas d'interface HTTPS") });
            webItem.Tag = url;
            if (url == null) webItem.ForeColor = Color.Gray;
            webList.Items.Add(webItem);
        }
        networkSummary.Text = "Cliquez sur Actualiser les statuts.";
    }
    public static string PrinterWebUrl(string ip) {
        System.Net.IPAddress address;
        if (!System.Net.IPAddress.TryParse(ip, out address)) return null;
        return new UriBuilder("https", address.ToString()).Uri.AbsoluteUri;
    }
    void OpenPrinterWeb() {
        if (webList.SelectedItems.Count != 1) return;
        string url = webList.SelectedItems[0].Tag as string;
        if (url == null) { MessageBox.Show(this, "Renseignez l'adresse IP dans Base de données > Équipements, puis actualisez.", "Administration web"); return; }
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Ouverture de l'interface web", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    public static async Task<bool> ProbePrinter(string ip, int port, int timeoutMs) {
        System.Net.IPAddress address;
        if (!System.Net.IPAddress.TryParse(ip, out address)) return false;
        using (var client = new TcpClient(address.AddressFamily)) {
            try {
                Task connection = client.ConnectAsync(address, port);
                if (await Task.WhenAny(connection, Task.Delay(timeoutMs)).ConfigureAwait(false) != connection) {
                    client.Close();
                    try { await connection.ConfigureAwait(false); } catch { }
                    return false;
                }
                await connection.ConfigureAwait(false); return client.Connected;
            } catch { return false; }
        }
    }
    async void RefreshNetworkStatus() {
        if (!checkStatus.Enabled || networkList.Items.Count == 0) return;
        int generation = ++statusGeneration;
        checkStatus.Enabled = false; networkSummary.Text = "Vérification en cours…";
        var rows = networkList.Items.Cast<ListViewItem>().ToArray();
        foreach (var row in rows) { row.ImageIndex = 0; row.ForeColor = Color.Gray; row.SubItems[3].Text = "Vérification…"; }
        try {
            bool[] results = await Task.WhenAll(rows.Select(row => {
                var printer = (PrinterConfig)row.Tag;
                return ProbePrinter(printer.ip, String.IsNullOrEmpty(printer.share) ? printer.port : 445, 2000);
            }));
            if (IsDisposed || generation != statusGeneration) return;
            for (int i = 0; i < rows.Length; i++) {
                rows[i].ImageIndex = results[i] ? 1 : 2;
                rows[i].ForeColor = results[i] ? Color.ForestGreen : Color.Firebrick;
                bool shared = !String.IsNullOrEmpty(((PrinterConfig)rows[i].Tag).share);
                rows[i].SubItems[3].Text = results[i] ? (shared ? "PC hôte joignable (SMB)" : "Communicante") : "Injoignable";
            }
            int reachable = results.Count(value => value);
            networkSummary.Text = reachable + " communicante(s), " + (results.Length - reachable) + " injoignable(s) — " + DateTime.Now.ToString("HH:mm:ss");
        } catch (Exception ex) {
            if (!IsDisposed && generation == statusGeneration) networkSummary.Text = "Contrôle interrompu : " + ex.Message;
        } finally {
            if (!IsDisposed && generation == statusGeneration) checkStatus.Enabled = true;
        }
    }
    void UpdateSelection() {
        int ready = printers.Items.Cast<ListViewItem>().Count(i => CatalogReader.PrinterPendingReason((PrinterConfig)i.Tag) == null);
        int count = printers.CheckedItems.Count;
        install.Enabled = count > 0 && !running;
        status.Text = count + " sélectionnée(s) • " + ready + " prête(s) • " + (printers.Items.Count - ready) + " à compléter";
    }
    void ReadLog() {
        try { string path = Path.Combine(jobFolder, "installation.log"); if (File.Exists(path)) { log.Text = File.ReadAllText(path, Encoding.UTF8); log.SelectionStart = log.Text.Length; log.ScrollToCaret(); } } catch (IOException) { }
    }
    static string Quote(string value) { return "\"" + value + "\""; }
    void InstallSite() {
        var site = sites.SelectedItem as SiteConfig; if (site == null || printers.CheckedItems.Count == 0 || running) return;
        try{StartPrinterInstallation(CatalogReader.SelectPrinters(site,printers.CheckedItems.Cast<ListViewItem>().Select(i=>i.Index)));}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Impossible d’installer");}
    }
    void StartPrinterInstallation(SiteConfig requested,Action<bool> completed=null) {
        if(running||requested.printers.Count==0)return;
        try {
            WindowsMaintenance.RequireAdmin();
            var copy=CatalogReader.SelectPrinters(requested,Enumerable.Range(0,requested.printers.Count));
            foreach (var p in copy.printers) if (!String.IsNullOrWhiteSpace(p.inf) && !p.inf.StartsWith(DriverBundle.Prefix, StringComparison.OrdinalIgnoreCase)) {
                p.inf = Path.GetFullPath(Path.IsPathRooted(p.inf) ? p.inf : Path.Combine(root, p.inf));
                if (!File.Exists(p.inf)) throw new Exception("Fichier pilote introuvable : " + p.inf);
            }
            jobFolder = Path.Combine(Path.GetTempPath(), "InstallationImprimantes", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(jobFolder);
            string script = Path.Combine(jobFolder, "Install.ps1");
            using (var input = typeof(MainForm).Assembly.GetManifestResourceStream("Install.ps1"))
            using (var output = File.Create(script)) { input.CopyTo(output); }
            foreach (string resource in new [] { "Shared.ps1", "TraySettings.cs" }) {
                using (var input = typeof(MainForm).Assembly.GetManifestResourceStream(resource))
                using (var output = File.Create(Path.Combine(jobFolder, resource))) { input.CopyTo(output); }
            }
            running = true; install.Enabled = reload.Enabled = sites.Enabled = edit.Enabled = printers.Enabled = selectAll.Enabled = selectNone.Enabled = false;

            groups.Enabled = false;
            log.Text = "Préparation des pilotes intégrés.\r\n"; status.Text = "Préparation puis installation…"; timer.Start();
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e) {
                var local = new SiteConfig { name = copy.name, printers = copy.printers.Where(p => String.IsNullOrEmpty(p.share)).ToList() };
                var shared = new SiteConfig { name = copy.name, printers = copy.printers.Where(p => !String.IsNullOrEmpty(p.share)).ToList() };
                string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
                int ok = 0, failed = 0;
                if (shared.printers.Count > 0) {
                    string sharedJob = Path.Combine(jobFolder, "shared-job.json");
                    File.WriteAllText(sharedJob, json.Serialize(shared), new UTF8Encoding(false));
                    var connect = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -File " + Quote(Path.Combine(jobFolder, "Shared.ps1")) + " -JobPath " + Quote(sharedJob)) { UseShellExecute = false, CreateNoWindow = true };
                    using (var process = Process.Start(connect)) { process.WaitForExit(); }
                    string resultPath = Path.Combine(jobFolder, "shared-result.json");
                    if (File.Exists(resultPath)) { var result = json.Deserialize<Dictionary<string, int>>(File.ReadAllText(resultPath)); ok += result["ok"]; failed += result["failed"]; }
                    else { failed += shared.printers.Count; File.AppendAllText(Path.Combine(jobFolder, "installation.log"), "\r\nERREUR : connexion aux partages sans résultat. Vérifiez la stratégie PowerShell du poste.\r\n"); }
                }
                if (local.printers.Count > 0) {
                using (var input = typeof(MainForm).Assembly.GetManifestResourceStream("Drivers.zip")) {
                    DriverBundle.ExtractSelected(input, local.printers, Path.Combine(jobFolder, "pilotes"));
                }
                File.WriteAllText(Path.Combine(jobFolder, "job.json"), json.Serialize(local), new UTF8Encoding(false));
                var start = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " + Quote(script) + " -JobPath " + Quote(Path.Combine(jobFolder, "job.json")));
                start.UseShellExecute = false; start.CreateNoWindow = true;
                using (var process = Process.Start(start)) { process.WaitForExit(); }
                string resultPath = Path.Combine(jobFolder, "result.json");
                if (File.Exists(resultPath)) { var result = json.Deserialize<Dictionary<string, int>>(File.ReadAllText(resultPath)); ok += result["ok"]; failed += result["failed"]; }
                else failed += local.printers.Count;
                }
                File.WriteAllText(Path.Combine(jobFolder, "result.json"), json.Serialize(new { ok = ok, failed = failed }), new UTF8Encoding(false));
                e.Result = failed == 0 ? 0 : 1;
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e) {
                timer.Stop(); ReadLog(); running = false; reload.Enabled = sites.Enabled = edit.Enabled = printers.Enabled = selectAll.Enabled = selectNone.Enabled = true; UpdateSelection();

                groups.Enabled = true;
                if (e.Error != null) { status.Text = "Installation non lancée"; log.AppendText("\r\n" + e.Error.Message); }
                else if (!File.Exists(Path.Combine(jobFolder, "result.json"))) { status.Text = "Installation interrompue"; log.AppendText("\r\nWindows n'a pas renvoyé de résultat. Consultez le journal."); }
                else { status.Text = (int)e.Result == 0 ? "Installation terminée" : "Terminé avec des erreurs — consultez le journal"; }
                log.AppendText("\r\nJournal conservé : " + jobFolder);
                if(completed!=null)completed(e.Error==null&&!e.Cancelled&&e.Result is int&&(int)e.Result==0);
            };
            worker.RunWorkerAsync();
        } catch (Exception ex) { MessageBox.Show(ex.Message, "Impossible d'installer", MessageBoxButtons.OK, MessageBoxIcon.Error);if(completed!=null)completed(false); }
    }
    [STAThread] public static int Main(string[] args) {
        if(args.Length==2&&args[0]=="--network-scan-probe"){
            DiagnosticEngine.InitializePipes();
            try{var serializer=new JavaScriptSerializer{MaxJsonLength=1024*1024};NetworkScanEngine.Probe(args[1],row=>Console.WriteLine(serializer.Serialize(row)));return 0;}
            catch(Exception ex){Console.WriteLine(new JavaScriptSerializer().Serialize(new NetworkScanDevice{IP=args[1],State="Inventaire indisponible",Detail=ex.Message}));return 1;}
        }
        if (args.Length > 0 && args[0] == "--diagnostic") {
            DiagnosticEngine.InitializePipes();
            try { DiagnosticEngine.Run(new JavaScriptSerializer().Deserialize<DiagnosticRequest>(Console.In.ReadToEnd())); return 0; }
            catch (Exception ex) { Console.WriteLine("Contrôle interrompu : " + ex.Message); return 1; }
        }
        if (args.Length > 0 && args[0] == "--validate") {
            try { if(args.Length>1)ReadCatalog(args[1]);else UnifiedStore.Load(AppDomain.CurrentDomain.BaseDirectory); return 0; } catch { return 1; }
        }
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MainForm()); return 0;
    }
}





