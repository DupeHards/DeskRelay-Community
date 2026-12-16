using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class MigrationRecovery {
    public static PrinterConfig PrinterConfiguration(MigrationPrinter source,IEnumerable<DriverChoice> bundled,HashSet<string> installed,out string status){
        string share=source.Share??source.Address??"";
        if(CatalogReader.ValidShare(share)){
            status="Connexion au partage";
            var host=share.TrimStart('\\').Split('\\')[0];
            return new PrinterConfig{name=source.Name,ip=host,port=445,share=share};
        }
        string ip=source.Ip;
        int port=source.TcpPort;
        if(ip==null){
            var legacy=(source.Address??"").Split(new[]{" : "},StringSplitOptions.None);
            if(legacy.Length==2&&legacy[1]=="9100"){ip=legacy[0];port=9100;}
        }
        IPAddress address;
        if(String.IsNullOrWhiteSpace(source.Name)||!IPAddress.TryParse(ip,out address)||port<1||port>65535){status="Configuration manuelle (USB, WSD, LPR ou port inconnu)";return null;}
        string driver=source.Driver??"";
        var package=bundled.FirstOrDefault(p=>String.Equals(p.Name,driver,StringComparison.OrdinalIgnoreCase));
        if(package==null&&!installed.Contains(driver)){status="Installer le pilote : "+driver;return null;}
        status="Prête • RAW "+port;
        return new PrinterConfig{name=source.Name,ip=address.ToString(),port=port,driver=driver,inf=package==null?"":package.Inf,tray=source.Tray,paper=source.Paper};
    }
}

