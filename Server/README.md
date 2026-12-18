# DeskRelay Server 0.6.0 — Guide pilote

[English](README.en.md)

Serveur Windows x64 facultatif, livré avec .NET 10. Les agents 0.6 initient les connexions. Portable reste autonome. Console web en français et en anglais. Les agents 0.4 restent compatibles.

## Console Web et mise à niveau

Portable continue de fonctionner seul. Sur une installation 0.5, effectuez une sauvegarde avec l’ancien exécutable, arrêtez-le et conservez le dossier de données. Le serveur 0.6 ajoute les tables des comptes et des notes à la première ouverture. Gardez une copie séparée de la sauvegarde initiale. En cas de retour en 0.5, utilisez la base antérieure.

Pour une nouvelle installation, suivez d’abord « Préparer le serveur ». Laissez le récepteur des agents sur le port 7443. Ouvrez une seconde fenêtre PowerShell dans le dossier du kit. Adaptez les exemples à votre certificat et à l’adresse de votre serveur.

~~~powershell
$exe = '.\DeskRelay.Server.exe'
$db = 'D:\DeskRelayData'
& $exe admin $db responsable
& $exe web $db 'EMPREINTE_SERVEUR' 192.0.2.10 7444
~~~

La commande admin demande deux fois un mot de passe de 14 à 128 caractères, sans l’afficher. Elle crée le premier compte ou rétablit les droits et le mot de passe d’un compte existant. Réservez l’accès à la base aux administrateurs de confiance. Aucun mot de passe par défaut.

Ouvrez **https://serveur.example.invalid:7444/** en remplaçant le nom par celui du certificat. Le navigateur doit faire confiance à sa chaîne. Seuls les navigateurs autorisés doivent pouvoir atteindre ce port. Utilisez un nom DNS réservé au serveur. Pour le gestionnaire de services Windows, le second processus utilise le nom DeskRelayWeb et la commande `web-service DIR EMPREINTE IP PORT`.

- **Consultation** permet de parcourir tout le parc et ses notes. Les filtres de site ne limitent pas les permissions.
- **Technicien** permet en plus de modifier la note partagée d’un poste.
- **Administrateur** permet aussi de créer et suspendre les comptes, de changer les rôles et de réinitialiser les mots de passe dans Utilisateurs. Vous ne pouvez pas modifier votre propre compte depuis la console.

Les sessions expirent après 30 minutes. Une modification de compte invalide ses sessions à la requête suivante. Après restauration, les comptes et les autorisations des agents sont suspendus. Réactivez d’abord un administrateur avec la commande admin.

Le tableau de bord se rafraîchit chaque minute quand il est visible. Le seuil de 24 h indique la fraîcheur du dernier contact, sans garantir que le poste est connecté. Un relevé partiel signale une difficulté de collecte. Ouvrez la fiche pour lire le détail. Les logiciels nécessitent IncludeSoftware=1. Les files d’impression nécessitent l’agent 0.6 et sont comptées par poste, y compris les files virtuelles. Une file installée uniquement dans une session utilisateur peut être absente. La collecte des audits à la demande est prévue pour 0.7.

## Préparer le serveur

1. Extrayez le kit dans un dossier réservé aux administrateurs et vérifiez les fichiers avec `Get-FileHash` et SHA256SUMS.txt. Cette préversion est non signée.
2. Préparez un répertoire NTFS local protégé pour SQLite, distinct des binaires. Réservez les droits de modification au compte serveur et aux administrateurs. Les inventaires et sauvegardes sont sensibles et ne sont pas chiffrés par SQLite. Utilisez un volume protégé et surveillez l’espace libre. L’historique ne se purge pas automatiquement.
3. Utilisez un certificat serveur TLS avec nom DNS correspondant à la future URL, clé privée accessible au compte serveur, usage authentification serveur et chaîne approuvée par les postes. Installez-le dans **Ordinateur local → Personnel**. La vérification de révocation de la chaîne serveur doit fonctionner sur les postes.
4. Depuis PowerShell dans le dossier du kit, remplacez les valeurs d’exemple. Utilisez une adresse locale de l’interface LAN. Limitez l’accès au port aux réseaux autorisés. Le programme ne modifie pas le pare-feu.

```powershell
$exe = '.\DeskRelay.Server.exe'
$db = 'D:\DeskRelayData'
& $exe --test-storage
& $exe --self-test
& $exe init $db
& $exe run $db 'EMPREINTE_SERVEUR' 192.0.2.10 7443
```

