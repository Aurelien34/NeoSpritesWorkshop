# T20 — Shell de l'application Avalonia

| Champ | Valeur |
|---|---|
| Statut | à faire |
| Dépend de | T00 |
| Débloque | T21, T27, T28 (et toutes les vues) |
| Parallélisable avec | T01, T02 |
| Taille | M |
| Fichiers possédés | `src/NeoSpritesWorkshop.App/` (hors `Controls/PixelCanvas*` et hors dossiers `Views/<Feature>` des autres tâches), `tests/NeoSpritesWorkshop.App.Tests/Shell/**` |

## Objectif

Poser la structure de l'application : architecture MVVM, injection de dépendances, thèmes, fenêtre principale à panneaux, réglages, localisation, et les points d'extension que les vues des autres tâches viendront remplir.

## Contexte à lire

`reference/ux-spec.md` (§1, §2, §3 P1, §4, §5) ; captures de l'ancien outil `Assets/*.png` (pour savoir ce qu'il faut éviter).

## Spécification

1. **Architecture** :
   - CommunityToolkit.Mvvm (`ObservableObject`, `RelayCommand`, messagerie) ;
   - `Microsoft.Extensions.DependencyInjection` (l'ajouter aux packages) ;
   - `ViewLocator` par convention `XxxViewModel` → `XxxView`.
   Dossiers : `Views/`, `ViewModels/`, `Controls/`, `Services/`, `Assets/`, `Resources/` (chaînes).
2. **Fenêtre principale** selon `ux-spec.md` §2 :
   - menu et barre d'outils ;
   - explorateur à gauche, zone centrale à **onglets de documents**, inspecteur à droite, panneau bas à onglets, barre d'état ;
   - séparateurs redimensionnables, panneaux repliables, disposition mémorisée.
   Implémenter en Grid + GridSplitter (pas de bibliothèque de docking, sauf si une option mature et maintenue existe pour la version d'Avalonia retenue ; demander avant de l'ajouter).
3. **Points d'extension** : `IDocumentViewModel` (onglet central), `IToolPanel` (panneaux), `IInspectable` (contenu de l'inspecteur), enregistrés dans la DI. Les tâches T22 à T27 n'ont alors qu'à ajouter leurs vues.
4. **Services** :
   - `ISettingsService` (JSON dans le dossier de configuration de l'OS : `%APPDATA%`, `~/Library/Application Support`, `~/.config`) : dossier MAME, cache ROM, projets récents, thème, langue, disposition ;
   - `IDialogService` (ouvrir/enregistrer via `StorageProvider`, messages, confirmations) ;
   - `IProjectSession` (projet courant, chemin, état modifié, `UndoStack`, événements ; s'appuie sur le modèle de T10 et peut utiliser un bouchon tant que T10 n'est pas terminé).
5. **Thèmes** : Fluent sombre et clair, accent personnalisé, police Inter et police monospace pour l'hexadécimal et le code.
6. **Localisation** : fichiers `.resx` (anglais par défaut, français), changement de langue au redémarrage.
7. **Parcours P1** : assistant de premier lancement (dossier MAME, validation via T14 ou un bouchon), écran d'accueil avec les projets récents, Nouveau (choix du jeu, avec une liste bouchonnée tant que T14 n'est pas terminé), Ouvrir, Enregistrer, Enregistrer sous, confirmation à la fermeture si le projet est modifié.
8. Raccourcis globaux (`ux-spec.md` §4), adaptés à macOS (Cmd).
8bis. **Ligne de commande compatible avec l'ancien outil** (README D10 ; utilisée par la cible `make edit` de NeoBubbleMan) : `NeoSpritesWorkshop [<dossier MAME>] [<projet.ngp>]`. Le dossier MAME passé en argument prime sur les réglages pour la session. Un projet v1 est ouvert via l'import ; à l'enregistrement, proposer : enregistrer en v2, exporter aussi une copie v1, ou annuler.
9. Journal (`ILogger` vers un fichier tournant + panneau « Journal »).

## Critères d'acceptation

- [ ] L'app démarre sur les 3 OS (CI : build ; manuel : au moins Windows et un autre OS si possible).
- [ ] Tests headless : navigation de base, ouverture et fermeture d'onglets, persistance des réglages.
- [ ] Une vue factice enregistrée via les points d'extension s'affiche sans modifier le shell.
- [ ] Les thèmes clair et sombre ainsi que l'anglais et le français fonctionnent.

## Notes de passation

_(à remplir par l'agent)_
