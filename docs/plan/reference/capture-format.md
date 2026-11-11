# Contrat plugin Lua MAME ↔ application

Statut : **brouillon**. Les appels Lua ont été **vérifiés par T02 sur MAME 0.276** (source au tag `mame0276` et exécution réelle, prototype dans `mame/spike/neosprites_spike/`). Le format sera figé par T08. Toute modification doit être reportée ici.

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

- Le plugin est livré avec l'app dans `mame/plugins/nsworkshop/` (`plugin.json` + `init.lua` + modules éventuels, chargés par `require("nsworkshop.module")`).
- Lancement : `mame <jeu> -pluginspath "<dossier plugins app>;<plugins MAME>" -plugin nsworkshop [-window] -skip_gameinfo`.
  - Le séparateur de `-pluginspath` est **`;` sur toutes les plateformes** (`path_iterator` de MAME et `plugins/boot.lua` découpent sur `;`). Vérifié sous Windows.
  - Le dossier MAME doit rester dans le chemin : `boot.lua` (amorçage des plugins) est cherché dans `pluginspath`.
  - Chaque dossier de `pluginspath` est **parcouru récursivement** : tout `plugin.json` trouvé dessous est enregistré.
  - `plugin.ini` est lu dans `inipath` ; `-plugin x` force l'activation, `-noplugin x` la désactivation (erreur fatale si `x` est inconnu).
- Le dossier d'échange est transmis par la variable d'environnement `NEOSPRITES_EXCHANGE_DIR` (`os.getenv` fonctionne dans les plugins). Par défaut : `<données app>/exchange/<jeu>/`.
- Capture déclenchée **depuis MAME** (raccourci clavier et entrée du menu des plugins) **ou depuis l'app** (commande).

## 2. Dossier d'échange (canal retenu)

```
<exchange>/
├─ command.json        écrit par l'app, supprimé par le plugin une fois lu
├─ status.json         écrit par le plugin : { "alive": true, "game": "...", "frame": 12345, "mameVersion": "0.276", "paused": false, "lastCommandId": "..." }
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
{ "id": "uuid", "command": "capture", "args": { "snapshot": true } }
{ "id": "uuid", "command": "dumpRoms", "args": { "regions": ["sprites","fixed","fixedbios","zoomy"] } }
{ "id": "uuid", "command": "inject", "args": { "file": "inject.bin" } }     // T15
{ "id": "uuid", "command": "pause" } / { "command": "resume" }              // emu.pause() / emu.unpause()
```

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
| `META` | oui | JSON UTF-8 : `{ "game", "mameVersion", "frame", "emulatedTime", "timestampUtc", "screen": { "width", "height" } }` | `manager.machine.system.name`, `emu.app_version()`, `screen:frame_number()`, `manager.machine.time:as_double()`, `screen.width/height` (aire visible) |
| `VRAM` | oui | `m_videoram` complète : 0x8800 × u16 | `emu.item(dev.items["0/m_videoram"]):read_block(0, 0x11000)` sur `:spritegen` |
| `PALR` | oui | Palette RAM : 2 banques × 4096 × u16 (8192 mots), banque 0 d'abord | élément `m_paletteram` du driver racine, `read_block(0, 0x4000)` (voir §5) |
| `REGS` | oui | JSON UTF-8 : `{ "paletteBank", "screenShadow", "autoAnimSpeed", "autoAnimDisabled", "autoAnimCounter", "autoAnimFrameCounter", "fixedLayerSource", "vramModulo", "vramOffset" }` | voir §5 |
| `SNAP` | non | PNG de l'écran MAME au même instant (sert aux tests dorés T09) | `screen:snapshot(<chemin absolu>.png)` puis relecture du fichier |

- `read_block` renvoie les octets bruts de l'hôte : little-endian sur toutes les plateformes visées (x64, arm64), donc écrits tels quels.
- `screenFlip` est retiré : MAME n'a pas d'état de retournement d'écran pour la NeoGeo.
- **JSON et nombres** : MAME applique la locale de l'utilisateur ; `tostring(0.5)` donne `0,5` sur un Windows français (constaté). Formater les entiers avec `%d` et les flottants avec `string.format("%.17g", v):gsub(",", ".")`.
- Une capture complète (lecture + PNG + écriture) prend **5 à 16 ms** ; fichier de 88 à 115 Kio avec `SNAP`.
- Les chunks inconnus sont ignorés par le lecteur (extensibilité).

