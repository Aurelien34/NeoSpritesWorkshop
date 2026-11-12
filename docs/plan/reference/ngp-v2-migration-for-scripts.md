# Migrer des scripts lecteurs de `.ngp` du format v1 au format v2

Public : la personne (ou l'agent) qui migrera plus tard les scripts du projet **`C:\GitProjects\NeoBubbleMan`** (ou de tout autre projet NeoGeo) qui lisent directement les fichiers `.ngp`.

Statut : **aligné sur le format v2 figé** (T10a, `project-format-v2.md`). Le lecteur Python du §3 a été testé (Python 3.14) sur `tests/data/v2/example.ngp` produit par le sérialiseur, en clair et compressé zlib (`load_project`, `scene`, `palette_words`, tri par `source.sprite`, refus de `version: 3`). La migration n'est pas urgente : l'export v1 (README D10, `neosprites convert --to v1`) garantit que rien ne casse, et l'application réenregistre en v1 un fichier ouvert en v1.

---

## 1. Quand migrer

Prérequis :
1. T07 terminé (import et export v1 fiables ; le format v2 est figé depuis T10a).
2. Les `.ngp` du projet ont été ouverts et réenregistrés en v2 par la nouvelle application, ou convertis par `neosprites convert <f.ngp>`.

Avantages : couleurs exactes (bit sombre compris), palettes partagées, plusieurs scènes par fichier, fichiers lisibles dans Git, plus besoin de zlib.

Stratégie recommandée : migrer **un script à la fois**, avec un lecteur commun qui accepte v1 et v2 (§3). On peut ainsi convertir les fichiers progressivement.

## 2. Correspondance des champs

| v1 (`legacy-ngp-format.md`) | v2 (`project-format-v2.md`) | Remarques |
|---|---|---|
| fichier zlib (ou JSON brut) | JSON brut (zlib accepté) | Tester `data[0] == 0x78` puis décompresser, comme aujourd'hui |
| — | `format == "neosprites-project"`, `version == 2` | Discriminant |
| `GameCode` | `game` | |
| `Sprites[]` | `scenes[i].objects[]` | v1 = une seule scène ; en v2, choisir la scène par `name` (par défaut : la première) |
| `Sprite.Name` | `object.name` | Peut être `null` dans les deux formats |
| `Sprite.PositionX` | `object.x` | Même convention |
| `Sprite.PositionY` | `object.y` | Même convention (`496 − champ Y`) |
| `Sprite.ShrinkingV` | `object.shrinkV` | Un seul pour l'objet |
| `Sprite.ShrinkingH` / `StickySprites[k].ShrinkingH` | `object.columns[c].shrinkH` | Un par colonne |
| `[Sprite] + Sprite.StickySprites` | `object.columns` | Colonne 0 = sprite principal |
| `column.Tiles[]` | `object.columns[c].tiles[]` | |
| `Tile.TileNumber` | `tile.tile` | 20 bits |
| `Tile.FlipH` / `FlipV` | `tile.flipH` / `flipV` | |
| `Tile.AutoAnim` (0/1/2) | `tile.anim` (`"none"`/`"2bit"`/`"3bit"`) | 1 = 2 bits, 2 = 3 bits |
| `Tile.Palette.Colors[16] {R,G,B}` | `palettes[id == tile.palette].colors[16]` (`"$xxxx"`) | **Mots NeoGeo exacts** : `int(s[1:], 16)`, plus aucune conversion |
| `Sprite.Scb1Address` | `object.source.sprite * 64` | Ordre matériel d'origine ; `source` peut être **absent** (clé omise), `null` ou sans `sprite` : lire `(o.get("source") or {}).get("sprite")` et retomber sur l'ordre de `objects` |
| — | `object.id`, `hidden`, `locked`, `scene.id`, `autoAnimation`, `backdrop` (facultatif) | Nouveautés v2, ignorables par les scripts |
| `FixPalettes[16]` | `fixLayer.palettes[16]` (ids) → `palettes` | |
| `FixLayerItems[1200]` (lignes 2–31, par ligne) | `fixLayer.cells[32]` (lignes 0–31) | Chaque ligne = 40 mots hexa (4 chiffres) séparés par un espace, `pal<<12 \| tile` : `w = int(cells[row].split()[col], 16)` ; l'ancien `FixLayerItems[x + y*40]` correspond à `cells[y + 2]` |

## 3. Lecteur commun proposé (Python)

À placer par exemple dans `tools/ngp_io.py`. Il renvoie **toujours une vue v2** : les scripts migrés ne voient plus jamais de v1.

```python
"""Reads .ngp projects (v1 ScreenGeneo/vram_dump.lua or v2 NeoSprites Workshop)
and always returns a v2-shaped dict. See NeoSpritesWorkshop
docs/plan/reference/ngp-v2-migration-for-scripts.md."""
import json
import zlib


def _raw_json(path):
    data = open(path, "rb").read()
    if data[:1] == b"\x78":
        data = zlib.decompress(data)
    return json.loads(data.decode("utf-8"))


def _v1_color_to_word(c, scaled):
    """v1 stores 8 bit components; see legacy-ngp-format.md §3 and §3bis."""
    if scaled:  # tools/vram_dump.lua: c5 * 255 // 31, dark bit lost
        r, g, b = (round(c[k] * 31 / 255) for k in ("R", "G", "B"))
        dark = 0
    else:       # ScreenGeneo: bits 7-4 = c4..1, bit 3 = c0, bit 2 = dark
        r, g, b = (c[k] >> 3 for k in ("R", "G", "B"))
        dark = (c["R"] >> 2) & 1
    return (dark << 15 | (r & 1) << 14 | (g & 1) << 13 | (b & 1) << 12
            | (r >> 1) << 8 | (g >> 1) << 4 | (b >> 1))


def _v1_to_v2(p):
    colors = [c for s in p["Sprites"] for col in [s] + s.get("StickySprites", [])
              for t in col["Tiles"] for c in t["Palette"]["Colors"]]
    colors += [c for pal in p.get("FixPalettes") or [] for c in pal["Colors"]]
    scaled = any((c[k] & 3) for c in colors for k in ("R", "G", "B"))
    palettes, index = [], {}

    def pal_id(pal):
        words = tuple(_v1_color_to_word(c, scaled) for c in pal["Colors"])
        if words not in index:
            index[words] = len(palettes)
            palettes.append({"id": len(palettes), "name": None,
                             "colors": ["$%04X" % w for w in words]})
        return index[words]

    objects = []
    for s in p["Sprites"]:
        cols = [s] + s.get("StickySprites", [])
        objects.append({
            "name": s.get("Name"), "x": s["PositionX"], "y": s["PositionY"],
            "shrinkV": s.get("ShrinkingV", 255),
            "source": {"sprite": s["Scb1Address"] // 64} if "Scb1Address" in s else None,
            "columns": [{"shrinkH": c.get("ShrinkingH", 15), "tiles": [
                {"tile": t["TileNumber"], "palette": pal_id(t["Palette"]),
                 "flipH": t["FlipH"], "flipV": t["FlipV"],
                 "anim": ("none", "2bit", "3bit")[t.get("AutoAnim", 0)]}
                for t in c["Tiles"]]} for c in cols]})
    fix_ids = [pal_id(pal) for pal in p.get("FixPalettes") or []]
    return {"format": "neosprites-project", "version": 2, "game": p["GameCode"],
            "palettes": palettes,
            "fixLayer": {"palettes": fix_ids, "v1Items": p.get("FixLayerItems") or []},
            "scenes": [{"name": None, "objects": objects}]}


def load_project(path):
    p = _raw_json(path)
    if p.get("format") == "neosprites-project":
        if p["version"] > 2:
            raise ValueError(f"{path}: unsupported project version {p['version']}")
        return p
    return _v1_to_v2(p)


def palette_words(project, palette_id):
    pal = next(p for p in project["palettes"] if p["id"] == palette_id)
    return [int(c[1:], 16) for c in pal["colors"]]


def scene(project, name=None):
    scenes = project["scenes"]
    return scenes[0] if name is None else next(s for s in scenes if s["name"] == name)
```

Remarques :
- La branche v1 ne sert que pendant la transition. Elle reproduit en Python les règles de `legacy-ngp-format.md` §4 sans la déduplication ordonnée exacte ; elle suffit aux scripts, qui n'ont pas besoin d'un ordre de palettes compatible avec l'ancien ASM.
- Le fix layer v1 reste exposé tel quel (`v1Items`) : les scripts actuels l'ignorent. À compléter si un script en a besoin.
- Après la migration complète, supprimer `_v1_to_v2` et `_v1_color_to_word`.

## 4. Script par script (NeoBubbleMan)

| Script | Changement |
|---|---|
| `tools/ngp_frames.py` | `load_project`. Boucle `for o in scene(p)["objects"]` ; `name = o["name"]` ; `columns = o["columns"]` ; `rows = len(columns[0]["tiles"])` ; `o["y"]` au lieu de `PositionY`. Palettes : `palette_words(p, t["palette"])` remplace `neogeo_color(...)`, qui peut alors être supprimée. Attribut de tuile : `((t["tile"] >> 16) & 15) << 4 \| int(t["flipV"]) << 1 \| int(t["flipH"])`. |
| `tools/ngp_arena.py` | Tri : `sorted(objects, key=lambda o: (o.get("source") or {}).get("sprite", 1 << 30))`, en gardant l'ordre de la liste pour les objets sans `source`. Zoom : `o["shrinkV"]` et `c["shrinkH"]` pour chaque colonne. Animation : `{"none": 0, "2bit": 1, "3bit": 2}[t["anim"]] << 2`. Couleurs via `palette_words`. Importer `SCREEN_HEIGHT` et les aides depuis `ngp_io` plutôt que depuis `ngp_frames`. |
| `tools/sphere_tables.py` | `bubble = next(o for o in scene(p)["objects"] if o["name"] == "bubble")` ; `colors = palette_words(p, bubble["columns"][0]["tiles"][0]["palette"])`. Vérifier ensuite le code qui exploitait les couleurs RVB : on reçoit désormais des mots NeoGeo. |
| `tools/ngp_preview.py` | Même parcours que `ngp_frames.py`. Pour l'aperçu, on peut aussi appeler `neosprites render <f.ngp> <out.png>` (T13), qui gère les zooms et le fix. |
| `tools/vram_dump.lua` | Trois options : (a) le laisser produire du v1, que l'import accepte (aucun travail) ; (b) lui faire écrire du v2 (couleurs = mots bruts lus à `$400000`, sans conversion ; regrouper les colonnes sticky en `columns`) ; (c) le remplacer par la commande de capture du plugin `neosprites` (`.nscap`) suivie d'une extraction. Recommandé : (a) tant que ça suffit, puis (c). |
| `Makefile` | La règle `$(GENPATH)/%.s: assets/%.ngp` → `$(NEO_GEN) $< $@` est inchangée (`codegen` lit v1 et v2). La cible `edit` peut pointer vers la nouvelle application (même ligne de commande). |

## 5. Points d'attention

- **Couleurs** : les scripts actuels perdent le bit sombre (`neogeo_color`, et `vram_dump.lua` ne le lit pas). Avec le v2, les mots sont exacts : certains `dc.w` générés peuvent donc changer d'un bit (bit 15). C'est une correction, mais il faut la vérifier visuellement.
- **Nombre de tuiles par colonne** : le v2 garantit en principe la même hauteur pour toutes les colonnes d'un objet. Garder les contrôles existants (`any(len(c["tiles"]) != rows …)`) pendant la transition.
- **Hauteur matérielle** (`size`, D11) : un objet peut porter un membre facultatif `size` (taille SCB3) plus petit que le nombre de tuiles de ses colonnes (tuiles lues avec un `shrinkV` < 255, importées depuis une capture). Un script qui écrit SCB3 doit utiliser `o.get("size", len(o["columns"][0]["tiles"]))` et écrire toutes les tuiles dans SCB1. Les fichiers convertis depuis le v1 n'ont jamais de `size`.
- **Plusieurs scènes** : un fichier v2 peut en contenir plusieurs. Si un script doit traiter une scène précise, lui passer son nom en argument.
- **Ordre des objets** : en v2, l'ordre de `objects` est l'ordre d'émission et de priorité choisi dans l'éditeur ; `source.sprite` est l'ordre de la capture d'origine. `ngp_arena.py` utilise le second : à confirmer selon l'intention.

## 6. Procédure de validation

1. Avant toute modification : `make` puis copie de `gen/` dans `gen.before/`.
2. Convertir les `.ngp` en v2 (en gardant les originaux, par exemple en `.v1.bak`), migrer un script, relancer `make`.
3. `diff -r gen.before gen` : seules des différences de couleurs (bit sombre) sont acceptables, et chacune doit être expliquée.
4. Lancer le jeu (`make mame` / `make test`) et comparer visuellement les captures dans `mame/snap`.
5. Une fois tous les scripts migrés, retirer la branche v1 de `ngp_io.py`.
