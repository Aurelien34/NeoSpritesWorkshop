# T26 — Éditeur de palettes

| Champ | Valeur |
|---|---|
| Statut | terminé (test manuel non fait : mergé sur décision de l'utilisateur le 2026-11-13, test à faire plus tard) |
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

- [x] Modifier une couleur met à jour la scène et le fix en direct ; l'ASM exporté contient le mot exact saisi.
- [x] La fusion de doublons réduit le budget de palettes et ne change pas le rendu (voir « Budget » ci-dessous).
- [x] Tests des view models et du sélecteur (aller-retour `$xxxx` ↔ curseurs).

## Notes de passation

> **2026-11-13, test manuel de l'utilisateur** (avec `back_shmup.ngp` / `back_samsho.ngp` : `back_eyecatcher_mslug.ngp` n'a aucun objet, l'étape 1 de la liste ci-dessous était donc mal choisie) : tout est bon sauf un signalement, « la copie à l'écriture d'une palette du fix partagée ne fonctionne que s'il y a moins de 16 palettes de fix ». Analyse : sur `back_samsho.ngp` (16 emplacements, ids distincts), seul l'emplacement 0 partage sa palette (id 8, aussi utilisée par des tuiles) et il est bien copié (« fix 0 ») ; les emplacements 1–15 ont chacun une palette utilisée par rien d'autre, modifiée sur place (voulu). Test ajouté : `EditingAFixPaletteSharedWithTilesCopiesItWhenTheSixteenSlotsAreDistinct`. En attente des étapes exactes de l'utilisateur si le comportement attendu est autre.

### T26 (branche `task/T26-palette-editor`) — terminé (vérification manuelle à faire)

**Livré**
- **Panneau « Palettes »** (`ViewModels/Palettes/PalettesPanelViewModel.cs`, `Views/Palettes/PalettesPanelView.axaml`, module `PalettesModule`, `PanelId = "palettes"`, bas, `Order = 10`, entre Code généré et Journal) :
  - section « Fix (0–15) » : les 16 emplacements dans l'ordre matériel (n° de la palette de la table, mention « partagée ») ;
  - section « Sprites » : palettes de la table utilisées par des tuiles **ou par rien** (celles utilisées seulement par le fix restent dans la section Fix), ordre de la table, avec « n tuiles · n objets · fix n » et les marques « doublon » / « inutilisée » ;
  - résumé « n palettes · n doublons · n inutilisées » ; boutons Fusionner les doublons, Supprimer les inutilisées, Importer…, Fix depuis une capture (liste des captures du jeu, `ICaptureLibrary`) ;
  - clic sur une palette : sélection et **mise en évidence** des objets qui l'utilisent dans la scène active (`SceneDocumentViewModel.Select(...)`, API existante de T23, sans modifier T23) ;
  - à droite : les 16 couleurs de la palette sélectionnée (clic = couleur éditée), le sélecteur, Copier la couleur / Copier la palette / Coller / Exporter…, et le **nuancier** des couleurs du projet (256 au plus ; clic = applique la couleur).
- **`NeoColorPicker`** (`Controls/NeoColorPicker/`, vue d'un `NeoColorPickerViewModel`) : curseurs R, G, B 0–31, case « Sombre », saisie `$xxxx` / `0x…` / `xxxx` appliquée par Entrée ou perte du focus (Échap rétablit ; texte invalide signalé puis restauré), aperçu RVB (conversion MAME de T01) et niveaux 8 bits. `ColorEdited` n'est levé que pour une action de l'utilisateur (pas par `Load`).
- **Annuler/rétablir** : tout passe par `IProjectSession.UndoStack`. Un glisser de curseur = une étape (clé de fusion par geste, renouvelée au changement de palette ou de couleur, après une saisie discrète ou après 1 s d'inactivité) ; saisie hexadécimale, case sombre, nuancier, collage = une étape chacun.
- **Mise à jour en direct** : la scène (T23) et le code généré (T27) se rafraîchissent déjà sur `DocumentChanged(Palettes)` ; le panneau se reconstruit sur Palettes/FixLayer/Objects/Scenes en conservant ses éléments et la sélection.
- **Texte ASM** (`PaletteText`) : couleur = `$7FFF` ; palette = `$0000, $7fff, …` (exactement ce qui suit `dc.w` dans le code généré) ; fichier = un bloc `AsmWriter` (`global`, `section text`, `Label_start:`, `dc.w`, `Label_end:`) ; lecture tolérante : opérandes des lignes `dc.w` si présentes (étiquettes, directives, commentaires `;` et `*` ignorés), sinon jetons séparés par virgules ou espaces ; 16 mots par palette.
- **Opérations** : fusion des doublons (tous les groupes en une étape ; la première palette de chaque groupe est gardée ; tuiles et emplacements du fix remappés par `MergePalettesCommand`) ; suppression des palettes inutilisées ; import des palettes du fix depuis une capture (même `ImportFixPalettesCommand` que la vue Captures, même confirmation si le jeu diffère) ; import d'un fichier ASM (ajoute seulement les palettes absentes, une étape, sélectionne la première) ; export de la palette sélectionnée en `.s`.
- **Cœur (ajout pur, nouveau fichier `src/NeoGeo.Core/Project/Commands/PaletteMaintenanceCommands.cs`)** : `SetPaletteCommand`, `SetFixPaletteCommand`, `RemovePalettesCommand` (refuse une palette référencée, sans modification), `PaletteMaintenance` (`FindDuplicateGroups`, `FindUnused`, `CreateMergeDuplicatesCommand`, `CreateRemoveUnusedCommand`). README §3 complété.
- **Tests** : `tests/NeoGeo.Core.Tests/Project/Commands/PaletteMaintenanceCommandTests.cs` (4) ; `tests/NeoSpritesWorkshop.App.Tests/Palettes/` (18) : aller-retour `$xxxx` ↔ curseurs sur les 65 536 mots, événements du sélecteur, texte invalide, aperçu ; texte de palette et fichier ASM aller-retour, commentaires et directives, erreurs ; panneau : listes et usages, édition → projet + **mot exact dans `AsmExporter.Export`** (`$c123`, bit sombre compris) + annuler/rétablir, glisser = une étape, emplacement du fix partagé, fusion (image de la scène et ASM identiques, nombre de palettes réduit, annulation), suppression des inutilisées, copier/coller, export puis import dans un autre projet, palettes du fix depuis une capture, mise en évidence et rafraîchissement de la scène ; vue headless dans la fenêtre principale. Solution : 1041 tests réussis, 1 ignoré.
- Chaînes `Palette_*` (anglais + français). Hors chemins possédés, seulement : `Strings*.resx`, `MainWindowTests.cs` (le panneau s'ajoute à la liste des panneaux du bas), README §3.

**Choix et écarts**
- **Palettes du fix partagées (« copie à l'écriture »)** : les emplacements du fix pointent vers des ids de la table, et un projet neuf met les 16 emplacements sur la palette 0 (utilisable aussi par des tuiles). Modifier un emplacement dont la palette est référencée ailleurs crée d'abord une copie (nommée `fix n`) réservée à cet emplacement (`EditFixPaletteCommand`, dans l'app, une seule étape d'annulation, fusionnable pendant un glisser) ; sinon la palette est modifiée sur place. Une palette de la section Sprites est modifiée partout où elle sert (tuiles et éventuels emplacements du fix), ce qui est le sens de la table.
- **Budget** : la fusion réduit le nombre de palettes de la **table** (résumé du panneau). Le budget matériel de la barre d'état (T23) et l'ASM (T12) comptent déjà les palettes **par valeur** : ils ne changent pas, ce qui garantit aussi un rendu et un code identiques.
- Un seul bouton Coller (1 mot → couleur éditée, 16 mots → palette entière, autre chose → message sans modification).
- Pas de renommage ni d'ajout manuel de palette (hors fiche).
- Intégration avec le fix (T25 non livré) : uniquement via `NeoProject.Fix` et les commandes. T25 pourra ouvrir le panneau et sélectionner un emplacement avec `PalettesPanelViewModel.SelectCommand.Execute(panel.FixPalettes[slot])`.

**Vérification manuelle (à faire par l'utilisateur)**
1. Ouvrir `tests/data/legacy/back_eyecatcher_mslug.ngp`, ouvrir sa scène, afficher l'onglet du bas « Palettes » : 16 palettes du fix, palettes de sprites avec leurs usages.
2. Cliquer une palette de sprites : les objets qui l'utilisent sont sélectionnés dans la scène.
3. Choisir une couleur, bouger un curseur : la scène et le code généré changent en direct ; Ctrl+Z annule tout le glisser d'un coup, Ctrl+Y le rétablit.
4. Saisir `$8123` puis Entrée : le code généré contient `$8123` ; décocher « Sombre » : le mot devient `$0123`.
5. Modifier une palette du fix (emplacement partagé) : seul cet emplacement change (le fix de la scène suit) et une palette `fix n` apparaît.
6. Copier une palette, en sélectionner une autre, Coller ; Exporter… puis Importer… le fichier `.s` dans un autre projet.
7. Créer un doublon (coller une palette sur une autre), puis « Fusionner les doublons » : le rendu ne change pas, le nombre de palettes baisse ; « Supprimer les inutilisées » si le résumé en indique.
8. « Fix depuis une capture » avec une capture du jeu : les 16 palettes du fix sont remplacées (une étape d'annulation).
9. Vérifier l'affichage en thème clair et sombre, en français et en anglais.
