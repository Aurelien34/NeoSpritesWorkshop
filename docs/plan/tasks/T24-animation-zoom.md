# T24 — Lecture de l'auto-animation et édition du zoom

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T23, T16 |
| Débloque | — |
| Parallélisable avec | T15, T22, T27 |
| Taille | M |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Controls/AnimationBar/**`, `src/NeoSpritesWorkshop.App/Views/Scene/Zoom*`, `tests/NeoSpritesWorkshop.App.Tests/Animation/**` |

## Objectif

Exploiter les deux capacités absentes de l'ancien outil : voir les décors **animés** et régler les **zooms** avec un retour visuel immédiat.

## Spécification

1. **Barre d'animation** réutilisable (scène et capture) :
   - lecture/pause (P), image précédente et suivante, compteur d'auto-animation affiché (0–7) ;
   - vitesse = celle de la scène (`autoAnimation.speed`, modifiable) ou de la capture ;
   - cadence de 60 Hz (approximation de la NeoGeo, environ 59,19 Hz : documenter le choix) ;
   - rendu via `RenderOptions.AutoAnimFrameOverride`.
2. **Mise en évidence** des tuiles animées (surimpression facultative) et sélecteur du type d'animation par tuile dans l'inspecteur.
3. **Zoom** :
   - curseurs zoom V (0–255) et zoom H par colonne (0–15) dans l'inspecteur, avec aperçu en direct pendant le glisser (fusionné en une seule commande d'annulation) ;
   - action « Appliquer le même zoom H à toutes les colonnes » ;
   - affichage de la taille effective en pixels ;
   - affichage et édition de la **hauteur matérielle** de l'objet (`SpriteObject.Size`, D11, T16), distincte du nombre de tuiles des colonnes.
4. Option d'export : figer l'animation à une frame donnée, en remplaçant les tuiles animées par la tuile de cette frame et en retirant le bit d'animation.

## Critères d'acceptation

- [ ] `tests/data/legacy/back_shmup.ngp` (tuiles en animation 3 bits) s'anime dans l'éditeur.
- [ ] Le glisser d'un curseur de zoom est fluide et crée une seule entrée d'annulation.
- [ ] Tests des view models et de la conversion « figer l'animation ».

## Notes de passation

_(à remplir par l'agent)_
