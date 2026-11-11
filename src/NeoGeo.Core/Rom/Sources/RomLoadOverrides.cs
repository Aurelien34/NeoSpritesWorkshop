namespace NeoGeo.Core.Rom.Sources;

/// <summary>Part of a ROM file copied to a region: <c>Length</c> file bytes written from <c>RegionOffset</c>, one every <c>Step</c> bytes.</summary>
/// <param name="RegionOffset">First region byte written.</param>
/// <param name="Length">Number of file bytes.</param>
internal readonly record struct RomChunk(long RegionOffset, long Length);

/// <summary>
/// How MAME really loads one file when <c>-listxml</c> cannot tell: <c>ROM_CONTINUE</c> (the file is split in several
/// chunks) or <c>ROM_LOAD32_BYTE</c> (one byte every 4). The chunks are consecutive in the file.
/// </summary>
/// <param name="FileName">MAME file name.</param>
/// <param name="Crc32">CRC-32 of the file (also used to match it).</param>
/// <param name="Step">Distance between two region bytes: 2 for <c>ROM_LOAD16_BYTE</c>, 4 for <c>ROM_LOAD32_BYTE</c>.</param>
/// <param name="Chunks">Consecutive parts of the file and where they go.</param>
internal sealed record RomLoadOverride(string FileName, uint Crc32, int Step, RomChunk[] Chunks);

