# DeskRelay Agent 0.6.0 — Guide de déploiement

[English](README.en.md)

**Préversion Windows x64 non signée.** L’agent est facultatif. DeskRelay Portable 0.3 fonctionne seul, sans service ni serveur. Le MSI de l’agent inclut .NET 10 et ne modifie pas Portable. Le serveur et la console ne sont pas inclus.

## Tester sur un poste pilote

1. Extrayez le kit dans un dossier protégé. Vérifiez le SHA-256 du MSI avec `Get-FileHash .\DeskRelay-Agent-0.6.0-win-x64.msi` et comparez-le à SHA256SUMS.txt.
2. Sur un PC de test, ouvrez PowerShell en administrateur. Exécutez la commande suivante, puis attendez la fin de Windows Installer.

```powershell
msiexec.exe /i "DeskRelay-Agent-0.6.0-win-x64.msi" /qn /norestart /L*v "$env:TEMP\DeskRelay-install.log"
```

3. Après la première collecte, exécutez `.\Verify-Installation.ps1`. Redémarrez le poste de test puis refaites le contrôle. Le service DeskRelayAgent démarre automatiquement sous LocalService. Aucun port entrant à ouvrir.
4. Dans `C:\Program Files\DeskRelay Agent`, utilisez `.\DeskRelay.Agent.exe --status` pour lire l’état, `--check` pour vérifier la configuration ou `--self-test` pour un essai isolé sans envoi.
5. Pour retirer une installation manuelle, utilisez `msiexec.exe /x "DeskRelay-Agent-0.6.0-win-x64.msi" /qn /norestart`. Les données restent dans `%ProgramData%\DeskRelayAgent`. Traitez-les selon vos règles de conservation. Ne clonez pas l’identifiant device.id sur d’autres PC.

## Déploiement GPO

- Placez le MSI dans un partage en lecture seule pour les comptes ordinateurs concernés. Réservez l’écriture aux administrateurs de déploiement. Gardez un chemin UNC stable et versionné, par exemple `\\serveur\logiciels\DeskRelay\0.6.0\DeskRelay-Agent-0.6.0-win-x64.msi`.
- Créez une GPO liée uniquement à une unité d’organisation pilote. Dans **Configuration ordinateur → Stratégies → Paramètres du logiciel → Installation de logiciel**, ajoutez le MSI par chemin UNC et choisissez **Attribué**. Prévoyez la disponibilité du réseau au démarrage.
- Copiez le contenu de GPO dans le magasin PolicyDefinitions en gardant les dossiers fr-FR et en-US. Dans **Configuration ordinateur → Stratégies → Modèles d’administration → DeskRelay**, configurez l’inventaire. Aucun script de démarrage supplémentaire requis.
- Redémarrez un poste pilote, vérifiez l’application avec `gpresult /scope computer /r` et le script de contrôle. Testez la suspension et la réactivation avant élargissement. Pour retirer le MSI attribué, utilisez la suppression du package dans la GPO et contrôlez le prochain démarrage.

## Collecte et conservation

L’agent lit le nom du PC, la version Windows, le processeur, la mémoire physique, le modèle et les volumes fixes. Les noms et versions des logiciels installés pour la machine sont facultatifs. Pas de documents, mots de passe, historique utilisateur ou commandes distantes. Les relevés JSON ne sont pas chiffrés par l’agent. L’accès au dossier est réservé au système, aux administrateurs et au compte de service local. Les relevés sont sensibles.

Les valeurs machine sous `HKLM\SOFTWARE\Policies\DeskRelay\Agent` sont relues à chaque cycle, environ une minute hors envoi.

| Paramètre | Valeur |
| --- | --- |
| Enabled | 1 par défaut. Désactiver la stratégie suspend collecte et envoi sans vider la file. |
| IntervalMinutes | 360 par défaut, de 5 à 10 080 minutes. Collecte au démarrage. |
| MaxSnapshots | 48 par défaut, de 1 à 168. Maximum 2 Mio par relevé, le plus ancien est retiré en premier. |
| IncludeSoftware | 0 par défaut, 1 pour inclure jusqu’à 2 000 logiciels. |
| Group, Site | Libellés facultatifs, 80 caractères chacun. |
| Endpoint, Thumbprint | Laisser les deux champs vides en 0.6 pour le mode local. |

**Attention** — Changer le groupe, le site, la collecte logicielle ou la destination écarte les relevés de l’ancien périmètre. Une stratégie non configurée rétablit les valeurs par défaut. Le compteur DiscardedSinceStart signale les retraits depuis le démarrage.

## Transport prévu pour le serveur

LocalOnly signifie que rien ne quitte le poste. Pour les essais avec un récepteur compatible, fournir une URL HTTPS complète sans paramètres et l’empreinte de 40 caractères du certificat machine dans LocalMachine\My, clé privée lisible par LocalService. Le POST JSON de schéma 1 porte Idempotency-Key. Le récepteur doit dédupliquer par Id et renvoyer le même GUID dans X-DeskRelay-Ack avec un statut 2xx. Sans confirmation, la file est conservée dans ses limites et réessayée après 1 à 60 minutes. Huit envois maximum par cycle.

L’agent 0.6 collecte jusqu’à 512 files d’impression locales avec pilote et port, y compris les files virtuelles. Les connexions par utilisateur peuvent être absentes. Lors de la mise à niveau, conservez le certificat et la destination. Contrôlez le premier nouveau relevé dans la console 0.6.
