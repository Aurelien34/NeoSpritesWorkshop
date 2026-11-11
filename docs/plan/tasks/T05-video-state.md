# T05 — Modèle VideoState (VRAM, palettes, registres)

| Champ | Valeur |
|---|---|
| Statut | terminé |
| Dépend de | T01 |
| Débloque | T06, T08, T11 |
| Parallélisable avec | T03, T10, T21 |
| Taille | S |
| Fichiers possédés | `src/NeoGeo.Core/Video/State/**`, `tests/NeoGeo.Core.Tests/Video/State/**` |

## Objectif

Représenter l'état vidéo complet d'une frame NeoGeo, quelle qu'en soit la source : capture MAME, ou projet converti en VRAM pour l'aperçu.

## Contexte à lire

`reference/neogeo-hardware.md` §2–4, §6–7, §10 ; `reference/capture-format.md` §3 (chunks `VRAM`, `PALR`, `REGS`).

## Spécification

1. `VideoState` : `ushort[] Vram` (0x8800), `ushort[] PaletteRam` (8192), `int PaletteBank`, `LspcRegisters Registers` (vitesse, désactivation et compteurs d'auto-animation, source du fix, modulo/offset VRAM). Constructeur « vide » avec des valeurs par défaut cohérentes.
2. Vues décodées, **sans allocation** (`readonly ref struct` ou `readonly struct` calculées à la demande) :
   - `SpriteAttributes GetAttributes(int sprite)` : SCB2–4 décodés (zoom H/V, Y décodé, sticky, taille, X) ;
   - `SpriteTileEntry GetTile(int sprite, int tileIndex)` : SCB1 décodé (tuile 20 bits, palette, retournements, anim) ;
   - `FixCell GetFixCell(int col, int row)` ;
   - `Palette GetPalette(int index)` (banque active) ou `ReadOnlySpan<ushort>`.
3. Écriture symétrique (`SetAttributes`, `SetTile`, `SetFixCell`) : utilisée par T12/T15 pour construire une VRAM depuis un projet, et par les tests.
4. `Clone()` profond.

## Critères d'acceptation

- [x] Tests d'aller-retour encodage/décodage pour tous les champs, valeurs limites comprises (X = 511, Y négatif, taille 32/33, tuile 20 bits).
- [x] Le décodage de SCB3 respecte `Y = 496 − champ` (vérifier le comportement de l'ancien outil, `SpriteManager.ExtractSprites`).

## Notes de passation

**Livré** (`src/NeoGeo.Core/Video/State/`, namespace `NeoGeo.Core.Video`) : `VideoState`, `LspcRegisters`, `SpriteAttributes`, `SpriteTileEntry`, `FixCell` ; 17 tests dans `tests/NeoGeo.Core.Tests/Video/State/VideoStateTests.cs` (aller-retour de tous les champs, bornes, adresses SCB/fix, banques de palette, `Clone` profond, arguments invalides). Contrat README §3 mis à jour.

**Choix et écarts au contrat**
- Les vues décodées sont des `readonly record struct` (aucune allocation) ; les setters prennent ces structs. `GetPalette` alloue (construit un `Palette`) ; le chemin chaud utilise `GetPaletteWords` (span sur la palette RAM, banque active ou explicite).
- `Y = 496 - (SCB3 >> 7)` comme l'ancien outil (`SpriteManager.ExtractSprites`) : plage -15..496, aller-retour vérifié sur toute la plage. Les attributs sont **bruts** : la résolution des chaînes sticky (Y/taille/zoom V hérités, X cumulé) est laissée à T06/T11 ; `Size` est le champ 6 bits brut (33+ non interprété ; l'ancien outil le plafonne à 32).
- `SpriteTileEntry` : le constructeur depuis mots bruts est la fabrique `FromRaw(low, high)` (un constructeur `(ushort, ushort)` entrait en conflit de surcharge avec `(uint, int)` sur des littéraux). `GetAnimatedTile(counter)` applique l'auto-animation (3 bits prioritaire sur 2 bits).
- `PaletteBank` validé à 0/1 ; `Registers.ScreenShadow` ajouté (chunk `REGS`) ; `Backdrop` = couleur 15 de la palette 255 de la banque active.
- `AutoAnim` et `FixSource` sont réutilisés depuis `NeoGeo.Core.Project` (T10a) : dépendance Video -> Project au sein du même assembly.
- Sprites 0-447 pour SCB1 (au-delà c'est la fix map), 0-511 pour SCB2-4.

**Points ouverts** : le comportement exact de `Size >= 33` et la sémantique de `VramModulo` signé restent à confirmer par T06 contre MAME (non interprétés ici).

**Relecture avant fusion (Opus, session principale)** : décodage SCB1–4, fix map, auto-animation et backdrop vérifiés contre MAME, rien à corriger. Remarque non bloquante : `Video` réutilise `AutoAnim` et `FixSource` de `Project` (le matériel dépend du document) ; à déplacer si cela gêne.
