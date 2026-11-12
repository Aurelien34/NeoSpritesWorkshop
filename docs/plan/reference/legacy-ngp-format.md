# Format legacy `.ngp` (v1)

Format produit par l'ancien outil (`NeoGeoExtract/SpriteExtractor/ProjectFile.cs`, sauvegarde dans `ScreenGeneo/ScreenGen.cs`).
Exemples : `tests/data/legacy/*.ngp`.

## 0. Écosystème existant : producteurs et consommateurs du format v1

Projet de référence de l'utilisateur : **`C:\GitProjects\NeoBubbleMan`** (jeu NeoGeo assemblé avec vasm). À lire, sans le modifier (hors du périmètre de ce dépôt).

| Outil (NeoBubbleMan) | Rôle | Ce qu'il exige du format v1 |
|---|---|---|
| `ScreenGeneo.exe` (ancien outil) | **Produit** des `.ngp` compressés (zlib) | — |
| `tools/vram_dump.lua` | **Produit** des `.ngp` **non compressés** depuis MAME (VRAM lue par `REG_VRAMADDR`/`REG_VRAMRW`) | Voir les variantes au §3bis |
| `codegen` (dans le `PATH`, `NEO_GEN=codegen` dans le Makefile) | `gen/%.s` ← `assets/%.ngp` | Format complet |
| `tools/ngp_frames.py` | Les sprites **nommés** deviennent des « metasprites » (frames) | `Sprites[].Name`, `StickySprites`, `Tiles[].TileNumber/FlipH/FlipV/Palette.Colors`, `PositionY` ; zlib **ou** JSON brut |
| `tools/ngp_arena.py` | Décors d'arène | **`Scb1Address`** (ordre matériel = priorité d'affichage), `ShrinkingH/V`, `AutoAnim`, `PositionY` |
| `tools/sphere_tables.py` | Tables de la sphère de bulles | Le sprite `Name == "bubble"`, `Tiles[0].Palette.Colors` |
| `tools/ngp_preview.py` | Aperçu PNG d'un `.ngp` | Format complet |
| `Makefile`, cible `edit` | `ScreenGeneo.exe "C:\MameNew" assets/capture.ngp` | Ligne de commande de l'ancien outil |

Conséquences pour la réécriture (cf. README, décision D10) :
- l'import doit accepter les deux variantes produites (§3bis) ;
- **`Scb1Address` n'est pas inutile** : il donne l'ordre matériel d'origine. Il est conservé dans le modèle v2 (`source.sprite`) et réécrit à l'export v1 ;
- un **export v1** reste disponible tant que ces outils lisent le v1.

## 1. Encodage

- Fichier = flux **zlib** (`ZLibStream`, premier octet `0x78`) contenant du **JSON UTF-8** produit par `System.Text.Json` avec les noms de propriétés C# (PascalCase), **ou** directement le JSON non compressé (variante `vram_dump.lua`).
- Aucun numéro de version, aucun en-tête.
- Détection : décompresser si le premier octet est `0x78`, puis examiner le JSON : présence de `"format": "neosprites-project"` → v2 ; sinon, présence de `"Sprites"`/`"GameCode"` → v1.

## 2. Schéma

```jsonc
{
  "GameCode": "pulstar",                 // nom court MAME
  "Sprites": [ Sprite, ... ],            // objets de premier niveau (non sticky)
  "FixPalettes": [ Palette × 16 ],
  "FixLayerItems": [ FLItem × 1200 ]     // 40 colonnes × 30 lignes, rangement PAR LIGNE : index = x + y*40
}

Sprite = {
  "Tiles": [ SpriteTile, ... ],          // tuiles de la colonne, de haut en bas
  "ShrinkingH": 15,                      // 0–15
  "ShrinkingV": 255,                     // 0–255
  "Sticky": false,
  "PositionX": 192,                      // UInt16, 9 bits utiles
  "PositionY": 16,                       // Int16 = 496 − champ Y de SCB3
  "StickySprites": [ Sprite, ... ],      // colonnes collées à droite (imbriquées, Sticky = true, StickySprites vide)
  "Scb1Address": 1234,                   // adresse d'origine dans la VRAM de la capture = ordre matériel (cf. §0)
  "Name": "win_0"                        // peut être null ; dans l'UI, affiché "Name / @SCB1"
}

SpriteTile = {
  "TileNumber": 44322,                   // 20 bits
  "FlipH": false, "FlipV": false,
  "AutoAnim": 0,                         // 0 = None, 1 = Auto2Bits, 2 = Auto3Bits
  "Palette": Palette                     // palette COMPLÈTE recopiée dans chaque tuile
}

Palette = { "Colors": [ { "R": 152, "G": 192, "B": 192 } × 16 ] }
FLItem  = { "TileNumber": 255, "PaletteNumber": 0 }
```

