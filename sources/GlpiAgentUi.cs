using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

public partial class MainForm {
    Panel glpiWorkspace,helpWorkspace;
    Action openHelp;
    bool glpiBusy;
    void HideProductWorkspaces(Panel printing){
        foreach(var area in new[]{printing,toolsWorkspace,knowledgeWorkspace,migrationWorkspace,networkScanWorkspace,maintenanceWorkspace,applicationSettingsWorkspace,glpiWorkspace,helpWorkspace,auditWorkspace})if(area!=null)area.Hide();
    }
    Panel ProductWorkspace(Panel navigation,string name){
        var panel=new ThemedWorkspace{Name=name,Visible=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
        panel.SetBounds(navigation.Right,0,ClientSize.Width-navigation.Right,ClientSize.Height);Controls.Add(panel);return panel;
    }
    void ActivateProductWorkspace(Panel panel,Panel navigation,Button button){
        panel.Show();panel.BringToFront();navigation.BringToFront();ImpAppearance.Apply(navigation);ImpAppearance.Primary(button);
    }
    void BuildAgentWorkspace(Panel navigation,Panel printing){
        var button=new Button{Name="GlpiNavigation",Text="Agent GLPI",Bounds=new Rectangle(14,396,162,44)};
        navigation.Controls.Add(button);
        glpiWorkspace=ProductWorkspace(navigation,"GlpiWorkspace");
        var layout=DatabaseTable(glpiWorkspace,51,33,45,45,45,44,-1,36);
        layout.Controls.Add(new Label{Text="Agent GLPI",AutoSize=true,Font=new Font("Segoe UI",22,FontStyle.Bold)},0,0);
        layout.Controls.Add(DatabaseLabel("Vérifiez ou déployez l’agent sur les fiches Poste Windows de la base."),0,1);
        var scope=DatabaseRow();layout.Controls.Add(scope,0,2);
        var group=new ThemedComboBox{Name="GlpiGroup",DropDownStyle=ComboBoxStyle.DropDownList,Width=270};
        var site=new ThemedComboBox{Name="GlpiSite",DropDownStyle=ComboBoxStyle.DropDownList,Width=275};
        scope.Controls.AddRange(new Control[]{DatabaseLabel("Groupe / cabinet"),group,DatabaseLabel("Site"),site});
        var installOptions=DatabaseRow();layout.Controls.Add(installOptions,0,3);
        var tagLabel=DatabaseLabel("");installOptions.Controls.Add(tagLabel);
        var packageRow=DatabaseRow();layout.Controls.Add(packageRow,0,4);
        var remote=new ThemedCheckBox{Text="Déployer sur les postes distants cochés",AutoSize=true,Margin=new Padding(0,3,12,0)};
        var https=new ThemedCheckBox{Text="WinRM HTTPS",AutoSize=true,Margin=new Padding(5,3,5,0),Enabled=false};
        packageRow.Controls.Add(remote);packageRow.Controls.Add(https);
        var actions=DatabaseRow();layout.Controls.Add(actions,0,5);
        var list=DatabaseList("GlpiTargets",new[]{"Poste","Adresse","Site","État agent","Version","Résultat / détail"},new[]{143,153,118,188,80,560});
        list.CheckBoxes=true;list.ShowItemToolTips=true;layout.Controls.Add(list,0,6);
        var status=DatabaseLabel("");layout.Controls.Add(status,0,7);
        var results=new Dictionary<string,GlpiResult>(StringComparer.OrdinalIgnoreCase);
        bool binding=false,stop=false,available=false;
        Func<string,string> siteTag=name=>{
            var entries=knowledgeStore.Entries.Where(r=>r.Kind=="Equipment"&&r.Category=="Agent GLPI"&&r.Group==(string)group.SelectedItem&&r.Site==name).ToList();
            if(entries.Count!=1)throw new InvalidOperationException("Il faut exactement une fiche Agent GLPI pour "+name+".");
            return GlpiAgentEngine.Tag(entries[0].Address);
        };
        Action show=delegate{
            if(binding)return;var checks=new HashSet<string>(list.CheckedItems.Cast<ListViewItem>().Select(i=>((KnowledgeEntry)i.Tag).Id));list.BeginUpdate();try{
                list.Items.Clear();
                if(available&&!remote.Checked&&site.SelectedIndex>0){
                    var local=new KnowledgeEntry{Id="localhost",Address="localhost",Site=(string)site.SelectedItem,Title=Environment.MachineName+" (ce PC)"};
                    GlpiResult result;results.TryGetValue("localhost|localhost",out result);
                    list.Items.Add(new ListViewItem(new[]{local.Title,local.Address,local.Site,result==null?"Non contrôlé":result.State,result==null?"":result.Version??"",result==null?"":result.Detail??""}){Tag=local});
                }
                if(available&&remote.Checked&&group.SelectedIndex>=0)foreach(var row in knowledgeStore.Entries.Where(r=>r.Kind=="Equipment"&&r.Category=="Poste Windows"&&r.Group==(string)group.SelectedItem&&(site.SelectedIndex<=0||r.Site==(string)site.SelectedItem)&&catalog!=null&&catalog.sites.Any(s=>s.group==r.Group&&s.name==r.Site)).OrderBy(r=>r.Site).ThenBy(r=>r.Title)){
                    GlpiResult result;results.TryGetValue(row.Id+"|"+row.Address,out result);
                    list.Items.Add(new ListViewItem(new[]{row.Title,row.Address,row.Site,result==null?"Non contrôlé":result.State,result==null?"":result.Version??"",result==null?"":result.Detail??""}){Tag=row,Checked=checks.Contains(row.Id),ToolTipText=result==null?"":result.Detail});
                }
            }finally{list.EndUpdate();}
            list.CheckBoxes=remote.Checked;
            list.EmptyMessage=!available?"La base ne peut pas être lue.":remote.Checked?"Aucun poste distant déclaré dans ce périmètre.":"Sélectionnez un site pour ce PC.";
            if(site.SelectedIndex<=0)tagLabel.Text="Choisissez un site pour ce PC. En mode distant, chaque poste utilise le tag de son site.";
            else try{tagLabel.Text="Tag du site : "+siteTag((string)site.SelectedItem);}catch(ArgumentException){tagLabel.Text="Tag du site invalide.";}catch(InvalidOperationException){tagLabel.Text="Renseignez une fiche Agent GLPI pour ce site dans Base de données > Équipements.";}
            status.Text=remote.Checked?list.Items.Count+" poste(s). Cochez les cibles à traiter.":"Cible : ce PC. Le tag est repris du site choisi.";ImpAppearance.Rows(list);
        };
        Action<string> fillSites=previous=>{
            site.Items.Clear();site.Items.Add("Tous les sites du groupe");
            if(catalog!=null&&group.SelectedIndex>=0)site.Items.AddRange(catalog.sites.Where(s=>s.group==(string)group.SelectedItem).Select(s=>(object)s.name).ToArray());
            site.SelectedItem=previous;if(site.SelectedIndex<0)site.SelectedIndex=0;
        };
        Action refresh=delegate{
            if(glpiBusy)return;available=false;
            try{knowledgeStore.Load();available=catalog!=null;}catch(Exception ex){SettingsError(ex);}
            string oldGroup=group.SelectedItem as string,oldSite=site.SelectedItem as string;binding=true;group.Items.Clear();
            if(catalog!=null)group.Items.AddRange(catalog.groups.Cast<object>().ToArray());
            group.SelectedItem=oldGroup??groups.SelectedItem;if(group.SelectedIndex<0&&group.Items.Count>0)group.SelectedIndex=0;fillSites(oldSite);binding=false;show();
        };
        group.SelectedIndexChanged+=delegate{if(binding)return;binding=true;fillSites(null);binding=false;show();};
        site.SelectedIndexChanged+=delegate{show();};remote.CheckedChanged+=delegate{https.Enabled=remote.Checked;show();};
        Button stopButton=null;
        Func<bool,Task> run=async install=>{
            if(glpiBusy||!available)return;
            var targets=(remote.Checked?list.CheckedItems.Cast<ListViewItem>():list.Items.Cast<ListViewItem>()).ToArray();
            if(targets.Length==0){MessageBox.Show(this,remote.Checked?"Cochez les postes à traiter.":"Choisissez le site de ce PC.","Agent GLPI");return;}
            bool ssl=remote.Checked&&https.Checked;
            var scripts=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            var tags=new Dictionary<string,string>(StringComparer.Ordinal);
            if(install)try{
                WindowsMaintenance.RequireAdmin();knowledgeStore.Load();
                foreach(var item in targets){
                    var row=(KnowledgeEntry)item.Tag;
                    GlpiAgentEngine.Target(row.Address);
                    if(remote.Checked&&!knowledgeStore.Entries.Any(r=>r.Id==row.Id&&r.Group==row.Group&&r.Site==row.Site&&r.Address==row.Address&&r.Kind=="Equipment"&&r.Category=="Poste Windows"))
                        throw new InvalidOperationException("La fiche de "+row.Title+" a changé. Actualisez les postes avant de relancer.");
                    if(scripts.ContainsKey(row.Site))continue;
                    string tag=siteTag(row.Site);scripts.Add(row.Site,GlpiAgentEngine.SiteScript(tag));tags.Add(row.Site,tag);
                }
                string preview=String.Join("\r\n",tags.Take(12).Select(p=>p.Key+" → "+p.Value));
                string targetPreview=remote.Checked?"\r\n\r\n"+String.Join("\r\n",targets.Take(8).Select(item=>item.Text+" ("+((KnowledgeEntry)item.Tag).Address+")"))+(targets.Length>8?"\r\n…":""):"";
                if(!DatabaseConfirm("Installer GLPI Agent sur "+(remote.Checked?targets.Length+" poste(s) distant(s) cochés":"ce PC")+" ?\r\nGroupe : "+group.Text+"\r\n\r\n"+preview+(tags.Count>12?"\r\n…":"")+targetPreview+"\r\n\r\nLe script peut retirer FusionInventory et ajouter une exception au pare-feu. Un GLPI Agent déjà présent sera laissé en place.","Confirmer l’installation GLPI"))return;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Agent GLPI");return;}
            glpiBusy=true;stop=false;scope.Enabled=installOptions.Enabled=packageRow.Enabled=list.Enabled=false;
            foreach(Control control in actions.Controls)control.Enabled=control==stopButton;
            try{
                int done=0;
                foreach(var item in targets){
                    if(stop)break;var row=(KnowledgeEntry)item.Tag;status.Text=(done+1)+" / "+targets.Length+" — "+row.Title+(install?" : déploiement":" : vérification");
                    GlpiResult result;
                    try{result=await GlpiAgentEngine.Run(row.Address,ssl,install?scripts[row.Site]:null);}
                    catch(Exception ex){result=new GlpiResult{State=install?"Résultat à vérifier":"Non vérifiable",Detail=ex.GetBaseException().Message};}
                    results[row.Id+"|"+row.Address]=result;item.SubItems[3].Text=result.State;item.SubItems[4].Text=result.Version??"";item.SubItems[5].Text=result.Detail??"";item.ToolTipText=result.Detail??"";done++;
                }
                status.Text=done+" / "+targets.Length+" poste(s) traité(s). "+(stop?"Lot arrêté.":"Consultez les résultats par poste.");
            }catch(Exception ex){status.Text="Opération non terminée.";MessageBox.Show(this,ex.GetBaseException().Message,"Agent GLPI");}
            finally{glpiBusy=false;scope.Enabled=installOptions.Enabled=packageRow.Enabled=list.Enabled=true;foreach(Control control in actions.Controls)control.Enabled=control!=stopButton;}
        };
        DatabaseButton(actions,"Actualiser les postes",162,refresh);
        DatabaseButton(actions,"Tout cocher",111,()=>{foreach(ListViewItem i in list.Items)i.Checked=true;});
        DatabaseButton(actions,"Tout décocher",112,()=>{foreach(ListViewItem i in list.Items)i.Checked=false;});
        DatabaseButton(actions,"Vérifier la présence",160,async ()=>await run(false));
        DatabaseButton(actions,"Installer",112,async ()=>await run(true));
        stopButton=DatabaseButton(actions,"Arrêter le lot",112,()=>{stop=true;stopButton.Enabled=false;status.Text="Arrêt demandé après le poste en cours.";});stopButton.Enabled=false;
        list.DoubleClick+=delegate{if(list.SelectedItems.Count!=1)return;var i=list.SelectedItems[0];MessageBox.Show(this,i.Text+" — "+i.SubItems[1].Text+"\r\n\r\n"+i.SubItems[3].Text+"\r\n"+i.SubItems[5].Text,"Agent GLPI");};
        button.Click+=delegate{HideProductWorkspaces(printing);ActivateProductWorkspace(glpiWorkspace,navigation,button);refresh();};
        EventHandler theme=delegate{ImpAppearance.Apply(glpiWorkspace);ImpAppearance.StrongWorkspace(glpiWorkspace);if(glpiWorkspace.Visible){ImpAppearance.Apply(navigation);ImpAppearance.Primary(button);}};
        ThemeSettings.Changed+=theme;glpiWorkspace.Disposed+=delegate{ThemeSettings.Changed-=theme;};theme(null,EventArgs.Empty);
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(glpiBusy){e.Cancel=true;stop=true;MessageBox.Show(this,"Le lot sera arrêté après le poste en cours. Attendez la fin avant de fermer DeskRelay.","Agent GLPI");}};
    }
}
