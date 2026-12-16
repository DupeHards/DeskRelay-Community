using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

public partial class MainForm {
    Action openApplicationSettings;
    void OpenSettings(){if(openApplicationSettings!=null)openApplicationSettings();}
    void BuildApplicationSettings(Panel navigation,Panel printerWorkspace){
        applicationSettingsWorkspace=new ThemedWorkspace{Name="ApplicationSettingsWorkspace",Visible=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
        applicationSettingsWorkspace.SetBounds(navigation.Right,0,ClientSize.Width-navigation.Right,ClientSize.Height);Controls.Add(applicationSettingsWorkspace);
        applicationSettingsWorkspace.Controls.Add(new Label{Text="Paramètres",Font=new Font("Segoe UI",22,FontStyle.Bold),AutoSize=true,Location=new Point(28,24)});
        applicationSettingsWorkspace.Controls.Add(new Label{Text="Préférences de l’application, enregistrées sur ce poste.",AutoSize=true,Location=new Point(28,76)});
        var appearance=new ThemedWorkspace{Location=new Point(28,124),Size=new Size(720,146),BorderStyle=BorderStyle.FixedSingle};
        appearance.Controls.Add(new Label{Text="Apparence",Font=new Font("Segoe UI",13,FontStyle.Bold),AutoSize=true,Location=new Point(16,16)});
        AddThemeChoice(appearance,62);applicationSettingsWorkspace.Controls.Add(appearance);
        var settings=navigation.Controls.OfType<Button>().Single(b=>b.Text=="Paramètres");
        openApplicationSettings=delegate{
            printerWorkspace.Hide();toolsWorkspace.Hide();knowledgeWorkspace.Hide();migrationWorkspace.Hide();networkScanWorkspace.Hide();maintenanceWorkspace.Hide();
            applicationSettingsWorkspace.Show();applicationSettingsWorkspace.BringToFront();navigation.BringToFront();ImpAppearance.Apply(navigation);ImpAppearance.Primary(settings);
        };
        var previous=switchWorkspace;switchWorkspace=delegate(bool tools){applicationSettingsWorkspace.Hide();previous(tools);};
        var previousKnowledge=openKnowledge;openKnowledge=delegate{applicationSettingsWorkspace.Hide();previousKnowledge();};
        foreach(var item in navigation.Controls.OfType<Button>().Where(b=>b.Name=="NetworkScanNavigation"||b.Name=="MigrationNavigation"||b.Name=="MaintenanceNavigation"))item.Click+=delegate{applicationSettingsWorkspace.Hide();};
        EventHandler theme=delegate{
            applicationSettingsWorkspace.BackColor=ImpAppearance.Surface;ImpAppearance.Apply(applicationSettingsWorkspace);ImpAppearance.StrongWorkspace(applicationSettingsWorkspace);
            if(applicationSettingsWorkspace.Visible){ImpAppearance.Apply(navigation);ImpAppearance.Primary(settings);}
        };
        ThemeSettings.Changed+=theme;applicationSettingsWorkspace.Disposed+=delegate{ThemeSettings.Changed-=theme;};theme(null,EventArgs.Empty);
    }

    void OpenDatabaseMerge(Action reload){
        if(running){MessageBox.Show(this,"Attendez la fin de l’installation des imprimantes avant de fusionner les bases.","Fusion de bases");return;}
        using(var pick=new OpenFileDialog{Title="Sélectionner les bases à fusionner",Filter="Base complète DeskRelay (*.json)|*.json",Multiselect=true}){
            if(pick.ShowDialog(this)!=DialogResult.OK)return;
            try{
                var plan=new DatabaseMerge(root,pick.FileNames);
                if(!PreviewDatabaseMerge(plan))return;
                string backup=plan.Commit(root);
                LoadCatalog();reload();
                MessageBox.Show(this,"Fusion enregistrée.\r\n\r\n"+plan.Summary+"\r\n\r\nSauvegarde de la base avant fusion :\r\n"+backup,"Fusion de bases",MessageBoxButtons.OK,MessageBoxIcon.Information);
            }catch(Exception ex){SettingsError(ex);}
        }
    }

    bool PreviewDatabaseMerge(DatabaseMerge plan){
        using(var window=new Form{Text="Aperçu de la fusion",ClientSize=new Size(820,480),MinimumSize=new Size(750,415),StartPosition=FormStartPosition.CenterParent,Font=Font,MinimizeBox=false}){
            var layout=DatabaseTable(window,48,74,-1,43);
            layout.Controls.Add(DatabaseLabel(plan.Summary),0,0);
            layout.Controls.Add(new Label{Text="En cas de conflit, la version de la base active est prioritaire, puis celle du premier fichier affiché qui contient cette fiche. Une sauvegarde datée est créée avant d’appliquer les ajouts.",Dock=DockStyle.Fill,Padding=new Padding(0,6,0,0)},0,1);
            var report=new TextBox{Name="MergeReport",Text=plan.Report,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Both,WordWrap=false,Dock=DockStyle.Fill};
            layout.Controls.Add(report,0,2);
            var actions=DatabaseRow();actions.FlowDirection=FlowDirection.RightToLeft;layout.Controls.Add(actions,0,3);
            var cancel=DatabaseButton(actions,plan.HasChanges?"Annuler":"Fermer",120,()=>window.DialogResult=DialogResult.Cancel);
            var apply=DatabaseButton(actions,"Appliquer la fusion",183,()=>window.DialogResult=DialogResult.OK);
            apply.Enabled=plan.HasChanges;window.CancelButton=cancel;window.ActiveControl=cancel;
            ImpAppearance.Dialog(window);
            return window.ShowDialog(this)==DialogResult.OK;
        }
    }

    void BuildDatabaseTransfer(TabPage page,Action reload){
        var panel=new BufferedFlowPanel{Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(18,12,12,8)};
        page.Controls.Add(panel);
        var tips=new ToolTip{InitialDelay=400,ReshowDelay=100,AutoPopDelay=12000,ShowAlways=true};
        page.Disposed+=delegate{tips.Dispose();};
        Func<FlowLayoutPanel,string,int,string,Action,Button> transferButton=(row,title,width,description,click)=>{
            var button=DatabaseButton(row,title,width,click);
            tips.SetToolTip(button,description);button.AccessibleDescription=description;
            return button;
        };
        Func<string,FlowLayoutPanel> section=title=>{
            panel.Controls.Add(new Label{Text=title,AutoSize=true,Font=new Font("Segoe UI",12,FontStyle.Bold),Margin=new Padding(0,10,0,8)});
            var row=DatabaseRow();row.Dock=DockStyle.None;row.Width=860;row.Height=45;panel.Controls.Add(row);return row;
        };
        var complete=section("Base complète · JSON");
        transferButton(complete,"Sauvegarder la base",220,"Crée une copie complète de la base active dans un fichier JSON. La base active reste disponible.",()=>{
            using(var pick=new SaveFileDialog{Filter="Base complète DeskRelay (*.json)|*.json",FileName="DeskRelay-sauvegarde.json"})if(pick.ShowDialog(this)==DialogResult.OK)try{
                CheckDatabaseExport(pick.FileName);var data=UnifiedStore.Load(root);
                File.WriteAllText(pick.FileName,new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=32*1024*1024}.Serialize(data),new UTF8Encoding(false));
                MessageBox.Show(this,"Sauvegarde complète enregistrée.","Base de données");
            }catch(Exception ex){SettingsError(ex);}
        });
        transferButton(complete,"Restaurer la base",220,"Remplace la base active par la sauvegarde JSON sélectionnée après confirmation. L’ancienne base est conservée en .bak.",()=>{
            if(running)return;using(var pick=new OpenFileDialog{Filter="Base complète DeskRelay (*.json)|*.json"})if(pick.ShowDialog(this)==DialogResult.OK)try{
                var data=UnifiedStore.ReadPortable(pick.FileName);
                if(!DatabaseConfirm("Remplacer toute la base par "+data.Catalog.sites.Count+" site(s) et "+data.Knowledge.Count+" fiche(s) ? La base précédente sera conservée en .bak.","Restaurer la base"))return;
                UnifiedStore.Restore(root,data);LoadCatalog();reload();
            }catch(Exception ex){SettingsError(ex);}
        });
        transferButton(complete,"Fusionner des bases…",220,"Affiche les ajouts et conflits de plusieurs bases JSON. Après validation, ajoute les nouvelles données et conserve les versions déjà présentes en cas de conflit.",()=>OpenDatabaseMerge(reload)).Name="MergeDatabases";
        panel.Controls.Add(DatabaseLabel("La sauvegarde complète inclut les groupes, les sites, les imprimantes, les autres équipements et les procédures."));
        var csv=section("Fiches d’équipements et de procédures · CSV");
        transferButton(csv,"Importer des fiches",180,"Ouvre un CSV et permet de choisir les fiches d’équipement et de procédure à importer. Les remplacements demandent confirmation.",()=>{if(running)return;OpenKnowledgeTransfer(true);reload();});
        transferButton(csv,"Exporter en CSV",165,"Permet de filtrer et de sélectionner les fiches à exporter dans un CSV lisible dans Excel.",()=>OpenKnowledgeTransfer(false));
        transferButton(csv,"Enregistrer le modèle CSV",212,"Enregistre un CSV vide avec les en-têtes attendus pour préparer un import.",()=>{
            using(var pick=new SaveFileDialog{Filter="CSV UTF-8 (*.csv)|*.csv",FileName="Modele-DeskRelay.csv"})if(pick.ShowDialog(this)==DialogResult.OK)try{
                CheckDatabaseExport(pick.FileName);File.WriteAllText(pick.FileName,KnowledgeTransfer.Csv(new KnowledgeEntry[0]),new UTF8Encoding(true));
            }catch(Exception ex){SettingsError(ex);}
        });
        transferButton(csv,"Formats et aide",135,"Affiche les colonnes attendues, le séparateur et les règles de préparation d’un CSV.",KnowledgeTransferHelp);
        var legacy=section("Ancien format des sites et imprimantes · TXT");
        transferButton(legacy,"Importer une configuration",240,"Remplace les groupes, sites et imprimantes par ceux de l’ancien fichier TXT. Les fiches sont conservées et certains liens peuvent être à réassocier.",()=>{
            if(running)return;using(var pick=new OpenFileDialog{Filter="Configuration DeskRelay (*.txt)|*.txt"})if(pick.ShowDialog(this)==DialogResult.OK)try{
                var incoming=CatalogReader.ReadCatalog(pick.FileName);
                if(!DatabaseConfirm("Remplacer les groupes, sites et imprimantes par la configuration sélectionnée ("+incoming.sites.Count+" site(s)) ? Les fiches restent dans la base, mais certains liens peuvent être à réassocier.","Importer la configuration"))return;
                UnifiedStore.SaveCatalog(root,incoming,catalog);LoadCatalog();reload();
            }catch(Exception ex){SettingsError(ex);}
        });
        transferButton(legacy,"Exporter sites et imprimantes",257,"Exporte les groupes, sites et imprimantes au format TXT historique.",()=>{
            if(catalog==null)return;using(var pick=new SaveFileDialog{Filter="Configuration DeskRelay (*.txt)|*.txt",FileName="sites-DeskRelay.txt"})if(pick.ShowDialog(this)==DialogResult.OK)try{
                CheckDatabaseExport(pick.FileName);SettingsStore.Save(catalog,pick.FileName);MessageBox.Show(this,"Configuration exportée.","Base de données");
            }catch(Exception ex){SettingsError(ex);}
        });
        var reset=section("Réinitialisation");
        transferButton(reset,"Vider toute la base…",204,"Réinitialise la base DeskRelay après confirmation et conserve une sauvegarde datée. Les imprimantes installées dans Windows restent en place.",()=>{
            if(running)return;
            using(var confirm=new Form{Text="Réinitialiser la base de données",ClientSize=new Size(640,230),StartPosition=FormStartPosition.CenterParent,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
                var message=new Label{Text="Cette action efface les groupes, sites, équipements et procédures d’DeskRelay. Une sauvegarde datée sera conservée. Les imprimantes Windows ne sont pas désinstallées.\r\n\r\nSaisissez RESET pour confirmer.",Bounds=new Rectangle(16,16,608,100)};
                var input=new TextBox{Name="ResetConfirmation",Bounds=new Rectangle(16,119,608,29)};
                var apply=new Button{Text="Vider la base",Enabled=false,Bounds=new Rectangle(282,177,160,36)};
                var cancel=new Button{Text="Annuler",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(454,177,170,36)};
                input.TextChanged+=delegate{apply.Enabled=input.Text=="RESET";};string backup=null;
                apply.Click+=delegate{if(input.Text!="RESET")return;try{backup=UnifiedStore.Reset(root);confirm.DialogResult=DialogResult.OK;}catch(Exception ex){SettingsError(ex);}};
                confirm.Controls.AddRange(new Control[]{message,input,apply,cancel});confirm.CancelButton=cancel;ImpAppearance.Dialog(confirm);
                if(confirm.ShowDialog(this)!=DialogResult.OK)return;LoadCatalog();reload();
                MessageBox.Show(this,"La base est vide."+(backup==null?"":"\r\n\r\nSauvegarde : "+backup),"Base de données");
            }
        });
        panel.Controls.Add(DatabaseLabel("À utiliser pour repartir d’une base vide. Une copie datée est conservée."));
    }
    void CheckDatabaseExport(string path){
        if(new[]{UnifiedStore.DataPath(root),UnifiedStore.DataPath(root)+".bak",Path.Combine(root,"sites.txt")}.Any(file=>String.Equals(Path.GetFullPath(path),Path.GetFullPath(file),StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Choisissez un autre fichier que la base active ou sa sauvegarde.");
    }
}
