using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

public partial class MainForm {
    void BuildHelpWorkspace(Panel navigation,Panel printing,Button assistance){
        helpWorkspace=ProductWorkspace(navigation,"HelpWorkspace");
        var layout=DatabaseTable(helpWorkspace,51,38,-1,36);
        layout.Controls.Add(new Label{Text="Aide — DeskRelay",AutoSize=true,Font=new Font("Segoe UI",22,FontStyle.Bold)},0,0);
        layout.Controls.Add(DatabaseLabel("Choisissez un module pour voir ses fonctions et les étapes utiles."),0,1);
        var split=new SplitContainer{Dock=DockStyle.Fill,SplitterWidth=7,FixedPanel=FixedPanel.Panel1};
        split.Size=new Size(950,430);split.SplitterDistance=234;split.Panel1MinSize=190;split.Panel2MinSize=360;layout.Controls.Add(split,0,2);
        var topics=new ListBox{Name="HelpTopics",Dock=DockStyle.Fill};
        var guide=new RichTextBox{Name="HelpGuide",Dock=DockStyle.Fill,ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.FixedSingle};
        split.Panel1.Controls.Add(topics);split.Panel2.Controls.Add(guide);layout.Controls.Add(DatabaseLabel("Contactez votre équipe support. Indiquez le poste, le site et le résultat affiché."),0,3);
        string[] titles={"Prise en main","Imprimantes","Outils réseau","Scan Réseau","Migration de poste","Maintenance Windows","Agent GLPI","Audit","Base de données","Paramètres"};
        string[] content={
@"PRISE EN MAIN

DeskRelay regroupe l’impression, le diagnostic, la migration et la maintenance. Windows demande les droits administrateur au lancement. Gardez DeskRelay-data.json à côté de l’exécutable.

1. Dans Base de données > Groupes et sites, créez un groupe puis ses sites.
2. Dans Équipements, ajoutez les fiches utiles : imprimante, poste Windows, PACS, modalité, emplacement réseau ou autre.
3. Choisissez le module dans la barre latérale. Le périmètre groupe/site permet de retrouver vos équipements.

Les opérations de maintenance concernent le PC local. Le déploiement GLPI permet de cibler des postes Windows distants déclarés.",
@"IMPRIMANTES

Découvrir les imprimantes : lancez un scan TCP 9100 sur la plage locale, puis confirmez le modèle affiché. Choisissez le nom de la file, le pilote, le bac et le format. Utilisez un pilote intégré, déjà installé ou un paquet constructeur. L’enregistrement dans un groupe et un site est facultatif.

Sélectionnez le groupe puis le site. Dans Installation, cochez les files souhaitées et lancez l’installation. Fournissez vos pilotes si nécessaire ; un partage utilise le pilote fourni par le PC hôte.

Statut vérifie la communication. Administration web ouvre l’interface du matériel. Diagnostic permet de choisir un site et une imprimante, puis de consulter les vérifications Windows, réseau et SNMP selon les accès disponibles.

Gérer le site ouvre les équipements du site dans Base de données. Pour créer une file, filtrez sur Imprimante et choisissez groupe et site. Renseignez pilote, IP, port, bac ou format, ou le partage Windows. Les changements de fiche ne modifient pas les files déjà installées.",
@"OUTILS RÉSEAU

Saisissez une IP ou un nom DNS, ou choisissez un équipement de la base. Sélectionnez le port TCP adapté.

Vérification rapide : DNS, ping et port TCP. Ping contrôle la réponse ICMP ; Tester un port vérifie la connexion TCP ; DNS vérifie la résolution ; Traceroute affiche les sauts visibles. Mon poste relève les informations réseau et matérielles accessibles sur le PC local.

Copiez le résultat pour votre ticket. Un ping filtré ne prouve pas qu’un appareil est éteint. Un port ouvert ne prouve pas que le service complet fonctionne.",
@"SCAN RÉSEAU

Saisissez une plage IPv4, par exemple 192.0.2.1-254, ou une seule adresse. Le scan accepte jusqu’à 4 096 adresses. Ajustez le nombre de cibles simultanées.

L’inventaire Windows par WMI peut fournir CPU, RAM, disques, SN, MAC, modèle et système si le compte et le réseau le permettent. SNMP est optionnel pour les équipements compatibles. Le scan distingue les réponses, refus et informations partielles.

Sélectionnez une ligne pour lire sa fiche, la copier ou l’ouvrir dans Outils réseau. Arrêter conserve les résultats reçus. L’export Excel contient les lignes affichées après filtrage.

Après un scan complet, « Ajouter à l’audit » transfère toutes les adresses contrôlées vers l’audit en cours choisi, y compris les adresses sans réponse. Les filtres d’affichage ne s’appliquent pas à ce transfert.",
@"MIGRATION DE POSTE

Sur l’ancien PC, fermez les applications et lancez le scan du poste. Validez les applications, imprimantes et dossiers repérés sur les disques. Cochez les profils, puis créez une archive chiffrée sur un disque ou un partage réseau. Conservez le mot de passe.

Sur le nouveau PC, ouvrez et vérifiez l’archive. Associez les profils et sélectionnez les fichiers à restaurer. Les dossiers applicatifs sélectionnés sont récupérés dans Documents\DeskRelay-Restauration.

Reprendre les imprimantes permet de recréer les files RAW TCP/IP et les connexions aux partages. Applications et comptes compare les versions installées, lance un installateur choisi et ouvre les guides de synchronisation Chrome et Edge.

L’option Outlook classique inclut les PST et signatures locales dans la même archive. Reconnectez les comptes sur le nouveau PC pour resynchroniser la messagerie. Les dossiers Windows et les secrets système sont exclus.

L’onglet Procédure du module détaille le parcours.",
@"MAINTENANCE WINDOWS

Services : recherchez un service, démarrez, arrêtez, redémarrez ou désactivez-le. Sa suppression demande de saisir son nom exact.

Windows Update : consultez les KB et l’historique. La désinstallation est proposée quand Windows la signale compatible.

Nettoyage : ouvrez les catégories de Nettoyage de disque ou lancez le nettoyage des composants obsolètes. Maintenance système : vérifications et réparations SFC, DISM et CHKDSK.

Logiciels installés : recherchez une entrée et lancez son désinstallateur, en mode silencieux lorsqu’il est pris en charge.

Le journal affiche les sorties et la durée des opérations. Décochez « Suivre la sortie » pour relire le journal sans revenir automatiquement aux dernières lignes. Vous pouvez copier le journal pour le joindre à un ticket.",
@"AGENT GLPI

1. Dans Base de données > Équipements, sélectionnez la catégorie Agent GLPI, le groupe et le site. Renseignez le tag du site (par exemple SITE_EXEMPLE).
2. Dans Agent GLPI, choisissez ce site et cliquez sur Installer. Par défaut la cible est le PC courant. Si un modèle GLPI a été intégré à la compilation, le VBS est préparé avec le tag choisi, sans modifier le modèle.
3. Pour un lot distant, créez les fiches Poste Windows, activez le mode distant et cochez les cibles. Chaque poste utilise le tag de son site. WinRM et les droits administrateur distants sont nécessaires.

Le script d’origine télécharge GLPI Agent 1.2 depuis GitHub. Il peut désinstaller FusionInventory et ajouter une exception au pare-feu. Un GLPI Agent déjà présent est laissé en place.

Vérifier la présence interroge le service et les entrées d’installation Windows. Non vérifiable ne signifie pas absent. Un service en cours ne prouve pas que le serveur a reçu l’inventaire.",
@"AUDIT

1. Dans Audit, sélectionnez le dossier de travail et cliquez sur « Nouvel audit ». Pour intervenir sur plusieurs machines, choisissez un partage accessible en écriture depuis les machines concernées.
2. Ouvrez DeskRelay sur chaque poste ou serveur Windows, sélectionnez le même dossier puis l’audit en cours. Choisissez si besoin un groupe / cabinet et un site de la base, puis cliquez sur « Inventorier ce PC ». Un nouveau relevé du même PC actualise sa ligne.
3. Cliquez sur « Terminer l’audit » pour enregistrer le classeur Excel. Le dossier conserve la session afin de pouvoir réexporter le rapport.

Le rapport contient le matériel, le réseau, le système, les logiciels enregistrés, les services et les mises à jour disponibles localement. Les collectes partielles sont signalées dans la feuille Machines.

L’onglet Scans réseau affiche les scans ajoutés depuis Scan Réseau. Le classeur comprend alors une synthèse par scan et une feuille détaillée par adresse.",
@"BASE DE DONNÉES

Groupes et sites : créez, renommez, déplacez ou supprimez les entrées du catalogue. Un double-clic ouvre les équipements du site.

Équipements : filtrez par groupe, site ou catégorie, puis créez ou modifiez une fiche. Les imprimantes apparaissent avec leur configuration d’installation. Les procédures peuvent être liées à un équipement.

Échanges et sauvegardes : sauvegarde ou restauration complète JSON ; import et export des fiches CSV ; ancien format sites/imprimantes TXT. Une restauration complète remplace la base active. La réinitialisation conserve une copie datée.

Fusionner des bases : sélectionnez plusieurs sauvegardes complètes JSON. Relisez l’aperçu, puis appliquez les ajouts à la base active. Les versions déjà présentes sont prioritaires en cas de conflit. Une sauvegarde datée de la base active est créée avant la fusion.",
@"PARAMÈTRES

Choisissez le thème Clair, Sombre ou Matrix. Cette préférence est enregistrée localement. Les groupes, sites et autres données sont administrés dans Base de données."
        };
        topics.Items.AddRange(titles);topics.SelectedIndexChanged+=delegate{if(topics.SelectedIndex>=0){guide.Text=content[topics.SelectedIndex];guide.Select(0,0);guide.ScrollToCaret();}};topics.SelectedIndex=0;
        openHelp=delegate{HideProductWorkspaces(printing);ActivateProductWorkspace(helpWorkspace,navigation,assistance);};
        var previous=switchWorkspace;switchWorkspace=delegate(bool tools){glpiWorkspace.Hide();helpWorkspace.Hide();previous(tools);};
        var previousKnowledge=openKnowledge;openKnowledge=delegate{glpiWorkspace.Hide();helpWorkspace.Hide();previousKnowledge();};
        foreach(var button in navigation.Controls.OfType<Button>().Where(b=>b.Name=="MigrationNavigation"||b.Name=="NetworkScanNavigation"||b.Name=="MaintenanceNavigation"||b.Text=="Paramètres"))button.Click+=delegate{glpiWorkspace.Hide();helpWorkspace.Hide();};
        EventHandler theme=delegate{ImpAppearance.Apply(helpWorkspace);ImpAppearance.StrongWorkspace(helpWorkspace);if(helpWorkspace.Visible){ImpAppearance.Apply(navigation);ImpAppearance.Primary(assistance);}};
        ThemeSettings.Changed+=theme;helpWorkspace.Disposed+=delegate{ThemeSettings.Changed-=theme;};theme(null,EventArgs.Empty);
    }
}

