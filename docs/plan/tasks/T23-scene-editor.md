# T23 — Éditeur de scène (cible)

| Champ | Valeur |
|---|---|
| Statut | en relecture (branche `task/T23-scene-editor`) |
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

- [x] Ouvrir `tests/data/legacy/back_samsho.ngp` (import v1) : rendu correct avec les zooms ; déplacer, réordonner et supprimer des objets, puis annuler et rétablir chaque opération.
- [x] Tests headless des view models (sélection multiple, commandes, budgets).
- [x] Objectif de fluidité atteint.

## Notes de passation

**Fait** (branche `task/T23-scene-editor`, agent Opus 5.5, 2026-11-12) : toute la spécification, avec les écarts et bouchons listés plus bas.
- `dotnet build src/NeoSpritesWorkshop.sln` : 0 avertissement ; `dotnet format --verify-no-changes` propre sur les dossiers de T23. `dotnet test src/NeoSpritesWorkshop.sln` (avec `NSW_MAME_DIR`/`NSW_ROMS_DIR`) : **975 tests verts** (Core 672, App 237 dont **41 nouveaux** dans `tests/NeoSpritesWorkshop.App.Tests/Scene/`, Mame 48, Cli 18). ⚠ `NeoGeo.Core.Tests.Graphics.PixelBufferTests.BlitAndBlitScaledDoNotAllocate` (T01, non modifié) a échoué une fois sur un passage complet de la solution, puis réussi sur 3 passages : test d'allocation instable, hors périmètre.

**Fichiers** (espaces de noms `NeoSpritesWorkshop.App.ViewModels.Scenes`, `…Views.Scenes`, `…Tests.Scenes` : au pluriel, voir « Écarts »)
- `ViewModels/Scene/` :
  - `ScenePreview` : chaîne de rendu `SceneCompiler` → `VramBuilder.BuildDetailed` → `LspcRenderer` sur le plan 512 × 512 ; `ApplyOffset` (glisser incrémental), `GetObjectAt` (pixel → objet via `OwnerSprite` et `FindObject`), `IsFixPixel`, `GetFixCell`, `GetBounds` (rectangle d'un objet d'après le modèle).
  - `SceneDocumentViewModel` : document `scene:<id>` (`IDocumentViewModel`, `IInspectable`, **`ISceneDocument`**), sélection, glisser, flèches, ordre, édition, dépôt depuis une capture, budgets, vignettes, crochet du fix.
  - `SceneObjectViewModel` (élément de la liste), `SceneInspectorViewModel` + `SceneColumnViewModel` + `SceneTileCellViewModel` (inspecteur et sous-vue « Tuiles »), `ScenesPanelViewModel` + `SceneItemViewModel` (section « Scènes » de l'explorateur, `Order = 10`), `SceneStatusMonitor` (budgets de la barre d'état, diagnostics du validateur dans le Journal), `SceneBudget`, `SceneCommands` (`AddSceneCommand` + `Duplicate`, `RemoveSceneCommand`, `RenameSceneCommand`), `IFixLayerEditorLauncher` + `NoFixLayerEditorLauncher`.
- `Views/Scene/` : `SceneModule`, `SceneDocumentView`, `SceneInspectorView`, `ScenesPanelView`, `SceneConverters`.
- Tests : `SceneTestKit`, `ScenePreviewTests`, `SceneDocumentViewModelTests`, `SceneInspectorAndPanelTests`, `SceneLegacyExampleTests`, `SceneViewTests`, `ScenePerformanceTests`.

