# T30 — Signalement des effets de raster dans les captures

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T30-raster-warning) |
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

- [ ] Test du lecteur : `META` avec et sans `midFrameWrites`, valeurs hors bornes refusées.
- [ ] Test MAME réel, ignoré sans ROM : une capture d'aof à la frame 3000 (titre, cf. `tests/data/captures/scenes.json` de T09) porte `midFrameWrites` ; une capture de `pbobblen` en démonstration n'en porte pas, ou bien le test documente pourquoi.
- [ ] Test de la vue : bandeau visible pour une capture marquée, absent sinon.
- [ ] Vérification manuelle par l'utilisateur : capturer l'écran titre d'aof dans l'app, le bandeau apparaît.

## Notes de passation

_(à remplir par l'agent)_
