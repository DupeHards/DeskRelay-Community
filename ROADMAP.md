# DeskRelay — Feuille de route

[English](ROADMAP.en.md) · [Guide](LISEZMOI.md) · [Version publique 0.2.0](https://github.com/DupeHards/DeskRelay-Community/releases/tag/v0.2.0)

DeskRelay conserve son mode autonome. Pour un parc suivi en continu, des agents Windows transmettront leur inventaire à un serveur local facultatif. Le technicien lancera les audits depuis sa console web. Aucun service cloud ne sera requis.

## 0.3 — Portable et migration · en validation

- [x] Séparer les modèles d’audit et de migration de l’interface et centraliser le chargement des modules autonomes.
- [x] Intégrer le logo, conserver l’impression, la découverte et la maintenance locale. Retirer le déploiement d’agent tiers.
- [x] Présenter le volume avant sauvegarde, relire l’archive chiffrée et distinguer les fichiers identiques des conflits sans écrasement.
- [x] Avertir avant la clôture d’un audit partiel et détecter tout nouveau relevé incomplet lors de l’export.
- [ ] Valider sur deux PC les profils, les PST, les imprimantes, un disque plein et une interruption réseau. Vérifier la reprise manuelle et le bilan des pilotes.

## 0.4 — DeskRelay Agent · préversion pilote

- [x] Service Windows automatique facultatif, MSI x64, modèles GPO bilingues et inventaire en lecture seule.
- [x] Tester la collecte configurable, la file limitée et la reprise avec accusé de réception simulé.
- [ ] Valider installation, redémarrage, GPO et désinstallation sur une unité pilote. Tester le TLS mutuel avec le serveur 0.5.

## 0.5 — DeskRelay Server · préversion pilote

- [x] API HTTPS locale, inscription et révocation par certificat individuel, base SQLite centralisée.
- [x] Tester les doublons, les conflits, le TLS mutuel, la sauvegarde et la reprise isolée avec des postes fictifs.
- [ ] Valider un agent et un serveur sur deux PC avec certificats machine, coupure réseau et rotation du certificat.

## 0.6 — Console web · préversion pilote

- [x] Tableau de bord bilingue, postes, logiciels, files d’impression, dernier contact et données partielles.
- [x] Comptes locaux et rôles administration, technique et consultation. Tests des sessions et révocations en HTTPS.
- [ ] Valider la mise à niveau et les inventaires d’impression sur plusieurs postes physiques.

## 0.7 — Audits centralisés

Lancer un audit sur un poste, une sélection, un site ou tout le parc. Suivre les postes en attente et les résultats partiels. Comparer les relevés avant et après migration, exporter les détails Excel et une synthèse PDF.

## 0.8 — Historique, alertes et multisite

Regrouper les postes par site, suivre les changements, régler les seuils et la durée de conservation. Tester les droits par périmètre et limiter les alertes répétitives.

## 0.9 — Stabilisation

Vérifier les permissions, le renouvellement des certificats, les journaux et la mise à niveau avec retour arrière. Finaliser les interfaces française et anglaise et tester les déploiements GPO.

## 1.0 — Distribution stable

Publier trois téléchargements distincts avec empreintes et documentation. **Portable** reste utilisable seul. **Agent** assure la collecte. **Server** inclut la console web. Valider la signature des binaires et la compatibilité des versions avant diffusion.

Les jalons sont proposés sans date fixe. La sécurité et les tests de non-régression s’appliquent à chaque étape.
