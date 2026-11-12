# T16 — Hauteur matérielle distincte du nombre de tuiles (zoom V)

| Champ | Valeur |
|---|---|
| Statut | à valider |
| Dépend de | T10, T11, T12 |
| Débloque | T22 (captures fidèles des sprites réduits), T24 (édition de la hauteur) |
| Parallélisable avec | T08, T21a, T27 |
| Taille | S–M |
| Fichiers possédés | `src/NeoGeo.Core/Project/**` (modèle, sérialiseur v2, validateur), `src/NeoGeo.Core/Export/**` (`SceneCompiler`, `VramBuilder`, `AsmExporter`), `src/NeoGeo.Core/Extraction/ProjectImporter.cs`, `src/NeoGeo.Core/Project/Legacy/LegacyProjectExporter.cs` (pertes v1), tests correspondants, `docs/plan/reference/project-format-v2.md` |

## Objectif

Appliquer la décision **D11** (README §2) : dans le format v2, la **hauteur matérielle** d'un objet (champ « taille » de SCB3, en tuiles) est distincte du **nombre de tuiles** de ses colonnes. Avec un zoom V < 255, le matériel lit des tuiles au-delà de la taille (ex. taille 8, zoom 127 → tuiles 0–15) ; aujourd'hui ces tuiles sont perdues à l'import d'une capture (NSX001, cf. fiche T11) et l'objet réexporté s'affiche différemment.

## Spécification

1. **Format v2** (`project-format-v2.md`) : membre facultatif `size` par objet (1–32). Absent = nombre de tuiles de la colonne 0 (comportement actuel) : les projets existants et les fichiers v2 déjà écrits ne changent pas, et `size` n'est écrit que s'il diffère de cette valeur. Les colonnes peuvent porter jusqu'à 32 tuiles. Mettre à jour les règles NSP005/NSP006 et ajouter les diagnostics utiles (ex. `size` > nombre de tuiles : tuiles manquantes lues comme vides, à documenter).
2. **Modèle** : `SpriteObject.Size` (`int?`, null = défaut ci-dessus), pris en compte par `Clone`, le sérialiseur et l'annulation existante (propriété simple).
3. **Export** : `SceneCompiler` / `VramBuilder` / `AsmExporter` écrivent la taille SCB3 = `Size ?? nombre de tuiles` et toutes les tuiles des colonnes dans SCB1. **Sortie ASM inchangée** pour tout projet sans `size` (D8 : vérifier sur les exemples legacy).
4. **Import d'une capture** (`ProjectImporter`) : importer toutes les tuiles lues par le matériel (`ObjectExtractor.GetUsedTileMask`, jusqu'au bit le plus haut) et renseigner `Size` quand il diffère. NSX001 n'a plus lieu d'être pour les tailles ≤ 32 (le retirer ou le limiter à ce qui reste non représentable).
5. **Export v1** : le v1 n'a pas de taille (le nombre de tuiles en tient lieu) ; un objet dont `Size` diffère du nombre de tuiles est exporté avec ses `Size` premières tuiles et signalé par `GetDataLoss`.
6. Hors périmètre : tailles 33–63 (répétition du graphisme réduit, NSX002), sauf si c'est trivial une fois le reste fait ; l'interface (T24 affichera et éditera la hauteur).

## Critères d'acceptation

- [x] Aller-retour d'une capture synthétique avec zoom V < 255 et tuiles au-delà de la taille : extraction → import → `VramBuilder` → rendu **identique au pixel près** à l'original (étendre le test aller-retour de T11).
- [x] Un fichier v2 sans `size` se relit et se réécrit à l'identique ; un fichier avec `size` aussi.
- [x] Sortie ASM des 4 exemples legacy inchangée (`RequiresLegacyData`).
- [x] Contrats mis à jour dans README §3 et `project-format-v2.md`.

## Notes de passation

_Agent Opus 5.5, 2026-11-12, branche `task/T16-hardware-height`._

