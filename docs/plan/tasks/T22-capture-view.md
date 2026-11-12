# T22 — Vue Captures (source)

| Champ | Valeur |
|---|---|
| Statut | terminé |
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

- [ ] Parcours complet avec MAME réel : lancer, capturer, la capture apparaît, sélectionner 3 objets, les ajouter à la scène. → **à faire par l'utilisateur** (liste de vérification ci-dessous) ; le même parcours est couvert sans MAME par les tests headless.
- [x] Tests headless des view models (sélection, synchronisation liste/canvas, commandes activées ou non).
- [~] Ouvrir une capture prend moins de 300 ms une fois le RomSet chargé. → vérifié par un test sur données synthétiques (`OpenDuration`, quelques ms) ; avec une vraie capture, la durée est écrite dans le Journal (niveau Debug, « Capture … opened in … ms ») : à confirmer lors de l'essai manuel.

## Notes de passation

**Fait** (branche `task/T22-capture-view`, agent Opus 5.5, 2026-11-12) : toute la spécification, avec les écarts listés plus bas.
- `dotnet build src/NeoSpritesWorkshop.sln -c Release` : 0 avertissement ; `dotnet format --verify-no-changes` propre sur les dossiers de T22. `dotnet test src/NeoSpritesWorkshop.sln` (avec `NSW_MAME_DIR`/`NSW_ROMS_DIR`) : **921 tests verts** (Core 659, App 196 dont **55 nouveaux** dans `tests/NeoSpritesWorkshop.App.Tests/Captures/`, Mame 48, Cli 18), tests de captures stables sur plusieurs exécutions.

