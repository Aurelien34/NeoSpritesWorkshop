# Contrat plugin Lua MAME ↔ application

Statut : **brouillon**. Les noms d'API Lua seront confirmés par T02, et le format sera figé par T08. Toute modification doit être reportée ici.

## 1. Vue d'ensemble

```
┌─────────────────────┐   lance avec -plugin neosprites    ┌──────────────────────────┐
│  NeoSprites App     │ ─────────────────────────────────▶ │ MAME + plugin neosprites │
│                     │   env NEOSPRITES_EXCHANGE_DIR=…    │                          │
│  écrit  command.json│ ─────── (fichier, sondé) ────────▶ │ lit, exécute             │
│  surveille captures/│ ◀────── *.nscap, status.json ───── │ écrit                    │
└─────────────────────┘                                    └──────────────────────────┘
```

- Le plugin est livré avec l'app dans `mame/plugins/neosprites/` (`plugin.json` + `init.lua`).
- Lancement : `mame <jeu> -pluginspath "<dossier plugins app>;<plugins MAME>" -plugin neosprites [-window] [-debug] -skip_gameinfo`.
- Le dossier d'échange est transmis par la variable d'environnement `NEOSPRITES_EXCHANGE_DIR`. Par défaut : `<données app>/exchange/<jeu>/`.
- Capture déclenchée **depuis MAME** (raccourci clavier et entrée du menu des plugins) **ou depuis l'app** (commande).

## 2. Dossier d'échange

```
<exchange>/
├─ command.json        écrit par l'app, supprimé par le plugin une fois traité
├─ status.json         écrit par le plugin : { "alive": true, "game": "...", "frame": 12345, "mameVersion": "0.2xx", "lastCommandId": "..." }
└─ captures/
   └─ <jeu>_<AAAAMMJJ-HHMMSS>_<frame>.nscap
```

Le plugin sonde `command.json` toutes les N frames (≈ 10). L'écriture est atomique des deux côtés : écrire `*.tmp` puis renommer.

### Commandes (`command.json`)

```jsonc
{ "id": "uuid", "command": "capture", "args": { "snapshot": true } }
{ "id": "uuid", "command": "dumpRoms", "args": { "regions": ["sprites","fixed","fixedbios","zoomy"] } }
{ "id": "uuid", "command": "inject", "args": { "file": "inject.bin" } }     // T15
{ "id": "uuid", "command": "pause" } / { "command": "resume" }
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

| FourCC | Obligatoire | Contenu |
|---|---|---|
| `META` | oui | JSON UTF-8 : `{ "game", "mameVersion", "frame", "timestampUtc", "screen": { "width", "height", "visibleArea": [x0,y0,x1,y1] } }` |
| `VRAM` | oui | `m_videoram` complète : 0x8800 × u16 |
| `PALR` | oui | Palette RAM : 2 banques × 4096 × u16 (8192 mots) |
| `REGS` | oui | JSON UTF-8 : `{ "paletteBank", "autoAnimSpeed", "autoAnimDisabled", "autoAnimCounter", "autoAnimFrameCounter", "fixedLayerSource", "vramModulo", "vramOffset", "screenFlip"? }` |
| `SNAP` | non | PNG de l'écran MAME au même instant (sert aux tests dorés T09) |

Les chunks inconnus sont ignorés par le lecteur (extensibilité).

## 4. Cache ROM

Commande `dumpRoms` → le plugin écrit les régions mémoire MAME décodées (déjà déchiffrées et réarrangées le cas échéant) :

```
<données app>/roms/<jeu>/
├─ manifest.json     { "game", "mameVersion", "regions": { "sprites": { "size", "crc32" }, ... } }
├─ sprites.bin       région ":sprites"
├─ fixed.bin         région ":fixed"     (absente si le jeu n'a pas de S-ROM)
├─ fixedbios.bin     région ":fixedbios"
└─ zoomy.bin         région ":zoomy"     (ROM L0)
```

- Fait une seule fois par jeu (à la première capture), puis réutilisé, y compris **sans MAME** pour rouvrir un projet.
- Repli si le dump Lua est impossible ou trop lent (mesuré par T02) : lecture directe des zips de `roms/` (T04).
- Ces fichiers ne sont **jamais** commités.
