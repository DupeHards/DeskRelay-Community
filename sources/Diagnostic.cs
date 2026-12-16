using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Diagnostics;
using System.Management;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;

public class DiagnosticRequest { public PrinterConfig Printer; public string Community; }
public class SnmpValue { public string Oid; public byte Tag; public byte[] Bytes; public long Number { get { if(Bytes.Length==0||Bytes.Length>8)throw new Exception("Valeur numérique SNMP invalide."); long n=Tag==2&&(Bytes[0]&128)!=0?-1:0; foreach(byte b in Bytes)n=(n<<8)|b; return n; } } public string Text { get { return Encoding.UTF8.GetString(Bytes).Trim('\0',' ','\r','\n'); } } }
// SNMP v2c : uniquement GET et GET-NEXT ; aucune écriture de configuration.
public sealed class PrinterSnmp : IDisposable {
    readonly UdpClient client; readonly byte[] community; readonly Stopwatch clock=Stopwatch.StartNew(); int id;
    public PrinterSnmp(string ip,string value) { community=Encoding.UTF8.GetBytes(value); if(community.Length>255)throw new Exception("Communauté SNMP trop longue."); client=new UdpClient(); client.Connect(IPAddress.Parse(ip),161); client.Client.ReceiveTimeout=650; }
    public void Dispose() { client.Close(); }
    static byte[] Join(params byte[][] chunks) { return chunks.SelectMany(x=>x).ToArray(); }
    static byte[] T(byte tag,byte[] value) { var length=new List<byte>(); int n=value.Length; if(n<128)length.Add((byte)n); else { var parts=new List<byte>(); while(n>0){parts.Insert(0,(byte)n);n>>=8;} length.Add((byte)(128|parts.Count));length.AddRange(parts); } return Join(new[]{tag},length.ToArray(),value); }
    static byte[] Int(int n) { return T(2,new[]{(byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n}); }
    static void Arc(List<byte> bytes,uint n) { var values=new List<byte>{(byte)(n&127)}; while((n>>=7)>0)values.Insert(0,(byte)((n&127)|128)); bytes.AddRange(values); }
    static byte[] Oid(string oid) { var a=oid.Trim('.').Split('.').Select(UInt32.Parse).ToArray(); if(a.Length<2||a[0]>2||(a[0]<2&&a[1]>39))throw new Exception("OID invalide."); var result=new List<byte>(); Arc(result,a[0]*40+a[1]); for(int i=2;i<a.Length;i++)Arc(result,a[i]); return T(6,result.ToArray()); }
    class Reader {
        public byte[] Data; public int Position;
        public Reader(byte[] data) { Data=data; }
        public SnmpValue Read() {
            if(Position+2>Data.Length)throw new Exception("Réponse SNMP tronquée."); byte tag=Data[Position++]; int n=Data[Position++];
            if(n>=128) { int size=n&127; if(size==0||size>4||Position+size>Data.Length)throw new Exception("Longueur SNMP invalide."); n=0; for(int i=0;i<size;i++)n=checked((n<<8)|Data[Position++]); }
            if(n<0||n>Data.Length-Position)throw new Exception("Réponse SNMP tronquée."); var bytes=new byte[n]; Buffer.BlockCopy(Data,Position,bytes,0,n);Position+=n;return new SnmpValue{Tag=tag,Bytes=bytes};
        }
    }
    static Reader Nested(Reader reader,byte expected) { var item=reader.Read();if(item.Tag!=expected)throw new Exception("Structure SNMP inattendue.");return new Reader(item.Bytes); }
    public static string DecodeOid(byte[] bytes) {
        var values=new List<uint>(); uint n=0; bool pending=false;
        foreach(byte b in bytes) { if(n>(UInt32.MaxValue>>7))throw new Exception("OID trop grand."); n=(n<<7)|(uint)(b&127); pending=(b&128)!=0; if(!pending){values.Add(n);n=0;} }
        if(pending||values.Count==0)throw new Exception("OID incomplet."); uint first=values[0]; var arcs=new List<uint>{first<40?0u:first<80?1u:2u,first<40?first:first<80?first-40:first-80}; arcs.AddRange(values.Skip(1));return String.Join(".",arcs);
    }
    public static SnmpValue Parse(byte[] data,int requestId,byte[] expectedCommunity) {
        var message=Nested(new Reader(data),48); if(message.Read().Number!=1)throw new Exception("Version SNMP inattendue."); var comm=message.Read();if(!comm.Bytes.SequenceEqual(expectedCommunity))throw new Exception("Réponse SNMP non correspondante.");
        var response=Nested(message,162); if(response.Read().Number!=requestId)throw new Exception("Identifiant SNMP inattendu."); if(response.Read().Number!=0)throw new Exception("Information refusée ou non disponible.");response.Read();
        var list=Nested(response,48);var variable=Nested(list,48);var oid=variable.Read();if(oid.Tag!=6)throw new Exception("OID manquant.");var value=variable.Read();value.Oid=DecodeOid(oid.Bytes);return value;
    }
    public SnmpValue Query(string oid,bool next=false) {
        if(clock.ElapsedMilliseconds>12000)throw new TimeoutException("Temps de lecture SNMP écoulé."); int requestId=++id;
        byte[] bindings=T(48,T(48,Join(Oid(oid),T(5,new byte[0]))));
        byte[] packet=T(48,Join(T(2,new byte[]{1}),T(4,community),T(next?(byte)161:(byte)160,Join(Int(requestId),Int(0),Int(0),bindings))));
        client.Send(packet,packet.Length); var remote=new IPEndPoint(IPAddress.Any,0); var response=Parse(client.Receive(ref remote),requestId,community);
        if(response.Tag>=128&&response.Tag<=130) return null; return response;
    }
    public List<SnmpValue> Walk(string root,int maximum=12) {
        var result=new List<SnmpValue>(); string current=root;
        for(int i=0;i<maximum;i++) { var value=Query(current,true); if(value==null||!value.Oid.StartsWith(root+".",StringComparison.Ordinal)||value.Oid==current)break; result.Add(value); current=value.Oid; }
        return result;
    }
}
public static class DiagnosticEngine {
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int kind);
    public static void InitializePipes() {
        var input=new Microsoft.Win32.SafeHandles.SafeFileHandle(GetStdHandle(-10),false);
        var output=new Microsoft.Win32.SafeHandles.SafeFileHandle(GetStdHandle(-11),false);
        Console.SetIn(new StreamReader(new FileStream(input,FileAccess.Read),Encoding.UTF8));
        Console.SetOut(new StreamWriter(new FileStream(output,FileAccess.Write),new UTF8Encoding(false)){AutoFlush=true});
    }
    static void Line(string text) { Console.WriteLine(text); Console.Out.Flush(); }
    static string Error(Exception ex) { return ex.GetBaseException().Message; }
    public static string PrinterState(long state) { switch(state) { case 3:return "Au repos (idle)";case 4:return "En impression";case 5:return "En préparation / chauffe";case 2:return "État inconnu";default:return "Autre état ("+state+")"; } }
    public static string Errors(byte[] bits) {
        string[] names={"Papier faible","Plus de papier","Toner faible","Plus de toner","Capot ouvert","Bourrage","Hors ligne","Maintenance requise","Bac de sortie absent","Bac papier absent","Bac de sortie plein","Consommable absent","Sortie presque pleine","Bac papier vide","Maintenance préventive requise"};
        var active=new List<string>();for(int i=0;i<names.Length;i++)if(i/8<bits.Length&&(bits[i/8]&(128>>(i%8)))!=0)active.Add(names[i]);
        return active.Count==0?"Aucun signal d'erreur dans les indicateurs reçus (ne garantit pas une impression réussie).":String.Join(", ",active);
    }
    static List<ManagementObject> WindowsQuery(string query) {
        using(var search=new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2"),new ObjectQuery(query),new EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),ReturnImmediately=false}))
        using(var items=search.Get()) return items.Cast<ManagementObject>().ToList();
    }
    public static void Run(DiagnosticRequest request) {
        var p=request.Printer;if(p==null)throw new Exception("Imprimante manquante.");
        Line("DIAGNOSTIC DeskRelay — "+DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"));Line("Imprimante : "+p.name);Line("IP : "+p.ip);Line("Contrôles en lecture seule. Aucun document n'est imprimé ni supprimé.\r\n");
        if(!String.IsNullOrEmpty(p.model))Line("Modèle référencé (fiche) : "+p.model);
        if(!String.IsNullOrEmpty(p.location))Line("Emplacement référencé (fiche) : "+p.location);
        if(!String.IsNullOrEmpty(p.serial))Line("S/N référencé (fiche, pas une mesure SNMP) : "+p.serial);
        Line("CONNEXION RÉSEAU");
        try { using(var ping=new Ping())Line("Ping : "+(ping.Send(p.ip,1000).Status==IPStatus.Success?"réponse reçue":"pas de réponse (peut être filtré)")); }catch {Line("Ping : indisponible ou filtré.");}
        bool shared=!String.IsNullOrWhiteSpace(p.share); int port=shared?445:p.port;
        try { bool reachable=MainForm.ProbePrinter(p.ip,port,1500).GetAwaiter().GetResult();Line((shared?"PC hôte SMB":"Port d'impression")+" TCP "+port+" : "+(reachable?"joignable":"injoignable"));if(shared)Line("Une réponse du PC ne confirme pas l'état de la DYMO USB ni l'accès au partage."); }catch(Exception ex){Line("Connexion TCP : "+Error(ex));}
        Line("\r\nCONFIGURATION WINDOWS SUR CE POSTE");
        try {
            var items=WindowsQuery("SELECT Name,DriverName,PortName,WorkOffline,PrinterStatus,DetectedErrorState,PrinterState,ServerName,ShareName FROM Win32_Printer");
            try {
                var found=items.Where(x=>String.Equals(Convert.ToString(x["Name"]),shared?p.share:p.name,StringComparison.OrdinalIgnoreCase) || (shared&&String.Equals((Convert.ToString(x["ServerName"])??"").TrimStart('\\')+@"\"+Convert.ToString(x["ShareName"]),p.share.TrimStart('\\'),StringComparison.OrdinalIgnoreCase))).ToArray();
                if(found.Length==0)Line("Cette imprimante n'est pas retrouvée parmi les imprimantes Windows de l'utilisateur courant.");
                foreach(var item in found) {
                    string windowsName=Convert.ToString(item["Name"]);string driver=Convert.ToString(item["DriverName"]),portName=Convert.ToString(item["PortName"]);
                    Line("Nom Windows : "+windowsName);Line("Pilote : "+driver);Line("Port / connexion : "+portName);Line("Mode hors connexion Windows : "+(Convert.ToBoolean(item["WorkOffline"])?"oui":"non"));
                    Line("État Windows : "+PrinterState(Convert.ToInt64(item["PrinterStatus"]))+" ; code erreur détectée : "+Convert.ToString(item["DetectedErrorState"]));
                    int flags=Convert.ToInt32(item["PrinterState"]);Line("File en pause (indication Windows) : "+((flags&1)!=0?"oui":"non"));
                    if(!shared) { Line("Pilote attendu : "+(String.Equals(driver,p.driver,StringComparison.OrdinalIgnoreCase)?"correspond à la fiche":"diffère de la fiche — vérifier avant de réinstaller"));
                        var ports=WindowsQuery("SELECT Name,HostAddress,PortNumber,Protocol FROM Win32_TCPIPPrinterPort");try { var matched=ports.FirstOrDefault(x=>Convert.ToString(x["Name"])==portName);if(matched==null)Line("Port TCP/IP standard non retrouvé : contrôle manuel nécessaire.");else { bool correct=Convert.ToString(matched["HostAddress"])==p.ip&&Convert.ToInt32(matched["PortNumber"])==p.port&&Convert.ToInt32(matched["Protocol"])==1;Line("Adresse/port/protocole RAW : "+(correct?"correspondent à la fiche":"diffèrent de la fiche — vérifier le port Windows"));Line("Adresse Windows : "+matched["HostAddress"]+" ; TCP : "+matched["PortNumber"]); } }finally{foreach(var itemPort in ports)itemPort.Dispose();}
                    }
                    try { var jobs=WindowsQuery("SELECT Name FROM Win32_PrintJob");try{Line("Documents en attente : "+jobs.Count(x=>Convert.ToString(x["Name"]).StartsWith(windowsName+",",StringComparison.OrdinalIgnoreCase))+" (aucun titre ni contenu lu)");}finally{foreach(var job in jobs)job.Dispose();} }catch{Line("Nombre de documents en attente : indisponible.");}
                }
            }finally{foreach(var item in items)item.Dispose();}
        }catch(Exception ex){Line("Informations Windows indisponibles : "+Error(ex));}
        if(shared){Line("\r\nIDENTIFICATION ET ÉTAT MATÉRIEL\r\nNon interrogés via SNMP : il s'agit d'un PC partageant une DYMO USB. Consulter le PC hôte ou l'imprimante.");return;}
        Line("\r\nIDENTIFICATION ET ÉTAT SNMP");
        if(String.IsNullOrEmpty(request.Community)){Line("Lecture SNMP désactivée pour ce contrôle.");return;}
        using(var snmp=new PrinterSnmp(p.ip,request.Community)) {
            try { var info=snmp.Query("1.3.6.1.2.1.1.1.0");if(info==null){Line("SNMP ne fournit pas l'identification standard.");return;}Line("Description système : "+info.Text); }
            catch(Exception){Line("SNMP sans réponse exploitable : désactivé, filtré, communauté incorrecte ou protocole non pris en charge. Cela ne prouve pas une panne. Cette version utilise SNMP v2c, pas v3.");return;}
            Read(snmp,"Nom réseau","1.3.6.1.2.1.1.5.0",false);
            Table(snmp,"Numéro de série","1.3.6.1.2.1.43.5.1.1.17",v=>v.Text);
            Table(snmp,"État imprimante","1.3.6.1.2.1.25.3.5.1.1",v=>PrinterState(v.Number));
            Table(snmp,"Alertes détectées","1.3.6.1.2.1.25.3.5.1.2",v=>Errors(v.Bytes));
            Table(snmp,"Messages d'alerte","1.3.6.1.2.1.43.18.1.1.8",v=>v.Text);
            Table(snmp,"Compteur matériel (valeur brute, unité constructeur)","1.3.6.1.2.1.43.10.2.1.4",v=>v.Number.ToString());
            try {
                var descriptions=snmp.Walk("1.3.6.1.2.1.43.11.1.1.6",8);if(descriptions.Count==0)Line("Consommables : non fournis.");
                foreach(var description in descriptions) {
                    string index=description.Oid.Substring("1.3.6.1.2.1.43.11.1.1.6".Length);
                    var level=snmp.Query("1.3.6.1.2.1.43.11.1.1.9"+index);var max=snmp.Query("1.3.6.1.2.1.43.11.1.1.8"+index);var kind=snmp.Query("1.3.6.1.2.1.43.11.1.1.3"+index);
                    string label=kind!=null&&kind.Number==4?"Espace disponible du réceptacle":"Niveau déclaré";
                    string value=level==null||level.Number<0?"inconnu / non quantifié":max!=null&&max.Number>0?level.Number+" / "+max.Number+" ("+Math.Round(100.0*level.Number/max.Number)+" %)":level.Number+" (unité non fournie)";
                    Line("Consommable : "+description.Text+" — "+label+" : "+value);
                }
            }catch{Line("Consommables : lecture indisponible ou délai écoulé.");}
        }
        Line("\r\nLes valeurs proviennent de l'imprimante ou de Windows. Elles peuvent être partielles ; vérifier l'écran ou l'interface web en cas de doute.");
    }
    static void Read(PrinterSnmp snmp,string label,string oid,bool numeric) {try{var v=snmp.Query(oid);Line(label+" : "+(v==null?"non fourni":numeric?v.Number.ToString():v.Text));}catch{Line(label+" : indisponible.");}}
    static void Table(PrinterSnmp snmp,string label,string oid,Func<SnmpValue,string> format){try{var values=snmp.Walk(oid,8);Line(label+" : "+(values.Count==0?"non fourni":String.Join(" ; ",values.Select(format))));}catch{Line(label+" : indisponible ou délai écoulé.");}}
}
public partial class MainForm {
    void AddDiagnosticButton(Control page,ListView list,int x,int y) {
        var button=new Button{Text="Diagnostic",Anchor=AnchorStyles.Top|AnchorStyles.Right};button.SetBounds(x,y,128,34);page.Controls.Add(button);
        button.Click+=delegate {
            OpenDiagnostic(null,list.FindForm()??this);
        };
    }
    void OpenDiagnostic(PrinterConfig printer,IWin32Window owner) {
        using(var window=CreateDiagnosticWindow(printer))window.ShowDialog(owner);
    }
    Form CreateDiagnosticWindow(PrinterConfig printer) {
        var window=new Form{Text="Diagnostic — DeskRelay",ClientSize=new Size(950,740),MinimumSize=new Size(966,779),Font=Font,StartPosition=FormStartPosition.CenterParent};
        var siteLabel=new Label{Text="Site :",AutoSize=true,Location=new Point(16,20)};
        var siteChoice=new ThemedComboBox{Name="DiagnosticSite",DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};siteChoice.SetBounds(120,14,810,30);
        var printerLabel=new Label{Text="Imprimante :",AutoSize=true,Location=new Point(16,60)};
        var printerChoice=new ThemedComboBox{Name="DiagnosticPrinter",DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="name",DropDownWidth=810,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};printerChoice.SetBounds(120,54,810,30);
        var caption=new Label{Text="SNMP v2c — communauté de lecture :",AutoSize=true,Location=new Point(16,110)};
        var community=new TextBox{Text="public",UseSystemPasswordChar=true};community.SetBounds(295,105,175,30);
        var useSnmp=new ThemedCheckBox{Text="Interroger SNMP",Checked=false,Enabled=false,AutoSize=true};useSnmp.SetBounds(485,108,165,30);
        var run=new Button{Name="DiagnosticRun",Text="Lancer le diagnostic",Enabled=false};run.SetBounds(665,102,265,36);run.Anchor=AnchorStyles.Top|AnchorStyles.Right;
        var explanation=new Label{Text="Lecture seule. La communauté n'est pas enregistrée ni incluse dans le rapport. Aucun document n'est lu.",AutoSize=true,Location=new Point(16,151)};
        var report=new RichTextBox{ReadOnly=true,ScrollBars=RichTextBoxScrollBars.Both,WordWrap=false,BorderStyle=BorderStyle.FixedSingle,DetectUrls=false};report.SetBounds(16,183,914,490);report.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
        ImpAppearance.Report(report);
        var copy=new Button{Text="Copier le diagnostic",Enabled=false};copy.SetBounds(16,690,210,34);copy.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
        var save=new Button{Text="Enregistrer…",Enabled=false};save.SetBounds(238,690,150,34);save.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
        var close=new Button{Text="Fermer",DialogResult=DialogResult.Cancel};close.SetBounds(780,690,150,34);close.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
        report.Text="Choisissez un site, puis une imprimante, puis cliquez sur Lancer le diagnostic.";
        printerChoice.SelectedIndexChanged+=delegate {
            printer=printerChoice.SelectedItem as PrinterConfig;
            run.Enabled=printer!=null;copy.Enabled=save.Enabled=false;
            bool network=printer!=null&&String.IsNullOrEmpty(printer.share);
            useSnmp.Enabled=community.Enabled=network;useSnmp.Checked=network;
            window.Text=printer==null?"Diagnostic — DeskRelay":"Diagnostic — "+printer.name;
            report.Text=printer==null?"Choisissez une imprimante pour ce site.":"Site : "+siteChoice.SelectedItem+"\r\nImprimante : "+printer.name+"\r\nAdresse : "+printer.ip+"\r\n\r\nCliquez sur Lancer le diagnostic.\r\nPour SNMP, utilisez la communauté autorisée sur vos imprimantes.\r\nSi SNMP n'est pas disponible, les autres contrôles restent utilisables.";
        };
        siteChoice.SelectedIndexChanged+=delegate {
            printerChoice.Items.Clear();printer=null;run.Enabled=useSnmp.Enabled=community.Enabled=copy.Enabled=save.Enabled=false;useSnmp.Checked=false;
            var site=siteChoice.SelectedItem as SiteConfig;
            if(site!=null)foreach(var item in site.printers)printerChoice.Items.Add(item);
            printerChoice.Enabled=printerChoice.Items.Count>0;
            report.Text=site==null?"Choisissez un site.":printerChoice.Items.Count==0?"Ce site ne contient aucune imprimante. Ajoutez-en dans Base de données.":"Choisissez une imprimante dans la liste ci-dessus.";
            window.Text="Diagnostic — DeskRelay";
        };
        var groupLabel=new Label{Text="Groupe / Cabinet :",AutoSize=true,Location=new Point(16,20)};
        var groupChoice=new ThemedComboBox{Name="DiagnosticGroup",DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};groupChoice.SetBounds(160,14,770,30);
        siteLabel.Location=new Point(16,60);siteChoice.SetBounds(160,54,770,30);
        printerLabel.Location=new Point(16,100);printerChoice.SetBounds(160,94,770,30);
        foreach(Control control in new Control[]{caption,community,useSnmp,run,explanation})control.Top+=40;
        report.Height-=40;report.Top+=40;
        groupChoice.SelectedIndexChanged+=delegate{
            siteChoice.Items.Clear();printerChoice.Items.Clear();printer=null;run.Enabled=useSnmp.Enabled=community.Enabled=copy.Enabled=save.Enabled=false;useSnmp.Checked=false;
            if(catalog!=null)foreach(var site in catalog.sites.Where(s=>s.group==Convert.ToString(groupChoice.SelectedItem)))siteChoice.Items.Add(site);
            siteChoice.Enabled=siteChoice.Items.Count>0;printerChoice.Enabled=false;
            if(siteChoice.Items.Count>0)siteChoice.SelectedIndex=0;else report.Text="Ce groupe/cabinet ne contient aucun site. Ajoutez-en dans Base de données.";
        };
        if(catalog!=null)foreach(string name in catalog.groups)groupChoice.Items.Add(name);
        groupChoice.SelectedItem=groups.SelectedItem;
        if(groupChoice.SelectedIndex<0&&groupChoice.Items.Count>0)groupChoice.SelectedIndex=0;
        if(sites.SelectedItem!=null&&siteChoice.Items.Contains(sites.SelectedItem))siteChoice.SelectedItem=sites.SelectedItem;
        Process active=null;bool closing=false;
        copy.Click+=delegate{try{Clipboard.SetText(report.Text);}catch(Exception ex){MessageBox.Show(window,ex.Message,"Copie impossible");}};
        save.Click+=delegate{using(var dialog=new SaveFileDialog{Filter="Rapport texte (*.txt)|*.txt",FileName="Diagnostic-DeskRelay-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".txt"})if(dialog.ShowDialog(window)==DialogResult.OK)try{File.WriteAllText(dialog.FileName,report.Text,new UTF8Encoding(true));}catch(Exception ex){MessageBox.Show(window,ex.Message,"Enregistrement impossible");}};
        run.Click+=async delegate {
            if(printer==null)return;
            run.Enabled=community.Enabled=useSnmp.Enabled=copy.Enabled=save.Enabled=siteChoice.Enabled=printerChoice.Enabled=groupChoice.Enabled=false;report.Text="Diagnostic en cours (30 secondes maximum)…";
            try {
                var start=new ProcessStartInfo(Application.ExecutablePath,"--diagnostic"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
                active=Process.Start(start);var output=active.StandardOutput.ReadToEndAsync();var error=active.StandardError.ReadToEndAsync();
                using(var writer=new StreamWriter(active.StandardInput.BaseStream,new UTF8Encoding(false)))writer.Write(new JavaScriptSerializer().Serialize(new DiagnosticRequest{Printer=printer,Community=useSnmp.Checked?community.Text:""}));
                bool timeout=await Task.WhenAny(output,Task.Delay(30000))!=output;
                if(timeout&&!active.HasExited)active.Kill();
                string result=await output;await error;
                if(!closing&&!window.IsDisposed)report.Text=result+(timeout?"\r\nDélai global atteint : résultats partiels. Les informations absentes ne sont pas considérées comme valides.":"");
            }catch(Exception ex){if(!closing&&!window.IsDisposed)report.Text="Diagnostic interrompu : "+ex.Message;}
            finally{if(active!=null){active.Dispose();active=null;}if(!closing&&!window.IsDisposed){run.Enabled=copy.Enabled=save.Enabled=siteChoice.Enabled=printerChoice.Enabled=groupChoice.Enabled=true;useSnmp.Enabled=community.Enabled=String.IsNullOrEmpty(printer.share);}}
        };
        window.FormClosing+=delegate{closing=true;if(active!=null)try{if(!active.HasExited)active.Kill();}catch{}};
        window.Controls.AddRange(new Control[]{groupLabel,groupChoice,siteLabel,siteChoice,printerLabel,printerChoice,caption,community,useSnmp,run,explanation,report,copy,save,close});window.CancelButton=close;
        ImpAppearance.Dialog(window);
        return window;
    }
}


