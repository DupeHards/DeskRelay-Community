using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class PrinterDiscovery {
    public static string LocalRange(){
        foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces().Where(a=>a.OperationalStatus==OperationalStatus.Up&&a.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
            .OrderByDescending(a=>a.GetIPProperties().GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork))){
            var properties=adapter.GetIPProperties();
            foreach(var address in properties.UnicastAddresses.Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork&&a.IPv4Mask!=null)){
                uint ip=NetworkScanEngine.Number(address.Address.ToString()),mask=NetworkScanEngine.Number(address.IPv4Mask.ToString());
                uint start=ip&mask,end=ip|~mask;
                if(end-start>4095){start=ip&0xffffff00;end=start+255;}
                if(end-start>=3){start++;end--;}
                Func<uint,string> format=n=>String.Format("{0}.{1}.{2}.{3}",n>>24,(n>>16)&255,(n>>8)&255,n&255);
                return start==end?format(start):format(start)+"-"+format(end);
            }
        }
        return "";
    }

    public static string[] InstalledDrivers(){
        var drivers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(int version in new[]{3,4})using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Print\Environments\Windows x64\Drivers\Version-"+version))
            if(key!=null)drivers.UnionWith(key.GetSubKeyNames());
        return drivers.OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static string OfficialSite(string model){
        model=(model??"").ToUpperInvariant();
        if(model.Contains("XEROX"))return "https://www.support.xerox.com/en-us/";
        if(model.Contains("BROTHER"))return "https://support.brother.com/g/b/producttop.aspx?c=fr&lang=fr&prod=group2";
        if(model.Contains("CANON"))return "https://www.canon.fr/support/";
        if(model.Contains("HEWLETT")||model.StartsWith("HP ")||model.Contains("LASERJET"))return "https://support.hp.com/fr-fr/drivers";
        if(model.Contains("DYMO")||model.Contains("LABELWRITER"))return "https://www.dymo.com/support";
        return "https://support.microsoft.com/en-us/windows/hardware/printer/download-and-install-the-latest-printer-drivers";
    }

    public static Uri PackageUri(string text){
        Uri uri;
        if(!Uri.TryCreate(text.Trim(),UriKind.Absolute,out uri)||uri.Scheme!=Uri.UriSchemeHttps||!uri.IsDefaultPort||uri.UserInfo.Length!=0||
           !new[]{"download.support.xerox.com","ftp.hp.com","download.brother.com","download.dymo.com","gdlp01.c-wss.com"}.Contains(uri.Host,StringComparer.OrdinalIgnoreCase)||
           !uri.AbsolutePath.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Collez le lien HTTPS direct d’un paquet ZIP fourni par le constructeur. Pour un EXE ou un MSI, utilisez sa page officielle, puis sélectionnez le pilote installé.");
        return uri;
    }

    public static string[] DownloadPackage(Uri uri){
        const int downloadLimit=175*1024*1024;
        uri=PackageUri(uri.AbsoluteUri);
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.AllowAutoRedirect=false;request.Timeout=20000;request.ReadWriteTimeout=15000;
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskRelay","Pilotes",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string zipPath=Path.Combine(folder,"pilote.zip");
        try{
            using(var response=(HttpWebResponse)request.GetResponse())using(var input=response.GetResponseStream())using(var output=File.OpenWrite(zipPath)){
                if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>downloadLimit)throw new IOException("Le paquet n’est pas accessible ou dépasse la taille autorisée.");
                var data=new byte[65536];int total=0,length;var time=Stopwatch.StartNew();
                while((length=input.Read(data,0,data.Length))>0){
                    total+=length;if(total>downloadLimit)throw new IOException("Le paquet est trop volumineux.");
                    if(time.Elapsed.TotalMinutes>5)throw new IOException("Délai de téléchargement dépassé.");
                    output.Write(data,0,length);
                }
            }
            using(var zip=ZipFile.OpenRead(zipPath)){
                if(zip.Entries.Count>2500||zip.Entries.Sum(e=>e.Length)>512L*1024*1024)throw new IOException("Le paquet contient trop de données.");
                var files=new List<string>();
                foreach(var entry in zip.Entries.Where(e=>e.Name.Length>0)){
                    string relative=entry.FullName.Replace('\\','/');UserMigrationEngine.CheckRelative(relative,false);
                    string path=Path.GetFullPath(Path.Combine(folder,relative.Replace('/','\\')));
                    if(!path.StartsWith(folder+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("Chemin interdit dans le paquet.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var source=entry.Open())using(var destination=new FileStream(path,FileMode.CreateNew))source.CopyTo(destination);
                    if(Path.GetExtension(path).Equals(".inf",StringComparison.OrdinalIgnoreCase))files.Add(path);
                }
                if(files.Count==0)throw new IOException("Aucun fichier INF dans ce paquet. Vérifiez le téléchargement.");
                return files.ToArray();
            }
        }finally{if(File.Exists(zipPath))File.Delete(zipPath);}
    }
}

public partial class MainForm {
    void OpenPrinterDiscovery(){
        if(running)return;
        using(var window=new Form{Text="Découvrir les imprimantes",ClientSize=new Size(1010,600),MinimumSize=new Size(850,480),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var layout=DatabaseTable(window,45,43,-1,45,38);
            layout.Controls.Add(DatabaseLabel("Recherche TCP 9100 sur la plage choisie. Confirmez le modèle avant de sélectionner le pilote."),0,0);
            var inputs=DatabaseRow();layout.Controls.Add(inputs,0,1);
            var range=new TextBox{Name="DiscoverPrinterRange",Text=PrinterDiscovery.LocalRange(),Width=330,Margin=new Padding(0,7,12,0)};
            var snmp=new ThemedCheckBox{Text="Identifier par SNMP (public)",Checked=true,AutoSize=true,Margin=new Padding(0,8,12,0)};
            inputs.Controls.Add(DatabaseLabel("Plage IPv4"));inputs.Controls.Add(range);inputs.Controls.Add(snmp);
            var list=DatabaseList("DiscoverPrinterResults",new[]{"IPv4","Nom","Modèle signalé","État"},new[]{128,190,310,245});
            layout.Controls.Add(list,0,2);list.EmptyMessage="Cliquez sur Scanner pour commencer.";
            var actions=DatabaseRow();layout.Controls.Add(actions,0,3);
            var status=DatabaseLabel("");layout.Controls.Add(status,0,4);
            Button scan=null,stop=null,prepare=null;CancellationTokenSource source=null;
            NetworkScanDevice selected=null;
            scan=DatabaseButton(actions,"Scanner",120,async ()=>{
                List<string> ips;
                try{ips=NetworkScanEngine.ParseRange(range.Text);}catch(Exception ex){MessageBox.Show(window,ex.Message,"Plage IPv4");return;}
                list.Items.Clear();list.EmptyMessage="Contrôles en cours…";inputs.Enabled=scan.Enabled=prepare.Enabled=false;stop.Enabled=true;
                source=new CancellationTokenSource();var token=source.Token;bool identify=snmp.Checked;int next=0,done=0;
                try{
                    await Task.WhenAll(Enumerable.Range(0,Math.Min(16,ips.Count)).Select(async worker=>{
                        while(next<ips.Count&&!token.IsCancellationRequested){
                            var row=await NetworkScanEngine.DiscoverPrinter(ips[next++],identify,token);
                            if(row!=null){list.Items.Add(new ListViewItem(new[]{row.IP,row.Name,row.Model,row.State}){Tag=row});ImpAppearance.Rows(list);}
                            status.Text=++done+" / "+ips.Count+" • "+list.Items.Count+" réponse(s) sur TCP 9100";
                        }
                    }));
                }catch(OperationCanceledException){status.Text="Scan arrêté. "+list.Items.Count+" résultat(s) conservé(s).";}
                catch(Exception ex){status.Text="Scan interrompu : "+ex.GetBaseException().Message;}
                finally{
                    source.Dispose();source=null;inputs.Enabled=scan.Enabled=true;stop.Enabled=false;prepare.Enabled=list.SelectedItems.Count==1;
                    list.EmptyMessage="Aucune réponse TCP 9100 trouvée sur cette plage.";list.Invalidate();
                }
            });
            stop=DatabaseButton(actions,"Arrêter",120,()=>{if(source!=null)source.Cancel();});stop.Enabled=false;
            prepare=DatabaseButton(actions,"Configurer et installer…",230,()=>{
                selected=DatabaseSelection<NetworkScanDevice>(list);if(selected!=null&&source==null)window.DialogResult=DialogResult.OK;
            });prepare.Enabled=false;
            list.SelectedIndexChanged+=delegate{prepare.Enabled=source==null&&list.SelectedItems.Count==1;};
            list.DoubleClick+=delegate{if(prepare.Enabled)prepare.PerformClick();};
            var close=DatabaseButton(actions,"Fermer",120,()=>window.DialogResult=DialogResult.Cancel);window.CancelButton=close;
            window.FormClosing+=delegate(object sender,FormClosingEventArgs e){if(source!=null){source.Cancel();e.Cancel=true;}};
            ImpAppearance.Dialog(window);
            if(window.ShowDialog(this)!=DialogResult.OK||selected==null)return;
            ConfigureDiscoveredPrinter(selected);
        }
    }

    void ConfigureDiscoveredPrinter(NetworkScanDevice discovered){
        using(var window=new Form{Text="Configurer une imprimante découverte",ClientSize=new Size(890,540),MinimumSize=new Size(820,575),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var layout=DatabaseTable(window,38,42,42,42,43,42,43,42,48,-1);
            layout.Controls.Add(DatabaseLabel("Adresse "+discovered.IP+" • TCP 9100 • "+discovered.State),0,0);
            Func<int,string,Control,FlowLayoutPanel> line=(index,label,input)=>{
                var flow=DatabaseRow();layout.Controls.Add(flow,0,index);
                var caption=DatabaseLabel(label);caption.AutoSize=false;caption.Width=158;flow.Controls.Add(caption);flow.Controls.Add(input);return flow;
            };
            var name=new TextBox{Name="DiscoveredPrinterName",Width=570,Text=String.IsNullOrWhiteSpace(discovered.Name)?"Imprimante "+discovered.IP:discovered.Name};line(1,"Nom de la file",name);
            var model=new TextBox{Width=570,Text=discovered.Model??""};line(2,"Modèle / marque",model);
            var driver=new ThemedComboBox{Name="DiscoveredPrinterDriver",Width=570,DropDownStyle=ComboBoxStyle.DropDown};line(3,"Pilote Windows exact",driver);
            var bundled=(driverChoices??SettingsStore.Drivers()).ToList();
            Action reloadDrivers=()=>{string current=driver.Text;driver.Items.Clear();driver.Items.AddRange(bundled.Select(d=>d.Name).Concat(PrinterDiscovery.InstalledDrivers()).Distinct(StringComparer.OrdinalIgnoreCase).Cast<object>().ToArray());driver.Text=current;};reloadDrivers();
            string inf="";
            var links=DatabaseRow();layout.Controls.Add(links,0,4);
            DatabaseButton(links,"Site officiel du pilote",190,()=>OpenMigrationLink(PrinterDiscovery.OfficialSite(model.Text),window));
            DatabaseButton(links,"Télécharger un ZIP…",205,async ()=>{
                string value=AskPrinterDownloadUrl(window);if(value==null)return;
                window.Enabled=false;
                try{
                    var uri=PrinterDiscovery.PackageUri(value);var files=await Task.Run(()=>PrinterDiscovery.DownloadPackage(uri));
                    using(var pick=new OpenFileDialog{Filter="Pilote INF (*.inf)|*.inf",InitialDirectory=Path.GetDirectoryName(files[0]),FileName=Path.GetFileName(files[0])})
                        if(pick.ShowDialog(window)==DialogResult.OK){inf=pick.FileName;window.Text="Configurer l’imprimante — "+Path.GetFileName(inf);}
                }catch(Exception ex){MessageBox.Show(window,ex.GetBaseException().Message,"Téléchargement du pilote");}
                finally{window.Enabled=true;}
            });
            DatabaseButton(links,"Choisir un fichier INF…",205,()=>{using(var pick=new OpenFileDialog{Filter="Pilote INF (*.inf)|*.inf"})if(pick.ShowDialog(window)==DialogResult.OK){inf=pick.FileName;window.Text="Configurer l’imprimante — "+Path.GetFileName(inf);}});
            DatabaseButton(links,"Actualiser les pilotes",195,reloadDrivers);
            var tray=new ThemedComboBox{Width=220,DropDownStyle=ComboBoxStyle.DropDown,Text="Automatique"};tray.Items.AddRange(new object[]{"Automatique","Bac 1","Bac 2","Bac 3","Bac 4"});
            var formats=line(5,"Bac",tray);formats.Controls.Add(DatabaseLabel("Papier"));
            var paper=new ThemedComboBox{Width=175,DropDownStyle=ComboBoxStyle.DropDownList};paper.Items.AddRange(new object[]{"Pilote par défaut","A4","A3"});paper.SelectedIndex=0;formats.Controls.Add(paper);
            var record=new ThemedCheckBox{Text="Enregistrer aussi dans la base de données",AutoSize=true};layout.Controls.Add(record,0,6);
            var group=new ThemedComboBox{Width=240,DropDownStyle=ComboBoxStyle.DropDown};
            var location=line(7,"Groupe / cabinet",group);location.Controls.Add(DatabaseLabel("Site"));var site=new ThemedComboBox{Width=230,DropDownStyle=ComboBoxStyle.DropDown};location.Controls.Add(site);
            if(catalog!=null)group.Items.AddRange(catalog.groups.Cast<object>().ToArray());
            group.TextChanged+=delegate{string current=site.Text;site.Items.Clear();if(catalog!=null)site.Items.AddRange(catalog.sites.Where(s=>String.Equals(s.group,group.Text,StringComparison.OrdinalIgnoreCase)).Select(s=>(object)s.name).ToArray());site.Text=current;};
            group.Text=groups.Text;site.Text=sites.Text;
            location.Enabled=false;record.CheckedChanged+=delegate{location.Enabled=record.Checked;};
            var actions=DatabaseRow();layout.Controls.Add(actions,0,8);
            PrinterConfig chosen=null;string savedGroup=null,savedSite=null;
            DatabaseButton(actions,"Installer",165,()=>{
                try{
                    SettingsStore.CheckName(name.Text,false);
                    string driverName=driver.Text.Trim();if(driverName.Length==0)throw new ArgumentException("Indiquez le nom exact du pilote Windows.");
                    string package=inf.Length>0?inf:(bundled.FirstOrDefault(d=>d.Name==driverName)??new DriverChoice()).Inf;
                    if(String.IsNullOrEmpty(package)&&!PrinterDiscovery.InstalledDrivers().Contains(driverName,StringComparer.OrdinalIgnoreCase))throw new ArgumentException("Choisissez un pilote intégré, un pilote déjà installé ou un fichier INF.");
                    if(record.Checked){SettingsStore.CheckName(group.Text,true);SettingsStore.CheckName(site.Text,true);savedGroup=group.Text.Trim();savedSite=site.Text.Trim();}
                    chosen=new PrinterConfig{name=name.Text.Trim(),ip=discovered.IP,port=9100,driver=driverName,inf=package??"",model=model.Text.Trim(),serial=discovered.Serial,
                        tray=tray.Text=="Automatique"?"":tray.Text.Trim(),paper=paper.SelectedIndex==0?"":paper.Text};
                    window.DialogResult=DialogResult.OK;
                }catch(Exception ex){MessageBox.Show(window,ex.Message,"Configuration de l’imprimante");}
            });
            var close=DatabaseButton(actions,"Annuler",135,()=>window.DialogResult=DialogResult.Cancel);window.CancelButton=close;
            ImpAppearance.Dialog(window);
            if(window.ShowDialog(this)!=DialogResult.OK||chosen==null)return;
            StartPrinterInstallation(new SiteConfig{name="Découverte réseau",printers=new List<PrinterConfig>{chosen}},ok=>{
                if(ok&&savedGroup!=null)RecordDiscoveredPrinter(savedGroup,savedSite,chosen);
            });
        }
    }

    void RecordDiscoveredPrinter(string group,string site,PrinterConfig printer){
        LoadCatalog();
        ChangeCatalog(copy=>{
            string existing=copy.groups.FirstOrDefault(g=>String.Equals(g,group,StringComparison.OrdinalIgnoreCase));
            if(existing==null){existing=group;copy.groups.Add(group);}
            var target=copy.sites.FirstOrDefault(s=>s.group==existing&&String.Equals(s.name,site,StringComparison.OrdinalIgnoreCase));
            if(target==null){target=new SiteConfig{group=existing,name=site,printers=new List<PrinterConfig>()};copy.sites.Add(target);}
            if(target.printers.Any(p=>String.Equals(p.name,printer.name,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Une file porte déjà ce nom dans le site. L’installation Windows est terminée.");
            target.printers.Add(printer);
        },site);
    }

    string AskPrinterDownloadUrl(Form parent){
        using(var dialog=new Form{Text="Télécharger un pilote constructeur",ClientSize=new Size(670,155),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var field=new TextBox{Bounds=new Rectangle(16,54,638,28)};
            var go=new Button{Text="Télécharger",DialogResult=DialogResult.OK,Bounds=new Rectangle(324,104,158,35)};
            var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(495,104,159,35)};
            dialog.Controls.AddRange(new Control[]{new Label{Text="Lien HTTPS direct vers le ZIP du constructeur, obtenu depuis sa page officielle.",AutoSize=true,Location=new Point(16,23)},field,go,cancel});
            dialog.AcceptButton=go;dialog.CancelButton=cancel;ImpAppearance.Dialog(dialog);
            return dialog.ShowDialog(parent)==DialogResult.OK?field.Text:null;
        }
    }

    void OpenMigrationLink(string url,IWin32Window owner){
        try{using(var process=Process.Start(new ProcessStartInfo(url){UseShellExecute=true})){} }
        catch(Exception ex){MessageBox.Show(owner,ex.Message,"Ouverture du navigateur");}
    }
}
