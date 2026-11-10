using System.Collections;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project;

/// <summary>A palette of the table. <see cref="Id"/> is stable for the life of the document.</summary>
public sealed class PaletteEntry
{
    internal PaletteEntry(int id, Palette palette, string? name)
    {
        Id = id;
        Palette = palette;
        Name = name;
    }

    /// <summary>Stable id referenced by tiles and fix slots.</summary>
    public int Id { get; }

    /// <summary>The 16 colors (immutable value; replace it with <see cref="PaletteTable.SetPalette"/>).</summary>
    public Palette Palette { get; internal set; }

    /// <summary>Optional display name.</summary>
    public string? Name { get; internal set; }
}

/// <summary>
/// The project's palette table: entries in file order, addressed by stable id, searchable by value.
/// Duplicates by value are allowed (e.g. loaded files) but <see cref="GetOrAdd"/> never creates one.
/// </summary>
public sealed class PaletteTable : IReadOnlyList<PaletteEntry>
{
    private readonly NeoProject? _owner;
    private readonly List<PaletteEntry> _entries = [];
    private readonly Dictionary<int, PaletteEntry> _byId = [];
    private int _nextId;

    /// <summary>Creates a detached table (not linked to a project, raises no event).</summary>
    public PaletteTable()
    {
    }

    internal PaletteTable(NeoProject owner) => _owner = owner;

    /// <inheritdoc/>
    public int Count => _entries.Count;

    /// <summary>Entry at a position of the table (not an id).</summary>
    public PaletteEntry this[int index] => _entries[index];

    /// <summary>
    /// Next id <see cref="Add(Palette, string?)"/> will use: one more than the highest id ever inserted in this table.
    /// Ids are never reused after a removal, so a dangling reference cannot silently point to a newer palette.
    /// </summary>
    public int NextId => _nextId;

    /// <summary>True if <paramref name="id"/> exists.</summary>
    public bool Contains(int id) => _byId.ContainsKey(id);

    /// <summary>Entry with this id.</summary>
    /// <exception cref="KeyNotFoundException">Unknown id.</exception>
    public PaletteEntry GetById(int id) =>
        _byId.TryGetValue(id, out var e) ? e : throw new KeyNotFoundException($"Unknown palette id {id}.");

    /// <summary>Entry with this id, or false.</summary>
    public bool TryGetById(int id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PaletteEntry? entry) =>
        _byId.TryGetValue(id, out entry);

    /// <summary>Position of the entry with this id in the table, or -1.</summary>
    public int IndexOf(int id) => _entries.FindIndex(e => e.Id == id);

    /// <summary>Id of the first entry equal by value to <paramref name="palette"/>, or false.</summary>
    public bool TryFind(Palette palette, out int id)
    {
        foreach (var e in _entries)
        {
            if (e.Palette.Equals(palette))
            {
                id = e.Id;
                return true;
            }
        }

        id = -1;
        return false;
    }

    /// <summary>Id of an entry equal by value to <paramref name="palette"/>, added at the end if none exists.</summary>
    public int GetOrAdd(Palette palette) => TryFind(palette, out var id) ? id : Add(palette);

    /// <summary>Adds a palette at the end with a new id and returns that id.</summary>
    public int Add(Palette palette, string? name = null) => Insert(_entries.Count, NextId, palette, name).Id;

    /// <summary>
    /// Inserts a palette with an explicit id at a position (loading, undo of a removal).
    /// </summary>
    /// <exception cref="ArgumentException">The id already exists or is negative.</exception>
    public PaletteEntry Insert(int index, int id, Palette palette, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        if (_byId.ContainsKey(id))
        {
            throw new ArgumentException($"Palette id {id} already exists.", nameof(id));
        }

        var entry = new PaletteEntry(id, palette, name);
        _entries.Insert(index, entry);
        _byId.Add(id, entry);
        _nextId = Math.Max(_nextId, id + 1);
        Notify(entry);
        return entry;
    }

    /// <summary>Removes the entry with this id (references to it become invalid; see <see cref="ProjectValidator"/>).</summary>
    public bool Remove(int id)
    {
        if (!_byId.Remove(id, out var entry))
        {
            return false;
        }

        _entries.Remove(entry);
        Notify(entry);
        return true;
    }

    /// <summary>Replaces the colors of a palette.</summary>
    public void SetPalette(int id, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var entry = GetById(id);
        entry.Palette = palette;
        Notify(entry);
    }

    /// <summary>Renames a palette (null = no name).</summary>
    public void SetName(int id, string? name)
    {
        var entry = GetById(id);
        entry.Name = name;
        Notify(entry);
    }

    /// <inheritdoc/>
    public IEnumerator<PaletteEntry> GetEnumerator() => _entries.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private void Notify(PaletteEntry entry) => _owner?.NotifyChanged(DocumentChangeScope.Palettes, entry);
}
