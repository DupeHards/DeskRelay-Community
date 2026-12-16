using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

public class DriverChoice {
    public string Name, Inf;
    public override string ToString() { return Name; }
}
public static class SettingsStore {
    public static List<DriverChoice> Drivers() {
        var choices = new List<DriverChoice>();
        using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream("DriversCatalog.txt"))
        using (var reader = new StreamReader(stream, Encoding.UTF8)) {
            while (!reader.EndOfStream) {
                var fields = reader.ReadLine().Split('|');
                if (fields.Length != 5) continue;
                string name = fields[2].Trim(), inf = fields[3].Trim();
                if (name.Length > 0 && inf.StartsWith(DriverBundle.Prefix, StringComparison.OrdinalIgnoreCase) && !choices.Any(c => c.Name == name && c.Inf == inf))
                    choices.Add(new DriverChoice { Name = name, Inf = inf });
            }
        }
        return choices.OrderBy(c => c.Name).ToList();
    }
    public static string Text(Catalog catalog) {
        var text = new StringBuilder("# Configuration DeskRelay — gérée dans Base de données\r\n# NOM | IP | PILOTE | INF | PORT TCP\r\n");
        var groupNames = (catalog.groups ?? new List<string>()).Concat(catalog.sites.Select(s => String.IsNullOrEmpty(s.group) ? "Groupe par défaut" : s.group)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var group in groupNames) {
            CheckName(group, true);
            text.AppendLine().AppendLine("@GROUPE | " + group);
        foreach (var site in catalog.sites.Where(s => String.Equals(String.IsNullOrEmpty(s.group) ? "Groupe par défaut" : s.group, group, StringComparison.OrdinalIgnoreCase))) {
            CheckName(site.name, true);
            text.AppendLine().AppendLine("[" + site.name.Trim() + "]");
            foreach (var printer in site.printers) {
                CheckName(printer.name, false);
                foreach (var value in new [] { printer.ip, printer.driver, printer.inf, printer.tray, printer.share, printer.paper, printer.serial, printer.location, printer.model })
                    if ((value ?? "").IndexOfAny(new [] { '|', '\r', '\n' }) >= 0) throw new Exception("Champ contenant un caractère non autorisé.");
                text.AppendLine(String.Join(" | ", new [] { printer.name.Trim(), printer.ip, printer.driver, printer.inf, printer.port.ToString(), printer.tray, printer.share, printer.paper, printer.serial, printer.location, printer.model }));
            }
        }
        }
        return text.ToString();
    }
    public static void CheckName(string value, bool site) {
        if (String.IsNullOrWhiteSpace(value) || value.IndexOfAny(new [] { '|', '\r', '\n', '[', ']' }) >= 0 || value.Trim().StartsWith("#"))
            throw new Exception("Le nom est obligatoire et ne doit pas contenir |, [ ou ], ni commencer par #.");
    }
    public static void Save(Catalog catalog, string path) {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            File.WriteAllText(temporary, Text(catalog), new UTF8Encoding(true));
            CatalogReader.ReadCatalog(temporary);
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        } finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public partial class MainForm {
    List<DriverChoice> driverChoices;
    void BuildSettings() { driverChoices=SettingsStore.Drivers(); }
    void SettingsError(Exception ex) { MessageBox.Show(this, ex.Message, "Base de données — modification non enregistrée", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    bool ChangeCatalog(Action<Catalog> change, string selectedSite) {
        if (running || catalog == null) return false;
        try {
            var copy = json.Deserialize<Catalog>(json.Serialize(catalog)); change(copy);
            UnifiedStore.SaveCatalog(root,copy,catalog); LoadCatalog();
            if (selectedSite != null) { var selected = sites.Items.Cast<SiteConfig>().FirstOrDefault(s => s.name == selectedSite); if (selected != null) sites.SelectedItem = selected; }
            return true;
        } catch (Exception ex) { SettingsError(ex); return false; }
    }
    void ChangeSite(bool rename) {
        if (catalog == null || groups.SelectedItem == null || (rename && sites.SelectedIndex < 0)) return;
        using (var dialog = new Form { Text = rename ? "Renommer le site" : "Ajouter un site", ClientSize = new Size(460, 145), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, Font = Font }) {
            var label = new Label { Text = "Nom du site", AutoSize = true, Location = new Point(16, 15) };
            var input = new TextBox { Text = rename ? sites.SelectedItem.ToString() : "" }; input.SetBounds(16, 42, 425, 30);
            var save = new Button { Text = "Enregistrer" }; save.SetBounds(180, 95, 125, 32);
            var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel }; cancel.SetBounds(315, 95, 125, 32);
            dialog.Controls.AddRange(new Control[] { label, input, save, cancel }); dialog.AcceptButton = save; dialog.CancelButton = cancel;
            save.Click += delegate {
                string name = input.Text.Trim();
                try { SettingsStore.CheckName(name, true); } catch (Exception ex) { SettingsError(ex); return; }
                if (ChangeCatalog(copy => { if (rename) copy.sites[CurrentSiteIndex()].name = name; else copy.sites.Add(new SiteConfig { name = name, group = groups.SelectedItem.ToString(), printers = new List<PrinterConfig>() }); }, name)) dialog.DialogResult = DialogResult.OK;
            };
            ImpAppearance.Dialog(dialog);dialog.ShowDialog(this);
        }
    }
    void EditPrinter(PrinterConfig original) {
        var site=sites.SelectedItem as SiteConfig;bool modify=original!=null;
        if(running||site==null)return;
        int index=modify?site.printers.IndexOf(original):-1;
        if(modify&&index<0)return;
        if(!modify)original=new PrinterConfig{port=9100};
        using (var dialog = new Form { Text = modify ? "Modifier l'imprimante" : "Ajouter une imprimante", ClientSize = new Size(720, 650), Font = Font, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false }) {
            var name = new TextBox { Text = original.name }; var ip = new TextBox { Text = original.ip };
            var driver = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList }; var port = new NumericUpDown { Minimum = 1, Maximum = 65535, Value = original.port };
            string[] labels = { "Nom dans Windows", "Adresse IP", "Pilote intégré", "Port TCP RAW" }; Control[] fields = { name, ip, driver, port };
            for (int i = 0; i < fields.Length; i++) { dialog.Controls.Add(new Label { Text = labels[i], AutoSize = true, Location = new Point(16, 21 + i * 48) }); fields[i].SetBounds(180, 16 + i * 48, i == 3 ? 140 : 520, 30); dialog.Controls.Add(fields[i]); }
            driver.Items.Add(new DriverChoice { Name = "À identifier (installation indisponible)", Inf = "" });
            foreach (var choice in driverChoices) driver.Items.Add(choice);
            int selected = -1;
            for (int i = 1; i < driver.Items.Count; i++) { var choice = (DriverChoice)driver.Items[i]; if (choice.Name == original.driver && choice.Inf == original.inf) selected = i; }
            if (selected < 0 && !String.IsNullOrEmpty(original.driver)) { driver.Items.Add(new DriverChoice { Name = original.driver, Inf = original.inf }); selected = driver.Items.Count - 1; }
            driver.SelectedIndex = Math.Max(0, selected);
            var tray = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDown };
            tray.Items.AddRange(new object[] { "Automatique", "Bac 1", "Bac 2", "Bac 3", "Bac 4" }); tray.Text = String.IsNullOrEmpty(original.tray) ? "Automatique" : original.tray; tray.SetBounds(180, 208, 520, 30);
            var paper = new ThemedComboBox { DropDownStyle = ComboBoxStyle.DropDownList }; paper.Items.AddRange(new object[] { "Pilote par défaut", "A4", "A3" }); paper.SelectedIndex = original.paper == "A4" ? 1 : original.paper == "A3" ? 2 : 0; paper.SetBounds(180, 253, 230, 30);
            var share = new TextBox { Text = original.share }; share.SetBounds(180, 298, 520, 30);
            dialog.Controls.AddRange(new Control[] { new Label { Text = "Bac", AutoSize = true, Location = new Point(16, 213) }, tray, new Label { Text = "Format papier", AutoSize = true, Location = new Point(16, 258) }, paper, new Label { Text = "Partage (facultatif)", AutoSize = true, Location = new Point(16, 303) }, share });
            var serial = new TextBox { Text = original.serial }; serial.SetBounds(180, 343, 520, 30);
            var location = new TextBox { Text = original.location }; location.SetBounds(180, 388, 520, 30);
            var model = new TextBox { Text = original.model }; model.SetBounds(180, 433, 520, 30);
            dialog.Controls.AddRange(new Control[] { new Label { Text = "S/N référencé", AutoSize = true, Location = new Point(16, 348) }, serial, new Label { Text = "Emplacement", AutoSize = true, Location = new Point(16, 393) }, location, new Label { Text = "Modèle", AutoSize = true, Location = new Point(16, 438) }, model });
            var hint = new Label { Text = "Bac : choisissez un numéro ou saisissez le libellé exact du pilote (ex. Cassette 1).\r\nAutomatique / Pilote par défaut : conserver le réglage du pilote.\r\nPartage : \\\\serveur\\imprimante. Le pilote et les préférences viennent du PC hôte.\r\nLe type de papier (cartonné, etc.) reste à régler dans le pilote si nécessaire.", AutoSize = true, Location = new Point(16, 492) }; dialog.Controls.Add(hint);
            share.TextChanged += delegate { bool local = String.IsNullOrWhiteSpace(share.Text); driver.Enabled = port.Enabled = tray.Enabled = paper.Enabled = local; };
            bool initialLocal = String.IsNullOrWhiteSpace(share.Text); driver.Enabled = port.Enabled = tray.Enabled = paper.Enabled = initialLocal;
            var save = new Button { Text = "Enregistrer" }; save.SetBounds(430, 600, 125, 34);
            var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel }; cancel.SetBounds(570, 600, 125, 34);
            dialog.Controls.AddRange(new Control[] { save, cancel }); dialog.AcceptButton = save; dialog.CancelButton = cancel;
            save.Click += delegate {
                try {
                    SettingsStore.CheckName(name.Text, false);
                    System.Net.IPAddress address;
                    if (!System.Net.IPAddress.TryParse(ip.Text.Trim(), out address)) throw new Exception("Saisissez une adresse IP valide.");
                    string connection = share.Text.Trim();
                    if (connection.Length > 0 && !CatalogReader.ValidShare(connection)) throw new Exception("Partage attendu : \\\\serveur\\imprimante.");
                    if (driver.SelectedIndex == 0 && !modify && connection.Length == 0) throw new Exception("Choisissez un pilote intégré pour la nouvelle imprimante.");
                    if (site.printers.Where((p, i) => i != index).Any(p => p.ip == address.ToString() && p.port != (int)port.Value)) throw new Exception("Cette IP utilise déjà un autre port TCP dans ce site. Le nom du port Windows étant l'IP, conservez le même numéro TCP.");
                    var choice = (DriverChoice)driver.SelectedItem;
                    var printer = new PrinterConfig { Id = original.Id, name = name.Text.Trim(), ip = address.ToString(), driver = driver.SelectedIndex == 0 ? "" : choice.Name, inf = choice.Inf, port = (int)port.Value, tray = connection.Length > 0 || tray.Text.Trim() == "Automatique" ? "" : tray.Text.Trim(), share = connection, paper = connection.Length > 0 || paper.SelectedIndex == 0 ? "" : paper.Text, serial = serial.Text.Trim(), location = location.Text.Trim(), model = model.Text.Trim() };
                    if (ChangeCatalog(copy => { if (modify) copy.sites[CurrentSiteIndex()].printers[index] = printer; else copy.sites[CurrentSiteIndex()].printers.Add(printer); }, site.name)) dialog.DialogResult = DialogResult.OK;
                } catch (Exception ex) { SettingsError(ex); }
            };
            ImpAppearance.Dialog(dialog);dialog.ShowDialog(this);
        }
    }
}