Le premier test vérifie la réception en mémoire et SQLite. Le second ouvre temporairement un port sur 127.0.0.1 et teste le TLS mutuel avec des certificats de test. Vérifiez le succès des deux tests avant utilisation. Le mode run reste au premier plan. Utilisez Ctrl+C pour l’arrêter. Les autres commandes peuvent être exécutées dans une seconde fenêtre avec les mêmes variables.

## Enregistrer un agent

1. Sur le poste pilote, installez [DeskRelay Agent 0.6](https://github.com/DupeHards/DeskRelay-Community/tree/feature/deskrelay-0.6/Agent). Attendez la création de `%ProgramData%\DeskRelayAgent\device.id`.
2. Préparez un certificat TLS individuel d’authentification client dans **Ordinateur local → Personnel**. Sa chaîne doit être approuvée sur le poste. Accordez à LocalService la lecture de cette clé privée seulement. Ne partagez jamais cette clé entre postes.
3. Sur le poste, utilisez l’empreinte Windows de 40 caractères, sans espaces. Exécutez en administrateur dans un dossier protégé.

```powershell
.\Export-Agent.ps1 -Thumbprint 'EMPREINTE_POSTE' -Directory .
```

4. Copiez le fichier public nommé GUID.cer sur le serveur. Confirmez séparément l’identité du poste, son GUID et l’empreinte SHA-256 de 64 caractères. Le nom du fichier détermine le poste autorisé. L’inscription remplace toute autorisation précédente pour ce GUID. Le serveur vérifie le certificat exact, ses dates, son usage et l’autorisation locale. En cas de perte ou révocation par votre autorité, révoquez aussi le poste dans DeskRelay.

```powershell
$id = 'GUID_DU_POSTE'
.\Register-Agent.ps1 -Database $db -Certificate ".\$id.cer" -ExpectedSha256 'SHA256_CONFIRME'
& $exe list $db
```

5. Dans la stratégie machine de l’agent, réglez **Endpoint** sur `https://serveur.example.invalid:7443/v1/inventory` avec votre nom DNS réel, et **Thumbprint** sur l’empreinte Windows du certificat du poste. Utilisez une valeur distincte par poste. Un changement de destination supprime les relevés de l’ancien périmètre et déclenche une nouvelle collecte. Les anciennes données locales ne sont pas transférées.
6. Sur le poste, vérifiez `DeskRelay.Agent.exe --status`. Sur le serveur, vérifiez le compteur puis consultez le dernier inventaire. La date de collecte détermine le dernier relevé, même si les messages arrivent en retard.

```powershell
& $exe list $db
& $exe latest $db $id
# Pour bloquer un poste, y compris sur une connexion déjà ouverte
& $exe revoke $db $id
```

Le serveur accepte uniquement POST /v1/inventory en HTTPS avec certificat client inscrit. Limite de 2 Mio. Le GUID Idempotency-Key doit correspondre au JSON. Une écriture validée renvoie 201 et X-DeskRelay-Ack. La répétition à l’identique renvoie 200. Un contenu différent avec le même identifiant renvoie 409. Un poste non autorisé est refusé pendant TLS ou reçoit 403. En cas de 400, vérifiez le format et l’horloge UTC du poste.

## Sauvegarde et reprise

```powershell
& $exe backup $db 'E:\Sauvegardes\parc-01.db'
& $exe restore 'D:\RepriseVide' 'E:\Sauvegardes\parc-01.db'
& $exe list 'D:\RepriseVide'
```

La sauvegarde en ligne doit utiliser un nouveau fichier. Restaurez uniquement une sauvegarde de confiance vers un dossier vide protégé. Vérifiez les compteurs. Toutes les autorisations sont suspendues à la restauration. Réinscrivez uniquement les certificats encore valides. Sauvegardez séparément les paramètres et le certificat serveur selon votre procédure interne. Arrêtez l’ancienne instance avant de lancer la nouvelle sur la base restaurée. Gardez la base initiale pour un retour arrière.

## Service facultatif

Le mode `service DIR EMPREINTE IP PORT` est réservé au gestionnaire de services Windows, sous le nom DeskRelayServer. Utilisez des chemins absolus, un compte dédié à droits limités et un accès en lecture à la clé TLS du serveur. Aucun service n’est installé par le simple lancement du kit.
