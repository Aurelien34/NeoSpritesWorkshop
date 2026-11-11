# T11 — Extraction d'objets depuis une capture

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T11-object-extraction) |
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

- [ ] Tests sur des `VideoState` synthétiques : chaînes sticky, fusion des voisins (cas positifs et négatifs), bouclage en X, objets vides ignorés.
- [ ] Tests de conversion vers le projet : palettes dédupliquées, coordonnées cohérentes (un objet extrait puis réexporté en VRAM, T12, se rend à l'identique, T06).
- [ ] Performance : extraction de 381 sprites < 1 ms.

## Notes de passation

_(à remplir par l'agent)_
