# T07 — Import des projets legacy `.ngp`

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T07-legacy-import) |
| Dépend de | T10 (et T01 pour `NeoColor.FromLegacyRgb`) |
| Débloque | T12 |
| Parallélisable avec | T04, T06, T08, T11 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Core/Project/Legacy/**`, `tests/NeoGeo.Core.Tests/Project/Legacy/**` |

## Objectif

Ouvrir tout projet v1 (ancien outil **et** `vram_dump.lua` de NeoBubbleMan) et le convertir **sans perte** en modèle v2. Savoir aussi **réécrire du v1** pour les chaînes d'outils existantes (README D10).

## Contexte à lire

- `reference/legacy-ngp-format.md` en entier (règles de conversion §4).
- `reference/project-format-v2.md`.
- Exemples : `C:\GitProjects\NeoSpritesWorkshop\Examples\*.ngp`. Ils sont **hors Git** : ne pas les copier dans le dépôt (README Q6). Les tests les lisent via `NSW_EXAMPLES_DIR` et sont marqués `RequiresLegacyData`.
- Pour les tests toujours exécutés (CI), construire en code des **projets v1 synthétiques** (JSON PascalCase + zlib) couvrant les mêmes cas : colonnes sticky, palettes dupliquées, nom null, fix seul, animation, zoom.

## Spécification

1. DTO internes calqués sur le JSON v1 (PascalCase, `AutoAnim` numérique), désérialisés avec `System.Text.Json` après décompression zlib.
2. `LegacyProjectImporter.Import(Stream) → (NeoProject project, IReadOnlyList<ImportWarning> warnings)` qui applique les règles §4.1 à §4.8, **en respectant l'ordre de déduplication des palettes**.
3. Brancher la détection v1 dans `ProjectSerializer.Load` (coordination avec T10 : T10 expose un point d'extension, T07 l'implémente).
4. Tolérance : `Sprites`, `StickySprites`, `Name`, `Scb1Address` ou `FixLayerItems` null ou absents ; `FixLayerItems` vide ou de taille différente de 1200 (avertissement) ; JSON non compressé ; `PositionY` négatif.
5. Détection de la **variante d'encodage des couleurs** (`legacy-ngp-format.md` §3bis).
6. `LegacyProjectExporter.Export(NeoProject, sceneId, Stream) → warnings` : écriture v1 selon `legacy-ngp-format.md` §5. C'est aussi le chemin d'**enregistrement par défaut** d'un projet ouvert en v1 (réécriture en place, décision de l'utilisateur) : la sortie doit être fidèle et l'aller-retour v1 → modèle → v1 sans perte.

Contexte supplémentaire : `C:\GitProjects\NeoBubbleMan` (lecture seule), notamment `tools/vram_dump.lua`, `tools/ngp_frames.py`, `tools/ngp_arena.py`, `tools/sphere_tables.py` et `assets/*.ngp` (autres exemples réels, à lire via un chemin absolu, jamais copiés).

## Critères d'acceptation

- [ ] Les 4 exemples s'importent sans erreur ; les nombres d'objets, de colonnes et de tuiles correspondent (back_puzzle : 18 objets / 86 colonnes ; back_samsho : 4 / 60 ; back_shmup : 30 / 81 ; back_eyecatcher_mslug : 0 objet, fix seul).
- [ ] Pour chaque couleur importée, `NeoColor.ToLegacyRgb()` (aide de test) redonne exactement le RVB d'origine, hors palette par défaut.
- [ ] Aller-retour v1 → v2 → enregistrement → rechargement : modèle identique.
- [ ] Les avertissements sont exposés (affichés plus tard par l'UI).
- [ ] Les `.ngp` de `C:\GitProjects\NeoBubbleMan\assets\` s'importent aussi (`RequiresLegacyData`).
- [ ] Variante `vram_dump.lua` : test synthétique (JSON brut, couleurs mises à l'échelle, sans `Scb1Address`).
- [ ] Aller-retour v1 → v2 → v1 : JSON équivalent à l'original. Vérification manuelle avec l'utilisateur que `ngp_frames.py` et `ngp_arena.py` donnent la même sortie sur l'original et sur le fichier réexporté.

## Notes de passation

_(à remplir par l'agent)_
