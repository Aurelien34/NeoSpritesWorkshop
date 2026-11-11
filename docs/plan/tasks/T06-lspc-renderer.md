# T06 — Moteur de rendu LSPC + fix layer

| Champ | Valeur |
|---|---|
| Statut | terminé |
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

- [x] Tests unitaires avec ROM synthétiques : sprite simple, retournements, zoom H 0/7/15, zoom V 0/128/255, chaîne sticky de 3 colonnes à zooms H différents, bouclage X à 512, Y négatif, taille 32 et 33, auto-anim 2 et 3 bits, limite de 96 sprites par ligne, priorité entre sprites, transparence, fix au-dessus.
- [x] `OwnerSprite` correct dans ces scénarios.
- [ ] Tests dorés (T09) : écart nul pixel pour pixel avec les PNG de MAME sur le corpus. Si un écart subsiste et vient de MAME lui-même, le documenter. _(Relève de T09 ; vérification ponctuelle faite par T06, voir les notes : 184 captures réelles sur 187 identiques.)_
- [x] Objectif de performance atteint.

## Notes de passation

**Livré** (branche `task/T06-lspc-renderer`, `src/NeoGeo.Core/Video/Rendering/`, namespace `NeoGeo.Core.Video`) :

- `LspcRenderer` : port de MAME 0.276 `neogeo_spr.cpp` (`parse_sprites`, `draw_sprites`, `sprite_on_scanline`, `zoom_x_tables`) et de `neogeo_v.cpp` (`screen_update`, `set_pens`), lignes de MAME citées dans les commentaires. Rendu ligne par ligne : liste des sprites de la ligne (sprites 0–380, 96 au plus), entrée supplémentaire « sprite 0 », chaînage sticky le long de la liste, zoom H par table, zoom V par la L0 avec seconde moitié en miroir, repli de la taille ≥ 33, auto-animation, retournements, masque d'adresse des tuiles, banque de palette, pens « shadow », couleur de fond. Le rendu est généralisé à une fenêtre du plan 512 × 512 qui boucle ; pour l'aire visible, c'est exactement le découpage de MAME (X entre 320 et 496 ignoré, bouclage au-delà).
- `FixRenderer` : port de `draw_fixed_layer` (source jeu ou BIOS, masque de la S-ROM, commutation de banques Garou et KOF2000), utilisable seul (dessine par-dessus la cible).
- `ObjectRenderer` + `SpriteChainBounds` : mesure et rendu d'une chaîne sticky seule dans une image ajustée (même code de ligne, fenêtre placée sur la chaîne, filtre de sprites, sans limites matérielles).
- `RenderOptions` (record immuable), `RenderArea`, `RenderLayers`, `FixBankType`, `SpriteSet` (bitmap 0–511), `FrameBuffer` (`Image`, `OwnerSprite`, `OwnerTile`, `FixMask`).
- Aucune allocation après le premier rendu (test avec `GC.GetAllocatedBytesForCurrentThread`), ni LINQ dans le moteur ; l'état n'est jamais modifié (la liste de sprites que MAME écrit en VRAM `$8600` est reconstruite dans un tampon privé). Une instance par thread.

**Tests** (`tests/NeoGeo.Core.Tests/Video/Rendering/`, 268 cas dont 3 `RequiresRoms` et 3 `Perf`) :

