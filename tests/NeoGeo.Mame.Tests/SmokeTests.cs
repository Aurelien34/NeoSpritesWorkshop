using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests;

public class SmokeTests
{
    [Fact]
    public void MameAssemblyIsReferenced() => Assert.Equal("NeoGeo.Mame", MameInfo.Name);

    [RequiresMameFact]
    public void MameDirExistsWhenConfigured() => Assert.True(Directory.Exists(TestEnvironment.MameDir));
}
