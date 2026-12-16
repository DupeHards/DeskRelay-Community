using System;
using System.Linq;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

public static class TraySettings {
    [StructLayout(LayoutKind.Sequential)] struct Defaults { public IntPtr DataType; public IntPtr DevMode; public int Access; }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct ModePrefix {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string DeviceName;
        public ushort SpecVersion,DriverVersion,Size,Extra;
        public uint Fields;
        public short Orientation,PaperSize,PaperLength,PaperWidth,Scale,Copies,DefaultSource;
    }
    [DllImport("winspool.drv", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool OpenPrinter(string name,out IntPtr handle,ref Defaults defaults);
    [DllImport("winspool.drv", SetLastError=true)] static extern bool ClosePrinter(IntPtr handle);
    [DllImport("winspool.drv", EntryPoint="SetPrinterW",SetLastError=true)] static extern bool SetPrinter(IntPtr handle,int level,IntPtr info,int command);
    [DllImport("winspool.drv", EntryPoint="GetPrinterW",SetLastError=true)] static extern bool GetPrinter(IntPtr handle,int level,IntPtr info,int size,out int needed);
    [DllImport("winspool.drv",CharSet=CharSet.Unicode)] static extern int DocumentProperties(IntPtr window,IntPtr handle,string name,IntPtr output,IntPtr input,int mode);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr pointer);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
    public static bool Matches(string requested,string actual) {
        if(String.Equals(requested.Trim(),actual.Trim(),StringComparison.OrdinalIgnoreCase)) return true;
        var a=Regex.Match(requested.Trim(),@"^(?:bac|tray|cassette|drawer|magasin)\s*([1-9][0-9]*)$",RegexOptions.IgnoreCase);
        var b=Regex.Match(actual.Trim(),@"^(?:bac|tray|cassette|drawer|magasin)\s*([1-9][0-9]*)$",RegexOptions.IgnoreCase);
        return a.Success && b.Success && a.Groups[1].Value==b.Groups[1].Value;
    }
    public static void Apply(string name,string tray,string paper) {
        if(String.IsNullOrWhiteSpace(tray)&&String.IsNullOrWhiteSpace(paper)) return;
        var settings=new PrinterSettings { PrinterName=name };
        if(!settings.IsValid) throw new Exception("Imprimante introuvable : "+name);
        var page=(PageSettings)settings.DefaultPageSettings.Clone();
        PaperSource chosen=null; PaperSize size=null;
        if(!String.IsNullOrWhiteSpace(tray)) {
            var matches=settings.PaperSources.Cast<PaperSource>().Where(p=>Matches(tray,p.SourceName)).ToArray();
            if(matches.Length!=1) throw new Exception("Bac non identifié de façon unique : "+tray+". Bacs du pilote : "+String.Join(", ",settings.PaperSources.Cast<PaperSource>().Select(p=>p.SourceName))+". Vérifiez les options installées du pilote et le champ Bac de la fiche imprimante.");
            chosen=matches[0]; page.PaperSource=chosen;
        }
        if(!String.IsNullOrWhiteSpace(paper)) {
            int kind=paper=="A4"?9:paper=="A3"?8:0;
            size=settings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p=>p.RawKind==kind);
            if(size==null || kind==0) throw new Exception("Format non pris en charge : "+paper);
            page.PaperSize=size;
        }
        IntPtr handle=IntPtr.Zero,dev=IntPtr.Zero,info=IntPtr.Zero,read=IntPtr.Zero,pointer=IntPtr.Zero;
        try {
            var defaults=new Defaults { Access=12 }; // PRINTER_ACCESS_ADMINISTER | PRINTER_ACCESS_USE
            if(!OpenPrinter(name,out handle,ref defaults)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            dev=settings.GetHdevmode(page);
            pointer=GlobalLock(dev); if(pointer==IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if(DocumentProperties(IntPtr.Zero,handle,name,pointer,pointer,10)!=1) throw new Exception("Le pilote refuse le réglage du bac ou du format.");
            var normalized=new PageSettings(settings); normalized.SetHdevmode(dev);
            if(chosen!=null && normalized.PaperSource.RawKind!=chosen.RawKind) throw new Exception("Le pilote a remplacé le bac demandé. Aucun réglage enregistré.");
            if(size!=null && normalized.PaperSize.RawKind!=size.RawKind) throw new Exception("Le pilote a remplacé le format demandé. Aucun réglage enregistré.");
            info=Marshal.AllocHGlobal(IntPtr.Size); Marshal.WriteIntPtr(info,pointer);
            if(!SetPrinter(handle,8,info,0)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            int needed; GetPrinter(handle,8,IntPtr.Zero,0,out needed);
            if(needed<=0) throw new Exception("Impossible de vérifier les préférences d'impression enregistrées.");
            read=Marshal.AllocHGlobal(needed);
            if(!GetPrinter(handle,8,read,needed,out needed)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            IntPtr saved=Marshal.ReadIntPtr(read); if(saved==IntPtr.Zero) throw new Exception("Préférences globales absentes après enregistrement.");
            var verified=(ModePrefix)Marshal.PtrToStructure(saved,typeof(ModePrefix));
            if(chosen!=null && (ushort)verified.DefaultSource!=chosen.RawKind) throw new Exception("Bac non conservé par Windows. Contrôle manuel nécessaire.");
            if(size!=null && (ushort)verified.PaperSize!=size.RawKind) throw new Exception("Format non conservé par Windows. Contrôle manuel nécessaire.");
        } finally { if(read!=IntPtr.Zero) Marshal.FreeHGlobal(read); if(info!=IntPtr.Zero) Marshal.FreeHGlobal(info); if(pointer!=IntPtr.Zero) GlobalUnlock(dev); if(dev!=IntPtr.Zero) GlobalFree(dev); if(handle!=IntPtr.Zero) ClosePrinter(handle); }
    }
}

