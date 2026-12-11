# ADM

Windows connection manager (C# WPF, .NET 10) that opens **RDP and SSH sessions through CyberArk** (PSM, PSMP, PVWA) in tabs, in the spirit of Remote Desktop Manager. Built to run on Citrix without administrator rights: one self-contained `ADM.exe`, per-user data in the user profile.

## Features

- **CyberArk platforms** come from the IT team in `adm-config.json` (see below). Users never type a PSM address.
- **Tree of folders and entries**: nested folders with type (Folder, Domain, Site, Company, Customer), icon, colours and up to 5 custom fields. Entries inherit the platform, the support account and the Linux account from their folders (shown greyed "Inherited from …", can be overridden).
- **Variables** (Settings › Variables): user-defined `$NAME$` values marked **Windows** (support accounts such as `ZZAGOP001`) or **Linux** (`account#address`). Built-ins: `$NAME$`, `$USER$`, `$PARENT_NAME$`, `$DOMAIN_NAME$`, `$CUSTOM_FIELDn$`, `$SITE_CUSTOM_FIELDn$`.
- **Windows (PSM-RDP)**: integrated RDP client (mstscax ActiveX) in tabs, all RDP options, detach/reattach, reconnect (Ctrl+Shift+R). ADM connects to the PSM and starts `psm /u <account> /a <server> /c PSM-RDP`.
- **Linux (PSM-SSH)**: integrated SSH terminal tab (SSH.NET + xterm.js in WebView2) through PSMP with `vaultUser@account#address@server@psmpHost`. The key is an MFA caching SSH key generated through the PVWA API, kept encrypted in memory only and regenerated when refused. Host keys are trusted on first use.
- **PSM login** per platform (Settings › PSM connection), one method each:
  - **KeePass**: the AdmKeePassBridge plugin answers ADM; the master password is always typed in KeePass itself, never in ADM. Several `.kdbx` files supported; KeePass.exe is detected automatically.
  - **Keeper**: Keeper SSO sign-in in an embedded window, credentials read from the vault.
  - **Manual entry**: login saved, password asked at first connection and optionally kept (encrypted, in memory) until ADM closes.
- **PVWA (SSO)**: sign-in to the PVWA through the SAML identity provider, account list, PSM connection to a typed target, HTML5 gateway sessions in tabs.
- **Emergency** access to local accounts (safes ending with `emergencySafeSuffix`): connect without seeing the password, or show/copy it, with a justification.
- **Quick connect**: Windows or Linux server typed on the fly, optionally saved as an entry. Quick search (Ctrl+F) over the tree.
- **Home**: favourites, last connections with Reconnect, platform status. History tab.
- **Import / Export**: `.rdm` (Remote Desktop Manager, incl. KeePass credentials and personal variables), `.rdp`, `.json` (ADM, passwords only encrypted with an export password), `.csv`.
- **Appearance**: icon colour, tree text colour and tab colour per entry or folder (Automatic / Custom / Inherited), light and dark themes, accent colour.
- **Accessibility**: overall size, text size per part of the window (Ctrl+wheel, Ctrl+0), row height, font.
- French and English interface.

## IT configuration

`adm-config.json` next to `ADM.exe`, or the path in the `ADM_CONFIG` environment variable (e.g. a share). Example: [`deploy/adm-config.example.json`](deploy/adm-config.example.json). Keys are read whatever their case. Older files (`kind: onPrem`, `defaultMethod: pvwa`, `psmpHost` on a PSM platform) are still understood.

| Key | Meaning |
|---|---|
| `platforms[].id`, `name` | Platform identifier and display name |
| `platforms[].kind` | `psm` (Windows/vSphere through the PSM, login from KeePass, Keeper or typed), `pvwa` (Windows/vSphere opened by the PVWA, SSO, nothing to set), `psmp` (Linux through the PSMP with the MFA caching key; one per company), `privilegeCloud` |
| `platforms[].enabled` | `false` = shown greyed "inactif", never used (default `true`) |
| `platforms[].psmHost`, `rdpPort` | PSM for RDP; on a `psmp` platform, `psmHost` (or `psmpHost`) is the PSMP |
| `platforms[].sshPort` | PSMP SSH port (22) |
| `platforms[].pvwaUrl` | PVWA (`…/PasswordVault`): PVWA connections, and the MFA caching key of `psmp` |
| `platforms[].accountSafeFilter` | `pvwa`: optional safe filter |
| `emergencyPvwaUrl`, `emergencySamlStartUrl`, `emergencySafeSuffix` | Emergency access |
| `defaultLanguage` | `fr` or `en` |
| `logLevel`, `logRetentionDays` | Journal: `info` (default) or `debug`; days kept (default 14). Files: `%LOCALAPPDATA%\ADM\logs\adm-YYYY-MM-DD.log` (+ `keepass-bridge-YYYY-MM-DD.log`), IDs only, never names nor secrets |
| `supportUrl`, `supportEmail` | Optional support contact shown in Paramètres › À propos |

## KeePass plugin

`src/AdmKeePassBridge` builds `AdmKeePassBridge.dll` (.NET Framework 4.8, KeePass 2.50 or later). The IT team drops it into KeePass's `Plugins` folder; a prebuilt copy is in [`deploy/Plugin KeePass`](deploy/Plugin%20KeePass).

- Named pipe `ADM.KeePassBridge.<domain>.<user>.<session>`, reachable only by the current Windows user; only an `ADM.exe` process gets an answer.
- ADM lists groups, titles and logins (never passwords) to pick an entry, stored by UUID. If the database is locked, KeePass shows its own unlock prompt.

## User files

| File | Location |
|---|---|
| Settings | `%APPDATA%\ADM\settings.json` |
| Entries, folders, templates | `%APPDATA%\ADM\entries.json` (path can be changed in Settings › Storage) |
| Keeper device | `%APPDATA%\ADM\keeper-device.dat` (DPAPI) |
| Crash journal | `%LOCALAPPDATA%\ADM\crash.log` |
| SSH diagnostic journal (no keys, no passwords) | `%LOCALAPPDATA%\ADM\ssh.log` |

Passwords are never written to disk by ADM, except RDP passwords of direct entries (DPAPI) and encrypted `.json` exports.

## Repository

- `src/Adm.Core`: models, JSON storage, inheritance and variables, PSM/PSMP commands, PVWA, KeePass and Keeper clients, import/export (cross-platform, unit tested).
- `src/Adm.App`: WPF application.
- `src/AdmKeePassBridge`: KeePass 2 plugin.
- `tests/Adm.Core.Tests`: xUnit tests.

## Build

```powershell
dotnet build ADM.sln
dotnet test tests/Adm.Core.Tests
dotnet publish src/Adm.App -c Release -o publish -p:PublishSingleFile=true   # self-contained win-x64
```

GitHub Actions (`.github/workflows/build.yml`) builds and tests on every push. Each green build of `ui-v1` is published as the **dev** prerelease (`ADM.exe` + `AdmKeePassBridge.dll`).
