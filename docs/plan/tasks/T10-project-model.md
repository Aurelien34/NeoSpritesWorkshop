# T10 — Modèle de projet v2 + sérialisation + undo/redo

| Champ | Valeur |
|---|---|
| Statut | terminé |
| Dépend de | T01 |
| Débloque | T07, T11, T12, T23, T25, T26 |
| Parallélisable avec | T03, T05, T21 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Core/Project/**` (sauf `Legacy/`), `tests/NeoGeo.Core.Tests/Project/**` (sauf `Legacy/`), `docs/plan/reference/project-format-v2.md` |

## Objectif

Définir le modèle du document édité par l'application, sa persistance au format v2 et l'infrastructure d'annulation/rétablissement.

## Contexte à lire

`reference/project-format-v2.md` (à finaliser), README §3 (contrats).

## Spécification

1. Modèle : `NeoProject`, `PaletteTable` (ids stables, recherche par valeur, comptage d'utilisation), `FixLayer` (40×32, source, 16 palettes), `Scene`, `SpriteObject`, `SpriteColumn`, `SpriteTileRef`, `ExportSettings`.
   - Modèle **observable** pour l'UI sans dépendre d'Avalonia : `INotifyPropertyChanged` et collections observables (BCL uniquement), ou événements de modification à gros grain. Choisir et documenter ; recommandation : événements de modification du document (`DocumentChanged` avec la portée du changement) plutôt qu'un INPC partout, pour garder le cœur simple et performant.
2. Validation (`ProjectValidator`) : invariants de `project-format-v2.md` §3, budgets (sprites matériels ≤ 380, palettes de sprites uniques ≤ 240), références de palettes valides. Elle renvoie une liste de diagnostics (erreur ou avertissement).
3. `ProjectSerializer` :
   - `Load(path)` détecte le format : zlib → décompresser puis inspecter ; JSON avec `"format":"neosprites-project"` → v2 ; JSON PascalCase sans `format` → v1, délégué à un `ILegacyImporter` enregistré (implémenté par T07) ;
   - `Save(project, path)` : JSON indenté stable (ordre des propriétés fixe, cellules du fix en chaînes hexadécimales), écriture atomique, `.v1.bak` lors de la première sauvegarde d'un fichier v1.
   - `System.Text.Json` avec **source generators** (compatible trimming/AOT).
3bis. **Format conservé à l'enregistrement** (README D10, décision de l'utilisateur) : le document mémorise son format d'origine. Un projet ouvert en v1 est réenregistré en v1 au même chemin (via `LegacyProjectExporter`, T07), avec `.v1.bak` avant la première réécriture ; la conversion en v2 est explicite. Remplacer en conséquence `StubProjectSession` dans l'app (`src/NeoSpritesWorkshop.App/Services/Project/`) et le dialogue d'enregistrement de `MainWindowViewModel.SaveAsync` (aujourd'hui : v2 / v2 + copie v1 / annuler) par : Enregistrer (v1, défaut) / Convertir en v2… / Annuler, avec un avertissement si des données v2 seraient perdues.
4. Undo/redo : `ICommand` du document (`Do`/`Undo`, fusion des commandes consécutives de même nature, comme un glisser-déplacer), `UndoStack` avec limite configurable, indicateur « modifié depuis la sauvegarde ». Fournir les commandes de base : ajouter/supprimer/déplacer/réordonner des objets, modifier les propriétés d'un objet ou d'une colonne, modifier une cellule ou une zone du fix, modifier une couleur, ajouter une palette, fusionner des palettes.

## Critères d'acceptation

- [x] Tests : sérialisation puis désérialisation identiques ; JSON lisible (exemple commité dans `tests/data/v2/`) ; version future refusée proprement.
- [x] Tests : chaque commande, faite puis annulée, restaure l'état exact ; fusion des déplacements.
- [x] `project-format-v2.md` est passé de « brouillon » à « v2 figé ».
- [x] `ngp-v2-migration-for-scripts.md` (correspondance des champs et lecteur Python) est aligné sur le schéma figé, et le lecteur Python a été testé sur un fichier v2 produit par le sérialiseur.
- [x] Point 3bis (T10c) : session réelle dans l'app ; un fichier ouvert en v1 est réenregistré en v1 au même endroit (identique à l'octet s'il n'a pas changé) ; « Convertir en v2… » explicite (menu et dialogue d'enregistrement) avec `.v1.bak` ; « Enregistrer sous » au choix v1 ou v2 ; avertissement listant les pertes v1 ; diagnostics de chargement affichés ; ligne de commande de l'ancien outil conservée. Tests headless.

## Notes de passation

### T10a (branche `task/T10a-project-model`) — terminé

**Livré** (points 1, 2, 3 de la spécification, sans 3bis ni 4) :
- Modèle dans `src/NeoGeo.Core/Project/` : `NeoProject`, `PaletteTable`/`PaletteEntry` (ids stables jamais réattribués tant qu'un id supérieur existe, `TryFind`/`GetOrAdd` par valeur, `Insert` à id explicite pour le chargement et l'annulation), `FixLayer` (40 × 32 mots `pal<<12|tile`, source, 16 ids de palettes), `Scene`, `SpriteObject` (+ `SpriteSource` = `source.sprite`/`capture`, `Clone`), `SpriteColumn`, `SpriteTileRef`, `AutoAnim`, `ExportSettings`. `NeoProject.CreateNew()` crée un document valide (palette noire id 0, une scène) ; le constructeur nu sert aux chargeurs. `CountPaletteUsages()` compte tuiles + emplacements du fix.
- **Observation (choix)** : événement à gros grain `NeoProject.DocumentChanged(Scope [Flags] : Metadata/Palettes/FixLayer/Scenes/Objects/Export, Target)`. `PaletteTable`, `FixLayer` et `GameCode` notifient seuls ; les listes `Scenes`/`Objects`/`Columns`/`Tiles` et `Export` sont de simples `List<T>`/POCO : le code qui les modifie (les commandes de T10b) appelle `NotifyChanged`. Pas d'INPC dans le cœur.
- Format d'origine mémorisé : `NeoProject.FileFormat` (`New`/`V1`/`V2`) + `FilePath` ; `LegacyState` (objet opaque) réservé à T07 pour passer des infos de l'import à l'export v1.
- `ProjectValidator.Validate` → `List<ProjectDiagnostic>` (codes NSP001–NSP015 documentés dans `project-format-v2.md` §3 ; budgets par scène : 380 sprites matériels, `256 − spritePaletteBase` palettes distinctes par valeur).
- `ProjectSerializer` (instance) : `Load(path | bytes)` détecte zlib/BOM puis v2 (`format`) ou v1 (`Sprites`/`GameCode`, délégué à `ILegacyImporter`, sinon `ProjectFormatException`) ; version future refusée (`IsFutureVersion`, message explicite). `Save(project, path, format?)` : défaut v1 si le document vient d'un v1 (via `ILegacyExporter`, sinon `InvalidOperationException`), v2 sinon ; écriture atomique (temp + `File.Move`) ; copie `.v1.bak` avant la première réécriture du fichier v1 d'origine (en v1 ou en conversion v2 au même chemin), jamais écrasée ; met à jour `FilePath`/`FileFormat`. `Serialize`/`Deserialize` statiques (v2 seul). DTO + `ProjectJsonContext` (source generator System.Text.Json), puis mise en page maison `JsonLayout` (2 espaces, LF, objets/tableaux simples ≤ 160 car. sur une ligne : une tuile par ligne, une palette par ligne). Champs racine inconnus et `editor` conservés.
- Points d'extension T07 : `ILegacyImporter.Import(utf8Json, LegacyImportContext(SourcePath, WasCompressed), diagnostics)`, `ILegacyExporter.GetDataLoss(project)` (pour l'avertissement avant enregistrement v1) et `Export(project, stream, diagnostics)`. Testés avec des bouchons. T07 crée ses implémentations dans `Project/Legacy/` et les passe au constructeur de `ProjectSerializer` (prévoir une fabrique par défaut, p. ex. `ProjectSerializer.CreateDefault()`, utilisée par l'app et le CLI).
- Docs : `project-format-v2.md` figé (mise en page, défauts, erreurs de structure, codes de diagnostic) ; exemple synthétique `tests/data/v2/example.ngp` (test de non-régression : régénérer avec `NSW_UPDATE_BASELINES=1`) ; `ngp-v2-migration-for-scripts.md` aligné (`source` peut être absent → `o.get("source")`, correspondance des lignes du fix) ; lecteur Python (§3) testé sous Python 3.14 sur l'exemple, clair et zlib, et refus de `version: 3` : OK. README §3 mis à jour.
- Tests : `tests/NeoGeo.Core.Tests/Project/` (modèle, validateur, sérialiseur, hooks v1 avec bouchons, `.v1.bak`).

**Écarts** :
- `ProjectSerializer` est une classe d'instance (et non statique comme dans l'ancien contrat) pour recevoir importeur/exporteur ; `Load` renvoie `ProjectLoadResult` (projet + diagnostics) ; `Save` prend un format facultatif et renvoie les diagnostics.
- `Scene.AutoAnimSpeed` + `AutoAnimEnabled` (au lieu d'un seul entier) ; `SpriteTileRef.PaletteId` ; `Scene.Backdrop`, `SpriteObject.Hidden/Locked/Source/Id` ajoutés selon le schéma.
- Dans le fichier, `source`, `backdrop` et `editor` sont **omis** quand ils sont absents (et non écrits `null`).
- Le validateur compte les budgets **par scène** (hypothèse : une scène = un export). À revoir par T12 si l'export regroupe plusieurs scènes.

### Prévu pour T10c (point 3bis, après la fusion de T07) — fait, voir « T10c » ci-dessous
- Point 3bis : remplacer `StubProjectSession` (`src/NeoSpritesWorkshop.App/Services/Project/`) par une session réelle sur `ProjectSerializer` et changer le dialogue de `MainWindowViewModel.SaveAsync` en Enregistrer (v1 par défaut si `FileFormat == V1`) / Convertir en v2… / Annuler, avec avertissement issu de `ILegacyExporter.GetDataLoss`. Tant que T07 n'est pas livré, pas d'importeur/exporteur v1 : l'app doit signaler proprement l'impossibilité (exceptions `ProjectFormatException` / `InvalidOperationException`).

**Relecture avant fusion (Opus, session principale)** — corrigé directement sur la branche :
- `ProjectSerializer.Load` : une entrée `null` dans `palettes`, `scenes`, `objects`, `columns`, `tiles` ou une ligne `cells` levait une `NullReferenceException` ; c'est maintenant une `ProjectFormatException` (tests `ProjectReviewFixTests`).
- `PaletteTable.NextId` : les ids ne sont plus réutilisés après la suppression de l'id le plus haut (compteur monotone), pour qu'une référence orpheline ne pointe jamais silencieusement vers une nouvelle palette (important pour l'annuler/rétablir de T10b).

**À traiter par T10b** (relevé à la relecture) :
- L'app (`MainWindowViewModel.OpenProjectFileAsync`) n'intercepte que `IOException`, `UnauthorizedAccessException`, `InvalidDataException`, `NotSupportedException` et `FormatException` : ajouter `ProjectFormatException` (qui n'hérite pas de `FormatException`), sinon un fichier invalide fait planter l'application. Afficher le message clair de l'exception (version future comprise).
- La vérification NSP001 (id de palette en double) est inatteignable car `PaletteTable.Insert` refuse les doublons : sans gravité, à garder ou retirer.
- La comparaison de chemins pour le `.v1.bak` est insensible à la casse sur tous les OS ; à rendre sensible à la casse sous Linux si nécessaire.

### T10b (branche `task/T10b-undo-redo`) — à valider

**Livré** (point 4 de la spécification et points « À traiter par T10b » ; le point 3bis est reporté à T10c) :
- `src/NeoGeo.Core/Project/Commands/` (espace de noms `NeoGeo.Core.Project.Commands`) :
  - `IDocumentCommand` (`Description`, `Do(project)`, `Undo(project)`, `TryMerge(next)`), nommé ainsi pour ne pas entrer en conflit avec `System.Windows.Input.ICommand`. Contrat : `Do` valide ses arguments avant de modifier (une exception laisse le document intact) et sert aussi au rétablissement ; les scènes et objets sont référencés par instance (l'annulation restaure les mêmes instances), les colonnes et tuiles par index.
  - `DocumentCommand` (classe de base) : **fusion opt-in** par `MergeKey` (même type + même clé non nulle + mêmes cibles). L'UI crée une clé par geste (`new object()` au début d'un glisser, d'un réglage au curseur, d'un trait de pinceau) ; sans clé, jamais de fusion. Choix fait pour que deux gestes distincts (deux glissers, renommer puis masquer) restent deux annulations.
  - `UndoStack` : `Execute`/`Undo`/`Redo` (renvoient `false` si rien à faire), `Limit` (défaut 200, ≥ 1, les plus anciennes commandes sont abandonnées), `IsModified` par position du point de sauvegarde (`MarkSaved`), qui devient inatteignable si l'historique est tronqué, si la branche de rétablissement qui le contient est abandonnée, ou si `Clear` est appelé sur un document modifié. La fusion ne franchit jamais le point de sauvegarde. Implémente `INotifyPropertyChanged` (BCL) + événement `Changed`, pour un adaptateur trivial vers `IUndoStack` de l'app.
  - Commandes : `AddObjectsCommand`, `RemoveObjectsCommand` (non contiguës, positions restaurées), `MoveObjectsCommand` (décalage dx/dy, fusionnable), `ReorderObjectsCommand` (permutation + fabrique `MoveTo`), `SetObjectPropertiesCommand` (`SpriteObjectProperties` : nom, X, Y, shrinkV, hidden, locked, source), `SetColumnsCommand` (+ `ForColumn` : shrinkH, tuiles, palettes, flips, ajout/suppression de colonnes), `SetFixCellsCommand` (`Cell`/`Area`/`Fill`, une seule notification, fusion = trait de pinceau), `SetColorCommand` (fusion par palette), `AddPaletteCommand` (même id au rétablissement, `PaletteId` exposé), `MergePalettesCommand` (remappe tuiles de toutes les scènes et emplacements du fix vers la cible, supprime les sources ; l'annulation restaure ids, positions et références), `CompositeCommand` (groupe ; annule les commandes déjà faites si l'une échoue). Les commandes appellent `NeoProject.NotifyChanged(Objects, scène ou objet)` pour les parties non auto-notifiées.
- Tests (`tests/NeoGeo.Core.Tests/Project/Commands/`) : chaque commande faite/annulée/rétablie comparée via `ProjectSerializer.Serialize`, longue séquence mixte annulée puis rétablie pas à pas, fusions (déplacements, propriétés, colonnes, couleurs, pinceau du fix) et non-fusions, point de sauvegarde, limite, `Clear`, notifications.
- **App (changement minimal hors chemins possédés)** : `MainWindowViewModel.OpenProjectFileAsync` intercepte aussi `ProjectFormatException` et affiche son message (version future comprise). Test `ProjectOpenErrorTests` (session bouchon qui passe par le vrai `ProjectSerializer`) ; `ShellTestHost` accepte un paramètre `configureServices` pour remplacer des services.
- `JsonLayout.cs` : espaces corrigés pour `dotnet format` (aucun changement de comportement).
- Décisions sur les points relevés : **NSP001 conservé** (défensif, il fait partie du format figé ; commentaire dans `ProjectValidator`). **Comparaison des chemins du `.v1.bak`** : `ProjectSerializer.PathComparison`, insensible à la casse sous Windows et macOS, sensible ailleurs (Linux) ; test associé.
- README §3 : contrats `IDocumentCommand`/`DocumentCommand`/`UndoStack`/commandes et `PathComparison` ajoutés.

**Écarts** :
- `UndoStack.Undo/Redo` renvoient `bool` (l'interface `IUndoStack` de l'app a `void`) : l'adaptateur de T10c s'en charge.
- Pas de commandes pour les propriétés de scène, les réglages d'export, la suppression de palette ni les emplacements de palettes du fix (hors liste de la fiche) : à ajouter par T23/T25/T26/T27 sur le même modèle.
- Un document neuf est « non modifié » pour l'`UndoStack` ; la session (T10c) décide s'il faut le traiter comme modifié tant qu'il n'a pas de fichier.

**Points ouverts** :
- `dotnet format --verify-no-changes` signale encore des espaces dans `src/NeoGeo.Core/Graphics/NeoColor.cs` (T01, hors chemins possédés), non corrigés.

**Relecture T10b avant fusion (Opus, session principale)** : pile d'annulation (marque d'enregistrement face aux fusions, à la coupe et à l'abandon du rétablissement), annulation exacte des commandes (dont la fusion de palettes, réinsérée à positions et ids d'origine) vérifiées ; rien à corriger. Espacement de `NeoColor.cs` (T01) corrigé sur `main` au passage.

### T10c (branche `task/T10c-project-session`) — à valider

**Livré** (point 3bis ; chemins `src/NeoSpritesWorkshop.App/**` et `tests/NeoSpritesWorkshop.App.Tests/**` uniquement, aucun changement dans le cœur) :
- `StubProjectSession` supprimé, remplacé par `Services/Project/ProjectSession.cs` : `ProjectSerializer` de `DefaultProjectSerializer.Create()` (singleton DI) et une `UndoStack` du cœur par document, exposée par l'adaptateur `ProjectUndoStack` (`IUndoStack` : `Execute(IDocumentCommand)`, `Undo()`/`Redo()` → `bool`, `IsModified`). Chargement et enregistrement synchrones sur le thread UI (fichiers petits ; le document ne doit pas changer pendant la sérialisation).
- **Contrat `IProjectSession` revu** (propre à l'app, absent de README §3) : `Project` est maintenant le `NeoProject` du cœur (le record `ProjectInfo` disparaît), `ProjectName` (nom du fichier sans extension, ou « Sans titre »), `GameTitle` (connu seulement à la création ; sinon on affiche `GameCode`), `FileFormat` = `NeoGeo.Core.Project.ProjectFileFormat` (`New`/`V1`/`V2`, l'énumération de l'app disparaît), `OpenAsync` renvoie les diagnostics de chargement, `GetV1DataLoss()`, `SaveAsync(path, format?)` (défaut : v1 pour un document v1, v2 sinon) renvoie les diagnostics d'export. `ExportV1Async` supprimé : l'export v1 passe par « Enregistrer sous » en v1. `IDialogService.AskAsync` prend une gravité facultative (icône d'avertissement).
- **Indicateur « modifié »** = `UndoStack.IsModified`. **Décision** : un projet neuf non édité n'est **pas** modifié (rien à perdre : pas de confirmation à la fermeture, pas de « • » dans le titre) ; il le devient à la première commande. Le test du shell qui supposait l'inverse a été adapté.
- **Enregistrer (Ctrl+S)** :
  - document v1 : dialogue « Enregistrer (v1) » (défaut, Entrée) / « Convertir en v2… » / « Annuler », avec la liste de `GetDataLoss` (avertissement) quand l'enregistrement v1 perdrait des données. Le dialogue est affiché à **chaque** Ctrl+S d'un document v1 (lecture littérale de la fiche ; voir points ouverts) ;
  - document v2 : enregistrement en place sans question ; projet jamais enregistré : choix du chemin, v2.
  - **Fichier v1 inchangé laissé tel quel** : si le JSON v1 produit est identique à celui du fichier (comparé après décompression), la session n'écrit rien (ni fichier ni `.v1.bak`). Raison : le flux zlib de l'ancien outil (zlib de .NET 8) n'est pas reproductible à l'octet par le runtime actuel (zlib-ng) — le JSON l'est (T07) ; sans cela, un simple Ctrl+S produisait un changement binaire dans le dépôt de NeoBubbleMan. Après une vraie modification, le fichier est réécrit en v1 et l'original copié en `.v1.bak` (par le sérialiseur, une seule fois).
- **Convertir en v2…** : commande du menu Fichier (active pour un document v1) et bouton du dialogue d'enregistrement ; ouvre le sélecteur d'enregistrement sur le fichier courant. Même chemin → le sérialiseur garde l'original en `.v1.bak` ; autre chemin → le fichier v1 n'est pas touché.
- **Enregistrer sous** : question du format (« v2 (format actuel) » / « v1 (ancien format) » / « Annuler »), le format du document en premier (défaut), avec la liste des pertes v1 ; puis le sélecteur.
- **Ouverture** : `ProjectFormatException` (fichier invalide, zlib corrompu, version future) → message clair, projet courant conservé ; diagnostics d'import de gravité ≥ avertissement affichés dans une boîte (12 lignes au plus, la suite renvoie au Journal), les « info » vont seulement au Journal.
- Ligne de commande de l'ancien outil (`<dossier MAME> [projet.ngp]`) inchangée ; le fichier v1 passé en argument est réellement importé (test).
- Chaînes : nouvelles clés anglais + français (`Project_Untitled`, `Command_ConvertToV2`, `Dialog_ConvertToV2_Title`, `SaveV1_*`, `SaveAs_*`, `Load_*`) ; `SaveV1_SaveV2`, `SaveV1_SaveV2AndExportV1`, `Dialog_ExportV1_Title` supprimées ; `Explorer_FormatV1` dit maintenant « réenregistré en v1 ».
- Tests (`tests/NeoSpritesWorkshop.App.Tests/Project/`, `Shell/`) : ouvrir v1 → enregistrer → v1 en place (inchangé : octets identiques, pas de `.bak`) ; modification annulée puis enregistrée → fichier intact ; indicateur modifié via la pile (titre, confirmation, point de sauvegarde) ; avertissement de perte (nom de palette, NSL201) puis annulation ; conversion v2 en place avec `.v1.bak` et vers un autre fichier ; « Enregistrer sous » v1/v2 dans les deux sens ; nouveau projet → v2 ; avertissements d'import affichés ; fichiers invalide/futur/zlib corrompu → message ; `RequiresLegacyData` : les 4 exemples (copiés dans un dossier temporaire) réenregistrés identiques à l'octet, puis réécrits en v1 avec `.v1.bak` après une modification. App.Tests : 56 (1 sauté sans `NSW_EXAMPLES_DIR`).

**Points ouverts** :
- UX : faut-il afficher le dialogue v1 à **chaque** Ctrl+S, ou seulement au premier enregistrement de la session / quand il y a des pertes ? Choix actuel : à chaque fois (Entrée = Enregistrer en v1).
- La fiche T20 mentionne encore `StubProjectSession` et `ProjectInfo` dans ses notes (historique, non modifiée).

**Relecture T10c avant fusion (Opus, session principale, courte)** : build propre, 274 tests verts avec `NSW_EXAMPLES_DIR`. Écart accepté : un fichier v1 inchangé n'est pas réécrit (comparaison du JSON décompressé avec le fichier sur disque), car le flux zlib de l'ancien outil n'est pas reproductible à l'octet ; évite un faux changement binaire dans NeoBubbleMan. **Décision de l'utilisateur (2026-11-11)** : le dialogue v1 n'est posé qu'à la première sauvegarde du document dans la session (par document et par fichier) ; il propose Enregistrer (v1) / Convertir en v2… / Enregistrer sous… / Annuler. Choix ajouté par la session principale : il est reposé si l'enregistrement perdrait des données qui n'étaient pas listées lors de la confirmation. « Enregistrer sous… » (menu ou bouton du dialogue) repose toujours la question v1/v2. Tests : `SaveFlowTests.V1SaveIsConfirmedOnlyOnceUnlessNewDataLossAppears`, `SaveAsFromTheV1PromptAsksTheFormatAgain`.
