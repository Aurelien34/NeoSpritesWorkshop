# T26 — Éditeur de palettes

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T10, T21a |
| Débloque | — |
| Parallélisable avec | T25, T23 |
| Taille | M |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Views/Palettes/**`, `src/NeoSpritesWorkshop.App/ViewModels/Palettes/**`, `src/NeoSpritesWorkshop.App/Controls/NeoColorPicker/**`, `tests/NeoSpritesWorkshop.App.Tests/Palettes/**` |

## Objectif

Gérer les palettes du projet dans l'espace couleur **natif NeoGeo**. C'est le parcours P6 de `ux-spec.md`.

## Spécification

1. **Panneau « Palettes »** (panneau bas) :
   - section « Fix (0–15) » : les 16 palettes du fix, dans l'ordre matériel ;
   - section « Sprites » : la table de palettes du projet, avec le nombre d'utilisations (tuiles, objets) ;
   - clic sur une palette : mise en évidence des objets qui l'utilisent dans la scène.
2. **`NeoColorPicker`** :
   - curseurs R, G, B sur 5 bits (0–31) et case « sombre » ;
   - saisie hexadécimale `$xxxx` ;
   - aperçu RVB (conversion T01) ;
   - nuancier des couleurs déjà utilisées dans le projet ;
   - copier/coller d'une couleur ou d'une palette entière (texte `$xxxx,…` compatible avec l'ASM).
3. **Opérations** :
   - détection des **doublons** (palettes identiques) et fusion, avec remappage des tuiles ;
   - suppression des palettes inutilisées ;
   - import des palettes du fix depuis une capture (en lien avec T22) ;
   - import et export d'une palette au format texte ASM.
4. Undo/redo pour toutes les opérations.

## Critères d'acceptation

- [ ] Modifier une couleur met à jour la scène et le fix en direct ; l'ASM exporté contient le mot exact saisi.
- [ ] La fusion de doublons réduit le budget de palettes et ne change pas le rendu.
- [ ] Tests des view models et du sélecteur (aller-retour `$xxxx` ↔ curseurs).

## Notes de passation

_(à remplir par l'agent)_
