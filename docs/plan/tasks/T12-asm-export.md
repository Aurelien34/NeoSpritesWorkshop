# T12 — Export ASM compatible + données VRAM

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T12-asm-export) |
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

- [ ] Baselines générées avec l'ancien CLI (`NSW_LEGACY_DIR`) pour les 4 exemples (`NSW_EXAMPLES_DIR`). Elles dérivent des projets de l'utilisateur, donc elles restent **hors Git** (README Q6) : soit régénérées à la volée par le test (`dotnet run` de l'ancien CodeGen, sous Windows), soit écrites dans un dossier ignoré (`tests/.local/legacy-asm/`). Le nom du fichier de sortie détermine le préfixe : garder les noms d'origine.
- [ ] Test `RequiresLegacyData` : nouvelle sortie et baseline sont **identiques hors commentaires et hors mots des blocs de palettes**.
- [ ] Tests toujours exécutés : sortie ASM d'un petit projet synthétique comparée à un fichier attendu écrit à la main d'après `asm-output.md` (commitable : il ne contient aucune donnée de l'utilisateur).
- [ ] La sortie s'assemble avec **vasm** (`vasmm68k_mot -Fvobj`) si l'outil est disponible (test facultatif `[Trait("Category","RequiresVasm")]`, chemin dans `NSW_VASM`).
- [ ] Test : chaque mot de palette correspond à la conversion exacte (`legacy-ngp-format.md` §4.1).
- [ ] Test : `VramBuilder` puis `ObjectExtractor` (T11), si disponible, redonne les mêmes objets.

## Notes de passation

_(à remplir par l'agent)_
