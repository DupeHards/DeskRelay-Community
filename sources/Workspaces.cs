using System;
using System.Net;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

public partial class MainForm {
    // The portable host owns UI composition. Inventory contracts have no UI dependency.
    void RegisterStandaloneModules(Panel navigation,Panel printerWorkspace,Button print,Button network,Button assistance){
        BuildKnowledgeWorkspace(navigation,printerWorkspace,print,network);
        BuildMigrationWorkspace(navigation,printerWorkspace,print,network);
        BuildNetworkScanWorkspace(navigation,printerWorkspace);
        AddMaintenanceNavigation(navigation,printerWorkspace);
        BuildApplicationSettings(navigation,printerWorkspace);
        BuildHelpWorkspace(navigation,printerWorkspace,assistance);
        BuildAuditWorkspace(navigation,printerWorkspace);
    }
    Panel helpWorkspace;
    Action openHelp;
    void HideProductWorkspaces(Panel printing){
        foreach(var area in new[]{printing,toolsWorkspace,knowledgeWorkspace,migrationWorkspace,networkScanWorkspace,maintenanceWorkspace,applicationSettingsWorkspace,helpWorkspace,auditWorkspace})if(area!=null)area.Hide();
    }
    Panel ProductWorkspace(Panel navigation,string name){
        var panel=new ThemedWorkspace{Name=name,Visible=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
        panel.SetBounds(navigation.Right,0,ClientSize.Width-navigation.Right,ClientSize.Height);Controls.Add(panel);return panel;
    }
    void ActivateProductWorkspace(Panel panel,Panel navigation,Button button){
        panel.Show();panel.BringToFront();navigation.BringToFront();ImpAppearance.Apply(navigation);ImpAppearance.Primary(button);
    }
}
// Keep old equipment records readable without an agent or deployment runtime.
internal static class EquipmentValidation {
    public static string Target(string value){
        value=(value??"").Trim();
        if(value=="."||!Regex.IsMatch(value,@"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*\z")||value.Length>253)throw new ArgumentException("Indiquez un nom DNS, une IPv4 ou localhost.");
        IPAddress ip;if(IPAddress.TryParse(value,out ip)&&(ip.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||ip.ToString()!=value))throw new ArgumentException("Utilisez une adresse IPv4 complète.");
        return value.ToLowerInvariant();
    }
    public static string Tag(string value){
        value=(value??"").Trim();
        if(!Regex.IsMatch(value,@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,79}\z"))throw new ArgumentException("Tag GLPI : 1 à 80 caractères (lettres, chiffres, point, tiret ou underscore). Exemple : SITE_EXEMPLE.");
        return value;
    }
}
