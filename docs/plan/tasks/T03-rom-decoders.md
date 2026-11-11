# T03 — Décodeurs de tuiles (C-ROM, S-ROM, L0)

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T03-rom-decoders) |
| Dépend de | T01 |
| Débloque | T04, T06 |
| Parallélisable avec | T05, T10, T21 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Core/Rom/Decoding/**`, `src/NeoGeo.Core/Rom/SpriteTileSet.cs`, `src/NeoGeo.Core/Rom/FixTileSet.cs`, `src/NeoGeo.Core/Rom/ZoomRom.cs`, `tests/NeoGeo.Core.Tests/Rom/Decoding/**` |

## Objectif

Transformer des données ROM brutes (tableaux d'octets, **indépendamment de leur provenance**) en tuiles indexées prêtes pour le rendu.

## Contexte à lire

- `reference/neogeo-hardware.md` §8, §9, §5.
- MAME : `neogeo_spr.cpp` (`optimize_sprite_data`, `m_sprite_gfx_address_mask`, décodage du fix).
- Ancien code (référence de comportement) : `SaveStateManager.ExtractSpriteBankImage`, `GetCRomFileContent`, `FixLayerManager.ReadFixRomTilePixelIndexes`.

## Spécification

1. `SpriteTileSet` :
   - `FromMameRegion(ReadOnlySpan<byte> spritesRegion)` : données de la région MAME `sprites` (format de T02) ;
   - `FromCRomPair(ReadOnlySpan<byte> cOdd, ReadOnlySpan<byte> cEven)` et `FromCRomPairs(IEnumerable<(byte[] odd, byte[] even)>)` : fichiers séparés (repli zip) ;
   - stockage décodé : **1 octet par pixel** (index 0–15), 256 octets par tuile, dans un tableau contigu. On paie le décodage une fois et le rendu reste trivial. Mesurer la mémoire : 64 Mio de C-ROM donnent 128 Mio décodés. Si c'est trop, prévoir une variante compacte à 4 bits par pixel avec décodage par ligne, et documenter le choix ;
   - décodage **parallélisé** (`Parallel.For` par blocs de tuiles) ;
   - `TileCount`, `AddressMask` (comportement MAME pour un numéro hors limites), `GetTilePixels(int tile)` qui applique le masque ;
   - décodage **paresseux** optionnel par banque, si le temps de chargement d'un gros jeu dépasse 1 s.
2. `FixTileSet` : `FromRom(ReadOnlySpan<byte>)`, 64 octets par tuile (1 octet par pixel), `TileCount` (souvent 4096).
3. `ZoomRom` : encapsule les 128 Kio de la L0, avec un accès typé utilisé par le moteur (T06). Ne pas réinterpréter ici : exposer les octets et des aides documentées d'après MAME.

## Critères d'acceptation

- [ ] Tests avec des données synthétiques construites à la main : une tuile dont chaque pixel a une valeur connue est encodée au format C-ROM (encodeur de test) puis décodée à l'identique ; idem pour le fix.
- [ ] Test d'équivalence : pour une paire C-ROM synthétique, `FromCRomPair` et `FromMameRegion` (avec la région construite comme le ferait MAME en `ROM_LOAD16_BYTE`) donnent le même résultat.
- [ ] Test `[Trait("Category","RequiresRoms")]` : décodage d'un jeu réel depuis `NSW_ROMS_DIR`, avec mesure du temps (objectif < 1 s pour 32 Mio en Release).

## Notes de passation

_(à remplir par l'agent)_
