# T22 — Vue Captures (source)

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T22-capture-view) |
| Dépend de | T06, T11, T14, T21b |
| Débloque | T29 |
| Parallélisable avec | T15, T24, T27 |
| Taille | L |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/Views/Captures/**`, `src/NeoSpritesWorkshop.App/ViewModels/Captures/**`, `src/NeoSpritesWorkshop.App/Services/Capture*`, `tests/NeoSpritesWorkshop.App.Tests/Captures/**` |

## Objectif

Permettre de capturer, parcourir et explorer les écrans d'un jeu, puis d'en extraire des objets vers la scène. C'est le parcours P2–P3 de `ux-spec.md`.

## Spécification

1. **Barre d'outils** : « ▶ MAME » (F5, options fenêtré et debug), « 📷 Capturer » (F9), indicateur d'état du plugin (vivant ou non) ; progression du dump ROM au premier lancement.
2. **Explorateur > Captures** : liste des `.nscap` du jeu, avec vignettes générées en arrière-plan, date, renommage, suppression (corbeille), import d'un `.nscap` externe ; la liste se met à jour automatiquement (`CaptureArrived`).
3. **Onglet de capture** (document en lecture seule) :
   - `PixelCanvas` avec le rendu T06 en plan complet (hors-écran grisé), couches backdrop, sprites et fix activables ;
   - auto-animation : lecture, pause et pas à pas (même composant que T24 si disponible ; sinon une version simple) ;
   - survol : surlignage de l'objet sous le curseur (`OwnerSprite`) et infobulle (index du sprite, tuile, palette, zoom, sticky) ;
   - sélection au clic, au rectangle, avec Ctrl/Maj ; liste latérale des objets (vignettes nettes, dimensions, nombre de colonnes, zoom) synchronisée avec le canvas ;
   - option « Fusionner les voisins » ; filtres (masquer les objets hors écran ou vides) ;
   - actions : **Ajouter à la scène** (Ctrl+Entrée, glisser vers l'onglet de scène), **Copier le fix layer**, **Copier les palettes du fix**, **Exporter en PNG** (capture ou objet sélectionné) ;
   - inspecteur : détail de l'objet ou du sprite sélectionné ; vue « VRAM brute » repliable pour le débogage (SCB1–4 en hexadécimal).
4. Tout calcul lourd (chargement du RomSet, rendu des vignettes) se fait hors du thread UI, avec annulation lors d'un changement de capture.

## Critères d'acceptation

- [ ] Parcours complet avec MAME réel : lancer, capturer, la capture apparaît, sélectionner 3 objets, les ajouter à la scène.
- [ ] Tests headless des view models (sélection, synchronisation liste/canvas, commandes activées ou non).
- [ ] Ouvrir une capture prend moins de 300 ms une fois le RomSet chargé.

## Notes de passation

_Travail en cours (branche `task/T22-capture-view`)._

- Fait : services (`Services/Capture/`), view models (`ViewModels/Captures/`), vues et module (`Views/Captures/`), chaînes FR/EN.
- Reste : tests headless (`tests/NeoSpritesWorkshop.App.Tests/Captures/`), vérification manuelle, notes finales.
