using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

public static class SearchTools {
    public static bool Contains(string value,string query) {
        return CultureInfo.GetCultureInfo("fr-FR").CompareInfo.IndexOf(value ?? "",query ?? "",CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)>=0;
    }
    public static int[] Matches(ListView list,string query) {
        if(String.IsNullOrWhiteSpace(query)) return new int[0];
        return list.Items.Cast<ListViewItem>().Where(row=>row.SubItems.Cast<ListViewItem.ListViewSubItem>().Any(cell=>Contains(cell.Text,query.Trim()))).Select(row=>row.Index).ToArray();
    }
}
public partial class MainForm {
    void BuildSearch(TabPage installPage,TabPage statusPage,TabPage webPage,Label webHint) {
        sites.Width = 600;
        var siteSearch = new Button { Anchor = AnchorStyles.Top | AnchorStyles.Right, AccessibleName = "Rechercher un site", AccessibleDescription = "Ouvrir la recherche de sites" };
        siteSearch.SetBounds(638,99,48,34);
        siteSearch.Paint += delegate(object sender,PaintEventArgs e) { using(var pen=new Pen(ImpAppearance.Blue,2)) { e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; e.Graphics.DrawEllipse(pen,14,7,13,13); e.Graphics.DrawLine(pen,25,18,33,26); } };
        siteSearch.Click += delegate { OpenSiteSearch(this); };
        Controls.Add(siteSearch);
        var tips = new ToolTip(); tips.SetToolTip(siteSearch,"Rechercher un site"); FormClosed += delegate { tips.Dispose(); };
        AddSearchButton(installPage,printers,400,0);
        AddSearchButton(statusPage,networkList,714,12);
        networkSummary.Width=465;
        webHint.Text="Double-cliquez sur une imprimante pour l'ouvrir.";
        AddSearchButton(webPage,webList,714,12);
        AddDiagnosticButton(installPage,printers,650,0);
        AddDiagnosticButton(statusPage,networkList,574,12);
        networkSummary.Width=325;
        AddDiagnosticButton(webPage,webList,574,12);
        webHint.Text="Double-cliquez pour ouvrir.";
        KeyPreview=true;
        KeyDown += delegate(object sender,KeyEventArgs e) {
            if(e.Control && e.KeyCode==Keys.F) {
                e.SuppressKeyPress=true;
                if(knowledgeWorkspace!=null&&knowledgeWorkspace.Visible){knowledgeWorkspace.Controls.Find("KnowledgeSearch",true)[0].Focus();return;}
                if(toolsWorkspace!=null&&toolsWorkspace.Visible){toolTarget.Focus();toolTarget.SelectAll();return;}
                OpenListSearch(tabs.SelectedIndex==1?networkList:tabs.SelectedIndex==2?webList:printers);
            }
        };
    }
    void AddSearchButton(Control parent,ListView list,int x,int y) {
        var button=new Button { Text="Rechercher dans la liste",Anchor=AnchorStyles.Top|AnchorStyles.Right };
        button.SetBounds(x,y,230,34); parent.Controls.Add(button);
        button.Click+=delegate { OpenListSearch(list); };
        list.HideSelection=false;
    }
    void OpenListSearch(ListView list) {
        var owner=list.FindForm() ?? this;
        using(var dialog=new Form { Text="Rechercher dans la liste",ClientSize=new Size(560,180),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false }) {
            var caption=new Label { Text="Nom, adresse IP, pilote, bac ou autre information affichée :",AutoSize=true,Location=new Point(16,14) };
            var input=new TextBox(); input.SetBounds(16,42,526,30);
            var count=new Label { AutoSize=true,Location=new Point(16,86) };
            var next=new Button { Text="Résultat suivant" }; next.SetBounds(226,125,160,34);
            var close=new Button { Text="Fermer",DialogResult=DialogResult.Cancel }; close.SetBounds(396,125,145,34);
            int cursor=-1;
            Action<bool> locate=delegate(bool advance) {
                var matches=SearchTools.Matches(list,input.Text);
                next.Enabled=matches.Length>0;
                if(matches.Length==0) { count.Text=String.IsNullOrWhiteSpace(input.Text)?"Saisissez un mot ou une adresse IP.":"Aucun résultat dans ce site."; cursor=-1; return; }
                cursor=advance?(cursor+1)%matches.Length:0;
                foreach(ListViewItem row in list.Items) row.Selected=false;
                var found=list.Items[matches[cursor]]; found.Selected=true; found.Focused=true; found.EnsureVisible();
                count.Text="Résultat "+(cursor+1)+" / "+matches.Length+" — "+found.Text;
                count.AutoSize=false; count.Width=526; count.Height=32; count.AutoEllipsis=true;
            };
            input.TextChanged+=delegate { locate(false); };
            next.Click+=delegate { locate(true); };
            dialog.KeyPreview=true;
            dialog.KeyDown+=delegate(object sender,KeyEventArgs e) { if(e.KeyCode==Keys.F3) { e.SuppressKeyPress=true; locate(true); } };
            dialog.Controls.AddRange(new Control[]{caption,input,count,next,close}); dialog.AcceptButton=next; dialog.CancelButton=close;
            locate(false); dialog.Shown+=delegate { input.Focus(); };
            ImpAppearance.Dialog(dialog);dialog.ShowDialog(owner);
        }
    }
    void OpenSiteSearch(IWin32Window owner) {
        using(var dialog=new Form { Text="Rechercher un site — "+Convert.ToString(groups.SelectedItem),ClientSize=new Size(500,380),Font=Font,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog }) {
            var input=new TextBox(); input.SetBounds(16,16,468,30);
            var results=new ListBox(); results.SetBounds(16,60,468,240);
            var count=new Label { AutoSize=true,Location=new Point(16,323) };
            var open=new Button { Text="Ouvrir le site" }; open.SetBounds(190,326,145,34);
            var close=new Button { Text="Annuler",DialogResult=DialogResult.Cancel }; close.SetBounds(345,326,140,34);
            Action filter=delegate { results.Items.Clear(); foreach(var item in sites.Items) if(SearchTools.Contains(item.ToString(),input.Text.Trim())) results.Items.Add(item); open.Enabled=results.Items.Count>0; if(results.Items.Count>0) results.SelectedIndex=0; count.Text=results.Items.Count+" site(s)"; };
            Action select=delegate { if(results.SelectedItem==null)return; sites.SelectedItem=results.SelectedItem; dialog.DialogResult=DialogResult.OK; };
            input.TextChanged+=delegate { filter(); }; open.Click+=delegate { select(); }; results.DoubleClick+=delegate { select(); };
            dialog.Controls.AddRange(new Control[]{input,results,count,open,close}); dialog.AcceptButton=open; dialog.CancelButton=close; filter();
            dialog.Shown+=delegate { input.Focus(); }; ImpAppearance.Dialog(dialog);dialog.ShowDialog(owner);
        }
    }
}
