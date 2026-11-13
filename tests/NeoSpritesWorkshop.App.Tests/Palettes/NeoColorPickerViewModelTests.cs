using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Tests.Palettes;

public sealed class NeoColorPickerViewModelTests
{
    [Fact]
    public void HexAndSlidersDescribeTheSameWordForEveryColor()
    {
        var picker = new NeoColorPickerViewModel();
        var edits = 0;
        picker.ColorEdited += (_, _) => edits++;

        for (var raw = 0; raw <= 0xFFFF; raw++)
        {
            var color = new NeoColor((ushort)raw);

            // $xxxx → sliders
            picker.HexText = color.ToString();
            picker.CommitHexCommand.Execute(null);
            Assert.Equal(color, picker.Color);
            Assert.Equal((color.R5, color.G5, color.B5, color.Dark), (picker.Red, picker.Green, picker.Blue, picker.Dark));

            // sliders → $xxxx (from black, components set one by one)
            picker.Load(NeoColor.Black);
            picker.Red = color.R5;
            picker.Green = color.G5;
            picker.Blue = color.B5;
            picker.Dark = color.Dark;
            Assert.Equal(color, picker.Color);
            Assert.Equal(color.ToString(), picker.HexText);
        }

        Assert.True(edits > 0xFFFF);
    }

    [Fact]
    public void LoadDoesNotRaiseAndEditsReportTheirKind()
    {
        var picker = new NeoColorPickerViewModel();
        var edits = new List<NeoColorEditedEventArgs>();
        picker.ColorEdited += (_, e) => edits.Add(e);

        picker.Load(new NeoColor(0x8F00));
        Assert.Empty(edits);
        Assert.Equal("$8F00", picker.HexText);
        Assert.True(picker.Dark);

        picker.Green = 31;
        Assert.True(edits[^1].IsContinuous);
        Assert.Equal(picker.Color, edits[^1].Color);

        picker.Dark = false;
        Assert.False(edits[^1].IsContinuous);
        Assert.False(edits[^1].Color.Dark);

        picker.HexText = "0x1234";
        Assert.Equal(2, edits.Count);
        picker.CommitHexCommand.Execute(null);
        Assert.Equal(new NeoColor(0x1234), edits[^1].Color);
        Assert.False(edits[^1].IsContinuous);
        Assert.Equal("$1234", picker.HexText);
    }

    [Fact]
    public void AnInvalidHexTextIsFlaggedAndRestored()
    {
        var picker = new NeoColorPickerViewModel();
        picker.Load(new NeoColor(0x7FFF));
        var edits = 0;
        picker.ColorEdited += (_, _) => edits++;

        picker.HexText = "$12345";
        Assert.True(picker.HasHexError);
        picker.CommitHexCommand.Execute(null);
        Assert.False(picker.HasHexError);
        Assert.Equal("$7FFF", picker.HexText);
        Assert.Equal(0, edits);
    }

    [Fact]
    public void ThePreviewUsesTheMameConversion()
    {
        var picker = new NeoColorPickerViewModel();
        var color = new NeoColor(0x8F0F);
        picker.Load(color);
        var argb = color.ToArgb32();
        Assert.Equal(argb, NeoColorPickerViewModel.ToAvalonia(color).ToUInt32());
        Assert.Contains(((argb >> 16) & 0xFF).ToString(System.Globalization.CultureInfo.InvariantCulture), picker.RgbText);
    }
}
