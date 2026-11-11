# T11 — Extraction d'objets depuis une capture

| Champ | Valeur |
|---|---|
| Statut | terminé |
| Dépend de | T05, T10 |
| Débloque | T22 |
| Parallélisable avec | T04, T06, T07, T08 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Core/Extraction/**`, `tests/NeoGeo.Core.Tests/Extraction/**` |

## Objectif

Transformer les sprites matériels d'un `VideoState` en **objets** compréhensibles par l'utilisateur (chaînes de colonnes), puis les convertir en `SpriteObject` du projet, avec leurs palettes.

## Contexte à lire

- `reference/neogeo-hardware.md` §3–4.
- Ancien code : `SpriteManager.ExtractSprites`, `MergeNeighbours` (option « Force sticky sprites »).

## Spécification

1. `HardwareObject` : index du premier sprite, liste des index des colonnes, rectangle englobant à l'écran (zoom compris), zoom H/V, nombre de tuiles, visibilité (dans l'écran visible, partiellement, hors écran), et « vide » si toutes ses tuiles sont transparentes. Calculer ce dernier point avec `SpriteTileSet` si fourni.
2. `ObjectExtractor.Extract(VideoState, ExtractionOptions) → IReadOnlyList<HardwareObject>` :
   - chaînes sticky natives ;
   - option `MergeNeighbours` : regroupe les colonnes non sticky adjacentes (X contigu, même Y, même hauteur, même zoom V), avec la même sémantique que l'ancien outil mais implémentée proprement (en O(n log n), sans les `SkipWhile` imbriqués) ;
   - options pour ignorer les sprites de hauteur 0, les sprites hors écran et les objets entièrement transparents.
3. `ObjectExtractor.FindAt(x, y)` / `FindInRect(rect)`, à partir d'un `FrameBuffer.OwnerSprite` (T06) ou à défaut des rectangles englobants.
4. `ProjectImporter.ToSpriteObjects(VideoState, IEnumerable<HardwareObject>, PaletteTable target)` :
   - crée des `SpriteObject` (X/Y à la convention du projet, zooms, colonnes, tuiles) ;
   - **ajoute ou réutilise les palettes** dans la table cible (déduplication par valeur) ;
   - sur demande, convertit une tuile auto-animée à la frame courante ou conserve le bit d'animation (conservé par défaut) ;
   - nom par défaut : `obj_<index>`.
5. `FixLayerImporter.FromVideoState(VideoState) → (cells, palettes 0–15, source)` : remplace l'ancien « Copy fix layer » et « Copy fix palettes ».

## Critères d'acceptation

- [x] Tests sur des `VideoState` synthétiques : chaînes sticky, fusion des voisins (cas positifs et négatifs), bouclage en X, objets vides ignorés.
- [x] Tests de conversion vers le projet : palettes dédupliquées, coordonnées cohérentes (un objet extrait puis réexporté en VRAM, T12, se rend à l'identique, T06).
- [x] Performance : extraction de 381 sprites < 1 ms.

## Notes de passation

_Agent Opus 5.5, 2026-11-11, branche `task/T11-object-extraction`._

**Fait** (`src/NeoGeo.Core/Extraction/`, contrats ajoutés au README §3) :
- `HardwareObject` (immuable) : sprites des colonnes de gauche à droite, zooms, X (SCB4), Y (496 − champ), taille brute, `TileCount = min(taille, 32)`, largeur (somme des `zoomH + 1`), hauteur de fenêtre (comme `SpriteChainBounds`), `Bounds` (X/Y normalisés -15..496, peut dépasser 512 = bouclage), `Visibility` (bouclage compris), `IsMerged`, `IsEmpty` (`bool?`, null sans `SpriteTileSet`), `UsesTilesBeyondSize`, `SpriteAt`/`Intersects` modulo 512.
- `ObjectExtractor.Extract(state, options[, tiles])` : chaînes sticky natives (un sprite 0 sticky n'a pas de tête : taille 0, comme `ObjectRenderer.Measure`) ; `MergeNeighbours` en deux passes reprenant la sémantique de l'ancien outil (1. objets consécutifs par index ; 2. sprites isolés chaînés par position), mais avec la vraie largeur (`zoomH + 1`, l'ancien outil supposait 16), le même zoom V exigé, une table de hachage (O(n)) et le bouclage en X géré (y compris un anneau complet de 512 px). Objets triés par premier sprite. Filtres : hauteur 0 (par défaut), hors écran, vides.
- « Vide » : tuiles réellement lues par le matériel (`GetUsedTileMask(taille, zoomV)`, même calcul que `draw_sprites` avec `ZoomRom.Default`, mis en cache), toutes les frames d'auto-animation testées.
- `FindAt` / `FindInRect` : par `FrameBuffer.OwnerSprite` si fourni, sinon par rectangles (priorité au sprite d'index le plus élevé sous le point).
- `ProjectImporter.ToSpriteObjects` : X/Y/ShrinkV/ShrinkH/tuiles/miroirs, palettes `GetOrAdd` (banque active), auto-animation conservée par défaut ou figée (`FreezeAutoAnimation`, frame = `AutoAnimFrame` ou compteur de l'état ; tuile stockée si l'auto-animation est désactivée), `Source = (CaptureName, premier sprite)`.
- `FixLayerImporter.FromVideoState` → `FixLayerSnapshot(Cells en ordre FixLayer, palettes 0–15 de la banque active, source)` (déconstructible).
- Tests (`tests/NeoGeo.Core.Tests/Extraction/`, 32) dont l'aller-retour extraction → projet → `VramBuilder` → rendu identique pixel à pixel (chaîne avec zooms H et miroirs, zoom V, chaîne qui boucle avec auto-animation, voisins fusionnés). Perf (Release) : 0,03 ms sans fusion, 0,08 ms avec, pour 381 sprites.

**Écarts au contrat / choix** :
- `FindAt`/`FindInRect` sont statiques et prennent la liste d'objets (pas d'état dans l'extracteur).
- Paramètres en plus : `SpriteTileSet?` (surcharge d'`Extract`), `ExtractionOptions.SpriteCount` (381 par défaut : les sprites 381–447 ne sont jamais affichés ; l'ancien outil lisait 448), `ObjectImportOptions` et une collection de diagnostics facultative pour `ToSpriteObjects` (codes nouveaux NSX001 info « tuiles lues au-delà de la taille », NSX002 « taille ≥ 33 ramenée à 32 », NSX003 « objet de taille 0 ignoré »).
- Nom par défaut `obj_<index du premier sprite>` (et non l'index dans la liste) : stable pour une capture ; les doublons éventuels sont signalés par `AsmExporter.CheckLabels`.
- Pas de méthode qui applique le fix au projet : l'app doit passer par les commandes d'annulation (T10b, `SetFixCellsCommand`, `AddPaletteCommand`).

**Points ouverts** :
- **Zoom V et taille** : avec un zoom V < 255, le matériel lit des tuiles SCB1 au-delà de la taille (ex. taille 8, zoom 127 → tuiles 0–15). Le modèle v2 confond taille et nombre de tuiles d'une colonne : ces tuiles ne sont pas importées (signalé par `UsesTilesBeyondSize` et NSX001), l'objet réexporté diffère donc. À trancher avec l'utilisateur (T24 ou évolution du format : taille distincte du nombre de tuiles). **Tranché le 2026-11-11 : évolution du format (D11), tâche T16.**
- Une taille ≥ 33 devient 32 tuiles (identique à zoom 255, différent sinon).
- Hors T11 : `LegacyExamplesTests.AllRealProjectsImportAndRewriteIdentically` échoue sur `NeoBubbleMan/assets/arena03.ngp`, fichier non versionné créé le 2026-11-11 à 18:27 dans NeoBubbleMan (réécriture v1 différente). Aucun lien avec l'extraction ; à examiner côté T07. Tous les autres tests passent. **Résolu le 2026-11-11** : fichier écrit par un outil qui omet `StickySprites` sur les colonnes sticky ; le test compare désormais une clé absente comme une liste vide, et lit des copies versionnées dans `tests/data/legacy/NeoBubbleMan/`.
