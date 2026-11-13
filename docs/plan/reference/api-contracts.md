# Contrats d'API

Ces contrats permettent aux tâches de travailler en parallèle : on code contre le contrat et on bouchonne le reste.

**Règles**
- **Pour un module livré, le code fait foi.** On lit les types publics dans les fichiers source indiqués ci-dessous, ainsi que les notes de passation de la fiche propriétaire. Ce document ne recopie pas leurs signatures.
- **Un contrat n'est détaillé ici que s'il sert une tâche pas encore terminée** (§2). La tâche propriétaire peut l'affiner, mais elle **doit mettre ce document à jour dans le même commit**. Quand elle est terminée, son contrat détaillé est remplacé par une ligne de l'index (§1).
- Une nouvelle tâche qui crée une API publique utilisée par d'autres tâches ajoute son contrat au §2, puis une ligne au §1 quand elle est terminée.
- L'ancienne version détaillée de tous les contrats (jusqu'à T27) est dans l'historique Git de `docs/plan/README.md` §3 (commit `8ac38a1`).

Règles de dépendance entre projets : `App → Core, Mame` · `Cli → Core, Mame` · `Mame → Core` · `Core → (rien)`.

## 1. Index des modules livrés

| Namespace | Sources | Fiche | Types principaux | À savoir pour l'utiliser |
|---|---|---|---|---|
| `NeoGeo.Core.Graphics` | `src/NeoGeo.Core/Graphics/` | T01 | `NeoColor`, `LegacyRgb`, `LegacyColorEncoding`, `Palette`, `PixelBuffer`, `PixelRect`, `PngWriter`, `Crc32` | `NeoColor` = mot brut 16 bits, conversion ARGB exacte MAME 0.276 (normal et shadow) ; texte `$7FFF`. `Palette` immuable, égalité par valeur, ARGB en cache. `PixelBuffer` : ARGB32 non prémultiplié, alpha 0 ignoré par `Blit`. |
| `NeoGeo.Core.Rom` | `src/NeoGeo.Core/Rom/`, `Rom/Decoding/` | T03, T04 | `SpriteTileSet`, `FixTileSet`, `ZoomRom`, `RomSet` | Un octet (index 0–15) par pixel. Masques d'adresse comme MAME (au-delà de la ROM : tuile transparente). Banques du fix : l'appelant ajoute `0x1000 × banque`. `ZoomRom.Default` = table générée, utilisée par toutes les sources. |
| `NeoGeo.Core.Rom.Sources` | `src/NeoGeo.Core/Rom/Sources/` | T04 | `IRomSource`, `RegionCacheRomSource`, `ZipRomSource`, `RomSetProvider`, `IGameRomLayoutProvider` | Ordre : cache de régions (`capture-format.md` §4) puis zips. Une ROM absente ne lève pas (`false` + message). `RomSetProvider` garde un seul jeu, thread-safe. |
| `NeoGeo.Core.Video` | `src/NeoGeo.Core/Video/State/`, `Video/Rendering/` | T05, T06 | `VideoState`, `LspcRegisters`, `SpriteAttributes`, `SpriteTileEntry`, `FixCell`, `LspcRenderer`, `RenderOptions`, `FrameBuffer`, `FixRenderer`, `ObjectRenderer`, `SpriteSet` | `LspcRenderer` : port de MAME 0.276, **une instance par thread**, aucune allocation après le premier rendu. `FrameBuffer` donne aussi le sprite et la tuile propriétaires de chaque pixel (sélection). `RenderOptions` immuable (`with`). |
| `NeoGeo.Core.Capture` | `src/NeoGeo.Core/Capture/` | T08, T30 | `CaptureFile`, `FrameCapture`, `CaptureMeta`, `MidFrameWrites`, `CaptureChunk`, `CaptureFormatException` | Format `capture-format.md` §3 (v1). `CaptureMeta.MidFrameWrites` : écritures du jeu pendant l'affichage (effet de raster, D12), `null` si absent. Contrat détaillé : §2. |
| `NeoGeo.Core.Extraction` | `src/NeoGeo.Core/Extraction/` | T11, T16 | `HardwareObject`, `ObjectExtractor`, `ExtractionOptions`, `ProjectImporter`, `FixLayerImporter` | Chaînes sticky → objets ; `FindAt`/`FindInRect` utilisent `FrameBuffer.OwnerSprite` si fourni. Import : noms `obj_<premier sprite>`, palettes via `PaletteTable.GetOrAdd`, tuiles lues au-delà de la taille conservées (D11). |
| `NeoGeo.Core.Project` | `src/NeoGeo.Core/Project/`, `Project/Serialization/` | T10, T16 | `NeoProject`, `PaletteTable`, `FixLayer`, `Scene`, `SpriteObject`, `SpriteColumn`, `SpriteTileRef`, `ExportSettings`, `ProjectSerializer`, `ProjectValidator`, `ProjectDiagnostic` | Classes mutables ; appeler `NotifyChanged` après une modification directe (les commandes le font). Format : `project-format-v2.md`. Enregistrement par défaut en v1 si ouvert en v1 (D10), atomique, `.v1.bak`. |
| `NeoGeo.Core.Project.Commands` | `src/NeoGeo.Core/Project/Commands/` | T10b, T26 | `IDocumentCommand`, `DocumentCommand`, `UndoStack`, `CompositeCommand`, commandes d'objets, de colonnes, du fix et de palettes, `PaletteMaintenance` | Toute modification de l'UI passe par une commande. Fusion opt-in par `MergeKey` (une clé par geste), jamais au-delà du point de sauvegarde. |
| `NeoGeo.Core.Project.Legacy` | `src/NeoGeo.Core/Project/Legacy/` | T07 | `DefaultProjectSerializer`, `LegacyProjectImporter`, `LegacyProjectExporter`, `LegacyProjectState`, `LegacyDiagnostics` | **App et CLI : `DefaultProjectSerializer.Create()`** (importeur et exporteur v1 branchés). Codes NSL1xx (import), NSL2xx (export). Format : `legacy-ngp-format.md`. |
| `NeoGeo.Core.Export` | `src/NeoGeo.Core/Export/` | T12, T16 | `SceneCompiler`, `CompiledScene`, `AsmExporter`, `AsmWriter`, `VramBuilder`, `PngExporter` | **`SceneCompiler` est la seule implémentation de l'encodage matériel** (ASM et VRAM). `VramBuilder` sert l'aperçu (T23) et l'injection (T15). Sortie : `asm-output.md`, octet pour octet par défaut. |
| `NeoGeo.Mame` | `src/NeoGeo.Mame/` | T14 | voir §2 (T28) | |
| `NeoGeo.Mame.Inject` | `src/NeoGeo.Mame/Inject/` | T15 | `InjectionData`, `InjectFile`, `InjectionBuilder`, `MameInjection`, `InjectionState` | Format `inject.bin` : `capture-format.md` §7. `InjectionBuilder.FromScene` passe par `VramBuilder` (même image que l'aperçu) ; banque active copiée dans les deux banques. |
| `NeoGeo.Cli` | `src/NeoGeo.Cli/` | T13 | commandes `neosprites`, alias `codegen` | Ligne de commande compatible avec `CodeGen.exe` (D9). |
| `NeoSpritesWorkshop.App.Controls` | `src/NeoSpritesWorkshop.App/Controls/PixelCanvas/`, `Controls/PixelImage/` | T21a, T21b | `PixelCanvas`, `ICanvasOverlay`, `CanvasOverlay`, `GridOverlay`, `ScreenFrameOverlay`, `SelectionOverlay`, `CanvasSnapper`, `PixelImage`, `PixelBufferBitmap` | Pixel-art net (zoom entier en pixels physiques). Interaction des éditeurs d'objets : `PixelCanvas.Interaction.cs`, démo de référence `Demo/DemoItemEditor.cs`. API détaillée : notes de passation de T21a et T21b. |
| `NeoSpritesWorkshop.App.Services.Capture` | `src/NeoSpritesWorkshop.App/Services/Capture/` | T22 | `CaptureObjectsPayload`, `ImportCaptureObjectsCommand`, `ISceneDocument`, `ICaptureSceneTarget`, `CaptureMameService` | Charge utile du glisser hors d'une capture ; import palettes + objets en un seul pas d'annulation. Usage par T23 et T15 : fiche T22. |

Les autres services de l'app (`Services/Project`, `Services/Shell`, `Services/Dialogs`…) sont propres à l'app : voir les notes de passation de T20, T10 et T23.

## 2. Contrats utilisés par les tâches restantes

### `NeoGeo.Core.Capture` (T08 ; étendu par T30)

Format : `capture-format.md` §3, figé en v1. T30 y ajoute les compteurs d'écritures pendant l'affichage (`META.midFrameWrites`, `null` si le champ est absent).

```csharp
namespace NeoGeo.Core.Capture;
public static class CaptureFile {                             // ".nscap" v1 ; CaptureFormatException (FileVersion, IsFutureVersion)
    static FrameCapture Read(string path); static FrameCapture Read(Stream s); static FrameCapture Read(ReadOnlySpan<byte> data);
    static void Write(FrameCapture c, Stream s); static void Write(FrameCapture c, string path); // atomique
    static string GetFileName(CaptureMeta meta, DateTimeOffset? timestamp = null);              // <jeu>_<AAAAMMJJ-HHMMSS>_<frame>.nscap
}
public sealed class FrameCapture { CaptureMeta Meta; VideoState VideoState; byte[]? SnapshotPng; IReadOnlyList<CaptureChunk> ExtraChunks; }
public sealed record CaptureMeta(string Game) { string? MameVersion; long Frame; double EmulatedTime; DateTimeOffset? TimestampUtc; int ScreenWidth, ScreenHeight;
    MidFrameWrites? MidFrameWrites; }                                                            // T30
public sealed record MidFrameWrites(int Vram, int Palette, int FirstLine, int LastLine) { long Total; } // lignes : 0 = première ligne visible
```

### `NeoGeo.Mame` (T14 ; utilisé par T28)

API détaillée et usage par T15, T22, T28 : fiche T14.

```csharp
namespace NeoGeo.Mame;
public sealed class MameInstallation { string ExecutablePath, Directory; static MameInstallation? FromDirectory(string dir, string? exe = null); static IReadOnlyList<string> ListExecutables(string dir);
    static IReadOnlyList<MameInstallation> Detect(IEnumerable<string>? preferred = null); Task<string> GetVersionAsync(ct); MameConfiguration ReadConfiguration(); Task<MameValidationResult> ValidateAsync(ct); }
public sealed class MameConfiguration { static Load(string mameDir); static Parse(string text, string baseDir, string? iniFile = null); string HomePath; IReadOnlyList<string> RomPaths, PluginsPaths, IniPaths; string StateDirectory, SnapshotDirectory, CfgDirectory; }
public sealed record NeoGeoGame(string Name, string Description) { /* Year, Manufacturer, CloneOf, RomOf, IsBios, Roms… */ }  public sealed record GameCatalogEntry(NeoGeoGame Game, string? RomLocation) { bool HasRom; }
public sealed class GameCatalog : IGameRomLayoutProvider {   // -listxml en flux, filtre neosprite_opt, cache disque par version + exécutable
    GameCatalog(MameInstallation mame, string cacheDirectory, IEnumerable<string>? romPaths = null); Task LoadAsync(bool forceRefresh = false, ct);
    IReadOnlyList<GameCatalogEntry> Entries, AvailableGames; GameCatalogEntry? Find(string); string? FindRomDirectory(string); bool TryGetLayout(string, out GameRomLayout?, out string?); }
public sealed record MameLaunchOptions { required string ExchangeDirectory; string? PluginsDirectory, RomCacheDirectory, CaptureKey; bool Window = true, Debug, NoReadConfig; /* … */ }
public sealed class MameLauncher : IDisposable { MameLauncher(MameInstallation, MameConfiguration? = null); MameSession Launch(string game, MameLaunchOptions o); // un seul MAME ; NEOSPRITES_EXCHANGE_DIR toujours fixée
    MameSession? Current; ProcessStartInfo CreateStartInfo(string game, MameLaunchOptions o); static string? FindBundledPluginsDirectory(string? start = null); event SessionStarted, SessionExited; }
public sealed class MameSession : IDisposable { string Game; PluginChannel Channel; bool HasExited; int? ExitCode; IReadOnlyList<string> Output; Task<bool> StopAsync(TimeSpan? timeout = null, ct); void Kill(); event Exited; }
public sealed class PluginChannel : IDisposable {           // command.json / status.json ; événements sur le pool de threads
    PluginStatus? Status; bool IsAlive; event StatusChanged; event EventHandler<CaptureArrivedEventArgs> CaptureArrived /* une fois par .nscap final */;
    Task<PluginStatus> SendAsync(string command, JsonObject? args = null, ...); Task<string> CaptureAsync(...); Task<PluginStatus> DumpRomsAsync(string cacheRoot, ...); Task PauseAsync/ResumeAsync/ExitAsync(ct); }
public enum RomCacheState { Missing, Stale, Valid }
public sealed class RomCacheService { RomCacheService(string cacheRoot); RomCacheState GetState(string game, string? mameVersion); Task<RomCacheResult> EnsureAsync(PluginChannel, string game, string? mameVersion, IProgress<RomCacheProgress>? = null, ct);
    RomSetProvider CreateProvider(IGameRomLayoutProvider? layouts = null, string? romsDirectory = null); }   // cache puis zips
public static class PluginPaths { static string ForPlugin(string directory); }   // chemins donnés au plugin (forme 8.3 si non ASCII sous Windows)
public sealed class MameException : Exception; public sealed class PluginChannelException : Exception { PluginStatus? Status; }
```
