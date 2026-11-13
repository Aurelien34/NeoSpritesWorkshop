# NeoSprites Workshop — Plan de réécriture

Ce dossier est la **source de vérité** pour la réécriture de la suite `NeoGeoExtract` en une application moderne, multiplateforme (Windows, macOS, Linux).
Il est conçu pour que des agents indépendants puissent chacun prendre une tâche sans contexte préalable.

> **Agent : lis ce fichier en entier, puis la fiche de ta tâche (`tasks/Txx-*.md`), puis les références qu'elle cite. Rien d'autre n'est requis.**

---

## 1. Contexte

L'outil actuel (`NeoGeoExtract/`, C# .NET 8 + WinForms + Magick.NET) permet de :

1. lire des savestates MAME de jeux NeoGeo pour en extraire VRAM et palettes ;
2. visualiser l'écran, sélectionner des sprites et les copier dans une « scène » ;
3. éditer le fix layer et ses palettes ;
4. enregistrer la scène dans un projet `.ngp` ;
5. générer du code assembleur 68000 (palettes, fix map, SCB1–SCB4) ;
6. lancer MAME.

Problèmes : UI Windows uniquement et peu ergonomique, code lent (une `MagickImage` par sprite), lecture de savestate fragile (structure figée dans `SaveStateStructure.csv`), zooms (shrink) et tuiles auto-animées non gérés, bug d'encodage des couleurs dans l'ASM généré.

**L'ancien code sert de référence fonctionnelle uniquement. Il ne doit pas être modifié ni réutilisé tel quel.** Il est mal structuré et lent ; on réécrit proprement.

Captures d'écran de l'ancien outil : `Assets/*.png`. Projets d'exemple : `tests/data/legacy/*.ngp`.

## 2. Décisions actées (ne pas remettre en cause sans l'accord de l'utilisateur)

| # | Décision |
|---|---|
| D1 | **C# / .NET 10 (LTS) + Avalonia UI** (dernière version stable, épinglée par T00). MVVM avec CommunityToolkit.Mvvm. |
| D2 | **Aucune dépendance graphique externe** (pas d'ImageMagick, pas de SkiaSharp direct dans le cœur). Le cœur manipule des tampons de pixels maison ; l'affichage passe par `WriteableBitmap` Avalonia ; export PNG via encodeur maison (`ZLibStream` + CRC32). |
| D3 | **Capture via un plugin Lua MAME** (plus de parsing de `.sta`). Le plugin écrit un fichier de capture au format défini dans `reference/capture-format.md`. |
| D4 | **ROM chiffrées (CMC42/50, etc.) hors périmètre** pour l'instant. Ne pas fermer la porte (cf. dump de régions MAME). |
| D5 | **Nouveau format de projet v2** (JSON versionné, lisible, palettes en table, couleurs NeoGeo 16 bits brutes). **Les anciens `.ngp` doivent pouvoir être ouverts** (import), l'enregistrement se fait toujours en v2. |
| D6 | L'import legacy **reconstruit le mot couleur NeoGeo exact** (et non la formule buggée de l'ancien outil). Voir `reference/legacy-ngp-format.md`. |
| D7 | Le rendu reproduit le **LSPC ligne par ligne** (zoom H/V via table de skip et ROM L0, chaînes sticky, auto-animation), en portant la logique de MAME (`src/mame/neogeo/neogeo_spr.cpp`). |
| D8 | La sortie ASM reste **compatible** avec l'existant (mêmes labels, même structure de données) pour ne pas casser les projets NeoGeo de l'utilisateur. Seules les valeurs de couleurs changent (bug corrigé). Voir `reference/asm-output.md`. |
| D9 | Un **CLI** remplace `CodeGen.exe` avec la même ligne de commande (`codegen <projet> <sortie.s>`), utilisable dans les chaînes de build existantes. |
| D10 | **Ne pas casser les projets NeoGeo existants** (référence : `C:\GitProjects\NeoBubbleMan`, cf. `reference/legacy-ngp-format.md` §0) :<br>– l'import accepte les deux variantes v1 (ScreenGeneo compressé, `vram_dump.lua` non compressé) ;<br>– un **export v1** est disponible (app et CLI) tant que des scripts lisent le v1 ;<br>– l'ordre matériel d'origine (`Scb1Address`) est conservé ;<br>– **un fichier ouvert en v1 est réenregistré en v1 au même endroit par défaut** (Ctrl+S), pour que `make edit` et les scripts de NeoBubbleMan continuent de fonctionner ; la conversion en v2 est une action explicite (« Convertir en v2… » ou « Enregistrer sous » en v2), avec copie `.v1.bak` de l'original ;<br>– l'app accepte la ligne de commande de l'ancien outil (`<dossier MAME> [projet.ngp]`). |
| D11 | **Hauteur matérielle distincte du nombre de tuiles** (2026-11-11) : un objet v2 peut porter un membre facultatif `size` (taille SCB3, 1–32) ; ses colonnes peuvent contenir plus de tuiles que cette hauteur, pour garder les tuiles que le matériel lit avec un zoom V < 255. Absent = nombre de tuiles (projets existants inchangés). Mise en œuvre : T16 ; interface : T24. |
| D12 | **Effets de raster non gérés, seulement signalés** (2026-11-13) : une capture ne contient que la VRAM de fin d'image ; les écritures faites par le jeu pendant l'affichage (logo étiré, décor en feu…) ne sont pas reproduites par le rendu. Le plugin les compte et la vue Captures avertit que le rendu peut différer de MAME. Mise en œuvre : T30. |

## 3. Architecture cible

```
NeoSpritesWorkshop/                 (racine du dépôt)
├─ CLAUDE.md                        consignes courtes pour les agents
├─ global.json                      SDK .NET 10.0.115 minimum (Linux de l'utilisateur), roll-forward latestFeature
├─ .editorconfig, .gitattributes
├─ .github/workflows/ci.yml         CI (windows, ubuntu ; macos sur main et tags)
├─ docs/plan/                       ce plan
├─ NeoGeoExtract/                   ANCIEN code — lecture seule, référence      (hors Git)
├─ Assets/                          captures de l'ancien outil                (hors Git)
├─ mame/plugins/nsworkshop/         plugin Lua MAME (init.lua, plugin.json)
├─ src/
│  ├─ Directory.Build.props         réglages communs (net10.0, nullable, warnings as errors)
│  ├─ Directory.Packages.props      gestion centralisée des versions NuGet
│  ├─ NeoSpritesWorkshop.sln
│  ├─ NeoGeo.Core/                  aucune dépendance externe, aucune I/O process
│  │   ├─ Graphics/                 NeoColor, Palette, PixelBuffer, PngWriter, Crc32
│  │   ├─ Rom/                      SpriteTileSet, FixTileSet, ZoomRom, RomSet, RomCache, chargeur zip
│  │   ├─ Video/                    State/ (VideoState, vues SCB, registres) ; Rendering/ (LspcRenderer, FixRenderer, ObjectRenderer, FrameBuffer)
│  │   ├─ Capture/                  lecture des fichiers de capture (.nscap)
│  │   ├─ Extraction/               VideoState → objets de sprites (chaînes, fusion de voisins)
│  │   ├─ Project/                  modèle v2, sérialisation JSON, import legacy, commandes undo/redo
│  │   └─ Export/                   génération ASM, données VRAM, export PNG
│  ├─ NeoGeo.Mame/                  intégration MAME : localisation, -listxml/-listfull, lancement, canal de commandes
│  ├─ NeoGeo.Cli/                   exécutable `neosprites` (+ alias compat `codegen`)
│  └─ NeoSpritesWorkshop.App/       application Avalonia (Views, ViewModels, Controls, Services)
└─ tests/
   ├─ Directory.Build.props         importe src/Directory.Build.props (idem Directory.Packages.props)
   ├─ Shared/TestEnvironment.cs     helper et attributs de saut, lié dans chaque projet de test
   ├─ NeoGeo.Core.Tests/            xUnit
   ├─ NeoGeo.Mame.Tests/            xUnit
   ├─ NeoSpritesWorkshop.App.Tests/ xUnit + Avalonia.Headless (view models, contrôles)
   └─ data/                         données de test commitables (captures, baselines ASM, PNG de référence)
```

Règles de dépendance entre projets :
`App → Core, Mame` · `Cli → Core, Mame` · `Mame → Core` · `Core → (rien)`.

### Contrats d'API indicatifs

Ces signatures permettent aux tâches de travailler en parallèle (on code contre le contrat, on bouchonne le reste).
La tâche propriétaire peut les affiner **mais doit mettre à jour cette section** dans le même commit.

