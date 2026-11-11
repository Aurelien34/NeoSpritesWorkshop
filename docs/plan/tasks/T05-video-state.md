# T05 — Modèle VideoState (VRAM, palettes, registres)

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T05-video-state) |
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

- [ ] Tests d'aller-retour encodage/décodage pour tous les champs, valeurs limites comprises (X = 511, Y négatif, taille 32/33, tuile 20 bits).
- [ ] Le décodage de SCB3 respecte `Y = 496 − champ` (vérifier le comportement de l'ancien outil, `SpriteManager.ExtractSprites`).

## Notes de passation

_(à remplir par l'agent)_
