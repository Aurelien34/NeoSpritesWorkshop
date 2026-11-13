# NeoSprites Workshop — Plan de réécriture

Ce dossier est la **source de vérité** pour la réécriture de la suite `NeoGeoExtract` en une application moderne, multiplateforme (Windows, macOS, Linux).
Il est conçu pour que des agents indépendants puissent chacun prendre une tâche sans contexte préalable.

> **Agent : lis ce fichier en entier, puis la fiche de ta tâche (`tasks/Txx-*.md`), puis les références qu'elle cite. Rien d'autre n'est requis.**

---

## 1. Contexte

L'outil actuel (`NeoGeoExtract/`, C# .NET 8 + WinForms + Magick.NET) permet de :

1. lire des savestates MAME de jeux NeoGeo pour en extraire VRAM et palettes ;
2. visualiser l'écran, sélectionner des sprites et les copier dans une « scène » ;
3. éditer le fix layer et ses palettes ;
4. enregistrer la scène dans un projet `.ngp` ;
5. générer du code assembleur 68000 (palettes, fix map, SCB1–SCB4) ;
6. lancer MAME.

Problèmes : UI Windows uniquement et peu ergonomique, code lent (une `MagickImage` par sprite), lecture de savestate fragile (structure figée dans `SaveStateStructure.csv`), zooms (shrink) et tuiles auto-animées non gérés, bug d'encodage des couleurs dans l'ASM généré.

**L'ancien code sert de référence fonctionnelle uniquement. Il ne doit pas être modifié ni réutilisé tel quel.** Il est mal structuré et lent ; on réécrit proprement.

Captures d'écran de l'ancien outil : `Assets/*.png`. Projets d'exemple : `tests/data/legacy/*.ngp`.

## 2. Décisions actées (ne pas remettre en cause sans l'accord de l'utilisateur)

| # | Décision |
|---|---|
| D1 | **C# / .NET 10 (LTS) + Avalonia UI** (dernière version stable, épinglée par T00). MVVM avec CommunityToolkit.Mvvm. |
| D2 | **Aucune dépendance graphique externe** (pas d'ImageMagick, pas de SkiaSharp direct dans le cœur). Le cœur manipule des tampons de pixels maison ; l'affichage passe par `WriteableBitmap` Avalonia ; export PNG via encodeur maison (`ZLibStream` + CRC32). |
| D3 | **Capture via un plugin Lua MAME** (plus de parsing de `.sta`). Le plugin écrit un fichier de capture au format défini dans `reference/capture-format.md`. |
| D4 | **ROM chiffrées (CMC42/50, etc.) hors périmètre** pour l'instant. Ne pas fermer la porte (cf. dump de régions MAME). |
| D5 | **Nouveau format de projet v2** (JSON versionné, lisible, palettes en table, couleurs NeoGeo 16 bits brutes). **Les anciens `.ngp` doivent pouvoir être ouverts** (import), l'enregistrement se fait toujours en v2. |
| D6 | L'import legacy **reconstruit le mot couleur NeoGeo exact** (et non la formule buggée de l'ancien outil). Voir `reference/legacy-ngp-format.md`. |
| D7 | Le rendu reproduit le **LSPC ligne par ligne** (zoom H/V via table de skip et ROM L0, chaînes sticky, auto-animation), en portant la logique de MAME (`src/mame/neogeo/neogeo_spr.cpp`). |
| D8 | La sortie ASM reste **compatible** avec l'existant (mêmes labels, même structure de données) pour ne pas casser les projets NeoGeo de l'utilisateur. Seules les valeurs de couleurs changent (bug corrigé). Voir `reference/asm-output.md`. |
| D9 | Un **CLI** remplace `CodeGen.exe` avec la même ligne de commande (`codegen <projet> <sortie.s>`), utilisable dans les chaînes de build existantes. |
| D10 | **Ne pas casser les projets NeoGeo existants** (référence : `C:\GitProjects\NeoBubbleMan`, cf. `reference/legacy-ngp-format.md` §0) :<br>– l'import accepte les deux variantes v1 (ScreenGeneo compressé, `vram_dump.lua` non compressé) ;<br>– un **export v1** est disponible (app et CLI) tant que des scripts lisent le v1 ;<br>– l'ordre matériel d'origine (`Scb1Address`) est conservé ;<br>– **un fichier ouvert en v1 est réenregistré en v1 au même endroit par défaut** (Ctrl+S), pour que `make edit` et les scripts de NeoBubbleMan continuent de fonctionner ; la conversion en v2 est une action explicite (« Convertir en v2… » ou « Enregistrer sous » en v2), avec copie `.v1.bak` de l'original ;<br>– l'app accepte la ligne de commande de l'ancien outil (`<dossier MAME> [projet.ngp]`). |
| D11 | **Hauteur matérielle distincte du nombre de tuiles** (2026-11-11) : un objet v2 peut porter un membre facultatif `size` (taille SCB3, 1–32) ; ses colonnes peuvent contenir plus de tuiles que cette hauteur, pour garder les tuiles que le matériel lit avec un zoom V < 255. Absent = nombre de tuiles (projets existants inchangés). Mise en œuvre : T16 ; interface : T24. |
| D12 | **Effets de raster non gérés, seulement signalés** (2026-11-13) : une capture ne contient que la VRAM de fin d'image ; les écritures faites par le jeu pendant l'affichage (logo étiré, décor en feu…) ne sont pas reproduites par le rendu. Le plugin les compte et la vue Captures avertit que le rendu peut différer de MAME. Mise en œuvre : T30. |

