# T04 — RomSet : sources de ROM et cache

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T04-romset-cache) |
| Dépend de | T03, T02 (décision Q4) |
| Débloque | T09, T13, T14, T25 |
| Parallélisable avec | T06, T07, T08, T11 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Core/Rom/RomSet.cs`, `src/NeoGeo.Core/Rom/Sources/**`, `tests/NeoGeo.Core.Tests/Rom/Sources/**` |

## Objectif

Obtenir le `RomSet` d'un jeu (tuiles de sprites, fix du jeu, fix du BIOS, ROM L0) **sans que l'appelant sache d'où viennent les données**, et le plus vite possible lors des ouvertures suivantes.

## Contexte à lire

- `reference/capture-format.md` §4 (cache ROM).
- `reference/neogeo-hardware.md` §8–9.
- Notes de passation de T02 (décision Q4, format des régions).
- Ancien code : `CRomBankDefinition.cs` (agencements spéciaux), `FixLayerManager` (recherche de `*.s1`, repli `neogeo.zip` / `sfix`).

## Spécification

1. `IRomSource` avec `bool TryLoad(string gameCode, out RomSet set, out string? error)`, plus une variante asynchrone avec `IProgress<double>` et annulation.
2. `RegionCacheRomSource` : lit `<données app>/roms/<jeu>/` (fichiers `*.bin` + `manifest.json` produits par le plugin) et vérifie tailles et CRC.
3. `ZipRomSource` (repli) :
   - entrées : dossier `roms` de MAME, description du jeu (fichiers C/S, jeu parent `cloneof`, BIOS `neogeo`) ;
   - la description vient d'un `IGameRomLayoutProvider`, implémenté dans `NeoGeo.Mame` (T14) à partir de `mame -listxml <jeu>` (attributs `region`, `offset`, `size`). Ici, définir l'interface et une implémentation de test ;
   - recherche des fichiers dans le zip du jeu puis du parent, `sfix` dans `neogeo.zip` (la table L0 n'est plus lue : voir la décision ci-dessous) ;
   - table de surcharges pour les agencements que `-listxml` ne décrit pas (`ROM_CONTINUE`) : reprendre les cas de `CRomBankDefinition.cs` (aof, kizuna, kof95, whp) sous forme de données, et vérifier contre `neogeo.cpp`.
4. `RomSetProvider` : essaie les sources dans l'ordre configuré, garde en mémoire le dernier `RomSet` chargé (un seul jeu à la fois) et peut le décharger.
5. Messages d'erreur clairs : quel fichier manque, dans quel zip.

## Critères d'acceptation

- [ ] Tests avec un faux dossier de cache et de faux zips générés à la volée (contenu synthétique).
- [ ] Test `RequiresRoms` : chargement réel de 2 jeux, dont un avec agencement spécial s'il est disponible ; les deux sources donnent des `SpriteTileSet` identiques quand les deux sont disponibles.
- [ ] Le chargement depuis le cache d'un jeu de 32 Mio prend moins de 1,5 s (Release).

## Notes de passation

_(à remplir par l'agent)_

> **Décision de l'utilisateur (2026-11-11)** : la table de zoom vertical L0 est **calculée** par la règle trouvée par T06 (`inverse_bits8(L xor $88) ≤ zoom`, vérifiée octet par octet contre `000-lo.lo`) au lieu d'être lue dans `neogeo.zip` ni dumpée depuis MAME. T04 ajoute ce générateur (par ex. `ZoomRom.Generate()`) et l'utilise par défaut ; le test `RequiresRoms` de T06 qui compare à `000-lo.lo` reste comme garde-fou. Seule la SFIX (fix du BIOS) reste à prendre dans `neogeo.zip` ou dans la région `:fixedbios`.
