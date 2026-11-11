# T04 — RomSet : sources de ROM et cache

| Champ | Valeur |
|---|---|
| Statut | à valider |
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

- [x] Tests avec un faux dossier de cache et de faux zips générés à la volée (contenu synthétique).
- [x] Test `RequiresRoms` : chargement réel de 2 jeux, dont un avec agencement spécial s'il est disponible ; les deux sources donnent des `SpriteTileSet` identiques quand les deux sont disponibles.
- [x] Le chargement depuis le cache d'un jeu de 32 Mio prend moins de 1,5 s (Release).

## Notes de passation

**Livré** (branche `task/T04-romset-cache`) :

- `ZoomRom.Generate()` et `ZoomRom.Default` (128 Kio, seconde moitié en miroir comme `000-lo.lo`) : la table L0 est **calculée** et utilisée par toutes les sources (décision ci-dessous) ; elle n'est jamais lue ni dumpée.
- `Rom/RomSet.cs` : record du contrat + propriété `Origin` (diagnostic : dossier du cache ou zips utilisés).
- `Rom/Sources/` : `IRomSource` (`TryLoad` + `LoadAsync` avec `IProgress<double>` et annulation), `RomLoadResult`, `RomLoadException`, `RomSourceBase` (messages préfixés par le nom de la source, code de jeu validé et mis en minuscules) ; `RegionCacheRomSource` ; `ZipRomSource` ; `IGameRomLayoutProvider` + `GameRomLayout`/`RomFileInfo` (attributs de `-listxml`) ; `RomLoadOverrides` (données) ; `RomSetProvider` (sources dans l'ordre, un seul jeu gardé, `Unload`, thread-safe).
- `ZipRomSource` : cherche dans le zip du jeu, du parent (`cloneof`) puis du BIOS ; appariement par **CRC + taille** (les noms des zips diffèrent de MAME) puis par nom ; CRC vérifié après lecture ; sprites placés en `ROM_LOAD16_BYTE` à l'offset `-listxml`, fix copiés tels quels ; entrées sans CRC (`NO_DUMP`) ignorées. Messages : fichier (nom, CRC, taille, région), zips fouillés et zips absents du dossier.
- **Agencements spéciaux** vérifiés contre `neogeo.cpp` (tag `mame0276`, téléchargé et analysé par script) : `kizuna`, `kof95` et `whp` n'ont que des trous entre banques, décrits par les offsets de `-listxml` (aucune surcharge nécessaire, contrairement à l'ancien outil qui concaténait des paires). Les vrais cas invisibles dans `-listxml` sont **tous** repris en données, générées depuis la source : `ROM_CONTINUE` (11 jeux dont `aof`) et `ROM_LOAD32_BYTE` (9 prototypes). `aof` est vérifié contre la région dumpée par MAME (identique) ; les autres seulement contre la source (ROM absentes).
- `LspcRenderer.Render(VideoState, RomSet, RenderOptions, FrameBuffer)` (une ligne).

