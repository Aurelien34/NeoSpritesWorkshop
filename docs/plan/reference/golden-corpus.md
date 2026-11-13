# Corpus de référence (captures dorées)

Statut : **v1** (T09, 2026-11-13). Captures réelles de MAME 0.276 accompagnées de l'image de MAME à la même frame (chunk `SNAP`, cf. `capture-format.md` §3), pour vérifier le moteur de rendu (T06) au pixel près et prévenir les régressions.

## Contenu de `tests/data/captures/`

| Fichier | Rôle |
|---|---|
| `<id>.nscap` | capture v1 avec `SNAP` (90 à 120 Kio chacune, ≈ 1,2 Mio au total) ; aucune ROM |
| `scenes.json` | liste des scènes : `id`, `game`, `frame` (numéro de frame émulée, `screen:frame_number()`), `inputs` (entrées pressées avant la capture), `covers` (ce que la scène teste), `skip` (écart connu, facultatif) |
| `layouts/<jeu>.json` | liste des fichiers ROM du jeu tirée de `mame -listxml` (noms, tailles, offsets, CRC des régions `sprites`, `fixed`, `fixedbios`) : permet aux tests de lire les zips sans MAME. Métadonnées seulement, aucun contenu de ROM |
| `tools/capture.ps1`, `tools/capture.lua` | production des captures sans interface (ci-dessous) |

## Scènes (v1)

Toutes en mode démonstration, sans entrée, MVS (BIOS par défaut de MAME), jeux non chiffrés.

