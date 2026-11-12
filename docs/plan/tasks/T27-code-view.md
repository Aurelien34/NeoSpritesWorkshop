# T27 — Vue Code généré

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T27-code-view) |
| Dépend de | T12, T20 |
| Débloque | — |
| Parallélisable avec | T15, T22, T24 |
| Taille | S |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Views/Code/**`, `src/NeoSpritesWorkshop.App/ViewModels/Code/**`, `src/NeoSpritesWorkshop.App/Assets/Syntax/**`, `tests/NeoSpritesWorkshop.App.Tests/Code/**` |

## Objectif

Remplacer la fenêtre « Generated code » (`Assets/GeneratedCode.png`) et les cases à cocher de la fenêtre principale par un panneau intégré, toujours à jour. C'est le parcours P7 de `ux-spec.md`.

## Spécification

1. Panneau bas « Code généré » :
   - AvaloniaEdit en lecture seule, avec **coloration syntaxique 68000 / vasm Motorola** (définition xshd : directives vasm comme `global`, `section`, `dc.w`, `even`, `include`, `incbin` ; labels ; nombres `$hex` ; commentaires `;` et `*` en début de ligne) ;
   - repliement par bloc ; navigation vers un bloc depuis une liste déroulante.
2. Options (enregistrées dans `ExportSettings` du projet) :
   - scène à exporter, préfixe, cases des blocs ;
   - chemin de sortie, « Exporter à l'enregistrement du projet ».
3. Régénération automatique (avec un délai d'environ 300 ms) quand le projet change ; génération hors du thread UI.
4. Actions : Copier tout, Enregistrer sous, Exporter (vers le chemin mémorisé), Ouvrir le dossier.
5. Rappel des budgets et des diagnostics (par exemple : palettes > 240 ; l'export est alors possible, avec un avertissement).

## Critères d'acceptation

- [ ] Le contenu affiché est identique à la sortie du CLI (T13) pour le même projet et les mêmes options.
- [ ] Panneau fluide avec un fichier de plus de 5 000 lignes.

## Notes de passation

_(à remplir par l'agent)_
