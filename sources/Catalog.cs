using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
public class PrinterConfig {
    public string Id {get;set;}
    public string name { get; set; }
    public string ip { get; set; }
    public string driver { get; set; }
    public string inf { get; set; }
    public int port { get; set; }
    public string tray { get; set; }
    public string share { get; set; }
    public string paper { get; set; }
    public string serial { get; set; }
    public string location { get; set; }
    public string model { get; set; }
}
public class SiteConfig {
    public string Id {get;set;}
    public string group { get; set; }
    public string name { get; set; }
    public List<PrinterConfig> printers { get; set; }
    public override string ToString() { return name; }
}
public class Catalog {
    public List<SiteConfig> sites { get; set; }
    public List<string> groups { get; set; }
    public Catalog() { sites = new List<SiteConfig>(); groups = new List<string>(); }
}
public static class CatalogReader {
    public static Catalog ReadCatalog(string path) {
        return ReadCatalogLines(File.ReadAllLines(path,Encoding.UTF8));
    }
    public static Catalog ReadCatalogLines(IEnumerable<string> lines) {
        var c = new Catalog { sites = new List<SiteConfig>() };
        var siteNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var printerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        SiteConfig site = null;
        string group = null;
        int lineNumber = 0;
        foreach (var raw in lines) {
            lineNumber++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            try {
                if (line.StartsWith("@GROUPE |", StringComparison.OrdinalIgnoreCase)) {
                    string name = line.Substring(line.IndexOf('|') + 1).Trim();
                    if (String.IsNullOrWhiteSpace(name) || name.IndexOfAny(new [] { '|', '[', ']' }) >= 0) throw new Exception("Nom de groupe invalide.");
                    if (c.groups.Exists(g => String.Equals(g, name, StringComparison.OrdinalIgnoreCase))) throw new Exception("Groupe dupliqué.");
                    c.groups.Add(name); group = name; site = null; continue;
                }
                if (line.StartsWith("[") && line.EndsWith("]")) {
                    if (group == null) { group = "Groupe par défaut"; c.groups.Add(group); }
                    string name = line.Substring(1, line.Length - 2).Trim();
                    if (name.Length == 0 || !siteNames.Add(group + "\u001f" + name)) throw new Exception("Nom de site vide ou dupliqué dans le groupe.");
                    site = new SiteConfig { name = name, group = group, printers = new List<PrinterConfig>() };
                    c.sites.Add(site); printerNames.Clear(); continue;
                }
                if (site == null) throw new Exception("Ajoutez [NOM DU SITE] avant les imprimantes.");
                var fields = line.Split('|');
                if (fields.Length != 5 && fields.Length != 8 && fields.Length != 11) throw new Exception("Format attendu : NOM | IP | PILOTE | INF | PORT TCP [| BAC | PARTAGE | FORMAT | SN | EMPLACEMENT | MODELE].");
                for (int i = 0; i < fields.Length; i++) fields[i] = fields[i].Trim();
                if (fields[0].Length == 0 || !printerNames.Add(fields[0])) throw new Exception("Nom d'imprimante vide ou dupliqué dans ce site.");
                System.Net.IPAddress address;
                if (fields[1].Length > 0 && !System.Net.IPAddress.TryParse(fields[1], out address)) throw new Exception("Adresse IP invalide : " + fields[1]);
                int port = 9100;
                if (fields[4].Length > 0 && (!Int32.TryParse(fields[4], out port) || port < 1 || port > 65535)) throw new Exception("Port TCP invalide.");
                if (fields[3].Length > 0 && !String.Equals(Path.GetExtension(fields[3]), ".inf", StringComparison.OrdinalIgnoreCase)) throw new Exception("Le pilote doit désigner un fichier .inf.");
                string tray = fields.Length >= 8 ? fields[5] : "", share = fields.Length >= 8 ? fields[6] : "", paper = fields.Length >= 8 ? fields[7] : "";
                if (share.Length > 0 && !ValidShare(share)) throw new Exception("Partage attendu : \\\\serveur\\imprimante.");
                if (paper.Length > 0 && paper != "A4" && paper != "A3") throw new Exception("Format attendu : A4 ou A3.");
                site.printers.Add(new PrinterConfig { name = fields[0], ip = fields[1], driver = fields[2], inf = fields[3], port = port, tray = tray, share = share, paper = paper, serial = fields.Length == 11 ? fields[8] : "", location = fields.Length == 11 ? fields[9] : "", model = fields.Length == 11 ? fields[10] : "" });
            } catch (Exception ex) { throw new Exception("Ligne " + lineNumber + " : " + ex.Message); }
        }
        if (c.groups.Count == 0) throw new Exception("Le fichier ne contient aucun groupe.");
        return c;
    }
    public static string PendingReason(SiteConfig site) {
        if (site == null || site.printers.Count == 0) return "Ajoutez les imprimantes dans sites.txt";
        foreach (var p in site.printers) {
            string reason = PrinterPendingReason(p);
            if (reason != null) return reason;
        }
        return null;
    }
    public static string PrinterPendingReason(PrinterConfig p) {
        if (!String.IsNullOrWhiteSpace(p.share)) return ValidShare(p.share) ? null : "Partage invalide : " + p.name;
        if (String.IsNullOrWhiteSpace(p.ip)) return "Adresse IP à renseigner : " + p.name;
        if (String.IsNullOrWhiteSpace(p.driver)) return "Pilote à identifier : " + p.name;
        return null;
    }
    public static SiteConfig SelectPrinters(SiteConfig site, IEnumerable<int> indices) {
        var result = new SiteConfig { name = site.name, printers = new List<PrinterConfig>() };
        var seen = new HashSet<int>();
        foreach (int index in indices) {
            if (index < 0 || index >= site.printers.Count) throw new Exception("Sélection invalide.");
            if (!seen.Add(index)) continue;
            var p = site.printers[index];
            string reason = PrinterPendingReason(p);
            if (reason != null) throw new Exception(reason);
            result.printers.Add(new PrinterConfig { name = p.name, ip = p.ip, driver = p.driver, inf = p.inf, port = p.port, tray = p.tray, share = p.share, paper = p.paper, serial = p.serial, location = p.location, model = p.model });
        }
        if (result.printers.Count == 0) throw new Exception("Cochez au moins une imprimante.");
        return result;
    }
    public static bool ValidShare(string value) {
        if (String.IsNullOrEmpty(value) || !value.StartsWith(@"\\") || value.IndexOfAny(new [] { '\r', '\n', '|' }) >= 0) return false;
        var parts = value.Substring(2).Split('\\');
        return parts.Length == 2 && !String.IsNullOrWhiteSpace(parts[0]) && !String.IsNullOrWhiteSpace(parts[1]);
    }
}
