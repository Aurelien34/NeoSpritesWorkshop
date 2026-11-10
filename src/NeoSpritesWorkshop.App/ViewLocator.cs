using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App;

/// <summary>Explicit view model → view mapping, registered with <c>services.AddView&lt;TViewModel, TView&gt;()</c>.</summary>
public sealed record ViewRegistration(Type ViewModelType, Type ViewType);

/// <summary>
/// Resolves the view of a view model:
/// <list type="number">
/// <item>an explicit <see cref="ViewRegistration"/> (for the view model type or one of its base types);</item>
/// <item>the naming convention, in the view model's assembly: <c>Ns.ViewModels.FooViewModel</c> →
/// <c>Ns.Views.FooView</c>, else <c>Ns.ViewModels.FooView</c> (same namespace), <c>FooPanelViewModel</c> →
/// <c>FooPanelView</c>, etc.</item>
/// </list>
/// Views are created through the DI container (constructor injection is possible). Views of documents and
/// tool panels are cached per view model instance, so switching tabs keeps their state (scroll, zoom...).
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private readonly IServiceProvider? _services;
    private readonly Dictionary<Type, Type> _explicit = [];
    private readonly ConcurrentDictionary<Type, Type?> _resolved = new();
    private readonly ConditionalWeakTable<object, Control> _cache = [];

    public ViewLocator()
    {
    }

    public ViewLocator(IServiceProvider services, IEnumerable<ViewRegistration> registrations)
    {
        _services = services;
        foreach (var r in registrations)
        {
            _explicit[r.ViewModelType] = r.ViewType;
        }
    }

    public bool Match(object? data) =>
        data is INotifyPropertyChanged && data is not Control && FindViewType(data.GetType()) is not null;

    public Control? Build(object? param)
    {
        if (param is null)
        {
            return null;
        }

        var cacheable = param is IDocumentViewModel or IToolPanel;
        // A control can only have one parent: reuse the cached view only when it is detached.
        if (cacheable && _cache.TryGetValue(param, out var cached) && cached.Parent is null && cached.GetVisualParent() is null)
        {
            return cached;
        }

        var viewType = FindViewType(param.GetType());
        if (viewType is null)
        {
            return new TextBlock { Text = "View not found for " + param.GetType().FullName };
        }

        var view = (Control)(_services is null
            ? Activator.CreateInstance(viewType)!
            : ActivatorUtilities.GetServiceOrCreateInstance(_services, viewType));
        view.DataContext = param;
        if (cacheable)
        {
            _cache.AddOrUpdate(param, view);
        }

        return view;
    }

    internal Type? FindViewType(Type viewModelType) => _resolved.GetOrAdd(viewModelType, ResolveViewType);

    private Type? ResolveViewType(Type viewModelType)
    {
        for (var t = viewModelType; t is not null && t != typeof(object); t = t.BaseType)
        {
            if (_explicit.TryGetValue(t, out var registered))
            {
                return registered;
            }
        }

        var fullName = viewModelType.FullName;
        if (fullName is null || !fullName.EndsWith("ViewModel", StringComparison.Ordinal))
        {
            return null;
        }

        var viewName = fullName[..^"ViewModel".Length] + "View";
        var assembly = viewModelType.Assembly;
        var candidate = assembly.GetType(viewName.Replace(".ViewModels.", ".Views.", StringComparison.Ordinal))
                        ?? assembly.GetType(viewName);
        return candidate is not null && typeof(Control).IsAssignableFrom(candidate) ? candidate : null;
    }
}
