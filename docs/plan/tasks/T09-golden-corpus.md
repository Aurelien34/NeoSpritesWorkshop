# T09 — Corpus de référence et tests dorés

| Champ | Valeur |
|---|---|
| Statut | terminé (fusionné le 2026-11-13, choix validés par l'utilisateur) |
| Dépend de | T04, T06, T08 |
| Débloque | validation de T06 ; non-régression continue |
| Parallélisable avec | T12, T14, T23 |
| Taille | M (dont une session avec l'utilisateur pour les captures) |
| Fichiers possédés | `tests/data/captures/**`, `tests/NeoGeo.Core.Tests/Golden/**`, `docs/plan/reference/golden-corpus.md` (à créer) |

## Objectif

Disposer d'un jeu de captures réelles accompagnées de l'image de MAME au même instant, pour vérifier le moteur de rendu au pixel près et prévenir les régressions.

## Contexte à lire

`reference/capture-format.md`, `tasks/T06-lspc-renderer.md`.

## Travail

1. Avec l'utilisateur, choisir 8 à 12 scènes qui couvrent :
   - un écran simple sans zoom ;
   - des **zooms** (Samurai Shodown 4, sélection et arènes ; King of Fighters, intro ; ou équivalent) ;
   - des **décors auto-animés** (Pulstar, Metal Slug : eau, feu) ;
   - beaucoup de sprites (limite des 96 par ligne) ;
   - des sprites hors écran et du bouclage ;
   - un fix layer riche (textes) ;
   - si possible, un jeu à agencement de C-ROM spécial (aof, kof95).
   Rester sur des jeux **non chiffrés**.
2. Produire les `.nscap` **avec** chunk `SNAP` et les commiter dans `tests/data/captures/` (aucune ROM). L'utilisateur a **accepté de versionner ces captures** (README Q6), à condition qu'elles ne contiennent aucune ROM. Jeux disponibles : `C:\MameNew\roms` (55 jeux). La production peut être scriptée sans interface, en s'inspirant de `C:\GitProjects\NeoBubbleMan\tools\test.lua` et `mame.ps1` (capture à un instant émulé donné, reproductible).
3. Tests `[Trait("Category","RequiresRoms")]` : pour chaque capture, charger le `RomSet` (cache ou zips via `NSW_ROMS_DIR`), rendre la frame et comparer au `SNAP` pixel pour pixel. En cas d'échec, écrire un PNG de différence dans le dossier de sortie du test.
4. `reference/golden-corpus.md` : liste des captures, ce que chacune teste, et la procédure pour en ajouter une.

## Critères d'acceptation

- [x] Au moins 8 captures commitées et documentées (11, dont 10 identiques à MAME).
- [x] Les tests passent (ou chaque écart restant est expliqué et lié à un ticket ou une fiche) : 10 réussis, 1 ignoré (effet de raster, ci-dessous).

## Notes de passation

> **2026-11-13, décisions de l'utilisateur** : liste des scènes acceptée ; les captures `.nscap` versionnées **gardent l'image de l'écran de MAME** (chunk `SNAP`, plutôt qu'une simple empreinte) ; effets de raster **non gérés, seulement signalés** (D12, fiche T30) ; `aof_title_raster` reste ignorée. Fusionné dans `main` (1 128 tests verts, 3 ignorés).

Réalisé sans l'utilisateur (indisponible) : **le choix des scènes est à valider** (liste ci-dessous, détail et procédure dans `reference/golden-corpus.md`).

**Scènes retenues** (11 captures de 8 jeux non chiffrés, démonstration sans entrée, frame émulée = `screen:frame_number()`) :

| id | Jeu, frame | Couvre |
|---|---|---|
| `magdrop2_portrait` | magdrop2, 2100 | écran simple sans zoom |
| `samsho4_fight_zoom` | samsho4, 15000 | zoom (combat dézoomé), décor auto-animé |
| `aof_story_zoom` | aof, 16200 | zoom (116 sprites), hors écran, texte ; agencement C-ROM d'aof |
| `lastbld2_ranking_zoom` | lastbld2, 19800 | texte zoomé, ROM de 48 Mio, auto-animation |
| `kof97_round_start` | kof97, 20400 | King of Fighters, lettres zoomées, 115 sprites |
| `mslug_title_scene` | mslug, 16200 | Metal Slug : décor auto-animé (eau), sprites chaînés |
| `pbobbl2n_many_sprites` | pbobbl2n, 7200 | beaucoup de sprites (161, jusqu'à 49 par ligne) |
| `samsho4_offscreen_wrap` | samsho4, 20400 | hors écran et bouclage (87 sprites en X > 304) |
| `aof_ranking_fix` | aof, 4800 | fix layer riche |
| `wjammers_court` | wjammers, 1500 | 87 sprites, bouclage, 47 par ligne |
| `aof_title_raster` | aof, 3000 | effet de raster (ignoré, ci-dessous) |

Écarts à la demande : la **limite des 96 sprites par ligne** n'est atteinte dans aucune des ≈ 300 frames de démonstration examinées (12 jeux, 20 s à 6 min ; métrique : pixels qui changent quand on lève la limite) : non couverte par le corpus, reste couverte par les tests synthétiques de T06. Pour l'atteindre, il faudrait jouer (`-Inputs`) ou chercher plus loin. **kof95** absent de `C:\MameNew\roms` ; **pulstar** ne démarre pas (« Required files are missing ») : Metal Slug et Samurai Shodown IV couvrent l'auto-animation.

**Production** : `tests/data/captures/tools/capture.ps1` (PowerShell) régénère tout le corpus depuis `scenes.json` (`-Only <id>` pour une scène ; `-Game … -Frames … -OutDir …` pour repérer des candidates ; `-Inputs` pour presser des entrées ; `-Trace` pour lister les écritures VRAM faites pendant l'affichage). MAME tourne dans un dossier temporaire (`-noreadconfig -noplugins`, `-homepath`, `-inipath`, `-cfg_directory`, `-nvram_directory`, `-snapshot_directory`, `-state_directory`, `-diff_directory`, `-input_directory`, `-comment_directory` redirigés, `-video none -sound none -nothrottle`) ; vérifié : aucun fichier modifié dans `C:\MameNew`. `tools/capture.lua` (`-autoboot_script`) charge par `require` le module `capture` du plugin `nsworkshop` du dépôt (via `package.path`, le global `lfs` étant posé à la main car `boot.lua` ne tourne pas) et capture dans le notificateur de fin de frame, exactement comme le plugin. ≈ 2 s par jeu. Le script écrit aussi `layouts/<jeu>.json` (fichiers ROM selon `-listxml` : noms, tailles, offsets, CRC ; pas de contenu), ce qui permet aux tests d'utiliser `ZipRomSource` sans MAME ni `GameCatalog`. Reproductibilité vérifiée : 9 scènes sur 11 sont reproduites à l'octet près (hors horodatage) ; lastbld2 et pbobbl2n varient d'une exécution à l'autre (horloge temps réel du MVS lue sur l'hôte, probablement) : une régénération peut changer la scène, la capture reste cohérente.

**Tests** (`tests/NeoGeo.Core.Tests/Golden/`) : `GoldenRenderTests` (théorie `RequiresRoms`, une ligne par scène, ≈ 4 s ; ROM depuis `NSW_ROM_CACHE_DIR` s'il est défini puis les zips de `NSW_ROMS_DIR`) ; en cas d'écart, `GoldenDiffs/<id>.png` (MAME | rendu | différences) dans le dossier de sortie. `GoldenSurveyTests` : aide au choix des scènes, ignorée sauf si `NSW_GOLDEN_SURVEY_DIR` est défini (écarts, contenu, planche contact). `GoldenCorpus` (scènes, layouts, `RomSetProvider` partagé), `GoldenComparer` (comptage, plages de lignes, PNG de différence). Câblage : aucun changement du `.csproj` (les fichiers sont lus dans `tests/data/captures`, trouvé en remontant depuis les binaires, comme `tests/data/legacy`).

**Résultats** : 10 captures identiques à MAME au pixel près ; **aucun écart imputable au moteur de rendu (T06)**. Pendant le repérage, 381 captures de 12 jeux : 374 identiques, les 7 autres (aof titre ×2, lastbld2 décor en feu ×5) sont toutes des effets de raster.

**Écart restant (non bloquant, pas un bogue du moteur)** :

- `aof_title_raster` : 15 950 pixels, lignes 73–221. Le logo « FIGHTING » est étiré par le jeu qui réécrit SCB3 à chaque ligne (`-Trace` : 159 écritures SCB3 pendant les lignes 79–238). MAME dessine chaque ligne avec la VRAM de cet instant (`neogeo_spr.cpp`, `sprite_line_timer_callback` → `update_partial(scanline - 1)` + `parse_sprites(scanline)`, tag `mame0276`) ; une capture n'a que la VRAM de fin de frame. Test ignoré avec cette raison. Même cause sur le décor en feu de lastbld2 (≈ 200 écritures SCB1 pendant l'affichage, bandes de 17 lignes ; décalage Y d'une ligne qui explique 69 % des pixels) — non retenu dans le corpus.
- **Suite possible** (fiche à créer si l'utilisateur le souhaite) : capturer les écritures VRAM pendant l'affichage (journal ligne par ligne via une tap d'écriture, comme `-Trace`) et les rejouer au rendu, ou au moins signaler dans l'app qu'une capture contient un effet de raster (le rendu diffère alors de l'écran de MAME). Concerne aussi T22 (vue de capture) et le point ⚠ de `capture-format.md` §3 (« cohérence exacte VRAM/SNAP ») : **confirmée** pour le compteur d'auto-animation et pour toute frame sans écriture pendant l'affichage.

**Hors chemins possédés** : aucun (pas de modification du `.csproj`, de `TestEnvironment.cs`, du plugin ni du moteur).

**À valider par l'utilisateur** : la liste des scènes ; l'absence de couverture réelle de la limite des 96 sprites ; le versionnement de `layouts/*.json` (métadonnées `-listxml`) ; l'emplacement du script dans `tests/data/captures/tools/`.
