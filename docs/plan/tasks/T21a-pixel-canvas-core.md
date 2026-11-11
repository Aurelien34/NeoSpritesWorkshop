# T21a — PixelCanvas : affichage, zoom, déplacement, PixelImage

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T21a-pixel-canvas-core) |
| Dépend de | T01, T20 |
| Débloque | T21b, T25, T26 |
| Parallélisable avec | T08, T11, T13, T14 |
| Taille | S–M (≈ 120–150k tokens agent) |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Controls/PixelCanvas/**`, `src/NeoSpritesWorkshop.App/Controls/PixelImage/**`, `tests/NeoSpritesWorkshop.App.Tests/Controls/**` |

> Première moitié de l'ancienne fiche T21, découpée le 2026-11-11 pour ménager le quota. La seconde moitié est [T21b](T21b-pixel-canvas-interaction.md). T21a doit livrer un contrôle utilisable seul (T25 et T26 peuvent démarrer dessus) et laisser des points d'extension propres pour T21b.

## Objectif

Fournir le socle du contrôle réutilisable au cœur de toutes les vues graphiques : afficher un `PixelBuffer` en pixel-art net, zoomer, se déplacer, convertir les coordonnées et signaler le survol, le clic et un glisser élémentaire en coordonnées pixel. Fournir aussi `PixelImage` pour les vignettes.

## Contexte à lire

`reference/ux-spec.md` §1, §3 (P3, P4, P5), §4. Notes de passation de T20 (guide des points d'extension, raccourcis propres à une vue).

## Spécification

1. `PixelCanvas` (contrôle Avalonia personnalisé, rendu dans `Render(DrawingContext)`) :
   - source : un `PixelBuffer` copié dans un `WriteableBitmap`, avec mise à jour partielle ou complète via une méthode `Invalidate(rect?)` ; aucune copie si rien n'a changé ;
   - **interpolation au plus proche voisin** (`RenderOptions.BitmapInterpolationMode = None`), sans flou à aucun niveau de zoom, y compris avec une mise à l'échelle d'affichage Windows (125 %, 150 %) : aligner sur les pixels physiques ;
   - zoom entier de 1× à 16× (molette centrée sur le curseur, raccourcis Ctrl+=/−/0, « ajuster ») ; déplacement de la vue au clic milieu, avec Espace + glisser et au pavé tactile ; propriétés `Zoom` et `Offset` liables ;
   - conversions écran ↔ pixels exposées (`ScreenToPixel`, `PixelToScreen`) ;
   - événements en coordonnées pixel : `PixelHover(x, y)`, `PixelClick(x, y, modifiers)` et un glisser élémentaire `PixelPressed` / `PixelDragged` / `PixelReleased` (bouton gauche, sans magnétisme : suffisant pour le crayon de T25) ;
   - **point d'extension des surimpressions** : interface `ICanvasOverlay` (rendu dans le repère pixel ou écran, invalidation) et collection `Overlays`. T21a ne fournit que **la grille 8/16 px** et **le cadre de l'écran visible 320×224 avec hors-écran grisé** ; les autres surimpressions relèvent de T21b.
2. `PixelImage` : contrôle léger pour les vignettes (listes, sélecteurs de tuiles), avec mise à l'échelle entière et sans lissage. Il corrige le problème d'étoile floue de l'ancien outil (`Assets/Project.png`).
3. Performances : 60 images/s lors du déplacement de la vue avec un plan de 512×512 zoomé à 4× ; aucune allocation par image en régime établi.
4. Démo minimale dans une page de test interne (masquée en Release), que T21b complétera.

## Critères d'acceptation

- [ ] Tests headless : conversions de coordonnées (décalages et bords compris), zoom centré sur le curseur (le pixel sous le curseur y reste), bornes du zoom, événements de survol, de clic et de glisser élémentaire.
- [ ] Démo : `PixelBuffer` synthétique (damier, dégradé 512×512) avec la grille et le cadre 320×224.
- [ ] Vérification visuelle avec l'utilisateur : aucun flou, à tous les niveaux de zoom (captures jointes aux notes).
- [ ] L'API (`ICanvasOverlay`, événements) est décrite dans les notes de passation, pour T21b, T25 et T26.

## Notes de passation

_(à remplir par l'agent)_
