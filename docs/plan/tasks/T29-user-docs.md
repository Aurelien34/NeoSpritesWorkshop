# T29 — Documentation utilisateur

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T22, T23, T25 (et idéalement toutes les tâches UI) |
| Débloque | — |
| Parallélisable avec | T28 |
| Taille | S |
| Fichiers possédés | `README.md` (racine), `docs/user/**` |

## Objectif

Permettre à un nouvel utilisateur (ou à l'utilisateur dans six mois) d'installer l'outil et de mener le parcours complet sans aide.

## Contenu

1. `README.md` racine : présentation, captures d'écran de la nouvelle UI, installation, prérequis (MAME, ROM non chiffrées), démarrage rapide.
2. `docs/user/` :
   - guide pas à pas : configurer MAME, capturer, extraire, composer, fix layer, palettes, exporter, aperçu dans MAME ;
   - intégration dans une chaîne de build (CLI `codegen`, exemples de makefile) ;
   - migration depuis l'ancien outil (ouverture des `.ngp`, correction des couleurs, différences d'ASM) ;
   - référence des raccourcis ;
   - FAQ et dépannage (plugin non détecté, ROM manquante, jeu chiffré non supporté).
3. Documentation en anglais avec version française (ou l'inverse : à confirmer avec l'utilisateur).

## Critères d'acceptation

- [ ] Relu par l'utilisateur.
- [ ] Les captures d'écran correspondent à la version livrée.

## Notes de passation

_(à remplir par l'agent)_
