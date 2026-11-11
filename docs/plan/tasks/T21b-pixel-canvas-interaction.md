# T21b — PixelCanvas : surimpressions, sélection, glisser, glisser-déposer

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T21a |
| Débloque | T22, T23 |
| Parallélisable avec | T13, T14, T25, T26 |
| Taille | S–M (≈ 100–150k tokens agent) |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Controls/PixelCanvas/**` (ajouts ; ne pas casser l'API de T21a utilisée par T25 et T26), `tests/NeoSpritesWorkshop.App.Tests/Controls/**` |

> Seconde moitié de l'ancienne fiche T21, découpée le 2026-11-11. Lire d'abord les notes de passation de [T21a](T21a-pixel-canvas-core.md).

## Objectif

Compléter `PixelCanvas` avec ce dont ont besoin les éditeurs d'objets (Vue Captures T22, Éditeur de scène T23) : surimpressions de sélection, sélection rectangulaire, glisser avec magnétisme et glisser-déposer entre vues.

## Contexte à lire

`reference/ux-spec.md` §1, §3 (P3, P4), §4. Notes de passation de T20 et de T21a.

## Spécification

1. Surimpressions supplémentaires (sur `ICanvasOverlay` de T21a) : rectangles de sélection et de survol, poignées, repères de magnétisme.
2. Événements en coordonnées pixel : `RectSelect(rect, modifiers)` (glisser sur le vide ; Maj/Ctrl pour ajouter ou basculer) et `DragStarted` / `DragDelta` / `DragCompleted` pour déplacer des éléments, avec **magnétisme optionnel** (grille 8/16 px, bords d'autres rectangles fournis par la vue) et annulation par Échap.
3. **Glisser-déposer** entrant et sortant (format de données interne pour les objets, par exemple des identifiants ou des `SpriteObject` sérialisés), avec retour visuel sur la cible.
4. Démo complète : la page de test de T21a affiche toutes les surimpressions et permet de sélectionner, déplacer (avec magnétisme) et glisser-déposer des rectangles entre deux canvas.

## Critères d'acceptation

- [ ] Tests headless : sélection rectangulaire (modificateurs), calcul du magnétisme (grille, bords, seuil), séquence de glisser avec annulation.
- [ ] Glisser-déposer d'un élément entre deux `PixelCanvas` de la démo.
- [ ] Aucune régression sur les tests de T21a ; aucune allocation par image en régime établi pendant un glisser.

## Notes de passation

_(à remplir par l'agent)_