- `MameReference` : translittération littérale et non optimisée du C++ de MAME (mêmes noms, bitmap 384 × 264), servant d'oracle. `MameEquivalenceTests` : 120 états vidéo aléatoires (VRAM entièrement aléatoire puis biaisée : chaînes, tailles 0/32/33+, bords, zooms ; scènes peu denses à très denses), fix à banques, identiques pixel pour pixel. Vérifié par mutation : huit erreurs injectées dans le moteur (limite à 95, 380 sprites, `rows >= 0x20`, sans entrée sprite 0, pas de chaîne, borne de X, masque d'animation, miroir de tuile) font toutes échouer la suite.
- `LspcRendererSpriteTests`, `FixRendererTests`, `LspcRendererOptionsTests`, `ObjectRendererTests`, `SpriteSetTests` : scénarios de la fiche avec des attentes écrites à la main d'après le matériel (pas d'après l'oracle), image **et** `OwnerSprite`/`OwnerTile`/`FixMask` vérifiés sur chaque pixel : les 16 tables de zoom H, zoom V 0/1/127/128/254/255, tailles 32 et 33+, chaîne à 3 colonnes, bouclages, auto-animation, limites 96 et 381, priorité, sprite 0, couches, filtre, surlignage, plan complet.
- `RealRomRenderTests` (`RequiresRoms`) : la table L0 générée par sa règle est identique à `000-lo.lo` ; scènes aléatoires sur les tuiles réelles de `pbobblen` et `mslug` identiques à l'oracle ; chronométrage sur `lastbld2`.
- `RenderPerfTests` (`Perf`) : `dotnet test -c Release --filter Category=Perf --logger "console;verbosity=detailed"`.

