# Contrat plugin Lua MAME ↔ application

Statut : **figé v1** (T08, 2026-11-11). Les appels Lua ont été **vérifiés par T02 sur MAME 0.276** (source au tag `mame0276` et exécution réelle) et sont mis en œuvre par le plugin `mame/plugins/nsworkshop/` ; le lecteur C# est `NeoGeo.Core.Capture.CaptureFile`. Une évolution incompatible du format `.nscap` passe par une nouvelle version (en-tête `version = 2`) ; l'ajout de chunks facultatifs, de propriétés JSON ou de commandes reste compatible v1. Toute modification doit être reportée ici.

## 0. Nom du plugin : `nsworkshop` (✅ décidé par l'utilisateur)

Un plugin expérimental `neosprites` existe déjà dans `C:\MameNew\plugins` et il est activé globalement (`plugin.ini` : `neosprites 1`). T02 a mesuré qu'**un nom partagé est dangereux** (cf. §6).

**Décision : le nouveau plugin s'appelle `nsworkshop`** (dossier `mame/plugins/nsworkshop/`, `-plugin nsworkshop`). Rien n'est modifié dans `C:\MameNew` ; les deux plugins cohabitent. L'ancien plugin activé globalement peut être neutralisé pour une session avec `-noplugin neosprites` (sans toucher à `plugin.ini`) ; le désactiver durablement relève de l'utilisateur.

**Raccourci de capture** : **`KEYCODE_BACKSLASH`** (touche « * » sur un clavier AZERTY), décidé par l'utilisateur (F9 écarté : il sert au frameskip dans MAME). Surchargeable par la variable d'environnement `NEOSPRITES_CAPTURE_KEY`.

## 1. Vue d'ensemble

```
┌─────────────────────┐   lance avec -plugin nsworkshop      ┌──────────────────────────┐
│  NeoSprites App     │ ─────────────────────────────────▶ │ MAME + plugin nsworkshop   │
│                     │   env NEOSPRITES_EXCHANGE_DIR=…    │                          │
│  écrit  command.json│ ─────── (fichier, sondé) ────────▶ │ lit, exécute             │
│  surveille captures/│ ◀────── *.nscap, status.json ───── │ écrit                    │
└─────────────────────┘                                    └──────────────────────────┘
```

- Le plugin est dans `mame/plugins/nsworkshop/` du dépôt, et livré avec l'app dans `plugins/nsworkshop/` à côté de l'exécutable (`Contents/Resources/plugins/` du bundle macOS, T28) (`plugin.json` + `init.lua` + modules éventuels, chargés par `require("nsworkshop.module")`).
- Lancement : `mame <jeu> -pluginspath "<dossier plugins app>;<plugins MAME>" -plugin nsworkshop [-window] -skip_gameinfo`.
  - Le séparateur de `-pluginspath` est **`;` sur toutes les plateformes** (`path_iterator` de MAME et `plugins/boot.lua` découpent sur `;`). Vérifié sous Windows.
  - Le dossier MAME doit rester dans le chemin : `boot.lua` (amorçage des plugins) est cherché dans `pluginspath`.
  - Chaque dossier de `pluginspath` est **parcouru récursivement** : tout `plugin.json` trouvé dessous est enregistré.
  - `plugin.ini` est lu dans `inipath` ; `-plugin x` force l'activation, `-noplugin x` la désactivation (erreur fatale si `x` est inconnu).
