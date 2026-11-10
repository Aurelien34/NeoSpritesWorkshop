namespace NeoGeo.Core.Tests.Graphics;

/// <summary>
/// Control values produced by MAME's own code, tag <c>mame0276</c>: <c>compute_resistor_weights()</c>
/// (<c>src/emu/video/resnet.cpp</c>, copied verbatim), <c>combine_weights()</c> (<c>src/emu/video/resnet.h</c>),
/// <c>create_rgb_lookups()</c> and <c>paletteram_w()</c> (<c>src/mame/neogeo/neogeo_v.cpp</c>), compiled with
/// g++ 64-bit (SSE2 doubles) in a small harness on 2026-11-11, printing <c>m_palette_lookup</c> and some pens.
/// </summary>
internal static class MameColorReference
{
    /// <summary><c>m_palette_lookup[i][0]</c>: normal.</summary>
    public static readonly byte[] Normal =
        [0, 8, 14, 22, 30, 38, 44, 52, 65, 73, 79, 86, 95, 103, 109, 117, 138, 146, 152, 160, 169, 176, 182, 190, 203, 211, 217, 225, 233, 241, 247, 255];

    /// <summary><c>m_palette_lookup[i][1]</c>: dark bit set.</summary>
    public static readonly byte[] Dark =
        [0, 8, 14, 21, 30, 38, 44, 51, 64, 71, 77, 85, 94, 101, 107, 115, 136, 144, 150, 158, 166, 174, 180, 188, 200, 208, 214, 221, 230, 238, 244, 251];

    /// <summary><c>m_palette_lookup[i][2]</c>: screen shadow.</summary>
    public static readonly byte[] Shadow =
        [0, 4, 8, 12, 17, 21, 25, 29, 36, 40, 44, 48, 53, 57, 61, 65, 77, 81, 85, 89, 94, 98, 102, 106, 113, 117, 121, 125, 130, 134, 138, 142];

    /// <summary><c>m_palette_lookup[i][3]</c>: dark bit and screen shadow.</summary>
    public static readonly byte[] DarkShadow =
        [0, 4, 8, 12, 17, 21, 24, 29, 36, 40, 43, 48, 53, 57, 60, 64, 76, 81, 84, 88, 93, 97, 101, 105, 112, 116, 120, 124, 129, 133, 136, 141];

    /// <summary>Raw word → (normal RGB, shadow RGB) as 0xRRGGBB, from the same harness.</summary>
    public static readonly (ushort Raw, uint Rgb, uint ShadowRgb)[] Pens =
    [
        (0x0000, 0x000000, 0x000000),
        (0x7FFF, 0xFFFFFF, 0x8E8E8E),
        (0xFFFF, 0xFBFBFB, 0x8D8D8D),
        (0x8000, 0x000000, 0x000000),
        (0x0F00, 0xF70000, 0x8A0000),
        (0x4F00, 0xFF0000, 0x8E0000),
        (0xCF00, 0xFB0000, 0x8D0000),
        (0x49CC, 0xA0CBCB, 0x597171),
        (0x1234, 0x1E2C49, 0x111928),
        (0x5555, 0x564F56, 0x302C30),
        (0xAAAA, 0xA6AEA6, 0x5D615D),
        (0x8FFF, 0xF4F4F4, 0x888888),
    ];
}
