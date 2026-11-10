# T20 — Shell de l'application Avalonia

| Champ | Valeur |
|---|---|
| Statut | terminé |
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
8bis. **Ligne de commande compatible avec l'ancien outil** (README D10 ; utilisée par la cible `make edit` de NeoBubbleMan) : `NeoSpritesWorkshop [<dossier MAME>] [<projet.ngp>]`. Le dossier MAME passé en argument prime sur les réglages pour la session. Un projet v1 est ouvert via l'import. ⚠ Décision ultérieure de l'utilisateur (README D10) : un fichier ouvert en v1 est **réenregistré en v1 au même endroit par défaut** ; le passage au v2 est explicite. Le dialogue actuel du shell (v2 / v2 + copie v1 / annuler) est à remplacer par T10.
9. Journal (`ILogger` vers un fichier tournant + panneau « Journal »).

## Critères d'acceptation

- [~] L'app démarre sur les 3 OS (CI : build ; manuel : au moins Windows et un autre OS si possible). → Windows vérifié à la main ; macOS/Linux non testés (aucun code spécifique hors chemins de configuration et modificateur Cmd).
- [x] Tests headless : navigation de base, ouverture et fermeture d'onglets, persistance des réglages.
- [x] Une vue factice enregistrée via les points d'extension s'affiche sans modifier le shell.
- [x] Les thèmes clair et sombre ainsi que l'anglais et le français fonctionnent (tests : bascule de thème, ressources FR complètes ; le rendu visuel du thème clair et de l'interface en français n'a pas été inspecté à l'œil).

## Notes de passation

**Fait** (branche `task/T20-app-shell`) : toute la spécification, sauf les points listés en « Écarts ».
- `dotnet build src/NeoSpritesWorkshop.sln -c Release` : 0 avertissement. `dotnet test -c Release` : 46 tests verts (App 41 dont 40 nouveaux dans `tests/NeoSpritesWorkshop.App.Tests/Shell/`, Core 3, Mame 2), stables sur 3 exécutions.
- Lancement manuel Windows (Release) : démarre sans exception, avec et sans la ligne de commande `"C:\MameNew" Examples\back_eyecatcher_mslug.ngp` (fichier ouvert en lecture seule, inchangé). Le dossier `%APPDATA%\NeoSpritesWorkshop` créé par ces essais a été supprimé.

