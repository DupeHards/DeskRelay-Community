# DeskRelay 0.3.0 — Préversion — Guide utilisateur

[English](LISEZMOI.en.md) · [Feuille de route](ROADMAP.md)

**Préversion** — Testez dans un dossier séparé avec une copie de vos données. Le module de déploiement d’agent a été retiré. Les anciennes fiches restent dans la base. La gestion des imprimantes et la maintenance Windows restent disponibles.

## Mode autonome et reprise

Lancez DeskRelay.exe sans serveur ni agent. Avant de confirmer une sauvegarde, contrôlez les profils, le volume, la destination et les avertissements. L’estimation inclut les fichiers temporaires. Après une interruption de restauration, rouvrez la même archive avec les mêmes destinations. DeskRelay compare la taille et les empreintes SHA-256. Les fichiers identiques sont ignorés et les conflits sont signalés sans écrasement. Comparez-les manuellement ou restaurez dans un profil distinct. Une sauvegarde interrompue doit être relancée dans une nouvelle archive.

## Premier lancement

1. Sur Windows x64 avec .NET Framework 4.8, comparez le résultat de `Get-FileHash .\DeskRelay.exe -Algorithm SHA256` à la ligne correspondante de SHA256SUMS.txt. Le fichier est non signé.
2. Placez l’exécutable dans un dossier local où seuls les administrateurs autorisés peuvent écrire. Le lancement demande une élévation de privilèges.
3. Dans **Base de données**, créez un groupe et un site. Ajoutez une imprimante de test avec un pilote Windows ou un fichier INF de confiance.
4. Dans **Installation**, vérifiez le site et les files cochées avant de lancer l’installation. Imprimez une page de test.

## Organiser un site et documenter une intervention

Ouvrez **Base de données → Groupes et sites**. Créez un groupe puis un site et double-cliquez sur le site. Dans **Équipements**, vérifiez le groupe, le site et la catégorie avant d’enregistrer la fiche. Associez une procédure à l’équipement pour faciliter la prochaine intervention. Rouvrez la fiche pour contrôler le lien.

Dans **Échanges et sauvegardes**, sauvegardez la base complète en JSON avant toute modification en série. Le CSV sert aux échanges de fiches. Une restauration complète remplace la base active. Dans **Fusionner des bases**, examinez les conflits dans l’aperçu avant de valider. Gardez la sauvegarde datée jusqu’au contrôle du résultat.

## Installer et vérifier une imprimante

1. Dans **Équipements**, choisissez **Imprimante**. Indiquez le nom de la file et l’adresse ou le partage, puis sélectionnez le pilote x64 adapté. Si vous enregistrez un chemin INF local, il doit rester accessible depuis le poste d’installation.
2. Choisissez le site dans **Installation**. Commencez par une seule file. Dans les propriétés Windows de l’imprimante, imprimez une page de test puis vérifiez le format et le bac si le pilote le permet.
3. En cas d’échec, lisez le journal, consultez **Statut** puis ouvrez **Diagnostic**. Si la file répond mais que le résultat est incorrect, confirmez le modèle et le pilote. Pour une imprimante partagée, vérifiez la disponibilité du poste hôte.

## Réaliser un audit

1. Dans **Audit**, choisissez un dossier de travail protégé puis **Nouvel audit**. Relevez les informations du poste et notez les rubriques incomplètes.
2. Pour reprendre, sélectionnez le même dossier et la session existante. Évitez les modifications simultanées tant que le partage n’a pas été testé.
3. **Outils réseau** permet de vérifier la connectivité d’un équipement autorisé. Une absence de réponse ne suffit pas à conclure. Pour joindre un inventaire terminé, utilisez **Ajouter à l’audit** dans **Scan réseau**, puis vérifiez l’onglet **Scans réseau** de l’audit.
4. Contrôlez le nombre de relevés partiels. Double-cliquez sur une ligne incomplète pour lire le détail. Si un autre PC modifie un relevé incomplet, actualisez avant d’exporter. Cliquez sur **Terminer l’audit** et enregistrez le classeur Excel. Contrôlez les postes et les champs manquants. Gardez le dossier de session pour les prochains exports.

## Remplacer un poste

1. Sur l’ancien PC, fermez les applications et vérifiez que les fichiers cloud nécessaires sont disponibles hors connexion. Dans **Migration de poste → Sauvegarder le poste**, choisissez **Scanner le poste**. Contrôlez chaque profil, dossier et imprimante. Ajoutez les données Outlook classique si nécessaire.
2. Enregistrez l’archive sur un disque distinct ou un partage protégé avec assez d’espace. Choisissez un mot de passe d’au moins 12 caractères. DeskRelay ne peut pas le récupérer. L’archive chiffrée est relue avant de recevoir son nom définitif. Vérifiez le bilan des fichiers omis.
3. Sur le nouveau PC, ouvrez une session Windows pour créer le profil cible. Ouvrez et vérifiez l’archive. Associez chaque profil à sa destination. Restaurez quelques fichiers et ouvrez-les avant de poursuivre. Les fichiers déjà présents sont conservés. Examinez les éléments ignorés et les erreurs.
4. Retrouvez les dossiers hors profil dans `Documents\DeskRelay-Restauration`. Rattachez les PST de `Documents\DeskRelay-Outlook` dans Outlook classique et reconnectez les comptes.
5. **Reprendre les imprimantes** traite les files RAW TCP/IP et les connexions aux partages si les pilotes sont disponibles. Vérifiez manuellement les files USB, WSD et LPR. **Applications et comptes** aide à comparer les versions. Les dossiers applicatifs copiés peuvent encore nécessiter un installateur et une licence.

### Protéger les fichiers

Protégez et sauvegardez `DeskRelay-data.json` à côté du programme. Ne publiez ni cette base, ni les rapports, ni les archives. Limitez les interventions aux postes que vous administrez.

Gardez le mot de passe séparément et conservez les originaux jusqu’à vérification. Le format `.deskrelaymig` de la version 0.2.0 ne lit pas les anciennes archives. Conservez leur logiciel d’origine.

## Maintenance Windows

**Maintenance Windows** agit sur le PC local. Consultez les services, les mises à jour et les logiciels installés. Lisez le journal et prévoyez un éventuel redémarrage avant d’intervenir. Enregistrez le travail et préparez un retour arrière avant toute désinstallation.

## Compilation personnalisée

Depuis la racine des sources, lancez `.\sources\build.ps1` dans Windows PowerShell. Le programme utilise le compilateur .NET Framework x64. Le catalogue fourni est vide. Les compilations internes peuvent inclure une archive Drivers.zip privée et son catalogue.
