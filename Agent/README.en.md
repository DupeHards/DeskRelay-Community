# DeskRelay Agent 0.6.0 — Deployment guide

[Français](README.md)

**Unsigned Windows x64 preview.** The agent is optional. DeskRelay Portable 0.3 runs without an agent or server. The MSI bundles .NET 10 and leaves Portable untouched. No server or console is included.

## Pilot installation

1. Extract the kit to a protected folder. Compare `Get-FileHash .\DeskRelay-Agent-0.6.0-win-x64.msi` with SHA256SUMS.txt.
2. On a test PC, open an elevated PowerShell session, run the following command and wait for Windows Installer to finish.

```powershell
msiexec.exe /i "DeskRelay-Agent-0.6.0-win-x64.msi" /qn /norestart /L*v "$env:TEMP\DeskRelay-install.log"
```

3. Run `.\Verify-Installation.ps1` after the first capture and repeat after reboot. DeskRelayAgent starts automatically under LocalService. No inbound port is required.
4. From `C:\Program Files\DeskRelay Agent`, run `.\DeskRelay.Agent.exe --status` for current state, `--check` for configuration or `--self-test` for an isolated test without transmission.
5. Remove a manual installation with `msiexec.exe /x "DeskRelay-Agent-0.6.0-win-x64.msi" /qn /norestart`. Data remains under `%ProgramData%\DeskRelayAgent`. Apply your retention policy and never clone device.id to another PC.

## Group Policy

- Store the MSI on a versioned UNC path such as `\\server\software\DeskRelay\0.6.0\DeskRelay-Agent-0.6.0-win-x64.msi`. Grant target computer accounts read access and restrict writes to deployment administrators.
- Link a new GPO to a pilot OU only. Under **Computer Configuration → Policies → Software Settings → Software installation**, add the UNC package and select **Assigned**. Ensure network availability at startup.
- Copy the contents of GPO into PolicyDefinitions, preserving fr-FR and en-US. Configure inventory under **Computer Configuration → Policies → Administrative Templates → DeskRelay**. No additional startup script is needed.
- Restart a pilot PC. Check `gpresult /scope computer /r` and run the verification script. Test pause and resume before expanding scope. Remove assigned packages through the GPO and verify at the next startup.

## Collection and retention

The service reads the PC name, Windows version, processor, physical memory, model and fixed drive capacity. Machine-wide software names and versions are optional. No document collection, passwords, user history or remote commands. The agent stores sensitive JSON records without application-level encryption. The state directory is restricted to SYSTEM, administrators and LocalService.

Machine settings under `HKLM\SOFTWARE\Policies\DeskRelay\Agent` are refreshed each cycle, about once per minute outside transfers.

| Setting | Value |
| --- | --- |
| Enabled | Defaults to 1. Disabling the policy pauses capture and delivery without clearing the queue. |
| IntervalMinutes | Default 360, range 5–10,080 minutes. Capture at startup. |
| MaxSnapshots | Default 48, range 1–168. Maximum 2 MiB per record. Oldest removed first. |
| IncludeSoftware | Default 0, set 1 for up to 2,000 software entries. |
| Group, Site | Optional labels, 80 characters each. |
| Endpoint, Thumbprint | Leave both empty for local operation in 0.6. |

**Important** — Changing group, site, software scope or destination discards records from the previous scope. An unconfigured policy restores defaults. DiscardedSinceStart counts removals since startup.

## Planned server protocol

LocalOnly means no inventory is sent. To test a compatible receiver, supply a complete HTTPS URL without query parameters and the 40-character thumbprint of a machine certificate in LocalMachine\My with private key access for LocalService. The schema 1 JSON POST uses Idempotency-Key. The receiver must deduplicate by Id and return that GUID in X-DeskRelay-Ack with a 2xx response. Without acknowledgement, queued data stays within retention limits and retries after 1–60 minutes. Up to eight uploads per cycle.

Agent 0.6 reports up to 512 machine-wide print queues with driver and port, including virtual printers. Per-user connections may be absent. Use the same enrollment certificate and endpoint when upgrading. Check the first new capture in the 0.6 console.
