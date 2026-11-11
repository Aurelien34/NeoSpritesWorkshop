# T12 — Export ASM compatible + données VRAM

| Champ | Valeur |
|---|---|
| Statut | terminé |
| Dépend de | T10 (T07 uniquement pour les tests de compatibilité avec les baselines legacy : à finaliser dès que T07 est terminé) |
| Débloque | T13, T15, T23, T27 |
| Parallélisable avec | T04, T06, T07, T08, T11 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Core/Export/**`, `tests/NeoGeo.Core.Tests/Export/**` |

## Objectif

Générer depuis un projet v2 :
- le **même fichier assembleur** que l'ancien outil, aux couleurs près (corrigées) ;
- une **image VRAM/palettes** (`VideoState`) de la scène, pour l'aperçu dans l'app et l'injection dans MAME ;
- des exports PNG.

## Contexte à lire

- `reference/asm-output.md` (spécification de référence, à suivre **à la lettre**).
- `reference/legacy-ngp-format.md` §4.2 (ordre des palettes).
- Ancien code : `AsmCodeGenerationItem.cs`, `SpriteManager.GenerateCodeAsAsm_*`, `FixLayerManager.GenerateCodeAsAsm_FixLayer`, `Sprite.GetNeoGeoData_*`, `SpriteTile.GetNeoGeoData`.

## Spécification

1. Modèle intermédiaire `AsmBlock` (type, label, description, `ushort[]` données, mots par ligne) et `AsmWriter` (texte, `\n` ou fin de ligne de la plateforme selon l'option ; par défaut identique à l'ancien outil, qui utilise `File.WriteAllLines`, donc la fin de ligne de la plateforme).
2. `SceneCompiler` : `Scene` + `PaletteTable` + `ExportSettings` → données matérielles (palettes uniques dans l'ordre compatible, SCB1–4 par objet et par colonne, fix map compactée). C'est **la seule** implémentation de l'encodage ; l'ASM et la VRAM la consomment toutes deux.
3. `AsmExporter.Export(project, sceneId, settings) → string` : blocs et ordre de `asm-output.md` §2, avec respect des cases de `ExportSettings.Blocks`.
4. `VramBuilder.Build(project, sceneId) → VideoState` : place les sprites à partir de l'index 1 (vérifier la convention avec T06/MAME pour le sprite 0), les palettes de sprites à partir de `spritePaletteBase`, les palettes du fix en 0–15 et la fix map. Il sert à l'aperçu de la scène (T23) et à l'injection (T15).
5. `PngExporter` : scène (via T06, si disponible) ou objet, avec facteur d'échelle entier. Cette partie peut être livrée après T06 ; la noter dans la passation si elle est reportée.

## Critères d'acceptation

- [x] Baselines générées avec l'ancien CLI (`NSW_LEGACY_DIR`) pour les 4 exemples (`NSW_EXAMPLES_DIR`). Elles dérivent des projets de l'utilisateur, donc elles restent **hors Git** (README Q6) : soit régénérées à la volée par le test (`dotnet run` de l'ancien CodeGen, sous Windows), soit écrites dans un dossier ignoré (`tests/.local/legacy-asm/`). Le nom du fichier de sortie détermine le préfixe : garder les noms d'origine.
- [x] Test `RequiresLegacyData` : nouvelle sortie et baseline sont **identiques hors commentaires et hors mots des blocs de palettes**.
- [x] Tests toujours exécutés : sortie ASM d'un petit projet synthétique comparée à un fichier attendu écrit à la main d'après `asm-output.md` (commitable : il ne contient aucune donnée de l'utilisateur).
- [x] La sortie s'assemble avec **vasm** (`vasmm68k_mot -Fvobj`) si l'outil est disponible (test facultatif `[Trait("Category","RequiresVasm")]`, chemin dans `NSW_VASM`).
- [x] Test : chaque mot de palette correspond à la conversion exacte (`legacy-ngp-format.md` §4.1).
- [ ] Test : `VramBuilder` puis `ObjectExtractor` (T11), si disponible, redonne les mêmes objets. → T11 non livré : remplacé pour l'instant par un décodage direct de la VRAM (`VramBuilderTests.Decoding_the_vram_gives_back_the_objects`) ; à brancher sur `ObjectExtractor` après T11.

## Notes de passation

**Livré** (`src/NeoGeo.Core/Export/`, espace de noms `NeoGeo.Core.Export` ; contrat ajouté au README §3) :
- `SceneCompiler` : **seule** implémentation de l'encodage matériel (`asm-output.md` §3) → `CompiledScene` (16 palettes du fix, source du fix, grille 40 × 32, fix map compactée lignes 2–31 avec tuile de remplissage = ligne 2 colonne 0, palettes de sprites, `CompiledObject`/`CompiledColumn` avec SCB1–4 par colonne). Fonctions d'encodage publiques (`Scb1Low/High`, `Scb2`, `Scb3Main/Sticky`, `Scb4`). Erreurs bloquantes (scène inconnue, id de palette absent) : `ExportException` avec emplacement.
- `AsmBlock`/`AsmBlockKind` + `AsmWriter` (`AsmWriterOptions` : `NewLine` = fin de ligne de la plateforme par défaut ; la ligne `section text` garde ses `\n` intégrés comme l'ancien `File.WriteAllLines`, donc LF/CRLF mélangés sous Windows, octet pour octet ; `NormalizeLineEndings` pour une sortie homogène).
- `AsmExporter.Export(project, sceneId, settings?, options?)` : blocs et ordre de `asm-output.md` §2, cases de `ExportSettings` (une case SCB décochée retire en-tête, objets et pied, comme l'ancien GUI). Descriptions (commentaires) **reprises mot pour mot** de l'ancien outil, y compris « used tiles » de la fix map, pour une sortie identique hors couleurs. `ResolvePrefix` : `Prefix`, sinon nom du fichier projet, sinon nom de la scène. `CheckLabels` : NSE001 (caractères invalides pour vasm), NSE002 (labels en double, p. ex. objet nommé « 1 » et objet sans nom d'index 1), NSE003 (différence de casse seule, conflit avec `-nocase` de NeoBubbleMan).
- `VramBuilder` : `VideoState` d'une scène (objets sur des sprites consécutifs à partir de 1, palettes du fix 0–15, palettes de sprites à partir de `spritePaletteBase`, fix 32 lignes, couleur de fond en palette 255 couleur 15, registres d'auto-animation et source du fix) ; `BuildDetailed` renvoie aussi les placements (`FindObject(sprite)` pour relier `FrameBuffer.OwnerSprite` à un objet, utile à T23) et des diagnostics NSE010–NSE013 (sprites au-delà de 447, palettes au-delà de 255, tuiles au-delà de 32, fond qui écrase une palette de sprite). Options : `FirstSprite`, `PaletteBank`.
- `PngExporter` : rendu d'un **objet** sans zoom (flips, image d'auto-animation, index 0 transparent), PNG avec facteur entier.
- Tests (`tests/NeoGeo.Core.Tests/Export/`, 62) : écrivain, encodages, ordre des palettes, fix map, sortie du projet synthétique comparée à `tests/data/asm/synthetic.s` (écrit à la main), conversion exacte des couleurs, exemple v2 commité, VRAM, PNG, vasm (`RequiresVasm`, drapeaux du Makefile de NeoBubbleMan), compatibilité legacy (`RequiresLegacyData`, 3 tests).
- **Compatibilité legacy finalisée** (T07 fusionné dans la branche) : `LegacyBaselineTests` importe les 4 exemples avec `DefaultProjectSerializer.Create()` et compare aux baselines de l'ancien `codegen` : identiques ligne à ligne hors commentaires et palettes, **et octet pour octet hors mots de palettes** (commentaires et fins de ligne compris) ; mots de palettes = conversion exacte §4.1 des couleurs v1. Baselines générées par `tests/NeoGeo.Core.Tests/Export/generate-legacy-baselines.ps1` (copie des sources de l'ancien outil dans `%TEMP%`, compilation net8.0, exécution) dans `tests/.local/legacy-asm/` (ignoré par Git, jamais commité) ; procédure dans `asm-output.md` §4. Test sauté avec la marche à suivre si elles manquent.
- Vérification ponctuelle (rien de commité ni d'écrit dans NeoBubbleMan) : sur `intro`, `misc` et `dragons` de NeoBubbleMan, la sortie est identique à `gen/*.s` hors mots de palettes ; les sorties des 4 exemples s'assemblent avec vasm.

**Écarts / décisions** :
- **Ordre des palettes de sprites = ordre de la table** (restreint aux palettes utilisées par les tuiles de la scène, uniques par valeur), conformément à `project-format-v2.md` §3 et à la remarque de T07, et non un parcours des tuiles à la `GetUniquePalettes` : identique pour un projet importé (T07 range la table dans cet ordre), plus stable pour un projet édité (une palette ajoutée est émise à la fin). `asm-output.md` §2 mis à jour.
- La base des palettes de sprites dans SCB1 est `ExportSettings.SpritePaletteBase` (16 par défaut = ancien outil).
- SCB2 utilise le `ShrinkV` de l'objet pour toutes ses colonnes (le v2 n'a pas de `ShrinkingV` par colonne ; jamais différent sur les exemples ni sur les assets de NeoBubbleMan).
- Les lignes 0 et 1 du fix ne sont pas exportées en ASM (comme l'ancien outil) mais sont écrites dans la VRAM.
- Les objets masqués (`hidden`) sont exportés (état d'édition seulement).
- Budgets du validateur (T10) comptés par scène : **confirmé**, l'export porte sur une scène ; le fix layer et ses palettes sont communs au projet.
- Fichiers hors chemins possédés : `docs/plan/README.md` (§3, section Export), `docs/plan/reference/asm-output.md` (§2 point 3, §4), `tests/data/asm/synthetic.s` (nouveau, synthétique).

**Points ouverts** :
- Sprite 0 laissé vide par `VramBuilder` (`FirstSprite = 1`, convention usuelle) : à confirmer avec T06 / `neogeo_spr.cpp`.
- Export PNG d'une **scène** : à faire après T06 (via `LspcRenderer`). Le rendu d'objet ignore le zoom.
- Critère `VramBuilder` → `ObjectExtractor` : à brancher après T11.
- CLI (T13) : prendre le préfixe du nom du fichier de sortie (`settings.Prefix = Path.GetFileNameWithoutExtension(sortie)`), utiliser `DefaultProjectSerializer.Create()`, afficher `CheckLabels` et `ProjectValidator`. Passer NeoBubbleMan au nouveau `codegen` changera ses couleurs à l'écran (mots de palettes corrigés, D8) : prévenir l'utilisateur.
- L'ancien outil (et donc le `codegen` actuel de NeoBubbleMan) plante sur un `.ngp` non compressé (variante `vram_dump.lua`) ; le nouveau l'accepte (via T07).

**Relecture avant fusion (Opus, session principale, courte pour ménager le quota)** : 268/268 tests avec `NSW_EXAMPLES_DIR`, `NSW_LEGACY_DIR` et `NSW_VASM` (sortie identique à l'ancien CodeGen hors mots de palette sur les 4 exemples, assemblage vasm OK) ; fichier temporaire de vérification NeoBubbleMan absent de l'historique ; `tests/.local/` ignoré ; rien d'écrit dans NeoBubbleMan ni dans `NeoGeoExtract/`. **À reporter dans T13** : prévenir l'utilisateur que les couleurs à l'écran de NeoBubbleMan changeront au passage au nouveau `codegen` (mots de palette corrigés, D8).

**Point ouvert relevé à la relecture de T06** : `VramBuilder` laisse le sprite 0 à zéro, donc à X = 0 ; MAME (et `LspcRenderer`) le redessine sur chaque ligne non pleine, d'où une colonne parasite possible à gauche. Le garer hors écran (`SCB4 = $BE00`) avec un test de rendu, avant toute utilisation par T15 ou T23.

**Résolu (2026-11-11, session principale)** : quand `FirstSprite > 0`, `VramBuilder` écrit `SCB4 = $BE00` (`VramBuilder.ParkedSprite0Scb4`, X = 380) pour le sprite 0 ; tests `Unused_sprite_0_is_parked_off_screen` (rendu avec une tuile 0 opaque, contrôle sans garage) et `Sprite_0_is_not_parked_when_the_scene_starts_on_it`. ⚠ En `RenderArea.FullPlane`, X = 380 est dans le plan affiché : la colonne du sprite 0 (tuile 0, sur toute la hauteur) y reste visible. T23 devra l'exclure de l'aperçu plein plan (par exemple `RenderOptions.SpriteFilter` sans le sprite 0) ou l'accepter comme fidèle au matériel.