**Comportement**
- **Explorateur > Scènes** : Nouvelle (nom unique `scene`, `scene2`…, ouverte aussitôt), Dupliquer (copie profonde, nouveaux ids, `<nom>_copy`), Supprimer, Renommer (F2 en ligne ; nom vide ou déjà pris refusé), Ouvrir (Entrée, double-clic). Tout est annulable ; le document d'une scène qui quitte le projet (suppression, annulation d'une création) est fermé.
- **Rendu** : `VramBuilder` puis `LspcRenderer` (plan complet, limites matérielles appliquées), mis à jour à chaque `DocumentChanged` qui concerne la scène (regroupé sur le dispatcher). Pendant un glisser, **seuls SCB3 (Y) et SCB4 (X) du sprite principal des objets déplacés sont réécrits** dans la VRAM construite, puis le plan est redessiné : ni compilation ni allocation par image. Le modèle n'est modifié qu'au relâchement (**une** `MoveObjectsCommand`) ; Échap restaure l'aperçu.
- **Sprite 0 (point ouvert de T12)** : le plan est rendu avec `RenderOptions.SpriteFilter` = tous les sprites sauf le 0 et ceux des objets masqués. Le filtre n'agit que sur le dessin (limite par ligne et chaînes inchangées), donc le rendu reste celui du matériel. Test `ParkedSprite0IsNotDrawnOnTheFullPlane` (avec un contrôle sans filtre, où le sprite 0 apparaît). Au passage : avec SCB2 = 0, le sprite 0 garé ne fait qu'**un pixel** de large en X = 380.
- **Sélection** : clic, Maj = ajouter, Ctrl/Cmd = basculer, rectangle (objets dont le rectangle coupe la sélection), Ctrl+A, Échap ; liste synchronisée dans les deux sens. Test de pointage : objet qui a dessiné le pixel, sinon objet le plus haut dont le rectangle contient le pixel (pixels transparents, pas de ROM). Les objets **masqués** et **verrouillés** sont ignorés sur le canvas (sélectionnables dans la liste) ; un objet verrouillé ne bouge pas avec la sélection.
- **Déplacement** : souris avec magnétisme (Aucun / 8 px / 16 px, + bords des autres objets et de l'écran ; Alt le désactive), flèches 1 px et Maj = 8 px (canvas actif). Des flèches successives sur la même sélection à moins d'une seconde d'intervalle forment **une** étape d'annulation (`MergeKey`).
- **Ordre** : la liste montre le **premier plan en haut** (ordre inverse de l'émission, comme des calques) ; Ctrl+↑/↓ avancer/reculer, Ctrl+Maj+↑/↓ premier/arrière-plan, boutons et menu contextuel, **glisser dans la liste** (format en processus, dépôt avant/après l'élément visé selon la moitié).
- **Édition** : F2 ou double-clic = renommer dans la liste (vide = sans nom, l'export utilise l'index), Ctrl+D = dupliquer (copies décalées de 8 px, déverrouillées, insérées après la dernière source, sélectionnées), Suppr, masquer/afficher et verrouiller/déverrouiller (boutons, menu, bascules de chaque ligne). Raccourcis ignorés pendant la saisie dans une zone de texte.
- **Dépôt depuis la vue Captures (T22)** : `AllowItemDrop` ; une `CaptureObjectsPayload` est acceptée en copie (`ItemDragOver` : `Effect = Copy`), `ItemDrop` exécute `payload.CreateImportCommand(scene, dx, dy)` (objets + palettes, une étape) puis sélectionne les objets créés. Option « Déposer à la position de la capture » (aperçu et dépôt à `payload.Bounds`, delta nul). Le document implémente `ISceneDocument` : il devient la cible d'« Ajouter à la scène » (Ctrl+Entrée) de T22 quand il est actif ou le dernier actif (test).
- **Fix layer** : couche « Fix » activable ; double-clic sur un pixel opaque du fix → `IFixLayerEditorLauncher.Open(projet, colonne, rangée)` (voir « Pour T25 »).
- **Inspecteur** : nom, X, Y, zoom V, animation (toutes les tuiles), masqué, verrouillé ; plusieurs objets : valeur mixte vide (case à trois états), une modification s'applique à tous en **une** étape (`CompositeCommand`). Un objet : détails (taille en pixels, colonnes, tuiles, hauteur matérielle, palettes, origine) et sous-vue **« Tuiles »** (grille colonnes × tuiles, zoom H par colonne, tuiles au-delà de la hauteur matérielle grisées) avec l'éditeur de la tuile choisie : numéro (hex), palette, retournements H/V, animation.
- **Liste des objets** : vignettes nettes (`PixelImage`, `ObjectRenderer` sur une copie de la VRAM, en arrière-plan, recalculées seulement si colonnes/zooms/taille changent), nom, position, dimensions, colonnes, palettes.
- **Budgets** : barre d'info du document (classe `warning` en cas de dépassement) et barre d'état du shell (`IStatusService.Budgets`, « 55/380 sprites · 21/240 palettes », préfixe ⚠ si dépassement) pour la scène cible (document de scène actif, sinon le dernier, sinon la première scène). Sprites = colonnes (objets masqués compris : ils sont exportés), palettes distinctes par valeur sur `256 − spritePaletteBase`, comme NSP010/NSP011. Les diagnostics de `ProjectValidator` **nouveaux** après une modification vont au Journal (ceux du chargement n'y sont pas répétés).
- **Sans ROM** (ou sans code de jeu) : la scène s'ouvre, bandeau d'avertissement, objets pointés par leur rectangle, pas de vignettes ; redessinée quand la ROM arrive (`RomSetChanged`). ROM : `ICaptureRomProvider` de T22 (cache du plugin puis zips), avec le code de jeu du projet.

**Performances** (`ScenePerformanceTests`, scène de 95 objets × 4 colonnes × 16 tuiles = **380 sprites**, zooms variés, 20 objets glissés ; `dotnet test -c Release --filter Category=Perf --logger "console;verbosity=detailed"`, machine de dev) :
- Release : image de glisser (patch VRAM + rendu LSPC 512 × 512) **2,2 ms** en moyenne (11 ms au pire, premier rendu) ; image complète avec le canvas (envoi du bitmap + dessin Skia à ×3 dans 1200 × 800) **4,4 ms** en moyenne, p95 4,6 ms, soit ≈ **230 images/s** ; rafraîchissement complet après une modification (compilation + VRAM + rendu + liste) 8 ms.
- Debug : 12 ms (glisser), 14,6 ms (image complète), 13,7 ms (rafraîchissement).
- Objectif de 33 ms vérifié strictement avec `NSW_PERF_STRICT=1` en Release, borne ×4 sinon (CI partagée). `ASteadyDragRenderDoesNotAllocate` : aucune allocation par image de glisser (moins de 1 Kio sur 30 images, marge pour le JIT).

**Critère `back_samsho.ngp`** (`SceneLegacyExampleTests`, sans ROM dans le dépôt : tuiles synthétiques opaques) : import v1, 4 objets ; l'objet zoomé (zoom V 211, zoom H 12/12/13/12/12) occupe exactement la largeur zoomée (79 px) et ses 2 tuiles moins de lignes que la fenêtre de 32 lignes, le reste de la fenêtre montrant les tuiles au-delà de la taille (D11, comme MAME) ; image identique à `VramBuilder` + `LspcRenderer` ; déplacement à la souris, aux flèches, deux réordonnancements et une suppression, chacun annulé puis rétabli (projet sérialisé et image identiques). Le rendu avec les **vraies tuiles** de `samsho4` reste à vérifier à l'œil (liste ci-dessous).

**Écarts / choix à connaître**
- Espaces de noms `ViewModels.Scenes` / `Views.Scenes` / `Tests.Scenes` dans les dossiers `Scene/` possédés : un espace de noms `…ViewModels.Scene` masquerait le type `NeoGeo.Core.Project.Scene` pour tout le code de `NeoSpritesWorkshop.App.ViewModels.*` et `Views.*` (dont T24). Le `ViewLocator` fonctionne par convention (`ViewModels.Scenes.XViewModel` → `Views.Scenes.XView`). Dans ces fichiers, le type du cœur est nommé par l'alias `SceneModel`.
- Commandes de scène (`AddSceneCommand`, `RemoveSceneCommand`, `RenameSceneCommand`) écrites dans l'app (`ViewModels/Scene/SceneCommands.cs`) sur le modèle de T10b, le cœur n'en ayant pas (fiche T10 : « à ajouter par T23 ») ; à déplacer dans `NeoGeo.Core.Project.Commands` si le CLI en a besoin.
- Liste des objets dans un panneau du document (et non dans l'explorateur), premier plan en haut.
- Rendu plein plan avec les limites matérielles (`EnforceSpriteLimits` par défaut) : un objet au-delà du sprite 380 disparaît, comme sur le matériel (budget en avertissement).
- Pas de lecture de l'auto-animation ni de curseurs de zoom (T24) : compteur d'animation de l'état (0), zooms éditables par champs numériques.
- « Glisser vers l'onglet de scène » (en-tête d'onglet) et dépôt sur la liste des objets : non faits (dépôt sur le canvas seulement) ; il faudrait toucher au shell.
- Pas de confirmation du jeu au dépôt (la charge utile de T22 ne transporte pas le code de jeu de la capture ; « Ajouter à la scène » de T22 le confirme déjà).
- Suppression d'une scène sans confirmation (annulable, message dans la barre d'état) ; la dernière scène peut être supprimée (NSP015 au Journal).

**Hors chemins possédés (minimal)**
- `Resources/Strings.resx` et `Strings.fr.resx` : 60 clés `Scene_*` (procédure de T20) ; réutilise `Capture_Layers`, `Capture_Layer*`, `Capture_NoRom`, `Capture_AddedToScene`.
- Aucun autre fichier du shell : section et services via `SceneModule`. README §3 non modifié : résumé d'API ci-dessous, à reporter à la fusion si souhaité.

**API pour T24 et T25**
```csharp
namespace NeoSpritesWorkshop.App.ViewModels.Scenes;
public sealed class ScenePreview {                          // rendu de la scène (un par document)
    FrameBuffer Frame; VramBuildResult? Build; string? Error; RomSet? Roms; RenderLayers Layers; int? AutoAnimFrame /* T24 */; SpriteSet DrawnSprites;
    void Rebuild(NeoProject p, Scene s); void Render(); void ApplyOffset(IReadOnlyList<SpriteObject> objs, int dx, int dy); void UpdateDrawnSprites();
    VramObjectPlacement? GetPlacement(SpriteObject o); SpriteObject? GetObjectAt(int x, int y); bool IsFixPixel(int x, int y);
    static (int Column, int Row)? GetFixCell(int x, int y); static PixelRect GetBounds(SpriteObject o, int dx = 0, int dy = 0); }
public sealed partial class SceneDocumentViewModel : IDocumentViewModel, IInspectable, ISceneDocument {
    Scene Scene; NeoProject Project; ScenePreview Preview; PixelBuffer Image; SceneInspectorViewModel Inspector; ObservableCollection<SceneObjectViewModel> Objects /* premier plan d'abord */;
    IReadOnlyList<SceneObjectViewModel> SelectedObjects; event ImageInvalidated, SelectionChanged, HoverChanged; void RefreshNow(); void Render();
    SceneDragInfo? BeginDrag(x, y, mode); void PreviewDrag(dx, dy); void EndDrag(dx, dy, canceled); void Nudge(dx, dy);
    bool Drop(CaptureObjectsPayload p, int dx, int dy); bool TryOpenFixEditor(int x, int y); SceneBudget Budget;
    static string GetDocumentId(Scene s) /* "scene:<id N>" */; }
public sealed partial class ScenesPanelViewModel : IToolPanel { SceneDocumentViewModel OpenScene(Scene s); }
public interface IFixLayerEditorLauncher { bool IsAvailable { get; } void Open(NeoProject p, int column, int row); }   // T25
public readonly record struct SceneBudget(int Sprites, int MaxSprites, int Palettes, int MaxPalettes) { bool IsExceeded; string Text; static SceneBudget Compute(NeoProject p, Scene s); }
```
- **T24** (animation, zoom) : lecture de l'animation = régler `doc.Preview.AutoAnimFrame` puis `doc.Render()` (redessine sans recompiler) ; la vitesse de la scène est `Scene.AutoAnimSpeed` (pas de commande de propriétés de scène pour l'instant : à ajouter sur le modèle de `RenameSceneCommand`). Zoom en direct : `SetObjectPropertiesCommand`/`SetColumnsCommand` avec une `MergeKey` par geste ; pour un aperçu sans commande pendant le glisser du curseur, patcher SCB2 comme `ApplyOffset` patche SCB3/SCB4. Les champs numériques de l'inspecteur (`ShrinkV`, `SceneColumnViewModel.ShrinkH`) peuvent être remplacés par les curseurs de `Views/Scene/Zoom*`. La hauteur matérielle (`Size`) est affichée (détails, tuiles grisées) mais pas éditée.
- **T25** : enregistrer `services.AddSingleton<IFixLayerEditorLauncher, …>()` dans son module (le module de T23 utilise `TryAdd`, l'enregistrement de T25 gagne quel que soit l'ordre) ; `Open` reçoit la cellule (0–39, 0–31) sous le double-clic. Le rendu du fix dans la scène suit `project.Fix` automatiquement (rafraîchi sur `DocumentChanged`).

