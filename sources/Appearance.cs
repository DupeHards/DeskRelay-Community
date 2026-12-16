using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;

public static class ImpAppearance {
        static bool Dark { get { return ThemeSettings.Current != "Clair"; } }
    static bool Matrix { get { return ThemeSettings.Current == "Matrix"; } }
    public static Color Blue { get { return Matrix?Color.FromArgb(31,223,111):Dark?Color.FromArgb(86,197,232):Color.FromArgb(20,116,151); } }
    public static Color Ink { get { return Matrix?Color.FromArgb(224,255,232):Dark?Color.FromArgb(244,248,252):Color.FromArgb(18,39,55); } }
    public static Color Muted { get { return Matrix?Color.FromArgb(173,215,184):Dark?Color.FromArgb(193,207,222):Color.FromArgb(63,83,98); } }
    public static Color Background { get { return Matrix?Color.FromArgb(1,7,4):Dark?Color.FromArgb(10,16,24):Color.FromArgb(230,237,243); } }
    public static Color Surface { get { return Matrix?Color.FromArgb(9,22,14):Dark?Color.FromArgb(24,34,48):Color.White; } }
    public static Color Alternate { get { return Matrix?Color.FromArgb(18,42,26):Dark?Color.FromArgb(35,49,66):Color.FromArgb(236,244,250); } }
    public static Color Header { get { return Matrix?Color.FromArgb(28,64,40):Dark?Color.FromArgb(45,64,84):Color.FromArgb(214,229,240); } }
    public static Color Line { get { return Matrix?Color.FromArgb(83,141,101):Dark?Color.FromArgb(100,124,145):Color.FromArgb(110,132,148); } }
    public static Color Green { get { return Matrix?Blue:Color.FromArgb(143,184,66); } }
    public static Color Failure { get { return Dark?Color.FromArgb(255,143,150):Color.FromArgb(173,57,65); } }
    public static Color Warning { get { return Dark?Color.FromArgb(238,203,117):Color.FromArgb(145,103,24); } }
    public static Color Input { get { return Matrix?Color.FromArgb(3,12,7):Dark?Color.FromArgb(12,23,36):Color.White; } }
    public static Color Selection { get { return Matrix?Color.FromArgb(36,88,51):Dark?Color.FromArgb(43,78,112):Color.FromArgb(208,234,248); } }
    public static Color StrongLine { get { return Matrix?Color.FromArgb(113,215,149):Dark?Color.FromArgb(125,181,227):Color.FromArgb(46,92,125); } }
    static readonly System.Collections.Generic.HashSet<Control> strongRoots=new System.Collections.Generic.HashSet<Control>();
    internal static bool HasStrongOutline(Control control){
        return control is TextBoxBase||control is ComboBox||control is NumericUpDown||control is SplitContainer;
    }
    public static void StrongWorkspace(Control root) {
        if(strongRoots.Add(root)){
            root.Paint+=delegate(object sender,PaintEventArgs e){
                using(var pen=new Pen(StrongLine,2))foreach(Control control in root.Controls){
                    if(!control.Visible||!HasStrongOutline(control))continue;
                    var bounds=control.Bounds;bounds.Inflate(2,2);e.Graphics.DrawRectangle(pen,bounds.X,bounds.Y,bounds.Width-1,bounds.Height-1);
                }
            };
            root.Disposed+=delegate{strongRoots.Remove(root);};
        }
        foreach(Control control in root.Controls){
            var label=control as Label;
            if(label!=null){label.ForeColor=Ink;if(label.Font.Size<12&&!label.Font.Bold){var font=new Font("Segoe UI",label.Font.Size,FontStyle.Bold);label.Font=font;label.Disposed+=delegate{font.Dispose();};}}
            var button=control as Button;
            if(button!=null){button.BackColor=Matrix?Color.FromArgb(20,57,34):Dark?Color.FromArgb(39,62,87):Color.FromArgb(231,242,250);button.FlatAppearance.BorderColor=StrongLine;button.ForeColor=button.Text.StartsWith("Supprimer")?Failure:Ink;if(!button.Font.Bold)button.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);}
            if(control is TextBoxBase||control is ComboBox||control is NumericUpDown){control.BackColor=Matrix?Color.FromArgb(14,44,26):Dark?Color.FromArgb(29,47,67):Color.White;control.ForeColor=Ink;}
            StrongWorkspace(control);
        }
        root.Invalidate();
    }
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr handle,string application,string id);
    static bool DrawThemedRows(ListView list){return list.View==View.Details&&(list is ThemedDetailListView||Dark&&(list.CheckBoxes||list.Name=="KnowledgeList"||list.Name=="EquipmentList"));}
    public static void Rows(ListView list) { for(int i=0;i<list.Items.Count;i++){var row=list.Items[i];row.BackColor=i%2==0?Surface:Alternate;row.ForeColor=Ink;var printer=row.Tag as PrinterConfig;if(printer!=null){if(list.Columns.Count==4){string state=row.SubItems[3].Text;row.ForeColor=state.Contains("Injoignable")?Failure:state.Contains("Communicante")||state.Contains("SMB")?Color.FromArgb(76,192,135):Muted;}else row.ForeColor=CatalogReader.PrinterPendingReason(printer)==null?Ink:Muted;}} }
    public static void Apply(Control parent) {
        foreach(Control control in parent.Controls) {
            NativeTheme.Apply(control);
            if(!nativeHooks.Contains(control)) {
                nativeHooks.Add(control);
                control.HandleCreated+=delegate{NativeTheme.Apply(control);};
                control.Disposed+=delegate{nativeHooks.Remove(control);};
                var disabledButton=control as Button;
                if(disabledButton!=null)disabledButton.Paint+=delegate(object sender,PaintEventArgs e){
                    if(disabledButton.Enabled)return;
                    using(var brush=new SolidBrush(Surface))e.Graphics.FillRectangle(brush,disabledButton.ClientRectangle);
                    using(var pen=new Pen(Line))e.Graphics.DrawRectangle(pen,0,0,Math.Max(0,disabledButton.Width-1),Math.Max(0,disabledButton.Height-1));
                    TextRenderer.DrawText(e.Graphics,disabledButton.Text,disabledButton.Font,new Rectangle(4,2,Math.Max(0,disabledButton.Width-8),Math.Max(0,disabledButton.Height-4)),Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
                };
            }
            if(control is Button) {
                var button=(Button)control;button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderColor=Line;button.FlatAppearance.BorderSize=1;
                button.FlatAppearance.MouseOverBackColor=Header;button.FlatAppearance.MouseDownBackColor=Alternate;
                button.BackColor=Surface;button.ForeColor=Ink;button.Cursor=Cursors.Hand;button.Font=new Font("Segoe UI",9.5f);
                if(button.Text.StartsWith("Supprimer"))button.ForeColor=Failure;
                if(button.Text=="Installer la sélection"||button.Text=="Lancer le diagnostic"||button.Text=="Enregistrer"||button.Text=="Ouvrir le site")Primary(button);
            } else if(control is CheckBox) {
                var check=(CheckBox)control;check.UseVisualStyleBackColor=false;check.ForeColor=Ink;check.BackColor=Surface;check.Font=new Font("Segoe UI",9.5f);check.Invalidate();
            } else if(control is ListView) {
                var list=(ListView)control;list.GridLines=false;list.BorderStyle=BorderStyle.FixedSingle;list.HideSelection=false;list.BackColor=Surface;list.ForeColor=Ink;list.Font=new Font("Segoe UI",10);
                if(!Equals(list.Tag,"DeskRelay-theme")) {
                    list.Tag="DeskRelay-theme";list.OwnerDraw=true;
                    list.DrawColumnHeader+=delegate(object sender,DrawListViewColumnHeaderEventArgs e) { using(var brush=new SolidBrush(Header))e.Graphics.FillRectangle(brush,e.Bounds);using(var font=new Font("Segoe UI",9,FontStyle.Bold))TextRenderer.DrawText(e.Graphics,e.Header.Text,font,new Rectangle(e.Bounds.X+10,e.Bounds.Y,e.Bounds.Width-14,e.Bounds.Height),Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix); };
                    list.DrawItem+=delegate(object sender,DrawListViewItemEventArgs e){
                        e.DrawDefault=!DrawThemedRows(list);
                        if(!e.DrawDefault&&list is ThemedDetailListView)using(var brush=new SolidBrush(e.Item.Selected?Selection:e.Item.BackColor))e.Graphics.FillRectangle(brush,0,e.Bounds.Top,list.ClientSize.Width,e.Bounds.Height);
                    };
                    list.DrawSubItem+=delegate(object sender,DrawListViewSubItemEventArgs e){
                        if(!DrawThemedRows(list)){e.DrawDefault=true;return;}
                        var bounds=e.Bounds;int inset=6;
                        if(list is ThemedDetailListView&&e.ColumnIndex==0)bounds.Width=Math.Min(bounds.Width,list.Columns[0].Width);
                        using(var fill=new SolidBrush(e.Item.Selected?Selection:e.Item.BackColor))e.Graphics.FillRectangle(fill,bounds);
                        if(e.ColumnIndex==0&&list.CheckBoxes){
                            int x=bounds.Left+4,y=bounds.Top+(bounds.Height-13)/2;
                            using(var fill=new SolidBrush(Surface))e.Graphics.FillRectangle(fill,x,y,13,13);
                            using(var pen=new Pen(e.Item.Checked?Blue:Muted))e.Graphics.DrawRectangle(pen,x,y,12,12);
                            if(e.Item.Checked)using(var pen=new Pen(Blue,2))e.Graphics.DrawLines(pen,new[]{new Point(x+2,y+6),new Point(x+5,y+9),new Point(x+10,y+3)});
                            inset=23;
                        }
                        TextRenderer.DrawText(e.Graphics,e.SubItem.Text,list.Font,new Rectangle(bounds.Left+inset,bounds.Top,Math.Max(0,bounds.Width-inset-3),bounds.Height),e.Item.Selected&&list is ThemedDetailListView?Ink:e.Item.ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.PreserveGraphicsTranslateTransform);
                    };
                    list.HandleCreated+=delegate{NativeTheme.Apply(list);};
                    if(list.SmallImageList==null) { var height=new ImageList { ImageSize=new Size(1,28) };list.SmallImageList=height;list.Disposed+=delegate{height.Dispose();}; }
                }
                Rows(list);
            } else if(control is RichTextBox) {
                var report=(RichTextBox)control;report.BackColor=Input;report.ForeColor=Ink;var format=report.Tag as Action;if(format!=null)format();
            } else if(control is TextBox) {
                var input=(TextBox)control;input.BorderStyle=BorderStyle.FixedSingle;input.BackColor=Input;input.ForeColor=Ink;
            } else if(control is ComboBox) {control.BackColor=Input;control.ForeColor=Ink;}
            else if(control is ListBox){control.BackColor=Input;control.ForeColor=Ink;((ListBox)control).BorderStyle=BorderStyle.FixedSingle;control.Font=new Font("Segoe UI",10);}
            else if(control is NumericUpDown){control.BackColor=Input;control.ForeColor=Ink;}
            else if(control is Label){control.ForeColor=Ink;control.BackColor=Color.Transparent;}
            else if(control is TabPage || control is Panel){control.BackColor=control.Name=="PrinterWorkspace"?Background:Surface;}
            Apply(control);
        }
    }
    public static void Primary(Button button) {button.BackColor=Blue;button.ForeColor=Dark?Color.FromArgb(4,24,16):Color.White;button.FlatAppearance.BorderColor=Blue;button.FlatAppearance.MouseOverBackColor=Dark?(Matrix?Color.FromArgb(76,244,142):Color.FromArgb(114,215,244)):Color.FromArgb(16,98,131);button.FlatAppearance.MouseDownBackColor=Blue;button.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);}
    static readonly System.Collections.Generic.HashSet<Control> nativeHooks=new System.Collections.Generic.HashSet<Control>();
    public static void Dialog(Form window) {
        window.BackColor=Background;window.ForeColor=Ink;
        if(!nativeHooks.Contains(window)){nativeHooks.Add(window);window.HandleCreated+=delegate{NativeTheme.Apply(window);};window.Disposed+=delegate{nativeHooks.Remove(window);};}
        NativeTheme.Apply(window);Apply(window);
    }
    public static void Report(RichTextBox report) {
        var regular=new Font("Segoe UI",10);var strong=new Font("Segoe UI",10,FontStyle.Bold);report.Font=regular;
        Action format=delegate {
            report.SuspendLayout();int position=0;
            foreach(string line in report.Lines) {
                if(line.Length>0){report.Select(position,line.Length);bool heading=line.StartsWith("DIAGNOSTIC DeskRelay")||new[]{"CONNEXION RÉSEAU","CONFIGURATION WINDOWS SUR CE POSTE","IDENTIFICATION ET ÉTAT MATÉRIEL","IDENTIFICATION ET ÉTAT SNMP"}.Contains(line);report.SelectionFont=heading?strong:regular;report.SelectionColor=heading?Blue:line.Contains("injoignable")||line.Contains("diffèrent")||line.Contains("diffère")?Failure:line.Contains("indisponible")||line.Contains("sans réponse")?Warning:Ink;}
                position+=line.Length+1;
            }
            report.Select(0,0);report.ScrollToCaret();report.ResumeLayout();
        };
        report.Tag=format;report.TextChanged+=delegate{format();};
        report.Disposed+=delegate{regular.Dispose();strong.Dispose();};
    }
}
public partial class MainForm {
    void RefreshRows() {foreach(var list in new[]{printers,networkList,webList})ImpAppearance.Rows(list);}
    void Modernize(Label title,Label subtitle,PictureBox brand,Button help) {
        // Navigation partagée : un diagnostic unique reste accessible quel que soit l'onglet.
        foreach(TabPage page in tabs.TabPages)foreach(var button in page.Controls.OfType<Button>().Where(b=>b.Text=="Diagnostic").ToArray()){page.Controls.Remove(button);button.Dispose();}
        var diagnostic=new Button{Text="Diagnostic",Anchor=AnchorStyles.Top|AnchorStyles.Right};diagnostic.Click+=delegate{OpenDiagnostic(null,this);};Controls.Add(diagnostic);
        var groupLabel=new Label{Text="GROUPE / CABINET",AutoSize=true,Font=new Font("Segoe UI",9,FontStyle.Bold)};Controls.Add(groupLabel);
        var siteLabel=new Label{Text="SITE SÉLECTIONNÉ",AutoSize=true,Font=new Font("Segoe UI",9,FontStyle.Bold)};Controls.Add(siteLabel);
        var footer=new Label{Text="DeskRelay  •  Diagnostic réseau · Impression · Base de connaissances",AutoSize=true,Font=new Font("Segoe UI",8.5f),ForeColor=ImpAppearance.Muted};Controls.Add(footer);
        DoubleBuffered=true;
        var workspace=new ThemedWorkspace { Name="PrinterWorkspace",BackColor=ImpAppearance.Background };
        HandleCreated+=delegate{NativeTheme.Apply(this);};
        var rain=new MatrixRain();var animation=new System.Windows.Forms.Timer { Interval=85 };
        workspace.Paint+=delegate(object sender,PaintEventArgs e){using(var surface=new SolidBrush(ImpAppearance.Surface))e.Graphics.FillRectangle(surface,0,0,ClientSize.Width,102);if(ThemeSettings.Current=="Matrix")rain.Paint(e.Graphics,ClientSize);using(var brush=new SolidBrush(ImpAppearance.Blue))e.Graphics.FillRectangle(brush,0,0,ClientSize.Width,4);};
        animation.Tick+=delegate{
            if(ThemeSettings.Current!="Matrix"||!Visible||WindowState==FormWindowState.Minimized||running)return;
            if(navigationSurface!=null){navigationRain.Advance(navigationSurface.ClientSize);RefreshMatrixBackground(navigationSurface);}
            if(toolsWorkspace!=null)toolsRain.Advance(toolsWorkspace.ClientSize);
            if(AnimateMatrixWorkspace())return;
            foreach(var surface in new[]{networkScanWorkspace,migrationWorkspace,toolsWorkspace}){
                if(surface==null||!surface.Visible)continue;
                RefreshMatrixBackground(surface);
                return;
            }
            if(workspace.Visible){
                rain.Advance(workspace.ClientSize);workspace.Invalidate();brand.Invalidate();
                if(tabs.SelectedTab!=null)RefreshMatrixBackground(tabs.SelectedTab);
            }
        };
        EventHandler restyle=delegate {
            foreach(var window in Application.OpenForms.Cast<Form>().ToArray()){ImpAppearance.Dialog(window);window.Invalidate(true);}
            BackColor=ImpAppearance.Background;ForeColor=ImpAppearance.Ink;
            title.ForeColor=ImpAppearance.Ink;title.BackColor=subtitle.BackColor=ImpAppearance.Surface;ImpAppearance.Primary(diagnostic);
            RefreshRows();rain.Advance(ClientSize);animation.Enabled=ThemeSettings.Current=="Matrix"&&Visible&&WindowState!=FormWindowState.Minimized;Invalidate(true);
        };
        ThemeSettings.Changed+=restyle;
        VisibleChanged+=delegate{animation.Enabled=ThemeSettings.Current=="Matrix"&&Visible;};
        Resize+=delegate{animation.Enabled=ThemeSettings.Current=="Matrix"&&Visible&&WindowState!=FormWindowState.Minimized;};
        FormClosed+=delegate{ThemeSettings.Changed-=restyle;animation.Stop();animation.Dispose();rain.Dispose();};
        BackColor=ImpAppearance.Background;MinimumSize=new Size(1100,740);
        ImpAppearance.Apply(this);ImpAppearance.Primary(diagnostic);
        title.Font=new Font("Segoe UI",19,FontStyle.Bold);title.ForeColor=ImpAppearance.Ink;subtitle.Text="Diagnostic réseau · Impression · Base de connaissances";subtitle.ForeColor=ImpAppearance.Muted;
        tabs.DrawMode=TabDrawMode.OwnerDrawFixed;tabs.SizeMode=TabSizeMode.Fixed;tabs.ItemSize=new Size(185,44);tabs.Padding=new Point(16,10);
        tabs.DrawItem+=delegate(object sender,DrawItemEventArgs e){bool selected=e.Index==tabs.SelectedIndex;using(var brush=new SolidBrush(selected?ImpAppearance.Surface:ImpAppearance.Background))e.Graphics.FillRectangle(brush,e.Bounds);using(var font=new Font("Segoe UI",10,selected?FontStyle.Bold:FontStyle.Regular))TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,font,e.Bounds,selected?ImpAppearance.Blue:ImpAppearance.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);if(selected)using(var brush=new SolidBrush(ImpAppearance.Green))e.Graphics.FillRectangle(brush,e.Bounds.X+16,e.Bounds.Bottom-4,e.Bounds.Width-32,3);};
        int[] widths={310,145,290,85,110,80,300};for(int i=0;i<widths.Length;i++)printers.Columns[i].Width=widths[i];
        var statusIcons=new ImageList{ImageSize=new Size(20,28),ColorDepth=ColorDepth.Depth32Bit};
        foreach(var color in new[]{Color.FromArgb(153,165,174),Color.FromArgb(37,143,91),Color.FromArgb(190,63,69)}){var dot=new Bitmap(20,28);using(var graphics=Graphics.FromImage(dot))using(var brush=new SolidBrush(color)){graphics.Clear(Color.Transparent);graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;graphics.FillEllipse(brush,5,9,10,10);}statusIcons.Images.Add(dot);}
        var oldIcons=networkList.SmallImageList;networkList.SmallImageList=statusIcons;if(oldIcons!=null)oldIcons.Dispose();FormClosed+=delegate{statusIcons.Dispose();};
        Action layoutPages=delegate {
            foreach(TabPage page in tabs.TabPages){int w=page.ClientSize.Width,h=page.ClientSize.Height;var search=page.Controls.OfType<Button>().FirstOrDefault(b=>b.Text=="Rechercher dans la liste");if(search!=null)search.SetBounds(w-246,16,230,36);
                if(page==printers.Parent){selectAll.SetBounds(16,16,165,36);selectNone.SetBounds(193,16,145,36);discoverPrinters.SetBounds(350,16,230,36);printers.SetBounds(16,72,w-32,Math.Max(130,h-270));install.SetBounds(16,h-182,250,44);status.SetBounds(286,h-175,w-302,40);log.SetBounds(16,h-122,w-32,105);}
                else {var list=page==networkList.Parent?networkList:webList;list.SetBounds(16,72,w-32,Math.Max(120,h-128));foreach(var label in page.Controls.OfType<Label>()){if(label.Anchor.HasFlag(AnchorStyles.Bottom)){label.Location=new Point(16,h-39);if(list==networkList)label.Text="Vert : connexion disponible • Rouge : sans réponse • DYMO : disponibilité du PC hôte.";}else if(list==networkList){label.SetBounds(256,25,Math.Max(100,w-520),30);}else{label.AutoSize=true;label.Location=new Point(270,26);}}foreach(var button in page.Controls.OfType<Button>().Where(b=>b.Text!="Rechercher dans la liste"))button.SetBounds(16,16,230,36);}
            }
        };
        title.BackColor=subtitle.BackColor=ImpAppearance.Surface;
        workspace.BackColor=ImpAppearance.Background;
        var existing=Controls.Cast<Control>().ToArray();foreach(var control in existing)workspace.Controls.Add(control);Controls.Add(workspace);
        Action layout=delegate {workspace.SetBounds(190,0,ClientSize.Width-190,ClientSize.Height);int w=workspace.ClientSize.Width,h=workspace.ClientSize.Height;brand.SetBounds(14,18,162,78);title.Location=new Point(24,27);subtitle.Location=new Point(26,66);help.SetBounds(w-112,30,88,36);groupLabel.Location=new Point(24,114);groups.SetBounds(24,138,w-630,32);siteLabel.Location=new Point(24,178);sites.SetBounds(24,202,w-112,32);var magnifier=workspace.Controls.OfType<Button>().First(b=>b.AccessibleName=="Rechercher un site");magnifier.SetBounds(w-70,199,44,38);diagnostic.SetBounds(w-538,135,180,38);edit.SetBounds(w-346,135,160,38);reload.SetBounds(w-174,135,150,38);tabs.SetBounds(24,260,w-48,h-303);footer.Location=new Point(26,h-28);layoutPages();};
        tabs.Resize+=delegate{layoutPages();};Resize+=delegate{layout();};MinimumSize=new Size(1290,780);ClientSize=new Size(1370,880);layout();RefreshRows();BuildNetworkWorkspace(workspace,help,brand);
    }
}












