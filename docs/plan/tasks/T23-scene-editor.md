# T23 — Éditeur de scène (cible)

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T06, T10, T12 (`VramBuilder`), T21b |
| Débloque | T24, T29 |
| Parallélisable avec | T09, T13, T14 |
| Taille | L |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Views/Scene/**`, `src/NeoSpritesWorkshop.App/ViewModels/Scene/**`, `tests/NeoSpritesWorkshop.App.Tests/Scene/**` |

## Objectif

Composer des scènes par manipulation directe, avec un rendu fidèle et le respect des budgets matériels. C'est le parcours P4 de `ux-spec.md`.

## Spécification

1. **Explorateur > Scènes** : créer, renommer, dupliquer, supprimer des scènes, ouvrir une scène dans un onglet.
2. **Onglet de scène** :
   - rendu : `VramBuilder` (T12) puis `LspcRenderer` (T06), mis à jour de façon incrémentale ; pendant un glisser, au minimum 30 images/s sur une scène de 380 sprites ;
   - sélection au clic, au rectangle, avec Ctrl/Maj ; déplacement à la souris (magnétisme 8 ou 16 px activable) et aux flèches (1 px, ou 8 px avec Maj) ;
   - ordre d'affichage par glisser dans la liste ou par raccourcis ; renommer (F2), dupliquer, supprimer, masquer, verrouiller ;
   - réception du glisser-déposer depuis la vue Captures (T22) : les objets sont ajoutés à la position de dépôt ou à leur position d'origine (option) ;
   - le fix layer du projet s'affiche par-dessus (couche activable) ; double-clic sur le fix pour ouvrir l'éditeur T25.
3. **Liste des objets** (explorateur ou panneau) : vignettes nettes (`PixelImage`), nom, position, dimensions, colonnes, palette(s), avec synchronisation de la sélection.
4. **Inspecteur** : nom, X, Y, zoom V, zoom H par colonne, retournements et palette par tuile (sous-vue « Tuiles » : grille colonnes × tuiles), type d'animation ; modification multiple quand plusieurs objets sont sélectionnés.
5. **Budgets** dans la barre d'état : sprites matériels /380, palettes de sprites /240. Avertissement visuel en cas de dépassement, et diagnostics de `ProjectValidator` dans le panneau Journal.
6. Toute modification passe par les commandes undo/redo de T10.

## Critères d'acceptation

- [ ] Ouvrir `tests/data/legacy/back_samsho.ngp` (import v1) : rendu correct avec les zooms ; déplacer, réordonner et supprimer des objets, puis annuler et rétablir chaque opération.
- [ ] Tests headless des view models (sélection multiple, commandes, budgets).
- [ ] Objectif de fluidité atteint.

## Notes de passation

_(à remplir par l'agent)_

> **Prérequis relevé le 2026-11-11** : corriger d'abord `VramBuilder` (sprite 0 à garer hors écran, `SCB4 = $BE00`), voir la fiche T12.
