# T14 — Intégration MAME (jeux, lancement, canal de commandes)

| Champ | Valeur |
|---|---|
| Statut | en revue (branche `task/T14-mame-integration`) |
| Dépend de | T04, T08 |
| Débloque | T15, T22, T28 |
| Parallélisable avec | T09, T12, T13, T23 |
| Taille | M |
| Fichiers possédés | `src/NeoGeo.Mame/**`, `tests/NeoGeo.Mame.Tests/**` |

## Objectif

Tout ce qui touche au processus MAME et au système de fichiers MAME, derrière une API testable et utilisable par l'app et le CLI.

## Contexte à lire

`reference/capture-format.md` ; ancien code `MameHelper.cs` (`-listfull`, lancement, conventions `roms/` et `sta/`).

## Spécification

1. `MameInstallation` : chemin, exécutable par OS (`mame.exe` sous Windows, sans tenir compte de la casse : chez l'utilisateur c'est `C:\MameNew\Mame.exe` ; `mame` ailleurs, et bundle `.app` éventuel sous macOS), version (`mame -version`), validation. Détection automatique des emplacements courants et de `PATH`. Par défaut `Mame.exe`. Le réglage permet de choisir un autre exécutable, car le dossier de l'utilisateur en contient plusieurs (`mameOkWithNeoGeo.exe` et des builds pour d'autres machines). L'app ne modifie jamais ces fichiers.
   - **Lire `mame.ini`** (et `ini/`) pour connaître `homepath`, `rompath` (liste séparée par `;`, chemins relatifs à `homepath`), `pluginspath`, `state_directory` et `snapshot_directory`, au lieu de supposer `roms/` comme l'ancien outil.
2. `GameCatalog` :
   - liste des jeux NeoGeo (filtrés par driver/BIOS `neogeo` via `-listxml`, ou `-listfull` + `-listclones`, au choix), avec titre, parent et présence de la ROM (zip ou dossier dans les `rompath` configurés) ;
   - **cache** du résultat sur disque, indexé par la version de MAME (`-listxml` est lent) ;
   - implémente `IGameRomLayoutProvider` (T04) à partir des entrées `<rom region= offset= size=>`.
3. `MameLauncher.Launch(game, options)` : `-pluginspath` vers le plugin livré, `-plugin nsworkshop`, `-window`, `-debug`, `-skip_gameinfo` ; variable `NEOSPRITES_EXCHANGE_DIR` ; suivi du processus (démarré, terminé, code de sortie) ; un seul MAME à la fois par projet.
4. `PluginChannel` :
   - envoi de commandes (écriture atomique de `command.json`) avec `Task` complétée à la réception du `status.json` correspondant (timeout) ;
   - `FileSystemWatcher` sur `captures/` → événement `CaptureArrived(path)`, robuste aux écritures partielles (attendre le renommage final) ;
   - état « plugin vivant » à partir de `status.json`.
5. `RomCacheService` : déclenche `dumpRoms` si le cache du jeu est absent ou périmé (version de MAME différente), avec progression.

## Critères d'acceptation

