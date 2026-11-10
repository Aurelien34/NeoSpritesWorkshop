# T10 — Modèle de projet v2 + sérialisation + undo/redo

| Champ | Valeur |
|---|---|
| Statut | en cours (T10a terminé, T10b à faire) |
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
- [ ] Tests : chaque commande, faite puis annulée, restaure l'état exact ; fusion des déplacements.
- [x] `project-format-v2.md` est passé de « brouillon » à « v2 figé ».
- [x] `ngp-v2-migration-for-scripts.md` (correspondance des champs et lecteur Python) est aligné sur le schéma figé, et le lecteur Python a été testé sur un fichier v2 produit par le sérialiseur.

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

### Reste à faire : T10b
- Point 4 : `ICommand` du document (`Do`/`Undo`, fusion des commandes consécutives de même nature, p. ex. déplacement par glisser), `UndoStack` (limite configurable, indicateur « modifié depuis la sauvegarde ») et les commandes de base : ajouter/supprimer/déplacer/réordonner des objets, propriétés d'objet ou de colonne, cellule ou zone du fix, couleur, ajout de palette, fusion de palettes (avec remappage des références). Chaque commande appelle `NeoProject.NotifyChanged` pour les parties non auto-notifiées. Critère d'acceptation : chaque commande faite puis annulée restaure l'état exact (comparer `ProjectSerializer.Serialize` avant/après) ; fusion des déplacements.
- Point 3bis : remplacer `StubProjectSession` (`src/NeoSpritesWorkshop.App/Services/Project/`) par une session réelle sur `ProjectSerializer` et changer le dialogue de `MainWindowViewModel.SaveAsync` en Enregistrer (v1 par défaut si `FileFormat == V1`) / Convertir en v2… / Annuler, avec avertissement issu de `ILegacyExporter.GetDataLoss`. Tant que T07 n'est pas livré, pas d'importeur/exporteur v1 : l'app doit signaler proprement l'impossibilité (exceptions `ProjectFormatException` / `InvalidOperationException`).

**Relecture avant fusion (Opus, session principale)** — corrigé directement sur la branche :
- `ProjectSerializer.Load` : une entrée `null` dans `palettes`, `scenes`, `objects`, `columns`, `tiles` ou une ligne `cells` levait une `NullReferenceException` ; c'est maintenant une `ProjectFormatException` (tests `ProjectReviewFixTests`).
- `PaletteTable.NextId` : les ids ne sont plus réutilisés après la suppression de l'id le plus haut (compteur monotone), pour qu'une référence orpheline ne pointe jamais silencieusement vers une nouvelle palette (important pour l'annuler/rétablir de T10b).

**À traiter par T10b** (relevé à la relecture) :
- L'app (`MainWindowViewModel.OpenProjectFileAsync`) n'intercepte que `IOException`, `UnauthorizedAccessException`, `InvalidDataException`, `NotSupportedException` et `FormatException` : ajouter `ProjectFormatException` (qui n'hérite pas de `FormatException`), sinon un fichier invalide fait planter l'application. Afficher le message clair de l'exception (version future comprise).
- La vérification NSP001 (id de palette en double) est inatteignable car `PaletteTable.Insert` refuse les doublons : sans gravité, à garder ou retirer.
- La comparaison de chemins pour le `.v1.bak` est insensible à la casse sur tous les OS ; à rendre sensible à la casse sous Linux si nécessaire.
