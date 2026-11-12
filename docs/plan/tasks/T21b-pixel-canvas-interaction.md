# T21b — PixelCanvas : surimpressions, sélection, glisser, glisser-déposer

| Champ | Valeur |
|---|---|
| Statut | terminé |
| Dépend de | T21a |
| Débloque | T22, T23 |
| Parallélisable avec | T13, T14, T25, T26 |
| Taille | S–M (≈ 100–150k tokens agent) |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Controls/PixelCanvas/**` (ajouts ; ne pas casser l'API de T21a utilisée par T25 et T26), `tests/NeoSpritesWorkshop.App.Tests/Controls/**` |

> Seconde moitié de l'ancienne fiche T21, découpée le 2026-11-11. Lire d'abord les notes de passation de [T21a](T21a-pixel-canvas-core.md).

## Objectif

Compléter `PixelCanvas` avec ce dont ont besoin les éditeurs d'objets (Vue Captures T22, Éditeur de scène T23) : surimpressions de sélection, sélection rectangulaire, glisser avec magnétisme et glisser-déposer entre vues.

## Contexte à lire

`reference/ux-spec.md` §1, §3 (P3, P4), §4. Notes de passation de T20 et de T21a.

## Spécification

1. Surimpressions supplémentaires (sur `ICanvasOverlay` de T21a) : rectangles de sélection et de survol, poignées, repères de magnétisme.
2. Événements en coordonnées pixel : `RectSelect(rect, modifiers)` (glisser sur le vide ; Maj/Ctrl pour ajouter ou basculer) et `DragStarted` / `DragDelta` / `DragCompleted` pour déplacer des éléments, avec **magnétisme optionnel** (grille 8/16 px, bords d'autres rectangles fournis par la vue) et annulation par Échap.
3. **Glisser-déposer** entrant et sortant (format de données interne pour les objets, par exemple des identifiants ou des `SpriteObject` sérialisés), avec retour visuel sur la cible.
4. Démo complète : la page de test de T21a affiche toutes les surimpressions et permet de sélectionner, déplacer (avec magnétisme) et glisser-déposer des rectangles entre deux canvas.

## Critères d'acceptation

- [x] Tests headless : sélection rectangulaire (modificateurs), calcul du magnétisme (grille, bords, seuil), séquence de glisser avec annulation.
- [x] Glisser-déposer d'un élément entre deux `PixelCanvas` de la démo.
- [x] Aucune régression sur les tests de T21a ; aucune allocation par image en régime établi pendant un glisser.

## Notes de passation

**Fait** (branche `task/T21b-pixel-canvas-interaction`) : toute la spécification.
- `dotnet build src/NeoSpritesWorkshop.sln` (Debug et Release) : 0 avertissement. `dotnet test src/NeoSpritesWorkshop.sln` : 819 tests verts (App 140 dont 38 nouveaux, Core 659, Cli 18, Mame 2) ; les tests de T21a sont inchangés et verts. `dotnet format --verify-no-changes` propre sur les dossiers touchés.
- Fichiers ajoutés dans `Controls/PixelCanvas/` : `PixelCanvas.Interaction.cs` (`PixelCanvas` devient `partial`), `CanvasSnapping.cs`, `CanvasInteractionEventArgs.cs`, `InteractionOverlays.cs`, `Demo/DemoItemEditor.cs`. `PixelCanvas.cs` ne reçoit que des points d'accroche (appels dans les gestionnaires de pointeur et de clavier, rendu des surimpressions intégrées, abonnements). Tests : `Controls/CanvasSnapperTests.cs`, `Controls/PixelCanvasInteractionTests.cs`, deux tests ajoutés à `PixelCanvasDemoTests.cs`. Aucun fichier hors des chemins possédés.

**API ajoutée** (l'API de T21a est inchangée ; les événements élémentaires `PixelPressed`/`PixelDragged`/`PixelReleased`/`PixelClick` restent émis dans tous les cas)
- `PixelCanvas` :
  - `IsSelectionEnabled` (stylée, `false` par défaut : le crayon de T25 n'est pas concerné) active la sélection rectangulaire et le glisser d'éléments au bouton gauche ;
  - `ItemHitTest` (`Func<int, int, bool>?`, appelé une fois par appui) : vrai = un élément est sous le pixel → glisser d'éléments, sinon sélection rectangulaire ;
  - `Snapping` (stylée, `CanvasSnapSettings`, `None` par défaut) ; **Alt** maintenu désactive le magnétisme ;
  - `AllowItemDrop` (stylée) : cible de glisser-déposer (positionne `DragDrop.AllowDrop`) ;
  - surimpressions intégrées, dessinées après `Overlays` (pinceaux modifiables) : `Marquee` (`MarqueeOverlay`), `SnapGuides` (`SnapGuideOverlay`), `DropPreview` (`DropPreviewOverlay`) ;
  - `IsInteracting`, `CancelInteraction()` (appelée par **Échap** quand le canvas a le focus).
- Événements (seuil de démarrage = `ClickTolerance`, comme le clic ; un clic ne produit ni sélection rectangulaire ni glisser) :
  - `RectSelecting` (à chaque changement de pixel) et `RectSelect` (au relâchement, pas après Échap) : `PixelRectSelectEventArgs(Rect, Modifiers)` (struct) ; `Rect` couvre les pixels d'appui et courant **inclus**, non borné à l'image ; `Mode` = `CanvasSelectionMode` `Replace` / `Add` (Maj) / `Toggle` (Ctrl, Cmd sur macOS, prioritaire). `CanvasSelection.GetMode(modifiers)` sert aussi pour `PixelClick`.
  - `DragStarted` (`PixelDragStartedEventArgs`, classe, un par glisser) : `X`, `Y` (pixel d'appui), `Modifiers` ; la vue renseigne `MovingBounds` (englobant des éléments déplacés, pour le magnétisme), `SnapTargets` (`IReadOnlyList<PixelRect>`, lue pendant tout le glisser, à ne pas modifier entre-temps), `DragDropPayload` (null = pas de sortie du canvas), `AllowedEffects`, ou `Cancel = true`.
  - `DragDelta` (`PixelDragDeltaEventArgs`, struct) : `Dx`, `Dy` (aimantés, relatifs au début), `RawDx`, `RawDy`, `GuideX`, `GuideY`, `Modifiers` ; émis seulement quand le delta aimanté change.
  - `DragCompleted` (`PixelDragCompletedEventArgs(Dx, Dy, IsCanceled, IsDraggedOut)`) : relâchement → delta final (la vue crée **une** commande d'annulation) ; Échap, perte de capture ou sortie vers une autre vue → `IsCanceled` (delta 0), la vue restaure l'aperçu.
  - Glisser-déposer : `ItemDragOver` et `ItemDrop` (cible), `ItemDragDropCompleted` (source, `PixelDragDropCompletedEventArgs(Data, Effect)` : sur `Move`, la source supprime ses éléments).
- Magnétisme (`CanvasSnapper.Snap(moving, dx, dy, settings, targets)`, pur, sans allocation) : par axe, un bord (gauche/droite, haut/bas) de l'englobant à `Threshold` px **inclus** d'un bord d'une cible est attiré (le plus proche ; à égalité la première cible) et fournit le repère ; sinon le coin haut-gauche est arrondi à la grille `GridSize` (8/16, moitié vers le haut, négatifs compris : `RoundToGrid`) ; les bords priment sur la grille. `CanvasSnapSettings(GridSize = 0, SnapToEdges = true, Threshold = 4)`, record immuable.
- Glisser-déposer : quand le pointeur sort du canvas pendant un glisser d'éléments avec `DragDropPayload`, le glisser interne est annulé (`IsDraggedOut`) puis `DragDrop.DoDragDropAsync` est lancé avec l'événement d'appui mémorisé (Avalonia 12 l'exige). Donnée : `PixelCanvasDragData` (`Payload`, `Bounds` source, `GrabX/GrabY` = point saisi relatif à `Bounds`, `Source`) au format **en processus** `PixelCanvasDragData.Format` (`DataFormat.CreateInProcessFormat` : rien n'est sérialisé, la charge utile est un objet .NET quelconque, identifiants ou clones de `SpriteObject`). Côté cible, `PixelItemDragEventArgs` (instance réutilisée) : `Data`, `X`, `Y`, `Modifiers`, `AllowedEffects`, `Effect` modifiable (défaut : aucun sur le canvas source lui-même, copie avec Ctrl/Cmd, déplacement sinon) et `DropBounds` modifiable (défaut : point saisi sous le pointeur, coin aligné sur la grille de `Snapping` de la cible, sauf Alt). Au dépôt, `ItemDragOver` est d'abord rappelé (mêmes ajustements), puis `ItemDrop` si l'effet n'est pas nul. Retour visuel : `DropPreview` (bord du canvas vert si accepté, gris sinon, rectangle d'arrivée).
- Surimpressions publiques (espace écran, traits alignés sur les pixels physiques, aucune allocation dans `Render`) : `SelectionOverlay` (gérée par la vue, à ajouter à `Overlays` : `Selected` (`List<PixelRect>`, puis `Invalidate()`) ou `SetSelection`, `Hovered`, `SetMoveOffset(dx, dy)` pour l'aperçu du glisser sans toucher à la liste, `ShowHandles`, `HandleSize`, pinceaux ; contour tracé **à l'extérieur** des pixels avec un halo sombre, remplissage léger, poignées aux coins), `MarqueeOverlay`, `SnapGuideOverlay` (`SetGuides`), `DropPreviewOverlay` (`Set`) ; aides `CanvasOverlayDrawing` (`LineThickness`, `StrokeOutside`, `StrokeInside`, `TryGetVisibleScreenRect`).

**Démo** (Affichage > Démo PixelCanvas, Debug) : la page a maintenant deux canvas, le plan 512×512 (4 rectangles colorés) et une « scène » 320×224 vide avec sa grille. Survol, clic (Maj/Ctrl), sélection rectangulaire, déplacement avec magnétisme (liste : aucun / bords / 8 px + bords / 16 px + bords ; Alt, Échap), glisser vers l'autre canvas (déplacement, Ctrl = copie) dans les deux sens. `DemoItemEditor` montre ce que T22/T23 auront à faire avec ces événements.

**Performances** : test `SteadyItemDragDoesNotAllocatePerFrame` (plan 512×512 à 4×, grille, sélection, magnétisme sur bords) : moins de 4 Kio sur 60 images de plus qu'un glisser élémentaire de T21a provoquant les mêmes redessins. La base elle-même alloue ≈ 1,3 Kio par image (système d'entrée et enregistrement de composition d'Avalonia à chaque redessin, pas le code du canvas).

**Pour T22/T23**
- Activer `IsSelectionEnabled`, fournir `ItemHitTest` (élément le plus haut), ajouter une `SelectionOverlay` et la synchroniser avec la sélection du document ; survol : `PixelHover` + son propre test → `Hovered` (P3 : surligner objet et sprite matériel ; une seconde `SelectionOverlay` sans poignées peut servir au sprite matériel).
- Clic : `PixelClick` + `CanvasSelection.GetMode`. Dans `DragStarted`, si l'élément appuyé n'est pas sélectionné, le sélectionner d'abord (voir `DemoItemEditor`), puis renseigner `MovingBounds`, `SnapTargets` (les autres objets, l'écran 320×224) et, pour T22 → T23, `DragDropPayload`.
- La vue Captures (T22) peut laisser `AllowItemDrop` à faux ; l'éditeur de scène (T23) le met à vrai et crée les objets dans `ItemDrop` (P3.5). La liste de la scène (hors canvas) peut aussi accepter `PixelCanvasDragData.Format`.
- Déplacement aux flèches (P4, Maj = 8 px) : non géré par le canvas (raccourcis propres à la vue, consigne de T20).

**Limites et points ouverts**
- Les poignées sont seulement dessinées : aucun redimensionnement ni test de poignée (non demandé ; à ajouter si une vue en a besoin).
- La sortie du canvas déclenche le glisser-déposer dès que le pointeur franchit son bord ; revenir sur le canvas source pendant le glisser-déposer donne un effet nul par défaut (le déplacement interne a déjà été annulé).
- `DragDrop.DoDragDropAsync` n'existe pas en headless : les tests remplacent le démarrage (`DragDropStarter`, interne) et simulent la cible avec `Window.DragDrop`. Le glisser-déposer réel (OLE sous Windows, lancé depuis un déplacement avec l'événement d'appui mémorisé) **n'a pas été essayé à la main** : vérification à faire par l'utilisateur dans la démo, ainsi que l'aspect des surimpressions (pas de nouvelle capture d'écran).
- Le résumé d'API de `docs/plan/README.md` §3 (hors chemins possédés) n'a pas été mis à jour ; ces notes font foi.
- Rien n'a été poussé ni fusionné.

### Revue (2026-11-12, Opus)

- Build sans avertissement, 820 tests verts (App 141), fusion sans conflit avec `main`.
- Corrigé : `StartDragOut` est `async void` ; une exception du démarrage du glisser-déposer de la plateforme aurait fait tomber l'application. Elle est maintenant interceptée et le glisser-déposer se termine avec l'effet `None` (test `AFailingPlatformDragEndsWithNoEffectInsteadOfThrowing`).
- Essai manuel par l'utilisateur (2026-11-12, Windows) : sélection au lasso, déplacement avec magnétisme, glisser-déposer réel entre les deux canvas de la démo et surimpressions : tout fonctionne.
- Résumé d'API reporté dans `docs/plan/README.md` §3.
