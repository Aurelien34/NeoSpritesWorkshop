# T15 — Aperçu : injection du projet dans MAME

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T15-mame-inject) |
| Dépend de | T12, T14 (et la réponse de T02 sur l'écriture des éléments) |
| Débloque | — |
| Parallélisable avec | T22, T24, T27 |
| Taille | S |
| Fichiers possédés | `mame/plugins/nsworkshop/inject.lua`, `src/NeoGeo.Mame/Inject/**`, `tests/NeoGeo.Mame.Tests/Inject/**` (plus une modification minimale de `mame/plugins/nsworkshop/init.lua`, qui appartient à T08, pour router la commande `inject`) |

## Objectif

Remplacer l'ancienne fonction cachée `InjectProjetInSaveState` (chemin codé en dur) : afficher la scène du projet **dans MAME en cours d'exécution**, sur le vrai rendu, pour validation.

## Spécification

1. Côté app : `VramBuilder` (T12) → fichier `inject.bin` (même structure de chunks que `.nscap` : `VRAM` partielle ou complète, `PALR`, `REGS`) dans le dossier d'échange, puis commande `inject`.
2. Côté plugin : met MAME en pause, écrit VRAM et palettes (les deux banques, comme l'ancien outil) via les éléments de sauvegarde, puis rafraîchit l'affichage. Option « figer » : réécrire à chaque frame tant que l'utilisateur ne relâche pas, car le jeu écrase la VRAM.
3. Si l'écriture n'est pas possible (cf. T02), solution de repli à documenter : savestate modifiée, ou abandon de la fonctionnalité avec l'accord de l'utilisateur.

## Critères d'acceptation

- [ ] Test manuel : une scène d'exemple s'affiche dans MAME identique à l'aperçu de l'app.
- [ ] Test unitaire de la sérialisation de `inject.bin`.

## Notes de passation

_(à remplir par l'agent)_

> **Prérequis relevé le 2026-11-11** : corriger d'abord `VramBuilder` (sprite 0 à garer hors écran, `SCB4 = $BE00`), voir la fiche T12.