```csharp
namespace NeoGeo.Core.Graphics;
public readonly record struct NeoColor(ushort Raw) {          // T01 (ISpanParsable, ISpanFormattable)
    public int R5, G5, B5; public bool Dark;                  // composantes 5 bits + bit sombre
    public static NeoColor FromComponents(int r5, int g5, int b5, bool dark = false);
    public uint ToArgb32();                                   // conversion exacte MAME 0.276 (normal)
    public uint ToArgb32Shadow();                             // idem, pens « shadow » de MAME
    public static byte ComponentLevel(int c5, bool dark, bool shadow = false);
    public static NeoColor FromLegacyRgb(byte r, byte g, byte b); // import .ngp, variante ScreenGeneo
    public static NeoColor FromLegacyRgb(byte r, byte g, byte b, LegacyColorEncoding enc, out bool ambiguous);
    public static LegacyColorEncoding DetectLegacyEncoding(ReadOnlySpan<LegacyRgb> colors, out bool consistent);
    public LegacyRgb ToLegacyRgb();                           // export v1 (ScreenGeneo, sans perte)
    public override string ToString();                        // "$7FFF" ; Parse/TryParse : $7FFF, 0x7FFF, 7FFF
}
public readonly record struct LegacyRgb(byte R, byte G, byte B);
public enum LegacyColorEncoding { ScreenGeneo, Scaled }      // cf. legacy-ngp-format.md §3, §3bis
public sealed class Palette : IEquatable<Palette> {           // 16 couleurs immuables, égalité par valeur
    public Palette(ReadOnlySpan<NeoColor> colors); public Palette(ReadOnlySpan<ushort> raw);
    public ReadOnlySpan<NeoColor> Colors; public ReadOnlySpan<ushort> RawColors; public NeoColor this[int i];
    public ReadOnlySpan<uint> Argb;                           // ARGB précalculé (cache)
    public Palette With(int index, NeoColor c); public static Palette Black;
}
public readonly record struct PixelRect(int X, int Y, int Width, int Height);
public sealed class PixelBuffer {                             // ARGB32 non prémultiplié, ligne par ligne
    int Width; int Height; uint[] Pixels; PixelRect Bounds; uint this[int x, int y]; Span<uint> Row(int y);
    void Clear(uint argb = 0); void Fill(PixelRect r, uint argb);
    void Blit(PixelBuffer src, int x, int y); void Blit(PixelBuffer src, PixelRect srcRect, int x, int y);   // alpha 0 ignoré
    void BlitScaled(PixelBuffer src, int x, int y, int scale); void BlitScaled(PixelBuffer src, PixelRect srcRect, int x, int y, int scale);
    PixelBuffer Crop(PixelRect r); PixelBuffer Clone();
}
public static class PngWriter {
    public static void Write(Stream s, PixelBuffer img); public static void Write(string path, PixelBuffer img);
    public static void WriteIndexed(Stream s, int w, int h, ReadOnlySpan<byte> indices, ReadOnlySpan<uint> paletteArgb);
}
public static class Crc32 { uint Compute(ReadOnlySpan<byte>); uint Append(uint crc, ReadOnlySpan<byte>); }

namespace NeoGeo.Core.Rom;
public sealed class SpriteTileSet {                           // T03 : 1 octet (index 0–15) par pixel, 256 octets par tuile ; immuable
    static SpriteTileSet FromMameRegion(byte[] region); static SpriteTileSet FromMameRegion(ReadOnlySpan<byte> region); // span : copie
    static SpriteTileSet FromCRomPair(ReadOnlySpan<byte> cOdd, ReadOnlySpan<byte> cEven);
    static SpriteTileSet FromCRomPairs(IEnumerable<(byte[] odd, byte[] even)> pairs); static SpriteTileSet Empty;
    int TileCount; int AddressMask;                           // masque MAME : puiss. de 2 sup. / 128 − 1 ; au-delà de la ROM → tuile transparente
    ReadOnlySpan<byte> Pixels; ReadOnlySpan<byte> GetTilePixels(int tile); ReadOnlySpan<byte> GetTileRow(int tile, int row); // masque appliqué
}
public sealed class FixTileSet {                              // T03 : 64 octets par tuile 8×8
    static FixTileSet FromRom(ReadOnlySpan<byte> rom); static FixTileSet Empty;
    int TileCount; int AddressMask;                           // (longueur − 1) / 32, comme MAME ; banques du fix : l'appelant ajoute 0x1000 × banque
    ReadOnlySpan<byte> Pixels; ReadOnlySpan<byte> GetTilePixels(int tile); ReadOnlySpan<byte> GetTileRow(int tile, int row);
}
public sealed class ZoomRom {                                 // T03 : ROM L0 brute (≥ 64 Kio, 128 Kio réels)
    static ZoomRom FromRom(ReadOnlySpan<byte> rom); ReadOnlySpan<byte> Data;
    static ZoomRom Generate(); static ZoomRom Default;        // T04 : table calculée (règle de T06, = 000-lo.lo), utilisée par toutes les sources
    byte GetEntry(int zoomY, int zoomLine);                   // Data[(zoomY << 8) | zoomLine], comme draw_sprites
    static int TileOf(byte entry); static int RowOf(byte entry); // bits 7–4 / 3–0
}
public sealed record RomSet(string GameCode, SpriteTileSet Sprites, FixTileSet GameFix, FixTileSet BiosFix, ZoomRom Zoom) { string? Origin; } // T04 ; GameCode en minuscules, GameFix = Empty sans S-ROM, Origin : diagnostic

namespace NeoGeo.Core.Rom.Sources;                            // T04
public interface IRomSource {                                 // ne lève pas pour une ROM absente : false + message (fichier, dossier ou zip)
    string Name;                                              // "cache", "zip" : préfixe des messages
    bool TryLoad(string gameCode, out RomSet? set, out string? error);
    Task<RomLoadResult> LoadAsync(string gameCode, IProgress<double>? progress = null, CancellationToken ct = default); // pool de threads ; annulation : OperationCanceledException
}
public sealed record RomLoadResult(RomSet? Set, string? Error) { bool Succeeded; }
public abstract class RomSourceBase : IRomSource { protected abstract RomSet Load(string gameCode, IProgress<double>?, CancellationToken); } // lève RomLoadException
public sealed class RegionCacheRomSource : RomSourceBase {   // <cacheRoot>/<jeu>/manifest.json + <région>.bin (capture-format.md §4)
    RegionCacheRomSource(string cacheRoot); string CacheRoot; string GetGameDirectory(string gameCode); bool Contains(string gameCode);
}
public sealed class ZipRomSource : RomSourceBase {           // repli : zips du jeu, du parent puis du BIOS ; appariement CRC puis nom ; CRC vérifié
    ZipRomSource(string romsDirectory, IGameRomLayoutProvider layouts);
}
public interface IGameRomLayoutProvider { bool TryGetLayout(string gameCode, out GameRomLayout? layout, out string? error); } // implémentation réelle : GameCatalog (T14, -listxml)
public sealed record GameRomLayout(string GameCode, string? CloneOf, string? Bios, IReadOnlyList<RomFileInfo> Roms) { IReadOnlyList<string> ZipSearchOrder; }
public sealed record RomFileInfo(string Name, string Region, long Offset, long Size, uint? Crc32) { string RegionName; } // attributs de <rom> ; Crc32 null = NO_DUMP (ignoré)
public sealed class RomSetProvider {                          // sources dans l'ordre (cache puis zip) ; garde un seul jeu ; thread-safe
    RomSetProvider(params IEnumerable<IRomSource> sources); IReadOnlyList<IRomSource> Sources; RomSet? Current;
    bool TryGet(string gameCode, out RomSet? set, out string? error); Task<RomLoadResult> GetAsync(string gameCode, IProgress<double>? p = null, CancellationToken ct = default);
    void Unload();                                            // le jeu précédent est aussi libéré avant d'en charger un autre
}

namespace NeoGeo.Core.Video;
public sealed class VideoState {                              // T05
    public ushort[] Vram;            // 0x8800 mots (tableau vivant)
    public ushort[] PaletteRam;      // 2 × 4096 mots
    public int PaletteBank;          // 0 ou 1
    public LspcRegisters Registers;  // AutoAnimSpeed/Disabled/Counter/FrameCounter, FixedLayerSource, VramModulo/Offset, ScreenShadow
    public SpriteAttributes GetAttributes(int sprite);        // SCB2-4 décodés (0-511) ; SetAttributes
    public SpriteTileEntry GetTile(int sprite, int tile);     // SCB1 décodé (sprite 0-447, tuile 0-31) ; SetTile
    public FixCell GetFixCell(int col, int row);              // SetFixCell
    public ReadOnlySpan<ushort> GetPaletteWords(int index);   // banque active ; (bank, index) ; SetPaletteWords
    public Palette GetPalette(int index);                     // alloue
    public NeoColor Backdrop; public VideoState Clone();
}
public readonly record struct SpriteAttributes { ZoomH; ZoomV; int Y /* 496 - champ, -15..496 */; Sticky; Size /* brut 0-63 */; X; Scb2; Scb3; Scb4; }
public readonly record struct SpriteTileEntry { uint Tile; Palette; FlipH; FlipV; AutoAnim Anim; uint GetAnimatedTile(int counter); static FromRaw(low, high); }
public readonly record struct FixCell(ushort Raw) { Tile; Palette; }
public sealed class LspcRegisters { /* propriétés mutables, Clone/CopyFrom, égalité par valeur */ }
public sealed class LspcRenderer {                            // T06 : port de MAME 0.276 ; une instance par thread, aucune allocation après le 1er rendu
    public const int VisibleWidth = 320, VisibleHeight = 224, PlaneSize = 512, MaxSpritesPerFrame = 381, MaxSpritesPerLine = 96;
    public void Render(VideoState state, SpriteTileSet sprites, FixTileSet gameFix, FixTileSet biosFix, ZoomRom zoom,
                       RenderOptions opt, FrameBuffer target);  // efface la cible
    public void Render(VideoState state, RomSet roms, RenderOptions opt, FrameBuffer target);   // T04 : même rendu, ROM du RomSet
    public static (int Width, int Height) GetAreaSize(RenderArea area); public static ReadOnlySpan<byte> GetZoomColumns(int zoomH);
}
public sealed record RenderOptions {                          // immuable (`with`) ; RenderOptions.Default = image du matériel
    RenderArea Area; RenderLayers Layers; int? AutoAnimFrameOverride; bool EnforceSpriteLimits /* 381 par frame, 96 par ligne */;
    SpriteSet? HighlightSprites; uint HighlightColor /* ARGB, alpha = force */; SpriteSet? SpriteFilter; FixBankType FixBankType;
}
public enum RenderArea { Visible /* 320 × 224 */, FullPlane /* 512 × 512, écran visible en haut à gauche, bouclage */ }
[Flags] public enum RenderLayers { None, Backdrop = 1, Sprites = 2, Fix = 4, All = 7 }   // sans Backdrop : fond transparent (0)
public enum FixBankType { Standard, Garou, Kof2000 }          // commutation de banques du fix (cartouche)
public sealed class SpriteSet : IEnumerable<int> {            // ensemble d'index de sprites 0–511 (bitmap)
    void Add(int); void AddRange(int first, int count); bool Remove(int); bool Contains(int); void Clear(); int Count; bool IsEmpty;
    static SpriteSet FromRange(int first, int count);
}
public sealed class FrameBuffer {                             // tableaux ligne par ligne, index = y * Width + x
    FrameBuffer(int width, int height); static FrameBuffer Create(RenderArea area = Visible); int Width; int Height; void Clear(uint argb = 0);
    PixelBuffer Image; ushort[] OwnerSprite; /* sprite le plus haut par pixel, 0xFFFF (NoSprite) = aucun, inchangé sous le fix */
    byte[] OwnerTile; /* tuile 0–31 dans ce sprite, 0xFF = aucune */ bool[] FixMask; /* pixel couvert par le fix */
}
public sealed class FixRenderer {                             // fix seul, dessiné par-dessus la cible sans l'effacer
    void Render(VideoState state, FixTileSet gameFix, FixTileSet biosFix, FrameBuffer target, RenderArea area = Visible, FixBankType bankType = Standard);
}
public sealed class ObjectRenderer {                          // une chaîne sticky seule, image ajustée, fond transparent, sans limites matérielles
    static SpriteChainBounds Measure(VideoState state, int sprite);         // sprite quelconque de la chaîne (0–447)
    PixelBuffer Render(VideoState state, int sprite, SpriteTileSet sprites, ZoomRom zoom, int? autoAnimFrame = null);
    FrameBuffer RenderFrame(VideoState state, int sprite, SpriteTileSet sprites, ZoomRom zoom, int? autoAnimFrame = null);
}
public readonly record struct SpriteChainBounds(int FirstSprite, int SpriteCount, int X, int Y, int Width, int Height); // Height = fenêtre (taille × 16, 512 si ≥ 32)

namespace NeoGeo.Core.Capture;                                // T08 (capture-format.md §3, figé v1)
public static class CaptureFile {                             // ".nscap" v1 ; CaptureFormatException (FileVersion, IsFutureVersion)
    static FrameCapture Read(string path); static FrameCapture Read(Stream s); static FrameCapture Read(ReadOnlySpan<byte> data);
    static void Write(FrameCapture c, Stream s); static void Write(FrameCapture c, string path); // atomique
    static string GetFileName(CaptureMeta meta, DateTimeOffset? timestamp = null);              // <jeu>_<AAAAMMJJ-HHMMSS>_<frame>.nscap
}
public sealed class FrameCapture { CaptureMeta Meta; VideoState VideoState; byte[]? SnapshotPng; IReadOnlyList<CaptureChunk> ExtraChunks; }
public sealed record CaptureMeta(string Game) { string? MameVersion; long Frame; double EmulatedTime; DateTimeOffset? TimestampUtc; int ScreenWidth, ScreenHeight; }

namespace NeoGeo.Core.Extraction;                             // T11
public sealed class HardwareObject {                          // immuable ; colonnes de gauche à droite
    int FirstSprite; IReadOnlyList<int> Sprites; int ColumnCount; IReadOnlyList<int> ZoomH; int ZoomV;
    int X /* SCB4 */; int Y /* 496 − champ */; int Size /* SCB3 brut */; int TileCount /* min(Size, 32) */; int Width; int Height;
    PixelRect Bounds;                                         // X, Y normalisés -15..496 ; peut dépasser 512 (bouclage)
    ObjectVisibility Visibility; bool IsMerged; bool UsesTilesBeyondSize /* zoom V < 255 lisant des tuiles ≥ TileCount */;
    bool? IsEmpty;                                            // null sans SpriteTileSet ; toutes les frames d'auto-animation
    bool Contains(int sprite); int SpriteAt(int x, int y) /* modulo 512, -1 = hors */; bool Intersects(PixelRect r);
}
public enum ObjectVisibility { Offscreen, Partial, Visible }
public sealed record ExtractionOptions { bool MergeNeighbours; bool IgnoreZeroHeight = true; bool IgnoreOffscreen; bool IgnoreEmpty;
    int SpriteCount = 381; static Default; }                  // 381 = sprites affichés par le matériel ; 448 = tous
public static class ObjectExtractor {
    static IReadOnlyList<HardwareObject> Extract(VideoState s, ExtractionOptions? o = null);          // ordre du premier sprite
    static IReadOnlyList<HardwareObject> Extract(VideoState s, ExtractionOptions? o, SpriteTileSet? tiles);
    static HardwareObject? FindAt(IReadOnlyList<HardwareObject> objs, int x, int y, FrameBuffer? frame = null); // OwnerSprite, sinon rectangles
    static IReadOnlyList<HardwareObject> FindInRect(IReadOnlyList<HardwareObject> objs, PixelRect r, FrameBuffer? frame = null);
    static uint GetUsedTileMask(int size, int zoomV);         // tuiles SCB1 lues par le matériel (bit n = tuile n)
}
public sealed record ObjectImportOptions { bool FreezeAutoAnimation; int? AutoAnimFrame; string? CaptureName; static Default; }
public static class ProjectImporter {                         // noms obj_<premier sprite> ; palettes : PaletteTable.GetOrAdd ; NSX002–NSX003 (NSX001 plus émis depuis T16)
    // T16 (D11) : tuiles lues au-delà de la taille importées (jusqu'au bit le plus haut de GetUsedTileMask), SpriteObject.Size = taille si elle diffère
    static IReadOnlyList<SpriteObject> ToSpriteObjects(VideoState s, IEnumerable<HardwareObject> objs, PaletteTable target,
        ObjectImportOptions? o = null, ICollection<ProjectDiagnostic>? diags = null);
}
public sealed record FixLayerSnapshot(ushort[] Cells /* ordre FixLayer */, IReadOnlyList<Palette> Palettes /* 0–15 */, FixSource Source);
public static class FixLayerImporter { static FixLayerSnapshot FromVideoState(VideoState s); }

namespace NeoGeo.Core.Project;                                // T10a (undo/redo : T10b, ci-dessous)
public enum ProjectFileFormat { New, V1, V2 }                 // format d'origine du document (D10)
public sealed class NeoProject {                              // classes mutables ; observation à gros grain
    public static NeoProject CreateNew(string gameCode = "", string sceneName = "scene");
    string GameCode; PaletteTable Palettes; FixLayer Fix; List<Scene> Scenes; ExportSettings Export;
    JsonElement? EditorState; Dictionary<string, JsonElement> UnknownProperties;
    string? FilePath; ProjectFileFormat FileFormat; object? LegacyState;   // LegacyState : réservé à l'import/export v1 (T07)
    event EventHandler<DocumentChangedEventArgs> DocumentChanged;          // (Scope [Flags], Target)
    void NotifyChanged(DocumentChangeScope scope, object? target = null);  // à appeler après une modif. de Scenes/objets/Export
    Dictionary<int, int> CountPaletteUsages();                             // id → nb de tuiles + emplacements du fix
}
public sealed class PaletteTable : IReadOnlyList<PaletteEntry> {          // ordre du fichier, ids stables ; notifie
    int Add(Palette p, string? name = null); int GetOrAdd(Palette p); bool TryFind(Palette p, out int id);
    PaletteEntry Insert(int index, int id, Palette p, string? name = null); bool Remove(int id);
    PaletteEntry GetById(int id); bool TryGetById(int id, out PaletteEntry? e); bool Contains(int id); int IndexOf(int id);
    void SetPalette(int id, Palette p); void SetName(int id, string? name); int NextId;
}
public sealed class PaletteEntry { int Id; Palette Palette; string? Name; }
public sealed class FixLayer {                                // 40 × 32, mots "pal<<12|tile" ; notifie
    FixSource Source; ushort this[int col, int row]; ReadOnlySpan<ushort> Cells; ReadOnlySpan<int> PaletteIds;
    int GetPaletteId(int slot); void SetPaletteId(int slot, int id); void SetCells(ReadOnlySpan<ushort>); void Fill(ushort);
    static ushort MakeCell(int tile, int pal); static int TileOf(ushort); static int PaletteOf(ushort);
}
public sealed class Scene { Guid Id; string Name; int AutoAnimSpeed; bool AutoAnimEnabled; NeoColor? Backdrop; List<SpriteObject> Objects; }
public sealed class SpriteObject { Guid Id; string? Name; int X; int Y; byte ShrinkV; bool Hidden; bool Locked;
    SpriteSource? Source; List<SpriteColumn> Columns; SpriteObject Clone(bool newId = false);
    int? Size /* T16, D11 : taille SCB3 1–32, null = nb de tuiles de la colonne 0 */; int EffectiveSize /* Size ?? nb de tuiles de la colonne 0 */; }
public sealed record SpriteSource(string? Capture, int? Sprite);          // Sprite = ancien Scb1Address / 64
public sealed class SpriteColumn { byte ShrinkH; List<SpriteTileRef> Tiles; SpriteColumn Clone(); }
public sealed record SpriteTileRef(uint Tile, int PaletteId, bool FlipH = false, bool FlipV = false, AutoAnim Anim = AutoAnim.None);
public enum AutoAnim { None, TwoBit, ThreeBit }
public sealed class ExportSettings { string? Prefix; int SpritePaletteBase; bool FixPalettes, FixMap, SpritePalettes, Scb1..Scb4; string? OutputPath; }
public sealed record ProjectDiagnostic(DiagnosticSeverity Severity, string Code, string Message, string? Location = null);
public static class ProjectValidator { List<ProjectDiagnostic> Validate(NeoProject p); }   // codes NSP001–NSP017 (project-format-v2.md §3)
public sealed class ProjectSerializer {                       // instance : reçoit les points d'extension v1 (T07)
    public ProjectSerializer(ILegacyImporter? importer = null, ILegacyExporter? exporter = null);
    ProjectLoadResult Load(string path); ProjectLoadResult Load(ReadOnlySpan<byte> content, string? sourcePath = null); // zlib/JSON, v1/v2
    IReadOnlyList<ProjectDiagnostic> Save(NeoProject p, string path, ProjectFileFormat? format = null); // défaut : v1 si ouvert en v1, sinon v2 ; atomique ; .v1.bak
    static string Serialize(NeoProject p); static NeoProject Deserialize(string json);              // v2 seul
    static StringComparison PathComparison;                   // chemins (.v1.bak) : insensible à la casse sous Windows/macOS, sensible sous Linux
}
public sealed record ProjectLoadResult(NeoProject Project, IReadOnlyList<ProjectDiagnostic> Diagnostics);
public sealed class ProjectFormatException : Exception { int? FileVersion; bool IsFutureVersion; }
public interface ILegacyImporter { NeoProject Import(ReadOnlyMemory<byte> utf8Json, LegacyImportContext ctx, ICollection<ProjectDiagnostic> diags); }
public sealed record LegacyImportContext(string? SourcePath, bool WasCompressed);
public interface ILegacyExporter { IReadOnlyList<ProjectDiagnostic> GetDataLoss(NeoProject p); void Export(NeoProject p, Stream output, ICollection<ProjectDiagnostic> diags); }

namespace NeoGeo.Core.Project.Commands;                       // T10b : annuler/rétablir
public interface IDocumentCommand {                           // nom distinct de System.Windows.Input.ICommand
    string Description; void Do(NeoProject p); void Undo(NeoProject p);   // Do valide avant de modifier ; Do sert aussi au rétablissement
    bool TryMerge(IDocumentCommand next);                     // absorbe la commande suivante (déjà faite) : glisser, curseur…
}                                                             // scènes/objets référencés par instance, colonnes/tuiles par index
public abstract class DocumentCommand : IDocumentCommand {    // fusion opt-in : même type + même MergeKey non nulle + mêmes cibles
    object? MergeKey; protected virtual bool MergeCore(DocumentCommand next);  // une clé par geste (new object())
}
public sealed class UndoStack : INotifyPropertyChanged {     // une pile par document ; ne fusionne jamais au-delà du point de sauvegarde
    UndoStack(NeoProject p, int limit = DefaultLimit /* 200 */); NeoProject Project; int Limit;
    bool CanUndo, CanRedo, IsModified; string? UndoDescription, RedoDescription; int UndoCount, RedoCount;
    void Execute(IDocumentCommand c); bool Undo(); bool Redo(); void MarkSaved(); void Clear(); event EventHandler Changed;
}
// Commandes de base (notifient le document) : AddObjectsCommand(scene, objs, index?), RemoveObjectsCommand(scene, objs),
// MoveObjectsCommand(scene, objs, dx, dy), ReorderObjectsCommand(scene, newOrder) + MoveTo(scene, objs, index),
// SetObjectPropertiesCommand(obj, SpriteObjectProperties /* + init Size (T16), conservé par From(obj) with {…} */), SetColumnsCommand(obj, columns) + ForColumn(obj, i, column),
// SetFixCellsCommand(IEnumerable<FixCellEdit>) + Cell/Area/Fill, SetColorCommand(paletteId, index, color),
// AddPaletteCommand(palette, name?) → PaletteId, MergePalettesCommand(targetId, sourceIds) (remappe tuiles et emplacements du fix,
// supprime les sources), CompositeCommand(description, commands).
// T26 (PaletteMaintenanceCommands.cs) : SetPaletteCommand(paletteId, palette), SetFixPaletteCommand(slot, paletteId),
// RemovePalettesCommand(ids) (palettes inutilisées seulement), PaletteMaintenance.FindDuplicateGroups/FindUnused/
// CreateMergeDuplicatesCommand/CreateRemoveUnusedCommand (une étape d'annulation, null si rien à faire).

namespace NeoGeo.Core.Project.Legacy;                         // T07 (legacy-ngp-format.md §4–§6)
public static class DefaultProjectSerializer { static ProjectSerializer Create(); } // importeur + exporteur v1 branchés : à utiliser par l'app et le CLI
public sealed class LegacyProjectImporter : ILegacyImporter { ProjectLoadResult Import(Stream input, string? sourcePath = null); } // zlib ou JSON brut
public sealed class LegacyProjectExporter : ILegacyExporter { // scène : null = scène importée, sinon la première
    IReadOnlyList<ProjectDiagnostic> GetDataLoss(NeoProject p, Guid? sceneId);
    void Export(NeoProject p, Guid? sceneId, Stream output, ICollection<ProjectDiagnostic> diags); // diags = GetDataLoss
    byte[] ExportJson(NeoProject p, Guid? sceneId, ICollection<ProjectDiagnostic> diags);        // JSON v1 non compressé
}
public sealed class LegacyProjectState {                      // valeur de NeoProject.LegacyState après import ; réécriture v1 fidèle
    bool Compressed; LegacyColorEncoding ColorEncoding; LegacyJsonLayout Layout; bool HasScb1Address; Guid? SceneId;
    static LegacyProjectState Default;                        // projet non importé : ScreenGeneo, zlib, Scb1Address écrit
}
public enum LegacyJsonLayout { ScreenGeneo, VramDump }        // ordre des propriétés des sprites
public static class LegacyDiagnostics { /* codes NSL1xx (import), NSL2xx (export) ; NSL214 (T16) : Size ≠ nb de tuiles, export v1 tronqué à Size */ }

namespace NeoGeo.Core.Export;                                 // T12 (asm-output.md)
public static class SceneCompiler {                           // SEULE implémentation de l'encodage matériel (ASM et VRAM)
    static CompiledScene Compile(NeoProject p, Guid sceneId, ExportSettings? s = null);   // s null : p.Export ; ExportException
    static CompiledScene Compile(NeoProject p, Scene scene, ExportSettings? s = null);
    static IReadOnlyList<Palette> CollectSpritePalettes(NeoProject p, Scene scene);     // utilisées par les tuiles, uniques par valeur, ordre de la table
    static ushort Scb1Low(SpriteTileRef t); static ushort Scb1High(SpriteTileRef t, int hwPalette);
    static ushort Scb2(byte shrinkV, byte shrinkH); static ushort Scb3Main(int y, int tiles); static ushort Scb3Sticky(int tiles); static ushort Scb4(int x);
}
public sealed class CompiledScene { Scene Scene; int SpritePaletteBase; IReadOnlyList<Palette> FixPalettes; FixSource FixSource;
    ReadOnlySpan<ushort> FixCells /* 40×32 */; ReadOnlySpan<ushort> FixMap /* compactée */; int FixMapRowCount;
    IReadOnlyList<Palette> SpritePalettes; IReadOnlyList<CompiledObject> Objects; int ColumnCount; }
public sealed record CompiledObject(SpriteObject Source, int Index, string Name /* nom ou index */, IReadOnlyList<CompiledColumn> Columns);
public sealed record CompiledColumn(bool Sticky, int TileCount, ushort[] Scb1, ushort Scb2, ushort Scb3, ushort Scb4) { int Size /* T16 : taille SCB3 = obj.Size ?? TileCount */; }
public sealed class ExportException : Exception { string? Location; }   // scène inconnue, id de palette absent
public sealed record AsmBlock(AsmBlockKind Kind, string Label, string Description, ushort[] Data, int WordsPerLine = 16);
public enum AsmBlockKind { Misc, Palette, FixMap, Scb1, Scb2, Scb3, Scb4 }
public static class AsmWriter { void Write(TextWriter w, IReadOnlyList<AsmBlock> b, AsmWriterOptions? o = null); string ToText(...); }
public sealed class AsmWriterOptions { string NewLine = Environment.NewLine; bool NormalizeLineEndings; } // défaut : octet pour octet comme l'ancien outil (LF/CRLF mélangés sous Windows)
public static class AsmExporter {
    static string Export(NeoProject p, Guid sceneId, ExportSettings? s = null, AsmWriterOptions? o = null);
    static string ResolvePrefix(NeoProject p, Scene scene, ExportSettings s);   // Prefix, sinon nom du fichier projet, sinon nom de la scène (le CLI `codegen` : nom du fichier de sortie)
    static IReadOnlyList<AsmBlock> BuildBlocks(CompiledScene c, string prefix, ExportSettings s); // ordre asm-output.md §2, cases de s
    static IReadOnlyList<ProjectDiagnostic> CheckLabels(NeoProject p, Guid sceneId, ExportSettings? s = null); // NSE001–NSE003
}
public static class VramBuilder {                             // aperçu (T23), injection (T15)
    static VideoState Build(NeoProject p, Guid sceneId, VramBuildOptions? o = null);
    static VramBuildResult BuildDetailed(NeoProject p, Guid sceneId, ExportSettings? s = null, VramBuildOptions? o = null);
    static VramBuildResult BuildDetailed(CompiledScene c, VramBuildOptions? o = null);
}
public sealed class VramBuildOptions { int FirstSprite = 1; int PaletteBank = 0; }
public sealed record VramBuildResult(VideoState State, IReadOnlyList<VramObjectPlacement> Placements, IReadOnlyList<ProjectDiagnostic> Diagnostics) { SpriteObject? FindObject(int sprite); } // NSE010–NSE013
public sealed record VramObjectPlacement(SpriteObject Object, int FirstSprite, int SpriteCount);
public static class PngExporter {                             // objet sans zoom ; scène : après T06
    static PixelBuffer RenderObject(SpriteObject o, PaletteTable p, SpriteTileSet tiles, int animCounter = 0);
    static void WriteObject(Stream s, SpriteObject o, PaletteTable p, SpriteTileSet tiles, int scale = 1, int animCounter = 0);
    static PixelBuffer Scale(PixelBuffer img, int scale);
}

namespace NeoSpritesWorkshop.App.Controls;                    // T21a et T21b (fiches T21a, T21b : notes de passation)
public class PixelCanvas : Control {                          // PixelBuffer en pixel-art net : n = max(1, round(Zoom × RenderScaling)) pixels physiques par pixel
    PixelBuffer? Source; int Zoom /* 1–16, TwoWay */; Vector Offset /* coin du pixel 0,0, unités logiques, TwoWay */; IBrush? Background; bool IsPanning;
    AvaloniaList<ICanvasOverlay> Overlays; double RenderScaling; int DevicePixelsPerPixel; double Scale; PixelBufferBitmap Bitmap;
    void Invalidate(PixelRect? rect = null);                  // après modification des pixels de Source ; copie partielle au prochain rendu
    Point ScreenToPixel(Point); Point PixelToScreen(Point); PixelPoint GetPixelAt(Point); bool IsInImage(int x, int y);
    void ZoomAt(int zoom, Point anchor); void ZoomIn/ZoomOut/ResetZoom(Point? anchor = null); void ZoomToFit(); void CenterImage(); void PanBy(Vector);
    CanvasRenderContext GetRenderContext(); static int GetDevicePixelsPerPixel(int zoom, double scaling);
    event EventHandler<PixelPointerEventArgs> PixelHover, PixelClick, PixelPressed, PixelDragged, PixelReleased; event EventHandler PixelHoverEnded;
}
public readonly record struct PixelPointerEventArgs(int X, int Y, bool IsInImage, KeyModifiers Modifiers);
public interface ICanvasOverlay { CanvasOverlaySpace Space /* Pixel | Screen */; bool IsVisible; void Render(DrawingContext dc, in CanvasRenderContext c); event EventHandler Invalidated; }
public abstract class CanvasOverlay : ICanvasOverlay { bool IsVisible; void Invalidate(); protected void SetAndInvalidate<T>(ref T field, T value); }
public readonly struct CanvasRenderContext { Size ViewportSize; int ImageWidth, ImageHeight, Zoom, DevicePixelsPerPixel; double RenderScaling, Scale, OffsetDeviceX, OffsetDeviceY, DevicePixel;
    double PixelToScreenX/Y(double); Rect PixelRectToScreen(x, y, w, h); double ScreenToPixelX/Y(double); void GetVisiblePixelRange(out x0, out y0, out x1, out y1); }
public sealed class GridOverlay : CanvasOverlay { int CellSize = 8; int MajorCellSize = 16; IBrush MinorBrush, MajorBrush; }   // touche G
public sealed class ScreenFrameOverlay : CanvasOverlay { static PixelRect NeoGeoScreen /* 320×224 */; PixelRect ScreenRect; IBrush OffscreenBrush; IBrush? FrameBrush; }
public class PixelImage : Control { PixelBuffer? Source; int Scale /* 1–16, 0 = ajuster */; void Invalidate(PixelRect? rect = null); }   // vignettes
public sealed class PixelBufferBitmap : IDisposable { PixelBuffer? Source; void Invalidate(PixelRect? rect = null); WriteableBitmap? Flush(); }
// T21b : interaction des éditeurs d'objets (partial PixelCanvas.Interaction.cs ; démo de référence : Demo/DemoItemEditor.cs)
partial class PixelCanvas {
    bool IsSelectionEnabled /* défaut false */; Func<int, int, bool>? ItemHitTest; CanvasSnapSettings Snapping /* Alt = désactivé */; bool AllowItemDrop;
    MarqueeOverlay Marquee; SnapGuideOverlay SnapGuides; DropPreviewOverlay DropPreview; bool IsInteracting; bool CancelInteraction(); // Échap
    event EventHandler<PixelRectSelectEventArgs> RectSelecting, RectSelect; event EventHandler<PixelDragStartedEventArgs> DragStarted;
    event EventHandler<PixelDragDeltaEventArgs> DragDelta; event EventHandler<PixelDragCompletedEventArgs> DragCompleted;
    event EventHandler<PixelItemDragEventArgs> ItemDragOver, ItemDrop; event EventHandler<PixelDragDropCompletedEventArgs> ItemDragDropCompleted;
}
public enum CanvasSelectionMode { Replace, Add /* Maj */, Toggle /* Ctrl/Cmd */ }
public readonly record struct PixelRectSelectEventArgs(PixelRect Rect, KeyModifiers Modifiers) { CanvasSelectionMode Mode; }
public sealed class PixelDragStartedEventArgs { int X, Y; KeyModifiers Modifiers; bool Cancel; PixelRect MovingBounds; IReadOnlyList<PixelRect>? SnapTargets; object? DragDropPayload; DragDropEffects AllowedEffects; }
public readonly record struct PixelDragDeltaEventArgs(int Dx, int Dy, int RawDx, int RawDy, int? GuideX, int? GuideY, KeyModifiers Modifiers);
public readonly record struct PixelDragCompletedEventArgs(int Dx, int Dy, bool IsCanceled, bool IsDraggedOut);
public sealed class PixelCanvasDragData { static DataFormat<PixelCanvasDragData> Format /* en processus */; object Payload; PixelRect Bounds; int GrabX, GrabY; PixelCanvas? Source; }
public sealed class PixelItemDragEventArgs { PixelCanvasDragData Data; int X, Y; KeyModifiers Modifiers; DragDropEffects AllowedEffects, Effect; PixelRect DropBounds; }
public sealed class PixelDragDropCompletedEventArgs { PixelCanvasDragData Data; DragDropEffects Effect; }
public sealed record CanvasSnapSettings(int GridSize = 0, bool SnapToEdges = true, int Threshold = 4) { static None; bool IsEnabled; }
public static class CanvasSnapper { static CanvasSnapResult Snap(PixelRect moving, int dx, int dy, CanvasSnapSettings s, IReadOnlyList<PixelRect>? targets); static int RoundToGrid(int v, int grid); }
public sealed class SelectionOverlay : CanvasOverlay { List<PixelRect> Selected; PixelRect? Hovered; bool ShowHandles; void SetSelection(IEnumerable<PixelRect>); void SetMoveOffset(int dx, int dy); }
public sealed class MarqueeOverlay / SnapGuideOverlay / DropPreviewOverlay : CanvasOverlay;  public static class CanvasOverlayDrawing { /* traits nets en espace écran */ }
namespace NeoGeo.Mame;                                       // T14 (fiche T14 : API détaillée et usage par T15, T22, T28)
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
namespace NeoGeo.Mame.Inject;                                // T15 (capture-format.md §7, fiche T15 : usage par l'app)
public sealed record WordRange(int Start, ushort[] Words) { int End; static WordRange From(ReadOnlySpan<ushort> src, int start, int count); }
public sealed record InjectionRegisters { int? AutoAnimSpeed; bool? AutoAnimDisabled; FixSource? FixedLayerSource; static From(LspcRegisters r); }
public sealed class InjectionData { IReadOnlyList<WordRange> Vram, Palettes /* 0–0x1FFF, 2 banques */; InjectionRegisters? Registers; bool IsFullVram, IsFullPaletteRam; void Validate(); }
public static class InjectFile { const string DefaultFileName = "inject.bin"; byte[] ToBytes(InjectionData); void Write(InjectionData, Stream|string path /* atomique */); InjectionData Read(ReadOnlySpan<byte>); }
[Flags] public enum InjectionContent { None, Sprites = 1, Fix = 2, Palettes = 4, Registers = 8, All = 15 }
public static class InjectionBuilder { static InjectionData FromScene(NeoProject p, Guid sceneId, InjectionContent c = All, ExportSettings? s = null, ICollection<ProjectDiagnostic>? diags = null);
    static InjectionData FromVideoState(VideoState s, InjectionContent c = All); }   // banque active copiée dans les deux banques
public static class MameInjection {                          // extensions de PluginChannel
    Task<PluginStatus> InjectAsync(this PluginChannel ch, InjectionData d, bool freeze = true, TimeSpan? timeout = null, ct);   // PluginChannelException si erreur
    Task<PluginStatus> ReleaseInjectionAsync(this PluginChannel ch, bool restore = true, TimeSpan? timeout = null, ct);
    InjectionState ReadInjectionState(this PluginChannel ch); static InjectionState ParseInjectionState(ReadOnlySpan<byte> statusJson); }
public sealed record InjectionState(string State /* none | frozen | once */, string? File = null, long BlockedWrites = 0) { bool IsActive; static None; }
namespace NeoSpritesWorkshop.App.Services.Capture;           // T22 (fiche T22 : API détaillée et usage par T23, T15)
public sealed record CaptureObjectsPayload(string CaptureName, VideoState State, IReadOnlyList<HardwareObject> Objects) { PixelRect Bounds;
    ImportCaptureObjectsCommand CreateImportCommand(Scene scene, int dx = 0, int dy = 0, ObjectImportOptions? o = null); }   // charge utile du glisser hors d'une capture
public sealed class ImportCaptureObjectsCommand : IDocumentCommand { IReadOnlyList<SpriteObject> CreatedObjects; IReadOnlyList<int> AddedPaletteIds; List<ProjectDiagnostic> Diagnostics; }   // palettes + objets, un seul pas d'annulation
public interface ISceneDocument { Scene Scene { get; } }     // à implémenter par le document de scène (T23) : cible d'« Ajouter à la scène »
public interface ICaptureSceneTarget { Scene? GetTargetScene(NeoProject p); }   // scène du dernier ISceneDocument actif, sinon la première
public sealed class CaptureMameService : IMameActions { MameRunState State; string? RunningGame; event CaptureArrived; Task StopAsync(); }   // session MAME courante (F5/F9, dump ROM)
```