- Le dossier d'échange est transmis par la variable d'environnement `NEOSPRITES_EXCHANGE_DIR` (`os.getenv` fonctionne dans les plugins). Valeur conseillée côté app : `<données app>/exchange/<jeu>/`. Sans la variable, le plugin utilise `<homepath MAME>/nsworkshop` (avec le `mame.ini` de l'utilisateur, `homepath .` = dossier courant : toujours fixer la variable pour ne rien écrire dans le dossier de MAME).
- Variables du plugin (toutes facultatives) :

  | Variable | Rôle | Défaut |
  |---|---|---|
  | `NEOSPRITES_EXCHANGE_DIR` | dossier d'échange | `<homepath>/nsworkshop` |
  | `NEOSPRITES_ROM_CACHE_DIR` | racine du cache ROM pour `dumpRoms` (§4) | `<exchange>/roms` |
  | `NEOSPRITES_CAPTURE_KEY` | raccourci de capture, jetons MAME séparés par des espaces (`KEYCODE_F11`, `KEYCODE_LCONTROL KEYCODE_C`) | `KEYCODE_BACKSLASH` |
- Le plugin ne s'active que si la machine a un composant `:spritegen` (drivers NeoGeo) ; sinon il ne fait rien (pas de `status.json`).
- Menu des plugins (« Plugin Options » > « NeoSprites Workshop ») : **Capture frame**, **Dump ROM regions**, **Release injection** (T15, actif pendant une injection), puis le dossier d'échange et la dernière capture (informatifs). Une capture par raccourci ou par le menu affiche un message MAME (`popmessage`) avec le nom du fichier.
- Capture déclenchée **depuis MAME** (raccourci clavier et entrée du menu des plugins) **ou depuis l'app** (commande).

## 2. Dossier d'échange (canal retenu)

```
<exchange>/
├─ command.json        écrit par l'app, supprimé par le plugin une fois lu
├─ status.json         écrit par le plugin (voir ci-dessous)
└─ captures/
   └─ <jeu>_<AAAAMMJJ-HHMMSS>_<frame>.nscap
```

- Le plugin sonde `command.json` toutes les **10 frames d'interface** (`emu.register_frame_done`, appelé aussi quand MAME est en pause). Latence mesurée à vitesse normale : **23 à 47 ms** (123 ms pour la première commande), y compris en pause ; borne théorique ≈ 10/60 s + temps de traitement.
- Écriture atomique : écrire `*.tmp` puis renommer.
  - Côté app (.NET) : `File.Move(tmp, dest, overwrite: true)` / `File.Replace`.
  - Côté Lua : **`os.rename` ne remplace pas un fichier existant sous Windows** (`nil, "File exists", 17`, vérifié). Pour `status.json`, faire `os.remove(dest)` puis `os.rename` : l'app doit tolérer une absence brève ou un fichier illisible (réessayer). Les captures ont des noms uniques, donc pas de problème.

### Pourquoi pas un tube nommé (plugin existant) ?

| Critère | Dossier d'échange sondé | Tube nommé (`emu.file` sur `\\.\pipe\…`) |
|---|---|---|
| Portabilité | Partout (fichiers) | **Windows seulement** : sous POSIX, l'OSD de MAME n'a pas de tube nommé (son « ptty » est un pseudo-terminal) ; le chemin `/tmp/neosprites.sock` de l'ancien plugin ne peut pas fonctionner. |
| Robustesse | Pas d'état de connexion ; l'app ou MAME peuvent redémarrer ; reprise triviale ; débogage à la main | Tube ouvert en `PIPE_NOWAIT` (tampons de 32 octets si MAME le crée) : écritures partielles possibles pour une frame de 77 Kio, l'ancien plugin se déconnecte alors ; ordre de démarrage imposé (le client doit créer le tube) |
| Latence | ≤ 10 frames (mesuré 23–47 ms) | Quelques ms |
| Débit | Sans objet (capture ponctuelle ≈ 100 Kio) | Utile seulement pour un flux continu |

**Recommandation : dossier d'échange.** Une capture est ponctuelle et déclenchée par l'utilisateur, la latence est sans importance. Si un flux continu devenait nécessaire, l'alternative portable serait une socket TCP via `emu.file` (chemin `socket.127.0.0.1:<port>`, non bloquante, disponible sous Windows et POSIX), pas un tube nommé.

### Commandes (`command.json`)

```jsonc
{ "id": "uuid", "command": "capture", "args": { "snapshot": true } }        // snapshot : défaut true (chunk SNAP)
{ "id": "uuid", "command": "dumpRoms", "args": { "regions": ["sprites","fixed","fixedbios","zoomy"], "cacheDir": "C:/…/roms" } }
{ "id": "uuid", "command": "inject", "args": { "file": "inject.bin", "freeze": true } } // T15, §7 ; file relatif au dossier d'échange (défaut inject.bin)
{ "id": "uuid", "command": "release", "args": { "restore": true } }        // T15, §7 : fin de l'injection
{ "id": "uuid", "command": "pause" } / { "id": "uuid", "command": "resume" } // emu.pause() / emu.unpause()
{ "id": "uuid", "command": "exit" }                                          // ajoutée par T08 : quitte MAME (machine:exit())
```

- Une seule commande par fichier ; l'app attend le résultat de la précédente (`lastCommandId`) avant d'écrire la suivante, en écrivant `command.json.tmp` puis en le renommant.
- `capture` est mise en file et exécutée dans le notificateur de fin de frame (§3, « Moment de la capture ») ; si celui-ci ne passe pas dans les 5 frames d'interface (machine en pause), elle est faite depuis `register_frame_done`. Une seule capture en attente à la fois (sinon `error`).
- `dumpRoms` : `regions` par défaut = les 4 régions ; `sprites` et `fixedbios` sont obligatoires (sinon `error`) ; `cacheDir` = racine du cache (défaut : `NEOSPRITES_ROM_CACHE_DIR`, sinon `<exchange>/roms`). Le dump avance d'un bloc de 8 Mio par frame d'interface (MAME reste réactif, la progression est publiée) ; un seul dump à la fois.
- `command.json` illisible : `lastResult = "error"`, `lastCommandId = ""`. Commande inconnue : `error`.

### `status.json`

Écrit au démarrage de la machine, après chaque commande ou action (raccourci, menu), à chaque bloc d'un dump et à l'arrêt (`alive: false`). JSON aux clés triées, sans espaces :

```jsonc
{
  "alive": true, "game": "pbobblen", "mameVersion": "0.276", "pluginVersion": "1.0.0",
  "frame": 164,                 // screen:frame_number()
  "paused": false, "captureKey": "*",          // nom de la touche selon MAME
  "lastCommandId": "d1", "lastCommand": "dumpRoms",
  "lastResult": "ok",           // "ok" | "error" | "running" (dumpRoms en cours)
  "lastError": "",              // message si "error"
  "lastCapture": "C:/…/captures/pbobblen_20261111-221254_9.nscap",   // dernière capture (commande, raccourci ou menu)
  "dump": { "state": "done", "region": "sprites", "bytesDone": 5636096, "bytesTotal": 5636096, "directory": "C:/…/roms/pbobblen" },
  "inject": { "state": "frozen", "file": "inject.bin", "blockedWrites": 1234 }   // T15, §7 ; { "state": "none" } sans injection
}
```

- Une commande est terminée quand `lastCommandId` vaut son `id` et que `lastResult` n'est pas `"running"`. Les actions du raccourci et du menu mettent à jour `lastResult`/`lastCapture` sans changer `lastCommandId`.
- `dump.state` : `running` | `done` | `error` ; `region` n'est présent que pendant le dump.
- `inject.state` : `none` | `frozen` | `once` (§7) ; `status.json` est aussi réécrit quand l'état de pause change (relevé toutes les 10 images d'interface, T15).
- Les chemins sont ceux construits par le plugin (séparateurs `/` et `\` mêlés possibles sous Windows).
- **Encodage des chemins sous Windows** (constaté par T14 avec MAME 0.276) : le Lua de MAME lit `os.getenv` et ouvre les fichiers dans la **page de code ANSI**. Pour un dossier non ASCII, les chemins réécrits dans `status.json` (`lastCapture`, `dump.directory`) ne sont donc **pas de l'UTF-8**, et un chemin UTF-8 passé dans `command.json` (`cacheDir`) serait faux. Côté C# (`NeoGeo.Mame`) : tout chemin donné au plugin (`NEOSPRITES_EXCHANGE_DIR`, `NEOSPRITES_ROM_CACHE_DIR`, `cacheDir`) passe par `PluginPaths.ForPlugin` (forme courte 8.3, ASCII) ; `status.json` est accepté même non UTF-8 ; le chemin d'une capture est reconstruit à partir du nom de fichier et du dossier `captures/` connu de l'app. Évolution possible du plugin : écrire dans `status.json` des chemins relatifs au dossier d'échange.
- Le lecteur doit ouvrir `status.json` avec partage lecture, écriture **et suppression** (`FileShare.ReadWrite | Delete`) : sinon il bloque le `os.remove` + `os.rename` du plugin et cette écriture échoue (`cannot rename … File exists` dans la console MAME). Depuis le 2026-11-12, le plugin réécrit alors le statut à chaque relève des commandes (toutes les 10 images d'interface) jusqu'à ce que l'écriture réussisse : un résultat de commande n'est plus perdu, seulement retardé.

## 3. Fichier de capture `.nscap` (little-endian)

```
En-tête (16 octets)
  0  char[8]  magic   = "NSCAP\0\0\0"
  8  u16      version = 1
 10  u16      réservé = 0
 12  u32      nombre de chunks

Chunk
  0  char[4]  identifiant (FourCC)
  4  u32      longueur de la charge utile en octets
  8  …        charge utile
```

En Lua : `string.pack("<c8I2I2I4", "NSCAP\0\0\0", 1, 0, n)` puis `string.pack("<c4I4", id, #payload) .. payload` (Lua 5.4, `io.open(path, "wb")`).

| FourCC | Obligatoire | Contenu | Source Lua (MAME 0.276) |
|---|---|---|---|
| `META` | oui | JSON UTF-8 : `{ "game", "mameVersion", "frame", "emulatedTime", "timestampUtc", "screen": { "width", "height" }, "midFrameWrites"? }` (`midFrameWrites` : facultatif, T30, voir ci-dessous) | `manager.machine.system.name`, `emu.app_version()`, `screen:frame_number()`, `manager.machine.time:as_double()`, `screen.width/height` (aire visible) |
| `VRAM` | oui | `m_videoram` complète : 0x8800 × u16 | `emu.item(dev.items["0/m_videoram"]):read_block(0, 0x11000)` sur `:spritegen` |
| `PALR` | oui | Palette RAM : 2 banques × 4096 × u16 (8192 mots), banque 0 d'abord | élément `m_paletteram` du driver racine, `read_block(0, 0x4000)` (voir §5) |
| `REGS` | oui | JSON UTF-8 : `{ "paletteBank", "screenShadow", "autoAnimSpeed", "autoAnimDisabled", "autoAnimCounter", "autoAnimFrameCounter", "fixedLayerSource", "vramModulo", "vramOffset" }` | voir §5 |
| `SNAP` | non | PNG de l'écran MAME au même instant (sert aux tests dorés T09) | `screen:snapshot(<chemin absolu>.png)` puis relecture du fichier |

- `read_block` renvoie les octets bruts de l'hôte : little-endian sur toutes les plateformes visées (x64, arm64), donc écrits tels quels.
- `screenFlip` est retiré : MAME n'a pas d'état de retournement d'écran pour la NeoGeo.
- **JSON et nombres** : MAME applique la locale de l'utilisateur ; `tostring(0.5)` donne `0,5` sur un Windows français (constaté). Formater les entiers avec `%d` et les flottants avec `string.format("%.17g", v):gsub(",", ".")`.
- Une capture complète (lecture + PNG + écriture) prend **5 à 16 ms** ; fichier de 88 à 115 Kio avec `SNAP`.
- Ordre écrit par le plugin : `META`, `VRAM`, `PALR`, `REGS`, puis `SNAP` ; le lecteur accepte n'importe quel ordre.
- Valeurs de `REGS` : valeurs brutes des éléments de sauvegarde MAME, entiers : `paletteBank` 0/1, `screenShadow` 0/1, `autoAnimDisabled` 0/1, `autoAnimSpeed`/`autoAnimCounter`/`autoAnimFrameCounter` 0–255, `fixedLayerSource` (1 = S-ROM du jeu, 0 = SFIX du BIOS), `vramModulo` u16 (le modèle C# le rend signé : 65504 → −32), `vramOffset` u16.
- Nom : `<jeu>_<AAAAMMJJ-HHMMSS>_<frame>.nscap` (horodatage UTC, le même que `timestampUtc`) ; si le fichier existe déjà (deux captures dans la même frame), suffixe `-2`, `-3`… avant l'extension.

### Écritures pendant l'affichage : `META.midFrameWrites` (T30, décision D12)

Objet **facultatif** : `"midFrameWrites": { "vram": n, "palette": n, "firstLine": a, "lastLine": b }`. Les captures antérieures à T30 (et celles des outils qui n'installent pas le compteur, comme `tests/data/captures/tools/capture.lua`) n'en ont pas. La version du format reste 1.

- Le plugin installe au démarrage d'une machine NeoGeo deux *write taps* permanentes sur le CPU principal (`$3C0000`–`$3DFFFF`, seule `REG_VRAMRW` comptée, `offset & 0xE == 2`, miroirs inclus ; `$400000`–`$7FFFFF`, palette RAM) et compte les écritures du jeu faites **quand le faisceau est sur une ligne affichée** (aire visible). Aucune allocation par écriture ; les taps sont retirées à l'arrêt de la machine.
- Ligne du faisceau : MAME 0.276 n'expose pas `screen:vpos()` en Lua ; elle est calculée par `(frame_period − time_until_pos(0, 0)) / scan_period`. La première ligne visible est déduite au premier notificateur de fin de frame (début du VBlank, ligne 240 sur NeoGeo) : `240 − screen.height` = 16.
- Le compteur repart à zéro à chaque fin de frame (notificateur de fin de frame) ; les valeurs de la frame terminée sont gardées pour la capture, y compris quand elle est faite depuis `register_frame_done` (machine en pause).
- `vram`, `palette` : nombres d'écritures (entiers ≥ 0, au moins un > 0) ; `firstLine`, `lastLine` : première et dernière ligne où une écriture a été comptée, **0 = première ligne visible** (ligne de l'image capturée), `0 ≤ firstLine ≤ lastLine < screen.height`. L'objet n'est écrit que si au moins une écriture a été comptée.
- Sens : MAME dessine chaque ligne avec la VRAM et les palettes du moment, la capture ne contient que celles de fin de frame ; le rendu de l'app **peut** donc différer de l'écran de MAME (l'app l'affiche, sans reproduire l'effet). Mesures (MAME 0.276) : titre d'aof, frames 2970–3005, 159 écritures VRAM sur les lignes 63–222 (logo étiré) ; démonstration de pbobblen, 70 à 600 écritures sur les premières lignes (0–20 à 0–98) dans presque chaque frame (le jeu écrit encore la VRAM au début de l'affichage) : ces captures sont signalées aussi.
- Lecteur : `CaptureMeta.MidFrameWrites` (`MidFrameWrites(int Vram, int Palette, int FirstLine, int LastLine)`), `null` si le champ est absent ou `null` ; valeurs hors bornes = `CaptureFormatException`. `CaptureFile.Write` le réécrit (clés triées).

### Règles du lecteur (C#, `NeoGeo.Core.Capture`)

```csharp
public static class CaptureFile {          // Extension = ".nscap", FormatVersion = 1, HeaderSize = 16, Magic
    static FrameCapture Read(string path); static FrameCapture Read(Stream s); static FrameCapture Read(ReadOnlySpan<byte> data);
    static void Write(FrameCapture c, Stream s); static void Write(FrameCapture c, string path);   // fichier : .tmp puis renommage
    static string GetFileName(CaptureMeta meta, DateTimeOffset? timestamp = null);              // nommage du plugin
}
public sealed class FrameCapture { CaptureMeta Meta; VideoState VideoState; byte[]? SnapshotPng; IReadOnlyList<CaptureChunk> ExtraChunks; }
public sealed record CaptureMeta(string Game) { string? MameVersion; long Frame; double EmulatedTime; DateTimeOffset? TimestampUtc; int ScreenWidth = 320; int ScreenHeight = 224; MidFrameWrites? MidFrameWrites; }
public sealed record MidFrameWrites(int Vram, int Palette, int FirstLine, int LastLine) { long Total; }   // T30
public sealed record CaptureChunk(string Id, byte[] Payload);
public sealed class CaptureFormatException : Exception { int? FileVersion; bool IsFutureVersion; }
```

- Erreurs (`CaptureFormatException`, message explicite, préfixé par le chemin pour `Read(string)`) : fichier tronqué (en-tête, en-tête de chunk ou charge utile au-delà de la fin), magic invalide, version ≠ 1 (`IsFutureVersion` si > 1), identifiant de chunk non imprimable, chunk standard en double, octets après le dernier chunk déclaré, chunk obligatoire absent, `VRAM` ≠ 69 632 octets ou `PALR` ≠ 16 384 octets, JSON invalide ou valeur hors bornes, `META.game` absent.
- Les chunks inconnus sont ignorés pour l'état vidéo et conservés dans `ExtraChunks` (réécrits par `Write` : extensibilité).
- Propriétés JSON inconnues ignorées ; propriétés absentes = valeurs par défaut (`LspcRegisters` par défaut, banque 0, écran 320 × 224).

### Moment de la capture

- La capture se fait dans `emu.add_machine_frame_notifier` (fin de frame, au début du VBlank, avant le gestionnaire d'interruption VBlank du jeu). La VRAM lue est donc celle qui a servi à dessiner la frame terminée.
- `screen:snapshot()` rend la **dernière frame terminée** (cohérente avec la VRAM). En revanche `screen:pixels()` appelé depuis ce notificateur renvoie la **frame précédente** (MAME alterne deux bitmaps), à ne pas utiliser pour `SNAP`. Cohérence VRAM/SNAP confirmée par T09 pour le compteur d'auto-animation et toute frame sans écriture pendant l'affichage ; les effets de raster sont signalés par `META.midFrameWrites` (T30).

## 4. Cache ROM

Commande `dumpRoms` → le plugin écrit les régions mémoire MAME (après chargement et vérification des CRC par MAME, fusion parent/clone/BIOS) :

```
<racine du cache>/<jeu>/   racine = args.cacheDir, sinon NEOSPRITES_ROM_CACHE_DIR, sinon <exchange>/roms ; l'app passe <données app>/roms
├─ manifest.json     { "game", "mameVersion", "regions": { "sprites": { "file", "size", "tag" }, ... } }
├─ sprites.bin       région ":cslot1:sprites"
├─ fixed.bin         région ":cslot1:fixed"     (absente si le jeu n'a pas de S-ROM)
├─ fixedbios.bin     région ":fixedbios"
└─ zoomy.bin         région ":spritegen:zoomy"  (ROM L0)
```

- **Noms réels des régions** (MAME 0.276, système à cartouche) : `:cslot1:sprites`, `:cslot1:fixed`, `:fixedbios`, `:spritegen:zoomy`. Les rechercher par leur dernier composant (`tag:match("([^:]+)$")`) dans `manager.machine.memory.regions` plutôt que par tag complet.
- Lecture : **`region:read(offset, length)`** (copie mémoire vers une chaîne Lua), par blocs de 8 Mio. Mesure sur `lastbld2` (48 Mio de sprites, le plus gros jeu non chiffré disponible) : **0,024 à 0,044 s** pour la région sprites, contre ≈ 14 Mio/s (≈ 3,5 s) avec `region:read_u32` en boucle. Lancement de MAME + dump des 4 régions + sortie : ≈ 2,0 s (1,6 s sans le dump).
- Contenu vérifié octet par octet contre les zips pour `pbobblen`, `mslug`, `samsho4` et `lastbld2` : régions brutes, sprites entrelacés comme `ROM_LOAD16_BYTE` (octet pair = C-ROM impaire, octet impair = C-ROM paire), cf. `neogeo-hardware.md` §10.
- Le `manifest.json` ne contient pas de CRC32 (v1) : le calculer en Lua pur serait lent ; l'app le calcule si besoin.
- Fait une seule fois par jeu (à la première capture), puis réutilisé, y compris **sans MAME** pour rouvrir un projet.
- Repli (T04) : lecture directe des zips de `roms/`, limitée aux cartouches standard (voir README §10 Q4).

### Contrat du lecteur (T04, `RegionCacheRomSource`)

Précisions ajoutées par T04 (le plugin T08 doit les respecter ; le prototype de T02 les respecte déjà) :

- Dossier : `<racine du cache>/<jeu>/`, `<jeu>` = nom court MAME **en minuscules** ; la racine (`<données app>/roms`) est fournie par l'app, par `args.cacheDir` de `dumpRoms` ou par `NEOSPRITES_ROM_CACHE_DIR` (T08).
- Écriture par le plugin (T08) : `manifest.json` est **supprimé d'abord et écrit en dernier** (`.tmp` puis renommage), chaque `<région>.bin` passe par `<région>.bin.tmp` : un dump interrompu n'est jamais vu comme une entrée valide du cache. Exemple réel (`pbobblen`) : `{"game":"pbobblen","mameVersion":"0.276","regions":{"fixed":{"file":"fixed.bin","size":131072,"tag":":cslot1:fixed"},"fixedbios":{"file":"fixedbios.bin","size":131072,"tag":":fixedbios"},"sprites":{"file":"sprites.bin","size":5242880,"tag":":cslot1:sprites"},"zoomy":{"file":"zoomy.bin","size":131072,"tag":":spritegen:zoomy"}}}`.
- `manifest.json` (UTF-8) : `game` (obligatoire, égal au nom du dossier, casse ignorée), `mameVersion` (informatif), `regions` (objet obligatoire). Clés de `regions` = dernier composant du tag (`sprites`, `fixed`, `fixedbios`, `zoomy`). Par région : `size` (entier, **obligatoire**, comparé à la taille du fichier), `tag` (informatif), `file` (facultatif, nom de fichier simple, défaut `<clé>.bin`), `crc32` (facultatif, 8 chiffres hexadécimaux : vérifié s'il est présent). Les autres propriétés (`endianness`, `dumpSeconds`, `readU32Loop`…) sont ignorées.
- Régions lues : `sprites` et `fixedbios` **obligatoires**, `fixed` facultative (jeu sans S-ROM → fix du jeu vide). **`zoomy` n'est pas lue** : la table L0 est calculée (`ZoomRom.Default`, décision de l'utilisateur du 2026-11-11) ; le plugin peut continuer à l'écrire, elle est ignorée.
- Toute incohérence (manifeste absent ou invalide, région ou fichier manquant, taille ou CRC différents) donne un message d'erreur qui nomme le fichier ; la source suivante (zips) est alors essayée par `RomSetProvider`.
- Ces fichiers ne sont **jamais** commités.

## 5. Appels Lua de référence (MAME 0.276)

```lua
-- Éléments de sauvegarde d'un composant
local sg = manager.machine.devices[":spritegen"]
local vram = emu.item(sg.items["0/m_videoram"])        -- size 2, count 0x8800
vram:read(i)                -- un mot (index en éléments)
vram:read_block(off, len)   -- octets bruts (offset et longueur en octets)
vram:write(i, value)        -- écriture d'un élément

-- Registres (tous sur :spritegen, sauf la banque de palette)
emu.item(sg.items["0/m_auto_animation_speed"]):read(0)          -- u8
emu.item(sg.items["0/m_auto_animation_disabled"]):read(0)       -- u8 (booléen)
emu.item(sg.items["0/m_auto_animation_counter"]):read(0)        -- u8
emu.item(sg.items["0/m_auto_animation_frame_counter"]):read(0)  -- u8
emu.item(sg.items["0/m_fixed_layer_source"]):read(0)            -- u8 (1 = S-ROM du jeu)
emu.item(sg.items["0/m_vram_modulo"]):read(0)                   -- u16
emu.item(sg.items["0/m_vram_offset"]):read(0)                   -- u16
local q = emu.item(manager.machine.devices[":systemlatch"].items["0/m_q"]):read(0)
local paletteBank, screenShadow = (q >> 7) & 1, q & 1          -- sorties Q7 et Q0 du HC259
```

- **Piège `device.items` sur le driver racine** : le nom complet d'un élément est `<device:name()>/<tag>/<index>/<nom>` et `device.items` coupe au premier `/`. Pour le driver racine, `name()` est la description du jeu ; si elle contient un `/` (« Puzzle Bobble / Bust-A-Move… », « The Last Blade 2 / … », « Samurai Shodown IV - … / … »), `manager.machine.devices[":"].items` est **vide**. Pour `m_paletteram`, repli : parcourir `emu.item(i)` (i = 0, 1, … jusqu'à `size == 0`) et retenir l'unique élément `size == 2, count == 0x2000` ; vérifier que la moitié de la banque active est identique à `manager.machine.devices[":maincpu"].spaces["program"]:read_range(0x400000, 0x401FFF, 16, 2)`. Vérifié sur 4 jeux. La banque active vient de `:systemlatch` (ci-dessus), pas de `m_palette_bank` du driver (inaccessible dans ce cas).
- `read_range(first, last, width, step)` : `width` en **bits** (8/16/32/64), `step` en octets (défaut 1 : il faut `2` pour des mots).
- **Ne pas lire la VRAM via `REG_VRAMADDR`/`REG_VRAMRW`** pendant une partie : écrire `$3C0000` modifie `m_vram_offset` et `m_vram_read_buffer` (lecture anticipée) et `$3C0004` le modulo, donc l'état du jeu. Les éléments de sauvegarde n'ont aucun effet de bord.

### Écriture (injection, T15)

- `vram:write(i, v)` est pris en compte au rendu suivant (vérifié : 3 878 pixels modifiés en masquant les sprites). Mais le jeu réécrit la VRAM à chaque VBlank : pour que l'injection tienne, neutraliser ses écritures, par exemple avec `space:install_write_tap(0x3C0000, 0x3DFFFF, "nsw", function(offset, data, mask) if offset & 0xE == 2 then return vram:read(offset_item:read(0)) end end)` (remplace la donnée écrite via `REG_VRAMRW` par la valeur courante ; garder la référence renvoyée et appeler `:remove()` à la fin).
- **Palette** : écrire l'élément `m_paletteram` change la RAM mais **pas les couleurs affichées** (MAME ne recalcule les stylos que dans `paletteram_w`). Écrire par le bus du 68000 (`space:write_u16(0x400000 + 2*i, couleur)`) met à jour la banque **active** (vérifié : écran entièrement modifié). Une tap d'écriture sur `0x400000–0x7FFFFF` permet de geler les écritures du jeu.
- Dans le notificateur de frame, l'effet d'une écriture est visible dans `screen:pixels()` deux frames plus tard (une frame de rendu + le décalage de bitmap décrit au §3).

## 6. Mécanique des plugins (MAME 0.276)

- `plugin.json` : `{ "plugin": { "name", "description", "version", "author", "type": "plugin", "start": "false" } }`. Le dossier doit porter le nom du plugin (`boot.lua` fait `require(name)`).
- `init.lua` renvoie une table avec `startplugin()` et, optionnellement, `set_folder(path)` (dossier du plugin).
- Notificateurs : `emu.add_machine_reset_notifier`, `add_machine_stop_notifier`, `add_machine_frame_notifier`, `add_machine_pause_notifier`… **Ils renvoient un abonnement qui se désinscrit quand il est collecté par le ramasse-miettes** : le stocker dans une table qui survit à `startplugin` (par exemple la table du module). Constaté : avec une variable locale, aucun rappel n'est jamais appelé. `emu.register_frame_done(fn)` (non déprécié) est appelé à chaque frame d'interface ; les deux sont appelés **aussi pendant la pause**. `emu.register_start/stop/frame` sont dépréciés.
- Le notificateur de reset peut être appelé **plusieurs fois** au démarrage (constaté sur `lastbld2`, `samsho4`) : l'initialisation doit être idempotente.
- Menu : `emu.register_menu(callback(index, event) -> bool, populate() -> { {texte, sous-texte, drapeaux}, … }, "Nom")`, drapeaux en chaîne (`""`, `"off"`…) ; entrée visible dans « Plugin Options ». Même schéma que les plugins livrés avec MAME (`dummy`, `timer`, `autofire`). ⚠ Non testé interactivement (exécutions sans interface).
- Raccourci : `local seq = manager.machine.input:seq_from_tokens("KEYCODE_…")` puis, dans `register_frame_done`, détection de front avec `manager.machine.input:seq_pressed(seq)` (schéma du plugin `timecode`). Touches libres dans les réglages par défaut de MAME : éviter F1–F12, Tab, Échap, Inser, Suppr, Début, Fin, Pg↑/↓, Arrêt défil, Maj, Ctrl, Alt (utilisées par l'interface ou par les boutons NeoGeo). Proposition : `KEYCODE_BACKSLASH` (affichée « * » sur un clavier AZERTY), surchargeable par `NEOSPRITES_CAPTURE_KEY`. ⚠ Non testé avec un appui réel.
- Vérifié par T08 : avec `-video none -nothrottle`, `register_frame_done` est appelé et le canal de commandes fonctionne (test automatisé `MamePluginTests`, ≈ 2,5 s pour lancer `pbobblen`, capturer, dumper et quitter). Un plugin peut charger ses modules par `require("nsworkshop.<module>")`.
- `lfs.mkdir`, `os.getenv`, `os.remove`, `os.rename`, `io.open(..., "wb")`, `string.pack` sont disponibles (Lua 5.4).
- **Deux plugins du même nom** (vérifié, `mame/spike/checks/duplicate_name.sh`) : les deux sont enregistrés ; `plugin.ini` active les deux ; `boot.lua` fait `require(name)` pour chacun, ce qui charge **deux fois le code du premier dossier** de `pluginspath` (`startplugin` appelé deux fois, `set_folder` reçoit le dossier du second). `-noplugin neosprites` ne désactive que la première entrée : la seconde reste active et exécute quand même le code du premier dossier. D'où la recommandation du §0.

## 7. Injection dans MAME (T15)

L'app écrit `<exchange>/inject.bin` (écriture atomique) puis envoie `inject`. C# : `NeoGeo.Mame.Inject` (`InjectFile`, `InjectionBuilder`, `MameInjection.InjectAsync`/`ReleaseInjectionAsync`/`ReadInjectionState`) ; Lua : `mame/plugins/nsworkshop/inject.lua`.

### Fichier `inject.bin` (little-endian, même conteneur que `.nscap`)

```
En-tête (16 octets) : char[8] "NSINJCT\0" · u16 version = 1 · u16 0 · u32 nombre de chunks
Chunk : char[4] FourCC · u32 longueur · charge utile
```

| FourCC | Contenu |
|---|---|
| `VRAM` | VRAM complète, 0x8800 × u16 (comme dans une capture) |
| `VRMP` | VRAM partielle : suite de plages `u16 premier mot, u16 nombre de mots (≥ 1), mots` |
| `PALR` | palette RAM complète, 2 banques × 4096 × u16, banque 0 d'abord (comme dans une capture) |
| `PALP` | palette RAM partielle : plages comme `VRMP`, index 0–0x1FFF (0x1000 et plus = banque 1) |
| `REGS` | JSON, toutes clés facultatives : `autoAnimSpeed` (0–255), `autoAnimDisabled` (0/1), `fixedLayerSource` (1 = S-ROM du jeu, 0 = BIOS) |

- Tous les chunks sont facultatifs (absent = laissé tel que le jeu l'a mis) ; `VRAM` et `VRMP` (resp. `PALR` et `PALP`) s'excluent ; chunks inconnus ignorés.
- Les autres registres d'une capture (offset et modulo VRAM, banque de palette, ombre, compteurs d'auto-animation) sont l'état du jeu : jamais injectés.
- `InjectionBuilder.FromScene` / `FromVideoState` (contenu `All` par défaut : VRAM complète comme l'aperçu de l'app, `VramBuilder`) copie la banque active dans **les deux banques**, comme l'ancien outil : l'image reste juste quelle que soit la banque choisie par le jeu. Contenus partiels (`InjectionContent`) : `Sprites` = SCB1 `$0000–$6FFF` + SCB2–4 `$8000–$85FF`, `Fix` = `$7000–$74FF`, `Palettes`, `Registers`.
- `$8600–$87FF` (tampons de liste de sprites) est réécrit par le LSPC émulé à chaque image : la valeur injectée n'y tient pas, sans conséquence.

### Mécanique côté plugin (vérifiée sur MAME 0.276, `pbobblen`, test `RealMame_InjectFreezeCaptureAndRelease`)

- VRAM : élément `m_videoram` (`item:write`). Palettes : bus du 68000 (`write_u16(0x400000 + 2*i)`), seul moyen de recalculer les stylos de MAME ; chaque banque est sélectionnée par le latch système (HC259, `write_a3` : **`$3A000F` → banque 0, `$3A001F` → banque 1**, vérifié par relecture de `:systemlatch` `m_q` bit 7), puis la banque du jeu est rétablie. Registres : éléments de `:spritegen`.
- Tant qu'une injection est active, des taps d'écriture neutralisent le jeu : `REG_VRAMRW` (`$3C0002`, miroirs) reçoit la valeur courante du mot visé (`m_vram_offset`), la palette RAM (`$400000–$7FFFFF`) aussi ; dans `REG_LSPCMODE` (`$3C0006`), les bits d'auto-animation (15–8, 3) sont remplacés par les valeurs injectées, les bits du timer sont conservés. Les registres injectés sont aussi réappliqués à chaque fin de frame. Le jeu continue de tourner (logique, son) derrière l'image. `inject.blockedWrites` compte les écritures neutralisées.
- `freeze: true` (défaut) : l'injection tient jusqu'à `release` ou l'entrée de menu « Release injection ». `freeze: false` : MAME est mis en pause sur l'image ; la reprise (touche P, commande `resume`) rend l'affichage au jeu (comme `release { restore: true }`).
- Machine en pause : le plugin avance d'une frame (`emu.step()`) pour que l'écran montre l'injection (la pause revient d'elle-même).
- Une nouvelle injection pendant une injection active la remplace ; l'état sauvegardé pour `release` reste celui d'avant la première.
- `release { restore: true }` (défaut) : retire les taps et rend l'affichage au jeu : réécrit la VRAM, les deux banques de palettes et les registres sauvegardés avant la première injection, **puis les écritures du jeu bloquées pendant l'injection** (enregistrées par les taps), soit l'écran que le jeu croit afficher (beaucoup de jeux n'écrivent que ce qui change : l'instantané seul laisserait un écran périmé) ; `restore: false` : retire seulement les taps (le jeu ne redessine que ce qu'il réécrit). Sans injection active : `ok`.
- Reset ou arrêt de la machine : l'injection est abandonnée sans restauration.