## 3. Architecture cible

```
NeoSpritesWorkshop/                 (racine du dépôt)
├─ CLAUDE.md                        consignes courtes pour les agents
├─ global.json                      SDK .NET 10.0.115 minimum (Linux de l'utilisateur), roll-forward latestFeature
├─ .editorconfig, .gitattributes
├─ .github/workflows/ci.yml         CI (windows, ubuntu ; macos sur main et tags)
├─ docs/plan/                       ce plan
├─ NeoGeoExtract/                   ANCIEN code — lecture seule, référence      (hors Git)
├─ Assets/                          captures de l'ancien outil                (hors Git)
├─ mame/plugins/nsworkshop/         plugin Lua MAME (init.lua, plugin.json)
├─ src/
│  ├─ Directory.Build.props         réglages communs (net10.0, nullable, warnings as errors)
│  ├─ Directory.Packages.props      gestion centralisée des versions NuGet
│  ├─ NeoSpritesWorkshop.sln
│  ├─ NeoGeo.Core/                  aucune dépendance externe, aucune I/O process
│  │   ├─ Graphics/                 NeoColor, Palette, PixelBuffer, PngWriter, Crc32
│  │   ├─ Rom/                      SpriteTileSet, FixTileSet, ZoomRom, RomSet, RomCache, chargeur zip
│  │   ├─ Video/                    State/ (VideoState, vues SCB, registres) ; Rendering/ (LspcRenderer, FixRenderer, ObjectRenderer, FrameBuffer)
│  │   ├─ Capture/                  lecture des fichiers de capture (.nscap)
│  │   ├─ Extraction/               VideoState → objets de sprites (chaînes, fusion de voisins)
│  │   ├─ Project/                  modèle v2, sérialisation JSON, import legacy, commandes undo/redo
│  │   └─ Export/                   génération ASM, données VRAM, export PNG
│  ├─ NeoGeo.Mame/                  intégration MAME : localisation, -listxml/-listfull, lancement, canal de commandes
│  ├─ NeoGeo.Cli/                   exécutable `neosprites` (+ alias compat `codegen`)
│  └─ NeoSpritesWorkshop.App/       application Avalonia (Views, ViewModels, Controls, Services)
└─ tests/
   ├─ Directory.Build.props         importe src/Directory.Build.props (idem Directory.Packages.props)
   ├─ Shared/TestEnvironment.cs     helper et attributs de saut, lié dans chaque projet de test
   ├─ NeoGeo.Core.Tests/            xUnit
   ├─ NeoGeo.Mame.Tests/            xUnit
   ├─ NeoSpritesWorkshop.App.Tests/ xUnit + Avalonia.Headless (view models, contrôles)
   └─ data/                         données de test commitables (captures, baselines ASM, PNG de référence)
```