public partial class MainForm {
    void OpenMigrationPrinterRecovery(MigrationInventory inventory){
        if(running||inventory==null||inventory.Printers.Count==0)return;
        using(var window=new Form{Text="Reprendre les imprimantes",ClientSize=new Size(1050,485),MinimumSize=new Size(850,370),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var layout=DatabaseTable(window,52,-1,49);
            layout.Controls.Add(DatabaseLabel("Sélectionnez les files TCP/IP et les partages à recréer. Les files existantes sont vérifiées avant l’installation."),0,0);
            var list=DatabaseList("MigrationPrinterRecovery",new[]{"Imprimante","Adresse / port","Pilote","Reprise"},new[]{218,160,213,380});list.CheckBoxes=true;layout.Controls.Add(list,0,1);
            var actions=DatabaseRow();layout.Controls.Add(actions,0,2);
            var available=new HashSet<string>(PrinterDiscovery.InstalledDrivers(),StringComparer.OrdinalIgnoreCase);
            var bundled=driverChoices??SettingsStore.Drivers();
            foreach(var printer in inventory.Printers.Where(p=>p!=null)){
                string result;var config=MigrationRecovery.PrinterConfiguration(printer,bundled,available,out result);
                list.Items.Add(new ListViewItem(new[]{printer.Name,printer.Address,printer.Driver,result}){Tag=config,Checked=config!=null});
            }
            list.ItemCheck+=delegate(object sender,ItemCheckEventArgs e){if(list.Items[e.Index].Tag==null)e.NewValue=CheckState.Unchecked;};
            DatabaseButton(actions,"Support du pilote…",170,()=>{
                if(list.SelectedItems.Count==1)OpenMigrationLink(PrinterDiscovery.OfficialSite(list.SelectedItems[0].SubItems[2].Text),window);
            });
            List<PrinterConfig> selection=null;
            DatabaseButton(actions,"Réinstaller la sélection",210,()=>{
                selection=list.CheckedItems.Cast<ListViewItem>().Select(i=>i.Tag as PrinterConfig).Where(p=>p!=null).ToList();
                if(selection.Count==0){MessageBox.Show(window,"Cochez au moins une file prête à être réinstallée.","Imprimantes");return;}
                window.DialogResult=DialogResult.OK;
            });
            var close=DatabaseButton(actions,"Fermer",120,()=>window.DialogResult=DialogResult.Cancel);window.CancelButton=close;
            ImpAppearance.Dialog(window);
            if(window.ShowDialog(this)!=DialogResult.OK)return;
            switchWorkspace(false);tabs.SelectedTab=(TabPage)printers.Parent;
            StartPrinterInstallation(new SiteConfig{name="Reprise de migration",printers=selection});
        }
    }

    void OpenMigrationApplicationRecovery(MigrationInventory inventory){
        using(var window=new Form{Text="Reprendre les applications et les comptes",ClientSize=new Size(970,540),MinimumSize=new Size(800,410),StartPosition=FormStartPosition.CenterParent,Font=Font}){
            var layout=DatabaseTable(window,46,-1,48,42);
            layout.Controls.Add(DatabaseLabel("Comparez l’inventaire de l’ancien poste, puis lancez l’installateur validé pour les applications à remettre en service."),0,0);
            var list=DatabaseList("MigrationApplicationRecovery",new[]{"Application","Version source","Version installée","État"},new[]{270,150,160,325});layout.Controls.Add(list,0,1);
            list.EmptyMessage="Aucune application enregistrée dans cette archive.";
            var actions=DatabaseRow();layout.Controls.Add(actions,0,2);
            var status=DatabaseLabel("Chrome et Edge : connectez le compte d’origine pour retrouver les données synchronisées.");layout.Controls.Add(status,0,3);
            var source=(inventory==null?new List<MigrationApplication>():inventory.Applications).Where(a=>a!=null).ToList();
            Action refresh=delegate{
                list.Items.Clear();
                try{
                    var current=WindowsMaintenance.Software().ToLookup(a=>a.Name,StringComparer.OrdinalIgnoreCase);
                    foreach(var app in source){
                        var installed=current[app.Name].ToList();
                        bool match=installed.Any(a=>String.Equals(a.State,app.Version,StringComparison.OrdinalIgnoreCase));
                        list.Items.Add(new ListViewItem(new[]{app.Name,app.Version,String.Join(", ",installed.Select(a=>a.State).Distinct()),match?"Version recensée sur ce poste":installed.Count>0?"Vérifier la version":"À remettre en service"}){Tag=app});
                    }
                }catch(Exception ex){status.Text="Inventaire du nouveau poste indisponible : "+ex.Message;}
                ImpAppearance.Rows(list);
            };
            bool busy=false;
            DatabaseButton(actions,"Choisir l’installateur…",194,async ()=>{
                if(busy||list.SelectedItems.Count!=1){MessageBox.Show(window,"Sélectionnez une application dans l’inventaire.","Reprise des applications");return;}
                var app=(MigrationApplication)list.SelectedItems[0].Tag;
                string path;
                using(var pick=new OpenFileDialog{Filter="Installateur Windows (*.msi;*.exe)|*.msi;*.exe"}){
                    if(pick.ShowDialog(window)!=DialogResult.OK)return;path=pick.FileName;
                }
                if(!new[]{".msi",".exe"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase))return;
                if(MessageBox.Show(window,"Lancer cet installateur pour « "+app.Name+" » ?\r\n\r\n"+path,"Confirmer l’installation",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                busy=true;actions.Enabled=false;status.Text="Installation en cours…";
                try{
                    int result=await Task.Run(()=>{
                        bool msi=Path.GetExtension(path).Equals(".msi",StringComparison.OrdinalIgnoreCase);
                        var start=new ProcessStartInfo(msi?Path.Combine(Environment.SystemDirectory,"msiexec.exe"):path,msi?"/i "+WindowsMaintenance.Quote(path):""){
                            UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(path)};
                        using(var process=Process.Start(start)){if(process==null)throw new InvalidOperationException("Windows n’a pas lancé l’installateur.");process.WaitForExit();return process.ExitCode;}
                    });
                    refresh();status.Text=result==3010||result==1641?"L’installateur demande un redémarrage.":"Code renvoyé : "+result+". Vérifiez la version et ouvrez l’application pour valider sa reprise.";
                }catch(Exception ex){status.Text="Lancement impossible : "+ex.GetBaseException().Message;}
                finally{busy=false;actions.Enabled=true;}
            });
            DatabaseButton(actions,"Actualiser",110,refresh);
            DatabaseButton(actions,"Synchroniser Chrome",167,()=>OpenMigrationLink("https://support.google.com/chrome/answer/165139?hl=fr",window));
            DatabaseButton(actions,"Synchroniser Edge",155,()=>OpenMigrationLink("https://support.microsoft.com/en-us/edge/sign-in-to-sync-microsoft-edge-across-devices",window));
            var close=DatabaseButton(actions,"Fermer",99,()=>window.DialogResult=DialogResult.Cancel);window.CancelButton=close;
            window.FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
            ImpAppearance.Dialog(window);refresh();window.ShowDialog(this);
        }
    }
}
