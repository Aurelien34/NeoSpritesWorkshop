# T28 — Packaging multiplateforme et CI de release

| Champ | Valeur |
|---|---|
| Statut | terminé (test manuel du paquet win-x64 validé par l'utilisateur le 2026-11-13 ; licence : aucune pour l'instant, décision de l'utilisateur ; identifiant de bundle validé) |
| Dépend de | T14, T20 (idéalement en fin de projet) |
| Débloque | diffusion |
| Parallélisable avec | T29 |
| Taille | M |
| Fichiers possédés | `build/**`, `.github/workflows/release.yml`, `src/NeoSpritesWorkshop.App/Packaging/**` (Info.plist, icônes, .desktop) |

## Objectif

Produire des livrables autonomes, sans .NET à installer, pour Windows, macOS et Linux, avec le plugin Lua inclus.

## Spécification

1. `dotnet publish` autonome pour `win-x64`, `win-arm64` (facultatif), `osx-arm64`, `osx-x64`, `linux-x64` ; essayer `PublishTrimmed` et `PublishReadyToRun` (désactiver le trimming en cas de problème avec Avalonia ou la réflexion, et documenter).
2. Contenu : application (exécutable `NeoSpritesWorkshop`, nom d'assembly fixé par T20), CLI `neosprites` (+ alias `codegen`), dossier `plugins/nsworkshop/`, licence, lisez-moi.
3. Formats :
   - Windows : zip (installeur facultatif, plus tard) ;
   - macOS : bundle `.app` (Info.plist, icône `.icns`) dans un `.zip` ou un `.dmg`, avec la procédure de signature et de notarisation documentée mais non bloquante ;
   - Linux : `tar.gz` avec un fichier `.desktop`, AppImage facultatif.
4. Icône de l'application (à concevoir simplement, ou fournie par l'utilisateur) déclinée aux formats requis.
5. Workflow `release.yml` déclenché par un tag `v*`, qui construit et attache les artefacts.
6. L'app localise son plugin à côté de l'exécutable, et dans le bundle sous macOS.

## Critères d'acceptation

- [ ] Les artefacts des 3 OS sont produits par la CI (workflow écrit et YAML validé, pas encore exécuté : nécessite un tag poussé par l'utilisateur).
- [ ] Le lancement de l'artefact Windows est testé manuellement, et un autre OS si possible : l'app démarre, trouve le plugin et lance MAME. (Agent : l'app démarre, CLI et `codegen.cmd` OK ; lancement de MAME depuis le paquet à vérifier par l'utilisateur.)

## Notes de passation

**Fait (agent, 2026-11-13)**

- `build/publish.ps1` (Windows PowerShell 5.1 et PowerShell 7) : publie l'app et le CLI autonomes (ReadyToRun) dans un même dossier, retire les symboles natifs SkiaSharp/HarfBuzz (≈ 100 Mo), garde l'alias `codegen` de la plateforme (`codegen.cmd` sous Windows), copie le plugin dans `plugins/nsworkshop/`, ajoute `README.txt` (modèle `build/package/README.txt`) et la licence si un fichier `LICENSE*` existe, puis archive : zip (Windows), zip d'un bundle `NeoSpritesWorkshop.app` via `ditto` (macOS : `Info.plist` versionné, `.icns`, plugin dans `Contents/Resources/plugins`), tar.gz (Linux : `.desktop` + `install-desktop-entry.sh` + icône). Version : `-Version`, sinon `git describe --tags`, sinon `0.0.0-dev`.
- `.github/workflows/release.yml` : tag `v*` → 4 jobs (`win-x64` Windows, `linux-x64` Ubuntu, `osx-arm64` et `osx-x64` sur `macos-latest`) qui lancent le script, puis création de la release GitHub avec `gh` (pré-release si le tag a un suffixe). Même `setup-dotnet`/`global.json` que `ci.yml` ; les tests restent dans `ci.yml` (qui tourne aussi sur les tags). YAML validé (PyYAML).
- Icône pixel art fournie par l'utilisateur (`Packaging/icon-source.png`, PNG carré 512×512), déclinée par `dotnet run build/icon/GenerateIcon.cs` (décodeur PNG minimal, mise à l'échelle au plus proche voisin, sortie déterministe vérifiée) : `Packaging/icon.png`, `icon-512.png`, `icon.ico`, `icon.icns`. Utilisée pour l'exe Windows (`ApplicationIcon`) et la fenêtre principale.
- Localisation du plugin (`MameLauncher.FindBundledPluginsDirectory`) : `plugins/` à côté de l'exécutable, puis `../Resources/plugins` (bundle macOS), puis `mame/plugins` en remontant (arbre de développement). 4 tests ajoutés.
- Documentation : `build/README.md` (commandes, contenu des paquets, choix de publication, icône, release, procédure de signature et notarisation macOS).
- Vérifié localement : paquet `win-x64` (54 Mo zippé, 126 Mo décompressé) ; `neosprites --help` et `codegen.cmd` sur un `.ngp` legacy OK ; l'app démarre (fenêtre « NeoSprites Workshop »). Paquets `osx-arm64` et `linux-x64` produits depuis Windows pour contrôler l'arborescence (sans bits d'exécution, le script le signale). Build Release sans avertissement ; tests : Cli 19, Core 696 (+2 sautés), Mame 68 (+1 sauté), App 349.

**Écarts et choix**

- **Trimming désactivé** : l'app et le CLI partagent le runtime d'un même dossier (impossible avec deux runtimes élagués), et le trimming de l'app produit 23 avertissements IL (JSON par réflexion, DI, localisateur de vues), bloquants avec `TreatWarningsAsErrors`. ReadyToRun activé (+18 Mo), désactivable par `-NoReadyToRun`.
- Pas de `win-arm64` dans la release (facultatif) : le script l'accepte.
- Pas de `.dmg` ni d'AppImage (facultatifs) ; bundle macOS non signé.
- `CFBundleIdentifier` choisi : `io.github.aurelien34.neospritesworkshop` (dérivé du dépôt GitHub), à changer si besoin.

**Fichiers modifiés hors périmètre** : `src/NeoGeo.Mame/MameLauncher.cs` (recherche du plugin, message d'erreur), `tests/NeoGeo.Mame.Tests/MameLauncherTests.cs` (4 tests), `src/NeoSpritesWorkshop.App/NeoSpritesWorkshop.App.csproj` (`ApplicationIcon`, ressource `Packaging/icon.png`), `src/NeoSpritesWorkshop.App/Views/MainWindow.axaml` (`Icon`), `.gitattributes` (`*.ico`, `*.icns` binaires, `*.sh` en LF), `docs/plan/reference/capture-format.md` (emplacement du plugin livré).

**Points ouverts (utilisateur)**

1. **Licence** : aucun fichier `LICENSE` dans le dépôt ; l'agent n'en a pas choisi. Le script copie automatiquement `LICENSE`/`LICENCE`/`COPYING` (`.txt`/`.md`) s'il est ajouté à la racine ; sinon il avertit et le `README.txt` indique « all rights reserved ».
2. **Icône** : ✅ fournie par l'utilisateur le 2026-11-13 (`icon-source.png`) ; pour la changer, remplacer ce fichier et relancer le script.
3. **Signature macOS** : procédure manuelle documentée (`build/README.md`) ; l'automatiser demande un compte Apple Developer et des secrets GitHub.
4. Le job `osx-x64` compile en croisé sur un runner arm64 (ReadyToRun croisé) : à confirmer au premier tag ; repli possible avec `-NoReadyToRun` dans ce job.

**Pour tester**

1. Local (Windows) : `powershell -ExecutionPolicy Bypass -File build\publish.ps1 -Rid win-x64` → `artifacts\NeoSpritesWorkshop-<version>-win-x64.zip` ; extraire, lancer `NeoSpritesWorkshop.exe`, régler le dossier MAME, lancer un jeu (le plugin doit être trouvé dans `plugins\nsworkshop`), puis `neosprites --help` et `codegen <projet.ngp> out.s`.
2. Linux : `pwsh build/publish.ps1` → tar.gz ; `./NeoSpritesWorkshop`, `./install-desktop-entry.sh`.
3. CI : après fusion dans `main`, `git tag v0.1.0 && git push origin v0.1.0` (ou `v0.1.0-beta.1` pour une pré-version) ; vérifier les 4 jobs « Release » et les archives attachées à la release.