**Architecture** (`src/NeoSpritesWorkshop.App/`)
- `Program.cs` : lit les réglages, applique la culture **avant** de créer l'UI, analyse la ligne de commande (`StartupOptions`), puis démarre Avalonia. `App.axaml.cs` construit le conteneur (`AppServices.Build`) et la fenêtre (`App.CreateMainWindow`, aussi utilisé par les tests).
- `Services/AppServices.cs` : racine de composition (DI `Microsoft.Extensions.DependencyInjection`, `ValidateOnBuild`). Enregistre les services du shell, puis applique **tous les `IShellModule` trouvés dans l'assembly de l'app** (constructeur sans paramètre), puis les modules/surcharges des tests.
- `ViewLocator.cs` : `IDataTemplate` ajouté aux `DataTemplates` de la fenêtre. Résolution : mapping explicite `AddView<TVm,TView>()` (types de base compris), sinon convention dans l'assembly du VM : `Ns.ViewModels.FooViewModel` → `Ns.Views.FooView`, sinon `Ns.ViewModels.FooView` (même namespace). Vues créées par la DI (injection par constructeur possible). Les vues des documents et des panneaux sont **mises en cache par instance de VM** (changer d'onglet conserve zoom, défilement…).
- `Views/MainWindow.axaml` : menu, barre d'outils (`Jeu : …` à droite), grille explorateur | onglets de documents | inspecteur, panneau bas à onglets (budgets à droite, `IStatusService.Budgets`), barre d'état, et couche « overlay » pour les pages modales. Grid + GridSplitter ; tailles et visibilités persistées (`LayoutSettings`) par le code-behind (`ApplyPanelLayout`/`CapturePanelSizes`/`SaveLayout`), à la fermeture.
- `ViewModels/MainWindowViewModel.cs` : commandes globales, documents, panneaux, inspecteur, navigation par overlays (`ShowOverlayAsync(OverlayViewModel)` → `Task<bool>`), séquence de démarrage (`InitializeAsync`), flux P1 (nouveau, ouvrir, récents, enregistrer, enregistrer sous, fermer, confirmation des modifications, choix v1 à l'enregistrement).
- Pages : `WelcomeViewModel` (document fermable, projets récents), `FirstRunViewModel` (assistant MAME : parcourir, détecter, vérifier, « Plus tard »), `NewProjectViewModel` (liste des jeux avec recherche code/titre), `SettingsViewModel` (MAME, exécutable, cache ROM, thème appliqué en direct, langue au redémarrage).
- Panneaux du shell : `ProjectExplorerPanelViewModel` (gauche, résumé du projet) et `JournalPanelViewModel` (bas, `Order = 100` pour venir après Code généré et Palettes).
- Services : `ISettingsService`/`JsonSettingsService` (`settings.json`, écriture atomique, fichier corrompu → défauts + copie `.corrupt`, JSON source-généré, enums en chaînes) ; `AppPaths` (`%APPDATA%`, `~/Library/Application Support`, `$XDG_CONFIG_HOME` ou `~/.config`, sous-dossier `NeoSpritesWorkshop`, logs dans `logs/`, cache ROM par défaut `romcache/`) ; `IDialogService`/`DialogService` (`StorageProvider` + `MessageDialog` à boutons) ; `IThemeService` ; `Loc` + extension XAML `{l:Tr Clé}` (option `Gesture=Save` pour ajouter le raccourci dans les infobulles) ; `Shortcuts` (gestes globaux, Cmd sur macOS) ; journal `RollingFileLoggerProvider` (un fichier par jour, 5 Mio max, 10 fichiers gardés) + `JournalLoggerProvider` → `JournalSink` ; `MameLocation` (dossier MAME effectif : ligne de commande > réglages).
- Réglages : dossier MAME (suggestion `NSW_MAME_DIR` puis `C:\MameNew` s'il existe), exécutable (`Mame.exe` sous Windows, `mame` ailleurs), cache ROM, 10 projets récents, thème (sombre par défaut), langue (`en`/`fr`), disposition, `firstRunCompleted`.
- Ligne de commande (D10) : 2 arguments = `<dossier MAME> <projet>` ; 1 argument = projet s'il finit par `.ngp` ou est un fichier existant, sinon dossier MAME ; options inconnues (`-psn_…` du Finder) ignorées et journalisées. Le dossier MAME en argument prime pour la session sans être enregistré et évite l'assistant de premier lancement.
- Raccourcis globaux : Ctrl/Cmd+N, O, S, Maj+S, W (fermer l'onglet), Z, Y (Cmd+Maj+Z sur macOS ; second geste Ctrl+Maj+Z / Cmd+Y), « , » (paramètres), B (explorateur), I (inspecteur), J (panneau bas), Q (quitter), F5 (MAME), F9 (capture). Affichés dans les menus et les infobulles.

**Guide des points d'extension (T21–T27)** — ne pas modifier le shell, créer un module dans son dossier :
```csharp
// src/NeoSpritesWorkshop.App/Views/Scene/SceneModule.cs (exemple T23)
public sealed class SceneModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddDocument<SceneDocumentViewModel>();          // document (transient)
        services.AddToolPanel<ScenesExplorerPanelViewModel>();   // panneau (singleton, Left ou Bottom)
        services.AddView<SomeViewModel, SomeOddlyNamedView>();   // seulement si la convention ne s'applique pas
    }
}
```
- **Document** : implémenter `IDocumentViewModel` (`DocumentId` stable, ex. `scene:back_shmup` → rouvrir active l'onglet existant ; `Title` ; `CanClose`, `OnClosingAsync`, `OnClosed` facultatifs). Ouvrir avec `IDocumentService.Open(doc)` ; la vue `XxxView` est trouvée par convention.
- **Panneau** : `IToolPanel` (`PanelId`, `Title`, `Placement` = `Left` — section repliable de l'explorateur — ou `Bottom` — onglet —, `Order`). Ordre indicatif bas : Code généré (T27) `0`, Palettes (T26) `10`, Journal `100`.
- **Inspecteur** : le document actif qui implémente `IInspectable` est inspecté automatiquement ; une sélection se pousse avec `IInspectorService.Inspect(x)`. `InspectorContent` doit être un VM dédié (pas le document lui-même).
- **Barre d'état** : `IStatusService.Message` (message) et `Budgets` (T23 : « 81/380 sprites · 23/240 palettes »).
- **Projet** : `IProjectSession` (projet, chemin, format v1/v2, `IsModified`, `UndoStack`, `ProjectChanged`). **MAME** : `MameLocation` pour le dossier effectif.
- Chaînes : ajouter les clés dans `Resources/Strings.resx` **et** `Strings.fr.resx` (un test vérifie que chaque clé anglaise a sa traduction et que les `{n}` correspondent). XAML : `{l:Tr Clé}`, code : `Loc.Get`/`Loc.Format`. Les styles partagés sont dans `App.axaml` (`mono`, `muted`, `warning`, `error`, `h1`, `h2`, `panelHeader`, ressource `MonoFontFamily`).
- Raccourcis propres à une vue (zoom Ctrl+=/-/0/9, G, P, flèches…) : à gérer dans la vue (T21–T24), pas globalement, pour ne pas intercepter la saisie.
- Tests : `tests/NeoSpritesWorkshop.App.Tests/Shell/ShellTestHost.cs` (conteneur réel, dossier temporaire, `FakeDialogService`) et `DummyExtension.cs` (exemple complet de module) sont réutilisables.

**Bouchons laissés**
- `Services/Project/StubProjectSession.cs` — `TODO(T10)` / `TODO(T07)` : `New` crée un projet en mémoire ; `OpenAsync` vérifie seulement l'existence du fichier et détecte v1/v2 par le premier octet (`{` = v2), sans rien lire d'autre ; **`SaveAsync` et `ExportV1Async` lèvent `ProjectFeatureNotAvailableException`** (le shell affiche le message) : un fichier utilisateur (NeoBubbleMan) ne peut donc jamais être écrasé par un contenu factice. `ProjectInfo` est un record minimal à compléter par/remplacer par `NeoProject` (T10).
- `Services/Mame/StubMameService.cs` — `TODO(T14)` : validation par simple existence du dossier et de l'exécutable (pas de contrôle de version), liste de 12 jeux codée en dur, filtrée sur les zip présents dans `roms/`. `StubMameActions` — `TODO(T14)`/`TODO(T22)` : F5/F9 journalisent seulement un avertissement.
- Remplacement : changer les enregistrements dans `AppServices.AddShell` (ou les surcharger dans un module).

**Packages ajoutés** (`src/Directory.Packages.props`, vérifiés sur nuget.org) : `Microsoft.Extensions.DependencyInjection` **10.0.15** et `Microsoft.Extensions.Logging` **10.0.15** (dernière 10.x, alignée sur .NET 10 LTS ; la 11.0.0 publiée la veille n'a pas été retenue). Pas de Serilog : le journal tournant est maison (≈ 150 lignes).

**Écarts / choix à connaître**
- `AssemblyName` de l'app = **`NeoSpritesWorkshop`** (exécutable `NeoSpritesWorkshop.exe`, comme la ligne de commande de la fiche) ; namespaces inchangés. T28 doit en tenir compte.
- `InvariantGlobalization=false` pour l'app **et** son projet de test (nécessaire aux ressources satellites `fr`) ; sous Linux, ICU (`libicu`) est requis (présent sur `ubuntu-latest`). `SatelliteResourceLanguages=en;fr`.
- `MainWindow` déplacée dans `Views/` (namespace `NeoSpritesWorkshop.App.Views`) ; `tests/.../SmokeTests.cs` et le `.csproj` de test (hors chemins possédés) modifiés a minima en conséquence.
- Pas de dossier `Assets/` ni `Controls/` (rien à y mettre ; T21 crée `Controls/`). Pas d'icône d'application (T28).
- **Police monospace** : aucune police embarquée ; pile système `Cascadia Mono, Consolas, SF Mono, Menlo, DejaVu Sans Mono, Liberation Mono`. Embarquer JetBrains Mono (OFL) serait possible si l'on veut un rendu identique partout.
- Accent personnalisé bleu (`#4C8DFF` sombre, `#1F5FD1` clair) via `FluentTheme.Palettes`.
- Menu « Fichier > Projets récents » non fait (les récents sont sur la page d'accueil).
- Docking : Grid + GridSplitter, pas de bibliothèque. **Proposition** (non ajoutée, à décider) : `Dock.Avalonia` (wieslawsoltes) apporterait panneaux flottants/détachables ; à n'envisager que si une version compatible Avalonia 12 est publiée et maintenue.
- Les pages modales (assistant, nouveau projet, paramètres) sont des overlays dans la fenêtre plutôt que des fenêtres séparées (testables en headless, pas de problème de fenêtres modales sous macOS/Linux) ; les messages et confirmations sont de vraies boîtes de dialogue (`MessageDialog`).

**Points ouverts / décisions pour l'utilisateur**
- Enregistrement d'un projet v1 avec « Enregistrer en v2 et exporter une copie v1 » : la copie v1 est demandée par une boîte « Enregistrer sous » (suggestion `<nom>.v1.ngp`). Pour la chaîne NeoBubbleMan (`make edit` avec `$(WIP_NGP_FILE)`), faut-il plutôt garder le **même chemin en v1** et écrire le v2 ailleurs ? À trancher avec T07/T10 avant que les scripts lisent le fichier enregistré.
- Valider le rendu visuel (thème clair, interface en français) et le démarrage sous macOS/Linux.
- Rien n'a été poussé ni fusionné.
