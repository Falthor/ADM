# ADM

Gestionnaire de connexions Windows (C# WPF, .NET 8) pour ouvrir des sessions **RDP et SSH via CyberArk PSM**, dans des onglets, à la manière de Remote Desktop Manager. Pensé pour tourner dans Citrix sans droits administrateur.

## Principe

- **Plateformes CyberArk** : la liste (PSM internes, Privilege Cloud…) est fournie par l'équipe IT dans `adm-config.json`, à côté de `ADM.exe` (exemple : `deploy/adm-config.example.json`, ou variable d'environnement `ADM_CONFIG` vers un partage). Les utilisateurs ne saisissent jamais d'adresse de PSM.
- **Dossiers** : imbriqués, avec couleur et icône. Un dossier peut porter des **variables** (`$SUPPORT_WIN$`, `$DOMAINE$`…) visibles par tout ce qu'il contient, et éventuellement une plateforme : ses entrées l'affichent « Hérité de … » et chacune peut la remplacer. `$USER$` vaut ton login PSM.
- **Connexions** : plateforme (héritée ou choisie), compte de support (une variable ou un compte saisi), FQDN, composant (`PSM-RDP` / `PSM-SSH`), options RDP. ADM ouvre une session RDP vers le PSM avec `psm /u <compte> /a <FQDN> /c <composant>`.
- **Modèles** : « Nouvelle entrée » propose de partir de zéro ou d'un modèle (il ne reste que le nom, le serveur et, si le modèle le demande, le compte). Les modèles personnels sont gérés dans l'appli, exportables pour un collègue ; l'IT peut fournir des modèles d'équipe en lecture seule.
- **Identifiants PSM** : restent dans le KeePass de chaque utilisateur. ADM lance KeePass sur le `.kdbx` indiqué dans les paramètres ; **c'est KeePass qui demande le mot de passe maître**, ADM ne le voit jamais. Dans les paramètres, l'utilisateur choisit dans KeePass l'entrée de son login pour chaque plateforme.

## Plugin KeePass

`src/AdmKeePassBridge` produit `AdmKeePassBridge.dll` (KeePass 2.50 ou plus récent, .NET Framework 4.8), à déposer par l'équipe IT dans le dossier `Plugins` de KeePass.

- Communication par canal nommé `ADM.KeePassBridge.<domaine>.<utilisateur>.<session>`, accessible au seul utilisateur Windows courant, et seul un processus `ADM.exe` obtient une réponse.
- Dans un serveur PSM, le bouton « Choisir dans KeePass… » ouvre une fenêtre de sélection dans KeePass ; ADM mémorise l'identifiant (UUID) de l'entrée.
- À la connexion, si la base est verrouillée, KeePass affiche sa propre invite de déverrouillage.

## Fichiers utilisateur

| Fichier | Emplacement |
|---|---|
| Paramètres (chemin du .kdbx, de KeePass.exe…) | `%APPDATA%\ADM\settings.json` |
| Entrées et modèles personnels | `%APPDATA%\ADM\entries.json` (modifiable dans les paramètres) |
| Configuration IT (plateformes, modèles d'équipe) | `adm-config.json` à côté de `ADM.exe`, ou `ADM_CONFIG` |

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
2. Récupération des identifiants PSM via KeePass et son plugin *(fait)*
3. Client RDP intégré en onglets (ActiveX mstscax) via PSM, pour PSM-RDP et PSM-SSH *(fait, à tester sur Citrix)*
4. Interface V1 : dossiers, variables, plateformes IT, modèles *(en cours)*
5. Compte local emergency : connexion ou affichage du mot de passe, justificatif, via l'API PVWA et le SSO Ping
6. Import des entrées Remote Desktop Manager
7. Paquet de livraison
