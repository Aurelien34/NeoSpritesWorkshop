# T09 — Corpus de référence et tests dorés

| Champ | Valeur |
|---|---|
| Statut | à faire |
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

- [ ] Au moins 8 captures commitées et documentées.
- [ ] Les tests passent (ou chaque écart restant est expliqué et lié à un ticket ou une fiche).

## Notes de passation

_(à remplir par l'agent)_
