# T21a — PixelCanvas : affichage, zoom, déplacement, PixelImage

| Champ | Valeur |
|---|---|
| Statut | terminé |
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

- [x] Tests headless : conversions de coordonnées (décalages et bords compris), zoom centré sur le curseur (le pixel sous le curseur y reste), bornes du zoom, événements de survol, de clic et de glisser élémentaire.
- [x] Démo : `PixelBuffer` synthétique (damier, dégradé 512×512) avec la grille et le cadre 320×224.
- [x] Vérification visuelle avec l'utilisateur : aucun flou, à tous les niveaux de zoom (captures jointes aux notes). → **Validée par l'utilisateur le 2026-11-12** sur l'app réelle ; captures headless (Skia) jointes dans [`T21a-screenshots/`](T21a-screenshots/), absence de flou vérifiée pixel par pixel par les tests (100/125/150 %), mais pas de contrôle à l'œil sur un vrai écran.
- [x] L'API (`ICanvasOverlay`, événements) est décrite dans les notes de passation, pour T21b, T25 et T26.

## Notes de passation

**Fait** (branche `task/T21a-pixel-canvas-core`) : toute la spécification.
- `dotnet build src/NeoSpritesWorkshop.sln -c Release` : 0 avertissement. `dotnet test src/NeoSpritesWorkshop.sln` : 781 tests verts (App 102 dont 45 nouveaux dans `tests/NeoSpritesWorkshop.App.Tests/Controls/`, Core 659, Cli 18, Mame 2) ; tests App verts aussi en `-c Release`. `dotnet format --verify-no-changes` propre sur les fichiers touchés.
- Fichiers : `src/NeoSpritesWorkshop.App/Controls/PixelCanvas/` (`PixelCanvas`, `PixelBufferBitmap`, `ICanvasOverlay` + `CanvasOverlay` + `CanvasRenderContext`, `GridOverlay`, `ScreenFrameOverlay`, `PixelPointerEventArgs`, `Demo/`), `Controls/PixelImage/PixelImage.cs`. Namespace unique **`NeoSpritesWorkshop.App.Controls`** (le dossier `PixelCanvas/` donnerait sinon un namespace homonyme de la classe) ; démo : `NeoSpritesWorkshop.App.Controls.Demo`.

