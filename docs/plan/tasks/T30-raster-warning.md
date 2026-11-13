# T30 — Signalement des effets de raster dans les captures

| Champ | Valeur |
|---|---|
| Statut | terminé (fusionné le 2026-11-13 avec l'accord de l'utilisateur, test manuel MAME de la liste ci-dessous restant à faire ; décision de l'utilisateur : le bandeau reste affiché sur les écritures du haut d'écran de pbobblen, pas d'affinage du comptage) |
| Dépend de | T08, T22 (terminées) ; T09 de préférence fusionnée avant (elle réutilise le module `capture` du plugin pour ses captures de référence) |
| Débloque | — |
| Parallélisable avec | T28, T29 |
| Taille | S |
| Fichiers possédés | `mame/plugins/nsworkshop/capture.lua` (+ modification minimale de `init.lua` pour activer la tap), `src/NeoGeo.Core/Capture/**` (lecture du nouveau champ), `tests/NeoGeo.Core.Tests/Capture/**`, vue Captures de l'app pour le bandeau (`ViewModels/Captures/CaptureDocumentViewModel.cs`, `Views/Captures/CaptureDocumentView.axaml`), `reference/capture-format.md` §3 |

## Objectif

Décision **D12** : les effets de raster ne sont **pas gérés**, ils sont seulement **signalés**.

Certains jeux réécrivent la VRAM ou les palettes pendant l'affichage d'une image. C'est le cas du logo « FIGHTING » étiré par des réécritures de SCB3 au titre d'aof, ou du décor en feu de lastbld2. MAME dessine chaque ligne avec la VRAM du moment, alors qu'une capture ne contient que la VRAM de fin d'image. Le rendu de l'app diffère donc de l'écran de MAME pour ces images. Voir les notes de passation de T09.

L'utilisateur doit en être averti dans la vue Captures, sans chercher à reproduire l'effet.

## Spécification

1. **Plugin, comptage** : pendant chaque image, compter les écritures du jeu faites pendant la partie visible de l'image, quand le faisceau est sur une ligne affichée (`screen:vpos()` dans l'aire visible) :
   - `REG_VRAMRW` (`$3C0002`, miroirs inclus) ;
   - palette RAM (`$400000`–`$7FFFFF`).

   Le compteur repart à zéro à chaque début d'image. Utiliser une write tap permanente, légère (pas d'allocation par écriture), installée seulement sur un système NeoGeo. Le mécanisme est déjà validé par T02, T09 (option `-Trace` de `capture.ps1`) et T15.
2. **Format** : ajouter au `META` de la capture un objet facultatif `"midFrameWrites": { "vram": n, "palette": n, "firstLine": a, "lastLine": b }`, écrit seulement si au moins une écriture a été comptée. Documenter le champ dans `capture-format.md` §3 : il est facultatif et les anciennes captures n'en ont pas. La version du format reste 1.
3. **Lecteur** (`NeoGeo.Core.Capture`) : exposer ces valeurs, `null` si le champ est absent.
4. **App, vue Captures** : bandeau d'avertissement quand le champ est présent, par exemple « Cette image a été modifiée pendant son affichage (effet de raster : n écritures, lignes a–b) : le rendu peut différer de l'écran de MAME. ». Chaînes `Capture_Raster*` en anglais et en français. Option facultative : une petite marque dans la liste des captures.
5. Ne rien changer au moteur de rendu, au modèle de projet ni à l'export.

## Critères d'acceptation

- [x] Test du lecteur : `META` avec et sans `midFrameWrites`, valeurs hors bornes refusées.
- [x] Test MAME réel, ignoré sans ROM : une capture d'aof à la frame 3000 (titre, cf. `tests/data/captures/scenes.json` de T09) porte `midFrameWrites` ; une capture de `pbobblen` en démonstration n'en porte pas, ou bien le test documente pourquoi.
- [x] Test de la vue : bandeau visible pour une capture marquée, absent sinon.
- [ ] Vérification manuelle par l'utilisateur : capturer l'écran titre d'aof dans l'app, le bandeau apparaît.

## Notes de passation

**Fait (2026-11-13, branche `task/T30-raster-warning`)**

