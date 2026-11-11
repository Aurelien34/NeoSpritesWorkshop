# T08 — Plugin Lua de capture + lecteur `.nscap`

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T08-capture-plugin) |
| Dépend de | T02, T05 |
| Débloque | T09, T14 |
| Parallélisable avec | T04, T06, T07, T11 |
| Taille | M |
| Fichiers possédés | `mame/plugins/nsworkshop/**`, `src/NeoGeo.Core/Capture/**`, `tests/NeoGeo.Core.Tests/Capture/**`, `docs/plan/reference/capture-format.md` |

## Objectif

Remplacer la lecture fragile des savestates par un plugin MAME qui écrit l'état vidéo dans un format stable, et par un lecteur C# de ce format.

## Contexte à lire

- `reference/capture-format.md` (contrat à **figer** dans cette tâche).
- Notes de passation de T02 (appels Lua exacts, mesures).
- Documentation MAME sur les plugins Lua (version notée par T02).

## Spécification

### Plugin (`mame/plugins/nsworkshop/`)
1. `plugin.json` (nom `nsworkshop`, décidé par l'utilisateur : ne jamais réutiliser `neosprites`, cf. `capture-format.md` §0 et §6 ; type `plugin`) et `init.lua` structuré (modules séparés si utile : `capture.lua`, `commands.lua`, `romdump.lua`).
2. Ne s'active que pour les drivers NeoGeo, en détectant la présence de `:spritegen`.
3. Commandes `capture`, `dumpRoms`, `pause`, `resume` (`inject` est réservée à T15), par sondage de `command.json` ; écriture de `status.json`.
4. Raccourci clavier configurable : `KEYCODE_BACKSLASH` par défaut (touche « * » en AZERTY, choix de l'utilisateur), surchargeable par `NEOSPRITES_CAPTURE_KEY` et entrée dans le menu des plugins : « Capture frame ».
5. Écriture atomique (`.tmp` puis renommage), nommage `<jeu>_<horodatage>_<frame>.nscap`.
6. Chunk `SNAP` facultatif (PNG de l'écran) si l'API le permet proprement.
7. `dumpRoms` : écrit le cache ROM avec son manifeste et signale l'avancement dans `status.json`.

### Lecteur C# (`NeoGeo.Core/Capture/`)
1. `CaptureFile.Read(Stream) → Capture { Meta, VideoState, byte[]? SnapshotPng }`, qui valide le magic, la version, les tailles de chunks, et ignore les chunks inconnus.
2. `CaptureFile.Write(Capture, Stream)` (utile aux tests et à des outils).
3. Messages d'erreur explicites (fichier tronqué, version non supportée…).

## Critères d'acceptation

- [ ] Tests C# : écriture puis lecture, fichiers corrompus ou tronqués, chunk inconnu ignoré.
- [ ] Test manuel avec l'utilisateur : dans MAME, la touche « * » produit un `.nscap` lisible, et `dumpRoms` produit un cache que T04 sait relire.
- [ ] `capture-format.md` est marqué « figé v1 ».

## Notes de passation

_(à remplir par l'agent)_