**API pour T21b, T25, T26** (résumé aussi dans README §3)
- `PixelCanvas : Control` — propriétés stylées : `Source` (`PixelBuffer?`), `Zoom` (int 1–16, contraint, **TwoWay** par défaut), `Offset` (`Vector`, position logique du coin du pixel 0,0 dans le contrôle, **TwoWay**), `Background` ; directe : `IsPanning`. `Overlays` (`AvaloniaList<ICanvasOverlay>`), `RenderScaling`, `DevicePixelsPerPixel`, `Scale` (unités logiques par pixel), `Bitmap` (diagnostic).
  - Méthodes : `Invalidate(PixelRect? rect = null)` (à appeler après modification des pixels de `Source` ; seuls les rectangles indiqués, fusionnés en un rectangle englobant, sont recopiés au prochain rendu ; rien n'est copié si rien n'a changé), `ScreenToPixel(Point) → Point` (fractionnaire), `PixelToScreen(Point) → Point`, `GetPixelAt(Point) → PixelPoint` (plancher, peut être hors image), `IsInImage(x, y)`, `ZoomAt(zoom, ancre)`, `ZoomIn/ZoomOut/ResetZoom(Point? ancre)` (ancre par défaut : pointeur s'il est sur le contrôle, sinon centre), `ZoomToFit()`, `CenterImage()`, `PanBy(Vector)`, `GetRenderContext()`, `static GetDevicePixelsPerPixel(zoom, scaling)`.
  - Événements CLR, arguments `readonly record struct PixelPointerEventArgs(int X, int Y, bool IsInImage, KeyModifiers Modifiers)` (sans allocation) : `PixelHover` (une fois par changement de pixel, pas pendant un déplacement de vue), `PixelHoverEnded` (`EventHandler`, sortie du pointeur), `PixelPressed` (gauche, pointeur capturé), `PixelDragged` (un par changement de pixel, coordonnées hors image possibles), `PixelReleased` (aussi sur perte de capture, alors avec le dernier pixel et sans modificateur), `PixelClick` (après `PixelReleased`, si le pointeur n'a pas bougé de plus de `ClickTolerance` = 4 unités).
  - Entrées gérées par le contrôle (focusable, prend le focus au clic) : molette = zoom centré sur le curseur (Ctrl/Cmd + molette aussi, deltas fractionnaires cumulés) ; défilement du pavé tactile (delta horizontal ou fractionnaire) et Maj + molette = déplacement ; pincement (`PointerTouchPadGestureMagnify`) = zoom ; clic milieu ou Espace + gauche = déplacement (curseur `SizeAll`) ; Ctrl/Cmd + `=`/`+`/pavé `+` (zoom avant), `-`/pavé `-` (arrière), `0` (1×), `9` (ajuster) ; **G** bascule la visibilité de tous les `GridOverlay` de `Overlays`. Les raccourcis ne sont actifs que si le canvas a le focus (consigne de T20).
  - Vue initiale : au premier dimensionnement avec une source, `ZoomToFit()` est appliqué une seule fois, sauf si `Zoom`/`Offset` ont déjà été fixés (liaison avec l'état mémorisé du document) ; un `Zoom` changé de l'extérieur garde le centre de la vue.
- **Netteté (pas de flou)** : un pixel d'image couvre toujours un nombre **entier** de pixels physiques, `n = max(1, round(Zoom × RenderScaling))`, et l'origine est arrondie au pixel physique ; dessin en `BitmapInterpolationMode.None` + `EdgeMode.Aliased`, limité aux pixels visibles. Conséquence à 125 %/150 % : le facteur réel n'est pas exactement `Zoom` (125 % : 1×→1 px, 2×→3 px, 3×→4 px ; 150 % : 1×→2 px, 2×→3 px) ; `DevicePixelsPerPixel` l'indique. L'alignement du contrôle lui-même repose sur l'arrondi de mise en page d'Avalonia (`UseLayoutRounding`, actif par défaut).
- `ICanvasOverlay` : `Space` (`Pixel` : le canvas applique la transformation zoom + décalage, un rectangle 1×1 couvre un pixel ; `Screen` : coordonnées du contrôle), `IsVisible`, `Render(DrawingContext, in CanvasRenderContext)`, événement `Invalidated` (le canvas s'y abonne et se redessine). Classe de base `CanvasOverlay` (`IsVisible`, `Invalidate()`, `SetAndInvalidate`). Dessinées dans l'ordre de la collection, après l'image. `CanvasRenderContext` (struct) : `ViewportSize`, `ImageWidth/Height`, `Zoom`, `RenderScaling`, `DevicePixelsPerPixel`, `Scale`, `OffsetDeviceX/Y`, `Offset`, `DevicePixel` (épaisseur d'un trait d'un pixel physique), `PixelToScreenX/Y`, `PixelToScreen`, `PixelRectToScreen`, `ScreenToPixelX/Y`, `GetVisiblePixelRange` (à parcourir au lieu de l'image entière). Règle : pas d'allocation dans `Render` (pinceaux en cache).
- Surimpressions fournies : `GridOverlay` (`CellSize` = 8, `MajorCellSize` = 16, 0 = aucune ; traits d'un pixel physique sur les frontières de cellules, masqués sous 4 unités d'espacement ; `MinorBrush`/`MajorBrush`) et `ScreenFrameOverlay` (`ScreenRect` = `NeoGeoScreen` 320×224, `OffscreenBrush` semi-transparent sur le reste de l'image, `FrameBrush` tracé juste **à l'extérieur** du rectangle pour ne masquer aucun pixel visible ; null = pas de cadre).
- `PixelImage : Control` (vignettes) : `Source`, `Scale` (1–16 = zoom fixe, le contrôle demande cette taille ; **0** = plus grand zoom entier qui tient dans la place donnée, au moins 1×, centré), `Invalidate(rect?)`, `GetDevicePixelsPerPixel(Size)`. Même règle d'alignement que le canvas, découpe aux bornes.
- `PixelBufferBitmap` (public, réutilisable) : miroir `PixelBuffer` → `WriteableBitmap` (`Bgra8888`, alpha non prémultiplié comme `PixelBuffer`), `Invalidate(rect?)`, `Flush()`, `CopyCount`/`LastCopiedPixelCount`. Copie par ligne via un tampon `int[]` réutilisé (pas de code `unsafe`, que le projet n'autorise pas).

**Performances** : aucun LINQ ni allocation dans `Render`, les surimpressions et les gestionnaires de pointeur (arguments en struct). Test `PixelCanvasPerformanceTests` : plan 512×512 à 4× avec grille et cadre, 60 images avec déplacement de vue : ≈ 150 o par image (la notification de changement d'`Offset` du système de propriétés d'Avalonia), ≈ 2,6 ms par image en Skia CPU 1200×800, rastérisation comprise. Les 60 images/s n'ont pas été mesurées sur un vrai écran.

**Démo** (Debug uniquement) : menu *Affichage > Démo PixelCanvas (débogage)* → document `debug:pixel-canvas` : plan 512×512 (dégradé, damier de 8 px, diagonale et points d'un pixel, bord noir de l'écran visible, bloc transparent, étoiles ×1 et ×4), grille 8/16 (G), cadre 320×224, choix 8/16, boutons Ajuster/1×, carré animé (« Animate ») qui exerce l'invalidation partielle via `RequestAnimationFrame`, vignettes `PixelImage` ×1 à ×4 et « ajuster », barre d'état (pixel survolé et sa couleur, derniers événements). T21b peut y ajouter ses surimpressions.

**Changements hors chemins possédés (minimaux)**
- `Views/MainWindow.axaml` (1 ligne) + `ViewModels/MainWindowViewModel.cs` : `IsDebugBuild` (statique, `#if DEBUG`) et commande `ShowPixelCanvasDemo` (sans effet en Release, entrée de menu masquée) ; clé `Command_ShowPixelCanvasDemo` dans `Strings.resx` et `Strings.fr.resx`.
- `tests/NeoSpritesWorkshop.App.Tests/SmokeTests.cs` (`TestAppBuilder`) : **rendu Skia headless** (`UseSkia()`, `UseHeadlessDrawing = false`, `WithInterFont()`) au lieu du dessin factice, pour vérifier les images rendues pixel par pixel (netteté à 100/125/150 %, invalidation partielle, surimpressions). Les 57 tests existants restent verts, durée inchangée (≈ 4–5 s). Aucun nouveau package : `Avalonia.Skia` arrive déjà par `Avalonia.Desktop` ; `SetRenderScaling` d'Avalonia.Headless simule 125/150 %.

**Captures** : [`T21a-screenshots/`](T21a-screenshots/) (rendu Skia headless de la page de démo, ≈ 140 Kio) : `demo-zoom1-scale100.png`, `demo-zoom4-scale100.png`, `demo-zoom2-scale125.png`, `demo-zoom3-scale150.png`. Régénération : `NSW_SCREENSHOTS_DIR=<dossier> dotnet test --filter WriteDemoScreenshots` (sans la variable, le test ne fait rien).

**Points ouverts**
- **Vérification visuelle à faire par l'utilisateur** (case non cochée) : lancer l'app en Debug, *Affichage > Démo PixelCanvas*, vérifier l'absence de flou à chaque zoom, idéalement sur un écran à 125 % ou 150 %, ainsi que le déplacement au pavé tactile et la fluidité avec « Animate ».
- Heuristique molette/pavé tactile : un delta vertical entier sans modificateur = molette de souris (zoom), sinon défilement de pavé (déplacement). Sous macOS, une souris à défilement accéléré peut produire des deltas fractionnaires (donc un déplacement) ; Ctrl/Cmd + molette zoome toujours. À ajuster après essai réel.
- Pas de damier de transparence sous les pixels d'alpha 0 (le `Background` du canvas apparaît) ; une surimpression « dessous » ou une propriété pourra être ajoutée par T21b/T23 si besoin.
- Aucune borne au déplacement de la vue (l'image peut sortir entièrement de l'écran ; Ctrl+9 la recentre).
- Rien n'a été poussé ni fusionné.

### Revue (2026-11-12, Opus)

- Build Release sans avertissement, 782 tests verts. Code conforme à la fiche ; écarts acceptés (rendu Skia headless dans les tests de l'app, entrée de menu de démo masquée en Release, zoom arrondi aux pixels physiques).
- Corrigé : `PixelCanvas` ne s'abonnait jamais à nouveau ni ne se désabonnait des `Invalidated` de ses surimpressions au détachement ; une surimpression tenue par un view model gardait le canvas en vie. Abonnements désormais liés à l'arbre visuel (test `OverlaySubscriptionsFollowTheVisualTree`).
- Fusionnée à la demande de l'utilisateur ; la vérification visuelle sur un vrai écran reste à faire (case ci-dessus), à signaler en cas de flou.
