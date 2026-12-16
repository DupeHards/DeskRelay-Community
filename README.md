# DeskRelay

**Windows x64 · C# / Windows Forms · PowerShell · v0.2.0**

[Download / Télécharger](https://github.com/DupeHards/DeskRelay-Community/releases/tag/v0.2.0) · [English guide](LISEZMOI.en.md) · [Guide français](LISEZMOI.md)

## English

Replacing a Windows PC? DeskRelay helps support technicians inventory the old workstation, move selected profile folders and reinstall the printers assigned to the new PC’s site.

| Task | What you can do |
| --- | --- |
| Printing | Group queues by site, select drivers and diagnose printer issues. |
| Support | Audit a workstation and keep troubleshooting notes in a local knowledge base. |
| Migration | Choose folders, create a password-protected archive and restore it to an existing profile. |

The interface is in French. The unsigned executable requires administrator rights and starts with an empty database. No drivers or GLPI deployment template are bundled.

## Français

Vous remplacez un PC Windows ? DeskRelay permet de faire l’inventaire de l’ancien poste, de transférer les dossiers choisis et de réinstaller les imprimantes du site sur le nouveau poste.

| Besoin | Fonctions |
| --- | --- |
| Impression | Regrouper les files par site, choisir les pilotes et diagnostiquer les pannes. |
| Assistance | Auditer un poste et conserver les solutions dans une base de connaissances locale. |
| Migration | Sélectionner des dossiers, créer une archive protégée par mot de passe et la restaurer dans un profil existant. |

L’interface est en français. L’exécutable non signé demande les droits administrateur et démarre avec une base vierge. Aucun pilote ni modèle de déploiement GLPI n’est fourni.

## Build and test / Compiler et tester

Windows x64 · Windows PowerShell 5.1 · .NET Framework 4.8

```powershell
.\sources\build.ps1
.\Test-Package.ps1
```

[DupeHards · Portfolio](https://dupehards.github.io/)
