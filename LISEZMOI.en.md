# DeskRelay 0.2.0 — Getting started

1. On Windows x64 with .NET Framework 4.8, compare `Get-FileHash .\DeskRelay.exe -Algorithm SHA256` with the matching line in SHA256SUMS.txt. The executable is unsigned.
2. Put the executable in a local directory writable only by trusted administrators. Windows requests elevation at launch.
3. The interface is in French. Open **Base de données** (database), create a group and site, then add a test printer using a Windows driver or a trusted INF file.
4. In **Installation**, check the site and selected queues before installing. Print a test page.

## Data and migration

Protect and back up `DeskRelay-data.json` beside the application. Keep databases, reports and archives private. Only work on systems you administer.

Sign in to Windows once to create the destination profile. Test restoring a small folder before moving the full selection. Store the password separately and retain the originals until verified. The 0.2.0 `.deskrelaymig` format cannot read older archives. Keep the original application for those files.

## Custom builds

Run `.\sources\build.ps1` from the source root in Windows PowerShell. The build uses the x64 .NET Framework compiler. The supplied driver catalog is empty. Optional resources for internal builds are `sources/Drivers.zip` with its corresponding catalog and `sources/GlpiTemplate.vbs`. GLPI deployment is unavailable without a template. Keep customized builds private.
