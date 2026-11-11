# T03 — Décodeurs de tuiles (C-ROM, S-ROM, L0)

| Champ | Valeur |
|---|---|
| Statut | terminé |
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

- [x] Tests avec des données synthétiques construites à la main : une tuile dont chaque pixel a une valeur connue est encodée au format C-ROM (encodeur de test) puis décodée à l'identique ; idem pour le fix.
- [x] Test d'équivalence : pour une paire C-ROM synthétique, `FromCRomPair` et `FromMameRegion` (avec la région construite comme le ferait MAME en `ROM_LOAD16_BYTE`) donnent le même résultat.
- [x] Test `[Trait("Category","RequiresRoms")]` : décodage d'un jeu réel depuis `NSW_ROMS_DIR`, avec mesure du temps (objectif < 1 s pour 32 Mio en Release).

## Notes de passation

**Livré** (branche `task/T03-rom-decoders`) :

- `src/NeoGeo.Core/Rom/Decoding/SpriteTileDecoder.cs` (interne) : port de `neosprite_optimized_device::optimize_helper` (MAME 0.276), 8 pixels par ligne de demi-tuile via une table d'étalement de bits (`ulong`), sans allocation ; `Parallel.For` par blocs de 4096 tuiles ; calcul du masque comme `get_region_mask`.
- `SpriteTileSet` : `FromMameRegion(byte[])` (sans copie), `FromMameRegion(ReadOnlySpan<byte>)` (copie puis décodage parallèle), `FromCRomPair`, `FromCRomPairs` (décodage direct depuis les paires, sans tampon entrelacé), `Empty`, `TileCount`, `AddressMask`, `Pixels`, `GetTilePixels`, `GetTileRow`.
- `FixTileDecoder` (interne) + `FixTileSet` : `FromRom`, `Empty`, `TileCount`, `AddressMask` (`(taille − 1) / 32`, comme MAME), `Pixels`, `GetTilePixels`, `GetTileRow`.
- `ZoomRom` : `FromRom` (copie, ≥ 64 Kio), `Data`, `GetEntry(zoomY, zoomLine)` = `Data[(zoomY << 8) | zoomLine]`, `TileOf`/`RowOf`. Aucune réinterprétation : le miroir et le cas taille ≥ 33 restent à T06.
- Tests (`tests/NeoGeo.Core.Tests/Rom/Decoding/`, 32 cas dont 3 `RequiresRoms`) : encodeurs de test indépendants (format C-ROM « blocs HD, BD, HG, BG » et S-ROM), aller-retour sprite et fix, équivalence paire ↔ région `ROM_LOAD16_BYTE`, comparaison pixel par pixel avec un port littéral de `neosprite_regular_device::draw_pixel`, chemin parallèle, masques (dont région non puissance de 2), tuile partielle, entrées invalides. ROM réelles : `lastbld2` (48 Mio, région et paires identiques), `pbobblen` (région de 5 Mio, masque 8 Mio), SFIX (CRC décodé de référence) et L0 (zoom 255 = identité) de `neogeo.zip`.
- Vérification visuelle (non commitée) : planches PNG de la SFIX (police ASCII lisible, dans l'ordre) et de tuiles de `mslug` (images cohérentes).

**Mesures** (Release, machine de dev) : `lastbld2` 48 Mio → 96 Mio décodés en **38 ms** (`FromMameRegion`) / 60 ms (`FromCRomPairs`). Objectif < 1 s largement tenu : **pas de décodage paresseux ni de variante 4 bits** ; stockage 1 octet/pixel retenu (comme MAME). Mémoire : ×2 la taille des C-ROM, 256 Mio au maximum (2^20 tuiles adressables ; au-delà, les tuiles ne sont pas décodées).

**Écarts / précisions au contrat** (README §3 mis à jour) :

- Ajouts : surcharges `byte[]` (évitent une copie, car un `ReadOnlySpan` ne peut pas être capturé par `Parallel.For` sans code `unsafe`), `Empty`, `AddressMask` (fix aussi), `Pixels`, `GetTileRow`, constantes de taille, aides de `ZoomRom`.
- `FromCRomPair(s)` : les deux fichiers d'une paire doivent avoir la même taille, et toutes les paires sauf la dernière une taille multiple de 64 octets (`ArgumentException` sinon). Une tuile finale incomplète est complétée par des zéros (MAME lirait au-delà du tampon).
- `ZoomRom.FromRom` accepte ≥ 64 Kio (MAME n'adresse que les 64 premiers Kio) pour permettre des tables synthétiques dans les tests de T06.
- Hors chemins possédés : `docs/plan/README.md` (§3) et `reference/neogeo-hardware.md` (§5 L0, §10 masques sprite et fix) complétés.

**Points ouverts** :

- Commutation de banques du fix (Garou, MSlug 3, KOF2000) : non gérée ici ; `GetTilePixels` accepte des numéros > 0xFFF et applique le masque, l'appelant (T06) ajoutera `0x1000 × banque` s'il la porte.
- Fix de taille non multiple de 32 octets : le masquage intra-tuile de MAME n'est pas reproduit (aucune ROM connue).
- `dotnet format --verify-no-changes` signale des espaces dans `Project/Serialization/JsonLayout.cs` (T10a, préexistant, non modifié ici).

**Relecture avant fusion (Opus, session principale)** : décodage C-ROM (ordre des plans, moitié gauche à 0x40), masque d'adresse (`get_region_mask` sur les données décodées, tuile hors ROM transparente), ordre des colonnes du fix (`0x10, 0x18, 0x00, 0x08`, quartet bas à gauche) et indexation L0 vérifiés contre MAME 0.276 ; rien à corriger.
