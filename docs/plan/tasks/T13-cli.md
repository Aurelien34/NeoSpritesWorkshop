# T13 — CLI `neosprites` / `codegen`

| Champ | Valeur |
|---|---|
| Statut | en cours (branche task/T13-cli) |
| Dépend de | T04, T06, T12 |
| Débloque | intégration dans les chaînes de build de l'utilisateur |
| Parallélisable avec | T14, T23 |
| Taille | S |
| Fichiers possédés | `src/NeoGeo.Cli/**`, `tests/NeoGeo.Cli.Tests/**` (à créer si utile) |

## Objectif

Remplacer `CodeGen.exe` par un exécutable multiplateforme scriptable, **compatible en ligne de commande**.

## Spécification

Analyse d'arguments sans dépendance, ou avec `System.CommandLine` si une version stable est disponible (l'ajouter dans `Directory.Packages.props`).

| Commande | Description |
|---|---|
| `neosprites codegen <projet> <sortie.s> [--scene <nom>] [--blocks …] [--prefix …]` | Génère l'ASM. **Sans option, comportement identique à l'ancien `codegen <projet> <sortie>`** : préfixe = nom du fichier de sortie, tous les blocs, première scène. |
| `neosprites convert <entrée.ngp> [<sortie.ngp>] [--to v2\|v1] [--scene <nom>]` | Convertit v1 → v2 (par défaut) ou v2 → v1 (export pour les scripts existants, README D10) et affiche les avertissements. |
| `neosprites render <capture.nscap\|projet.ngp> <sortie.png> [--scale N] [--full-plane] [--anim-frame N]` | Rend une capture ou une scène (nécessite le RomSet). |
| `neosprites info <fichier>` | Résumé : jeu, objets, budgets, diagnostics de validation. |

- Options globales : `--mame-dir`, `--rom-cache-dir` ; par défaut, les réglages de l'app s'ils existent.
- Codes de sortie : 0 succès, 1 arguments, 2 fichier introuvable (comme l'ancien outil), 3 erreur de validation, 4 ROM manquante.
- Fournir aussi un **alias** `codegen` : petit projet ou script qui appelle `neosprites codegen`, pour remplacer l'ancien binaire sans toucher aux makefiles. Choisir la solution la plus simple pour les trois OS et la documenter.

## Critères d'acceptation

- [ ] `neosprites codegen Examples/back_puzzle.ngp out/back_puzzle.s` produit la sortie validée par T12.
- [ ] Test manuel avec l'utilisateur : dans `C:\GitProjects\NeoBubbleMan`, `make` avec le nouveau `codegen` dans le `PATH` produit une ROM qui fonctionne. Seules les couleurs peuvent différer (bug corrigé) : le signaler à l'utilisateur.
- [ ] Tests d'intégration des commandes (processus lancé ou point d'entrée appelé directement).
- [ ] `--help` clair pour chaque commande.

## Notes de passation

_(à remplir par l'agent)_