## 4. Conventions

- **Langue** : code, identifiants, commentaires et messages de commit en anglais. Documentation du plan en français.
- **Style** : `dotnet format` propre ; nullable activé ; `TreatWarningsAsErrors=true` ; pas de `async void` hors handlers UI.
- **Performance** : pas de LINQ ni d'allocation dans les boucles de rendu ; `Span<T>`, tableaux préalloués. Cible : rendu d'une frame complète 320×224 < 2 ms en Release.
- **Tests** : xUnit. Toute logique du cœur est testée. Les tests nécessitant des ROM/MAME réels sont marqués `[Trait("Category","RequiresRoms")]` et sautés si la variable d'environnement `NSW_ROMS_DIR` (ou `NSW_MAME_DIR`) est absente. **Ne jamais commiter de ROM ni de dump de ROM.** Les captures (VRAM/palettes) et PNG de référence sont commitables (petits).
- **Git** : une branche par tâche `task/Txx-slug`, de préférence dans un worktree dédié. Commits petits et explicites. Fusion dans `main` après validation.
- **Fichiers possédés** : chaque fiche liste les chemins qu'elle est seule à modifier. Pour toucher un autre chemin (ex. ajouter un package dans `Directory.Packages.props`, ajouter un projet à la `.sln`), faire un changement minimal et le signaler dans les notes de passation.
- **Ancien code** : `NeoGeoExtract/` est en lecture seule.
- **Dossiers hors Git** : `NeoGeoExtract/` et `Assets/` **ne sont pas versionnés** (décision de l'utilisateur) et sont exclus par `.gitignore`. Ils n'existent donc que dans le dépôt principal `C:\GitProjects\NeoSpritesWorkshop\`, **pas dans les worktrees**. Un agent travaillant dans un worktree les lit par ce chemin absolu.
- **Exemples legacy versionnés** (décision du 2026-11-11, pour la CI et les autres machines ; l'ancien dossier `Examples/` hors Git a été supprimé le 2026-11-12, `tests/data/legacy/` est la seule copie) : copies des `.ngp` dans `tests/data/legacy/` (ancien outil) et `tests/data/legacy/NeoBubbleMan/` (assets de NeoBubbleMan ; les tests ne lisent jamais un autre dépôt), baselines ASM de l'ancien CodeGen dans `tests/data/legacy-asm/` (`generate-legacy-baselines.ps1`). Les tests `RequiresLegacyData` les trouvent sans configuration. Les autres ressources externes passent par des variables d'environnement, et les tests qui en ont besoin sont sautés si elles sont absentes :
  - `NSW_LEGACY_DIR` → `C:\GitProjects\NeoSpritesWorkshop\NeoGeoExtract` (pour régénérer les baselines ASM avec l'ancien CLI)
  - `NSW_MAME_DIR` → `C:\MameNew`
  - `NSW_ROMS_DIR` → `C:\MameNew\roms`

## 5. Protocole pour un agent

1. Vérifier dans la fiche que toutes les dépendances sont au statut `terminé`. Sinon, ne pas commencer (ou travailler contre les contrats de la §3 avec des bouchons, si la fiche l'autorise).
2. Passer le statut de la fiche à `en cours (branche task/Txx-…)`.
3. Lire les références citées. En cas de doute sur le matériel NeoGeo, **la source MAME fait foi** (cf. `reference/neogeo-hardware.md`).
4. Implémenter dans les chemins possédés, avec tests.
5. Vérifier : `dotnet build src/NeoSpritesWorkshop.sln -c Release` et `dotnet test` verts, critères d'acceptation cochés.
6. Remplir la section « Notes de passation » (ce qui a été fait, écarts au contrat, points ouverts), passer le statut à `à valider`.
7. Si une décision dépasse la fiche (changement de contrat, de format, de dépendance), **s'arrêter et poser la question à l'utilisateur** plutôt que d'improviser.

Statuts possibles : `à faire` · `en cours (…)` · `à valider` · `terminé` · `bloqué (raison)`.
Pour voir l'état global : `grep -h "^| Statut" docs/plan/tasks/*.md` ou lire l'en-tête de chaque fiche.

## 6. Graphe des dépendances

```mermaid
graph LR
  T00[T00 Bootstrap] --> T01[T01 Primitives graphiques]
  T00 --> T20[T20 Shell App]
  T02[T02 Spike Lua MAME]
  T01 --> T03[T03 Décodeurs ROM]
  T01 --> T05[T05 VideoState]
  T01 --> T10[T10 Modèle projet v2]
  T20 --> T21a[T21a PixelCanvas socle]
  T01 --> T21a
  T21a --> T21b[T21b PixelCanvas interaction]
  T03 --> T04[T04 RomSet & cache]
  T02 --> T04
  T03 --> T06[T06 Rendu LSPC]
  T05 --> T06
  T10 --> T07[T07 Import legacy]
  T02 --> T08[T08 Plugin Lua + lecteur capture]
  T05 --> T08
  T05 --> T11[T11 Extraction d'objets]
  T10 --> T11
  T07 -.tests de compat.-> T12[T12 Export ASM]
  T10 --> T12
  T08 --> T09[T09 Corpus de référence]
  T06 --> T09
  T04 --> T09
  T12 --> T13[T13 CLI]
  T06 --> T13
  T04 --> T13
  T08 --> T14[T14 Intégration MAME]
  T04 --> T14
  T14 --> T15[T15 Injection dans MAME]
  T12 --> T15
  T21b --> T22[T22 Vue Captures]
  T06 --> T22
  T11 --> T22
  T14 --> T22
  T21b --> T23[T23 Éditeur de scène]
  T06 --> T23
  T10 --> T23
  T12 --> T23
  T23 --> T24[T24 Animation & zoom]
  T21a --> T25[T25 Éditeur fix layer]
  T10 --> T25
  T04 --> T25
  T21a --> T26[T26 Éditeur de palettes]
  T10 --> T26
  T12 --> T27[T27 Vue Code généré]
  T20 --> T27
  T20 --> T28[T28 Packaging & CI release]
  T14 --> T28
  T22 --> T29[T29 Doc utilisateur]
  T23 --> T29
  T25 --> T29
```

## 7. Vagues de parallélisation

| Vague | Tâches (parallélisables entre elles) | Remarque |
|---|---|---|
| 0 | T00, T02 | T02 nécessite MAME installé localement (session avec l'utilisateur). |
| 1 | T01, T20 | |
| 2 | T03, T05, T10, T21a | T21 a été découpée le 2026-11-11 en T21a (socle) et T21b (interaction, vague 3). |
| 3 | T04, T06, T07, T08, T11, T12*, T25**, T26 | *T12 ne dépend strictement que de T10 ; ses tests de compatibilité avec les baselines legacy sont finalisés dès que T07 est terminé. **T25 peut démarrer avec un `FixTileSet` bouchonné en attendant T04. |
| 4 | T09, T13, T14, T23, T27 | |
| 5 | T15, T22, T24 | |
| 6 | T28, T29 | |

Chemin critique : T00 → T01 → T03/T05 → T06 → T23 → T24.

## 8. Index des tâches

| ID | Titre | Dépend de | Taille | Modèle conseillé | Fiche |
|---|---|---|---|---|---|
| T00 | Bootstrap du dépôt et de la solution | — | S | Sonnet 5.5 | [tasks/T00-bootstrap.md](tasks/T00-bootstrap.md) |
| T01 | Primitives graphiques (couleur, palette, pixels, PNG) | T00 | M | Opus 5.5 | [tasks/T01-graphics-primitives.md](tasks/T01-graphics-primitives.md) |
| T02 | Spike : API Lua de MAME | — | S | Opus 5.5 | [tasks/T02-spike-mame-lua.md](tasks/T02-spike-mame-lua.md) |
| T03 | Décodeurs de tuiles (C-ROM, S-ROM, L0) | T01 | M | Opus 5.5 | [tasks/T03-rom-decoders.md](tasks/T03-rom-decoders.md) |
| T04 | RomSet : sources de ROM et cache | T03, T02 | M | Opus 5.5 | [tasks/T04-romset-cache.md](tasks/T04-romset-cache.md) |
| T05 | Modèle VideoState (VRAM, palettes, registres) | T01 | S | Sonnet 5.5 | [tasks/T05-video-state.md](tasks/T05-video-state.md) |
| T06 | Moteur de rendu LSPC + fix layer | T03, T05 | L | **Fable 5.2** | [tasks/T06-lspc-renderer.md](tasks/T06-lspc-renderer.md) |
| T07 | Import des projets legacy `.ngp` | T10 | M | Opus 5.5 | [tasks/T07-legacy-import.md](tasks/T07-legacy-import.md) |
| T08 | Plugin Lua de capture + lecteur `.nscap` | T02, T05 | M | Opus 5.5 | [tasks/T08-capture-plugin.md](tasks/T08-capture-plugin.md) |
| T09 | Corpus de référence et tests dorés | T04, T06, T08 | M | Opus 5.5 | [tasks/T09-golden-corpus.md](tasks/T09-golden-corpus.md) |
| T10 | Modèle de projet v2 + sérialisation + undo/redo | T01 | M | Opus 5.5 | [tasks/T10-project-model.md](tasks/T10-project-model.md) |
| T11 | Extraction d'objets depuis une capture | T05, T10 | M | Opus 5.5 | [tasks/T11-object-extraction.md](tasks/T11-object-extraction.md) |
| T12 | Export ASM compatible + données VRAM | T10 (T07 pour les tests de compat) | M | Opus 5.5 | [tasks/T12-asm-export.md](tasks/T12-asm-export.md) |
| T13 | CLI `neosprites` / `codegen` | T04, T06, T12 | S | Sonnet 5.5 | [tasks/T13-cli.md](tasks/T13-cli.md) |
| T14 | Intégration MAME (jeux, lancement, canal) | T04, T08 | M | Opus 5.5 | [tasks/T14-mame-integration.md](tasks/T14-mame-integration.md) |
| T15 | Aperçu : injection du projet dans MAME | T12, T14 | S | Opus 5.5 | [tasks/T15-mame-inject.md](tasks/T15-mame-inject.md) |
| T16 | Hauteur matérielle distincte du nombre de tuiles (D11) | T10, T11, T12 | S–M | Opus 5.5 | [tasks/T16-hardware-height.md](tasks/T16-hardware-height.md) |
| T20 | Shell de l'application Avalonia | T00 | M | Opus 5.5 | [tasks/T20-app-shell.md](tasks/T20-app-shell.md) |
| T21a | PixelCanvas : affichage, zoom, déplacement, PixelImage | T01, T20 | S–M | Opus 5.5 | [tasks/T21a-pixel-canvas-core.md](tasks/T21a-pixel-canvas-core.md) |
| T21b | PixelCanvas : surimpressions, sélection, glisser, glisser-déposer | T21a | S–M | Opus 5.5 | [tasks/T21b-pixel-canvas-interaction.md](tasks/T21b-pixel-canvas-interaction.md) |
| T22 | Vue Captures (source) | T06, T11, T14, T21b | L | Opus 5.5 | [tasks/T22-capture-view.md](tasks/T22-capture-view.md) |
| T23 | Éditeur de scène (cible) | T06, T10, T12, T21b | L | Opus 5.5 | [tasks/T23-scene-editor.md](tasks/T23-scene-editor.md) |
| T24 | Lecture de l'auto-animation et édition du zoom | T23 | M | Opus 5.5 | [tasks/T24-animation-zoom.md](tasks/T24-animation-zoom.md) |
| T25 | Éditeur de fix layer | T04, T10, T21a | L | Opus 5.5 | [tasks/T25-fix-editor.md](tasks/T25-fix-editor.md) |
| T26 | Éditeur de palettes | T10, T21a | M | Opus 5.5 | [tasks/T26-palette-editor.md](tasks/T26-palette-editor.md) |
| T27 | Vue Code généré | T12, T20 | S | Sonnet 5.5 | [tasks/T27-code-view.md](tasks/T27-code-view.md) |
| T28 | Packaging multiplateforme et CI de release | T14, T20 | M | Opus 5.5 | [tasks/T28-packaging.md](tasks/T28-packaging.md) |
| T29 | Documentation utilisateur | T22, T23, T25 | S | Sonnet 5.5 | [tasks/T29-user-docs.md](tasks/T29-user-docs.md) |
| T30 | Signalement des effets de raster dans les captures (D12) | T08, T22 | S | Opus 5.5 | [tasks/T30-raster-warning.md](tasks/T30-raster-warning.md) |

Tailles : S ≈ ½–1 jour agent, M ≈ 1–3, L ≈ 3+.

Modèles conseillés (Claude Code) :
- **Opus 5.5** (`claude-opus-5-5`) : modèle par défaut. Effort `high` ; `xhigh` pour les tâches L.
- **Fable 5.2** (`claude-fable-5-2`) : pour T06, où la fidélité au matériel est critique (port exact de la logique LSPC de MAME, zoom par ROM L0, cas limites). Si le rendu doré (T09) révèle des écarts difficiles, l'utiliser aussi pour le débogage. **Effort `high`** (pas `xhigh`, même pour une tâche L : la documentation de Fable 5.2 indique des gains inégaux au-delà de `high`, et `xhigh` a pesé environ la moitié du quota consommé par 3 agents le 2026-11-11).
- **Sonnet 5.5** (`claude-sonnet-5-5`) : tâches courtes et bien spécifiées (échafaudage, CLI, vue de code, documentation), pour ménager le quota.
- **Revue** : faire relire chaque branche par une session Opus 5.5 distincte (`/code-review`) avant la fusion, en particulier pour les tâches confiées à Sonnet.

## 9. Références partagées

| Document | Contenu |
|---|---|
| [reference/neogeo-hardware.md](reference/neogeo-hardware.md) | VRAM, SCB1–4, couleurs, formats de tuiles, zoom, sticky, auto-animation, limites |
| [reference/legacy-ngp-format.md](reference/legacy-ngp-format.md) | Format `.ngp` v1, bugs connus, règles de conversion |
| [reference/project-format-v2.md](reference/project-format-v2.md) | Schéma du nouveau format de projet |
| [reference/capture-format.md](reference/capture-format.md) | Contrat plugin Lua ↔ application (`.nscap`, canal de commandes, cache ROM) |
| [reference/asm-output.md](reference/asm-output.md) | Sortie ASM actuelle à préserver |
| [reference/ux-spec.md](reference/ux-spec.md) | Spécification de l'interface et des parcours utilisateur |
| [reference/ngp-v2-migration-for-scripts.md](reference/ngp-v2-migration-for-scripts.md) | Guide de migration des scripts qui lisent les `.ngp` (NeoBubbleMan) vers le v2 |

## 10. Questions ouvertes (hypothèses par défaut en attendant la réponse de l'utilisateur)

| # | Question | Hypothèse par défaut |
|---|---|---|
| Q1 | Version et chemin de MAME ? | ✅ **MAME 0.276** dans `C:\MameNew`, **exécutable `Mame.exe`** (par défaut et pour les tests). `mame.ini` : `homepath .`, `rompath roms`, `pluginspath plugins`, `state_directory sta`, `snapshot_directory snap`. `roms/` contient `neogeo.zip` et 55 jeux.<br>⚠ Ce dossier sert aussi à d'autres projets de l'utilisateur (PHC25, X07, autres exécutables compilés). `mameOkWithNeoGeo.exe` est sa copie de sauvegarde « ordre des savestates connu » : **ne jamais toucher aux exécutables ni à la configuration de `C:\MameNew`**.<br>Un plugin `neosprites` expérimental existe déjà (`C:\MameNew\plugins\neosprites`, activé dans `plugin.ini`), ainsi que des dumps produits par lui (`C:\MameNew\neosprites\mslug\*.bin`) : voir T02. |
| Q2 | Langue de l'interface ? | ✅ Anglais par défaut, ressources localisables, traduction française fournie. |
| Q3 | Assembleur cible ? | ✅ **vasm** (syntaxe Motorola, `vasmm68k_mot`). La syntaxe actuelle est conservée (`global`, `section text`, `dc.w`). |
| Q4 | Stratégie ROM : dump des régions par Lua ou lecture des zips ? | ✅ **Décidé par T02 : dump Lua mis en cache = source principale ; lecture des zips = repli limité aux cartouches standard.** Mesures (MAME 0.276, `lastbld2`, 48 Mio de sprites) : `region:read` 0,024–0,044 s pour la région sprites ; MAME lancé + 4 régions + sortie ≈ 2,0 s (1,6 s sans dump) ; `read_u32` en boucle ≈ 14 Mio/s (≈ 3,5 s, à proscrire). Lecture des zips en Python : 0,2 s, mais il faut apparier les fichiers par CRC (les noms dans les zips diffèrent de ceux de MAME), fusionner parent/clone/BIOS, et `-listxml` n'expose pas les drapeaux de chargement (`ROM_LOAD16_BYTE` déduit des offsets pairs/impairs, `ROM_CONTINUE`/`ROM_FILL`/agencements spéciaux invisibles). Les régions dumpées sont identiques aux zips pour 4 jeux standard. Détails : `reference/capture-format.md` §4. |
| Q5 | Le dépôt doit-il être publié (GitHub) pour la CI ? | ✅ Oui. **Dépôt créé par l'utilisateur** : `https://github.com/Aurelien34/NeoSpritesWorkshop` (branche `main`, commit initial avec le plan). T00 ajoute le workflow CI. |
| Q6 | Données de test : que peut-on versionner ? | ✅ Les **captures de jeux** (`.nscap` : VRAM, palettes, PNG de l'écran) **peuvent être versionnées**, sans aucune ROM. Les projets `.ngp` d'exemple de l'utilisateur et leurs baselines ASM **sont versionnés** en copie dans `tests/data/legacy/` et `tests/data/legacy-asm/`, pour rejouer les tests en CI et sur une autre machine (décision du 2026-11-11, qui remplace la précédente « hors Git »). Les tests ne lisent **jamais** un autre dépôt : les assets de NeoBubbleMan sont **copiés** dans `tests/data/legacy/NeoBubbleMan/`. |
| Q7 | Scripts Python de NeoBubbleMan qui lisent le v1 : les migrer vers le v2, ou garder l'export v1 durablement ? | ✅ Migration plus tard, préparée par [reference/ngp-v2-migration-for-scripts.md](reference/ngp-v2-migration-for-scripts.md). D'ici là, l'export v1 (D10) reste disponible. |
| Q8 | Bibliothèque de docking (panneaux flottants ou détachables) ? | ✅ **Non** pour l'instant : Grid + GridSplitter (T20) suffit. À reconsidérer si une version de Dock.Avalonia compatible avec Avalonia 12 est publiée et maintenue, et seulement à la demande de l'utilisateur. |

## 11. Évolutions possibles (hors plan, sur demande de l'utilisateur)

Fonctions repérées dans les outils annexes de NeoBubbleMan, qui pourraient être intégrées nativement plus tard :

| Idée | Outil existant |
|---|---|
| Image PNG → sprites, en réutilisant les tuiles de la C-ROM, avec réduction des couleurs et palettes compactées | `tools/ImageToSprites.cs` (≈ 80 Kio) |
| Export d'objets nommés en metasprites (frames) | `tools/ngp_frames.py` |
| Export de décors (arènes) dans l'ordre matériel | `tools/ngp_arena.py` |
| Planches de tuiles C-ROM et fix | `tools/crom_sheet.py`, `tools/fix_sheet.py` |
| Tests MAME automatisés sans interface, avec captures d'écran | `tools/test.lua`, `tools/mame.ps1` |
