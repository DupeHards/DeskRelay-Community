# DeskRelay Server 0.6.0 — Pilot guide

[Français](README.md)

Optional Windows x64 server with .NET 10 included. Agents 0.6 initiate connections. Portable remains independent. French and English web console. Older 0.4 agents remain compatible.

## Web console and upgrade

Portable still runs independently. For a 0.5 upgrade, back up using the previous executable, stop it and keep the data directory. Server 0.6 adds tables for accounts and notes on first open. Retain the original backup separately for rollback to 0.5.

For a new installation, first follow “Prepare the server”. Leave the agent receiver running on port 7443. Open a second PowerShell session in the kit directory. Replace the sample values with your server certificate and IP address.

~~~powershell
$exe = '.\DeskRelay.Server.exe'
$db = 'D:\DeskRelayData'
& $exe admin $db manager
& $exe web $db 'SERVER_THUMBPRINT' 192.0.2.10 7444
~~~

The admin command prompts twice for a hidden 14–128 character password. It creates the first account or resets the password and grants admin rights to an existing account. Restrict database access to trusted administrators. No default password is provided.

Open **https://server.example.invalid:7444/** using the DNS name on the certificate. The browser must trust its chain. Restrict this port to authorized browsers. Use a dedicated hostname. For Windows Service Control Manager the second process uses the service name DeskRelayWeb and command `web-service DIR THUMBPRINT IP PORT`.

- **Viewer** can browse all sites and read notes. Site filters do not restrict access.
- **Technician** can also edit a shared note for each computer.
- **Administrator** can also create or disable accounts, change roles and reset passwords under Users. You cannot edit your own account through the console.

Sessions expire after 30 minutes. Account changes invalidate that account’s sessions on the next request. Restoring a backup disables all accounts and agents. Start by reactivating an administrator with the admin command.

The dashboard refreshes every minute while visible. The 24-hour contact threshold describes recency, not live connectivity. Partial records indicate collection issues. Open a device to see the details. Software requires IncludeSoftware=1. Printer queues require Agent 0.6 and are counted per device, including virtual printers. Per-user connections may be absent. On-demand audits are planned for 0.7.

## Prepare the server

1. Extract the unsigned preview into a directory writable only by trusted administrators. Check the files against SHA256SUMS.txt using `Get-FileHash`.
2. Prepare a protected local NTFS directory for SQLite, separate from the binaries. Limit modification rights to administrators and the server identity. SQLite does not encrypt these sensitive records or their backups. Use a protected volume and monitor disk usage. History is not automatically purged.
3. Install a server authentication certificate in **Local Computer → Personal**. Its DNS name must match the endpoint, its private key must be readable by the server identity and its chain must be trusted by the agents. Server chain revocation checks must work from each PC.
4. In PowerShell, from the kit directory, replace the example values. Bind to a local LAN address. Restrict the port to authorized networks. DeskRelay does not change firewall settings.

```powershell
$exe = '.\DeskRelay.Server.exe'
$db = 'D:\DeskRelayData'
& $exe --test-storage
& $exe --self-test
& $exe init $db
& $exe run $db 'SERVER_THUMBPRINT' 192.0.2.10 7443
```

The first test exercises the in-process handler and SQLite. The second temporarily listens on 127.0.0.1 and tests mutual TLS with synthetic certificates. Verify both before deployment. The run command stays in the foreground until Ctrl+C. Use a second PowerShell session with the same variables for administration.

## Enroll an agent

1. Install [DeskRelay Agent 0.6](https://github.com/DupeHards/DeskRelay-Community/tree/feature/deskrelay-0.6/Agent) on a pilot PC. Wait for `%ProgramData%\DeskRelayAgent\device.id`.
2. Install a unique TLS client authentication certificate in **Local Computer → Personal**. The PC must trust its chain. Give LocalService read access to that private key only. Never copy the key to another PC.
3. Use the 40-character Windows thumbprint with no spaces. Run this command as an administrator in a protected directory on the PC.

```powershell
.\Export-Agent.ps1 -Thumbprint 'PC_THUMBPRINT' -Directory .
```

4. Transfer the public GUID.cer file to the server. Independently confirm the device, GUID and 64-character SHA-256 fingerprint. The filename determines the authorized device. Registration replaces any previous authorization for that GUID. The server verifies the exact certificate, validity dates, usage and local enrollment. If the certificate is lost or revoked by the issuing authority, also revoke the device in DeskRelay.

```powershell
$id = 'DEVICE_GUID'
.\Register-Agent.ps1 -Database $db -Certificate ".\$id.cer" -ExpectedSha256 'VERIFIED_SHA256'
& $exe list $db
```

5. In machine policy, set **Endpoint** to `https://server.example.invalid:7443/v1/inventory` with the actual DNS name. Set **Thumbprint** individually per PC to the Windows client certificate thumbprint. Changing the endpoint drops records from the previous scope and triggers a new capture. Previous local snapshots are not transferred.
6. On the PC, check `DeskRelay.Agent.exe --status`. On the server, check the count and latest inventory. Capture time determines the latest record even with delayed delivery.

```powershell
& $exe list $db
& $exe latest $db $id
# To block the device, including on an existing connection
& $exe revoke $db $id
```

Only HTTPS POST /v1/inventory with an enrolled client certificate is accepted. Payload limit is 2 MiB. The Idempotency-Key GUID must match the JSON. A committed insert returns 201 and X-DeskRelay-Ack. An identical retry returns 200. Different bytes under the same ID return 409. Unauthorized clients fail TLS or receive 403. For 400, check the payload and PC clock.

## Backup and recovery

```powershell
& $exe backup $db 'E:\Backups\fleet-01.db'
& $exe restore 'D:\EmptyRecoveryFolder' 'E:\Backups\fleet-01.db'
& $exe list 'D:\EmptyRecoveryFolder'
```

Use a new file for each online backup. Restore only trusted backups into an empty protected directory. Check record counts. All authorizations are suspended on restore. Re-enroll only certificates still in use. Back up configuration and the server certificate separately under your own procedures. Stop the previous instance before starting the new instance on the restored database. Keep the original database for rollback.

## Optional service

The `service DIR THUMBPRINT IP PORT` command is for Windows Service Control Manager under the name DeskRelayServer. Use absolute paths, a dedicated limited account and read access to the server TLS key. Running the kit does not install a service.
