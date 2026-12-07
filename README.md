# ADM

Gestionnaire de connexions Windows (C# WPF, .NET 8) pour ouvrir des sessions **RDP et SSH via CyberArk PSM**, dans des onglets, à la manière de Remote Desktop Manager. Pensé pour tourner dans Citrix sans droits administrateur.

## Principe

- **Serveur CyberArk PSM** : hôte et ports du PSM, et le chemin de l'entrée KeePass qui contient le login et le mot de passe PSM.
- **Connexion PSM** : référence vers un serveur PSM, protocole (RDP / SSH), compte de support CyberArk, FQDN de la cible, composant de connexion (`PSM-RDP` ou `PSM-SSH` par défaut).
- À la connexion, l'outil ouvre une session RDP vers le PSM avec le programme de démarrage `psm /u <compte> /a <FQDN> /c <composant>`.
- Les identifiants PSM sont lus dans le fichier `.kdbx` propre à chaque utilisateur (mot de passe maître demandé une fois par session). Aucun mot de passe n'est écrit par ADM.

## Fichiers utilisateur

| Fichier | Emplacement |
|---|---|
| Paramètres (chemin du .kdbx…) | `%APPDATA%\ADM\settings.json` |
| Entrées | `%APPDATA%\ADM\entries.json` (modifiable dans les paramètres) |

## Structure

- `src/Adm.Core` : modèle d'entrées, stockage JSON, construction des commandes PSM (multiplateforme, testé).
- `src/Adm.App` : application WPF.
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
2. Déverrouillage KeePass et récupération des identifiants PSM
3. Client RDP intégré en onglets (ActiveX mstscax) via PSM
4. SSH via PSM-SSH
5. Import des entrées Remote Desktop Manager
6. Paquet de livraison
