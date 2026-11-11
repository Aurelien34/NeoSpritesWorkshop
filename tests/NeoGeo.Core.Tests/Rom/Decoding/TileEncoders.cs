namespace NeoGeo.Core.Tests.Rom.Decoding;

/// <summary>
/// Test-only encoders, written independently from the decoders from the format descriptions
/// (neogeo-hardware.md §8, §9; wiki.neogeodev.org "Sprite graphics format" / "Fix layer").
/// </summary>
internal static class TileEncoders
{
    private static readonly int[] BlockX = [8, 8, 0, 0];
    private static readonly int[] BlockY = [0, 8, 0, 8];

    /// <summary>
    /// Encodes 16×16 tiles (256 indices each, row-major) as a C-ROM pair.
    /// Each tile = 4 blocks of 8×8 in the order top-right, bottom-right, top-left, bottom-left;
    /// each block line = 2 bytes of the odd C-ROM (planes 0, 1) and 2 bytes of the even C-ROM (planes 2, 3);
    /// bit 0 of each byte is the leftmost pixel.
    /// </summary>
    public static (byte[] Odd, byte[] Even) EncodeSpritePair(ReadOnlySpan<byte> tiles)
    {
        var tileCount = tiles.Length / 256;
        var odd = new byte[tileCount * 64];
        var even = new byte[tileCount * 64];
        for (var t = 0; t < tileCount; t++)
        {
            for (var b = 0; b < 4; b++)
            {
                for (var y = 0; y < 8; y++)
                {
                    int p0 = 0, p1 = 0, p2 = 0, p3 = 0;
                    for (var x = 0; x < 8; x++)
                    {
                        int c = tiles[(t * 256) + ((BlockY[b] + y) * 16) + BlockX[b] + x];
                        p0 |= (c & 1) << x;
                        p1 |= ((c >> 1) & 1) << x;
                        p2 |= ((c >> 2) & 1) << x;
                        p3 |= ((c >> 3) & 1) << x;
                    }

                    var o = (t * 64) + (b * 16) + (y * 2);
                    odd[o] = (byte)p0;
                    odd[o + 1] = (byte)p1;
                    even[o] = (byte)p2;
                    even[o + 1] = (byte)p3;
                }
            }
        }

        return (odd, even);
    }

    /// <summary>Builds the MAME <c>sprites</c> region from C-ROM pairs as <c>ROM_LOAD16_BYTE</c> does (even byte = odd C-ROM).</summary>
    public static byte[] InterleaveLoad16Byte(params (byte[] Odd, byte[] Even)[] pairs)
    {
        var total = 0;
        foreach (var (odd, _) in pairs)
        {
            total += odd.Length * 2;
        }

        var region = new byte[total];
        var pos = 0;
        foreach (var (odd, even) in pairs)
        {
            for (var i = 0; i < odd.Length; i++)
            {
                region[pos++] = odd[i];
                region[pos++] = even[i];
            }
        }

        return region;
    }

    /// <summary>Encodes 8×8 fix tiles (64 indices each, row-major) in S-ROM format.</summary>
    public static byte[] EncodeFix(ReadOnlySpan<byte> tiles)
    {
        ReadOnlySpan<int> columnPairOffset = [0x10, 0x18, 0x00, 0x08];
        var tileCount = tiles.Length / 64;
        var rom = new byte[tileCount * 32];
        for (var t = 0; t < tileCount; t++)
        {
            for (var y = 0; y < 8; y++)
            {
                for (var pair = 0; pair < 4; pair++)
                {
                    var left = tiles[(t * 64) + (y * 8) + (pair * 2)];
                    var right = tiles[(t * 64) + (y * 8) + (pair * 2) + 1];
                    rom[(t * 32) + columnPairOffset[pair] + y] = (byte)((left & 0x0F) | (right << 4));
                }
            }
        }

        return rom;
    }

    /// <summary>Random 4-bit indices.</summary>
    public static byte[] RandomIndices(int count, int seed)
    {
        var random = new Random(seed);
        var data = new byte[count];
        for (var i = 0; i < count; i++)
        {
            data[i] = (byte)random.Next(16);
        }

        return data;
    }
}
