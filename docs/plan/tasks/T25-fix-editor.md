# T25 — Éditeur de fix layer

| Champ | Valeur |
|---|---|
| Statut | terminé (test manuel validé par l'utilisateur le 2026-11-13, après les corrections ci-dessous) |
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

- [x] Ouvrir `tests/data/legacy/back_eyecatcher_mslug.ngp` : le fix layer s'affiche correctement avec ses palettes.
- [x] Écrire du texte, remplir une zone et dessiner au crayon, puis annuler et rétablir ; l'export ASM (T12) reflète les modifications.
- [x] Tests des view models (outils, motif, texte).

## Notes de passation

> **2026-11-13, test manuel terminé** : étapes 3–10 OK, validé par l'utilisateur.
>
> **2026-11-13, retours du test manuel (étapes 1–2)** : zones grisées supprimées et case « Zone 304 px » retirée ; un seul cadre jaune = zone affichée (colonnes 2–37, rangées 2–29, `FixLayerEditorViewModel.VisibleArea`, « hors écran » au survol en dehors). Double-clic depuis la scène : le sélecteur ne défilait pas jusqu'à la tuile (demande perdue avant la mise en page de la vue ; elle est maintenant différée, et la vue montre la tuile choisie à chaque rattachement) ; un index −1 de la liste des palettes n'est plus ramené à la palette 0. « Mauvaise palette » non reproduite en test (`OpeningOnACellFromTheSceneKeepsItsPaletteAndScrollsThePickerToItsTile`) : à revérifier par l'utilisateur.
>
> **2026-11-13** : mergé dans `main` sans le test manuel (décision de l'utilisateur). La liste de contrôle ci-dessous reste à dérouler. T26 ayant été mergé avant T25, le branchement a été fait après coup : `FixPaletteEditorLauncher` (`ViewModels/Palettes/`, enregistré par `PalettesModule`) affiche le panneau Palettes via le nouveau service de shell `IToolPanelService.Show(panelId)` et y sélectionne l'emplacement du fix ; « Modifier la palette… » est donc actif.

**Fait** (branche `task/T25-fix-editor`, agent Opus 5.5, 2026-11-13) : toute la spécification, avec les écarts listés plus bas.
- `dotnet build src/NeoSpritesWorkshop.sln` : 0 avertissement ; `dotnet format --verify-no-changes` propre sur les dossiers de T25. `dotnet test src/NeoSpritesWorkshop.sln` : tout vert (App 307 dont **40 nouveaux** dans `tests/NeoSpritesWorkshop.App.Tests/FixLayer/`, Core 672, Mame 61 + 1 ignoré, Cli 18), hormis le test instable connu `PixelBufferTests.BlitAndBlitScaledDoNotAllocate` (T01), vert au second passage.
- Critères d'acceptation vérifiés en headless avec des tuiles synthétiques (aucune ROM dans le dépôt). ⚠ Le fix layer de `back_eyecatcher_mslug.ngp` est **vide** (tuile `$0FF`, palette 0 partout) ; seules ses 16 palettes du fix sont réelles : le test vérifie le rendu de chaque cellule et les palettes des emplacements, puis texte + remplissage + crayon, annulation/rétablissement (projet et ASM identiques) et l'ASM exporté (`AsmExporter`).

**Fichiers** (espaces de noms `NeoSpritesWorkshop.App.ViewModels.FixLayers`, `…Views.FixLayers`, `…Tests.FixLayers` : au pluriel, comme T23, car `…FixLayer` masquerait le type `NeoGeo.Core.Project.FixLayer` ; dans ces fichiers, le type du cœur est nommé par l'alias `FixLayerModel`)
- `ViewModels/FixLayer/` : `FixLayerEditorViewModel` (document), `FixTilePickerViewModel` (sélecteur), `FixPaletteSlotViewModel`, `FixLayerPanelViewModel` (section « Fix layer » de l'explorateur, `Order = 15`), `FixLayerEditing` (opérations pures : tampon, rectangle, remplissage par zone, ligne, texte, filtrage des modifications sans effet) + `FixTool` + `FixPattern`, `FixLayerPictures` (dessin de la grille 320 × 256 et de la planche 128 × 2048), `FixEditorSettings` + `FixTextMapping` + `FixHex` + commandes `SetFixEditorSettingsCommand` et `SetFixSourceCommand`, `FixLayerLaunchers` (`FixLayerEditorLauncher`, `IFixPaletteEditorLauncher` + `NoFixPaletteEditorLauncher`).
- `Views/FixLayer/` : `FixLayerModule`, `FixLayerEditorView`, `FixLayerPanelView`.
- Tests : `FixLayerTestKit`, `FixLayerEditingTests`, `FixLayerEditorViewModelTests`, `FixLayerViewTests` (dont le critère mslug et une capture d'écran facultative).

**Comportement**
- **Ouverture** : onglet document « Fix layer » (`DocumentId = "fix-layer"`, un seul par projet), depuis le bouton « Éditer le fix layer » de l'explorateur ou par **double-clic sur le fix layer d'une scène** (T23) : l'éditeur s'ouvre sur la cellule, sa tuile est choisie dans le sélecteur et sa palette devient active.
- **Sélecteur de tuiles** (`PixelCanvas`, zoomable, ×2 au départ) : les 4096 tuiles de la source du fix, 16 par ligne, dessinées avec la **palette active** (index 0 transparent) ; clic = une tuile, glisser = bloc rectangulaire (**motif**) ; « Aller à » + numéro hexadécimal (`$141`, `0x141`, `141`, Entrée) sélectionne et fait défiler. La case « Tuiles du BIOS (SFIX) » change la source du fix du projet (`FixLayer.Source`, commande annulable) ; la grille et le sélecteur suivent.
- **Grille 40 × 32** (`PixelCanvas`, rangées matérielles 0–31) : un **cadre jaune** entoure la zone affichée par un écran cathodique, colonnes 2–37 et rangées 2–29 (décision de l'utilisateur, 2026-11-13 : deux colonnes de chaque côté sont masquées par le téléviseur ; aucune cellule n'est grisée, toutes s'affichent de la même façon), grille de 8 px (G). Survol : cellule, tuile, palette et « hors écran » dans la barre d'info, empreinte de l'outil en surimpression. « Sprites de la scène dessous » : rendu de la scène choisie (fond + sprites, `ScenePreview` de T23), assombri de moitié, sous le fix, dans les rangées visibles ; recalculé à chaque modification de la scène.
- **Outils** (boutons et raccourcis B, R, F, E, T, I) : crayon (tuile ou motif + palette active ; le motif est tamponné sur sa propre grille à partir du point de départ du trait), rectangle (aperçu pendant le glisser, appliqué au relâchement, motif répété depuis le coin haut-gauche), remplissage par zone (cellules 4-connexes de même mot tuile + palette), gomme (tuile de remplissage, palette 0), texte, pipette (outil, ou **Alt+clic** avec tout outil : palette active + tuile choisie). « Remplir la ligne » : ligne du curseur (dernière cellule cliquée), avec la tuile de remplissage.
- **Texte** : clic = curseur ; frappe au clavier dans la grille (Retour arrière, Entrée = colonne de départ sur la ligne suivante, flèches) ; zone « Écrire » ; « Avancer à droite » (comme l'ancien outil). Avec l'outil texte, **un clic dans le sélecteur écrit la tuile (ou le motif) au curseur**, puis avance (déroulé de l'ancien outil). Table : préréglage ASCII `tuile = décalage + code × pas` (le « H offset » de l'ancien outil est le **pas** ; « Tuile choisie = A » calcule le décalage comme l'ancien outil), espace = tuile de remplissage (option), caractères particuliers `A=$141` (un par ligne, prioritaires). L'écriture s'arrête au bord droit.
- **Tuile de remplissage** : par défaut la tuile de la cellule (0, 2), c'est-à-dire celle que l'export ASM prend pour détecter les lignes vides (`asm-output.md` §3) ; boutons « Prendre la sélection » et « Par défaut ». Un avertissement s'affiche quand elle diffère de la tuile de la cellule (0, 2) (voir « Écarts »).
- **Palettes du fix** : liste des 16 emplacements (couleurs, id et nom de la palette du projet) ; sélection = palette active. « Éditer la palette… » est délégué à T26 par `IFixPaletteEditorLauncher` (désactivé tant que T26 n'a pas enregistré le sien). Toute modification de palette (T26 ou autre) est redessinée en direct.
- **Annuler/rétablir** : toutes les modifications passent par `IUndoStack` : `SetFixCellsCommand` avec une `MergeKey` par geste (**une étape par trait de crayon**, par session de frappe, par rectangle, remplissage ou « remplir la ligne ») ; un clic sans effet n'ajoute aucune étape. Réglages (tuile de remplissage ; table de texte : un champ = une étape) et source du fix : commandes annulables. L'éditeur se redessine sur `DocumentChanged`, donc aussi après Ctrl+Z/Ctrl+Y du shell.
- **Sans ROM** : bandeau d'avertissement ; les cellules dont la tuile n'est pas la tuile de remplissage sont dessinées en blocs gris (mise en page visible) ; sélecteur vide ; redessiné quand la ROM arrive (`RomSetChanged`). ROM : `ICaptureRomProvider` de T22.

**Écarts / choix à connaître**
- **Tuile de remplissage et export ASM** : l'export (cœur, D8) prend toujours la tuile de la cellule (0, 2) comme remplissage. La tuile configurée est enregistrée dans `NeoProject.EditorState` (section `fixEditor` : `fillTile`, `text.offset/step/spaceIsFill/map`), que le CLI ignore par contrat (`project-format-v2.md`). Faire lire la tuile configurée par l'export demanderait un changement du format v2 et de l'export : **décision pour l'utilisateur**, non prise (README §5.7). En pratique, les deux coïncident tant que la cellule (0, 2) est vide, et l'éditeur avertit sinon.
- Réglages de l'éditeur perdus à l'enregistrement en v1 (diagnostic NSL207 existant, comme les options de T27).
- Commutation de banques du fix (Garou, KOF2000 : jeux chiffrés, D4) non représentée : tuiles dessinées par `tuile & 0xFFF`.
- Motif seulement depuis le sélecteur (pas de copie d'un rectangle de la grille) ; pas d'aperçu « fantôme » du motif sous le pointeur (rectangle d'empreinte seulement) ; planche fixe de 16 tuiles par ligne.
- Pas de décalage global du fix (boutons `< > ^ v` de l'ancien outil) : non demandé par la fiche.
- Rectangle : Échap n'annule pas (une perte de capture du pointeur applique le rectangle au dernier pixel).
- Avec l'outil texte et la grille active, Espace et G sont réservés à la frappe (pas de déplacement de la vue par Espace + glisser ni de bascule de la grille ; le clic milieu reste disponible).
- Résumé d'API du README §3 non mis à jour (hors chemins possédés) : voir ci-dessous.

**Hors chemins possédés (minimal)**
- `Resources/Strings.resx` et `Strings.fr.resx` : 60 clés `FixLayer_*` ajoutées à la fin ; réutilise `Capture_NoRom`.
- Rien d'autre : le module est découvert automatiquement (`FixLayerModule`) ; il enregistre `FixLayerEditorLauncher` comme `IFixLayerEditorLauncher` (`AddSingleton`, qui remplace le bouchon `TryAdd` de T23 quel que soit l'ordre des modules).

**API (pour T26, T29)**
```csharp
namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;
public interface IFixPaletteEditorLauncher { bool IsAvailable { get; } void Open(NeoProject p, int slot); }   // T26 : services.AddSingleton<IFixPaletteEditorLauncher, …>()
public sealed class FixLayerEditorLauncher : IFixLayerEditorLauncher { FixLayerEditorViewModel OpenEditor(NeoProject p); void Open(NeoProject p, int col, int row); }
public sealed partial class FixLayerEditorViewModel : IDocumentViewModel {   // "fix-layer"
    PixelBuffer Image /* 320×256 */; FixTilePickerViewModel Picker; ObservableCollection<FixPaletteSlotViewModel> Palettes; FixTool Tool; int ActivePalette; int FillTile;
    void Reveal(int col, int row); void PointerPressed(x, y, alt); void PointerDragged(x, y); void PointerReleased(x, y, canceled); void TypeText(string s); void PickerClicked(); … }
public sealed record FixEditorSettings(int? FillTile, FixTextMapping Text) { static Read(NeoProject); void Apply(NeoProject); int ResolveFillTile(FixLayer); static int ExportFillTile(FixLayer); }
public static class FixLayerEditing { Stamp, FillRectangle, FloodFill, FillRow, WriteText, Effective }   // pures, testées
```
- **T26** : enregistrer son `IFixPaletteEditorLauncher` (le bouton « Éditer la palette… » s'active) ; l'éditeur du fix suit les palettes via `DocumentChanged`.

**Points ouverts**
- Essai réel à faire par l'utilisateur (vraies tuiles d'un jeu ; saisie au clavier réelle : la frappe passe par `TextInput`, vérifiée seulement en headless).
- Décision sur la tuile de remplissage dans l'export (voir « Écarts »).
- Capture headless : `NSW_SCREENSHOTS_DIR=<dossier> dotnet test --filter WriteFixLayerScreenshot` (tuiles synthétiques ; aucune image versionnée).
- Rien n'a été poussé ni fusionné.

**Test manuel** — à faire par l'utilisateur (`dotnet run --project src/NeoSpritesWorkshop.App`)
1. Ouvrir une copie d'un projet dont le fix contient du texte (`tests/data/legacy/back_samsho.ngp`, `back_shmup.ngp` ou `NeoBubbleMan/arena01.ngp`) ; le dump ROM du jeu doit exister (sinon lancer MAME une fois sur ce jeu depuis l'app, F5). Explorateur > Fix layer > « Éditer le fix layer » : l'onglet s'ouvre, le fix et ses palettes s'affichent comme dans MAME ; aucune zone grisée, un cadre jaune entoure les colonnes 2–37 et les rangées 2–29.
2. Ouvrir la scène, cocher la couche Fix, double-cliquer sur un caractère du fix : l'éditeur s'active sur cette cellule (curseur, tuile choisie, palette active).
3. Sélecteur : zoom à la molette, « Aller à » `$041` + Entrée (défilement), glisser pour choisir un bloc 3 × 2 ; changer de palette active : la planche change de couleurs. Cocher « Tuiles du BIOS (SFIX) », puis Ctrl+Z.
4. Crayon : tracer un trait avec une tuile, puis avec le bloc 3 × 2 ; Ctrl+Z annule chaque trait d'un coup, Ctrl+Y le rétablit.
5. Rectangle (R), remplissage (F) dans une zone vide, gomme (E), « Remplir la ligne » ; Alt+clic sur une cellule (pipette) ; annuler/rétablir chaque geste.
6. Texte (T) : régler le décalage (ou choisir la tuile du « A » dans le sélecteur puis « Tuile choisie = A »), cliquer une cellule et taper du texte au clavier (Retour arrière, Entrée, flèches) ; puis cliquer des tuiles dans le sélecteur avec « Avancer à droite » ; ajouter `!=$xxx` aux caractères particuliers. Un seul Ctrl+Z annule toute la saisie.
7. Tuile de remplissage : « Prendre la sélection », vérifier l'avertissement si la cellule (0, 2) contient une autre tuile ; « Par défaut ».
8. Cocher « Sprites de la scène dessous » : les sprites apparaissent assombris sous le fix ; déplacer un objet dans l'onglet de scène : le fond suit.
9. Panneau « Code généré » : la fix map reflète les modifications (lignes non vides, mots `palette<<12 | tuile`).
10. Enregistrer (v1 : avertissement de perte des réglages de l'éditeur ; v2 : réglages conservés), puis rouvrir : les modifications du fix sont conservées.
