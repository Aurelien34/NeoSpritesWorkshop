# T10 — Modèle de projet v2 + sérialisation + undo/redo

| Champ | Valeur |
|---|---|
| Statut | à faire |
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

- [ ] Tests : sérialisation puis désérialisation identiques ; JSON lisible (exemple commité dans `tests/data/v2/`) ; version future refusée proprement.
- [ ] Tests : chaque commande, faite puis annulée, restaure l'état exact ; fusion des déplacements.
- [ ] `project-format-v2.md` est passé de « brouillon » à « v2 figé ».
- [ ] `ngp-v2-migration-for-scripts.md` (correspondance des champs et lecteur Python) est aligné sur le schéma figé, et le lecteur Python a été testé sur un fichier v2 produit par le sérialiseur.

## Notes de passation

_(à remplir par l'agent)_
