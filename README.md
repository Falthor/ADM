# ADM

Gestionnaire de connexions Windows (C# WPF, .NET 8) pour ouvrir des sessions **RDP et SSH via CyberArk PSM**, dans des onglets, à la manière de Remote Desktop Manager. Pensé pour tourner dans Citrix sans droits administrateur.

## Principe

- **Serveur CyberArk PSM** : hôte et ports du PSM, et le chemin de l'entrée KeePass qui contient le login et le mot de passe PSM.
- **Connexion PSM** : référence vers un serveur PSM, protocole (RDP / SSH), compte de support CyberArk, FQDN de la cible, composant de connexion (`PSM-RDP` ou `PSM-SSH` par défaut).
- À la connexion, l'outil ouvre une session RDP vers le PSM avec le programme de démarrage `psm /u <compte> /a <FQDN> /c <composant>`.
- Les identifiants PSM restent dans le KeePass de chaque utilisateur. ADM lance KeePass sur le `.kdbx` indiqué dans les paramètres ; **c'est KeePass qui demande le mot de passe maître**, ADM ne le voit jamais. Le plugin `AdmKeePassBridge` chargé dans KeePass renvoie ensuite à ADM uniquement l'entrée choisie pour le serveur PSM. Aucun mot de passe n'est écrit par ADM.

## Plugin KeePass

`src/AdmKeePassBridge` produit `AdmKeePassBridge.dll` (KeePass 2.50 ou plus récent, .NET Framework 4.8), à déposer par l'équipe IT dans le dossier `Plugins` de KeePass.

- Communication par canal nommé `ADM.KeePassBridge.<domaine>.<utilisateur>.<session>`, accessible au seul utilisateur Windows courant, et seul un processus `ADM.exe` obtient une réponse.
- Dans un serveur PSM, le bouton « Choisir dans KeePass… » ouvre une fenêtre de sélection dans KeePass ; ADM mémorise l'identifiant (UUID) de l'entrée.
- À la connexion, si la base est verrouillée, KeePass affiche sa propre invite de déverrouillage.

## Fichiers utilisateur

| Fichier | Emplacement |
|---|---|
| Paramètres (chemin du .kdbx, de KeePass.exe…) | `%APPDATA%\ADM\settings.json` |
| Entrées | `%APPDATA%\ADM\entries.json` (modifiable dans les paramètres) |

## Structure

- `src/Adm.Core` : modèle d'entrées, stockage JSON, construction des commandes PSM (multiplateforme, testé).
- `src/Adm.App` : application WPF.
- `src/AdmKeePassBridge` : plugin KeePass 2.
- `tests/Adm.Core.Tests` : tests xUnit.

## Compiler et livrer

```powershell
dotnet build ADM.sln
dotnet test tests/Adm.Core.Tests
dotnet publish src/Adm.App -c Release -o publish   # autonome win-x64, sans runtime .NET à installer
```

Le dossier `publish` peut être déposé tel quel par l'équipe IT. La CI GitHub produit le même dossier en artefact (`ADM-win-x64`).

## Feuille de route

1. Squelette, entrées, arborescence, paramètres *(fait)*
2. Récupération des identifiants PSM via KeePass et son plugin *(en cours)*
3. Client RDP intégré en onglets (ActiveX mstscax) via PSM, pour PSM-RDP et PSM-SSH *(en cours)*
4. SSH via PSM-SSH
5. Connexion avec le compte local emergency (recherche par serveur et justificatif, via l'API PVWA)
6. Import des entrées Remote Desktop Manager
7. Paquet de livraison