| id | Jeu, frame | Ce qui est testé | Résultat |
|---|---|---|---|
| `magdrop2_portrait` | magdrop2, 2100 | écran simple sans zoom : grand portrait, fond uni, texte du fix | identique |
| `samsho4_fight_zoom` | samsho4, 15000 | combat dézoomé (56 sprites zoomés), tuiles auto-animées du décor, barres de vie sur le fix | identique |
| `aof_story_zoom` | aof, 16200 | scène d'histoire zoomée (116 sprites zoomés), sprites hors écran, dialogue sur le fix ; agencement C-ROM d'aof | identique |
| `lastbld2_ranking_zoom` | lastbld2, 19800 | classement : texte zoomé, plus grosse ROM de sprites (48 Mio, masque d'adresse), tuiles auto-animées | identique |
| `kof97_round_start` | kof97, 20400 | début de round : lettres zoomées, 115 sprites | identique |
| `mslug_title_scene` | mslug, 16200 | titre sur la scène du port : tuiles auto-animées (eau), grand décor en sprites chaînés | identique |
| `pbobbl2n_many_sprites` | pbobbl2n, 7200 | beaucoup de sprites : 161 dessinés, jusqu'à 49 par ligne ; auto-animation désactivée | identique |
| `samsho4_offscreen_wrap` | samsho4, 20400 | sprites hors écran et bouclage : 87 sprites en X > 304 | identique |
| `aof_ranking_fix` | aof, 4800 | fix layer riche : tableau de classement | identique |
| `wjammers_court` | wjammers, 1500 | terrain : 87 sprites, beaucoup en X > 304, jusqu'à 47 par ligne | identique |
| `aof_title_raster` | aof, 3000 | titre étiré par un effet de raster (SCB3 réécrit à chaque ligne) | **ignoré** : 15 950 pixels, limite connue (ci-dessous) |

Non couvert : la **limite des 96 sprites par ligne** n'est atteinte dans aucune des ≈ 300 frames de démonstration examinées (au plus 61 sprites dessinés par ligne) ; elle reste couverte par les tests synthétiques de T06. Le jeu kof95 n'est pas dans `C:\MameNew\roms` ; `pulstar` ne démarre pas (fichiers manquants).

## Tests

`tests/NeoGeo.Core.Tests/Golden/GoldenRenderTests.cs` (`[Trait("Category","RequiresRoms")]`, théorie, une ligne par scène) : lit la capture, charge le `RomSet` (cache de régions de `NSW_ROM_CACHE_DIR` s'il est défini, sinon zips de `NSW_ROMS_DIR` avec `layouts/<jeu>.json`), rend la frame (`RenderOptions.Default`, aire visible 320 × 224) et la compare au `SNAP` (RVB, alpha ignoré). En cas d'écart, `GoldenDiffs/<id>.png` (MAME | rendu | différences en rouge) est écrit dans le dossier de sortie des tests, et le message donne le nombre de pixels et les plages de lignes. Sans ROM, le test est ignoré ; une scène avec `skip` est ignorée avec sa raison.

## Limite connue : effets de raster

MAME dessine chaque ligne au début de la suivante avec la VRAM de cet instant (`neosprite_base_device::sprite_line_timer_callback` → `screen().update_partial(scanline - 1)` puis `parse_sprites(scanline)`, `src/mame/neogeo/neogeo_spr.cpp`, tag `mame0276`). Une capture ne contient que la VRAM de fin de frame : si le jeu écrit la VRAM pendant l'affichage (interruption du timer de ligne, ou boucle principale qui déborde sur l'affichage), l'image de MAME ne peut pas être reproduite à partir d'une seule capture. Ce n'est pas une erreur du moteur de rendu. `capture.ps1 -Trace` affiche ces écritures pour chaque frame capturée (région SCB1/SCB2/SCB3/SCB4/FIX et lignes concernées). Constaté : titre d'aof (159 écritures SCB3 lignes 79–238), décor en feu de lastbld2 (≈ 200 écritures SCB1 pendant l'affichage, bandes de lignes différentes). Les écritures qui ne changent pas ce qui est déjà dessiné sont sans effet (mslug frame 1200 : 1 804 écritures SCB1 et pourtant identique).

## Reproductibilité

MAME est déterministe pour la plupart des jeux : une nouvelle production donne des fichiers identiques (VRAM, palettes, registres, PNG ; seul l'horodatage de `META` change) pour 9 scènes sur 11. **lastbld2 et pbobbl2n** varient d'une exécution à l'autre (démonstration probablement tirée de l'horloge temps réel du MVS, que MAME lit sur l'hôte) : une nouvelle production peut montrer une autre scène ; vérifier la planche et mettre à jour `covers`. Chaque capture reste cohérente (VRAM et `SNAP` de la même frame), donc le test reste valable.

## Procédure : ajouter une scène

Prérequis : MAME 0.276 (`NSW_MAME_DIR`, défaut `C:\MameNew`), ROM (`NSW_ROMS_DIR`, défaut `C:\MameNew\roms`), PowerShell. Rien n'est écrit dans le dossier de MAME : MAME tourne dans un dossier temporaire avec `-noreadconfig`, `-noplugins` et tous les dossiers inscriptibles redirigés (`-homepath`, `-inipath`, `-cfg_directory`, `-nvram_directory`, `-snapshot_directory`, `-state_directory`, `-diff_directory`, `-input_directory`, `-comment_directory`), `-video none -sound none -nothrottle`. Le script `tools/capture.lua` (passé par `-autoboot_script`) charge le module `capture` du plugin `mame/plugins/nsworkshop` du dépôt (le plugin lui-même n'est pas démarré) et capture dans le notificateur de fin de frame, comme le plugin.

1. Repérer des frames candidates (jeu non chiffré) :
   ```powershell
   tests\data\captures\tools\capture.ps1 -Game samsho4 -Frames 6000,6600,7200 -OutDir C:\tmp\survey\samsho4 [-Inputs "300:Coin 1:5;400:1 Player Start:5"] [-Trace]
   ```
   `-Inputs` : `frame:champ:durée en frames;...`, noms de champs du menu des entrées de MAME. Écrit aussi `layouts/<jeu>.json`.
2. Analyser les candidates (rendu, écart avec MAME, contenu) :
   ```powershell
   $env:NSW_GOLDEN_SURVEY_DIR = "C:\tmp\survey"
   dotnet test tests/NeoGeo.Core.Tests --filter "FullyQualifiedName~GoldenSurveyTests" --logger "console;verbosity=detailed"
   ```
   Pour chaque capture : pixels différents de MAME (et `*.diff.png`), pixels qui changent si l'on lève la limite des 96 sprites par ligne (`limit px` > 0 : la frame dépend de la limite), sprites dessinés, maximum par ligne, sprites zoomés, sprites en X > 304, tuiles auto-animées, pixels du fix, modulo VRAM ; plus `contact-sheet.png` (planche des `SNAP` réduits de moitié, dans l'ordre des fichiers).
3. Ajouter la scène à `scenes.json` (`id` = `<jeu>_<description>`), puis produire : `tests\data\captures\tools\capture.ps1 -Only <id>` (sans `-Only` : tout le corpus). Les captures d'un même jeu et des mêmes entrées sont faites en une seule exécution de MAME.
4. Lancer `dotnet test` (avec `NSW_ROMS_DIR`), mettre à jour ce document, commiter `<id>.nscap`, `scenes.json` et `layouts/<jeu>.json`. Ne jamais commiter de ROM ni de dump (`*.bin` est ignoré par Git).
5. Si la scène diffère de MAME : `capture.ps1 -Trace` pour savoir si c'est un effet de raster ; sinon c'est un écart du moteur à analyser. Dans les deux cas, renseigner `skip` avec une raison qui renvoie à une fiche.
