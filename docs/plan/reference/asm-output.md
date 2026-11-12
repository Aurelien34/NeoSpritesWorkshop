# Sortie ASM actuelle (à préserver)

Source : `NeoGeoExtract/SpriteExtractor/AsmCodeGenerationItem.cs`, `SpriteManager.cs` (`GenerateCodeAsAsm_*`), `FixLayerManager.cs` (`GenerateCodeAsAsm_FixLayer`), `Sprite.cs`/`SpriteTile.cs` (`GetNeoGeoData_*`), `CodeGen/Program.cs`.

Assembleur cible : **vasm, syntaxe Motorola (`vasmm68k_mot`)**.

L'utilisateur intègre ce fichier dans ses projets NeoGeo. **Les labels, l'ordre des blocs et la structure des données doivent rester identiques.** Seuls changent les mots de couleur (bug corrigé, cf. `legacy-ngp-format.md` §3). Les lignes de commentaire (`;`) peuvent être améliorées.

## 1. Squelette du fichier (CLI `codegen <projet> <sortie.s>`)

`prefix` = nom du fichier de sortie sans extension (CLI) ou nom du projet (GUI).

```asm
	global <prefix>FixPalettes_start, <prefix>FixPalettes_end 
	global <prefix>FixMap_start, <prefix>FixMap_end 
	...                                  ; une ligne "global" par bloc, dans l'ordre des blocs
                                         ; (noter l'espace final et la tabulation initiale)

	section text

; <description du bloc>
<label>_start:
	dc.w $xxxx, $xxxx, ...               ; N mots par ligne, hexadécimal minuscule sur 4 chiffres, séparés par ", "
<label>_end:
                                         ; ligne vide après chaque bloc
```

`WordsPerLine` vaut 16 par défaut, 32 pour les blocs SCB1, 41 pour la fix map. Un bloc vide produit seulement `_start:` puis `_end:`.

## 2. Ordre des blocs (CLI = tout ; GUI = cases cochées, même ordre)

1. `<prefix>FixPalettes` — 16 palettes × 16 mots.
2. `<prefix>FixMap` — fix map compactée (cf. §3).
3. `<prefix>SpritePalettes` — palettes uniques (par valeur) utilisées par les tuiles de la scène, **dans l'ordre de la table de palettes** (`project-format-v2.md` §3). L'import legacy (T07) range la table dans l'ordre de l'ancien `GetUniquePalettes` (`legacy-ngp-format.md` §4.2) : la sortie d'un projet importé est donc identique ; une palette ajoutée ensuite est émise après les autres.
4. SCB1 :
   - `<prefix>Sprites_scb1_header` : 2 mots : nombre d'objets, nombre total de colonnes (sprites matériels) ;
   - pour chaque objet `i` : `<prefix>Sprite_scb1_<nom>` (nom = `Name` ou l'index `i`) ; pour chaque colonne (principale puis sticky) : 1 mot = nombre de mots de la colonne (`2 × tuiles`), puis les paires de mots SCB1 ;
   - `<prefix>Sprites_scb1_footer` (vide).
5. SCB2 : `<prefix>Sprites_scb2_header` (vide), puis `<prefix>Sprite_scb2_<nom>` (1 mot par colonne), puis `<prefix>Sprites_scb2_footer` (vide).
6. SCB3 : idem avec `scb3`.
7. SCB4 : idem avec `scb4`.

## 3. Encodage des données

**SCB1, par tuile** (`palIndex` = index dans la liste des palettes uniques **+ 16**) :
```
mot0 = tile & 0xFFFF
mot1 = flipH | flipV<<1 | (anim==2bits)<<2 | (anim==3bits)<<3 | ((tile>>16)&0xF)<<4 | (palIndex&0xFF)<<8
```

**SCB2, par colonne** : `(shrinkV & 0xFF) | (shrinkH & 0xF) << 8`. L'ancien outil prend le `ShrinkingV` stocké dans chaque colonne ; pour les colonnes sticky d'un projet importé, c'est celui du premier sprite (copié à la capture).

**SCB3, par colonne** :
- colonne principale : `((496 + 512 − Y) & 0x1FF) << 7 | 0<<6 | (taille & 0x3F)` ;
- colonne sticky : `1<<6 | (taille & 0x1F)`.

`taille` = `size` de l'objet s'il est présent (format v2, décision D11, T16), sinon le nombre de tuiles **de la colonne** (ancien outil : sortie inchangée pour tout projet sans `size`, donc pour tout projet v1). SCB1 contient toujours **toutes** les tuiles de la colonne, qui peuvent dépasser la taille (tuiles lues par le matériel avec un zoom V < 255) ; le commentaire du bloc SCB1 (« N vertical tiles ») donne le nombre de tuiles de la colonne 0.

**SCB4, par colonne** : principale `(X & 0x1FF) << 7` ; sticky `0`.

**Palettes** : 16 mots NeoGeo par palette (désormais les mots bruts exacts).

**Fix map** :
- tuile de remplissage = `tile` de la **première cellule** de la grille (ligne 2 matérielle, colonne 0) ;
- pour chaque ligne stockée `r` (0–29) **non vide** (au moins une cellule dont la tuile ≠ remplissage) : 1 mot `r + 2` (ligne matérielle) puis 40 mots `palette<<12 | tile` ;
- description : `Fix map data 40 columns, N used tiles. The first word of each line is the row number. Set VRAM_MOD ($3C0004) register to 32 when transfering to VRAM` (N = nombre de lignes émises ; l'ancien libellé « used tiles » est erroné).

## 4. Données de référence pour les tests

Baselines générées avec l'ancien `codegen` (runtime .NET 8). Elles sont versionnées dans `tests/data/legacy-asm/` (décision du 2026-11-11), à partir des exemples de `tests/data/legacy/`. Régénération (T12) :

```powershell
$env:NSW_LEGACY_DIR = 'C:\GitProjects\NeoSpritesWorkshop\NeoGeoExtract'
./tests/NeoGeo.Core.Tests/Export/generate-legacy-baselines.ps1
```

Le script copie les sources de `CodeGen` et `SpriteExtractor` dans un dossier temporaire hors du dépôt (rien n'est écrit dans `NeoGeoExtract/`, et le `Directory.Build.props` du dépôt ne s'applique pas), les compile, puis exécute `codegen <exemple>.ngp tests/data/legacy-asm/<exemple>.s` pour chaque exemple (le nom de sortie donne le préfixe).

`LegacyBaselineTests` (`RequiresLegacyData`, sauté avec la marche à suivre si les baselines manquent) importe chaque exemple avec `DefaultProjectSerializer` (T07), l'exporte avec le préfixe d'origine et vérifie :
- l'identité ligne à ligne **hors commentaires et hors mots des blocs de palettes** (critère de la fiche) ;
- l'identité **octet pour octet** hors mots de palettes (commentaires et fins de ligne mélangées compris) ;
- pour les palettes, que chaque mot est la conversion exacte (`legacy-ngp-format.md` §4.1) des couleurs du fichier v1, dans l'ordre de `GetUniquePalettes`.
