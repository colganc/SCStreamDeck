namespace SCStreamDeck.Services.Core;

/// <summary>
///     A key of a deprecated type that is currently loaded by Stream Deck.
/// </summary>
public sealed record DeprecatedKeyInfo(string KeyType, int? Row, int? Column, string? Function);

/// <summary>
///     Lists the keys of deprecated types that are currently loaded, so the Config key can show them.
///     Stream Deck only loads keys that are visible (current page of the current profile), so the list only
///     contains those. Keys are tracked by instance, so a page switch that recreates a key cannot remove its replacement.
/// </summary>
public sealed class DeprecatedKeyRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<object, DeprecatedKeyInfo> _keys = new(ReferenceEqualityComparer.Instance);

    public event Action? Changed;

    /// <summary>
    ///     Adds the key, or replaces its information when it is already tracked.
    /// </summary>
    public void Register(object owner, DeprecatedKeyInfo info)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(info);

        lock (_gate)
        {
            if (_keys.TryGetValue(owner, out DeprecatedKeyInfo? existing) && existing == info)
            {
                return;
            }

            _keys[owner] = info;
        }

        Changed?.Invoke();
    }

    public void Unregister(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        bool removed;
        lock (_gate)
        {
            removed = _keys.Remove(owner);
        }

        if (removed)
        {
            Changed?.Invoke();
        }
    }

    /// <summary>
    ///     The loaded keys, ordered by type, then row, then column.
    /// </summary>
    public IReadOnlyList<DeprecatedKeyInfo> GetKeys()
    {
        lock (_gate)
        {
            return _keys.Values
                .OrderBy(k => k.KeyType, StringComparer.OrdinalIgnoreCase)
                .ThenBy(k => k.Row ?? int.MaxValue)
                .ThenBy(k => k.Column ?? int.MaxValue)
                .ToList();
        }
    }
}
