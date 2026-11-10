using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void CoreAssemblyIsReferenced() => Assert.Equal("NeoGeo.Core", CoreInfo.Name);

    [Fact]
    public void TestEnvironmentDoesNotThrow()
    {
        _ = TestEnvironment.RomsDir;
        _ = TestEnvironment.VasmPath;
    }

    [RequiresLegacyDataFact]
    [Trait("Category", "RequiresLegacyData")]
    public void ExamplesDirExistsWhenConfigured() => Assert.True(Directory.Exists(TestEnvironment.ExamplesDir));
}