**Fait** :
- Modèle : `SpriteObject.Size` (`int?`, null = nombre de tuiles de la colonne 0) et `SpriteObject.EffectiveSize` (lecture seule : `Size ?? colonne 0`). Copié par `Clone`. Annulation : `SpriteObjectProperties` gagne une propriété **init** `Size` (pas un paramètre du constructeur positionnel, pour rester compatible au niveau source) ; `From(obj)` la lit et `ApplyTo` l'écrit, donc `SetObjectPropertiesCommand(obj, From(obj) with { Size = 12 })` fonctionne et les autres modifications la conservent.
- Format v2 : membre `size` écrit juste après `shrinkV`, **seulement s'il diffère** du nombre de tuiles de la colonne 0 (fichiers existants inchangés ; `tests/data/v2/example.ngp` inchangé). Lu tel quel (une valeur hors plage n'est pas une erreur de structure mais NSP016).
- Validateur : NSP016 (erreur, `size` hors 1–32) ; NSP017 (avertissement, seulement si `size` est présent : le matériel, d'après `ObjectExtractor.GetUsedTileMask(size, shrinkV)`, lit des tuiles au-delà de celles de la colonne ; elles ne sont pas exportées). Textes de NSP005/NSP006 précisés. Pas de NSP017 pour les objets sans `size` (aucun nouvel avertissement sur les projets existants, même si un zoom V < 255 y lit aussi des tuiles absentes).
- Export : `SceneCompiler` écrit SCB3 = `Size ?? nombre de tuiles de la colonne` (principale **et** sticky) et toutes les tuiles dans SCB1 ; `CompiledColumn.Size` (propriété init, par défaut `TileCount`). `VramBuilder` et `AsmExporter` n'avaient rien à changer (ils copient déjà tout SCB1). Sortie ASM inchangée sans `size` : baselines legacy (`LegacyBaselineTests`, 4 exemples) et `synthetic.s` verts.
- Import (`ProjectImporter`) : quand `HardwareObject.UsesTilesBeyondSize`, chaque colonne reçoit `max(TileCount, bit le plus haut de GetUsedTileMask + 1)` tuiles et `Size = TileCount`. **NSX001 n'est plus émis** (constante gardée, documentée comme obsolète) ; NSX002 (taille ≥ 33) inchangé.
- Export v1 : colonnes tronquées à leurs `Size` premières tuiles quand `Size` < nombre de tuiles ; `GetDataLoss` signale NSL214 (nouveau, `LegacyDiagnostics.HardwareHeight`) dès que `Size` diffère du nombre de tuiles d'une colonne (y compris `Size` plus grand : hauteur perdue).
- Tests : `Project/HardwareSizeTests.cs` (12 : sérialisation avec/sans `size`, aller-retour identique, exemple commité, clone + annulation, SCB3/SCB1, VRAM, ASM, NSP016/NSP017, export v1 + NSL214) ; `ProjectImporterTests` : aller-retour pixel à pixel étendu (taille 8 zoom 127 avec colonne sticky, taille 12 zoom 200, taille 20 zoom 150), nouveau test d'import, attentes mises à jour. 879 tests verts (Core 672, App 141, Mame 48, Cli 18), build Release sans avertissement.
- Docs : `project-format-v2.md` (schéma, défaut, règles, NSP016/NSP017), README §3 (contrats), et hors chemins possédés (changements minimaux) : `asm-output.md` (SCB3 = taille), `legacy-ngp-format.md` §6 (NSL214), `ngp-v2-migration-for-scripts.md` (scripts : `o.get("size", …)`).

**Changements d'API (ajouts seulement, compatibles au niveau source)** : `SpriteObject.Size`, `SpriteObject.EffectiveSize`, `SpriteObjectProperties.Size` (init), `CompiledColumn.Size` (init), `LegacyDiagnostics.HardwareHeight`. Aucune signature existante modifiée ; aucun fichier de l'app touché.

**Écart de comportement à connaître** : presque tout zoom V < 255 fait lire au matériel des tuiles au-delà de la taille (ex. taille 2, zoom 200 → tuile 2). Un import de capture produit donc désormais souvent des colonnes plus longues avec `size` (ex. test `Objects_get_position_zoom_columns_tiles_and_names` : 3 tuiles, `Size = 2`, une palette de plus pour la tuile 2). C'est l'effet voulu de D11 (rendu fidèle), mais T22/T24 doivent l'afficher clairement.

**Points ouverts** :
- Tuiles lues mais absentes d'une colonne : l'export n'écrit rien (contenu de la VRAM affiché ; `VramBuilder` : tuile 0 palette 0, qui n'est pas forcément transparente). La fiche parlait de tuiles « lues comme vides » : il n'existe pas de tuile vide garantie ; c'est documenté ainsi et signalé par NSP017. À trancher par T24 si l'éditeur doit compléter les colonnes.
- `PngExporter.RenderObject` (sans zoom) dessine toutes les tuiles des colonnes, pas seulement `Size` : gardé tel quel (image du graphisme complet), à revoir si l'on veut l'image du matériel à zoom 255.
- `HardwareObject.UsesTilesBeyondSize` (T11, hors chemins possédés) a encore un commentaire disant que le modèle ne peut pas garder ces tuiles : à corriger au passage.
- Tailles 33–63 toujours hors périmètre (NSX002).
- Les palettes utilisées seulement par des tuiles tronquées à l'export v1 restent comptées comme « utilisées » par NSL208 (sans conséquence : le v1 stocke les palettes dans les tuiles).
