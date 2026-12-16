using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Management;
using System.Globalization;

public static class NetworkTools {
    static void Observe(Task task){task.ContinueWith(t=>{var error=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);}
    public static string Target(string input) {
        string value=(input??"").Trim();IPAddress ip;
        if(IPAddress.TryParse(value,out ip))return ip.ToString();
        if(value.Length==0||value.Length>253||value.Split('.').Any(label=>label.Length==0||label.Length>63||label[0]=='-'||label[label.Length-1]=='-'||label.Any(c=>!(c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'||c=='-'||c=='_'))))
            throw new ArgumentException("Saisissez une adresse IP ou un nom de poste, sans URL ni numéro de port.");
        return value;
    }
    public static async Task<string> DnsReport(string target,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        try {
            var lookup=Dns.GetHostEntryAsync(target);
            Observe(lookup);
            if(await Task.WhenAny(lookup,Task.Delay(3000,token))!=lookup){token.ThrowIfCancellationRequested();return "DNS : délai dépassé (3 s).";}
            var entry=await lookup;
            return "DNS : "+entry.HostName+"\r\n"+String.Join("\r\n",entry.AddressList.Select(ip=>"  "+ip));
        }catch(SocketException ex){return "DNS : aucune résolution disponible ("+ex.SocketErrorCode+").";}
    }
    public static async Task<IPAddress> Resolve(string target,CancellationToken token) {
        IPAddress ip;if(IPAddress.TryParse(target,out ip))return ip;
        var lookup=Dns.GetHostAddressesAsync(target);
        Observe(lookup);
        if(await Task.WhenAny(lookup,Task.Delay(3000,token))!=lookup){token.ThrowIfCancellationRequested();throw new TimeoutException("La résolution DNS dépasse 3 secondes.");}
        token.ThrowIfCancellationRequested();
        var ips=await lookup;
        if(ips.Length==0)throw new Exception("Aucune adresse IP trouvée.");
        return ips.FirstOrDefault(a=>a.AddressFamily==AddressFamily.InterNetwork)??ips[0];
    }
    public static async Task<string> PingReport(IPAddress address,CancellationToken token) {
        int success=0;long total=0;var text=new StringBuilder();
        using(var ping=new Ping())for(int i=0;i<4;i++) {
            token.ThrowIfCancellationRequested();
            try {var reply=await ping.SendPingAsync(address,1000);if(reply.Status==IPStatus.Success){success++;total+=reply.RoundtripTime;text.AppendLine("  Réponse de "+reply.Address+" : "+reply.RoundtripTime+" ms");}else text.AppendLine("  "+reply.Status);}
            catch(PingException ex){text.AppendLine("  ICMP indisponible : "+ex.GetBaseException().Message);}
        }
        return "PING : "+success+"/4 réponses • pertes "+((4-success)*25)+" %"+(success>0?" • moyenne "+(total/success)+" ms":"")+"\r\n"+text+"Une absence de réponse ICMP peut aussi provenir d'un filtrage réseau.\r\n";
    }
    public static async Task<string> TcpReport(IPAddress address,int port,CancellationToken token) {
        if(port<1||port>65535)throw new ArgumentOutOfRangeException("port");
        token.ThrowIfCancellationRequested();
        using(var client=new TcpClient(address.AddressFamily)) {
            try {
                var connect=client.ConnectAsync(address,port);
                Observe(connect);
                if(await Task.WhenAny(connect,Task.Delay(2000,token))!=connect){token.ThrowIfCancellationRequested();return "TCP "+port+" : délai dépassé (2 s), aucune connexion établie.";}
                await connect;return "TCP "+port+" : connexion réussie.";
            }catch(SocketException ex){return "TCP "+port+" : "+(ex.SocketErrorCode==SocketError.ConnectionRefused?"connexion refusée.":ex.SocketErrorCode.ToString()+".");}
        }
    }
    public static async Task<string> TraceReport(IPAddress address,CancellationToken token) {
        var text=new StringBuilder("TRACEROUTE vers "+address+" — maximum 15 sauts\r\n");bool reached=false;
        using(var ping=new Ping())for(int ttl=1;ttl<=15;ttl++) {
            token.ThrowIfCancellationRequested();
            try {
                var reply=await ping.SendPingAsync(address,700,new byte[32],new PingOptions(ttl,false));
                text.AppendLine(ttl+"  "+(reply.Address==null?"*":reply.Address.ToString())+"  "+reply.Status+(reply.Status==IPStatus.Success||reply.Status==IPStatus.TtlExpired?"  "+reply.RoundtripTime+" ms":""));
                if(reply.Status==IPStatus.Success){reached=true;break;}
            }catch(PingException ex){text.AppendLine("ICMP indisponible : "+ex.GetBaseException().Message);break;}
        }
        text.AppendLine(reached?"Destination atteinte.":"Destination non atteinte dans la limite des 15 sauts. Les routeurs peuvent filtrer les réponses ICMP.");return text.ToString();
    }
    static string HardwareValue(ManagementBaseObject row,string field) {
        try { string value=Convert.ToString(row[field],CultureInfo.InvariantCulture).Trim();return value.Length==0?"Non renseigné":value; }catch(ManagementException){return "Non renseigné";}
    }
    static ulong HardwareNumber(ManagementBaseObject row,string field) {
        ulong value;return UInt64.TryParse(HardwareValue(row,field),out value)?value:0;
    }
    static string Capacity(ulong bytes) {return bytes==0?"Non renseignée":(bytes/1073741824.0).ToString("0.##",CultureInfo.GetCultureInfo("fr-FR"))+" Gio";}
    static string MemoryType(ManagementBaseObject row) {
        ulong code=HardwareNumber(row,"SMBIOSMemoryType");if(code==0)code=HardwareNumber(row,"MemoryType");
        switch(code){case 20:return "DDR";case 21:return "DDR2";case 24:return "DDR3";case 26:return "DDR4";case 27:return "LPDDR";case 28:return "LPDDR2";case 29:return "LPDDR3";case 30:return "LPDDR4";case 34:return "DDR5";case 35:return "LPDDR5";default:return "Type non renseigné";}
    }
    static void HardwareSection(StringBuilder text,string title,string scope,string query,Func<ManagementBaseObject,string> format,CancellationToken token) {
        text.AppendLine("\r\n"+title);token.ThrowIfCancellationRequested();
        try {
            var options=new EnumerationOptions { ReturnImmediately=false,Timeout=TimeSpan.FromSeconds(3) };
            using(var search=new ManagementObjectSearcher(new ManagementScope(scope),new ObjectQuery(query),options))
            using(var rows=search.Get()) {
                bool found=false;foreach(ManagementObject row in rows)using(row){token.ThrowIfCancellationRequested();text.AppendLine(format(row));found=true;}
                if(!found)text.AppendLine("Information non fournie par ce poste.");
            }
        }catch(OperationCanceledException){throw;}
        catch(Exception ex){if(!(ex is ManagementException||ex is UnauthorizedAccessException||ex is System.Runtime.InteropServices.COMException||ex is TimeoutException))throw;text.AppendLine("Information indisponible : "+ex.Message);}
    }
    public static string LocalReport(){return LocalReport(CancellationToken.None);}
    public static string LocalReport(CancellationToken token) {
        var text=new StringBuilder("MON POSTE\r\nNom : "+Dns.GetHostName()+"\r\nUtilisateur : "+Environment.UserDomainName+"\\"+Environment.UserName+"\r\n");
        const string scope=@"root\cimv2";
        HardwareSection(text,"IDENTIFICATION DU PC",scope,"SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem",row=>"Fabricant : "+HardwareValue(row,"Manufacturer")+"\r\nModèle : "+HardwareValue(row,"Model")+"\r\nRAM installée : "+Capacity(HardwareNumber(row,"TotalPhysicalMemory")),token);
        HardwareSection(text,"NUMÉRO DE SÉRIE / BIOS",scope,"SELECT SerialNumber, SMBIOSBIOSVersion FROM Win32_BIOS",row=>"S/N : "+HardwareValue(row,"SerialNumber")+"\r\nBIOS : "+HardwareValue(row,"SMBIOSBIOSVersion"),token);
        HardwareSection(text,"WINDOWS",scope,"SELECT Caption, Version, BuildNumber, OSArchitecture, FreePhysicalMemory FROM Win32_OperatingSystem",row=>HardwareValue(row,"Caption")+" — "+HardwareValue(row,"OSArchitecture")+"\r\nVersion : "+HardwareValue(row,"Version")+" • build "+HardwareValue(row,"BuildNumber")+"\r\nRAM disponible au moment du relevé : "+Capacity(HardwareNumber(row,"FreePhysicalMemory")*1024),token);
        HardwareSection(text,"PROCESSEUR(S)",scope,"SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor",row=>HardwareValue(row,"Name")+"\r\nFabricant : "+HardwareValue(row,"Manufacturer")+"\r\nCœurs : "+HardwareValue(row,"NumberOfCores")+" • processeurs logiques : "+HardwareValue(row,"NumberOfLogicalProcessors")+"\r\nFréquence maximale déclarée : "+HardwareValue(row,"MaxClockSpeed")+" MHz",token);
        HardwareSection(text,"RAM — DÉTAIL DES MODULES",scope,"SELECT DeviceLocator, BankLabel, Capacity, Manufacturer, PartNumber, SerialNumber, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, MemoryType FROM Win32_PhysicalMemory",row=>{
            ulong speed=HardwareNumber(row,"ConfiguredClockSpeed");if(speed==0)speed=HardwareNumber(row,"Speed");
            return "Emplacement : "+HardwareValue(row,"DeviceLocator")+" / "+HardwareValue(row,"BankLabel")+"\r\n"+Capacity(HardwareNumber(row,"Capacity"))+" • "+MemoryType(row)+" • vitesse déclarée : "+(speed==0?"Non renseignée":speed.ToString(CultureInfo.InvariantCulture))+"\r\nFabricant : "+HardwareValue(row,"Manufacturer")+" • référence : "+HardwareValue(row,"PartNumber")+"\r\nS/N du module : "+HardwareValue(row,"SerialNumber");},token);
        HardwareSection(text,"DISQUES PHYSIQUES",scope,"SELECT Model, SerialNumber, Size, InterfaceType FROM Win32_DiskDrive",row=>HardwareValue(row,"Model")+"\r\nCapacité : "+Capacity(HardwareNumber(row,"Size"))+" • interface déclarée : "+HardwareValue(row,"InterfaceType")+"\r\nS/N : "+HardwareValue(row,"SerialNumber"),token);
        HardwareSection(text,"TYPE DE STOCKAGE",@"root\Microsoft\Windows\Storage","SELECT FriendlyName, MediaType, BusType FROM MSFT_PhysicalDisk",row=>{
            ulong media=HardwareNumber(row,"MediaType"),bus=HardwareNumber(row,"BusType");
            string type=media==4?"SSD":media==3?"HDD":media==5?"SCM":"Type non renseigné";
            string link=bus==17?"NVMe":bus==11?"SATA":bus==7?"USB":bus==8?"RAID":bus==10?"SAS":"Autre / non renseigné";
            return HardwareValue(row,"FriendlyName")+" • "+type+" • bus : "+link;},token);
        HardwareSection(text,"VOLUMES LOCAUX",scope,"SELECT DeviceID, Size, FreeSpace, FileSystem FROM Win32_LogicalDisk WHERE DriveType=3",row=>HardwareValue(row,"DeviceID")+" • "+HardwareValue(row,"FileSystem")+" • capacité : "+Capacity(HardwareNumber(row,"Size"))+" • libre : "+Capacity(HardwareNumber(row,"FreeSpace")),token);
        text.AppendLine("\r\nRÉSEAU");token.ThrowIfCancellationRequested();
        foreach(var card in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)) {
            var p=card.GetIPProperties();string mac=String.Join(":",card.GetPhysicalAddress().GetAddressBytes().Select(b=>b.ToString("X2")));
            text.AppendLine("\r\n"+card.Name+" — "+card.Description+"\r\nMAC : "+mac);
            foreach(var ip in p.UnicastAddresses)text.AppendLine("IP : "+ip.Address);
            text.AppendLine("Passerelle : "+String.Join(", ",p.GatewayAddresses.Select(g=>g.Address.ToString())));
            text.AppendLine("DNS : "+String.Join(", ",p.DnsAddresses.Select(d=>d.ToString())));
        }
        return text.ToString();
    }
}

public partial class MainForm {
    MatrixRain toolsRain,navigationRain;Panel toolsWorkspace,navigationSurface;TextBox toolTarget;NumericUpDown toolPort;RichTextBox toolResults;
    void PaintMatrixBackground(Control surface,MatrixRain rain,Graphics graphics) {
        if(ThemeSettings.Current!="Matrix")return;
        var state=graphics.Save();
        try{foreach(Control child in surface.Controls)if(child.Visible&&!(child is Label)&&!(child is PictureBox))graphics.ExcludeClip(child.Bounds);rain.Paint(graphics,surface.ClientSize);}
        finally{graphics.Restore(state);}
    }
    void RefreshMatrixBackground(Control surface) {
        surface.Invalidate();foreach(var label in surface.Controls.OfType<Label>())label.Invalidate();foreach(var picture in surface.Controls.OfType<PictureBox>())picture.Invalidate();
    }
    readonly Dictionary<Control,List<Control>> matrixWorkspaces=new Dictionary<Control,List<Control>>();
    readonly MatrixRain workspaceRain=new MatrixRain();
    Bitmap workspaceRainFrame;
    void RegisterMatrixWorkspace(Control workspace){
        var surfaces=MatrixSurfaces(workspace).ToList();
        matrixWorkspaces.Add(workspace,surfaces);
        foreach(var surface in surfaces)surface.Paint+=delegate(object sender,PaintEventArgs e){
            if(ThemeSettings.Current!="Matrix")return;
            var state=e.Graphics.Save();
            try{
                // Each layout surface draws its part of the same animation frame.
                using(var background=MatrixBackgroundRegion(surface))e.Graphics.SetClip(background,System.Drawing.Drawing2D.CombineMode.Intersect);
                if(workspaceRainFrame!=null&&workspaceRainFrame.Size==workspace.ClientSize){
                    Point origin=workspace.PointToClient(surface.PointToScreen(Point.Empty));
                    e.Graphics.DrawImageUnscaled(workspaceRainFrame,-origin.X,-origin.Y);
                }else using(var background=new SolidBrush(ImpAppearance.Background))e.Graphics.FillRectangle(background,surface.ClientRectangle);
            }finally{e.Graphics.Restore(state);}
        };
    }
    static IEnumerable<Control> MatrixSurfaces(Control surface){
        if(surface is Panel)yield return surface;
        else if(!(surface is TabControl))yield break;
        foreach(Control child in surface.Controls)foreach(var nested in MatrixSurfaces(child))yield return nested;
    }
    static Region MatrixBackgroundRegion(Control surface){
        var region=new Region(surface.ClientRectangle);
        foreach(Control child in surface.Controls){
            if(!child.Visible)continue;
            var bounds=child.Bounds;
            if(ImpAppearance.HasStrongOutline(child))bounds.Inflate(3,3);
            region.Exclude(bounds);
        }
        return region;
    }
    bool AnimateMatrixWorkspace(){
        foreach(var entry in matrixWorkspaces){
            var size=entry.Key.ClientSize;
            if(!entry.Key.Visible||size.Width<=0||size.Height<=0)continue;
            if(workspaceRainFrame==null||workspaceRainFrame.Size!=size){
                if(workspaceRainFrame!=null)workspaceRainFrame.Dispose();
                workspaceRainFrame=new Bitmap(size.Width,size.Height);
            }
            workspaceRain.Advance(size);
            using(var graphics=Graphics.FromImage(workspaceRainFrame)){
                graphics.Clear(ImpAppearance.Background);
                workspaceRain.Paint(graphics,size);
            }
            foreach(var surface in entry.Value)if(surface.Visible){
                using(var background=MatrixBackgroundRegion(surface))surface.Invalidate(background,false);
            }
            return true;
        }
        return false;
    }
    CancellationTokenSource toolCancellation;bool toolBusy;Action<bool> switchWorkspace;
    void BuildNetworkWorkspace(Panel printerWorkspace,Button help,PictureBox brand) {
        var navigation=new ThemedWorkspace{Name="Navigation"};navigationSurface=navigation;navigationRain=new MatrixRain();navigation.Paint+=delegate(object sender,PaintEventArgs e){PaintMatrixBackground(navigation,navigationRain,e.Graphics);};FormClosed+=delegate{navigationRain.Dispose();};navigation.SetBounds(0,0,190,ClientSize.Height);navigation.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left;
        brand.Anchor=AnchorStyles.Top|AnchorStyles.Left;brand.SetBounds(14,18,162,78);brand.AccessibleName="Logo DeskRelay";
        var print=new Button{Text="Imprimantes"};print.SetBounds(14,116,162,44);
        var network=new Button{Text="Outils réseau"};network.SetBounds(14,172,162,44);
        var settings=new Button{Text="Paramètres"};settings.SetBounds(14,navigation.ClientSize.Height-106,162,40);settings.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;settings.Click+=delegate{OpenSettings();};
        var assistance=new Button{Text="? Aide"};assistance.SetBounds(14,navigation.ClientSize.Height-54,162,40);assistance.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;assistance.Click+=delegate{if(openHelp!=null)openHelp();};
        navigation.Controls.AddRange(new Control[]{brand,print,network,settings,assistance});Controls.Add(navigation);
        toolsWorkspace=new ThemedWorkspace{Name="NetworkWorkspace",Visible=false};toolsWorkspace.SetBounds(190,0,ClientSize.Width-190,ClientSize.Height);toolsWorkspace.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;Controls.Add(toolsWorkspace);
        toolsRain=new MatrixRain();toolsWorkspace.Paint+=delegate(object sender,PaintEventArgs e){PaintMatrixBackground(toolsWorkspace,toolsRain,e.Graphics);};foreach(TabPage page in tabs.TabPages){var surface=page;surface.Paint+=delegate(object sender,PaintEventArgs e){PaintMatrixBackground(surface,toolsRain,e.Graphics);};}FormClosed+=delegate{toolsRain.Dispose();};
        var title=new Label{Text="Outils réseau",Font=new Font("Segoe UI",22,FontStyle.Bold),AutoSize=true,Location=new Point(26,28)};
        var subtitle=new Label{Text="Une cible, vos vérifications et un compte rendu prêt à copier dans le ticket.",AutoSize=true,Location=new Point(28,78)};
        var targetLabel=new Label{Text="ADRESSE IP OU NOM DU POSTE",AutoSize=true,Location=new Point(28,128)};
        toolTarget=new TextBox{Name="NetworkTarget"};toolTarget.SetBounds(28,156,590,30);toolTarget.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
        var portLabel=new Label{Text="PORT TCP",AutoSize=true,Anchor=AnchorStyles.Top|AnchorStyles.Right};portLabel.SetBounds(650,128,100,25);
        toolPort=new NumericUpDown{Name="NetworkPort",Minimum=1,Maximum=65535,Value=9100,Anchor=AnchorStyles.Top|AnchorStyles.Right};toolPort.SetBounds(650,156,100,30);
        var preset=new ThemedComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Top|AnchorStyles.Right};preset.SetBounds(770,156,340,30);preset.Items.AddRange(new object[]{"Port personnalisé","Impression RAW — 9100","HTTPS — 443","HTTP — 80","Partage SMB — 445","Bureau à distance — 3389","Telnet — 23","LPD — 515","IPP — 631","Modalités — 104"});preset.SelectedIndex=1;
        preset.SelectedIndexChanged+=delegate{int[] ports={0,9100,443,80,445,3389,23,515,631,104};if(preset.SelectedIndex>0)toolPort.Value=ports[preset.SelectedIndex];};
        var quick=new Button{Text="Vérification rapide"};quick.SetBounds(28,212,245,44);
        var chooseEquipment=new Button{Text="Choisir un équipement",Name="ChooseEquipment"};chooseEquipment.SetBounds(285,212,245,44);chooseEquipment.Click+=delegate{OpenEquipmentPicker();};toolsWorkspace.Controls.Add(chooseEquipment);
        var ping=new Button{Text="Ping"};ping.SetBounds(28,280,165,38);
        var tcp=new Button{Text="Tester un port"};tcp.SetBounds(205,280,175,38);
        var dns=new Button{Text="DNS"};dns.SetBounds(392,280,145,38);
        var trace=new Button{Text="Traceroute"};trace.SetBounds(549,280,165,38);
        var local=new Button{Text="Mon poste"};local.SetBounds(726,280,165,38);
        var cancel=new Button{Text="Arrêter",Enabled=false};cancel.SetBounds(903,280,150,38);cancel.Click+=delegate{if(toolCancellation!=null)toolCancellation.Cancel();};
        var hint=new Label{Text="Vérification rapide : DNS, 4 pings et le port TCP choisi. Un port accessible ne garantit pas le fonctionnement complet du service.",AutoSize=false,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};hint.SetBounds(28,336,1080,44);
        var progress=new Label{Text="Prêt. Saisissez une cible ou choisissez « Mon poste ».",AutoSize=true,Location=new Point(28,392)};
        toolResults=new RichTextBox{Name="NetworkResults",BorderStyle=BorderStyle.FixedSingle,ReadOnly=true,WordWrap=false,DetectUrls=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};toolResults.SetBounds(28,430,1080,350);ImpAppearance.Report(toolResults);
        var copy=new Button{Text="Copier pour le ticket",Anchor=AnchorStyles.Bottom|AnchorStyles.Left};copy.SetBounds(28,806,235,40);copy.Click+=delegate{if(toolResults.TextLength==0)return;try{Clipboard.SetText(toolResults.Text);}catch(Exception ex){MessageBox.Show(this,"Copie impossible : "+ex.Message);}};
        var clear=new Button{Text="Effacer",Anchor=AnchorStyles.Bottom|AnchorStyles.Left};clear.SetBounds(275,806,145,40);clear.Click+=delegate{toolResults.Clear();};
        toolsWorkspace.Controls.AddRange(new Control[]{title,subtitle,targetLabel,toolTarget,portLabel,toolPort,preset,quick,ping,tcp,dns,trace,local,cancel,hint,progress,toolResults,copy,clear});
        var tips=new ToolTip{InitialDelay=400,ReshowDelay=100,AutoPopDelay=12000,ShowAlways=true};
        Action<Control,string> explain=delegate(Control control,string text){tips.SetToolTip(control,text);control.AccessibleDescription=text;};
        explain(quick,"Enchaîne la résolution DNS, 4 pings et le test du port TCP choisi.\nPermet une première vérification de la connexion à l'équipement.");
        explain(ping,"Envoie 4 requêtes à l'équipement et mesure le temps de réponse et les pertes.\nUne absence de réponse peut venir d'un filtrage ICMP, même si l'équipement est allumé.");
        explain(tcp,"Tente d'ouvrir une connexion sur le port TCP choisi.\nExemples : 9100 pour l'impression, 443 pour HTTPS ou 104 pour une modalité.\nUn port accessible ne garantit pas que le service fonctionne correctement.");
        explain(dns,"Recherche les adresses IP associées au nom de poste saisi.\nAvec une adresse IP, tente de retrouver son nom via le DNS inverse.");
        explain(trace,"Affiche les étapes du trajet réseau vers la cible, dans la limite de 15 sauts.\nDes étapes peuvent rester sans réponse si les routeurs filtrent les requêtes.");
        explain(local,"Affiche les informations de ce PC : Windows, modèle, numéro de série,\nprocesseur, RAM, disques et réseau, selon les informations disponibles.\nCette action n'interroge pas la cible saisie.");
        explain(chooseEquipment,"Sélectionne une imprimante ou une fiche PACS / Modalité par groupe et site.\nReprend son adresse et son port pour préparer les tests, sans les lancer.");
        explain(cancel,"Demande l'arrêt de la vérification en cours.\nLa requête déjà lancée peut prendre quelques instants pour se terminer.");
        explain(copy,"Copie les résultats affichés pour les coller dans un ticket ou un compte rendu.");
        explain(clear,"Efface les résultats affichés, sans modifier les équipements ni la base de données.");
        explain(toolTarget,"Saisissez une adresse IP ou un nom de poste.\nLa touche Entrée lance la vérification rapide.");
        explain(toolPort,"Port TCP utilisé par Tester un port et Vérification rapide (de 1 à 65535).");
        explain(preset,"Choisissez un service pour renseigner son port habituel.\nLe port peut aussi être adapté manuellement à la configuration de l'équipement.");
        FormClosed+=delegate{tips.Dispose();};
        Button[] actions={quick,ping,tcp,dns,trace,local};
        Func<string,Task> run=async delegate(string mode) {
            if(toolBusy)return;string target="";int port=(int)toolPort.Value;
            try{if(mode!="local")target=NetworkTools.Target(toolTarget.Text);}catch(Exception ex){MessageBox.Show(this,ex.Message,"Cible réseau");toolTarget.Focus();return;}
            toolBusy=true;toolCancellation=new CancellationTokenSource();var token=toolCancellation.Token;
            foreach(var b in actions)b.Enabled=false;clear.Enabled=false;toolTarget.Enabled=false;toolPort.Enabled=false;preset.Enabled=false;cancel.Enabled=true;progress.Text="Vérification en cours…";
            toolResults.AppendText("\r\n=== "+DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss")+" • "+(mode=="local"?"Mon poste":target)+" ===\r\n");
            try {
                if(mode=="local")toolResults.AppendText(await Task.Run(()=>NetworkTools.LocalReport(token))+"\r\n");
                else {
                    if(mode=="dns"||mode=="quick")toolResults.AppendText(await NetworkTools.DnsReport(target,token)+"\r\n");
                    if(mode!="dns") {
                        var address=await NetworkTools.Resolve(target,token);toolResults.AppendText("Adresse testée : "+address+"\r\n");
                        if(mode=="ping"||mode=="quick")toolResults.AppendText(await NetworkTools.PingReport(address,token)+"\r\n");
                        if(mode=="tcp"||mode=="quick")toolResults.AppendText(await NetworkTools.TcpReport(address,port,token)+"\r\n");
                        if(mode=="trace")toolResults.AppendText(await NetworkTools.TraceReport(address,token)+"\r\n");
                    }
                }
                token.ThrowIfCancellationRequested();progress.Text="Vérification terminée.";
            }catch(OperationCanceledException){toolResults.AppendText("Vérification interrompue.\r\n");progress.Text="Arrêté.";}
            catch(Exception ex){toolResults.AppendText("Vérification impossible : "+ex.Message+"\r\n");progress.Text="Vérification terminée avec une erreur.";}
            finally{foreach(var b in actions)b.Enabled=true;clear.Enabled=true;toolTarget.Enabled=true;toolPort.Enabled=true;preset.Enabled=true;cancel.Enabled=false;toolCancellation.Dispose();toolCancellation=null;toolResults.SelectionStart=toolResults.TextLength;toolResults.ScrollToCaret();toolBusy=false;}
        };
        quick.Click+=async delegate{await run("quick");};ping.Click+=async delegate{await run("ping");};tcp.Click+=async delegate{await run("tcp");};dns.Click+=async delegate{await run("dns");};trace.Click+=async delegate{await run("trace");};local.Click+=async delegate{await run("local");};
        toolTarget.KeyDown+=async delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;await run("quick");}};
        switchWorkspace=delegate(bool tools){printerWorkspace.Visible=!tools;toolsWorkspace.Visible=tools;if(tools)toolsWorkspace.BringToFront();navigation.BringToFront();ImpAppearance.Apply(navigation);ImpAppearance.Primary(tools?network:print);if(tools)toolTarget.Focus();};
        print.Click+=delegate{switchWorkspace(false);};network.Click+=delegate{switchWorkspace(true);};
        foreach(var list in new[]{printers,networkList,webList}) {
            var menu=new ContextMenuStrip();var item=menu.Items.Add("Tester dans Outils réseau");
            menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){item.Enabled=list.SelectedItems.Count==1&&!toolBusy;};
            item.Click+=delegate{var selected=list.SelectedItems.Count==1?list.SelectedItems[0].Tag as PrinterConfig:null;if(selected==null)return;toolTarget.Text=!String.IsNullOrWhiteSpace(selected.share)?selected.share.TrimStart('\\').Split('\\')[0]:selected.ip;toolPort.Value=String.IsNullOrWhiteSpace(selected.share)?selected.port:445;preset.SelectedIndex=0;switchWorkspace(true);};
            list.ContextMenuStrip=menu;list.Disposed+=delegate{menu.Dispose();};
        }
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(toolBusy){e.Cancel=true;if(toolCancellation!=null)toolCancellation.Cancel();MessageBox.Show(this,"Arrêt du test en cours. Vous pourrez fermer la fenêtre dans quelques instants.");}};
        EventHandler restyle=delegate{ImpAppearance.Apply(toolsWorkspace);ImpAppearance.StrongWorkspace(toolsWorkspace);ImpAppearance.Apply(navigation);title.ForeColor=ImpAppearance.Ink;ImpAppearance.Primary(quick);ImpAppearance.Primary(toolsWorkspace.Visible?network:print);};
        ThemeSettings.Changed+=restyle;FormClosed+=delegate{ThemeSettings.Changed-=restyle;};
        BuildKnowledgeWorkspace(navigation,printerWorkspace,print,network);
        BuildMigrationWorkspace(navigation,printerWorkspace,print,network);
        BuildNetworkScanWorkspace(navigation,printerWorkspace);
        AddMaintenanceNavigation(navigation,printerWorkspace);
        BuildApplicationSettings(navigation,printerWorkspace);
        BuildAgentWorkspace(navigation,printerWorkspace);
        BuildHelpWorkspace(navigation,printerWorkspace,assistance);
        BuildAuditWorkspace(navigation,printerWorkspace);
        foreach(Control workspace in new Control[]{maintenanceWorkspace,glpiWorkspace,auditWorkspace,knowledgeWorkspace,applicationSettingsWorkspace,helpWorkspace})
            RegisterMatrixWorkspace(workspace);
        Disposed+=delegate{workspaceRain.Dispose();if(workspaceRainFrame!=null)workspaceRainFrame.Dispose();};
        switchWorkspace(false);
        restyle(null,EventArgs.Empty);
        // Keyboard navigation follows the visual order of the sidebar.
        int tabIndex=0;foreach(var button in navigation.Controls.OfType<Button>().OrderBy(b=>b.Top))button.TabIndex=tabIndex++;
    }
}






