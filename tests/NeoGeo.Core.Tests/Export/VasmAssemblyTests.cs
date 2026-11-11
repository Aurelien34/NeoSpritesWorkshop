using System.Diagnostics;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Export;

/// <summary>The generated files assemble with vasm (<c>NSW_VASM</c>), with the flags of NeoBubbleMan's Makefile.</summary>
[Trait("Category", "RequiresVasm")]
public sealed class VasmAssemblyTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("nsw-vasm-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [RequiresVasmFact]
    public void Synthetic_and_example_projects_assemble()
    {
        var synthetic = ExportSamples.Build();
        Assemble("synth", AsmExporter.Export(synthetic, synthetic.Scenes[0].Id));

        var example = ProjectSerializerFixture.LoadExample();
        var settings = example.Export.Clone();
        settings.Scb4 = true;
        Assemble("demo", AsmExporter.Export(example, example.Scenes[0].Id, settings));
    }

    [RequiresVasmFact]
    public void Legacy_examples_assemble()
    {
        if (!TestEnvironment.HasExamples)
        {
            Assert.Skip(TestEnvironment.SkipReason(TestEnvironment.ExamplesVar, false)!);
        }

        var serializer = DefaultProjectSerializer.Create();
        foreach (var path in Directory.GetFiles(TestEnvironment.ExamplesDir!, "*.ngp"))
        {
            var project = serializer.Load(path).Project;
            var settings = project.Export.Clone();
            settings.Prefix = Path.GetFileNameWithoutExtension(path);
            Assert.Empty(AsmExporter.CheckLabels(project, project.Scenes[0].Id, settings));
            Assemble(settings.Prefix, AsmExporter.Export(project, project.Scenes[0].Id, settings));
        }
    }

    private void Assemble(string name, string source)
    {
        var input = Path.Combine(_dir, name + ".s");
        var output = Path.Combine(_dir, name + ".o");
        File.WriteAllText(input, source);

        var psi = new ProcessStartInfo(TestEnvironment.VasmPath!)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = _dir,
        };
        foreach (var arg in new[] { "-chklabels", "-nocase", "-Fvobj", "-m68000", "-spaces", "-nowarn=62", "-quiet", "-o", output, input })
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"vasm failed on {name} ({process.ExitCode}):\n{stderr}\n{stdout.Result}");
        Assert.True(File.Exists(output) && new FileInfo(output).Length > 0, $"vasm produced no object file for {name}");
    }
}
