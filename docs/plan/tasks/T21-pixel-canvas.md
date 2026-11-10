# T21 — Contrôle PixelCanvas (zoom, pan, sélection)

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T01, T20 |
| Débloque | T22, T23, T25, T26 |
| Parallélisable avec | T03, T05, T10 |
| Taille | M |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Controls/PixelCanvas/**`, `src/NeoSpritesWorkshop.App/Controls/PixelImage/**`, `tests/NeoSpritesWorkshop.App.Tests/Controls/**` |

## Objectif

Fournir le contrôle réutilisable au cœur de toutes les vues graphiques : afficher un `PixelBuffer` en pixel-art net, zoomer, se déplacer, superposer des repères et gérer la sélection et le glisser.

## Contexte à lire

`reference/ux-spec.md` §1, §3 (P3, P4, P5), §4.

## Spécification

1. `PixelCanvas` (contrôle Avalonia personnalisé, rendu dans `Render(DrawingContext)`) :
   - source : un `PixelBuffer` copié dans un `WriteableBitmap`, avec mise à jour partielle ou complète via une méthode `Invalidate(rect?)` ; aucune copie si rien n'a changé ;
   - **interpolation au plus proche voisin** (`RenderOptions.BitmapInterpolationMode = None`) ;
   - zoom entier de 1× à 16× (molette centrée sur le curseur, raccourcis, « ajuster ») ; déplacement de la vue au clic milieu, avec Espace + glisser et au pavé tactile ;
   - **couches de surimpression** pluggables (`ICanvasOverlay`) : grilles de 8 et 16 px, cadre de l'écran visible 320×224 avec hors-écran grisé, rectangles de sélection et de survol, poignées, repères de magnétisme ;
   - conversions écran ↔ pixels exposées ; événements `PixelHover(x, y)`, `PixelClick(x, y, modifiers)`, `RectSelect(rect, modifiers)`, `DragStarted/DragDelta/DragCompleted` en coordonnées pixel, avec magnétisme optionnel ;
   - glisser-déposer entrant et sortant (format de données interne pour les objets).
2. `PixelImage` : contrôle léger pour les vignettes (listes, sélecteurs de tuiles), avec mise à l'échelle entière et sans lissage. Il corrige le problème d'étoile floue de l'ancien outil (`Assets/Project.png`).
3. Performances : 60 images/s lors du déplacement de la vue avec un plan de 512×512 zoomé à 4× ; aucune allocation par image en régime établi.

## Critères d'acceptation

- [ ] Démo dans une page de test interne (masquée en Release) qui affiche un `PixelBuffer` synthétique avec toutes les surimpressions.
- [ ] Tests headless des conversions de coordonnées, du zoom centré sur le curseur et du magnétisme.
- [ ] Vérification visuelle : aucun flou, à tous les niveaux de zoom.

## Notes de passation

_(à remplir par l'agent)_
