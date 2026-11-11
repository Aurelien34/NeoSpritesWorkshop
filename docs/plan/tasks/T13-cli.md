# T13 — CLI `neosprites` / `codegen`

| Champ | Valeur |
|---|---|
| Statut | à valider |
| Dépend de | T04, T06, T12 |
| Débloque | intégration dans les chaînes de build de l'utilisateur |
| Parallélisable avec | T14, T23 |
| Taille | S |
| Fichiers possédés | `src/NeoGeo.Cli/**`, `tests/NeoGeo.Cli.Tests/**` (à créer si utile) |

## Objectif

Remplacer `CodeGen.exe` par un exécutable multiplateforme scriptable, **compatible en ligne de commande**.

## Spécification

Analyse d'arguments sans dépendance, ou avec `System.CommandLine` si une version stable est disponible (l'ajouter dans `Directory.Packages.props`).

| Commande | Description |
|---|---|
| `neosprites codegen <projet> <sortie.s> [--scene <nom>] [--blocks …] [--prefix …]` | Génère l'ASM. **Sans option, comportement identique à l'ancien `codegen <projet> <sortie>`** : préfixe = nom du fichier de sortie, tous les blocs, première scène. |
| `neosprites convert <entrée.ngp> [<sortie.ngp>] [--to v2\|v1] [--scene <nom>]` | Convertit v1 → v2 (par défaut) ou v2 → v1 (export pour les scripts existants, README D10) et affiche les avertissements. |
| `neosprites render <capture.nscap\|projet.ngp> <sortie.png> [--scale N] [--full-plane] [--anim-frame N]` | Rend une capture ou une scène (nécessite le RomSet). |
| `neosprites info <fichier>` | Résumé : jeu, objets, budgets, diagnostics de validation. |

- Options globales : `--mame-dir`, `--rom-cache-dir` ; par défaut, les réglages de l'app s'ils existent.
- Codes de sortie : 0 succès, 1 arguments, 2 fichier introuvable (comme l'ancien outil), 3 erreur de validation, 4 ROM manquante.
- Fournir aussi un **alias** `codegen` : petit projet ou script qui appelle `neosprites codegen`, pour remplacer l'ancien binaire sans toucher aux makefiles. Choisir la solution la plus simple pour les trois OS et la documenter.

## Critères d'acceptation

- [x] `neosprites codegen Examples/back_puzzle.ngp out/back_puzzle.s` produit la sortie validée par T12.
- [ ] Test manuel avec l'utilisateur : dans `C:\GitProjects\NeoBubbleMan`, `make` avec le nouveau `codegen` dans le `PATH` produit une ROM qui fonctionne. Seules les couleurs peuvent différer (bug corrigé) : le signaler à l'utilisateur.
- [x] Tests d'intégration des commandes (processus lancé ou point d'entrée appelé directement).
- [x] `--help` clair pour chaque commande.

## Notes de passation

**Livré** (`src/NeoGeo.Cli/`, `tests/NeoGeo.Cli.Tests/`, 17 tests) :
- Analyseur d'arguments maison (`ParsedArgs`, sans dépendance), point d'entrée testable `CliApp.Run(args, stdout, stderr)` ; commandes `codegen`, `convert`, `render`, `info` ; `--help` par commande ; options globales `--mame-dir` (acceptée, pas encore utilisée) et `--rom-cache-dir` (sinon `romCacheDirectory` de `settings.json` de l'app, sinon `<config>/NeoSpritesWorkshop/romcache`).
- `codegen` : sans option = ancien outil (préfixe = nom du fichier de sortie, tous les blocs, première scène, `SpritePaletteBase` du projet). `--scene` (nom ou index), `--blocks fixpalettes,fixmap,spritepalettes,scb1..scb4,sprites,all`, `--prefix`. Erreurs de validation (`ProjectValidator`, `CheckLabels`) : exit 3 sans écrire ; avertissements sur stderr. Dossier de sortie créé si besoin ; UTF-8 sans BOM.
- `convert` : v1 -> v2 par défaut, `--to v1` ; sortie par défaut `<nom>.v2.ngp` / `<nom>.v1.ngp` à côté de l'entrée (l'entrée n'est jamais écrasée implicitement) ; `--scene` réservé à `--to v1` (passe par `LegacyProjectExporter`). Avertissements de perte de données affichés.
- `render` (projet `.ngp`) : `VramBuilder` + `LspcRenderer.Render(state, RomSet, ...)`, `--scale`, `--full-plane`, `--anim-frame`, `--scene` ; ROM prises dans le cache de régions uniquement.
- `info` : jeu, format, palettes, fix, scènes (objets, sprites matériels sur 381, tuiles, palettes), diagnostics ; exit 3 si erreur.
- **Alias `codegen`** : scripts `codegen` (sh) et `codegen.cmd` copiés à côté de `neosprites` dans la sortie de build/publish (`src/NeoGeo.Cli/alias/`), qui appellent `neosprites codegen "$@"` ; solution la plus simple pour les 3 OS, sans second projet. Le bit exécutable du script `codegen` est à vérifier au packaging (T28). Sous GNU make/MSYS (NeoBubbleMan), `codegen` (sh) est trouvé dans le `PATH` ; `codegen.cmd` pour cmd.exe.

**Écarts / points ouverts** :
- `render` d'une capture `.nscap` : non géré (aucun lecteur de capture dans Core, T08/T11 non faits) -> exit 1 avec message. À brancher quand le lecteur existe.
- `render` n'utilise que le `RegionCacheRomSource` : le repli sur les zips (`ZipRomSource`) exige l'`IGameRomLayoutProvider` de T14 (-listxml). À ajouter après T14 (`--mame-dir` servira alors). ROM absente -> exit 4. Rendu non testé sur de vraies ROM (cache non peuplé sur cette machine).
- Fichiers hors périmètre touchés : `src/NeoSpritesWorkshop.sln` (ajout de `NeoGeo.Cli.Tests`), `.gitattributes` (LF pour le script `codegen`).
- Test manuel NeoBubbleMan (`make` avec le nouveau `codegen` dans le `PATH`) : non fait (nécessite l'utilisateur) ; critère laissé décoché. Seules les couleurs peuvent différer de l'ancienne sortie (bug corrigé).
- Vérifié : `Codegen_LegacyExamples_MatchTheLibraryOutput` (`RequiresLegacyData`) compare la sortie du CLI à `AsmExporter` sur les 4 exemples ; `codegen` lancé à la main sur `back_puzzle.ngp`.
- Constat hors tâche : avec `NSW_EXAMPLES_DIR` défini, `LegacyExamplesTests.AllRealProjectsImportAndRewriteIdentically` (Core, T07) échoue sur cette machine ; non lié à T13 (Core non modifié).
