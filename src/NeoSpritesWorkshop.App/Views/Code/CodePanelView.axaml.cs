using Avalonia;
using Avalonia.Controls;
using AvaloniaEdit.Document;
using AvaloniaEdit.Folding;
using NeoSpritesWorkshop.App.ViewModels.Code;

namespace NeoSpritesWorkshop.App.Views.Code;

/// <summary>"Generated code" panel: read-only AvaloniaEdit with vasm highlighting, folding and block navigation.</summary>
public partial class CodePanelView : UserControl
{
    private CodePanelViewModel? _viewModel;
    private FoldingManager? _folding;

    public CodePanelView()
    {
        InitializeComponent();
        Editor.Document = new TextDocument();
        Editor.Options.EnableHyperlinks = false;
        Editor.Options.EnableEmailHyperlinks = false;
        ApplyTheme();
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        DataContextChanged += (_, _) => Bind(DataContext as CodePanelViewModel);
        Bind(DataContext as CodePanelViewModel);
    }

    /// <summary>The editor (tests).</summary>
    internal AvaloniaEdit.TextEditor CodeEditor => Editor;

    /// <summary>The folds of the editor, null while the view is not in a visual tree (tests).</summary>
    internal FoldingManager? Folding => _folding;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        InstallFolding();
        ApplyTheme();
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_folding is not null)
        {
            FoldingManager.Uninstall(_folding);
            _folding = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void InstallFolding() => _folding ??= FoldingManager.Install(Editor.TextArea);

    private void Bind(CodePanelViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        if (_viewModel is not null)
        {
            _viewModel.CodeChanged -= OnCodeChanged;
            _viewModel.BlockNavigationRequested -= OnBlockNavigationRequested;
        }

        _viewModel = viewModel;
        if (_viewModel is not null)
        {
            _viewModel.CodeChanged += OnCodeChanged;
            _viewModel.BlockNavigationRequested += OnBlockNavigationRequested;
        }

        Refresh();
    }

    private void ApplyTheme() => Editor.SyntaxHighlighting = Asm68kHighlighting.Get(Asm68kHighlighting.IsDark(ActualThemeVariant));

    private void OnCodeChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>Puts the generated text in the editor (keeping the scroll position) and rebuilds the folds.</summary>
    private void Refresh()
    {
        var text = _viewModel?.Text ?? string.Empty;
        var document = Editor.Document;
        if (document.TextLength != text.Length || document.Text != text)
        {
            var offset = Editor.VerticalOffset;
            document.Text = text;
            document.UndoStack.ClearAll();
            Editor.ScrollToVerticalOffset(offset);
        }

        if (_folding is not null && _viewModel is not null)
        {
            CodeFolding.Update(_folding, document, _viewModel.Result.Blocks);
        }
    }

    private void OnBlockNavigationRequested(object? sender, CodeBlockInfo block)
    {
        var document = Editor.Document;
        if (block.FirstLine < 1 || block.FirstLine > document.LineCount)
        {
            return;
        }

        var line = document.GetLineByNumber(block.FirstLine);
        if (_folding is not null)
        {
            foreach (var fold in _folding.GetFoldingsContaining(line.Offset))
            {
                fold.IsFolded = false;
            }
        }

        Editor.TextArea.Caret.Offset = line.Offset;
        Editor.ScrollTo(block.FirstLine, 0);
    }
}
