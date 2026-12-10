using Adm.Core.KeePass;
using KeeperSecurity.Authentication;
using KeeperSecurity.Authentication.Sync;
using KeeperSecurity.Configuration;
using KeeperSecurity.Vault;

namespace Adm.Core.Keeper;

/// <summary>
/// The user's Keeper vault, opened by SSO, for the PSM login only. Uses the official Keeper SDK:
/// <see cref="Auth"/> walks the sign-in steps (SSO page, device approval), then the vault is
/// synced in memory. Only the device key and its token are stored, encrypted for the Windows
/// user (see <see cref="ProtectedConfigurationLoader"/>). Passwords stay in memory.
/// </summary>
public sealed class KeeperClient : IAuthSyncCallback, IDisposable
{
    private readonly JsonConfigurationStorage _storage;
    private VaultOnline? _vault;

    public KeeperClient(string server, IJsonConfigurationLoader loader)
    {
        Server = string.IsNullOrWhiteSpace(server) ? Models.UserSettings.DefaultKeeperServer : server.Trim();
        _storage = new JsonConfigurationStorage(loader);
        var endpoint = new KeeperEndpoint(_storage, Server) { DeviceName = "ADM" };
        Auth = new AuthSync(_storage, endpoint) { UiCallback = this };
    }

    /// <summary>Raised (on a worker thread) each time the sign-in moves to another step.</summary>
    public event EventHandler? StepChanged;

    public string Server { get; }

    public AuthSync Auth { get; }

    /// <summary>The vault is open (signed in and synced).</summary>
    public bool IsOpen => _vault is not null;

    /// <summary>E-mail of the signed-in account, when open.</summary>
    public string? UserName => IsOpen ? Auth.Username : null;

    void IAuthSyncCallback.OnNextStep() => StepChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Starts the sign-in: Keeper answers with the SSO step (the user's identity provider).</summary>
    public Task StartAsync(string email) => Auth.Login(email.Trim());

    /// <summary>After the "Connected" step: reads the vault (folders and records) in memory.</summary>
    public async Task OpenVaultAsync()
    {
        _vault?.Dispose();
        _vault = null;
        var vault = new VaultOnline(Auth, autoKeepAlive: true);
        await vault.SyncDown();
        _vault = vault;
    }

    /// <summary>Reads the changes made in Keeper since the vault was opened.</summary>
    public async Task RefreshAsync()
    {
        if (_vault is { } vault)
        {
            await vault.SyncDown();
        }
    }

    /// <summary>Folders and records of the vault, logins only, as a tree ("Mon coffre" at the root).</summary>
    public KeePassTree Tree(string rootName)
    {
        var vault = _vault ?? throw new InvalidOperationException("Keeper vault not open.");
        var folders = vault.Folders
            .Where(f => !string.IsNullOrEmpty(f.FolderUid))
            .Select(f => new KeeperFolderInfo(f.FolderUid, f.ParentUid ?? string.Empty, f.Name ?? string.Empty))
            .ToList();
        var placesOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var folder in vault.Folders.Where(f => !string.IsNullOrEmpty(f.FolderUid)))
        {
            foreach (var uid in folder.Records)
            {
                if (!placesOf.TryGetValue(uid, out var list))
                {
                    placesOf[uid] = list = new List<string>();
                }

                list.Add(folder.FolderUid);
            }
        }

        var records = vault.KeeperRecords
            .Where(r => r is PasswordRecord || r is TypedRecord { TypeName: not ("file" or "pamUser" or "pamMachine" or "pamDatabase" or "pamDirectory") })
            .Select(r => new KeeperRecordInfo(r.Uid, r.Title ?? string.Empty, r.ExtractLogin() ?? string.Empty,
                placesOf.TryGetValue(r.Uid, out var places) ? places : (IReadOnlyList<string>)Array.Empty<string>()))
            .ToList();
        return KeeperVaultTree.Build(rootName, folders, records);
    }

    /// <summary>Login and password of a record (memory only), with its UID and path for display.</summary>
    public BridgeEntry Read(string recordUid, string rootName)
    {
        var vault = _vault ?? throw new InvalidOperationException("Keeper vault not open.");
        if (!vault.TryGetKeeperRecord(recordUid, out var record))
        {
            throw new KeeperRecordNotFoundException(recordUid);
        }

        var tree = Tree(rootName);
        var entry = tree.Entries.FirstOrDefault(e => e.Uuid == recordUid);
        var path = entry is null ? record.Title ?? recordUid : tree.PathOf(entry);
        return new BridgeEntry(new PsmCredential(record.ExtractLogin() ?? string.Empty, record.ExtractPassword() ?? string.Empty), recordUid, path);
    }

    /// <summary>Closes the vault and the Keeper session (the device stays approved).</summary>
    public async Task LogoutAsync()
    {
        _vault?.Dispose();
        _vault = null;
        try
        {
            await Auth.Logout();
        }
        catch (Exception ex) when (ex is KeeperApiException or HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            // Session already gone on the server: nothing to close.
        }
    }

    /// <summary>Back to the first step (sign-in cancelled).</summary>
    public void Cancel() => Auth.Cancel();

    public void Dispose()
    {
        _vault?.Dispose();
        _vault = null;
        Auth.Cancel();
    }
}

/// <summary>A Keeper record of Identifiants is no longer in the vault (deleted or no longer shared).</summary>
public sealed class KeeperRecordNotFoundException : Exception
{
    public KeeperRecordNotFoundException(string uid)
        : base(uid)
    {
        Uid = uid;
    }

    public string Uid { get; }
}

/// <summary>
/// Keeper SDK configuration (device token and key, clone code) in one file, encrypted for the
/// Windows user (DPAPI, given by the app). An unreadable file counts as empty: the device is then
/// approved again.
/// </summary>
public sealed class ProtectedConfigurationLoader : IJsonConfigurationLoader
{
    private readonly string _path;
    private readonly Func<byte[], byte[]> _protect;
    private readonly Func<byte[], byte[]?> _unprotect;

    public ProtectedConfigurationLoader(string path, Func<byte[], byte[]> protect, Func<byte[], byte[]?> unprotect)
    {
        _path = path;
        _protect = protect;
        _unprotect = unprotect;
    }

    public byte[]? LoadJson()
    {
        try
        {
            return File.Exists(_path) ? _unprotect(File.ReadAllBytes(_path)) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void StoreJson(byte[] json)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(_path, _protect(json));
        }
        catch (IOException)
        {
            // Not saved: the device is approved again next time.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>"Oublier cet appareil": the device key is deleted; Keeper asks to approve it again.</summary>
    public void Delete()
    {
        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
