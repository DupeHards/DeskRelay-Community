# DeskRelay 0.2.0 — Guide de démarrage

1. Sur Windows x64 avec .NET Framework 4.8, comparez le résultat de `Get-FileHash .\DeskRelay.exe -Algorithm SHA256` à la ligne correspondante de SHA256SUMS.txt. Le fichier est non signé.
2. Placez l’exécutable dans un dossier local où seuls les administrateurs autorisés peuvent écrire. Le lancement demande une élévation de privilèges.
3. Dans **Base de données**, créez un groupe et un site. Ajoutez une imprimante de test avec un pilote Windows ou un fichier INF de confiance.
4. Dans **Installation**, vérifiez le site et les files cochées avant de lancer l’installation. Imprimez une page de test.

## Données et migrations

Protégez et sauvegardez `DeskRelay-data.json` à côté du programme. Ne publiez ni cette base, ni les rapports, ni les archives. Limitez les interventions aux postes que vous administrez.

Pour une migration, créez d’abord le profil cible en ouvrant une session Windows. Testez la restauration d’un petit dossier avant le transfert complet. Gardez le mot de passe séparément et conservez les originaux jusqu’à vérification. Le format `.deskrelaymig` de la version 0.2.0 ne lit pas les anciennes archives. Conservez leur logiciel d’origine.

## Compilation personnalisée

Depuis la racine des sources, lancez `.\sources\build.ps1` dans Windows PowerShell. Le programme utilise le compilateur .NET Framework x64. Le catalogue fourni est vide. Pour une compilation interne, les ressources facultatives sont `sources/Drivers.zip` avec son catalogue adapté et `sources/GlpiTemplate.vbs`. Sans modèle, le déploiement GLPI est indisponible. Gardez les compilations personnalisées privées.