**Vérification ponctuelle contre MAME réel** (hors dépôt, à refaire proprement par T09) : avec le plugin prototype de T02 copié dans le dossier temporaire de la session et MAME lancé sans fenêtre (`-video none -sound none`, rien d'écrit dans `C:\MameNew`), 187 captures (VRAM, palettes, registres, PNG) de 11 jeux laissés en démonstration (`mslug`, `aof`, `samsho4`, `kof97`, `lastbld2`, `pbobblen`, `magdrop2`, `rbff1`, `wjammers`, `twinspri`, `gpilots`, 17 instants chacun, régions ROM dumpées par le plugin). **184 sur 187 sont identiques au PNG de MAME, pixel pour pixel**, zooms compris. Les 3 autres diffèrent sur une bande de lignes contiguës (`lastbld2` : lignes 51–75 et 8–15 ; `mslug` : 1 pixel de la ligne 0). Pour le premier cas, la VRAM capturée montre le sprite manquant déjà masqué (`SCB3 = 0`) alors que ses tuiles sont encore en SCB1 : la VRAM a changé pendant la frame, ce qu'une capture unique ne peut pas reproduire. Les deux autres n'ont pas été analysés (même hypothèse, non prouvée). Le banc de comparaison n'est pas commité (il lit le format brouillon du prototype).

**Mesures** (Release, machine de dev, meilleur lot de 40 frames) : frame 320 × 224, 381 sprites répartis pour atteindre 96 sprites par ligne, fix rempli : **≈ 1,05 ms** (1,04 à 1,07 selon les exécutions) ; mêmes sprites sur les tuiles réelles de `lastbld2` (96 Mio décodés) : 0,91 ms ; plan complet 512 × 512 sans limites : 1,54 ms. Objectif < 2 ms tenu. Répartition : effacement 0,01 ms, fix 0,06 ms, analyse des lignes 0,17 ms, pixels des sprites ≈ 0,7 ms. La boucle de pixels est sans branchement (sur des tuiles aléatoires, le test de transparence par pixel coûtait environ 30 %).

**Écarts et précisions au contrat** (README §3 mis à jour) :

- `Render(VideoState, SpriteTileSet, FixTileSet gameFix, FixTileSet biosFix, ZoomRom, RenderOptions, FrameBuffer)` : `RomSet` (T04) n'existe pas encore. La surcharge `Render(state, roms, opt, target)` est une ligne à ajouter par T04.
- `FrameBuffer.OwnerTile` est un `byte[]` (0–31, `0xFF` = aucune) et `FixMask` un `bool[]`, toujours alloués. `OwnerSprite` garde le sprite sous un pixel de fix. La cible doit avoir exactement la taille de l'aire (`FrameBuffer.Create(area)`), sinon `ArgumentException`.
- `FullPlane` : pixel (x, y) = coordonnée X du sprite et ligne visible y, l'écran visible occupe le coin haut gauche, les deux axes bouclent à 512. Les rangées 30–31 du fix sont en y = 224–239, les rangées 0–1 en y = 496–511 ; pas de fix ailleurs.
- `EnforceSpriteLimits = false` : sprites 0–447 (ceux qui ont une tilemap) et pas de limite par ligne. `SpriteFilter` n'agit que sur le dessin : les autres sprites comptent toujours dans la limite par ligne et dans les chaînes.
- `AutoAnimFrameOverride` remplace le compteur, pas le bit de désactivation de l'état.
- Ajouts : `RenderOptions.HighlightColor` (ARGB, alpha = force ; le fix n'est pas teinté), `RenderOptions.FixBankType`, `LspcRenderer.GetAreaSize` / `GetZoomColumns`, `ObjectRenderer.RenderFrame`.
- `ObjectRenderer` prend un `VideoState` et un index de sprite (n'importe quel sprite de la chaîne), pas un objet du projet : pour un `SpriteObject`, construire d'abord la VRAM (T12). La hauteur est celle de la fenêtre (`taille × 16`, 512 à partir de 32), zoom V compris dedans.
- Pas de classe `Compositor` (citée dans l'ancienne arborescence du README) : `LspcRenderer` compose les couches.
- Tests de performance : l'objectif de 2 ms n'est exigé que si `NSW_PERF_STRICT=1` (machine de bureau, Release) ; sinon la borne est large (8 ms en Release, 100 ms en Debug) pour ne pas faire échouer la CI partagée.
- Hors chemins possédés : `docs/plan/README.md` (§3) et `reference/neogeo-hardware.md` (points ⚠ des §1 à §5 confirmés, sprite 0, règle de la L0, modulo VRAM, banques du fix). Aucune erreur trouvée dans ce document, seulement des précisions. Le contrat du README a été mis à jour dans un commit distinct de celui du code.

**Points ouverts** :

- **Sprite 0** (fidèle à MAME, cf. `neogeo-hardware.md` §4) : il est redessiné après tous les autres sur chaque ligne non pleine, même avec une taille nulle. Une VRAM construite depuis un projet (T12, T15, T23) doit le parquer hors écran (`SCB4 = $BE00`) ou lui donner des tuiles vides, sinon une colonne parasite peut apparaître en X = 0.
- **T09** : prévoir que quelques captures diffèrent à cause d'écritures en VRAM pendant la frame ; choisir des instants calmes ou capturer deux frames consécutives. Le format `.nscap` ne transporte pas le type de banque du fix.
- **T04** : la table L0 se génère par une règle simple (`inverse_bits8(L xor $88) ≤ zoom`, vérifiée contre la ROM). Un repli sans `neogeo.zip` est possible dans `ZoomRom` ; décision à prendre par l'utilisateur, non fait ici.
- Commutation de banques du fix : vérifiée seulement contre le port littéral avec des données synthétiques (jeux chiffrés, D4).
- Question de T05 sur `VramModulo` : `u16` ajouté modulo `$8000`, sans effet sur le rendu (`neogeo-hardware.md` §6). Taille ≥ 33 : documentée au §5.
- Gain possible si nécessaire : vectoriser la boucle de pixels (non fait, la cible est tenue avec du code sûr et simple).

**Relecture avant fusion (Opus, session principale, courte pour ménager le quota)** : 429/429 tests Core avec `NSW_ROMS_DIR` (oracle = transcription littérale de MAME, 120 états aléatoires identiques, 8 bogues injectés détectés) ; vérification ad hoc contre MAME : 184/187 captures de 11 jeux identiques au pixel (écarts attribués à des écritures VRAM en cours de frame). Rendu d'une frame ≈ 1 ms. **À reporter** : `VramBuilder` (T12) laisse le sprite 0 à zéro (X = 0) ; il doit le garer hors écran (`SCB4 = $BE00`) avant d'être utilisé par T15/T23 (question 1 ci-dessus). Question 3 (générer la table L0 sans `neogeo.zip`) : à soumettre à l'utilisateur.