- **Plugin** (`capture.lua`) : `capture.start_raster_counter()` installe deux *write taps* permanentes (`$3C0000`–`$3DFFFF`, seule `REG_VRAMRW` comptée ; `$400000`–`$7FFFFF`), sans allocation par écriture ; `capture.end_raster_frame()` (notificateur de fin de frame) garde les compteurs de la frame terminée et remet à zéro ; `capture.stop_raster_counter()` retire les taps à l'arrêt de la machine ; `capture.write` ajoute `META.midFrameWrites` si au moins une écriture a été comptée. `init.lua` : trois appels (reset, stop, fin de frame). Les taps cohabitent avec celles de l'injection (T15).
- **Ligne du faisceau** : MAME 0.276 n'a **pas** de `screen:vpos()` en Lua (vérifié : méthode nil). Ligne calculée par `(frame_period − time_until_pos(0,0)) / scan_period` (comme `-Trace` de T09) ; première ligne visible = ligne du notificateur de fin de frame (240) − `screen.height` = 16. `firstLine`/`lastLine` sont **relatives à la première ligne visible** (ligne de l'image), donc 63–222 pour aof là où T09 notait 79–238 en lignes brutes.
- **Format** : `capture-format.md` §3 (nouvelle sous-section, ligne `META` du tableau, point ⚠ de « Moment de la capture » soldé). Version 1 inchangée.
- **Lecteur** : `CaptureMeta.MidFrameWrites` (`MidFrameWrites(int Vram, int Palette, int FirstLine, int LastLine)` + `Total`), `null` si absent ou `null` ; refus si objet invalide, compteurs négatifs ou > `int.MaxValue`, aucune écriture, lignes hors de `[0, screen.height)` ou `firstLine > lastLine`. `CaptureFile.Write` le réécrit (clés triées comme le plugin). API additive.
- **App** : `CaptureDocumentViewModel.RasterWarning` / `RasterWarningDetails`, bandeau `RasterBanner` (classe `warning`, infobulle avec le détail VRAM/palette) sous la barre d'outils. Pas de marque dans la liste des captures (option facultative non faite : il faudrait lire le `META` de chaque fichier de la liste).
- **Tests** : 4 lecteur (`CaptureFileTests`), 3 MAME réel (`MamePluginTests.Plugin_FlagsWritesMadeDuringTheDisplay`, ignorés sans ROM), 2 vue (`CaptureRasterWarningTests`). Solution : 1 146 réussis, 3 ignorés (avec `NSW_MAME_DIR`/`NSW_ROMS_DIR`) ; build Release sans avertissement.

**Hors chemins possédés (changements minimaux)** : `Strings.resx` / `Strings.fr.resx` (2 clés `Capture_RasterWarning*` ajoutées à la fin) ; `reference/api-contracts.md` (ligne d'index et §2 `NeoGeo.Core.Capture`, règle README §3) ; nouveau fichier de test `tests/NeoSpritesWorkshop.App.Tests/Captures/CaptureRasterWarningTests.cs`.

**Mesures et écarts**

- Test MAME réel : la commande `capture` est écrite par un `-autoboot_script` à la frame voulue, le plugin la traite dans les 10 frames (capture à N+9). L'étirement du logo d'aof ne dure que les frames **2970–3005** (159 écritures VRAM, lignes 63–222, à chaque frame ; identique à T09) : le test vise 2980 ; 2900 sert de cas **sans** écriture.
- **pbobblen en démonstration est signalé** (écart au critère, documenté dans le test) : le jeu écrit encore la VRAM au début de l'affichage dans presque chaque frame (70 à 600 écritures, lignes 0–20 à 0–98 ; frame 100 : 5 731 écritures sur tout l'écran). Ce sont bien des écritures pendant l'affichage au sens de la spécification, mais le rendu de l'app est probablement identique à MAME dans la plupart de ces cas.

**Point ouvert (décision utilisateur)** : faux positifs probables pour les jeux qui mettent à jour la VRAM hors VBlank (pbobblen). Pistes si le bandeau gêne : ne compter que les écritures qui touchent un sprite ou une ligne déjà dessinés (plus coûteux dans la tap), ignorer un seuil de lignes en haut d'écran, ou atténuer le bandeau (info plutôt qu'avertissement) quand les écritures sont concentrées sur les premières lignes. Rien de cela n'a été fait (hors fiche).

**Vérification manuelle**

1. Lancer aof depuis l'app ; à l'écran titre, capturer (« * ») **pendant l'animation du logo « FIGHTING »** (≈ 0,6 s, l'écran titre revient en boucle dans la démonstration) ; ouvrir la capture : le bandeau orange « This frame was modified while it was displayed (raster effect: 159 writes, lines 63–222)… » apparaît (en français avec l'interface française), l'infobulle détaille VRAM/palette.
2. Capturer un écran sans effet (aof juste avant le logo, ou un écran fixe d'un autre jeu, ex. magdrop2) : pas de bandeau.
3. Rouvrir une ancienne capture (antérieure à T30) : pas de bandeau, pas d'erreur.
4. (Facultatif) pbobblen en démonstration : le bandeau apparaît en général (lignes du haut), cf. point ouvert.
