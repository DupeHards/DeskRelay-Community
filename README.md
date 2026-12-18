# DeskRelay

## DeskRelay Server 0.6.0 · Preview / Préversion

[Guide serveur](Server/README.md) · [Server guide](Server/README.en.md) · [Roadmap](ROADMAP.en.md) · [Feuille de route](ROADMAP.md)

Centralisez les relevés des agents 0.4 et 0.6 dans une base SQLite locale via HTTPS avec authentification mutuelle. La console bilingue présente les postes, les logiciels, les files d’impression de l’agent 0.6 et les trois rôles utilisateur.

Collect inventory from 0.4 and 0.6 agents in a local SQLite database over mutual TLS. The bilingual console provides device details, software, printer queues from Agent 0.6 and three user roles.

Build / Compilation · Windows x64, PowerShell 7, .NET SDK 10

~~~powershell
.\Server\Build.ps1
~~~

## DeskRelay Agent 0.6.0 · Preview / Préversion

[Guide MSI et GPO](Agent/README.md) · [MSI and GPO guide](Agent/README.en.md)

Inventaire local facultatif, sans serveur requis. La version portable reste indépendante.

Optional local inventory, no server required. Portable remains independent.

Build / Compilation · Windows x64, PowerShell 7, .NET SDK 10, WiX CLI 4.0.6

~~~powershell
.\Agent\Build.ps1
.\Agent\Test-Package.ps1
~~~

## DeskRelay Portable

**Windows x64 · C# / Windows Forms · PowerShell · 0.3.0 preview / préversion**

[Public release / Version publique 0.2.0](https://github.com/DupeHards/DeskRelay-Community/releases/tag/v0.2.0) · [Portfolio](https://dupehards.github.io/#deskrelay)

## English

DeskRelay helps a support technician replace a Windows PC. Record the original configuration, move selected files, reconnect printers and keep the fix alongside the equipment record. You can also use each tool independently.

[User guide](LISEZMOI.en.md) · [Roadmap](ROADMAP.en.md)

| Task | 0.3.0 preview |
| --- | --- |
| Printing | Group queues by site, choose drivers and check printer status. |
| Network diagnostics | Check connectivity and export inventory results to Excel. |
| Workstation audits | Resume a session and export hardware and software records. |
| Migration | Restore selected folders and classic Outlook data to an existing profile. |
| Windows maintenance | Review services, updates, installed software and operation logs. |
| Local records | Manage equipment, link procedures and preview database merges. |

**Before you start** — French interface, administrator rights, .NET Framework 4.8. The unsigned download starts with an empty database and includes no printer drivers. The English guide uses the French labels you will see on screen.

## Français

DeskRelay accompagne le remplacement d’un PC Windows. Le technicien relève la configuration de départ, transfère les dossiers choisis, reconnecte les imprimantes et associe la solution à la fiche de l’équipement. Chaque outil peut aussi servir séparément.

[Guide utilisateur](LISEZMOI.md) · [Feuille de route](ROADMAP.md)

| Besoin | Préversion 0.3.0 |
| --- | --- |
| Impression | Regrouper les files par site, choisir les pilotes et contrôler l’état des imprimantes. |
| Diagnostic réseau | Vérifier la connectivité et exporter les résultats d’inventaire vers Excel. |
| Audit de poste | Reprendre une session et exporter les relevés matériels et logiciels. |
| Migration | Restaurer des dossiers et des données Outlook classique dans un profil existant. |
| Maintenance Windows | Consulter les services, les mises à jour, les logiciels et le journal des opérations. |
| Base locale | Gérer les équipements, lier des procédures et prévisualiser une fusion de bases. |

**Avant de commencer** — Interface française, droits administrateur et .NET Framework 4.8 requis. La version non signée démarre avec une base vierge et ne fournit aucun pilote.

## Build and test / Compiler et tester

Windows PowerShell 5.1 · Windows x64 · .NET Framework 4.8

```powershell
.\sources\build.ps1
.\Test-Package.ps1
.\Test-Workflows.ps1
```

The test checks the package version, bundled resources and empty database. Hardware and migration tests are tracked in the roadmap.

Le test contrôle la version, les ressources intégrées et la base vierge. La feuille de route détaille les essais matériels et les tests de migration prévus.

## Architecture

**Portable** runs without a server or agent. The host registers the standalone modules in `sources/Workspaces.cs`. The models and backup planning code in `sources/Core` compile independently of Windows Forms and are built into the same EXE. The optional 0.4 agent is ready for pilot testing. Server 0.6 is optional.

**Portable** fonctionne sans serveur ni agent. L’application assemble ses modules dans `sources/Workspaces.cs`. Les modèles et la préparation de la sauvegarde dans `sources/Core` se compilent indépendamment de Windows Forms et sont intégrés au même EXE. L’agent 0.4 facultatif est prêt pour les essais pilotes. Le serveur 0.6 est facultatif.
