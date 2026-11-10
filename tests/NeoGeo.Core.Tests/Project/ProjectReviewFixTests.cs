using System.Text;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Tests.Project;

public sealed class ProjectReviewFixTests
{
    [Fact]
    public void Removed_palette_id_is_not_reused()
    {
        var project = NeoProject.CreateNew("test");
        var a = project.Palettes.Add(Palette.Black.With(1, new NeoColor(0x7FFF)));
        var b = project.Palettes.Add(Palette.Black.With(1, new NeoColor(0x0F00)));
        Assert.True(project.Palettes.Remove(b));

        var c = project.Palettes.Add(Palette.Black.With(1, new NeoColor(0x00F0)));

        Assert.NotEqual(b, c);
        Assert.True(c > a);
    }

    [Theory]
    [InlineData("\"palettes\": [null]")]
    [InlineData("\"scenes\": [null]")]
    [InlineData("\"scenes\": [{ \"name\": \"s\", \"objects\": [null] }]")]
    [InlineData("\"scenes\": [{ \"name\": \"s\", \"objects\": [{ \"columns\": [null] }] }]")]
    [InlineData("\"scenes\": [{ \"name\": \"s\", \"objects\": [{ \"columns\": [{ \"tiles\": [null] }] }] }]")]
    public void Null_entries_are_reported_as_format_errors(string fragment)
    {
        var json = "{ \"format\": \"neosprites-project\", \"version\": 2, \"game\": \"test\", " + fragment + " }";

        Assert.Throws<ProjectFormatException>(() => new ProjectSerializer().Load(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Null_fix_row_is_reported_as_format_error()
    {
        var project = NeoProject.CreateNew("test");
        var json = ProjectSerializer.Serialize(project);
        var firstRow = json.IndexOf("\"cells\": [", StringComparison.Ordinal);
        var start = json.IndexOf('"', json.IndexOf('[', firstRow) + 1);
        var end = json.IndexOf('"', start + 1);
        var broken = json[..start] + "null" + json[(end + 1)..];

        Assert.Throws<ProjectFormatException>(() => new ProjectSerializer().Load(Encoding.UTF8.GetBytes(broken)));
    }
}