**Fichiers**
- `Services/Capture/` (namespace `NeoSpritesWorkshop.App.Services.Capture`) :
  - `CapturePaths` : dossier de données de l'app = dossier de `settings.json` ; `exchange/<jeu>/` (dossier d'échange MAME), `exchange/<jeu>/captures/` (**bibliothèque des captures du jeu** : les `.nscap` du plugin y arrivent directement, sans copie), `catalog/` (cache `-listxml`).
  - `ICaptureLibrary`/`CaptureLibrary` : liste (récentes d'abord, date et image lues dans le nom du plugin, sinon date du fichier), `FileSystemWatcher` avec anti-rebond (mise à jour automatique, y compris hors session MAME), renommage, suppression, import (fichier relu d'abord ; copié dans la bibliothèque de **son** jeu, suffixe `-2`… si le nom est pris). Déplacements réessayés brièvement si un fichier est en cours de lecture (vignette).
  - `ICaptureTrash`/`CaptureTrash` : corbeille Windows (`Microsoft.VisualBasic.FileIO`, inclus dans .NET) ; ailleurs, dossier `.trash` à côté du fichier (pas d'API portable sans dépendance native).
  - `ICaptureRomProvider`/`CaptureRomProvider` : `RomCacheService` (cache dumpé par le plugin) puis zips de MAME (`ZipRomSource`, mise en page tirée du `GameCatalog`, chargé seulement si le repli est nécessaire) ; un `RomSetProvider` par jeu ; `Invalidate(jeu)` + `RomSetChanged` après un dump.
  - `CaptureMameService` : **remplace `StubMameActions`** (implémente `IMameActions`, enregistré après le shell, donc F5/F9 et les boutons de la barre d'outils l'utilisent). Lance le jeu du projet (`MameLauncher`, `ExchangeDirectory` = `exchange/<jeu>`, `RomCacheDirectory` = réglage du cache ROM, options **Fenêtré** et **Débogueur**), suit le plugin (`Stopped`/`Starting`/`Running`), capture (`PluginChannel.CaptureAsync`), dump des ROM **dès que le plugin est vivant** si le cache est absent ou d'une autre version de MAME (progression), puis `Invalidate`. Tout est repassé sur le thread UI. Messages clairs si aucun projet, MAME introuvable, MAME non lancé.
  - `CaptureImport.cs` : `CaptureObjectsPayload` (charge utile du glisser-déposer et d'« Ajouter à la scène »), commandes annulables `ImportCaptureObjectsCommand` (objets + palettes manquantes en **une** étape d'annulation, ids de palettes remappés), `ImportFixLayerCommand` (cellules + source des tuiles), `ImportFixPalettesCommand` (16 emplacements ; palette égale réutilisée, sinon ajoutée) ; `ISceneDocument` et `ICaptureSceneTarget`/`CaptureSceneTarget` (scène cible, voir « Pour T23 »).
  - `ICaptureFileDialogs`/`CaptureFileDialogs` (import `.nscap`, enregistrement PNG), `CaptureThumbnails` (réduction entière au plus proche voisin, vignette d'écran 80 × 56).
- `ViewModels/Captures/` : `CaptureDocumentViewModel` (document `capture:<chemin complet>`, `IInspectable`), `CaptureObjectViewModel`, `CaptureInspectorViewModel`, `CapturesPanelViewModel` + `CaptureItemViewModel` (section « Captures » de l'explorateur, `Order = 20`).
- `Views/Captures/` : `CapturesModule` (enregistrements), `CaptureDocumentView`, `CapturesPanelView`, `CaptureInspectorView`.

**Comportement**
- Barre d'outils du shell : « ▶ MAME » (F5) et « Capturer » (F9) branchés. La section « Captures » reprend ces boutons avec l'**indicateur d'état du plugin** (pastille grise / orange au démarrage / verte quand le plugin répond), « Arrêter », les cases Fenêtré/Débogueur et la barre de progression du dump.
- Explorateur > Captures : vignettes de l'écran rendues en arrière-plan depuis la ROM (repli sans ROM : PNG `SNAP` de la capture), date locale, numéro d'image ; Entrée/double-clic = ouvrir, F2 = renommer (Entrée/Échap/perte du focus), Suppr = corbeille (avec confirmation, ferme l'onglet ouvert), « Importer… » et dépôt de fichiers `.nscap` depuis l'explorateur de fichiers ; liste mise à jour automatiquement ; la capture arrivée de MAME est sélectionnée.
- Onglet de capture : plan 512 × 512 du `LspcRenderer` (cadre 320 × 224, hors-écran grisé), **vue initiale cadrée sur l'écran visible** au plus grand zoom entier ; calques Fond/Sprites/Fix ; auto-animation ⏮ ▶/⏸ ⏭ et compteur (P ; 60 Hz, un pas tous les `vitesse + 1` images, via `AutoAnimFrameOverride`) ; survol : objet entouré (`SelectionOverlay.Hovered`) et **sprite matériel teinté** (`HighlightSprites`), description (sprite, zoom, tuile affichée, palette, auto-animation, sticky) dans l'infobulle et la barre d'info ; sélection au clic (Maj = ajouter, Ctrl = basculer), au rectangle (pixels visibles dans le rectangle, ou objet entièrement inclus pour les objets sans pixel), Ctrl+A, Échap ; liste latérale (vignettes nettes, position, dimensions, colonnes, zoom) synchronisée dans les deux sens (`ListBoxItem.IsSelected` lié) ; « Fusionner les voisins », « Masquer hors écran », « Masquer les vides » (actif par défaut ; sans ROM, rien n'est « vide ») — la sélection est conservée par premier sprite ; actions **Ajouter à la scène** (Ctrl+Entrée, confirmation si le jeu de la capture diffère de celui du projet), **Copier le fix layer**, **Copier les palettes du fix**, **Exporter en PNG** (écran 320 × 224 avec les calques affichés, ou objets sélectionnés sur fond transparent) ; glisser la sélection hors du canvas = glisser-déposer (copie) d'un `CaptureObjectsPayload` (le document étant en lecture seule, un glisser interne ne déplace rien).
- Inspecteur : objet sélectionné (position, dimensions, colonnes, sprites, taille SCB3, zooms, visibilité, fusion, vide, avertissement zoom V/taille), sprite cliqué, informations de la capture (jeu, image, date, version de MAME, nombre d'objets, auto-animation, banque de palettes, source du fix), et **« VRAM brute (SCB1–SCB4) »** repliable (hexadécimal, 32 sprites au plus).
- Hors thread UI : lecture du `.nscap`, chargement du RomSet, vignettes (annulées à la fermeture de l'onglet ou au changement d'options) ; le rendu du plan (quelques ms) reste sur le thread UI pour ne pas modifier l'image affichée pendant un rendu. Sans RomSet, la capture s'ouvre quand même (objets listés, bandeau d'avertissement) et se redessine seule quand le dump se termine.

**Écarts au contrat / choix à connaître**
- Bibliothèque des captures = `<données app>/exchange/<jeu>/captures/` (dossier d'échange conseillé par `capture-format.md`) plutôt qu'un dossier séparé ou lié au projet : pas de copie, captures conservées entre sessions, visibles pour tous les projets du même jeu.
- Le dump ROM est lancé quand le plugin répond (et non à la première capture) : la ROM est prête quand la capture arrive.
- MAME est lancé avec la configuration de l'utilisateur et son dossier comme dossier de travail (défaut de T14) : MAME y écrit ses `cfg`/`nvram` comme lorsqu'on le lance à la main. Rien d'autre n'est écrit dans `C:\MameNew` (échange et cache dans `%APPDATA%\NeoSpritesWorkshop`).
- Raccourci de capture **dans** MAME : « * » (plugin, inchangé). F9 n'agit que dans l'app.
- « Glisser vers l'onglet de scène » et le dépôt dans la scène relèvent de T23 (aucun éditeur de scène pour l'instant) ; « Ajouter à la scène » vise la première scène du projet tant que T23 n'existe pas.
- `IMameService` (validation de l'installation, liste des jeux de « Nouveau projet ») reste le bouchon de T20 : hors périmètre de T22 (TODO(T14) dans `AppServices`).

**Hors chemins possédés (minimal)**
- `Resources/Strings.resx` et `Strings.fr.resx` : 117 clés `Capture_*` ajoutées (procédure de T20). Aucun autre fichier du shell modifié : le remplacement de `IMameActions` et la section de l'explorateur passent par `CapturesModule`.
- README §3 non modifié : résumé d'API ci-dessous, à reporter à la fusion si souhaité.

**API pour T23 (et T15)**
```csharp
namespace NeoSpritesWorkshop.App.Services.Capture;
public sealed record CaptureObjectsPayload(string CaptureName, VideoState State, IReadOnlyList<HardwareObject> Objects) {
    PixelRect Bounds;                                                    // union des objets, coordonnées du plan
    ImportCaptureObjectsCommand CreateImportCommand(Scene scene, int dx = 0, int dy = 0, ObjectImportOptions? o = null); }
public sealed class ImportCaptureObjectsCommand : IDocumentCommand { IReadOnlyList<SpriteObject> CreatedObjects; IReadOnlyList<int> AddedPaletteIds; List<ProjectDiagnostic> Diagnostics; }
public interface ISceneDocument { Scene Scene { get; } }               // à implémenter par le document de scène de T23
public interface ICaptureSceneTarget { Scene? GetTargetScene(NeoProject p); }   // défaut : scène du dernier ISceneDocument actif, sinon la première
public sealed class CaptureMameService : IMameActions { MameRunState State; string? RunningGame; event CaptureArrived; Task StopAsync(); … }
```
- T23 : `ItemDrop` → `if (e.Data.Payload is CaptureObjectsPayload p) session.UndoStack.Execute(p.CreateImportCommand(scene, e.DropBounds.X - e.Data.Bounds.X, e.DropBounds.Y - e.Data.Bounds.Y))` ; effet `Copy`. Le document de scène implémente `ISceneDocument` pour devenir la cible d'« Ajouter à la scène ».
- T15 (injection) : la session MAME courante est dans `CaptureMameService` (ajouter un accès au `PluginChannel` si besoin).

**Points ouverts**
- Essai réel avec MAME (fenêtré) à faire par l'utilisateur (liste ci-dessous), y compris la durée d'ouverture avec une vraie ROM.
- Les objets qui dépassent le bord du plan (bouclage à 512) sont entourés sans bouclage et coupés au bord dans l'export PNG multi-objets (l'export d'un objet seul utilise `ObjectRenderer`, qui gère le bouclage).
- Sprites masqués (calque Sprites décoché) : plus de survol ni de clic sur le canvas (la sélection reste possible dans la liste).
- Le glisser-déposer réel vers une autre fenêtre ou un autre onglet n'est vérifiable qu'avec T23.
- Captures d'écran headless : `NSW_SCREENSHOTS_DIR=<dossier> dotnet test --filter WriteCaptureScreenshots` (aucune image versionnée).
- Rien n'a été poussé ni fusionné.

**Test manuel (Windows, MAME 0.276 réel, fenêtré)** — fait par l'utilisateur le 2026-11-12 : OK. Il remplace aussi le test fenêtré reporté de T14.
1. `dotnet run --project src/NeoSpritesWorkshop.App` ; MAME configuré sur `C:\MameNew` (MAME > Configurer MAME).
2. Fichier > Nouveau projet pour **pbobblen** (ou ouvrir un projet de ce jeu). L'explorateur affiche la section « Captures » (vide) et « MAME : non lancé ».
3. F5 (ou « ▶ MAME ») : la fenêtre MAME s'ouvre ; la pastille passe à l'orange puis au vert (« plugin actif ») ; au tout premier lancement de ce jeu, la barre « Dump des ROM… » progresse puis disparaît (message « Régions ROM … enregistrées » dans la barre d'état ; dossier `%APPDATA%\NeoSpritesWorkshop\romcache\pbobblen\`).
4. Dans MAME, appuyer sur « * » : une capture apparaît aussitôt dans la liste, sélectionnée, avec sa vignette. Puis F9 dans l'app : une seconde capture apparaît.
5. Double-cliquer une capture : l'onglet s'ouvre (vérifier dans le Journal la ligne « Capture … opened in … ms » < 300 ms), rendu identique à l'écran de MAME, écran visible cadré.
6. Survoler : objet entouré, sprite teinté, infobulle et barre d'info cohérentes. Cliquer, Maj+clic, Ctrl+clic, rectangle : la liste suit, et inversement.
7. Sélectionner **3 objets**, Ctrl+Entrée : la barre d'état annonce 3 objets ajoutés à la scène ; Ctrl+Z les retire, Ctrl+Y les remet ; le projet est marqué modifié.
8. Copier le fix layer, Copier les palettes du fix ; Exporter en PNG (écran et sélection) ; ouvrir les PNG.
9. ▶ (ou P) : les tuiles auto-animées bougent (si le jeu en a) ; ⏮/⏭ en pause.
10. Renommer (F2) et supprimer (Suppr → corbeille Windows) une capture ; importer un `.nscap` (bouton ou dépôt de fichier).
11. « Arrêter » : MAME se ferme, pastille grise ; vérifier que `C:\MameNew` n'a reçu que ses `cfg`/`nvram` habituels.
12. Option « Débogueur » cochée puis F5 : MAME démarre avec son débogueur (en pause).