**Tests** (`tests/NeoGeo.Core.Tests/Rom/Sources/`, 54 cas dont 4 `RequiresRoms` et 1 `Perf`) : caches et zips synthétiques générés à la volée (manifeste au format du prototype, CRC, `file`, erreurs de manifeste, fichier absent, taille, CRC faux, clone, trous, `ROM_CONTINUE`, `ROM_LOAD32_BYTE`, `NO_DUMP`, progression, annulation, fournisseur et repli). ROM réelles : `pbobblen` par `ZipRomSource` identique au décodage indépendant par paires (`RomZips` de T06) ; `aof` avec et sans surcharge ; **cache contre zip** pour `pbobblen` et `aof` : les régions sont dumpées par MAME avec le plugin prototype de T02 (`-noreadconfig`, dossier temporaire, rien n'est écrit dans `C:\MameNew`, ≈ 1,4 s par jeu), `SpriteTileSet`, fix du jeu et du BIOS identiques ; table générée = `000-lo.lo` sur 128 Kio. Le test L0 de T06 (`RealRomRenderTests`) est inchangé.

Solution complète (Release) : sans variables 611 réussis / 21 ignorés ; avec `NSW_ROMS_DIR` et `NSW_MAME_DIR` 649 réussis / 3 ignorés (données legacy). `dotnet format --verify-no-changes` propre.

**Mesures** (Release) : jeu synthétique de 32 Mio depuis le cache, CRC compris : **77 ms** (objectif 1,5 s) ; régions réelles : `pbobblen` 12 ms, `aof` 14 ms.

**Écarts et précisions au contrat** (README §3 et `capture-format.md` §4 mis à jour dans un commit distinct) :

- `RomSet.Origin` ajouté (init, hors constructeur positionnel). `TryLoad` est annoté `[NotNullWhen(true)] out RomSet?`.
- Contrat du manifeste précisé (`capture-format.md` §4, « Contrat du lecteur ») : `size` obligatoire, `file` et `crc32` facultatifs (CRC vérifié seulement s'il est présent : le plugin n'en écrit pas), `sprites` et `fixedbios` obligatoires, `fixed` facultative, `zoomy` ignorée. Le prototype de T02 écrit dans `<exchange>/roms/` et non `<cache>/<jeu>/` : à aligner par T08/T14.
- `RomSetProvider` libère le jeu gardé **avant** d'en charger un autre (pour ne pas tenir deux jeux en mémoire) : après un échec, plus rien n'est gardé.
- `ZipRomSource` : taille de région = fin du dernier fichier placé (MAME déclare la taille dans `ROM_REGION`, absente de `-listxml`) ; identique au dump pour les 2 jeux testés. Les tuiles éventuellement manquantes en fin de région seraient transparentes dans les deux cas.

**Hors chemins possédés** : `src/NeoGeo.Core/Rom/ZoomRom.cs` (générateur), `src/NeoGeo.Core/Video/Rendering/LspcRenderer.cs` (surcharge d'une ligne), `src/NeoGeo.Core/NeoGeo.Core.csproj` (`InternalsVisibleTo NeoGeo.Core.Tests`, pour tester `RomLoadOverrides` et injecter des surcharges synthétiques), `docs/plan/README.md` §3, `reference/capture-format.md` §4, `reference/neogeo-hardware.md` §8. Pas de nouveau paquet (`System.IO.Compression` et `System.Text.Json` du BCL).

**Points ouverts** :

- T14 : implémenter `IGameRomLayoutProvider` depuis `-listxml` : `region`, `offset` (hexadécimal sans préfixe), `size`, `crc` ; `cloneof` ; `Bios` = `romof` du parent racine (`neogeo`). Fournir aussi la racine du cache à `RegionCacheRomSource` et choisir l'ordre des sources (`cache`, puis `zip`).
- T08 : le plugin doit écrire `<cache>/<jeu>/manifest.json` (ou l'app déplace le dossier) ; ajouter `crc32` est possible plus tard sans changer le lecteur.
- Non supportés par `ZipRomSource` (le cache les couvre) : jeux chiffrés (D4), fix construit par code (`ROM_FILL` dans `fixed`, 46 jeux chiffrés), `sbp` (`ROM_IGNORE` dans `fixed`), bootlegs `svcboot`/`svcplusa` (`ROM_CONTINUE` dans `fixed`).
- Le test cache/zip dépend du plugin prototype de T02 (`mame/spike/neosprites_spike`) : à basculer sur le plugin de T08 quand il existera.
- Le type de banque du fix (`FixBankType`) n'est pas dans `RomSet` (propriété de la cartouche, jeux chiffrés) : à fournir par T14 si besoin.

> **Décision de l'utilisateur (2026-11-11)** : la table de zoom vertical L0 est **calculée** par la règle trouvée par T06 (`inverse_bits8(L xor $88) ≤ zoom`, vérifiée octet par octet contre `000-lo.lo`) au lieu d'être lue dans `neogeo.zip` ni dumpée depuis MAME. T04 ajoute ce générateur (par ex. `ZoomRom.Generate()`) et l'utilise par défaut ; le test `RequiresRoms` de T06 qui compare à `000-lo.lo` reste comme garde-fou. Seule la SFIX (fix du BIOS) reste à prendre dans `neogeo.zip` ou dans la région `:fixedbios`.
