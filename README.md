# ADM

**ADM** is a Windows connection manager that opens **RDP, SSH and vSphere sessions through CyberArk** (PSM, PSMP, PVWA) in tabs, in the spirit of Remote Desktop Manager. It is built to run on Citrix without administrator rights: one self-contained `ADM.exe` (C# WPF, .NET 10), per-user data in the user profile.

![ADM main window: tree of folders and servers, Home with favourites and last connections](https://github.com/Falthor/ADM/raw/screenshots/main.png)

## How it works

```mermaid
flowchart LR
    U[User] --> A[ADM]
    A -- "Windows / vSphere (RDP)" --> PSM[CyberArk PSM]
    A -- "Linux (SSH + MFA caching key)" --> PSMP[CyberArk PSMP]
    A -- "SSO, HTML5 gateway" --> PVWA[CyberArk PVWA]
    PSM --> S[(Target servers)]
    PSMP --> S
    PVWA --> S
    K[KeePass / Keeper / typed] -. "PSM login" .-> A
    IT[adm-config.json from IT] -. platforms .-> A
```

- The IT team describes the CyberArk platforms once in `adm-config.json`: users never type a PSM address.
- Users organise their servers in folders. Platform, support account and Linux account are inherited from the folders, so an entry is often just a server name.
- The PSM login comes from KeePass (through a plugin, the master password stays in KeePass), from Keeper, or is typed by hand.

## Features

| | |
|---|---|
| ![Import preview of an ADM file](https://github.com/Falthor/ADM/raw/screenshots/import.png) | **Import** from Remote Desktop Manager (`.rdm`, including KeePass credentials and personal variables), `.rdp`, `.csv` or ADM `.json`, with a preview: types, duplicates, platform mapping and variables to fill. Export to the same formats. |
| ![Add entry window](https://github.com/Falthor/ADM/raw/screenshots/add-entry.png) | **Add an entry**: CyberArk Windows, Linux, vSphere or Emergency sessions, classic RDP, or one of the folder types (Folder, Domain, Site, Company, Application, vSphere). |
| ![Windows entry inheriting its platform and account](https://github.com/Falthor/ADM/raw/screenshots/entry.png) | **Inheritance**: an entry shows what it gets from its folders, greyed "Inherited from …", and can override it. `$VARIABLES$` such as `$NAME$.$DOMAIN_NAME$` build the target address. |
| ![Application folder with custom fields](https://github.com/Falthor/ADM/raw/screenshots/folder.png) | **Folders** with type, colour and up to 5 custom fields (`$CUSTOM_FIELDn$`, `$APPLICATION_CUSTOM_FIELDn$`…), default RDP settings and credentials for the entries below. |
| ![Settings, PSM connection page](https://github.com/Falthor/ADM/raw/screenshots/settings.png) | **PSM login per platform**: KeePass entry, Keeper record, typed by hand, or PVWA single sign-on. |
| ![Journal tab](https://github.com/Falthor/ADM/raw/screenshots/journal.png) | **Journal**: daily log with levels and categories, IDs instead of names, search, live view and a support export. |

**Themes**: dark, light, light grey and blue, with an accent colour.

| Light | Light grey | Blue |
|---|---|---|
| ![Light theme](https://github.com/Falthor/ADM/raw/screenshots/theme-light.png) | ![Light grey theme](https://github.com/Falthor/ADM/raw/screenshots/theme-gray.png) | ![Blue theme](https://github.com/Falthor/ADM/raw/screenshots/theme-blue.png) |

### Everything ADM does

- **Windows (PSM-RDP)**: integrated RDP client (mstscax ActiveX) in tabs, all RDP options, detach/reattach, reconnect (Ctrl+Shift+R). ADM connects to the PSM and starts `psm /u <account> /a <server> /c PSM-RDP`.
- **Linux (PSM-SSH)**: integrated SSH terminal tab (SSH.NET + xterm.js in WebView2) through the PSMP with `vaultUser@account#address@server@psmpHost`. The MFA caching SSH key is generated through the PVWA API, kept encrypted in memory only and regenerated when refused.
- **vSphere (PSM-VSPHERE)**: vCenter consoles through the PSM, with the vSphere account inherited from vSphere folders.
- **PVWA (SSO)**: sign-in through the SAML identity provider, account search, PSM connection to a typed target, HTML5 gateway sessions in tabs.
- **Emergency** access to local accounts (safes ending with `emergencySafeSuffix`): connect without seeing the password, or show/copy it, with a justification.
- **Classic RDP** outside CyberArk, with a login/password (DPAPI), "My credentials", a KeePass entry, or inherited from the folder.
- **Quick connect** to a server typed on the fly, **quick search** (Ctrl+F), favourites, history, Home with the last connections.
- **Variables** (Settings › Variables): personal `$NAME$` values for Windows support accounts or Linux `account#address`.
- **Appearance and accessibility**: icon, text and tab colours per entry or folder, text size per part of the window (Ctrl+wheel), row height, font.
- **Keyboard shortcuts** editable in Settings › Shortcuts. French and English interface.

## Quick start

1. Get `ADM.exe` from your IT team (or the **dev** prerelease) with its `adm-config.json`.
2. Open **Settings › PSM connection** and choose, for each platform, where your PSM login comes from.
3. Import your Remote Desktop Manager export with **Import › .rdm**, or try ADM with the demo file [`docs/demo/adm-demo.json`](docs/demo/adm-demo.json) (**Import › .json**).
4. Double-click a server to connect.

## Deployment (IT team)

### IT configuration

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

### KeePass plugin

`src/AdmKeePassBridge` builds `AdmKeePassBridge.dll` (.NET Framework 4.8, KeePass 2.50 or later). The IT team drops it into KeePass's `Plugins` folder; a prebuilt copy is in [`deploy/Plugin KeePass`](deploy/Plugin%20KeePass).

- Named pipe `ADM.KeePassBridge.<domain>.<user>.<session>`, reachable only by the current Windows user; only an `ADM.exe` process gets an answer.
- ADM lists groups, titles and logins (never passwords) to pick an entry, stored by UUID. If the database is locked, KeePass shows its own unlock prompt.

## User files

| File | Location |
|---|---|
| Settings | `%APPDATA%\ADM\settings.json` |
| Entries, folders, templates | `%APPDATA%\ADM\entries.json` (path can be changed in Settings › Storage) |
| Keeper device | `%APPDATA%\ADM\keeper-device.dat` (DPAPI) |
| Journal (IDs only, never names nor secrets, 14 days) | `%LOCALAPPDATA%\ADM\logs\adm-YYYY-MM-DD.log` |
| KeePass plugin journal | `%LOCALAPPDATA%\ADM\logs\keepass-bridge-YYYY-MM-DD.log` |

Passwords are never written to disk by ADM, except RDP passwords of direct entries (DPAPI) and encrypted `.json` exports.

## Repository

- `src/Adm.Core`: models, JSON storage, inheritance and variables, PSM/PSMP commands, PVWA, KeePass and Keeper clients, import/export (cross-platform, unit tested).
- `src/Adm.App`: WPF application.
- `src/AdmKeePassBridge`: KeePass 2 plugin.
- `tests/Adm.Core.Tests`: xUnit tests.
- `docs/demo`: fictitious demo data (importable `adm-demo.json`) used for the screenshots.

## Build

```powershell
dotnet build ADM.sln
dotnet test tests/Adm.Core.Tests
dotnet publish src/Adm.App -c Release -o publish -p:PublishSingleFile=true   # self-contained win-x64
```

GitHub Actions (`.github/workflows/build.yml`) builds and tests on every push. Each green build of `ui-v1` is published as the **dev** prerelease (`ADM.exe` + `AdmKeePassBridge.dll`), and the screenshots of this README are taken again on the demo data (`ADM.exe --screenshots <folder> --demo docs/demo/adm-demo.json`) and pushed to the `screenshots` branch.
