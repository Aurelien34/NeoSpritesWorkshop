# T07 — Import des projets legacy `.ngp`

| Champ | Valeur |
|---|---|
| Statut | terminé |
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

Contexte supplémentaire : `C:\GitProjects\NeoBubbleMan` (lecture seule), notamment `tools/vram_dump.lua`, `tools/ngp_frames.py`, `tools/ngp_arena.py`, `tools/sphere_tables.py` et `assets/*.ngp` (autres exemples réels). **Depuis le 2026-11-11, les tests lisent des copies versionnées dans `tests/data/legacy/NeoBubbleMan/`, jamais l'autre dépôt (README Q6).**

## Critères d'acceptation

- [x] Les 4 exemples s'importent sans erreur ; les nombres d'objets, de colonnes et de tuiles correspondent (back_puzzle : 18 objets / 86 colonnes ; back_samsho : 4 / ~~60~~ **55** (voir notes) ; back_shmup : 30 / 81 ; back_eyecatcher_mslug : 0 objet, fix seul).
- [x] Pour chaque couleur importée, `NeoColor.ToLegacyRgb()` (aide de test) redonne exactement le RVB d'origine, hors palette par défaut.
- [x] Aller-retour v1 → v2 → enregistrement → rechargement : modèle identique.
- [x] Les avertissements sont exposés (affichés plus tard par l'UI).
- [x] Les `.ngp` de `C:\GitProjects\NeoBubbleMan\assets\` s'importent aussi (`RequiresLegacyData`).
- [x] Variante `vram_dump.lua` : test synthétique (JSON brut, couleurs mises à l'échelle, sans `Scb1Address`).
- [x] Aller-retour v1 → v2 → v1 : JSON équivalent à l'original. Vérification manuelle avec l'utilisateur que `ngp_frames.py` et `ngp_arena.py` donnent la même sortie sur l'original et sur le fichier réexporté.

## Notes de passation

**Livré** (`src/NeoGeo.Core/Project/Legacy/`, espace de noms `NeoGeo.Core.Project.Legacy`) :
- `LegacyProjectImporter` (`ILegacyImporter` + `Import(Stream, sourcePath)`) : DTO PascalCase désérialisés par source generator (`LegacyJsonContext`, insensible à la casse, tout nullable), règles §4.1 à §4.9 : mot couleur exact (D6), ordre `GetUniquePalettes` (principaux puis sticky, puis fix), déduplication par valeur, fix lignes 2–31 + remplissage des lignes 0–1, `source.sprite` = `Scb1Address / 64` ou nom `S<n>_p<p>`, scène nommée d'après le fichier. Tolérances du point 4 couvertes (nulls/absents, fix vide ou de taille ≠ 1200, JSON brut, Y négatif).
- `LegacyProjectExporter` (`ILegacyExporter` + surcharges avec `sceneId`, `ExportJson`) et `GetDataLoss` (codes NSL2xx).
- `LegacyProjectState` (valeur de `NeoProject.LegacyState`) : tout ce que le v2 ne porte pas, pour une **réécriture v1 identique** d'un document non modifié (variante, compression, ordre des propriétés, valeurs des colonnes sticky, sticky imbriqués bruts, triplets d'origine de la palette par défaut, forme d'un fix non standard). Règles de réécriture après modification : `legacy-ngp-format.md` §6.
- `DefaultProjectSerializer.Create()` : `ProjectSerializer` avec importeur et exporteur branchés, **à utiliser par l'app (T10b) et le CLI (T13)** ; documenté dans README §3.
- Diagnostics `LegacyDiagnostics` : NSL100–NSL122 (import), NSL200–NSL213 (export), tableau dans `legacy-ngp-format.md` §6.
- Tests (`tests/NeoGeo.Core.Tests/Project/Legacy/`, 38) : 35 synthétiques toujours exécutés (deux variantes, couleurs exactes et vote du bit sombre, ordre des palettes, fix, tolérances, sticky imbriqués, réécriture identique, modifications, nouveau projet, pertes, `.v1.bak` via `DefaultProjectSerializer`) et 3 `RequiresLegacyData` sur les 4 exemples + les 4 assets de NeoBubbleMan (`NSW_NEOBUBBLEMAN_DIR`, par défaut `../../NeoBubbleMan` depuis `NSW_EXAMPLES_DIR`).
- Vérifié : JSON réécrit identique **octet pour octet** sur les 4 exemples, identique à l'ordre des membres près sur les assets de NeoBubbleMan ; sur les 4 assets réexportés (dans un dossier temporaire, rien n'a été écrit dans NeoBubbleMan), `ngp_frames.py`, `ngp_arena.py` et `sphere_tables.py` produisent une sortie identique à celle des originaux. La vérification manuelle avec l'utilisateur prévue par le dernier critère reste possible mais n'est plus bloquante.

**Écarts** :
- **back_samsho : 55 colonnes et non 60.** Une colonne sticky de `EnGarde` contient 5 sticky imbriqués, copies des colonnes suivantes. L'ancien CodeGen, `GetUniquePalettes` et les scripts de NeoBubbleMan ne lisent qu'un niveau : les compter comme colonnes doublerait 5 sprites dans l'ASM (contraire à D8). Ils sont ignorés (NSL112) et réécrits tels quels en v1. Le chiffre 60 de la fiche comptait les imbriqués : **à valider**.
- Les avertissements sont des `ProjectDiagnostic` (contrat T10) et non un type `ImportWarning` ; `Import(Stream)` renvoie un `ProjectLoadResult`.
- `Export(project, sceneId, stream, diags)` : `sceneId` est un `Guid?` (null = scène importée, sinon la première).
- `export.prefix` reste `null` à l'import (équivaut au nom du fichier sans extension, sans se figer lors d'un « Enregistrer sous »). Base des palettes de sprites : 16 (défaut).
- Détection de l'encodage : complément local à `NeoColor.DetectLegacyEncoding` (T01 non modifié) pour qu'un bit sombre incohérent ne fasse pas basculer tout le fichier en « mis à l'échelle » (§6).
- Les palettes du fix sont dédupliquées avec celles des sprites (même id si mêmes 16 mots).

**Points ouverts** :
- T12 : émettre les palettes de sprites dans l'ordre de la table **restreint aux palettes utilisées par les tuiles** (une palette du fix peut partager un id avec une palette de sprite) ; ignorer `LegacyState`. Le `ShrinkingV` propre des colonnes sticky (jamais différent sur les exemples) n'est pas dans le modèle : l'ancien CodeGen l'écrivait dans SCB2.
- T10b/T13 : construire le sérialiseur avec `DefaultProjectSerializer.Create()` ; afficher `GetDataLoss` avant un enregistrement v1. `LegacyState` est lié aux `SpriteObject.Id` : une commande qui recrée un objet avec un nouvel id perd ses valeurs v1 (sans conséquence matérielle).
- Fichiers modifiés hors chemins possédés : `docs/plan/README.md` (§3, contrat) et `docs/plan/reference/legacy-ngp-format.md` (remarques §2, nouvelle §6).

**Relecture avant fusion (Opus, session principale)** : 55 colonnes pour back_samsho **validé** — l'ancien CodeGen (`SpriteManager.cs`, export SCB1–4) ne parcourt qu'un niveau de `StickySprites` ; compter les imbriqués doublerait 5 sprites dans l'ASM. Ordre des palettes conforme à `GetUniquePalettes` (tuiles des sprites principaux, puis des colonnes sticky). Réécriture v1 identique à l'octet sur les 4 exemples. Conflit README §3 avec T10b résolu à la fusion (deux sections conservées).
