using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using NeoSpritesWorkshop.App.Services.Dialogs;

namespace NeoSpritesWorkshop.App.Views.Dialogs;

/// <summary>Simple modal message box with a list of buttons; returns the clicked button index.</summary>
public partial class MessageDialog : Window
{
    private readonly int _cancelIndex;

    public MessageDialog()
        : this(string.Empty, string.Empty, ["OK"], 0, DialogSeverity.Information)
    {
    }

    public MessageDialog(string title, string message, IReadOnlyList<string> choices, int cancelIndex, DialogSeverity severity)
    {
        InitializeComponent();
        _cancelIndex = cancelIndex;
        Title = title;
        MessageText.Text = message;
        (SeverityGlyph.Text, SeverityGlyph.Foreground) = severity switch
        {
            DialogSeverity.Error => ("✖", Brushes.IndianRed),
            DialogSeverity.Warning => ("!", Brushes.Orange),
            _ => ("i", Brushes.SteelBlue),
        };

        for (var i = 0; i < choices.Count; i++)
        {
            var index = i;
            var button = new Button
            {
                Content = choices[i],
                MinWidth = 90,
                IsDefault = i == 0,
                IsCancel = i == cancelIndex,
            };
            if (i == 0)
            {
                button.Classes.Add("accent");
            }

            button.Click += (_, _) => Close(index);
            ButtonsPanel.Children.Add(button);
        }

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close(_cancelIndex);
                e.Handled = true;
            }
        };
    }
}
