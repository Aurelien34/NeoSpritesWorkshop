# Référence matériel NeoGeo (vidéo)

Synthèse pour les agents. **En cas de doute ou de contradiction, la source de MAME fait foi** :

- `src/mame/neogeo/neogeo_spr.cpp` / `neogeo_spr.h` — LSPC : sprites, zoom, auto-animation, fix layer ;
- `src/mame/neogeo/neogeo_v.cpp` — palettes, conversion couleur (`create_rgb_lookups`) ;
- `src/mame/neogeo/neogeo.cpp` — définitions des ROM, régions (`sprites`, `fixed`, `fixedbios`, `zoomy`).

Documentation complémentaire : <https://wiki.neogeodev.org> (pages *Sprites*, *SCB1*–*SCB4*, *Sprite graphics format*, *Fix layer*, *Colors*, *Auto animation*, *Sprite shrinking*).

Les points marqués ⚠ n'ont pas été vérifiés contre MAME lors de la rédaction du plan : la tâche concernée doit les confirmer et corriger ce document.

---

## 1. Écran

- Résolution visible : **320 × 224**. Coordonnées sprites sur 9 bits (0–511) avec bouclage.
- Lignes visibles : 16 à 239 du balayage (⚠ confirmer l'origine exacte utilisée par MAME pour la `visible_area`).
- Le fix layer couvre 40 × 32 tuiles de 8×8 ; les lignes 0–1 et 30–31 sont hors de l'écran visible.

## 2. VRAM (mots de 16 bits, adresses en mots)

MAME stocke la VRAM dans `m_videoram` : **0x8800 mots** (34 816).

| Plage | Contenu |
|---|---|
| `$0000–$6FFF` | **SCB1** : tilemaps des sprites, 64 mots par sprite (32 tuiles × 2 mots), sprites 0–447 |
| `$7000–$74FF` | **Fix map** : 40 colonnes × 32 lignes, **rangement par colonne** : `adr = $7000 + col*32 + row` |
| `$7500–$7FFF` | Extension / usage BIOS (non utilisé par l'outil) |
| `$8000–$81FF` | **SCB2** : zoom (shrink), 1 mot par sprite |
| `$8200–$83FF` | **SCB3** : position Y, sticky, taille, 1 mot par sprite |
| `$8400–$85FF` | **SCB4** : position X, 1 mot par sprite |
| `$8600–$87FF` | Listes de sprites internes au LSPC |

### SCB1 — deux mots par tuile (tuile `t` du sprite `s` : `$0000 + s*64 + t*2`)

| Mot | Bits | Signification |
|---|---|---|
| pair | 15–0 | Numéro de tuile, bits 15–0 |
| impair | 15–8 | Numéro de palette (0–255) |
| impair | 7–4 | Numéro de tuile, bits 19–16 |
| impair | 3 | Auto-animation 3 bits (8 frames) |
| impair | 2 | Auto-animation 2 bits (4 frames) |
| impair | 1 | Miroir vertical |
| impair | 0 | Miroir horizontal |

### SCB2

| Bits | Signification |
|---|---|
| 11–8 | Zoom horizontal (0–15, **15 = pleine largeur 16 px**, n → n+1 pixels) |
| 7–0 | Zoom vertical (0–255, **255 = pleine hauteur**) |

### SCB3

| Bits | Signification |
|---|---|
| 15–7 | Position Y codée : `Y = 496 − valeur` (convention utilisée par l'ancien outil) |
| 6 | **Sticky** : le sprite se colle à droite du précédent |
| 5–0 | Hauteur en tuiles (0–32 ; **33 et plus** = cas spécial de bouclage, ⚠ voir MAME) |

### SCB4

| Bits | Signification |
|---|---|
| 15–7 | Position X (0–511) |

## 3. Chaînes sticky

- Un sprite avec le bit sticky **hérite** du précédent : position Y, hauteur, zoom vertical.
- Sa position X = X du précédent + largeur effective du précédent (`zoomH + 1`), modulo 512. Le zoom horizontal est **propre à chaque sprite** de la chaîne.
- Les champs Y/taille/X d'un sprite sticky sont ignorés par le matériel. L'ancien outil les écrit à 0 sauf la taille (cf. `asm-output.md`).

## 4. Ordre d'affichage et limites

- Le LSPC parcourt les sprites dans l'ordre des index ; un index plus élevé est dessiné **par-dessus**.
- Au plus **381 sprites** par frame et **96 sprites par ligne** (les suivants ne sont pas affichés). ⚠ Vérifier dans MAME le traitement du sprite 0 et la borne exacte. L'ancien outil considère 380 sprites et 240 palettes de sprites (palettes 16–255) disponibles pour une scène.
- L'index de couleur **0 de chaque palette est transparent** pour les sprites et le fix.
- Couleur de fond (backdrop) : dernière couleur de la palette RAM active (palette 255, couleur 15).
- Le fix layer est dessiné au-dessus de tous les sprites.

## 5. Zoom (shrink)

- **Horizontal** : MAME utilise une table fixe de 16 motifs × 16 pixels indiquant quels pixels de la tuile sont dessinés pour chaque valeur de zoom (`zoom_x_tables`). Porter cette table telle quelle.
- **Vertical** : le matériel utilise la **ROM L0** (`000-lo.lo`, région MAME `zoomy`, 128 Kio, fournie par le BIOS `neogeo.zip`). Pour une valeur de zoom et une ligne du sprite, elle donne la tuile et la ligne dans la tuile à afficher. La seconde moitié du sprite est obtenue en miroir. Porter la logique de `neogeo_spr.cpp` (`draw_sprites`), y compris le cas de la taille 33+.
  - ✅ (T03, MAME 0.276) MAME lit `m_region_zoomy[(zoom_y << 8) | zoom_line]` (`zoom_line` 0–255, déjà mis en miroir pour la seconde moitié) : seuls les **64 premiers Kio** de la L0 servent. Octet lu : bits 7–4 = tuile dans la colonne (0–15), bits 3–0 = ligne dans la tuile ; pour la moitié inversée, `ligne ^= 0x0F`, `tuile ^= 0x1F`. Pour le zoom 255, l'entrée de la ligne n vaut n (vérifié sur `000-lo.lo`). Accès : `NeoGeo.Core.Rom.ZoomRom`.
- Le rendu correct impose un **rendu ligne par ligne** (comme le matériel/MAME), pas un redimensionnement d'image.

## 6. Auto-animation

- Registre `REG_LSPCMODE` (`$3C0006`) : bits 15–8 = vitesse (le compteur avance toutes les `vitesse + 1` frames), bit 3 = auto-animation désactivée.
- Dans une capture MAME : `m_auto_animation_speed`, `m_auto_animation_disabled`, `m_auto_animation_counter`, `m_auto_animation_frame_counter` (composant `:spritegen`).
- Tuile avec bit 3 (SCB1) : les **3 bits de poids faible** du numéro de tuile sont remplacés par `compteur & 7`. Sinon avec bit 2 : les **2 bits** par `compteur & 3`. Le bit 3 est prioritaire.

## 7. Couleurs

Mot de 16 bits :

| Bit | 15 | 14 | 13 | 12 | 11–8 | 7–4 | 3–0 |
|---|---|---|---|---|---|---|---|
| | Sombre | R0 | G0 | B0 | R4–R1 | G4–G1 | B4–B1 |

- 5 bits par composante + un bit « sombre » commun ; **on stocke toujours le mot brut**, jamais du RVB.
- Conversion vers RVB pour l'affichage : **formule de MAME** (vérifiée sur la balise `mame0276` par T01, portée dans `NeoGeo.Core.Graphics.NeoColorTables`) :
  - composante 5 bits `c = C4..C1 << 1 | C0` (`paletteram_w`) ; chaque bit attaque un DAC à résistances 3900, 2200, 1000, 470, 220 Ω (bits 0 à 4) ;
  - **le bit sombre (15) ajoute une résistance de tirage à la masse de 8200 Ω : il assombrit légèrement** la couleur (ex. `$7FFF` → `#FFFFFF`, `$FFFF` → `#FBFBFB`). Il ne sert pas de bit de poids faible supplémentaire : l'ancien outil, qui l'interprétait comme un bit éclaircissant, avait tort ;
  - le mode « shadow » de l'écran (`set_screen_shadow`, pens à `+0x2000`) ajoute un tirage de 150 Ω (8200 ∥ 150, tronqué à 147 Ω, avec le bit sombre) ;
  - les quatre jeux de poids partagent l'échelle du jeu normal (sortie maximale = 255), arrondi `int(x + 0.5)` (`compute_resistor_weights` / `combine_weights`, `src/emu/video/resnet.*`).
  - Niveaux obtenus (normal) : `0 8 14 22 30 38 44 52 65 73 79 86 95 103 109 117 138 146 152 160 169 176 182 190 203 211 217 225 233 241 247 255` ; avec bit sombre : `0 8 14 21 30 38 44 51 64 71 77 85 94 101 107 115 136 144 150 158 166 174 180 188 200 208 214 221 230 238 244 251`.
- Palette RAM : **2 banques** de 256 palettes × 16 couleurs (4096 mots par banque) ; la banque active est sélectionnée par registre (`m_palette_bank` dans MAME).
- Convention : palettes 0–15 pour le fix layer.

## 8. Format des tuiles de sprites (C-ROM)

- Tuile 16×16, 4 bits par pixel, **128 octets**.
- Composée de 4 blocs 8×8 dans l'ordre : **haut-droite, bas-droite, haut-gauche, bas-gauche** (décalages X `{8,8,0,0}`, Y `{0,8,0,8}`).
- Chaque ligne d'un bloc = 4 octets = 4 plans de bits ; le **bit 0 de chaque octet est le pixel le plus à gauche**. Plans 0 et 1 viennent de la C-ROM impaire (c1, c3…), plans 2 et 3 de la paire (c2, c4…).
- Les C-ROM vont par paires. Dans MAME elles sont chargées en `ROM_LOAD16_BYTE` dans la région `sprites`, puis réarrangées (`optimize_sprite_data`). **Pour décoder une région `sprites` de MAME, suivre exactement la logique de MAME.** L'ancien outil entrelace les fichiers par paires d'octets (`c1[i], c1[i+1], c2[i], c2[i+1]`) puis lit 4 octets par ligne : équivalent pour les jeux standard.
- Certains jeux ont des agencements de banques particuliers (ancien `CRomBankDefinition.cs` : aof, kizuna, kof95, whp), qui correspondent à des `ROM_CONTINUE`/remplissages dans `neogeo.cpp`. Un dump de la région MAME les règle automatiquement.
- Numéro de tuile sur 20 bits ; si le numéro dépasse la ROM, MAME applique un masque (`m_sprite_gfx_address_mask`). Reproduire ce comportement.

## 9. Format des tuiles du fix layer (S-ROM / SFIX)

- Tuile 8×8, 4 bits par pixel, **32 octets**.
- Les octets sont rangés par paires de colonnes : décalages `{0x10, 0x18, 0x00, 0x08}` pour les colonnes `{0–1, 2–3, 4–5, 6–7}`, puis `+ ligne`. Dans chaque octet, **le quartet de poids faible est le pixel de gauche**.
- Source : S-ROM du jeu (`*.s1`, région `fixed`) ou SFIX du BIOS (région `fixedbios`), selon `m_fixed_layer_source`. Certains jeux tardifs utilisent une commutation de banques du fix (hors périmètre pour l'instant).
- Fix map : mot = `palette (bits 15–12) | tuile (bits 11–0)`.

## 10. Données MAME utiles (composant / élément de sauvegarde)

✅ **Confirmé par T02 sur MAME 0.276** (exécution réelle sur `pbobblen`, `mslug`, `samsho4`, `lastbld2`). Clé Lua : `manager.machine.devices[<composant>].items[<clé>]` → index pour `emu.item(index)`. Appels exacts et pièges : `capture-format.md` §5.

| Donnée | Composant | Clé de l'élément | Taille × nombre |
|---|---|---|---|
| VRAM | `:spritegen` (`neosprite_opt`) | `0/m_videoram` | 2 × 0x8800 |
| Palette RAM (2 banques) | driver racine `:` | `0/m_paletteram` | 2 × 0x2000 |
| Banque de palette | `:systemlatch` (HC259) | `0/m_q`, **bit 7** (0 ou 1) | 1 × 1 |
| Ombre d'écran (shadow) | `:systemlatch` | `0/m_q`, bit 0 | 1 × 1 |
| Banque de palette (copie du driver) | `:` | `0/m_palette_bank` (0 ou 0x1000) | 4 × 1 |
| Auto-animation | `:spritegen` | `0/m_auto_animation_speed`, `0/m_auto_animation_disabled`, `0/m_auto_animation_counter`, `0/m_auto_animation_frame_counter` | 1 × 1 chacun |
| Source du fix | `:spritegen` | `0/m_fixed_layer_source` | 1 × 1 |
| Modulo / offset / tampon de lecture VRAM | `:spritegen` | `0/m_vram_modulo`, `0/m_vram_offset`, `0/m_vram_read_buffer` | 2 × 1 chacun |

- ⚠ Les éléments du driver racine (`:`) sont **invisibles** via `device.items` quand la description du jeu contient un `/` (cas fréquent). Repli : recherche de l'unique élément de 2 × 0x2000 par `emu.item(i)`, et banque active lue sur `:systemlatch`. Voir `capture-format.md` §5.
- Lecture de la VRAM par `REG_VRAMADDR` : MAME masque les adresses ≥ 0x8000 avec `0x87FF` (d'où 0x8800 mots) et charge `m_vram_read_buffer` immédiatement ; cette méthode modifie donc l'état du LSPC.

### Régions mémoire (MAME 0.276, système à cartouche)

| Région | Tag MAME | Contenu (vérifié octet par octet contre les zips) |
|---|---|---|
| Sprites (C-ROM) | `:cslot1:sprites` | Brut : paires de C-ROM entrelacées comme `ROM_LOAD16_BYTE` (octet pair = C-ROM impaire c1/c3/c5…, octet impair = C-ROM paire c2/c4/c6…). |
| Fix du jeu (S-ROM) | `:cslot1:fixed` | Copie brute du `.s1`. |
| Fix du BIOS | `:fixedbios` | Copie brute de `sfix.sfix`. |
| Zoom vertical (L0) | `:spritegen:zoomy` | Copie brute de `000-lo.lo` (128 Kio). |

Décodage d'une tuile depuis la région sprites brute (porté de `neosprite_regular_device::draw_pixel` et `neosprite_optimized_device::optimize_helper`) :

- 128 octets par tuile ; octets `0x40–0x7F` = moitié **gauche** (x 0–7), octets `0x00–0x3F` = moitié **droite** (x 8–15) ; 4 octets par ligne (`ligne * 4`).
- Dans chaque groupe de 4 octets `b0 b1 b2 b3` : pixel x (0–7 dans la demi-tuile) = `bit_x(b0) | bit_x(b2) << 1 | bit_x(b1) << 2 | bit_x(b3) << 3` (bit 0 = pixel le plus à gauche). C'est équivalent à l'ordre de l'ancien outil (`c1[i], c1[i+1], c2[i], c2[i+1]` = plans 0, 1, 2, 3), avec un rangement différent des octets.
- Masque d'adresse : taille de la région arrondie à la puissance de 2 supérieure, moins 1 ; une tuile au-delà de la fin de la région mais sous le masque est **transparente** (tampon complété par des zéros). ✅ (T03) `get_region_mask` s'applique à l'adresse décodée (`(code << 8) | (ligne << 4)`) ; en tuiles : `puiss2sup(taille) / 128 − 1` (ex. `pbobblen`, région de 5 Mio → masque de 8 Mio). Porté dans `SpriteTileSet.AddressMask`.
- Fix : MAME masque l'adresse octet avec `taille − 1` (sans arrondi), soit `(taille − 1) / 32` en tuiles (`FixTileSet.AddressMask`). Commutation de banques du fix (Garou, MSlug 3, KOF2000) seulement si la S-ROM dépasse 128 Kio (`addr_mask > 0x1ffff`).
- ⚠ Cartouches chiffrées (hors périmètre, D4) : non vérifié si le déchiffrement des sprites se fait dans la région et si le fix extrait des sprites est exposé comme région.