Remarques :
- Les colonnes sticky imbriquées n'ont pas de `Tiles.Count` propre significatif : le matériel utilise la hauteur du premier sprite de la chaîne. Le zoom vertical aussi. Le zoom horizontal est propre à chaque colonne.
- Les lignes du fix layer stockées sont les lignes matérielles **2 à 31** (l'ancien outil retire les 2 premières lignes avec `Strip2Rows`).
- `Sprites` peut être vide (cf. `back_eyecatcher_mslug.ngp`, fix layer seul).
- Les colonnes sticky ont leurs propres `PositionX`, `PositionY`, `ShrinkingV`, `Scb1Address`, `Name` : valeurs de la capture, ignorées par le matériel (et par l'ancien CodeGen pour la position) mais pas forcément cohérentes avec le sprite principal (ex. `back_puzzle` : principal X = 471, sticky X = 94, `Scb1Address` du sticky inférieur à celui du principal). Constaté par T07.
- **Sticky imbriqués** : `back_samsho.ngp` contient une colonne sticky dont `StickySprites` n'est pas vide (5 copies des colonnes sticky suivantes). L'ancien CodeGen, `GetUniquePalettes` et les scripts de NeoBubbleMan ne lisent qu'un niveau : ces sprites imbriqués ne sont pas des colonnes. Le fichier compte donc 60 sprites mais **55 colonnes** réelles.
- Plusieurs objets peuvent partager le même `Scb1Address` (objets dupliqués dans l'ancien outil : `dragons.ngp`, `misc.ngp`).
- Les fichiers retouchés par d'autres outils peuvent avoir un autre ordre des membres (ex. couleurs `{"B","G","R"}` dans certaines palettes de `NeoBubbleMan/assets/arena01.ngp`).
- Certains outils omettent `StickySprites` sur les colonnes sticky (ex. une première version de `NeoBubbleMan/assets/arena03.ngp`, corrigée depuis et retirée des données de test) : l'import le traite comme une liste vide ; la réécriture v1 l'écrit toujours (`[]`), ce qui reste équivalent (décision du 2026-11-11 : écart toléré, pas reproduit).

## 3. Couleurs : origine et bug

Lecture depuis la savestate (`SaveStateManager.cs`, ~l. 199), à partir du mot NeoGeo `w` :

```
R = ((R4..1 << 2) | (R0 << 1) | D) << 2      // R4..1 = (w>>8)&0xF, R0 = bit 14, D = bit 15
G = ((G4..1 << 2) | (G0 << 1) | D) << 2      // G4..1 = (w>>4)&0xF, G0 = bit 13
B = ((B4..1 << 2) | (B0 << 1) | D) << 2      // B4..1 = w&0xF,       B0 = bit 12
```

Donc dans l'octet stocké : bits 7–4 = composante 4..1, bit 3 = bit 0 de la composante, bit 2 = bit sombre, bits 1–0 = 0.

Encodage vers la NeoGeo dans l'ancien outil (`Color.GetNeoGeoData()`) : **buggé**. Il prend le bit de poids faible en `(X >> 4) & 1` au lieu de `(X >> 3) & 1`, et il intervertit R0 et G0 (bits 13 et 14). Sur les exemples, 60 à 85 % des couleurs générées en ASM sont fausses (par ex. R=152 G=192 B=192 → `$29CC` au lieu de `$49CC`).

## 3bis. Variante produite par `vram_dump.lua` (NeoBubbleMan)

- JSON **non compressé**, `GameCode = "dump"`, `FixPalettes: []`, `FixLayerItems: []`, **pas de `Scb1Address`**, `Name = "S<index>_p<palette>"`, `ShrinkingH = 15` et `ShrinkingV = 255` forcés, `AutoAnim = 0`, `StickySprites: []` (les colonnes sticky sont des sprites séparés, à X + 16).
- Couleurs : composante 5 bits mise à l'échelle `c8 = c5 * 255 // 31` ; **le bit sombre est perdu**.
- `PositionY` peut être négatif (`y - 512` si `y > 256`).
- **Détection de l'encodage couleur**, fichier par fichier : si une composante a ses bits 1–0 non nuls, ou ne respecte pas le motif de l'ancien outil, c'est la variante mise à l'échelle → `c5 = round(c8 * 31 / 255)`, bit sombre à 0. Sinon c'est la variante ScreenGeneo (§3). Consigner la variante détectée dans les avertissements d'import.

## 4. Règles de conversion v1 → v2 (implémentées par T07)

1. **Couleur** : reconstruire le mot exact :
   ```
   w = ((R>>4)&0xF)<<8 | ((G>>4)&0xF)<<4 | ((B>>4)&0xF)
     | ((R>>3)&1)<<14 | ((G>>3)&1)<<13 | ((B>>3)&1)<<12
     | D<<15            où D = (R>>2)&1, ou vote majoritaire sur R/G/B si incohérent
   ```
   Vérifié sur les 4 exemples : le bit sombre est cohérent sur les trois composantes pour 100 % des couleurs. Exception : la palette par défaut codée en dur dans l'ancien outil (`SaveStateManager.paletteDefault`, valeurs 0/85/170/255), qui ne vient pas de la NeoGeo : la conversion est alors approchée, ce qui est acceptable. Consigner un avertissement si le vote majoritaire a dû être utilisé.
2. **Palettes** : dédupliquer par valeur (16 mots identiques → même palette) dans la table de palettes v2, **en conservant l'ordre de première apparition défini par l'ancien `SpriteManager.GetUniquePalettes`** : toutes les tuiles des colonnes de premier niveau de tous les objets d'abord, puis toutes les tuiles des colonnes sticky. Cet ordre garantit une sortie ASM identique. Les 16 palettes du fix sont ajoutées à la table et référencées par `fixLayer.palettes`.
3. **Objets** : chaque `Sprite` de premier niveau → un `SpriteObject` dont `columns = [lui-même] + StickySprites`. `X/Y` = `PositionX/PositionY`. `shrinkV` = celui du premier. `shrinkH` par colonne. Tuiles par colonne = ses `Tiles`. Si une colonne sticky a un nombre de tuiles différent du premier, conserver ses tuiles et consigner un avertissement.
4. **Nom** : `Name` (peut être null → nom généré à l'export comme l'ancien outil : index de l'objet).
5. **Fix layer** : 30 lignes stockées → lignes matérielles 2 à 31 de la grille 40 × 32 v2. Lignes 0 et 1 remplies avec la tuile de remplissage (`FixLayerItems[0].TileNumber`, palette 0). Conserver l'information de « ligne de départ = 2 » si nécessaire à l'export compatible.
6. **Scène** : un seul `Scene` nommé d'après le fichier.
7. `Scb1Address` est conservé dans `objects[].source.sprite` (= `Scb1Address / 64`, l'index du sprite matériel d'origine). Il est absent pour la variante `vram_dump.lua` : déduire alors l'index du nom `S<index>_p…` s'il correspond.
8. Préréglages d'export : `prefix` = nom du fichier sans extension (comportement de l'ancien CLI), base des palettes de sprites = 16.
9. Fix vide (`FixLayerItems: []`) : fix layer v2 rempli avec la tuile `$0FF` en palette 0, et un avertissement.

## 5. Export v2 → v1 (implémenté par T07)

**Comportement par défaut de l'application (décision de l'utilisateur)** : un projet ouvert depuis un fichier v1 est réenregistré **en v1, au même chemin**, par Ctrl+S ; le passage au v2 est une action explicite. Avant la première réécriture, l'original est copié en `<nom>.ngp.v1.bak`. Si le projet contient des données que le v1 ne sait pas représenter (plusieurs scènes, etc.), l'application prévient et propose de convertir en v2.

Tant que les outils de NeoBubbleMan lisent le v1, l'application et le CLI savent **écrire** un `.ngp` v1 (variante ScreenGeneo, compressée zlib, fidèle au §2) :
- couleurs : formule de lecture de l'ancien outil (§3), donc **sans perte**, bit sombre compris ;
- une scène au choix (v1 n'en a qu'une) ; objets → `Sprites` avec `StickySprites` ; `Scb1Address = source.sprite * 64` (ou un index séquentiel si absent) ;
- fix : lignes matérielles 2 à 31 → 1200 `FixLayerItems` ;
- données v2 sans équivalent v1 (scènes supplémentaires, nom des palettes, animation de scène…) : perdues, avec un avertissement explicite ;
- test d'aller-retour : v1 → v2 → v1 redonne un JSON équivalent à l'original (à l'ordre des propriétés près), et les scripts Python de NeoBubbleMan produisent la même sortie sur l'original et sur le fichier réexporté (test manuel ou `RequiresLegacyData`).

## 6. Implémentation (T07)

Code : `src/NeoGeo.Core/Project/Legacy/` ; fabrique à utiliser par l'app et le CLI : `DefaultProjectSerializer.Create()`.

- **Fidélité de la réécriture v1** : ce que le modèle v2 ne porte pas est conservé dans `NeoProject.LegacyState` (`LegacyProjectState`, jamais écrit en v2) : compression, encodage des couleurs, ordre des propriétés (`ScreenGeneo` ou `VramDump`, détecté sur le premier sprite), présence de `Scb1Address`, scène importée, valeurs v1 des colonnes sticky (positions, `ShrinkingV`, `Scb1Address`, nom, sticky imbriqués bruts), triplet d'origine des couleurs non canoniques (palette par défaut de l'ancien outil), forme d'un fix non standard (`[]`, `null`, ≠ 1200 éléments ou ≠ 16 palettes). Un document non modifié est réécrit **à l'identique** (JSON décompressé identique octet pour octet sur les 4 exemples ; identique à l'ordre des membres près sur les assets de NeoBubbleMan). Sorties de `ngp_frames.py`, `ngp_arena.py` et `sphere_tables.py` vérifiées identiques sur les originaux et les fichiers réexportés.
- **Après modification** : l'objet garde ses valeurs v1 (clé : `SpriteObject.Id`) ; le `ShrinkingV` d'une colonne sticky suit celui de l'objet s'il lui était égal à l'import ; les `Scb1Address` d'origine restent valables tant que `source.sprite` n'a pas changé, sinon `source.sprite × 64` (+ 64 par colonne sticky), sinon un index séquentiel (à partir du sprite matériel 1). Objet sans état (nouveau, dupliqué) : sticky `PositionX = (X + 16 k) & 0x1FF`, `PositionY = Y`, `Name = null`.
- **Détection des couleurs** : `NeoColor.DetectLegacyEncoding` (T01), complété ainsi : si aucune couleur n'est un niveau mis à l'échelle exact mais que toutes ont les bits 1–0 à zéro, le fichier est ScreenGeneo et les bits sombres incohérents sont tranchés par vote (§4.1).
- **Palettes** : dédupliquées par valeur, y compris entre le fix et les sprites (une palette du fix identique à une palette de sprite partage son id). Ordre : sprites principaux, colonnes sticky, puis palettes du fix (et la palette noire si le fix n'en a pas).
- `export.prefix` reste `null` à l'import (= nom du fichier sans extension, project-format-v2.md §2) plutôt que d'être figé à la valeur du nom.

Codes de diagnostic (`LegacyDiagnostics`) :

| Code | Gravité | Signification |
|---|---|---|
| NSL100 | info | variante détectée (zlib/JSON brut, encodage des couleurs, ordre des propriétés, `Scb1Address`) |
| NSL101 | avert. | couleurs qui ne correspondent exactement à aucun encodage |
| NSL102 | avert. | bits sombres incohérents, vote majoritaire |
| NSL103 | info | couleurs de la palette par défaut de l'ancien outil approchées (originaux conservés pour la réécriture) |
| NSL104 | avert. | deux triplets différents donnent le même mot (réécriture v1 non exacte pour eux) |
| NSL105 | avert. | palette absente ou sans 16 couleurs (complétée en noir) |
| NSL106 | avert. | valeur hors limites, bornée ou masquée |
| NSL110 | avert. | colonne sticky de hauteur différente (tuiles conservées) |
| NSL111 | info | `ShrinkingV` propre à une colonne sticky (ignoré par le matériel, conservé) |
| NSL112 | avert. | structure sticky inattendue (principal marqué sticky, sticky imbriqués ignorés) |
| NSL113 | avert. | `AutoAnim` inconnu, lu comme aucun |
| NSL114 | avert. | sprite sans tuile |
| NSL115 | avert. | entrée `null` ignorée |
| NSL120 | avert. | fix vide, rempli avec `$0FF` palette 0 (§4.9) |
| NSL121 | avert. | `FixLayerItems` ≠ 1200 éléments |
| NSL122 | avert. | `FixPalettes` ≠ 16 palettes |
| NSL200 | avert. | scènes non exportées (le v1 n'en a qu'une) |
| NSL201 | avert. | noms de palettes perdus |
| NSL202 | avert. | auto-animation ou fond de la scène perdus |
| NSL203 | info | drapeaux masqué/verrouillé perdus |
| NSL204 | avert. | fix sur le SFIX du BIOS (non représentable) |
| NSL205 | avert. | contenu des lignes 0–1 du fix perdu |
| NSL206 | avert. | préréglages d'export perdus |
| NSL207 | info | état de l'éditeur ou propriétés inconnues perdus |
| NSL208 | avert. | palettes inutilisées perdues |
| NSL209 | avert. | bit sombre perdu (fichier en couleurs mises à l'échelle) |
| NSL210 | erreur | référence à un id de palette absent (écrit en noir) |
| NSL211 | avert. | objet sans colonne non écrit |
| NSL212 | info | références de capture perdues |
| NSL213 | avert. | aucune scène : aucun sprite écrit |
| NSL214 | avert. | hauteur matérielle (`size` v2, D11) différente du nombre de tuiles : le v1 n'a pas de taille, chaque colonne est écrite avec ses `size` premières tuiles (toutes si `size` est plus grand, la hauteur est alors perdue) |