/// <summary>
/// Sprite ROM layouts that <c>mame -listxml</c> does not describe, by game.
/// Generated from MAME 0.276 <c>src/mame/neogeo/neogeo.cpp</c> (tag <c>mame0276</c>): every <c>ROM_START</c> whose
/// <c>sprites</c> region uses <c>ROM_CONTINUE</c> or <c>ROM_LOAD32_BYTE</c>. All other sprite files are plain
/// <c>ROM_LOAD16_BYTE</c> at the <c>-listxml</c> offset (gaps between banks, as in <c>kizuna</c>, <c>kof95</c> or
/// <c>whp</c>, are visible there and need no override).
/// </summary>
internal static class RomLoadOverrides
{
    private static readonly Dictionary<string, RomLoadOverride[]> SpriteOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["alpham2p"] =
        [
            new("007_c1_210e.c11", 0x24841639, 4, [new(0x0, 0x80000)]),
            new("007_c2_29ae.c12", 0x912763ab, 4, [new(0x2, 0x80000)]),
            new("007_c3_c873.c13", 0x0743bde2, 4, [new(0x1, 0x80000)]),
            new("007_c4_2462.c14", 0x61240212, 4, [new(0x3, 0x80000)]),
            new("007_c5_5f16.c15", 0xcf9f4c53, 4, [new(0x200000, 0x80000)]),
            new("007_c6_8abc.c16", 0x3d903b19, 4, [new(0x200002, 0x80000)]),
            new("007_c7_c983.c17", 0xe41e3875, 4, [new(0x200001, 0x80000)]),
            new("007_c8_b599.c18", 0x4483e2cf, 4, [new(0x200003, 0x80000)]),
        ],
        ["burningfpa"] =
        [
            new("018_c1_2505.c1", 0x3a441c6a, 4, [new(0x0, 0x80000)]),
            new("018_c2_3f55.c2", 0xbb72404b, 4, [new(0x2, 0x80000)]),
            new("018_c3_a20d.c3", 0x87bffd2f, 4, [new(0x1, 0x80000)]),
            new("018_c4_c6e1.c4", 0x33803163, 4, [new(0x3, 0x80000)]),
            new("018_c5_2cd1.c5", 0x74391952, 4, [new(0x200000, 0x80000)]),
            new("018_c6_8135.c6", 0x95e220e6, 4, [new(0x200002, 0x80000)]),
            new("018_c7_d009.c7", 0x41326c0d, 4, [new(0x200001, 0x80000)]),
            new("018_c8_dc63.c8", 0xed3b1f04, 4, [new(0x200003, 0x80000)]),
        ],
        ["burningfpb"] =
        [
            new("c1.bin", 0x8fd6a9bb, 4, [new(0x0, 0x80000)]),
            new("c2.bin", 0x7c3464b8, 4, [new(0x2, 0x80000)]),
            new("c3.bin", 0x0ac8f1be, 4, [new(0x1, 0x80000)]),
            new("c4.bin", 0x3af6b235, 4, [new(0x3, 0x80000)]),
            new("c5.bin", 0x707205ab, 4, [new(0x200000, 0x80000)]),
            new("c6.bin", 0x10d0d2cf, 4, [new(0x200002, 0x80000)]),
            new("c7.bin", 0xdef06900, 4, [new(0x200001, 0x80000)]),
            new("c8.bin", 0x6fdc1691, 4, [new(0x200003, 0x80000)]),
        ],
        ["burningfp"] =
        [
            new("018_c1_ba06.c11", 0x6569018b, 4, [new(0x0, 0x80000)]),
            new("018_c2_d534.c12", 0x6949b501, 4, [new(0x2, 0x80000)]),
            new("018_c3_9d70.c13", 0x410f653b, 4, [new(0x1, 0x80000)]),
            new("018_c4_bf9d.c14", 0xd43bf2a5, 4, [new(0x3, 0x80000)]),
            new("018_c5_ac9d.c15", 0x837d09d3, 4, [new(0x200000, 0x80000)]),
            new("018_c6_d2a5.c16", 0x5fee51e7, 4, [new(0x200002, 0x80000)]),
            new("018_c7_d568.c17", 0x0f3f0823, 4, [new(0x200001, 0x80000)]),
            new("018_c8_d256.c18", 0x67cc9e34, 4, [new(0x200003, 0x80000)]),
        ],
        ["gpilotsp"] =
        [
            new("c11", 0x7a5158b3, 4, [new(0x0, 0x80000)]),
            new("c12", 0x41e67a5a, 4, [new(0x2, 0x80000)]),
            new("c13", 0x5f80c0d0, 4, [new(0x1, 0x80000)]),
            new("c14", 0x61227b93, 4, [new(0x3, 0x80000)]),
            new("c15", 0x96de9bb5, 4, [new(0x200000, 0x80000)]),
            new("c16", 0x2b904c85, 4, [new(0x200002, 0x80000)]),
            new("c17", 0xc0d7517d, 4, [new(0x200001, 0x80000)]),
            new("c18", 0x75569e35, 4, [new(0x200003, 0x80000)]),
        ],
        ["lresortp"] =
        [
            new("024_c1_b764.c1", 0x677749ec, 4, [new(0x0, 0x80000)]),
            new("024_c2_1951.c2", 0x104d7b59, 4, [new(0x2, 0x80000)]),
            new("024_c3_0f63.c3", 0xb0965a74, 4, [new(0x1, 0x80000)]),
            new("024_c4_c5b5.c4", 0xdcfc3860, 4, [new(0x3, 0x80000)]),
            new("024_c5_dd03.c5", 0x50322397, 4, [new(0x200000, 0x80000)]),
            new("024_c6_c81a.c6", 0xc3c93894, 4, [new(0x200002, 0x80000)]),
            new("024_c7_5edc.c7", 0x21faf72b, 4, [new(0x200001, 0x80000)]),
            new("024_c8_0850.c8", 0xfb57217b, 4, [new(0x200003, 0x80000)]),
        ],
        ["kotm2"] =
        [
            new("039-c1.c1", 0x6d1c4aa9, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("039-c2.c2", 0xf7b75337, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["kotm2a"] =
        [
            new("039-c1.c1", 0x6d1c4aa9, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("039-c2.c2", 0xf7b75337, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["kotm2p"] =
        [
            new("proto_039-c1.c1", 0x7192a787, 4, [new(0x0, 0x100000)]),
            new("proto_039-c2.c2", 0x7157eca1, 4, [new(0x2, 0x100000)]),
            new("proto_039-c3.c3", 0x11d75727, 4, [new(0x1, 0x100000)]),
            new("proto_039-c4.c4", 0x7ad48b28, 4, [new(0x3, 0x100000)]),
            new("proto_039-c5.c5", 0x5bdaf9ca, 4, [new(0x400000, 0x80000)]),
            new("proto_039-c6.c6", 0x21d4be8c, 4, [new(0x400002, 0x80000)]),
            new("proto_039-c7.c7", 0xda55fd00, 4, [new(0x400001, 0x80000)]),
            new("proto_039-c8.c8", 0x592e9267, 4, [new(0x400003, 0x80000)]),
        ],
        ["sengoku2"] =
        [
            new("040-c1.c1", 0xfaa8ea99, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("040-c2.c2", 0x87d0ec65, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["3countb"] =
        [
            new("043-c1.c1", 0xbad2d67f, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("043-c2.c2", 0xa7fbda95, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
            new("043-c3.c3", 0xf00be011, 2, [new(0x200000, 0x100000), new(0x600000, 0x100000)]),
            new("043-c4.c4", 0x1887e5c0, 2, [new(0x200001, 0x100000), new(0x600001, 0x100000)]),
        ],
        ["aof"] =
        [
            new("044-c1.c1", 0xddab98a7, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("044-c2.c2", 0xd8ccd575, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
            new("044-c3.c3", 0x403e898a, 2, [new(0x200000, 0x100000), new(0x600000, 0x100000)]),
            new("044-c4.c4", 0x6235fbaa, 2, [new(0x200001, 0x100000), new(0x600001, 0x100000)]),
        ],
        ["fatfury2"] =
        [
            new("047-c1.c1", 0xf72a939e, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("047-c2.c2", 0x05119a0d, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
            new("047-c3.c3", 0x01e00738, 2, [new(0x200000, 0x100000), new(0x600000, 0x100000)]),
            new("047-c4.c4", 0x9fe27432, 2, [new(0x200001, 0x100000), new(0x600001, 0x100000)]),
        ],
        ["viewpoin"] =
        [
            new("051-c1.c1", 0xd624c132, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("051-c2.c2", 0x40d69f1e, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["viewpoinp"] =
        [
            new("c1", 0x97a3183b, 4, [new(0x0, 0x80000)]),
            new("c2", 0xf637667a, 4, [new(0x2, 0x80000)]),
            new("c3", 0xb017d2d1, 4, [new(0x1, 0x80000)]),
            new("c4", 0x10f1624a, 4, [new(0x3, 0x80000)]),
            new("c5", 0x714a8bc4, 4, [new(0x200000, 0x80000)]),
            new("c6", 0x5bc32495, 4, [new(0x200002, 0x80000)]),
            new("c7", 0x28a0a127, 4, [new(0x200001, 0x80000)]),
            new("c8", 0x439c9036, 4, [new(0x200003, 0x80000)]),
        ],
        ["ssideki"] =
        [
            new("052-c1.c1", 0x53e1c002, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("052-c2.c2", 0x776a2d1f, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["wh1"] =
        [
            new("053-c1.c1", 0x85eb5bce, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("053-c2.c2", 0xec93b048, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["wh1h"] =
        [
            new("053-c1.c1", 0x85eb5bce, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("053-c2.c2", 0xec93b048, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["wh1ha"] =
        [
            new("053-c1.c1", 0x85eb5bce, 2, [new(0x0, 0x100000), new(0x400000, 0x100000)]),
            new("053-c2.c2", 0xec93b048, 2, [new(0x1, 0x100000), new(0x400001, 0x100000)]),
        ],
        ["stakwindev"] =
        [
            new("c1.c1", 0xfb2f29d3, 4, [new(0x0, 0x80000)]),
            new("c2.c2", 0x6108e6db, 4, [new(0x2, 0x80000)]),
            new("c3.c3", 0x702a21b1, 4, [new(0x1, 0x80000)]),
            new("c4.c4", 0x3223b05f, 4, [new(0x3, 0x80000)]),
            new("c5.c5", 0x36b93e77, 4, [new(0x200000, 0x80000)]),
            new("c6.c6", 0xa7a104c8, 4, [new(0x200002, 0x80000)]),
            new("c7.c7", 0xf0d8b2ca, 4, [new(0x200001, 0x80000)]),
            new("c8.c8", 0x3bdd06eb, 4, [new(0x200003, 0x80000)]),
            new("c9.c9", 0x25621e44, 4, [new(0x400000, 0x80000)]),
            new("c10.c10", 0x17b2115e, 4, [new(0x400002, 0x80000)]),
            new("c11.c11", 0x7d3cd161, 4, [new(0x400001, 0x80000)]),
            new("c12.c12", 0xc6970ed6, 4, [new(0x400003, 0x80000)]),
        ],
    };

    /// <summary>Games with at least one sprite file override.</summary>
    public static IEnumerable<string> Games => SpriteOverrides.Keys;

    /// <summary>The sprite file overrides of a game (empty when it has none).</summary>
    public static IReadOnlyList<RomLoadOverride> GetSprites(string gameCode) =>
        SpriteOverrides.TryGetValue(gameCode, out var overrides) ? overrides : [];

    /// <summary>The override of a sprite file of a game (matched by CRC, then by name), or null for a plain <c>ROM_LOAD16_BYTE</c>.</summary>
    public static RomLoadOverride? FindSprite(string gameCode, RomFileInfo rom)
    {
        if (!SpriteOverrides.TryGetValue(gameCode, out var overrides))
        {
            return null;
        }

        foreach (var o in overrides)
        {
            if (rom.Crc32 is { } crc ? crc == o.Crc32 : string.Equals(rom.Name, o.FileName, StringComparison.OrdinalIgnoreCase))
            {
                return o;
            }
        }

        return null;
    }
}