**Points ouverts**
- Essai réel (souris, glisser-déposer OLE depuis un onglet de capture vers l'onglet de scène, vraies tuiles) à faire par l'utilisateur.
- Les objets qui dépassent le bord du plan (bouclage à 512) sont entourés sans bouclage (comme dans la vue Captures).
- Les modifications d'une colonne dans l'inspecteur reconstruisent la grille (perte du focus du champ) ; acceptable avant les curseurs de T24.
- Les poignées de redimensionnement ne sont pas affichées (`ShowHandles = false`) : aucun redimensionnement n'a de sens pour un objet matériel.
- Capture d'écran headless : `NSW_SCREENSHOTS_DIR=<dossier> dotnet test --filter WriteSceneScreenshot` (back_samsho, tuiles synthétiques ; aucune image versionnée).
- Rien n'a été poussé ni fusionné.

**Relecture (session principale, 2026-11-13)** : build 0 avertissement, 975 tests verts. Correction : un changement de portée `Scenes` sur la scène ouverte (fond, auto-animation : commandes à venir de T24) ne mettait à jour que le titre ; il rafraîchit maintenant aussi l'aperçu (test `ASceneLevelChangeRendersThePreviewAgain`).

**Test manuel (Windows, MAME 0.276 réel)** — à faire par l'utilisateur
1. `dotnet run --project src/NeoSpritesWorkshop.App` ; ouvrir une copie de `tests/data/legacy/back_samsho.ngp` (le dump ROM de `samsho4` doit exister : sinon lancer MAME une fois sur ce jeu depuis l'app, F5). Explorateur > Scènes : double-cliquer `back_samsho`.
2. Vérifier le rendu (décor, objet « Cursors » zoomé) par rapport à l'ancien outil ou à MAME ; décocher/cocher Fond, Sprites, Fix ; aucune colonne parasite en X = 380 (hors écran, à droite du cadre).
3. Cliquer, Maj+clic, Ctrl+clic, rectangle : la liste suit, et inversement ; l'inspecteur affiche l'objet ou « n objets sélectionnés ».
4. Glisser un objet (fluide), avec Magnétisme 8 px puis 16 px, puis avec Alt ; Échap pendant un glisser ; flèches et Maj+flèches. Ctrl+Z / Ctrl+Y après chaque geste.
5. Ctrl+↑/↓, Ctrl+Maj+↑/↓, puis glisser une ligne dans la liste des objets ; F2 (renommer), Ctrl+D, Suppr, masquer, verrouiller (l'objet verrouillé ne se sélectionne plus sur le canvas). Annuler/rétablir chaque opération.
6. Inspecteur : changer X, Y, zoom V, le zoom H d'une colonne, une tuile (palette, retournement, animation) ; sélection multiple : changer X pour toutes.
7. Ouvrir une capture de `samsho4` (ou du jeu du projet), sélectionner des objets et les **glisser vers l'onglet de scène** puis sur le canvas : ils apparaissent sous le pointeur (Ctrl+Z les retire) ; cocher « Déposer à la position de la capture » et recommencer ; Ctrl+Entrée dans la capture ajoute à la scène active.
8. Barre d'état : budgets à jour ; dupliquer jusqu'à dépasser 380 sprites : ⚠ et diagnostic NSP010 au Journal.
9. Explorateur > Scènes : Nouvelle, Dupliquer, renommer (F2), Supprimer (l'onglet se ferme), Ctrl+Z (la scène revient).
10. Enregistrer (v1, dialogue de T10c) puis rouvrir : les modifications sont conservées.

> **Prérequis relevé le 2026-11-11** : corriger d'abord `VramBuilder` (sprite 0 à garer hors écran, `SCB4 = $BE00`), voir la fiche T12.
