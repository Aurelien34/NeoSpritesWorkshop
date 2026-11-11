using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Rom.Decoding;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>
/// A random but structured video state with its synthetic ROMs, for the comparison with <see cref="MameReference"/>.
/// Every VRAM word is random (unused bits and the sprite list area included), then the sprite control blocks are
/// biased towards interesting cases: sticky chains, sizes 0 / 32 / 33+, wrap-around positions, shrunk sprites.
/// </summary>
internal sealed class RandomScene
{
    private RandomScene(VideoState state, SpriteTileSet sprites, byte[] gameFixRom, byte[] biosFixRom, ZoomRom zoom)
    {
        State = state;
        Sprites = sprites;
        GameFixRom = gameFixRom;
        BiosFixRom = biosFixRom;
        GameFix = FixTileSet.FromRom(gameFixRom);
        BiosFix = FixTileSet.FromRom(biosFixRom);
        Zoom = zoom;
    }

    public VideoState State { get; }

    public SpriteTileSet Sprites { get; }

    public byte[] GameFixRom { get; }

    public byte[] BiosFixRom { get; }

    public FixTileSet GameFix { get; }

    public FixTileSet BiosFix { get; }

    public ZoomRom Zoom { get; }

    /// <summary>Creates a scene with synthetic ROMs.</summary>
    /// <param name="seed">Random seed.</param>
    /// <param name="hiddenRatio">Probability that a chain head has a size of 0 (controls the sprite density per line).</param>
    /// <param name="gameFixTiles">Number of tiles of the game S-ROM (more than 4096 enables fix banking).</param>
    public static RandomScene Create(int seed, double hiddenRatio = 0.1, int gameFixTiles = 256)
    {
        var random = new Random(seed);

        // Sprite tiles: sometimes a region that is not a power of two (tiles beyond the ROM but under the mask).
        var tileCount = random.Next(3) switch { 0 => 64, 1 => 300, _ => 512 };
        var tilePixels = new byte[tileCount * 256];
        for (var i = 0; i < tilePixels.Length; i++)
        {
            tilePixels[i] = random.Next(4) == 0 ? (byte)0 : (byte)random.Next(1, 16);
        }

        var sprites = RenderKit.SpriteTiles(tilePixels);

        var gameFixRom = TileEncoders.EncodeFix(RandomFix(random, gameFixTiles));
        var biosFixRom = TileEncoders.EncodeFix(RandomFix(random, 128));

        // L0: the real table for two seeds out of three, otherwise random bytes (the renderer only looks it up).
        byte[] l0;
        if (random.Next(3) == 0)
        {
            l0 = new byte[ZoomRom.UsedSize];
            random.NextBytes(l0);
        }
        else
        {
            l0 = RenderKit.BuildL0Table();
        }

        return Create(random, hiddenRatio, sprites, gameFixRom, biosFixRom, ZoomRom.FromRom(l0));
    }

    /// <summary>Creates a scene (random VRAM, palettes and registers) over the given ROMs, e.g. real ones.</summary>
    public static RandomScene Create(int seed, double hiddenRatio, SpriteTileSet sprites, byte[] gameFixRom, byte[] biosFixRom, ZoomRom zoom) =>
        Create(new Random(seed), hiddenRatio, sprites, gameFixRom, biosFixRom, zoom);

    private static RandomScene Create(Random random, double hiddenRatio, SpriteTileSet sprites, byte[] gameFixRom, byte[] biosFixRom, ZoomRom zoom)
    {
        var tileCount = Math.Max(sprites.TileCount, 1);
        var state = new VideoState();
        var vram = state.Vram;
        for (var i = 0; i < vram.Length; i++)
        {
            vram[i] = (ushort)random.Next(0x10000);
        }

        for (var i = 0; i < state.PaletteRam.Length; i++)
        {
            state.PaletteRam[i] = (ushort)random.Next(0x10000);
        }

        // SCB1: 20-bit tile codes mostly inside the ROM, sometimes anywhere (address mask, tiles beyond the ROM).
        for (var address = 0; address < VideoState.FixMapBase; address += 2)
        {
            var code = random.Next(random.Next(8) == 0 ? 0x100000 : tileCount);
            vram[address] = (ushort)code;
            vram[address + 1] = (ushort)((random.Next(0x10000) & 0xFF0F) | ((code >> 12) & 0xF0));
        }

        for (var sprite = 0; sprite < VideoState.AttributeSpriteCount; sprite++)
        {
            var sticky = random.NextDouble() < 0.5;
            int rows;
            if (random.NextDouble() < hiddenRatio)
            {
                rows = 0;
            }
            else
            {
                rows = random.Next(100) switch
                {
                    < 55 => random.Next(1, 9),
                    < 70 => random.Next(9, 32),
                    < 80 => 32,
                    < 92 => 33,
                    _ => random.Next(34, 64),
                };
            }

            vram[VideoState.Scb3Base + sprite] = (ushort)((random.Next(0x200) << 7) | (sticky ? 0x40 : 0) | rows);

            var zoomBits = random.Next(10) < 3 ? 0xFFF : random.Next(0x1000);
            vram[VideoState.Scb2Base + sprite] = (ushort)((random.Next(16) << 12) | zoomBits);

            var x = random.Next(10) switch
            {
                < 6 => random.Next(320),
                < 8 => random.Next(480, 512),
                _ => random.Next(512),
            };
            vram[VideoState.Scb4Base + sprite] = (ushort)((x << 7) | random.Next(0x80));
        }

        state.PaletteBank = random.Next(2);
        state.Registers.ScreenShadow = random.Next(5) == 0;
        state.Registers.AutoAnimDisabled = random.Next(4) == 0;
        state.Registers.AutoAnimCounter = random.Next(256);
        state.Registers.FixedLayerSource = random.Next(2) == 0 ? FixSource.Game : FixSource.Bios;

        return new RandomScene(state, sprites, gameFixRom, biosFixRom, zoom);
    }

    /// <summary>The picture MAME would show, according to the literal port.</summary>
    public uint[] RenderReference(int fixBankType = MameReference.FIX_BANKTYPE_STD) =>
        new MameReference(State, Sprites, GameFixRom, BiosFixRom, Zoom, fixBankType).RenderVisible();

    /// <summary>Renders with the production renderer.</summary>
    public FrameBuffer Render(RenderOptions? options = null, LspcRenderer? renderer = null)
    {
        options ??= RenderOptions.Default;
        var frame = FrameBuffer.Create(options.Area);
        (renderer ?? new LspcRenderer()).Render(State, Sprites, GameFix, BiosFix, Zoom, options, frame);
        return frame;
    }

    private static byte[] RandomFix(Random random, int tiles)
    {
        var pixels = new byte[tiles * 64];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = random.Next(3) == 0 ? (byte)0 : (byte)random.Next(1, 16);
        }

        // A fully transparent tile now and then, so that sprites show through the fix layer.
        for (var tile = 0; tile < tiles; tile += 3)
        {
            Array.Clear(pixels, tile * 64, 64);
        }

        return pixels;
    }
}
