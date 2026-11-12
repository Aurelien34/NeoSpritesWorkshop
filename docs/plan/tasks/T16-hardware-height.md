# T16 — Hauteur matérielle distincte du nombre de tuiles (zoom V)

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T16-hardware-height) |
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

- [ ] Aller-retour d'une capture synthétique avec zoom V < 255 et tuiles au-delà de la taille : extraction → import → `VramBuilder` → rendu **identique au pixel près** à l'original (étendre le test aller-retour de T11).
- [ ] Un fichier v2 sans `size` se relit et se réécrit à l'identique ; un fichier avec `size` aussi.
- [ ] Sortie ASM des 4 exemples legacy inchangée (`RequiresLegacyData`).
- [ ] Contrats mis à jour dans README §3 et `project-format-v2.md`.

## Notes de passation

_(à remplir par l'agent)_
