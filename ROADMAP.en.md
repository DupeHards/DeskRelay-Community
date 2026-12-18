# DeskRelay roadmap

[Français](ROADMAP.md) · [Guide](LISEZMOI.en.md) · [Public release 0.2.0](https://github.com/DupeHards/DeskRelay-Community/releases/tag/v0.2.0)

DeskRelay will keep its standalone mode. For continuous fleet monitoring, Windows agents will send inventory to an optional local server. Technicians will run audits from its web console. No cloud service will be required.

## 0.3 — Portable and migration · in validation

- [x] Separate audit and migration models from the user interface and centralize standalone module registration.
- [x] Integrate the logo, retain printing, discovery and local maintenance, and remove third-party agent deployment.
- [x] Estimate storage before backup, read back encrypted archives and distinguish identical files from conflicts without overwriting either.
- [x] Warn before closing partial audits and detect newly incomplete records during export.
- [ ] Test profiles, PST files, printers, a full disk and network interruption across two PCs. Check manual recovery and driver reporting.

## 0.4 — DeskRelay Agent · pilot preview

- [x] Optional automatic Windows service, x64 MSI, bilingual GPO templates and read-only inventory.
- [x] Test configurable collection, bounded storage and simulated retry after loss of acknowledgement.
- [ ] Validate installation, reboot, GPO deployment and removal on a pilot OU. Test live mutual TLS with server 0.5.

## 0.5 — DeskRelay Server · pilot preview

- [x] Local HTTPS API, device enrollment and revocation by individual certificate, central SQLite database.
- [x] Check duplicate delivery, conflicting IDs, mutual TLS, backups and isolated recovery with synthetic devices.
- [ ] Validate an installed agent and server on two PCs with real machine certificates, network interruption and certificate rotation.

## 0.6 — Web console · pilot preview

- [x] Bilingual dashboard, device records, software, printer queues, last contact and partial data.
- [x] Local users, administrator, technician and viewer roles. Test sessions and revocation over HTTPS.
- [ ] Validate an upgrade and printer inventory across physical workstations.

## 0.7 — Centralized audits

Run an audit for one PC, a selection, a site or the entire fleet. Track pending PCs and partial results. Compare inventories before and after migration, export Excel details and a PDF summary.

## 0.8 — History, alerts and multiple sites

Group PCs by site, track changes and configure thresholds and retention. Test scoped permissions and suppress repetitive alerts.

## 0.9 — Stabilization

Verify permissions, certificate renewal, logs, upgrades and rollback. Complete French and English interfaces and test GPO deployment.

## 1.0 — Stable distribution

Publish three separate downloads with hashes and documentation. **Portable** works independently. **Agent** collects inventory. **Server** includes the web console. Verify binary signing and version compatibility before distribution.

Milestones have no fixed dates. Security and regression testing apply throughout.