- [x] Tests unitaires avec un **faux MAME** (petit exécutable ou script de test qui simule `-listxml`, `-version` et le plugin via le dossier d'échange).
- [ ] Test manuel avec l'utilisateur : lancement réel, capture déclenchée depuis l'app, dump ROM.
- [x] Fonctionne avec des chemins contenant des espaces et des caractères non ASCII.

## Notes de passation

### Ce qui a été fait (branche `task/T14-mame-integration`)

Tout est dans `src/NeoGeo.Mame/` (espace de noms `NeoGeo.Mame`), sans nouveau paquet NuGet :

| Fichier | Contenu |
|---|---|
| `MameInstallation.cs` | exécutable + dossier MAME ; `-version` ; validation ; détection ; liste des exécutables d'un dossier |
| `MameConfiguration.cs` | lecture de `mame.ini` (`homepath`, `rompath`, `pluginspath`, `inipath`, `state_directory`, `snapshot_directory`, `cfg_directory`) |
| `GameCatalog.cs`, `NeoGeoGame.cs` | jeux NeoGeo depuis `-listxml`, cache disque, présence des ROM, `IGameRomLayoutProvider` |
| `MameLauncher.cs`, `MameSession.cs` | lancement avec le plugin, suivi du processus, un seul MAME à la fois |
| `PluginChannel.cs`, `PluginStatus.cs` | `command.json` / `status.json`, `CaptureArrived` |
| `PluginPaths.cs` | chemins passés au plugin (forme courte 8.3 si non ASCII sous Windows, voir « Découverte ») |
| `RomCacheService.cs` | état du cache ROM d'un jeu, `dumpRoms` avec progression, `RomSetProvider` cache puis zips |
| `MameProcess.cs` | exécutions courtes (`-version`, `-listxml` en flux), `MameException` |

### API publique (résumé)

```csharp
namespace NeoGeo.Mame;
public sealed class MameInstallation {
    MameInstallation(string executablePath); string ExecutablePath; string Directory /* dossier du .app sous macOS */; string? Version;
    static MameInstallation? FromDirectory(string dir, string? executableName = null);   // casse ignorée ; défaut Mame.exe (Windows), mame/mame64, bundle .app (macOS)
    static IReadOnlyList<string> ListExecutables(string dir);   // pour le réglage : *.exe sans les outils (chdman…)
    static IReadOnlyList<MameInstallation> Detect(IEnumerable<string>? preferred = null);   // préférés, emplacements usuels, PATH
    Task<string> GetVersionAsync(CancellationToken ct = default); static string? ParseVersion(string output);
    MameConfiguration ReadConfiguration(); Task<MameValidationResult> ValidateAsync(CancellationToken ct = default);
}
public sealed record MameValidationResult(bool IsValid, string? Version, MameConfiguration? Configuration, string? Error);
public sealed class MameConfiguration {
    static MameConfiguration Load(string mameDirectory); static MameConfiguration Parse(string text, string baseDirectory, string? iniFile = null);
    static MameConfiguration Default(string baseDirectory); string BaseDirectory; string? IniFile; IReadOnlyDictionary<string,string> Options;
    string HomePath; IReadOnlyList<string> RomPaths, PluginsPaths, IniPaths; string StateDirectory, SnapshotDirectory, CfgDirectory;
    string Get(string key, string fallback); string Resolve(string path); IReadOnlyList<string> ResolveList(string list);
}
public sealed record NeoGeoGame(string Name, string Description) { Year; Manufacturer; CloneOf; RomOf; SourceFile; IsBios; IsRunnable; IReadOnlyList<RomFileInfo> Roms; IsClone; }
public sealed record GameCatalogEntry(NeoGeoGame Game, string? RomLocation) { bool HasRom; string Name; string Description; }
public sealed class GameCatalog : IGameRomLayoutProvider {
    GameCatalog(MameInstallation mame, string cacheDirectory, IEnumerable<string>? romPaths = null /* null = rompath de mame.ini */);
    Task LoadAsync(bool forceRefresh = false, CancellationToken ct = default); void Load(IEnumerable<NeoGeoGame> games);
    bool IsLoaded, LoadedFromCache; IReadOnlyList<GameCatalogEntry> Entries /* BIOS compris */, AvailableGames /* ROM présente, hors BIOS */;
    void RefreshRomPresence(); bool TryGetGame(string, out NeoGeoGame?); GameCatalogEntry? Find(string);
    string? FindRomSet(string name); string? FindRomDirectory(string name); string GetCacheFilePath(string mameVersion);
    bool TryGetLayout(string gameCode, out GameRomLayout? layout, out string? error);
    static IReadOnlyList<NeoGeoGame> ParseListXml(Stream xml, CancellationToken ct = default);
}
public static class PluginEnvironment { ExchangeDir, RomCacheDir, CaptureKey, PluginName = "nsworkshop", LegacyPluginName = "neosprites"; }
public sealed record MameLaunchOptions {
    required string ExchangeDirectory; string? PluginsDirectory; string? RomCacheDirectory; string? CaptureKey;
    bool Window = true; bool Debug; bool SkipGameInfo = true; string? WorkingDirectory /* défaut : dossier MAME */; bool NoReadConfig;
    IReadOnlyList<string>? RomPaths; bool? DisableLegacyPlugin /* null = auto */; bool CleanExchangeDirectory = true;
    IReadOnlyList<string> ExtraArguments; IReadOnlyDictionary<string,string?> Environment;
}
public sealed class MameLauncher : IDisposable {
    MameLauncher(MameInstallation mame, MameConfiguration? configuration = null); MameSession? Current; bool IsRunning;
    ProcessStartInfo CreateStartInfo(string game, MameLaunchOptions o); MameSession Launch(string game, MameLaunchOptions o); // InvalidOperationException si déjà lancé
    static string? FindBundledPluginsDirectory(string? startDirectory = null); event SessionStarted, SessionExited;
}
public sealed class MameSession : IDisposable {
    string Game; int ProcessId; DateTimeOffset StartTime; PluginChannel Channel; MameSessionState State; bool HasExited; int? ExitCode;
    Task<int> Completion; Task<int> WaitForExitAsync(ct); IReadOnlyList<string> Output; event OutputReceived, Exited;
    Task<bool> StopAsync(TimeSpan? timeout = null, ct);   // commande exit, puis Kill si pas de réponse ; false = tué
    void Kill(); void Dispose();                          // Dispose libère le canal mais ne tue pas MAME
}
public sealed class PluginChannel : IDisposable {
    PluginChannel(string exchangeDirectory, bool watch = true); string ExchangeDirectory, CapturesDirectory, CommandPath, StatusPath;
    TimeSpan DefaultTimeout = 30 s /* sans changement de status.json */, PollInterval = 25 ms, CaptureReadyTimeout = 10 s;
    PluginStatus? Status; bool IsAlive; event StatusChanged; event EventHandler<CaptureArrivedEventArgs> CaptureArrived;
    PluginStatus? RefreshStatus(); Task<PluginStatus> SendAsync(string command, JsonObject? args = null, TimeSpan? timeout = null, IProgress<PluginStatus>? progress = null, ct);
    Task<string> CaptureAsync(bool snapshot = true, ...); Task<PluginStatus> DumpRomsAsync(string cacheRoot, IEnumerable<string>? regions = null, IProgress<RomDumpStatus>? progress = null, ...);
    Task PauseAsync(ct); Task ResumeAsync(ct); Task ExitAsync(ct); void ScanCaptures();
}
public sealed record PluginStatus { Alive; Game; MameVersion; PluginVersion; Frame; Paused; CaptureKey; LastCommandId; LastCommand; LastResult; LastError; LastCapture; string? LastCaptureFileName; RomDumpStatus? Dump; bool IsError; static Parse(bytes); }
public sealed record RomDumpStatus(string State) { Region; BytesDone; BytesTotal; Directory; double Progress; }
public sealed class PluginChannelException : Exception { PluginStatus? Status; }   // erreur du plugin ou MAME terminé sans réponse
public sealed class MameException : Exception;                                      // MAME introuvable, code de sortie ≠ 0, délai
public enum RomCacheState { Missing, Stale, Valid }
public sealed class RomCacheService {
    RomCacheService(string cacheRoot); string CacheRoot; RegionCacheRomSource Source; IReadOnlyList<string> Regions /* sprites, fixed, fixedbios */;
    RomCacheState GetState(string game, string? mameVersion); string GetGameDirectory(string game);
    Task<RomCacheResult> EnsureAsync(PluginChannel channel, string game, string? mameVersion, IProgress<RomCacheProgress>? progress = null, ct);
    RomSetProvider CreateProvider(IGameRomLayoutProvider? layouts = null, string? romsDirectory = null);   // cache puis zips
}
public static class PluginPaths { static string ForPlugin(string directory); static bool IsAscii(string path); }
```

### Choix de conception

- **Filtre NeoGeo** : `-listxml` complet (≈ 300 Mo, 2,7 s chez l'utilisateur) lu en flux par `XmlReader` ; on garde les machines qui référencent le composant `neosprite_opt` (générateur de sprites : même critère que le plugin, qui exige `:spritegen`) : 295 machines avec MAME 0.276, dont `neogeo` (BIOS, `IsBios`), les PCB (`neopcb.cpp`) et `neocdz`. Seules les ROM des régions `sprites`, `fixed`, `fixedbios` sont gardées (offset hexadécimal, `crc` null pour `nodump`).
- **Cache du catalogue** : `<cacheDirectory>/listxml-<version>-<hash du chemin de l'exécutable>.json`, invalidé si la version, la taille ou la date de l'exécutable changent (le dossier de l'utilisateur contient plusieurs exécutables de même version). La présence des ROM n'est **pas** en cache (recalculée à chaque chargement et par `RefreshRomPresence`) : `<jeu>.zip`, `.7z` ou dossier dans chaque `rompath`, sans vérifier le parent ni le BIOS.
- `TryGetLayout` : `Bios` = `romof` du parent racine (`neogeo`), `null` pour une PCB (`kf2k3pcb`). Vérifié avec `ZipRomSource` sur `pbobblen` réel.
- **Chemins relatifs de `mame.ini`** : résolus par rapport au **dossier MAME** (dossier de travail du lancement), car MAME les résout par rapport à son dossier courant et non par rapport à `homepath` comme l'indiquait la fiche (identique chez l'utilisateur : `homepath .`). `mame.ini` est cherché dans l'`inipath` par défaut (`.;ini;ini/presets` sous Windows) ; `$VAR`, `$(VAR)`, `${VAR}`, `~` développés.
- **Lancement** : `<jeu> [-noreadconfig] [-rompath …] -pluginspath "<plugins app>;<pluginspath de MAME>" -plugin nsworkshop [-noplugin neosprites] [-window] [-debug] [-skip_gameinfo] [extra]`, dossier de travail = dossier MAME par défaut (la configuration de l'utilisateur s'applique ; MAME y écrit ses `cfg`/`nvram` comme d'habitude). `-noplugin neosprites` est ajouté automatiquement si un plugin `neosprites` existe dans le `pluginspath` de MAME. **`NEOSPRITES_EXCHANGE_DIR` est toujours fixée** ; `NEOSPRITES_ROM_CACHE_DIR` est fixée si `RomCacheDirectory` est donné, sinon retirée de l'environnement hérité. `command.json`/`status.json` d'une session précédente sont supprimés avant le lancement. **`-debug` est désactivé par défaut** (le débogueur démarre en pause) : option `Debug`.
- **Un seul MAME par lanceur** (une instance de `MameLauncher` par projet) : `Launch` lève `InvalidOperationException` tant que le processus précédent tourne.
- **Canal** : commandes sérialisées (une à la fois), `command.json.tmp` puis `File.Move(overwrite)`, JSON UTF-8. Résultat = `status.json` avec `lastCommandId` = id (GUID) et `lastResult` ≠ `running` ; le délai est un délai **d'inactivité** (aucun changement de `status.json`) : un long dump qui progresse n'expire pas. Si le processus est terminé, la commande échoue aussitôt (`PluginChannelException`). `SendAsync` rend le statut même en erreur ; `CaptureAsync`, `DumpRomsAsync`, `PauseAsync`… lèvent `PluginChannelException`. `status.json` est lu avec `FileShare.ReadWrite | Delete` pour ne pas bloquer le `os.remove` + `os.rename` du plugin (sinon l'écriture du statut échoue côté Lua et la commande attend jusqu'au délai).
- **`CaptureArrived`** : `FileSystemWatcher` sur `captures/` (créations, renommages, modifications) ; seuls les noms finaux `*.nscap` comptent (pas `*.nscap.tmp`) ; l'événement part quand le fichier s'ouvre et que sa taille est stable sur deux lectures (20 ms) ; un seul événement par fichier, y compris pour les captures de `CaptureAsync`, de la touche « * » ou du menu. `ScanCaptures()` rattrape un débordement du watcher. Événements sur le pool de threads : l'UI doit repasser sur son thread.
- **`RomCacheService`** : `Valid` = entrée lisible par `RegionCacheRomSource` **et** `manifest.mameVersion` = version de MAME (`Stale` sinon) ; `EnsureAsync` envoie `dumpRoms` avec `cacheDir` = racine du cache (régions `sprites`, `fixed`, `fixedbios` : `zoomy` est inutile, cf. T04) puis relit l'entrée. `GetState` charge l'entrée complète (CRC compris), ≈ 10–80 ms.

### Découverte importante : chemins non ASCII et Lua de MAME sous Windows

Vérifié avec MAME 0.276 : `os.getenv` du Lua rend la valeur **dans la page de code ANSI**, et `io.open`/`lfs` attendent de l'ANSI. Les fichiers sont bien créés pour un dossier d'échange `…\nsw é ü\exchange`, mais les chemins réécrits dans `status.json` (`lastCapture`, `dump.directory`) **ne sont pas de l'UTF-8**, et un `cacheDir` passé en UTF-8 dans `command.json` serait faux. Parades côté C# (le plugin T08 n'est pas modifié) :
- `PluginPaths.ForPlugin` : sous Windows, un chemin non ASCII est remplacé par sa **forme courte 8.3** (ASCII) pour `NEOSPRITES_EXCHANGE_DIR`, `NEOSPRITES_ROM_CACHE_DIR` et `cacheDir` ; repli sur le chemin complet si le volume n'a pas de noms courts (fonctionne alors seulement si les caractères existent dans la page ANSI).
- `PluginStatus.Parse` accepte un `status.json` non UTF-8 (décodage Latin-1) ; `CaptureAsync` reconstruit le chemin à partir de `LastCaptureFileName` (ASCII) et du dossier `captures/` connu de l'app.
- À reporter dans `capture-format.md` (propriété de T08) à la fusion ; une correction côté plugin (chemins relatifs au dossier d'échange dans `status.json`) reste possible plus tard.

### Tests (`tests/NeoGeo.Mame.Tests/`, 47 cas dont 5 avec MAME réel)

- **Faux MAME** : petit exécutable `tests/NeoGeo.Mame.Tests/FakeMame/` (projet console référencé par le projet de test, exclu de sa compilation, **non ajouté à la `.sln`** : il est construit par la référence). Il répond à `-version` et `-listxml` (sortie réduite de MAME 0.276 versionnée dans `Data/listxml-sample.xml` : `neogeo`, `pbobblen`, `pbobblenb`, `kf2k3pcb`, `puckman`, le composant `neosprite_opt` ; métadonnées seulement, aucune ROM) et simule le plugin dans le dossier d'échange (`status.json` supprimé puis renommé comme en Lua, `capture` → vrai `.nscap` écrit par `CaptureFile`, `dumpRoms` → cache lisible par `RegionCacheRomSource` avec progression, `pause`, `resume`, `exit`, crash par `FAKEMAME_EXIT_CODE`, plugin muet par `FAKEMAME_SILENT`, journal des arguments par `FAKEMAME_LOG`). Les tests le copient sous le nom `Mame.exe` dans des dossiers **avec espaces et caractères non ASCII** (`nsw mame é ü …\MAME é`, `app data ü`, `données app`).
- Couverture : version, détection (casse, exécutable choisi, outils exclus, bundle macOS), `mame.ini` (chemins relatifs, listes, guillemets, variables, `ini/`), analyse de `-listxml`, mises en page et BIOS, présence des ROM (zip/7z/dossier, plusieurs `rompath`), cache du catalogue (relu sans `-listxml`, invalidé par la date de l'exécutable, cache corrompu), ligne de commande et environnement, canal (écriture atomique, progression, erreurs, délai, processus terminé), `CaptureArrived` (renommage final, écriture en place verrouillée, un seul événement), statut ANSI, session complète (capture, dump, cache valide/périmé, pause/reprise, arrêt, code de sortie, double lancement refusé, crash, `StopAsync` qui tue un MAME muet).
- **MAME réel** (sautés sans `NSW_MAME_DIR`/`NSW_ROMS_DIR`) : `-version` + `mame.ini` ; catalogue complet (295 machines, `pbobblen` présent, relu ensuite depuis le cache) et `ZipRomSource` alimenté par le catalogue ; **lancement réel de `pbobblen` par `MameLauncher`** (`-noreadconfig`, dossier de travail temporaire non ASCII, `-video none -nothrottle`) : `CaptureAsync`, `RomCacheService.EnsureAsync` (sprites identiques aux zips), `StopAsync` (code 0, `alive: false`). Rien n'est écrit dans `C:\MameNew` (vérifié : aucun fichier modifié).
- Solution (Debug, avec les variables) : **827 réussis, 0 ignoré** (Core 659, App 103, Mame 47, CLI 18). Sans `NSW_MAME_DIR`/`NSW_ROMS_DIR` : Mame 42 réussis, 5 ignorés. Build Release sans avertissement, `dotnet format --verify-no-changes` propre.

### Hors chemins possédés

- Aucun fichier. Le projet `FakeMame` est sous `tests/NeoGeo.Mame.Tests/` ; la `.sln` n'est pas modifiée. **Le README §3 n'a pas été complété** (consigne de rester dans les chemins possédés) : le résumé d'API ci-dessus est à y reporter à la fusion si souhaité.

### Pour les tâches suivantes

- **T22 (vue Captures)** : `GameCatalog.LoadAsync` (≈ 3–5 s la première fois par exécutable, puis instantané) → `AvailableGames` ; `MameLauncher.Launch(jeu, new MameLaunchOptions { ExchangeDirectory = <données app>/exchange/<jeu>, RomCacheDirectory = <données app>/roms })` ; s'abonner à `session.Channel.CaptureArrived` (toutes les captures, y compris touche « * » et menu) et à `session.Exited` ; après la première capture, `RomCacheService.EnsureAsync(session.Channel, jeu, session.Channel.Status?.MameVersion, progress)` puis `CreateProvider(catalog, catalog.FindRomDirectory(jeu))` pour le rendu. Repasser sur le thread UI dans les gestionnaires.
- **T15 (injection)** : `session.Channel.SendAsync("inject", new JsonObject { ["file"] = … })` ; le plugin répond `error` tant que T15 n'est pas fait. Tout chemin passé au plugin doit passer par `PluginPaths.ForPlugin` (ou être relatif au dossier d'échange).
- **T28 (packaging)** : livrer `mame/plugins/nsworkshop/` avec l'app ; `MameLauncher.FindBundledPluginsDirectory()` cherche `mame/plugins/nsworkshop/plugin.json` dans le dossier de l'app puis ses parents (bundle macOS : à vérifier, ou passer `PluginsDirectory`). Réglage de l'exécutable : `MameInstallation.ListExecutables(dossier)` + `FromDirectory(dossier, nom)` ; détection : `MameInstallation.Detect([réglage, NSW_MAME_DIR])`.
- **CLI (T13)** : s'il lance MAME un jour, passer par `MameLauncher` (qui fixe toujours `NEOSPRITES_EXCHANGE_DIR`).

### Limites et points ouverts

- Présence des ROM : seulement le jeu lui-même (zip du parent et `neogeo.zip` non vérifiés).
- Seul le `mame.ini` principal est lu (pas `ini/<jeu>.ini` ni `ini/source/*.ini`).
- Chemins ANSI dans `status.json` sous Windows (voir « Découverte ») : à documenter dans `capture-format.md`.
- macOS : bundle `.app` de MAME et emplacement du plugin dans le bundle de l'app non testés.
- Critère « test manuel avec l'utilisateur » non coché : à faire (ci-dessous).

### Test manuel à faire avec l'utilisateur (MAME réel, avec fenêtre)

Pas encore d'interface (T22). Procédure :
1. Test automatisé équivalent, sans fenêtre : `dotnet test src/NeoSpritesWorkshop.sln --filter "FullyQualifiedName~RealMame"` avec `NSW_MAME_DIR` et `NSW_ROMS_DIR` (≈ 5 s : catalogue, lancement, capture, dump, arrêt).
2. Avec fenêtre, depuis un petit programme ou un test local : `new MameLauncher(MameInstallation.FromDirectory(@"C:\MameNew")!).Launch("pbobblen", new MameLaunchOptions { ExchangeDirectory = @"C:\Temp\nsw t14 é\exchange", RomCacheDirectory = @"C:\Temp\nsw t14 é\roms" })`. Par défaut le dossier de travail est `C:\MameNew` (configuration de l'utilisateur, MAME y écrit `cfg`/`nvram` comme d'habitude) ; pour ne rien y écrire : `NoReadConfig = true, WorkingDirectory = @"C:\Temp\nsw t14 é", RomPaths = [@"C:\MameNew\roms"]`. Vérifier : fenêtre MAME, console `[nsworkshop] active for pbobblen` dans `session.Output` ; la touche « * » déclenche `CaptureArrived` ; `CaptureAsync()` renvoie un `.nscap` lisible ; `RomCacheService.EnsureAsync` crée `roms\pbobblen\` avec progression ; `StopAsync()` ferme MAME (code 0). À refaire de bout en bout depuis l'app après T22.

### Revue (2026-11-12, Opus)

- Build et `dotnet format` propres, 828 tests verts avec MAME et ROM (Mame 48), fusion sans conflit avec `main` et avec la branche T21b.
- Corrigé : le délai de `MameProcess` (`-version`, `-listxml`) et l'annulation ne couvraient pas la lecture de la sortie ; un MAME bloqué au milieu de sa sortie bloquait l'appel indéfiniment. Le processus est maintenant tué à l'expiration ou à l'annulation (test `LoadAsync_CancellationStopsAMameStuckInTheMiddleOfItsOutput`, faux MAME : fichier `listxml.hang`).
- Corrigé : `MameLauncher.Launch` ne libérait pas le `PluginChannel` (ses observateurs de fichiers) quand `Process.Start` renvoyait false.
- À reporter dans `capture-format.md` (fiche T08) : chemins ANSI côté Lua sous Windows (voir plus haut). README §3 à compléter avec l'API de T14 lors de la fusion.
- Après fusion, `MamePluginTests` (T08) échouait par intermittence quand les deux tests MAME réels tournent en parallèle : il lisait `status.json` sans partager la suppression, ce qui faisait échouer le remplacement du fichier par le plugin, et le statut « dump terminé » était perdu. Corrigé : le test partage la suppression, et le plugin réécrit un statut dont l'écriture a échoué (`init.lua`, `status_unsaved`). 8 exécutions complètes consécutives vertes ensuite.
- Décision de l'utilisateur (2026-11-12) : fusion sans le test manuel avec fenêtre, qui sera fait de bout en bout depuis l'application avec T22 (critère reporté). Le test automatisé avec MAME réel couvre lancement, capture, dump et arrêt.
- Fusion : résumé d'API reporté dans `docs/plan/README.md` §3 ; encodage ANSI des chemins et partage de `status.json` documentés dans `reference/capture-format.md` §2.
