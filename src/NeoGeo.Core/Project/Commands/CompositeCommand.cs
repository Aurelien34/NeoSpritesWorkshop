namespace NeoGeo.Core.Project.Commands;

/// <summary>Several commands done and undone as one (e.g. add a palette then objects using it). Never merged.</summary>
public sealed class CompositeCommand : IDocumentCommand
{
    private readonly IDocumentCommand[] _commands;

    /// <summary>Groups <paramref name="commands"/>, done in order and undone in reverse order.</summary>
    public CompositeCommand(string description, IEnumerable<IDocumentCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(commands);
        Description = description;
        _commands = [.. commands];
        if (_commands.Length == 0 || _commands.Any(c => c is null))
        {
            throw new ArgumentException("Expected at least one command.", nameof(commands));
        }
    }

    /// <inheritdoc/>
    public string Description { get; }

    /// <summary>The grouped commands.</summary>
    public IReadOnlyList<IDocumentCommand> Commands => _commands;

    /// <summary>Does the commands in order; if one throws, the previous ones are undone before rethrowing.</summary>
    public void Do(NeoProject project)
    {
        var done = 0;
        try
        {
            for (; done < _commands.Length; done++)
            {
                _commands[done].Do(project);
            }
        }
        catch
        {
            for (var i = done - 1; i >= 0; i--)
            {
                _commands[i].Undo(project);
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public void Undo(NeoProject project)
    {
        for (var i = _commands.Length - 1; i >= 0; i--)
        {
            _commands[i].Undo(project);
        }
    }

    /// <inheritdoc/>
    public bool TryMerge(IDocumentCommand next) => false;
}
