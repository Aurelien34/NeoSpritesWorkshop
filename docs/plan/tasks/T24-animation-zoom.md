# T24 — Lecture de l'auto-animation et édition du zoom

| Champ | Valeur |
|---|---|
| Statut | terminé (test manuel validé par l'utilisateur, fusionné le 2026-11-13) |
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

- [x] `tests/data/legacy/back_shmup.ngp` (tuiles en animation 3 bits) s'anime dans l'éditeur.
- [x] Le glisser d'un curseur de zoom est fluide et crée une seule entrée d'annulation.
- [x] Tests des view models et de la conversion « figer l'animation ».

## Notes de passation

> **2026-11-13, test manuel de l'utilisateur** : étapes OK. Signalement « hauteur matérielle : la vignette change mais pas la scène » : en **augmentant** la hauteur au-delà du nombre de tuiles, c'est le comportement attendu (fenêtre plus haute, lignes sans tuiles donc vides, comme dans l'ASM) ; en la **baissant**, non reproduit (champ de l'inspecteur 3 → 1 : bas de l'objet de y = 63 à 31 ; vraies tuiles samsho4, « EnGarde » 3 → 1 : 2 584 pixels changent). Piste : objet haut dont les lignes retirées sont sous l'écran (« Object 1 » de `back_samsho`, 32 tuiles à Y = −15). À reprendre si l'utilisateur donne un cas précis.
> Suite possible : la vue Code généré (T27) est fusionnée ; la case « Figer l'animation » peut maintenant y être ajoutée (`ViewModels/Code/CodeExportOptions.cs`, `AsmExporter.Export(project, AutoAnimationFreezer.Freeze(scene, n), settings)`).

**Fait** (branche `task/T24-animation-zoom`, agent Opus 5.5, 2026-11-13) : toute la spécification.
- `dotnet build src/NeoSpritesWorkshop.sln` : 0 avertissement ; `dotnet format --verify-no-changes` propre sur les dossiers touchés. `dotnet test src/NeoSpritesWorkshop.sln` : **1109 tests verts** (Core 686, App 343, Mame 61 + 1 ignoré, Cli 19), dont 18 nouveaux dans `tests/NeoSpritesWorkshop.App.Tests/Animation/`, 10 dans `tests/NeoGeo.Core.Tests/Export/AutoAnimationFreezerTests.cs`, 1 dans `CliTests`.

**Fichiers possédés**
- `Controls/AnimationBar/` : `AnimationPlayerViewModel` (compteur 0–7, vitesse 0–255, activée, lecture/pause, pas avant/arrière, surlignage ; horloge `IAnimationTicker` remplaçable, `DispatcherAnimationTicker` par défaut) et la vue `AnimationBar` (⏮ ▶/⏸ ⏭, compteur, vitesse, « Animée », « Surligner les tuiles animées » ; ces deux cases ne s'affichent que pour une scène).
- `Views/Scene/ZoomEditorView(.axaml/.cs)` et `Views/Scene/ZoomEditorViewModel.cs` (espace de noms `ViewModels.Scenes` : le VM est rangé dans le dossier possédé `Views/Scene/Zoom*`, d'où cet écart).
- Tests : `AnimationPlayerViewModelTests`, `SceneAnimationTests` (dont le critère `back_shmup`), `ZoomEditorTests`, `CaptureAnimationBarTests`.

**Comportement**
- **Cadence** : horloge à **60 Hz** ; le compteur avance toutes les `vitesse + 1` images, comme le LSPC (MAME `neogeo_spr.cpp`). Choix documenté dans le code : la NeoGeo tourne à ≈ 59,19 Hz (horloge pixel 6 MHz, 384 × 264) ; l'écart de 1,4 % est invisible dans un aperçu et 60 Hz suit le rafraîchissement des écrans (minuterie plus régulière). L'infobulle de la vitesse donne la durée d'un pas.
- **Scène** : barre d'animation dans la barre d'outils (P = lecture/pause quand le focus n'est pas dans une zone de texte). Rendu via `ScenePreview.AutoAnimFrame` → `RenderOptions.AutoAnimFrameOverride`, sans recompiler. Vitesse et « Animée » éditables : `SetSceneAutoAnimationCommand` (portée `Scenes`), fusionnée si les modifications se suivent à moins d'1 s (une étape d'annulation par série de clics) ; la barre suit le modèle (annuler/rétablir). Scène non animée : lecture et pas désactivés (le matériel affiche les numéros enregistrés).
- **Surlignage** des tuiles animées (case de la barre) : après le rendu, les pixels de sprite dont la tuile SCB1 porte un drapeau 2 ou 3 bits sont teintés (`ScenePreview.AnimatedTileTint`, magenta) ; le fix n'est pas teinté. Le sélecteur du type d'animation par tuile existait déjà dans l'inspecteur (T23, sous-vue « Tuiles ») : inchangé.
- **Capture** : la vue Captures utilise la même barre (vitesse en lecture seule, cases « Animée » et surlignage masquées). Les membres publics de `CaptureDocumentViewModel` (`TogglePlayCommand`, `AnimationCounter`, `AdvanceFrame`…) sont conservés et délèguent à `Animation`.
- **Zoom** (section « Zoom » de l'inspecteur) : curseur zoom V 0–255 (+ champ numérique) pour toute la sélection ; curseur zoom H 0–15 par colonne (un objet) avec la largeur en pixels ; bouton ⇉ par colonne et bouton « Même zoom H pour toutes les colonnes » (valeur de la colonne 0) : une étape ; taille effective (largeur Σ(zoom H + 1) × fenêtre `taille × 16`, et hauteur approximative du graphisme `tuiles × 16 × (zoom V + 1) / 256`).
- **Glisser d'un curseur** : appui (pouce ou piste) = début de geste ; chaque valeur réécrit **SCB2** des sprites de l'objet dans la VRAM construite (`ScenePreview.ApplyZoom`, comme `ApplyOffset` pour SCB3/SCB4) puis redessine (≈ 2 ms en Release) : le modèle ne change pas pendant le glisser ; au relâchement, **une** commande (`SetObjectPropertiesCommand` via `From(obj) with`, `SetColumnsCommand`, composite si plusieurs objets). Échap pendant le glisser restaure l'aperçu et ignore la fin du geste. Une valeur saisie hors geste (clavier, champ) est validée aussitôt.
- **Hauteur matérielle** (`SpriteObject.Size`, D11) : champ 1–32 (= `EffectiveSize`) + « Rétablir » ; une valeur égale au nombre de tuiles de la colonne 0 enregistre `Size = null` (pas de membre `size` en v2) ; nombre de tuiles par colonne affiché à part ; tuiles au-delà grisées dans la grille (T23).
- **Option d'export « figer l'animation »** : `NeoGeo.Core.Export.AutoAnimationFreezer` (pure) : `Freeze(SpriteTileRef, frame)` remplace les 3 (ou 2) bits bas par le compteur et retire le drapeau ; `Freeze(Scene, frame)` copie la scène (mêmes ids) ; scène non animée : drapeaux seulement retirés (le matériel montre les numéros enregistrés). `AsmExporter.Export(NeoProject, Scene, …)` : nouvelle surcharge, celle par id y délègue. CLI : `neosprites codegen … --freeze-anim <0-7>`. Sans l'option, sortie **inchangée octet pour octet** (baselines legacy vertes, égalité des deux surcharges, exemples sans animation identiques une fois figés) : D10 respectée.

**Hors chemins possédés (ajouts minimaux)**
- `src/NeoGeo.Core/Export/AsmExporter.cs` (surcharge), `src/NeoGeo.Core/Export/AutoAnimationFreezer.cs` (nouveau), `src/NeoGeo.Cli/Commands/CodegenCommand.cs` (`--freeze-anim`), `tests/NeoGeo.Core.Tests/Export/AutoAnimationFreezerTests.cs` (nouveau), `tests/NeoGeo.Cli.Tests/CliTests.cs` (1 test).
- `ViewModels/Scene/` : `SceneCommands.cs` (+ `SetSceneAutoAnimationCommand`), `SceneDocumentViewModel.cs` (propriété `Animation`, synchronisation dans `RefreshNow`, réapplication de l'aperçu du zoom), `ScenePreview.cs` (`HighlightAnimatedTiles`, `ApplyZoom`), `SceneInspectorViewModel.cs` (propriété `Zoom`, appel de `Zoom.Update()`).
- `Views/Scene/SceneDocumentView.axaml(.cs)` (barre + touche P), `SceneInspectorView.axaml` (section Zoom).
- `ViewModels/Captures/CaptureDocumentViewModel.cs`, `Views/Captures/CaptureDocumentView.axaml` (barre partagée).
- `Resources/Strings.resx` et `Strings.fr.resx` : 20 clés `Animation_*` / `Zoom_*` en un bloc à la fin ; réutilise `Capture_StepBackward`, `Capture_PlayPause`, `Capture_StepForward`, `Capture_AnimCounter_Tip`.

**Limites connues / points ouverts**
- L'option « figer l'animation » n'a pas encore de case dans l'app : la vue Code généré (T27) n'est pas fusionnée ; à brancher là (`AsmExporter.Export(project, AutoAnimationFreezer.Freeze(scene, n), settings)`), avec le compteur courant de la barre comme valeur par défaut. Disponible en CLI.
- ~~Les champs numériques de T23 (zoom V dans les propriétés, zoom H en tête de chaque colonne de la grille « Tuiles ») restent en doublon des curseurs.~~ Retirés le 2026-11-13 à la demande de l'utilisateur (XAML, `SceneInspectorViewModel.ShrinkV`, `SceneColumnViewModel.ShrinkH`, `SetColumnShrinkH`, clés `Scene_PropZoom*`) : le zoom ne s'édite plus que dans la section « Zoom ».
- Pendant le glisser d'un curseur, le cadre de sélection garde l'ancienne taille (calculé depuis le modèle) ; il se met à jour au relâchement.
- La hauteur du graphisme affichée est une approximation proportionnelle (la table L0 exacte sert au rendu).
- Le compteur affiché n'est pas enregistré (aperçu seulement) ; le compteur de l'état exporté reste 0.
- Rien n'a été poussé ni fusionné.

**Test manuel** (à faire par l'utilisateur ; `dotnet run --project src/NeoSpritesWorkshop.App`)
1. Ouvrir une copie de `tests/data/legacy/back_shmup.ngp` (dump ROM du jeu requis) ; Explorateur > Scènes : ouvrir la scène.
2. ▶ ou P (focus sur le canvas) : les tuiles animées bougent ; ⏸ puis ⏮/⏭ : compteur 0–7 ; cocher « Surligner les tuiles animées » : elles sont teintées.
3. Changer la vitesse (plus petit = plus rapide), décocher « Animée » ; Ctrl+Z / Ctrl+Y.
4. Sélectionner un objet : section « Zoom » ; glisser le curseur zoom V : rendu fluide en direct ; relâcher puis Ctrl+Z (une seule étape) ; recommencer avec Échap pendant le glisser.
5. Glisser le zoom H d'une colonne, puis ⇉ / « Même zoom H pour toutes les colonnes » ; vérifier la taille effective affichée.
6. Hauteur matérielle : passer à 1 puis « Rétablir » ; les tuiles au-delà se grisent dans la grille « Tuiles ».
7. Ouvrir une capture : la même barre (vitesse grisée) ; P lit l'animation.
8. CLI : `dotnet run --project src/NeoGeo.Cli -- codegen tests/data/legacy/back_shmup.ngp out.s --freeze-anim 2` ; sans l'option, la sortie est identique à avant.
