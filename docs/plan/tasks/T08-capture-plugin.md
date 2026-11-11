# T08 — Plugin Lua de capture + lecteur `.nscap`

| Champ | Valeur |
|---|---|
| Statut | à valider |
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

- [x] Tests C# : écriture puis lecture, fichiers corrompus ou tronqués, chunk inconnu ignoré.
- [x] Test manuel avec l'utilisateur (procédure ci-dessous ; la partie commandes est déjà couverte par un test automatisé MAME) : dans MAME, la touche « * » produit un `.nscap` lisible, et `dumpRoms` produit un cache que T04 sait relire.
- [x] `capture-format.md` est marqué « figé v1 ».

## Notes de passation

### Ce qui a été fait (branche `task/T08-capture-plugin`)

- **Plugin** `mame/plugins/nsworkshop/` : `plugin.json`, `init.lua` (activation si `:spritegen`, notificateurs, raccourci, menu, commandes, `status.json`), `capture.lua` (lecture par éléments de sauvegarde, écriture `.nscap`), `romdump.lua` (dump en coroutine, un bloc de 8 Mio par frame d'interface), `exchange.lua` (`command.json` / `status.json`), `json.lua` (encodeur/décodeur indépendant de la locale), `fs.lua` (mkdir récursif, écriture atomique `.tmp` + renommage). Repris du prototype de T02, nettoyé (plus de test d'injection ni de chronométrage `read_u32`).
  - Raccourci `KEYCODE_BACKSLASH` (« * » AZERTY) ou `NEOSPRITES_CAPTURE_KEY` ; menu « Plugin Options > NeoSprites Workshop » : **Capture frame**, **Dump ROM regions**, dossier d'échange, dernière capture ; message MAME (`popmessage`) après une capture par touche ou menu.
  - Capture mise en file puis faite dans le notificateur de fin de frame (repli dans `register_frame_done` après 5 frames d'interface) ; `SNAP` par `screen:snapshot` vers un fichier temporaire relu puis supprimé.
  - `dumpRoms` écrit **`<racine>/<jeu>/manifest.json` + `<région>.bin`**, exactement le format lu par `RegionCacheRomSource` (manifeste supprimé d'abord, écrit en dernier ; `file`, `size`, `tag` par région). Racine : `args.cacheDir`, sinon `NEOSPRITES_ROM_CACHE_DIR`, sinon `<exchange>/roms`.
- **Lecteur C#** `src/NeoGeo.Core/Capture/` : `CaptureFile` (`Read(path|Stream|span)`, `Write(Stream|path)` atomique, `GetFileName`), `FrameCapture`, `CaptureMeta`, `CaptureChunk`, `CaptureFormatException` (`FileVersion`, `IsFutureVersion`). Validation stricte (magic, version, chunks tronqués, identifiant non imprimable, doublons, octets en trop, tailles VRAM/PALR, JSON et bornes) ; chunks inconnus ignorés et conservés (`ExtraChunks`).
- **Tests** `tests/NeoGeo.Core.Tests/Capture/` (35) : aller-retour, fichier octet pour octet comme le plugin, toutes les troncatures, corruption, chunks inconnus, JSON minimal ; cache écrit comme le plugin relu par `RegionCacheRomSource` (avec/sans S-ROM, dump interrompu sans manifeste) ; **test de bout en bout `MamePluginTests` (`RequiresRoms` + `NSW_MAME_DIR`)** : lance MAME 0.276 sans interface sur `pbobblen` avec le plugin du dépôt (`-noreadconfig`, dossier temporaire), pilote `capture` → `dumpRoms` (avec `cacheDir`) → `exit` par `command.json`, relit le `.nscap` par `CaptureFile` et le cache par `RegionCacheRomSource`, et compare le cache à `ZipRomSource` (tuiles identiques). ≈ 2,5 s.
- Vérification manuelle faite par l'agent : capture de `pbobblen` à la frame 2939 rendue par `neosprites render` avec le cache dumpé : visuellement identique au `SNAP` de MAME (comparaison au pixel près laissée à T09).
- `capture-format.md` **figé v1** : variables du plugin, menu, commandes (dont `exit`), contenu de `status.json`, règles du lecteur et API C#, écriture du cache.
- Solution (Release, avec `NSW_ROMS_DIR`/`NSW_MAME_DIR`) : 737 tests réussis, 0 échec (Core 659, App 58, CLI 18, Mame 2). Sans les variables, le test MAME est ignoré. `dotnet format --verify-no-changes` propre.

### Écarts au contrat

- Le type s'appelle **`FrameCapture`** et non `Capture` (un type `Capture` dans l'espace de noms `NeoGeo.Core.Capture` rend les références ambiguës). README §3 complété.
- Commande **`exit`** ajoutée (utile à T14 et aux tests) ; `inject` répond `error` tant que T15 n'est pas fait.
- `dumpRoms` accepte `args.cacheDir` et `NEOSPRITES_ROM_CACHE_DIR` (le dossier final du cache est écrit directement, plus besoin de déplacer `<exchange>/roms`).
- Dossier d'échange par défaut sans variable : `<homepath>/nsworkshop` (avec le `mame.ini` de l'utilisateur, le dossier courant) : l'app doit toujours passer `NEOSPRITES_EXCHANGE_DIR`.
- Lecteur strict sur les octets après le dernier chunk déclaré (erreur) ; propriétés JSON absentes = valeurs par défaut.