### Moment de la capture

- La capture se fait dans `emu.add_machine_frame_notifier` (fin de frame, au début du VBlank, avant le gestionnaire d'interruption VBlank du jeu). La VRAM lue est donc celle qui a servi à dessiner la frame terminée.
- `screen:snapshot()` rend la **dernière frame terminée** (cohérente avec la VRAM). En revanche `screen:pixels()` appelé depuis ce notificateur renvoie la **frame précédente** (MAME alterne deux bitmaps), à ne pas utiliser pour `SNAP`. ⚠ La cohérence exacte VRAM/SNAP (compteur d'auto-animation, effets de raster) reste à confirmer par T09.

## 4. Cache ROM

Commande `dumpRoms` → le plugin écrit les régions mémoire MAME (après chargement et vérification des CRC par MAME, fusion parent/clone/BIOS) :

```
<données app>/roms/<jeu>/
├─ manifest.json     { "game", "mameVersion", "regions": { "sprites": { "tag", "size" }, ... } }
├─ sprites.bin       région ":cslot1:sprites"
├─ fixed.bin         région ":cslot1:fixed"     (absente si le jeu n'a pas de S-ROM)
├─ fixedbios.bin     région ":fixedbios"
└─ zoomy.bin         région ":spritegen:zoomy"  (ROM L0)
```

- **Noms réels des régions** (MAME 0.276, système à cartouche) : `:cslot1:sprites`, `:cslot1:fixed`, `:fixedbios`, `:spritegen:zoomy`. Les rechercher par leur dernier composant (`tag:match("([^:]+)$")`) dans `manager.machine.memory.regions` plutôt que par tag complet.
- Lecture : **`region:read(offset, length)`** (copie mémoire vers une chaîne Lua), par blocs de 8 Mio. Mesure sur `lastbld2` (48 Mio de sprites, le plus gros jeu non chiffré disponible) : **0,024 à 0,044 s** pour la région sprites, contre ≈ 14 Mio/s (≈ 3,5 s) avec `region:read_u32` en boucle. Lancement de MAME + dump des 4 régions + sortie : ≈ 2,0 s (1,6 s sans le dump).
- Contenu vérifié octet par octet contre les zips pour `pbobblen`, `mslug`, `samsho4` et `lastbld2` : régions brutes, sprites entrelacés comme `ROM_LOAD16_BYTE` (octet pair = C-ROM impaire, octet impair = C-ROM paire), cf. `neogeo-hardware.md` §10.
- Le `manifest.json` ne contient pas de CRC32 : le calculer en Lua pur serait lent ; l'app le calcule si besoin.
- Fait une seule fois par jeu (à la première capture), puis réutilisé, y compris **sans MAME** pour rouvrir un projet.
- Repli (T04) : lecture directe des zips de `roms/`, limitée aux cartouches standard (voir README §10 Q4).

### Contrat du lecteur (T04, `RegionCacheRomSource`)

Précisions ajoutées par T04 (le plugin T08 doit les respecter ; le prototype de T02 les respecte déjà) :

- Dossier : `<racine du cache>/<jeu>/`, `<jeu>` = nom court MAME **en minuscules** ; la racine (`<données app>/roms`) est fournie par l'app. Le plugin de T02 écrit dans `<exchange>/roms/` : l'app (T14) déplace ce dossier ou passe le bon chemin au plugin.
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
- `lfs.mkdir`, `os.getenv`, `os.remove`, `os.rename`, `io.open(..., "wb")`, `string.pack` sont disponibles (Lua 5.4).
- **Deux plugins du même nom** (vérifié, `mame/spike/checks/duplicate_name.sh`) : les deux sont enregistrés ; `plugin.ini` active les deux ; `boot.lua` fait `require(name)` pour chacun, ce qui charge **deux fois le code du premier dossier** de `pluginspath` (`startplugin` appelé deux fois, `set_folder` reçoit le dossier du second). `-noplugin neosprites` ne désactive que la première entrée : la seconde reste active et exécute quand même le code du premier dossier. D'où la recommandation du §0.
