# DeskRelay 0.3.0 preview — User guide

[Français](LISEZMOI.md) · [Roadmap](ROADMAP.en.md)

**Preview** — Test in a separate folder with a copy of your data. The agent deployment module has been removed. Older records remain in the database. Printer management and Windows maintenance are still available.

## Standalone mode and retry

Run DeskRelay.exe without a server or agent. Before confirming a backup, check the selected profiles, size, destination and warnings. The storage estimate includes temporary files. After an interrupted restore, reopen the same archive and select the same destinations. DeskRelay compares existing files by size and SHA-256. Identical files are skipped. Conflicts are listed and kept intact. Compare them manually or restore into a separate profile. A failed backup must be restarted with a new archive.

## First run

1. On Windows x64 with .NET Framework 4.8, compare `Get-FileHash .\DeskRelay.exe -Algorithm SHA256` with the matching line in SHA256SUMS.txt. The executable is unsigned.
2. Put the executable in a local directory writable only by trusted administrators. Windows requests elevation at launch.
3. The interface is in French. Open **Base de données** (database), create a group and site, then add a test printer using a Windows driver or a trusted INF file.
4. In **Installation**, check the site and selected queues before installing. Print a test page.

## Set up a site and keep notes

Open **Base de données → Groupes et sites**. Create a group and a site, then double-click the site. Under **Équipements**, check the group, site and category before saving a record. Link a procedure to the equipment so the next technician can find it. Reopen the record to check the link.

Under **Échanges et sauvegardes**, save a complete JSON backup before changing many records. CSV exchanges individual records. A full restore replaces the active database. In **Fusionner des bases**, review conflicts in the preview before applying the merge. Keep the dated backup until you have checked the result.

## Install and check a printer

1. Under **Équipements**, select **Imprimante**. Enter the queue name and address or share, then select the matching x64 driver. A saved local INF path must remain accessible on the PC performing the installation.
2. Select the site under **Installation**. Start with one queue. In Windows printer properties, print a test page and check paper size and tray settings where supported.
3. If the job fails, read the log, check **Statut** and open **Diagnostic**. If the queue is reachable but output is wrong, confirm the model and driver before retrying. For a shared printer, check that its host is available.

## Collect an audit

1. In **Audit**, choose a protected working folder and select **Nouvel audit**. Collect the workstation information. Note any incomplete sections.
2. To resume, select the same folder and existing session. Avoid concurrent changes until you have tested shared access.
3. **Outils réseau** helps check connectivity for an authorized device. A missing reply is inconclusive. To include a completed inventory, use **Ajouter à l’audit** in **Scan réseau** and check **Scans réseau** in the audit.
4. Review the partial count. Double-click an incomplete record to see details. If another PC changes an incomplete record, refresh before exporting. Choose **Terminer l’audit** and save the Excel workbook. Check the machine records and any missing fields. Keep the session folder for future exports.

## Replace a workstation

1. On the old PC, close applications and ensure required cloud files are available offline. In **Migration de poste → Sauvegarder le poste**, select **Scanner le poste**. Review each profile, folder and printer. Include classic Outlook data if needed.
2. Save the archive to a separate drive or protected share with enough space. Choose a password of at least 12 characters. DeskRelay cannot recover it. The encrypted archive is read back before it receives its final name. Check the report for skipped files.
3. On the new PC, sign in once to create the destination profile. Open and verify the archive. Match each source profile to its intended destination. Restore a small selection and open the files before continuing. Existing files are kept. Review skipped items and errors.
4. Look under `Documents\DeskRelay-Restauration` for folders outside profiles. Reattach PST files from `Documents\DeskRelay-Outlook` in classic Outlook and reconnect accounts.
5. **Reprendre les imprimantes** handles RAW TCP/IP queues and shared connections when drivers are available. Review USB, WSD and LPR queues manually. **Applications et comptes** helps compare versions. Copied application folders may still require an installer and license.

### Protect your files

Protect and back up `DeskRelay-data.json` beside the application. Keep databases, reports and archives private. Only work on systems you administer.

Store the password separately and retain the originals until verified. The 0.2.0 `.deskrelaymig` format cannot read older archives. Keep the original application for those files.

## Windows maintenance

**Maintenance Windows** acts on the local PC. Review services, updates and installed software. Read the log and plan for a restart before making changes. Save work and prepare a rollback before uninstalling anything.

## Custom builds

Run `.\sources\build.ps1` from the source root in Windows PowerShell. The build uses the x64 .NET Framework compiler. The supplied driver catalog is empty. Internal builds can include a private Drivers.zip and a matching catalog.