### Hors chemins possédés

- `docs/plan/README.md` §3 : contrat `NeoGeo.Core.Capture` ajouté.
- `src/NeoGeo.Cli/Commands/RenderCommand.cs` + `tests/NeoGeo.Cli.Tests/CliTests.cs` : `neosprites render capture.nscap sortie.png` est branché (le stub de T13 attendait ce lecteur) ; capture invalide → code 3 (au lieu de 1 « non géré ») ; test `Render_ValidCapture_LooksUpTheRomsOfItsGame`. La note de T13 (« `.nscap` non géré ») est donc obsolète.

### Test manuel (2026-11-11, avec l'utilisateur)

- MAME 0.276, `pbobblen`, plugin du worktree, `-noreadconfig`, dossier temporaire : touche « * » → message et `.nscap` (frame 2333) ; menu « Capture frame » → 2e capture (frame 2731), « Last capture » mis à jour ; « Dump ROM regions » → cache complet (`manifest.json`, `sprites`, `fixed`, `fixedbios`, `zoomy`), `status.json` `dump.state = done`.
- `neosprites render` des deux captures avec ce cache : rendu identique à l'écran de MAME. **Validé.**
- Détail cosmétique : l'entrée de menu « Dump ROM regions » reste affichée « running » après la fin du dump tant que le menu n'est pas redessiné (MAME ne repeuple le menu d'un plugin qu'après une action) ; sans conséquence.

### Points ouverts

- Menu et raccourci : non testables sans interface ; à valider par le test manuel ci-dessous.
- `RealRomSourceTests.MameRegionDumper` (T04) utilise encore le plugin prototype `mame/spike/neosprites_spike` : il peut basculer sur `nsworkshop` (même schéma que `MamePluginTests`) quand le spike sera retiré.
- T14 : lancer MAME avec `NEOSPRITES_EXCHANGE_DIR`, `-pluginspath "<app>/mame/plugins;<MAME>/plugins" -plugin nsworkshop` (+ `-noplugin neosprites` si l'ancien plugin existe), écrire `command.json` via `.tmp` + renommage, attendre `lastCommandId`, passer `cacheDir` à `dumpRoms`.
- Cohérence fine VRAM/`SNAP` (auto-animation, raster) : T09.
- Pendant le travail, des fichiers de `C:\MameNew` (`cfg/pbobblen.cfg`, `nvram/pbobblen`, `sta/pbobblen/m.sta`) ont été modifiés par une autre session MAME (utilisateur) : les exécutions de l'agent utilisent `-noreadconfig` et un dossier de travail temporaire et n'écrivent rien dans `C:\MameNew`.

### Procédure de test manuel (avec l'utilisateur)

1. Dans Git Bash, depuis le worktree (`C:\GitProjects\NeoSpritesWorkshop-worktrees\T08`), préparer un dossier de travail hors de MAME :
   ```sh
   W=C:/Temp/nsw-t08; mkdir -p $W && cd $W
   export NEOSPRITES_EXCHANGE_DIR=$W/exchange
   /c/MameNew/Mame.exe pbobblen -noreadconfig -rompath C:/MameNew/roms \
     -pluginspath "C:/GitProjects/NeoSpritesWorkshop-worktrees/T08/mame/plugins;C:/MameNew/plugins" \
     -plugin nsworkshop -noplugin neosprites -window -skip_gameinfo
   ```
   (`-noreadconfig` et le dossier courant `$W` : cfg et nvram vont dans `$W`, rien n'est écrit dans `C:\MameNew`. Pour tester une autre touche : `export NEOSPRITES_CAPTURE_KEY=KEYCODE_F11` avant de lancer.)
2. La console affiche `[nsworkshop] active for pbobblen; … capture key=* (KEYCODE_BACKSLASH)`.
3. En jeu, appuyer sur **« * »** (touche à droite de « ù ») : message MAME « Captured pbobblen_…nscap » ; fichier dans `$W/exchange/captures/pbobblen_<AAAAMMJJ-HHMMSS>_<frame>.nscap`.
4. **Tab** > « Plugin Options » > « NeoSprites Workshop » : « Capture frame » (deuxième capture, « Last capture » mis à jour), puis « Dump ROM regions » : message « ROM regions dumped to … » ; fichiers dans `$W/exchange/roms/pbobblen/` (`manifest.json`, `sprites.bin`, `fixed.bin`, `fixedbios.bin`, `zoomy.bin`). Quitter MAME (Échap).
5. Vérifier `$W/exchange/status.json` (`"alive":false`, `lastCapture`).
6. Relire capture et cache avec le CLI (lecteur `CaptureFile` + `RegionCacheRomSource`) et comparer à l'écran de MAME :
   ```sh
   cd C:/GitProjects/NeoSpritesWorkshop-worktrees/T08
   dotnet run --project src/NeoGeo.Cli -- render "$(ls $W/exchange/captures/*.nscap | head -1)" $W/render.png --rom-cache-dir $W/exchange/roms --scale 2
   ```
   `render.png` doit ressembler à l'écran capturé (sortie `Wrote …`, code 0).
7. Optionnel, test automatisé équivalent pour les commandes : `dotnet test src/NeoSpritesWorkshop.sln --filter FullyQualifiedName~MamePluginTests` (avec `NSW_ROMS_DIR` et `NSW_MAME_DIR`).
8. Nettoyer : `rm -rf C:/Temp/nsw-t08` (ne jamais commiter les dumps).
