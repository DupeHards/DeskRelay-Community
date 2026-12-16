# DeskRelay roadmap

[Français](ROADMAP.md) · [User guide](LISEZMOI.en.md) · [Home](README.md)

[0.2.0](https://github.com/DupeHards/DeskRelay-Community/releases/tag/v0.2.0) is available. The following milestones are proposals with no fixed release dates. Each checklist defines what to verify before release.

## 0.2.1 — First run and printing

- [ ] Explain how to create the first site in an empty database and identify missing optional resources in the interface.
- [ ] Test a TCP/IP queue and a shared queue on two Windows x64 PCs. Verify printed output, paper size and tray selection where supported.
- [ ] Flag unavailable INF files before installation and let the technician select a replacement.

## 0.3 — Migration and recovery

- [ ] Move multiple fictitious profiles, a PST and files with existing destination names between two PCs. Compare restored file hashes and verify the originals remain intact.
- [ ] Test a truncated archive, an incorrect password and a full disk. Identify remaining work after each failure.
- [ ] List recreated queues, missing drivers and manual tasks separately in the final report.

## 0.4 — Audits and shared data

- [ ] Resume one audit on two PCs, including after a share disconnects. Check for duplicates and verify the exported workbook again.
- [ ] Merge conflicting databases and restore the backup. Verify links between equipment and procedures.
- [ ] Check behavior without a GLPI template, then verify inventory delivery in a lab configuration.

## 0.5 — Bilingual interface

- [ ] Detect the Windows language and remember a manual choice of English or French.
- [ ] Review screens, errors, reports and help in both languages, including at 150% display scaling.

## 1.0 — Stable distribution

- [ ] Automate builds, package checks and restore tests with synthetic data.
- [ ] Verify upgrades and rollback without database loss. Document compatible formats.
- [ ] Prepare executable signing when a certificate becomes available and publish hashes for each distributed file.
