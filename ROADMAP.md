# DeskRelay — Feuille de route

[English](ROADMAP.en.md) · [Guide utilisateur](LISEZMOI.md) · [Accueil](README.md)

La [0.2.0](https://github.com/DupeHards/DeskRelay-Community/releases/tag/v0.2.0) est publiée. Les jalons suivants sont proposés, sans date de livraison fixée. Les cases indiquent les résultats à vérifier avant chaque publication.

## 0.2.1 — Premier démarrage et impression

- [ ] Expliquer dans l’interface comment créer le premier site avec une base vierge et indiquer les ressources facultatives absentes.
- [ ] Tester sur deux PC Windows x64 une file TCP/IP et une file partagée. Vérifier la page imprimée, le format et le bac lorsque le pilote le permet.
- [ ] Signaler un INF inaccessible avant installation et proposer de le sélectionner à nouveau.

## 0.3 — Migration et restauration

- [ ] Tester un transfert entre deux machines avec plusieurs profils fictifs, un PST et des fichiers déjà présents. Comparer les empreintes des fichiers restaurés et vérifier que les originaux restent intacts.
- [ ] Tester une archive tronquée, un mauvais mot de passe et un disque plein. Pour chaque échec, indiquer ce qui reste à reprendre.
- [ ] Distinguer dans le bilan les files recréées, les pilotes manquants et les opérations manuelles.

## 0.4 — Audits et données partagées

- [ ] Tester la reprise du même audit sur deux postes, y compris après interruption du partage. Vérifier les doublons et le contenu du classeur réexporté.
- [ ] Tester la fusion de bases contradictoires puis le retour à la sauvegarde. Contrôler les liens entre équipements et procédures.
- [ ] Vérifier le comportement sans modèle GLPI, puis tester une configuration de laboratoire jusqu’à réception de l’inventaire.

## 0.5 — Interface bilingue

- [ ] Détecter la langue de Windows, proposer un choix manuel français ou anglais et mémoriser ce choix.
- [ ] Vérifier les écrans, erreurs, rapports et textes d’aide dans les deux langues, y compris à 150 % de mise à l’échelle.

## 1.0 — Distribution stable

- [ ] Automatiser la compilation, les contrôles du paquet et les tests de restauration sur données fictives.
- [ ] Vérifier la mise à niveau et le retour à la version précédente sans perte de base. Documenter les formats compatibles.
- [ ] Préparer la signature du binaire dès qu’un certificat sera disponible et publier les empreintes de chaque fichier distribué.
