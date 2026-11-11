# T25 — Éditeur de fix layer

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T10, T21a (T04 pour les vraies tuiles ; démarrage possible avec un `FixTileSet` bouchonné) |
| Débloque | T29 |
| Parallélisable avec | T04, T06, T07, T08, T11, T26 |
| Taille | L |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Views/FixLayer/**`, `src/NeoSpritesWorkshop.App/ViewModels/FixLayer/**`, `tests/NeoSpritesWorkshop.App.Tests/FixLayer/**` |

## Objectif

Remplacer la fenêtre « Fix layer editor » (`Assets/FixLayerEditor.png`) par un éditeur de tuiles moderne. C'est le parcours P5 de `ux-spec.md`.

## Spécification

1. **Onglet document** « Fix layer » (et non une fenêtre modale).
2. **Sélecteur de tuiles** :
   - grille de la S-ROM ou de la SFIX (bascule de source), zoomable, rendue avec la palette courante (et non avec un vert et un gris arbitraires comme l'ancien outil) ;
   - recherche ou saut par numéro de tuile en hexadécimal ; sélection d'une tuile ou d'un bloc rectangulaire de tuiles (motif).
3. **Grille 40×32** sur `PixelCanvas` : lignes et colonnes hors écran indiquées ; survol avec coordonnées et tuile/palette de la cellule ; affichage facultatif des sprites de la scène en dessous, pour se repérer.
4. **Outils** :
   - crayon (tuile ou motif + palette), rectangle, remplissage par zone ;
   - pipette (Alt+clic) ;
   - gomme (tuile de remplissage) ;
   - « remplir la ligne » ;
   - texte : saisie, table de correspondance caractère → tuile configurable et enregistrée dans le projet (préréglage ASCII avec décalage, comme le champ « H offset » de l'ancien outil), option « Auto jump right ».
5. **Tuile de remplissage** configurable (utilisée par l'export ASM pour détecter les lignes vides).
6. **Palettes du fix** (0–15) : sélection de la palette active, édition déléguée à T26 (ouverture dans le panneau Palettes).
7. Toutes les modifications passent par des commandes undo/redo (une commande par trait de crayon).

## Critères d'acceptation

- [ ] Ouvrir `tests/data/legacy/back_eyecatcher_mslug.ngp` : le fix layer s'affiche correctement avec ses palettes.
- [ ] Écrire du texte, remplir une zone et dessiner au crayon, puis annuler et rétablir ; l'export ASM (T12) reflète les modifications.
- [ ] Tests des view models (outils, motif, texte).

## Notes de passation

_(à remplir par l'agent)_
