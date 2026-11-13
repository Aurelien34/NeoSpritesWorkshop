# T27 — Vue Code généré

| Champ | Valeur |
|---|---|
| Statut | terminé (test manuel validé par l'utilisateur le 2026-11-13) |
| Dépend de | T12, T20 |
| Débloque | — |
| Parallélisable avec | T15, T22, T24 |
| Taille | S |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Views/Code/**`, `src/NeoSpritesWorkshop.App/ViewModels/Code/**`, `src/NeoSpritesWorkshop.App/Assets/Syntax/**`, `tests/NeoSpritesWorkshop.App.Tests/Code/**` |

## Objectif

Remplacer la fenêtre « Generated code » (`Assets/GeneratedCode.png`) et les cases à cocher de la fenêtre principale par un panneau intégré, toujours à jour. C'est le parcours P7 de `ux-spec.md`.

## Spécification

1. Panneau bas « Code généré » :
   - AvaloniaEdit en lecture seule, avec **coloration syntaxique 68000 / vasm Motorola** (définition xshd : directives vasm comme `global`, `section`, `dc.w`, `even`, `include`, `incbin` ; labels ; nombres `$hex` ; commentaires `;` et `*` en début de ligne) ;
   - repliement par bloc ; navigation vers un bloc depuis une liste déroulante.
2. Options (enregistrées dans `ExportSettings` du projet) :
   - scène à exporter, préfixe, cases des blocs ;
   - chemin de sortie, « Exporter à l'enregistrement du projet ».
3. Régénération automatique (avec un délai d'environ 300 ms) quand le projet change ; génération hors du thread UI.
4. Actions : Copier tout, Enregistrer sous, Exporter (vers le chemin mémorisé), Ouvrir le dossier.
5. Rappel des budgets et des diagnostics (par exemple : palettes > 240 ; l'export est alors possible, avec un avertissement).

## Critères d'acceptation

- [x] Le contenu affiché est identique à la sortie du CLI (T13) pour le même projet et les mêmes options.
- [x] Panneau fluide avec un fichier de plus de 5 000 lignes.

## Notes de passation

> **2026-11-13, plus tard** : vérification manuelle déroulée par l'utilisateur : tout est OK.
>
> **2026-11-13** : mergé dans `main` sans le test manuel (l'utilisateur ne pouvait pas tester ; décision de l'utilisateur). La liste de contrôle ci-dessous reste à dérouler.

**Fait** (branche `task/T27-code-view`, agent Sonnet 5.5, 2026-11-12) : toute la spécification.
- `dotnet build src/NeoSpritesWorkshop.sln -c Release` : 0 avertissement ; `dotnet format --verify-no-changes` propre sur les dossiers de T27 ; `dotnet test src/NeoSpritesWorkshop.sln` : 963 tests verts (Core 672, App 225 dont **29 nouveaux** dans `tests/NeoSpritesWorkshop.App.Tests/Code/`, Mame 48, Cli 18).
- L'application démarre (`dotnet run`, lancement de quelques secondes sans exception).

**Fichiers**
- `ViewModels/Code/CodeGeneration.cs` : `CodeSnapshot` (copie du projet par `ProjectSerializer.Serialize`, prise sur le thread UI) et `CodeGenerator.Generate` (désérialise la copie, `ProjectValidator` + `CheckLabels` + `SceneCompiler.Compile` + `AsmExporter.BuildBlocks` + `AsmWriter.ToText` : **même texte que `AsmExporter.Export`**, donc que le CLI à réglages égaux). Renvoie texte, blocs (étiquette, ligne de début/fin), diagnostics, budgets (sprites/380, palettes/(256 − base)) ou une erreur ; ne lève pas.
- `ViewModels/Code/CodeExportOptions.cs` : lecture/écriture des options dans le projet et `SetCodeExportOptionsCommand` (annulable, la frappe du préfixe ou du chemin fusionne en un pas).
- `ViewModels/Code/CodePanelViewModel.cs` : panneau bas « Code généré » (`Order = 0`, `PanelId = code.generated`), options, régénération différée (`Delay`, 300 ms) hors thread UI, commandes Copier tout / Enregistrer sous / Exporter / Parcourir / Ouvrir le dossier, navigation par bloc (`BlockNavigationRequested`), export à l'enregistrement. `ICodeFileService` (sélecteur de fichier, presse-papiers, ouverture de dossier) est remplaçable en test.
- `Views/Code/` : `CodeModule` (découvert automatiquement par le shell), `CodePanelView` (AvaloniaEdit en lecture seule, numéros de ligne, repliement par bloc, liste « Aller au bloc », budgets, liste des diagnostics), `CodeSupport.cs` (chargement des xshd, repliement, `CodeFileService`).
- `Assets/Syntax/Asm68k.dark.xshd` / `Asm68k.light.xshd` : coloration vasm Motorola (directives, `dc.w/b/l`, labels en colonne 0, nombres `$hex`/`%bin`/décimaux, registres, chaînes, commentaires `;` et `*` en début de ligne), une définition par thème (suit `ActualThemeVariant`).

**Comportement**
- Le panneau se régénère ~300 ms après tout changement du projet (`DocumentChanged`, ouverture, annulation) ; la copie du projet est faite sur le thread UI, la génération sur le pool ; la position de défilement est conservée.
- Budgets (« 81/380 sprites · 23/240 palettes », en orange si dépassés) et diagnostics (NSP0xx, NSE00x) sous le code. Un dépassement (palettes > 240…) n'empêche ni l'affichage ni l'export ; le message d'état indique alors le nombre de diagnostics à vérifier.
- Exporter : écrit dans le chemin mémorisé (relatif au fichier projet) en UTF-8 sans BOM (comme le CLI) ; sans chemin, demande où enregistrer et le mémorise. Enregistrer sous ne modifie pas le projet. Copier tout / Enregistrer sous / Exporter régénèrent depuis l'état courant (jamais un texte périmé).

**Écarts / choix à connaître**
- **Scène à exporter et « Exporter à l'enregistrement » n'ont pas de champ dans `ExportSettings`** (modèle T10, non modifié) : ils sont stockés dans `NeoProject.EditorState`, section `codeView` (`scene` = id, `exportOnSave`), en conservant les autres clés de l'état d'éditeur. Conséquences : propres au v2 (le v1 ne sait pas écrire `EditorState` : ces deux options sont perdues à l'enregistrement en v1, la scène par défaut est alors la première), ignorées par le CLI. Si l'on préfère de vrais champs (`export.scene`, `export.onSave`), c'est une évolution de T10/`ProjectSerializer` à décider.
- **Détection de l'enregistrement** : corrigé à la relecture (Opus) : `IProjectSession` expose désormais un événement `Saved`, levé par `ProjectSession.SaveAsync` après l'écriture (et même pour un projet v1 inchangé) ; le panneau s'y abonne. Seul écart hors chemins possédés : ces deux fichiers du shell (`Services/Project/IProjectSession.cs`, `ProjectSession.cs`).
- Les modifications d'options passent par la pile d'annulation du projet (donc marquent le projet modifié et s'annulent avec Ctrl+Z) : voulu, car elles sont enregistrées dans le projet.
- Sans projet ouvert ou sans scène, le panneau affiche un message à la place du code.

**Hors chemins possédés (minimal)**
- `src/NeoSpritesWorkshop.App/NeoSpritesWorkshop.App.csproj` : `PackageReference Avalonia.AvaloniaEdit` (version 12.0.0 déjà épinglée dans `Directory.Packages.props` par T00, pas de nouvelle dépendance) et `AvaloniaResource Include="Assets\Syntax\**"`.
- `Resources/Strings.resx` et `Strings.fr.resx` : 36 clés `Code_*` en bloc à la fin.
- `tests/NeoSpritesWorkshop.App.Tests/Shell/MainWindowTests.cs` : deux tests du shell supposaient que le Journal était le seul/premier onglet bas ; mis à jour pour l'onglet « Code généré » (Order 0) devant les autres.
- Le style AvaloniaEdit est inclus par la vue elle-même (`UserControl.Styles`), `App.axaml` n'est pas modifié.

**Points ouverts**
- Pas de contrôle visuel humain du rendu (thème clair, français, hauteur du panneau bas avec 300 px d'options à gauche) : voir la liste ci-dessous.
- Hauteur du panneau bas : la colonne d'options défile si le panneau est bas.
- Pas de recherche dans le code (Ctrl+F d'AvaloniaEdit non installé), non demandé.
- README §3 non modifié (API interne de l'app).

**Vérification manuelle suggérée** (`dotnet run --project src/NeoSpritesWorkshop.App`)
1. Ouvrir un `.ngp` (p. ex. `tests/data/legacy/back_shmup.ngp`) : l'onglet bas « Code généré » affiche l'assembleur coloré ; vérifier lisibilité en thème sombre et clair (Paramètres).
2. Plier/déplier un bloc par la marge ; choisir un bloc dans « Aller au bloc… ».
3. Changer le préfixe, décocher des blocs : le code suit après un court délai ; Ctrl+Z annule.
4. Exporter (choisir un chemin), comparer avec `neosprites codegen <projet> <sortie.s>` pour le même préfixe ; Copier tout, Enregistrer sous, Ouvrir le dossier.
5. Cocher « Exporter à l'enregistrement », modifier le projet, Ctrl+S : le fichier est réécrit.
