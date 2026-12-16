using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
public static class DriverBundle {
    public const string Prefix = "@embedded:";
    public static void ExtractSelected(Stream stream, IList<PrinterConfig> printers, string destination) {
        var needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in printers) if (p.inf != null && p.inf.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) {
            string relative = p.inf.Substring(Prefix.Length).Replace('\\', '/');
            int slash = relative.IndexOf('/');
            if (slash <= 0) throw new Exception("Chemin de pilote intégré invalide.");
            needed.Add(relative.Substring(0, slash));
        }
        if (needed.Count == 0) return;
        if (stream == null) throw new Exception("Les pilotes intégrés sont absents du EXE.");
        string fullRoot = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(fullRoot);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true)) {
            foreach (var entry in zip.Entries) {
                string entryName = entry.FullName.Replace('\\', '/');
                int slash = entryName.IndexOf('/');
                if (slash < 0 || !needed.Contains(entryName.Substring(0, slash))) continue;
                string target = Path.GetFullPath(Path.Combine(fullRoot, entryName.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) throw new Exception("Chemin de package invalide.");
                if (entryName.EndsWith("/")) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var input = entry.Open()) using (var output = File.Create(target)) { input.CopyTo(output); }
            }
        }
        foreach (var p in printers) if (p.inf != null && p.inf.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) {
            string path = Path.GetFullPath(Path.Combine(fullRoot, p.inf.Substring(Prefix.Length).Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) throw new Exception("Pilote intégré introuvable : " + p.inf);
            p.inf = path;
        }
    }
}
