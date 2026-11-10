using System.Text;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Graphics;

public class Crc32Tests
{
    [Fact]
    public void MatchesStandardCheckValue() =>
        Assert.Equal(0xCBF43926u, Crc32.Compute("123456789"u8));

    [Fact]
    public void EmptyInputIsZero() => Assert.Equal(0u, Crc32.Compute([]));

    [Fact]
    public void PngIendChunkCrc() =>
        Assert.Equal(0xAE426082u, Crc32.Compute("IEND"u8));

    [Fact]
    public void AppendEqualsComputeOfConcatenation()
    {
        var a = Encoding.ASCII.GetBytes("Hello, ");
        var b = Encoding.ASCII.GetBytes("NeoGeo!");
        Assert.Equal(Crc32.Compute([.. a, .. b]), Crc32.Append(Crc32.Compute(a), b));
    }
}
