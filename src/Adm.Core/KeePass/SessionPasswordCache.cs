namespace Adm.Core.KeePass;

/// <summary>
/// PSM passwords typed by hand, kept for the life of ADM only when the user asks to:
/// in memory, encrypted (DPAPI on Windows), never written to disk. Cleared when ADM closes.
/// </summary>
public sealed class SessionPasswordCache
{
    private readonly Func<string, string> _protect;
    private readonly Func<string, string?> _unprotect;
    private readonly Dictionary<string, (string Label, string UserName, string Protected)> _items = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="protect">Encrypts a password (DPAPI in the app).</param>
    /// <param name="unprotect">Decrypts it, or null when it cannot.</param>
    public SessionPasswordCache(Func<string, string> protect, Func<string, string?> unprotect)
    {
        _protect = protect;
        _unprotect = unprotect;
    }

    public event EventHandler? Changed;

    public int Count => _items.Count;

    /// <summary>What is kept, for display: "PSM Recette (agoreau)". Never the password.</summary>
    public IReadOnlyList<string> Labels =>
        _items.Values.Select(v => $"{v.Label} ({v.UserName})").OrderBy(l => l, StringComparer.CurrentCultureIgnoreCase).ToList();

    public void Keep(string platformId, string label, PsmCredential credential)
    {
        _items[platformId] = (label, credential.UserName, _protect(credential.Password));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The kept credential when its login still matches <paramref name="userName"/>.</summary>
    public PsmCredential? Get(string platformId, string userName)
    {
        if (!_items.TryGetValue(platformId, out var item) || !string.Equals(item.UserName, userName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var password = _unprotect(item.Protected);
        return string.IsNullOrEmpty(password) ? null : new PsmCredential(item.UserName, password);
    }

    public void Forget(string platformId)
    {
        if (_items.Remove(platformId))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Clear()
    {
        if (_items.Count > 0)
        {
            _items.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
