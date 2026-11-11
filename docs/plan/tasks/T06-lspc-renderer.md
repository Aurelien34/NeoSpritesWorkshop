# T06 — Moteur de rendu LSPC + fix layer

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T06-lspc-renderer) |
| Dépend de | T03, T05 |
| Débloque | T09, T13, T22, T23 |
| Parallélisable avec | T04, T07, T08, T11 |
| Taille | L |
| Fichiers possédés | `src/NeoGeo.Core/Video/Rendering/**`, `tests/NeoGeo.Core.Tests/Video/Rendering/**` |

## Objectif

Produire, à partir d'un `VideoState` et d'un `RomSet`, l'image **exacte** que montrerait la NeoGeo/MAME, y compris zooms, chaînes sticky, auto-animation, limites matérielles et fix layer. Le moteur fournit aussi les informations de **sélection au pixel** pour l'éditeur.

## Contexte à lire

- `reference/neogeo-hardware.md` en entier.
- MAME `src/mame/neogeo/neogeo_spr.cpp` : `draw_sprites`, `draw_fixed_layer`, `zoom_x_tables`, gestion de `zoomy`, taille 33+, sticky, `max_sprite_index`. **Porter cette logique fidèlement** (en citant les lignes correspondantes de MAME dans les commentaires, avec la version de MAME).
- Ancien code (référence de ce qu'il **ne** faisait **pas**) : `SpriteManager.RenderObject`.

## Spécification

1. `FrameBuffer` : `PixelBuffer Image` (ARGB32), `ushort[] OwnerSprite` (index du sprite matériel par pixel, `0xFFFF` = aucun), `ushort[] OwnerTile` facultatif (index de la tuile dans le sprite) et `bool[]`/bitset « pixel fix ».
2. `RenderOptions` :
   - zone de rendu : `Visible` (320×224) ou `FullPlane` (512×512, pour montrer le hors-écran dans l'éditeur) ;
   - couches : backdrop, sprites, fix ;
   - `AutoAnimFrameOverride` (null = valeur de l'état) ;
   - `EnforceSpriteLimits` (381/frame, 96/ligne ; vrai par défaut) ;
   - `HighlightSprites` (ensemble d'index à teinter) ;
   - `SpriteFilter` (n'afficher qu'un sous-ensemble : utile pour la vignette d'un objet).
3. `LspcRenderer.Render(VideoState, RomSet, RenderOptions, FrameBuffer)` :
   - rendu **ligne par ligne** : pour chaque ligne, construire la liste des sprites actifs (chaînes sticky résolues, hauteur et zoom V hérités), puis dessiner chaque sprite avec le zoom H par table et la ligne source via la ROM L0 ;
   - auto-animation appliquée au numéro de tuile ;
   - palettes converties une fois par rendu (cache ARGB des 256 palettes de la banque active) ;
   - **aucune allocation** par frame après le premier appel (buffers réutilisés).
4. `FixRenderer` : 40×32 tuiles, palette = bits 15–12, transparence de l'index 0, source jeu ou BIOS selon le registre, au-dessus des sprites.
5. `ObjectRenderer` (aide pour les vignettes et l'export PNG) : rend une chaîne de sprites isolée dans un `PixelBuffer` ajusté à sa taille, zoom compris. Il construit un `VideoState` temporaire ou suit un chemin dédié qui réutilise le même code de ligne.
6. Performances : < 2 ms par frame 320×224 avec 381 sprites en Release, sur une machine de bureau. Fournir un micro-benchmark (BenchmarkDotNet facultatif ; à défaut, un test chronométré `[Trait("Category","Perf")]`).

## Critères d'acceptation

- [ ] Tests unitaires avec ROM synthétiques : sprite simple, retournements, zoom H 0/7/15, zoom V 0/128/255, chaîne sticky de 3 colonnes à zooms H différents, bouclage X à 512, Y négatif, taille 32 et 33, auto-anim 2 et 3 bits, limite de 96 sprites par ligne, priorité entre sprites, transparence, fix au-dessus.
- [ ] `OwnerSprite` correct dans ces scénarios.
- [ ] Tests dorés (T09) : écart nul pixel pour pixel avec les PNG de MAME sur le corpus. Si un écart subsiste et vient de MAME lui-même, le documenter.
- [ ] Objectif de performance atteint.

## Notes de passation

_(à remplir par l'agent)_
