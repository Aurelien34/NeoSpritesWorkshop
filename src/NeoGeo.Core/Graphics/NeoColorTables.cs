namespace NeoGeo.Core.Graphics;

/// <summary>
/// Port of MAME's NeoGeo color conversion, tag <c>mame0276</c>:
/// <list type="bullet">
/// <item><c>src/mame/neogeo/neogeo_v.cpp</c>: <c>neogeo_base_state::create_rgb_lookups()</c> and <c>paletteram_w()</c>;</item>
/// <item><c>src/emu/video/resnet.cpp</c>: <c>compute_resistor_weights()</c>; <c>src/emu/video/resnet.h</c>: <c>combine_weights()</c>.</item>
/// </list>
/// Each 5-bit component drives a resistor DAC (3900, 2200, 1000, 470, 220 ohms for bits 0..4).
/// The dark bit adds an 8200 ohm pull-down (darker output); the screen shadow adds a 150 ohm pull-down
/// (both: a parallel 8200 || 150 pull-down, truncated to an int as MAME's signature does).
/// All four weight sets share the scaler of the "normal" set, which maps the full-on output to 255.
/// The floating-point operations below follow MAME's order exactly so that rounding is identical.
/// </summary>
internal static class NeoColorTables
{
    private static readonly int[] Resistances = [3900, 2200, 1000, 470, 220];

    /// <summary>MAME <c>m_palette_lookup[i][set]</c> flattened as <c>set * 32 + i</c>; set = dark + 2 * shadow.</summary>
    internal static readonly byte[] Levels = CreateLevels();

    /// <summary>ARGB32 of every raw word, normal pens. Built lazily (type initializer, thread-safe).</summary>
    internal static uint[] Normal => NormalHolder.Table;

    /// <summary>ARGB32 of every raw word, shadow pens. Built lazily (type initializer, thread-safe).</summary>
    internal static uint[] Shadow => ShadowHolder.Table;

    private static class NormalHolder
    {
        internal static readonly uint[] Table = CreateArgbTable(shadow: false);
    }

    private static class ShadowHolder
    {
        internal static readonly uint[] Table = CreateArgbTable(shadow: true);
    }

    private static byte[] CreateLevels()
    {
        var weightsNormal = ComputeResistorWeights(-1, 0, out var scaler);
        var weightsDark = ComputeResistorWeights(scaler, 8200, out _);
        var weightsShadow = ComputeResistorWeights(scaler, 150, out _);
        // MAME passes the double 1/(1/8200 + 1/150) to an int parameter: implicit truncation (147).
        var weightsDarkShadow = ComputeResistorWeights(scaler, (int)(1.0 / ((1.0 / 8200) + (1.0 / 150))), out _);

        var levels = new byte[4 * 32];
        for (var i = 0; i < 32; i++)
        {
            levels[i] = CombineWeights(weightsNormal, i);
            levels[32 + i] = CombineWeights(weightsDark, i);
            levels[64 + i] = CombineWeights(weightsShadow, i);
            levels[96 + i] = CombineWeights(weightsDarkShadow, i);
        }

        return levels;
    }

    /// <summary>
    /// <c>compute_resistor_weights(0, 255, scaler, 5, resistances, weights, pulldown, 0, ...)</c> for a single network.
    /// </summary>
    private static double[] ComputeResistorWeights(double scaler, int pulldown, out double scale)
    {
        const int minval = 0, maxval = 255;
        var count = Resistances.Length;
        var w = new double[count];

        for (var n = 0; n < count; n++)
        {
            var r0 = pulldown == 0 ? 1.0 / 1e12 : 1.0 / pulldown;
            var r1 = 1.0 / 1e12; // no pull-up

            for (var j = 0; j < count; j++)
            {
                if (j == n)
                {
                    r1 += 1.0 / Resistances[j];
                }
                else
                {
                    r0 += 1.0 / Resistances[j];
                }
            }

            r0 = 1.0 / r0;
            r1 = 1.0 / r1;
            var vout = ((maxval - minval) * r0 / (r1 + r0)) + minval;
            w[n] = Math.Clamp(vout, minval, maxval);
        }

        var max = 0.0;
        for (var n = 0; n < count; n++)
        {
            max += w[n];
        }

        scale = scaler < 0.0 ? maxval / max : scaler;

        for (var n = 0; n < count; n++)
        {
            w[n] *= scale;
        }

        return w;
    }

    /// <summary>
    /// <c>combine_weights(tab, i0, i1, i2, i3, i4)</c>: right-associative sum, then <c>int(x + 0.5)</c>,
    /// stored in a <c>uint8_t</c>.
    /// </summary>
    private static byte CombineWeights(double[] tab, int i)
    {
        int i0 = i & 1, i1 = (i >> 1) & 1, i2 = (i >> 2) & 1, i3 = (i >> 3) & 1, i4 = (i >> 4) & 1;
        var sum = (tab[0] * i0) + ((tab[1] * i1) + ((tab[2] * i2) + ((tab[3] * i3) + (tab[4] * i4))));
        return (byte)(int)(sum + 0.5);
    }

    private static uint[] CreateArgbTable(bool shadow)
    {
        var levels = Levels;
        var table = new uint[65536];
        for (var data = 0; data < table.Length; data++)
        {
            // neogeo_base_state::paletteram_w
            var dark = data >> 15;
            var r = ((data >> 14) & 0x1) | ((data >> 7) & 0x1e);
            var g = ((data >> 13) & 0x1) | ((data >> 3) & 0x1e);
            var b = ((data >> 12) & 0x1) | ((data << 1) & 0x1e);
            var set = ((shadow ? 2 : 0) + dark) * 32;
            table[data] = 0xFF000000u
                | ((uint)levels[set + r] << 16)
                | ((uint)levels[set + g] << 8)
                | levels[set + b];
        }

        return table;
    }
}