Règles de dépendance entre projets :
`App → Core, Mame` · `Cli → Core, Mame` · `Mame → Core` · `Core → (rien)`.

### Contrats d'API

Les contrats d'API sont dans [reference/api-contracts.md](reference/api-contracts.md) :
- un index des modules livrés (namespace, dossier source, fiche, types principaux, points d'usage). **Pour ces modules, le code fait foi** ;
- les contrats détaillés des seules API dont dépend une tâche pas encore terminée.

Une tâche qui affine ou crée un contrat **met ce document à jour dans le même commit**.

## 4. Conventions

- **Langue** : code, identifiants, commentaires et messages de commit en anglais. Documentation du plan en français.
- **Style** : `dotnet format` propre ; nullable activé ; `TreatWarningsAsErrors=true` ; pas de `async void` hors handlers UI.
- **Performance** : pas de LINQ ni d'allocation dans les boucles de rendu ; `Span<T>`, tableaux préalloués. Cible : rendu d'une frame complète 320×224 < 2 ms en Release.
- **Tests** : xUnit. Toute logique du cœur est testée. Les tests nécessitant des ROM/MAME réels sont marqués `[Trait("Category","RequiresRoms")]` et sautés si la variable d'environnement `NSW_ROMS_DIR` (ou `NSW_MAME_DIR`) est absente. **Ne jamais commiter de ROM ni de dump de ROM.** Les captures (VRAM/palettes) et PNG de référence sont commitables (petits).
- **Git** : une branche par tâche `task/Txx-slug`, de préférence dans un worktree dédié. Commits petits et explicites. Fusion dans `main` après validation.
- **Fichiers possédés** : chaque fiche liste les chemins qu'elle est seule à modifier. Pour toucher un autre chemin (ex. ajouter un package dans `Directory.Packages.props`, ajouter un projet à la `.sln`), faire un changement minimal et le signaler dans les notes de passation.
- **Ancien code** : `NeoGeoExtract/` est en lecture seule.
- **Dossiers hors Git** : `NeoGeoExtract/` et `Assets/` **ne sont pas versionnés** (décision de l'utilisateur) et sont exclus par `.gitignore`. Ils n'existent donc que dans le dépôt principal `C:\GitProjects\NeoSpritesWorkshop\`, **pas dans les worktrees**. Un agent travaillant dans un worktree les lit par ce chemin absolu.
- **Exemples legacy versionnés** (décision du 2026-11-11, pour la CI et les autres machines ; l'ancien dossier `Examples/` hors Git a été supprimé le 2026-11-12, `tests/data/legacy/` est la seule copie) : copies des `.ngp` dans `tests/data/legacy/` (ancien outil) et `tests/data/legacy/NeoBubbleMan/` (assets de NeoBubbleMan ; les tests ne lisent jamais un autre dépôt), baselines ASM de l'ancien CodeGen dans `tests/data/legacy-asm/` (`generate-legacy-baselines.ps1`). Les tests `RequiresLegacyData` les trouvent sans configuration. Les autres ressources externes passent par des variables d'environnement, et les tests qui en ont besoin sont sautés si elles sont absentes :
  - `NSW_LEGACY_DIR` → `C:\GitProjects\NeoSpritesWorkshop\NeoGeoExtract` (pour régénérer les baselines ASM avec l'ancien CLI)
  - `NSW_MAME_DIR` → `C:\MameNew`
  - `NSW_ROMS_DIR` → `C:\MameNew\roms`

## 5. Protocole pour un agent

1. Vérifier dans la fiche que toutes les dépendances sont au statut `terminé`. Sinon, ne pas commencer (ou travailler contre les contrats de `reference/api-contracts.md` avec des bouchons, si la fiche l'autorise).
2. Passer le statut de la fiche à `en cours (branche task/Txx-…)`.
3. Lire les références citées. En cas de doute sur le matériel NeoGeo, **la source MAME fait foi** (cf. `reference/neogeo-hardware.md`).
4. Implémenter dans les chemins possédés, avec tests.
5. Vérifier : `dotnet build src/NeoSpritesWorkshop.sln -c Release` et `dotnet test` verts, critères d'acceptation cochés.
6. Remplir la section « Notes de passation » (ce qui a été fait, écarts au contrat, points ouverts), passer le statut à `à valider`.
7. Si une décision dépasse la fiche (changement de contrat, de format, de dépendance), **s'arrêter et poser la question à l'utilisateur** plutôt que d'improviser.

Statuts possibles : `à faire` · `en cours (…)` · `à valider` · `terminé` · `bloqué (raison)`.
Pour voir l'état global : `grep -h "^| Statut" docs/plan/tasks/*.md` ou lire l'en-tête de chaque fiche.

## 6. Graphe des dépendances

```mermaid
graph LR
  T00[T00 Bootstrap] --> T01[T01 Primitives graphiques]
  T00 --> T20[T20 Shell App]
  T02[T02 Spike Lua MAME]
  T01 --> T03[T03 Décodeurs ROM]
  T01 --> T05[T05 VideoState]
  T01 --> T10[T10 Modèle projet v2]
  T20 --> T21a[T21a PixelCanvas socle]
  T01 --> T21a
  T21a --> T21b[T21b PixelCanvas interaction]
  T03 --> T04[T04 RomSet & cache]
  T02 --> T04
  T03 --> T06[T06 Rendu LSPC]
  T05 --> T06
  T10 --> T07[T07 Import legacy]
  T02 --> T08[T08 Plugin Lua + lecteur capture]
  T05 --> T08
  T05 --> T11[T11 Extraction d'objets]
  T10 --> T11
  T07 -.tests de compat.-> T12[T12 Export ASM]
  T10 --> T12
  T08 --> T09[T09 Corpus de référence]
  T06 --> T09
  T04 --> T09
  T12 --> T13[T13 CLI]
  T06 --> T13
  T04 --> T13
  T08 --> T14[T14 Intégration MAME]
  T04 --> T14
  T14 --> T15[T15 Injection dans MAME]
  T12 --> T15
  T21b --> T22[T22 Vue Captures]
  T06 --> T22
  T11 --> T22
  T14 --> T22
  T21b --> T23[T23 Éditeur de scène]
  T06 --> T23
  T10 --> T23
  T12 --> T23
  T23 --> T24[T24 Animation & zoom]
  T21a --> T25[T25 Éditeur fix layer]
  T10 --> T25
  T04 --> T25
  T21a --> T26[T26 Éditeur de palettes]
  T10 --> T26
  T12 --> T27[T27 Vue Code généré]
  T20 --> T27
  T20 --> T28[T28 Packaging & CI release]
  T14 --> T28
  T22 --> T29[T29 Doc utilisateur]
  T23 --> T29
  T25 --> T29
```

## 7. Vagues de parallélisation

| Vague | Tâches (parallélisables entre elles) | Remarque |
|---|---|---|
| 0 | T00, T02 | T02 nécessite MAME installé localement (session avec l'utilisateur). |
| 1 | T01, T20 | |
| 2 | T03, T05, T10, T21a | T21 a été découpée le 2026-11-11 en T21a (socle) et T21b (interaction, vague 3). |
| 3 | T04, T06, T07, T08, T11, T12*, T25**, T26 | *T12 ne dépend strictement que de T10 ; ses tests de compatibilité avec les baselines legacy sont finalisés dès que T07 est terminé. **T25 peut démarrer avec un `FixTileSet` bouchonné en attendant T04. |
| 4 | T09, T13, T14, T23, T27 | |
| 5 | T15, T22, T24 | |
| 6 | T28, T29 | |

Chemin critique : T00 → T01 → T03/T05 → T06 → T23 → T24.

## 8. Index des tâches

| ID | Titre | Dépend de | Taille | Modèle conseillé | Fiche |
|---|---|---|---|---|---|
| T00 | Bootstrap du dépôt et de la solution | — | S | Sonnet 5.5 | [tasks/T00-bootstrap.md](tasks/T00-bootstrap.md) |
| T01 | Primitives graphiques (couleur, palette, pixels, PNG) | T00 | M | Opus 5.5 | [tasks/T01-graphics-primitives.md](tasks/T01-graphics-primitives.md) |
| T02 | Spike : API Lua de MAME | — | S | Opus 5.5 | [tasks/T02-spike-mame-lua.md](tasks/T02-spike-mame-lua.md) |
| T03 | Décodeurs de tuiles (C-ROM, S-ROM, L0) | T01 | M | Opus 5.5 | [tasks/T03-rom-decoders.md](tasks/T03-rom-decoders.md) |
| T04 | RomSet : sources de ROM et cache | T03, T02 | M | Opus 5.5 | [tasks/T04-romset-cache.md](tasks/T04-romset-cache.md) |
| T05 | Modèle VideoState (VRAM, palettes, registres) | T01 | S | Sonnet 5.5 | [tasks/T05-video-state.md](tasks/T05-video-state.md) |
| T06 | Moteur de rendu LSPC + fix layer | T03, T05 | L | **Fable 5.2** | [tasks/T06-lspc-renderer.md](tasks/T06-lspc-renderer.md) |
| T07 | Import des projets legacy `.ngp` | T10 | M | Opus 5.5 | [tasks/T07-legacy-import.md](tasks/T07-legacy-import.md) |
| T08 | Plugin Lua de capture + lecteur `.nscap` | T02, T05 | M | Opus 5.5 | [tasks/T08-capture-plugin.md](tasks/T08-capture-plugin.md) |
| T09 | Corpus de référence et tests dorés | T04, T06, T08 | M | Opus 5.5 | [tasks/T09-golden-corpus.md](tasks/T09-golden-corpus.md) |
| T10 | Modèle de projet v2 + sérialisation + undo/redo | T01 | M | Opus 5.5 | [tasks/T10-project-model.md](tasks/T10-project-model.md) |
| T11 | Extraction d'objets depuis une capture | T05, T10 | M | Opus 5.5 | [tasks/T11-object-extraction.md](tasks/T11-object-extraction.md) |
| T12 | Export ASM compatible + données VRAM | T10 (T07 pour les tests de compat) | M | Opus 5.5 | [tasks/T12-asm-export.md](tasks/T12-asm-export.md) |
| T13 | CLI `neosprites` / `codegen` | T04, T06, T12 | S | Sonnet 5.5 | [tasks/T13-cli.md](tasks/T13-cli.md) |
| T14 | Intégration MAME (jeux, lancement, canal) | T04, T08 | M | Opus 5.5 | [tasks/T14-mame-integration.md](tasks/T14-mame-integration.md) |
| T15 | Aperçu : injection du projet dans MAME | T12, T14 | S | Opus 5.5 | [tasks/T15-mame-inject.md](tasks/T15-mame-inject.md) |
| T16 | Hauteur matérielle distincte du nombre de tuiles (D11) | T10, T11, T12 | S–M | Opus 5.5 | [tasks/T16-hardware-height.md](tasks/T16-hardware-height.md) |
| T20 | Shell de l'application Avalonia | T00 | M | Opus 5.5 | [tasks/T20-app-shell.md](tasks/T20-app-shell.md) |
| T21a | PixelCanvas : affichage, zoom, déplacement, PixelImage | T01, T20 | S–M | Opus 5.5 | [tasks/T21a-pixel-canvas-core.md](tasks/T21a-pixel-canvas-core.md) |
| T21b | PixelCanvas : surimpressions, sélection, glisser, glisser-déposer | T21a | S–M | Opus 5.5 | [tasks/T21b-pixel-canvas-interaction.md](tasks/T21b-pixel-canvas-interaction.md) |
| T22 | Vue Captures (source) | T06, T11, T14, T21b | L | Opus 5.5 | [tasks/T22-capture-view.md](tasks/T22-capture-view.md) |
| T23 | Éditeur de scène (cible) | T06, T10, T12, T21b | L | Opus 5.5 | [tasks/T23-scene-editor.md](tasks/T23-scene-editor.md) |
| T24 | Lecture de l'auto-animation et édition du zoom | T23 | M | Opus 5.5 | [tasks/T24-animation-zoom.md](tasks/T24-animation-zoom.md) |
| T25 | Éditeur de fix layer | T04, T10, T21a | L | Opus 5.5 | [tasks/T25-fix-editor.md](tasks/T25-fix-editor.md) |
| T26 | Éditeur de palettes | T10, T21a | M | Opus 5.5 | [tasks/T26-palette-editor.md](tasks/T26-palette-editor.md) |
| T27 | Vue Code généré | T12, T20 | S | Sonnet 5.5 | [tasks/T27-code-view.md](tasks/T27-code-view.md) |
| T28 | Packaging multiplateforme et CI de release | T14, T20 | M | Opus 5.5 | [tasks/T28-packaging.md](tasks/T28-packaging.md) |
| T29 | Documentation utilisateur | T22, T23, T25 | S | Sonnet 5.5 | [tasks/T29-user-docs.md](tasks/T29-user-docs.md) |
| T30 | Signalement des effets de raster dans les captures (D12) | T08, T22 | S | Opus 5.5 | [tasks/T30-raster-warning.md](tasks/T30-raster-warning.md) |

Tailles : S ≈ ½–1 jour agent, M ≈ 1–3, L ≈ 3+.

Modèles conseillés (Claude Code) :
- **Opus 5.5** (`claude-opus-5-5`) : modèle par défaut. Effort `high` ; `xhigh` pour les tâches L.
- **Fable 5.2** (`claude-fable-5-2`) : pour T06, où la fidélité au matériel est critique (port exact de la logique LSPC de MAME, zoom par ROM L0, cas limites). Si le rendu doré (T09) révèle des écarts difficiles, l'utiliser aussi pour le débogage. **Effort `high`** (pas `xhigh`, même pour une tâche L : la documentation de Fable 5.2 indique des gains inégaux au-delà de `high`, et `xhigh` a pesé environ la moitié du quota consommé par 3 agents le 2026-11-11).
- **Sonnet 5.5** (`claude-sonnet-5-5`) : tâches courtes et bien spécifiées (échafaudage, CLI, vue de code, documentation), pour ménager le quota.
- **Revue** : faire relire chaque branche par une session Opus 5.5 distincte (`/code-review`) avant la fusion, en particulier pour les tâches confiées à Sonnet.

## 9. Références partagées

| Document | Contenu |
|---|---|
| [reference/neogeo-hardware.md](reference/neogeo-hardware.md) | VRAM, SCB1–4, couleurs, formats de tuiles, zoom, sticky, auto-animation, limites |
| [reference/legacy-ngp-format.md](reference/legacy-ngp-format.md) | Format `.ngp` v1, bugs connus, règles de conversion |
| [reference/project-format-v2.md](reference/project-format-v2.md) | Schéma du nouveau format de projet |
| [reference/capture-format.md](reference/capture-format.md) | Contrat plugin Lua ↔ application (`.nscap`, canal de commandes, cache ROM) |
| [reference/asm-output.md](reference/asm-output.md) | Sortie ASM actuelle à préserver |
| [reference/ux-spec.md](reference/ux-spec.md) | Spécification de l'interface et des parcours utilisateur |
| [reference/api-contracts.md](reference/api-contracts.md) | Contrats d'API : index des modules livrés, contrats détaillés pour les tâches restantes |
| [reference/ngp-v2-migration-for-scripts.md](reference/ngp-v2-migration-for-scripts.md) | Guide de migration des scripts qui lisent les `.ngp` (NeoBubbleMan) vers le v2 |

## 10. Questions ouvertes (hypothèses par défaut en attendant la réponse de l'utilisateur)

| # | Question | Hypothèse par défaut |
|---|---|---|
| Q1 | Version et chemin de MAME ? | ✅ **MAME 0.276** dans `C:\MameNew`, **exécutable `Mame.exe`** (par défaut et pour les tests). `mame.ini` : `homepath .`, `rompath roms`, `pluginspath plugins`, `state_directory sta`, `snapshot_directory snap`. `roms/` contient `neogeo.zip` et 55 jeux.<br>⚠ Ce dossier sert aussi à d'autres projets de l'utilisateur (PHC25, X07, autres exécutables compilés). `mameOkWithNeoGeo.exe` est sa copie de sauvegarde « ordre des savestates connu » : **ne jamais toucher aux exécutables ni à la configuration de `C:\MameNew`**.<br>Un plugin `neosprites` expérimental existe déjà (`C:\MameNew\plugins\neosprites`, activé dans `plugin.ini`), ainsi que des dumps produits par lui (`C:\MameNew\neosprites\mslug\*.bin`) : voir T02. |
| Q2 | Langue de l'interface ? | ✅ Anglais par défaut, ressources localisables, traduction française fournie. |
| Q3 | Assembleur cible ? | ✅ **vasm** (syntaxe Motorola, `vasmm68k_mot`). La syntaxe actuelle est conservée (`global`, `section text`, `dc.w`). |
| Q4 | Stratégie ROM : dump des régions par Lua ou lecture des zips ? | ✅ **Décidé par T02 : dump Lua mis en cache = source principale ; lecture des zips = repli limité aux cartouches standard.** Mesures (MAME 0.276, `lastbld2`, 48 Mio de sprites) : `region:read` 0,024–0,044 s pour la région sprites ; MAME lancé + 4 régions + sortie ≈ 2,0 s (1,6 s sans dump) ; `read_u32` en boucle ≈ 14 Mio/s (≈ 3,5 s, à proscrire). Lecture des zips en Python : 0,2 s, mais il faut apparier les fichiers par CRC (les noms dans les zips diffèrent de ceux de MAME), fusionner parent/clone/BIOS, et `-listxml` n'expose pas les drapeaux de chargement (`ROM_LOAD16_BYTE` déduit des offsets pairs/impairs, `ROM_CONTINUE`/`ROM_FILL`/agencements spéciaux invisibles). Les régions dumpées sont identiques aux zips pour 4 jeux standard. Détails : `reference/capture-format.md` §4. |
| Q5 | Le dépôt doit-il être publié (GitHub) pour la CI ? | ✅ Oui. **Dépôt créé par l'utilisateur** : `https://github.com/Aurelien34/NeoSpritesWorkshop` (branche `main`, commit initial avec le plan). T00 ajoute le workflow CI. |
| Q6 | Données de test : que peut-on versionner ? | ✅ Les **captures de jeux** (`.nscap` : VRAM, palettes, PNG de l'écran) **peuvent être versionnées**, sans aucune ROM. Les projets `.ngp` d'exemple de l'utilisateur et leurs baselines ASM **sont versionnés** en copie dans `tests/data/legacy/` et `tests/data/legacy-asm/`, pour rejouer les tests en CI et sur une autre machine (décision du 2026-11-11, qui remplace la précédente « hors Git »). Les tests ne lisent **jamais** un autre dépôt : les assets de NeoBubbleMan sont **copiés** dans `tests/data/legacy/NeoBubbleMan/`. |
| Q7 | Scripts Python de NeoBubbleMan qui lisent le v1 : les migrer vers le v2, ou garder l'export v1 durablement ? | ✅ Migration plus tard, préparée par [reference/ngp-v2-migration-for-scripts.md](reference/ngp-v2-migration-for-scripts.md). D'ici là, l'export v1 (D10) reste disponible. |
| Q8 | Bibliothèque de docking (panneaux flottants ou détachables) ? | ✅ **Non** pour l'instant : Grid + GridSplitter (T20) suffit. À reconsidérer si une version de Dock.Avalonia compatible avec Avalonia 12 est publiée et maintenue, et seulement à la demande de l'utilisateur. |

## 11. Évolutions possibles (hors plan, sur demande de l'utilisateur)

Fonctions repérées dans les outils annexes de NeoBubbleMan, qui pourraient être intégrées nativement plus tard :

| Idée | Outil existant |
|---|---|
| Image PNG → sprites, en réutilisant les tuiles de la C-ROM, avec réduction des couleurs et palettes compactées | `tools/ImageToSprites.cs` (≈ 80 Kio) |
| Export d'objets nommés en metasprites (frames) | `tools/ngp_frames.py` |
| Export de décors (arènes) dans l'ordre matériel | `tools/ngp_arena.py` |
| Planches de tuiles C-ROM et fix | `tools/crom_sheet.py`, `tools/fix_sheet.py` |
| Tests MAME automatisés sans interface, avec captures d'écran | `tools/test.lua`, `tools/mame.ps1` |
