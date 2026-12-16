using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;

public static class NativeTheme {
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h,string app,string id);
    [DllImport("uxtheme.dll",EntryPoint="#133")] static extern bool AllowDarkModeForWindow(IntPtr h,bool allow);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attribute,ref int value,int size);
    public static void Apply(Control control) {
        if(!control.IsHandleCreated)return;
        bool dark=ThemeSettings.Current!="Clair";
        try { AllowDarkModeForWindow(control.Handle,dark); }catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
        string theme=dark?"DarkMode_Explorer":"Explorer";
        if(control is ListView||control is TextBoxBase||control is ComboBox)SetWindowTheme(control.Handle,theme,null);
        if(control is Form){int value=dark?1:0;try{
            if(DwmSetWindowAttribute(control.Handle,20,ref value,4)!=0)DwmSetWindowAttribute(control.Handle,19,ref value,4);
            Color background=ImpAppearance.Background,foreground=ImpAppearance.Ink;
            int caption=dark?background.R|(background.G<<8)|(background.B<<16):-1;
            int text=dark?foreground.R|(foreground.G<<8)|(foreground.B<<16):-1;
            DwmSetWindowAttribute(control.Handle,35,ref caption,4);DwmSetWindowAttribute(control.Handle,36,ref text,4);
        }catch(DllNotFoundException){}}
    }
}
public class ThemedWorkspace : Panel { public ThemedWorkspace(){DoubleBuffered=true;} }
internal sealed class BufferedGrid : TableLayoutPanel { public BufferedGrid(){DoubleBuffered=true;} }
internal sealed class BufferedFlowPanel : FlowLayoutPanel { public BufferedFlowPanel(){DoubleBuffered=true;} }
internal sealed class BufferedTabPage : TabPage { public BufferedTabPage(string text):base(text){DoubleBuffered=true;} }
public class ThemedCheckBox : CheckBox {
    public ThemedCheckBox(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Opaque,true);UseVisualStyleBackColor=false;}
    int GlyphSize { get{return Math.Max(13,Math.Min(18,Font.Height));} }
    public override Size GetPreferredSize(Size proposedSize){var text=TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);return new Size(text.Width+GlyphSize+14,Math.Max(text.Height,GlyphSize)+8);}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){
        // Paint an opaque control on every frame. GDI+ respects the translated clip
        // when the animated parent repaints a child; native GDI text can escape it.
        var state=e.Graphics.Save();
        try{
        e.Graphics.SetClip(ClientRectangle,System.Drawing.Drawing2D.CombineMode.Intersect);
        using(var brush=new SolidBrush(ImpAppearance.Surface))e.Graphics.FillRectangle(brush,ClientRectangle);
        Color ink=Enabled?ImpAppearance.Ink:ImpAppearance.Muted;int size=GlyphSize,x=2,y=Math.Max(1,(ClientSize.Height-size)/2);
        using(var brush=new SolidBrush(ImpAppearance.Input))e.Graphics.FillRectangle(brush,x,y,size,size);
        using(var pen=new Pen(Enabled&&Checked?ImpAppearance.Blue:ink,1.5f))e.Graphics.DrawRectangle(pen,x,y,size-1,size-1);
        if(CheckState==CheckState.Indeterminate){using(var brush=new SolidBrush(ink))e.Graphics.FillRectangle(brush,x+3,y+size/2-1,size-6,3);}
        else if(Checked)using(var pen=new Pen(Enabled?ImpAppearance.Blue:ink,2))e.Graphics.DrawLines(pen,new[]{new Point(x+3,y+size/2),new Point(x+size/2-1,y+size-4),new Point(x+size-3,y+3)});
        var bounds=new Rectangle(x+size+7,0,Math.Max(0,ClientSize.Width-x-size-7),ClientSize.Height);
        using(var brush=new SolidBrush(ink))using(var format=new StringFormat{Alignment=StringAlignment.Near,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})e.Graphics.DrawString(Text,Font,brush,bounds,format);
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,bounds,ink,ImpAppearance.Surface);
        }finally{e.Graphics.Restore(state);}
    }
    protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
}
public class EmptyStateListView : ListView {
    string emptyMessage="";
    public string EmptyMessage { get{return emptyMessage;} set{emptyMessage=value??"";Invalidate();} }
    protected override void WndProc(ref Message message){
        base.WndProc(ref message);
        if(!IsHandleCreated||Items.Count!=0||emptyMessage.Length==0)return;
        if(message.Msg!=15&&message.Msg!=791&&message.Msg!=792)return;
        using(var graphics=(message.Msg!=15&&message.WParam!=IntPtr.Zero)?Graphics.FromHdc(message.WParam):Graphics.FromHwnd(Handle)){
            var bounds=new Rectangle(18,44,Math.Max(0,ClientSize.Width-36),Math.Max(0,ClientSize.Height-70));
            using(var brush=new SolidBrush(ImpAppearance.Surface))graphics.FillRectangle(brush,bounds);
            TextRenderer.DrawText(graphics,emptyMessage,Font,bounds,ImpAppearance.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
        }
    }
}
public sealed class ThemedDetailListView : EmptyStateListView {
    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll",EntryPoint="SendMessageW")]
    static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr wParam,ref HeaderRect rect);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr handle,out HeaderRect rect);
    [StructLayout(LayoutKind.Sequential)] struct HeaderRect { public int Left,Top,Right,Bottom; }
    sealed class HeaderWindow : NativeWindow {
        protected override void WndProc(ref Message message){
            base.WndProc(ref message);
            if(Handle==IntPtr.Zero||(message.Msg!=15&&message.Msg!=791&&message.Msg!=792))return;
            if(message.Msg!=15&&message.WParam==IntPtr.Zero)return;
            HeaderRect area;if(!GetClientRect(Handle,out area))return;
            int right=0,count=(int)SendMessage(Handle,0x1200,IntPtr.Zero,IntPtr.Zero);
            for(int i=0;i<count;i++){
                var cell=new HeaderRect();if(SendMessage(Handle,0x1207,(IntPtr)i,ref cell)!=IntPtr.Zero)right=Math.Max(right,cell.Right);
            }
            if(right>=area.Right)return;
            using(var graphics=message.Msg==15?Graphics.FromHwnd(Handle):Graphics.FromHdc(message.WParam))
            using(var brush=new SolidBrush(ImpAppearance.Header))graphics.FillRectangle(brush,right,0,area.Right-right,area.Bottom);
        }
    }
    readonly HeaderWindow header=new HeaderWindow();
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        var handle=SendMessage(Handle,0x101F,IntPtr.Zero,IntPtr.Zero); // LVM_GETHEADER
        if(handle!=IntPtr.Zero)header.AssignHandle(handle);
    }
    protected override void OnHandleDestroyed(EventArgs e){if(header.Handle!=IntPtr.Zero)header.ReleaseHandle();base.OnHandleDestroyed(e);}
}
public class ThemeLogo : PictureBox {
    Bitmap darkLogo;
    Image source;
    protected override void OnPaint(PaintEventArgs e) {
        if(ThemeSettings.Current=="Clair"){base.OnPaint(e);return;}
        if(Image==null)return;
        if(source!=Image){
            if(darkLogo!=null)darkLogo.Dispose();
            source=Image;
            darkLogo=new Bitmap(Image.Width,Image.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using(var g=Graphics.FromImage(darkLogo))g.DrawImageUnscaled(Image,0,0);
            var data=darkLogo.LockBits(new Rectangle(0,0,darkLogo.Width,darkLogo.Height),System.Drawing.Imaging.ImageLockMode.ReadWrite,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try {
                byte[] pixels=new byte[data.Stride*data.Height];Marshal.Copy(data.Scan0,pixels,0,pixels.Length);
                for(int i=0;i<pixels.Length;i+=4){
                    int max=Math.Max(pixels[i],Math.Max(pixels[i+1],pixels[i+2]));
                    int min=Math.Min(pixels[i],Math.Min(pixels[i+1],pixels[i+2]));
                    if(pixels[i+3]>0&&max<90&&max-min<12){pixels[i]=245;pixels[i+1]=237;pixels[i+2]=229;}
                }
                Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
            }finally{darkLogo.UnlockBits(data);}
        }
        float scale=Math.Min((float)ClientSize.Width/Image.Width,(float)ClientSize.Height/Image.Height);
        int w=(int)(Image.Width*scale),h=(int)(Image.Height*scale);
        e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        e.Graphics.DrawImage(darkLogo,new Rectangle((Width-w)/2,(Height-h)/2,w,h));
    }
    protected override void Dispose(bool disposing){if(disposing&&darkLogo!=null){darkLogo.Dispose();darkLogo=null;}base.Dispose(disposing);}
}
public class ThemedComboBox : ComboBox {
    public ThemedComboBox(){DrawMode=DrawMode.OwnerDrawFixed;FlatStyle=FlatStyle.Flat;}
    protected override void OnDrawItem(DrawItemEventArgs e) {
        bool selected=(e.State&DrawItemState.Selected)!=0;
        Color background=selected?ImpAppearance.Selection:ImpAppearance.Input;
        using(var brush=new SolidBrush(background))e.Graphics.FillRectangle(brush,e.Bounds);
        string text=e.Index>=0&&e.Index<Items.Count?GetItemText(Items[e.Index]):Text;
        TextRenderer.DrawText(e.Graphics,text,Font,new Rectangle(e.Bounds.X+4,e.Bounds.Y,e.Bounds.Width-8,e.Bounds.Height),Enabled?ImpAppearance.Ink:ImpAppearance.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);NativeTheme.Apply(this);}
    protected override void WndProc(ref Message message) {
        base.WndProc(ref message);
        if(ThemeSettings.Current=="Clair"||!IsHandleCreated)return;
        if(message.Msg!=15&&message.Msg!=791&&message.Msg!=792)return;
        using(var graphics=(message.Msg!=15&&message.WParam!=IntPtr.Zero)?Graphics.FromHdc(message.WParam):Graphics.FromHwnd(Handle)) {
            int width=SystemInformation.VerticalScrollBarWidth+3;
            using(var fill=new SolidBrush(ImpAppearance.Input))graphics.FillRectangle(fill,Width-width,0,width,Height);
            using(var pen=new Pen(ImpAppearance.Line))graphics.DrawRectangle(pen,0,0,Width-1,Height-1);
            int x=Width-width/2,y=Height/2;
            using(var pen=new Pen(Enabled?ImpAppearance.Ink:ImpAppearance.Muted,1.5f))graphics.DrawLines(pen,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
        }
    }
}

public static class ThemeSettings {
    public static string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskRelay","theme.txt");
    public static string Current = "Clair";
    static bool initialized;
    public static event EventHandler Changed;
    public static void Initialize() {
        if(initialized)return; initialized=true;
        try { string value=File.ReadAllText(FilePath).Trim();if(Valid(value))Current=value; }catch { Current="Clair"; }
    }
    public static bool Valid(string value) { return value=="Clair"||value=="Sombre"||value=="Matrix"; }
    public static void Select(string value,bool persist) {
        if(!Valid(value))throw new Exception("Thème inconnu.");
        if(persist){Directory.CreateDirectory(Path.GetDirectoryName(FilePath));string temp=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,value,new UTF8Encoding(false));if(File.Exists(FilePath))File.Replace(temp,FilePath,null);else File.Move(temp,FilePath);}finally{if(File.Exists(temp))File.Delete(temp);}}
        Current=value;if(Changed!=null)Changed(null,EventArgs.Empty);
    }
}
public sealed class MatrixRain : IDisposable {
    readonly Random random=new Random(360);readonly Font font=new Font("Consolas",14);float[] heads=new float[0];int[] seeds=new int[0];
    const string Glyphs="0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ<>[]{}:+*#";
    public int Frame { get; private set; }
    public void Advance(Size size) {
        int count=Math.Max(1,size.Width/22+1);
        if(heads.Length!=count){heads=new float[count];seeds=new int[count];for(int i=0;i<count;i++){heads[i]=random.Next(Math.Max(1,size.Height));seeds[i]=random.Next(Glyphs.Length);}}
        Frame++;
        for(int i=0;i<count;i++){heads[i]+=5+i%5;if(heads[i]>size.Height+180)heads[i]=-random.Next(150);}
    }
    public void Paint(Graphics graphics,Size size) {
        for(int i=0;i<heads.Length;i++)for(int j=0;j<10;j++){
            float y=heads[i]-j*19;if(y<4||y>size.Height||!graphics.ClipBounds.IntersectsWith(new RectangleF(i*22,y,24,22)))continue;
            Color color=j==0?Color.FromArgb(190,170,255,193):Color.FromArgb(Math.Max(16,125-j*11),18,192,77);
            using(var brush=new SolidBrush(color))graphics.DrawString(Glyphs[(seeds[i]+Frame/3+j*7)%Glyphs.Length].ToString(),font,brush,i*22,y);
        }
    }
    public void Dispose(){font.Dispose();}
}
public class ThemedTabs : TabControl {
    protected override void WndProc(ref Message message) {
        base.WndProc(ref message);
        if(ThemeSettings.Current=="Clair"||TabCount==0||!IsHandleCreated)return;
        if(message.Msg!=15&&message.Msg!=791&&message.Msg!=792)return;
        try {
            using(var graphics=(message.Msg!=15&&message.WParam!=IntPtr.Zero)?Graphics.FromHdc(message.WParam):Graphics.FromHwnd(Handle))
            using(var brush=new SolidBrush(ImpAppearance.Background)) {
                // Cover the native 3D frame as well as the unused tab strip.
                Rectangle area=DisplayRectangle;
                graphics.FillRectangle(brush,0,area.Top-3,Width,3);
                graphics.FillRectangle(brush,0,area.Top,area.Left,Height-area.Top);
                graphics.FillRectangle(brush,area.Right,area.Top,Width-area.Right,Height-area.Top);
                graphics.FillRectangle(brush,0,area.Bottom,Width,Height-area.Bottom);
                for(int i=0;i<TabCount;i++) {
                    Rectangle tab=GetTabRect(i);tab.Inflate(2,2);
                    using(var fill=new SolidBrush(i==SelectedIndex?ImpAppearance.Surface:ImpAppearance.Background))graphics.FillRectangle(fill,tab);
                    TextRenderer.DrawText(graphics,TabPages[i].Text,Font,tab,i==SelectedIndex?ImpAppearance.Blue:ImpAppearance.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                    if(i==SelectedIndex)using(var accent=new SolidBrush(ImpAppearance.Blue))graphics.FillRectangle(accent,tab.X+16,tab.Bottom-4,tab.Width-32,3);
                }
                int x=GetTabRect(TabCount-1).Right+2;
                if(x<Width)graphics.FillRectangle(brush,x,0,Width-x,ItemSize.Height+4);
            }
        } catch(ArgumentException) { }
    }
}
public partial class MainForm {
    void AddThemeChoice(Control window,int y) {
        var label=new Label{Text="Thème :",AutoSize=true,Location=new Point(16,y+6)};
        var choice=new ThemedComboBox{Name="ThemeChoice",DropDownStyle=ComboBoxStyle.DropDownList};choice.SetBounds(160,y,240,30);choice.Items.AddRange(new object[]{"Clair","Sombre","Matrix"});choice.SelectedItem=ThemeSettings.Current;
        var hint=new Label{Text="Préférence locale • Matrix : fond animé",AutoSize=true,Location=new Point(418,y+6)};
        choice.SelectedIndexChanged+=delegate{string value=choice.SelectedItem as string;if(value==null||value==ThemeSettings.Current)return;try{ThemeSettings.Select(value,true);}catch(Exception ex){MessageBox.Show(window,"Le thème n'a pas été enregistré : "+ex.Message,"Thème");choice.SelectedItem=ThemeSettings.Current;}};
        EventHandler synchronize=delegate{choice.SelectedItem=ThemeSettings.Current;};ThemeSettings.Changed+=synchronize;choice.Disposed+=delegate{ThemeSettings.Changed-=synchronize;};
        window.Controls.AddRange(new Control[]{label,choice,hint});
    }
}

