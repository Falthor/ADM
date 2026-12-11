using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Adm.Core.Localization;
using Adm.Core.Psm;

namespace Adm.Core.Pvwa;

/// <summary>A privileged account found in the PVWA (emergency accounts).</summary>
/// <summary>Result of the PVWA sign-in: session token and the PVWA cookies of the browser.</summary>
public sealed record PvwaSignIn(string Token, string Cookies, IReadOnlyDictionary<string, string> Headers);

public sealed record PvwaAccount(string Id, string UserName, string Address, string PlatformId, string SafeName, string Name);

/// <summary>Emergency accounts of a computer, and the emergency safes the user can see.</summary>
/// <summary>
/// HTML5 gateway answer of PSMConnect (PSMGWURL + PSMGWRequest): when the PVWA is set to open PSM
/// sessions in the browser, it gives this instead of an RDP file. The session is opened by posting
/// the request (form field PSMGWRequest) to the gateway URL, as the PVWA web page does.
/// </summary>
public sealed record PsmGateway(string Url, string Request);

/// <summary>Result of PSMConnect: an RDP file (Rdp) or an HTML5 gateway session (Gateway).</summary>
public sealed record PsmConnection(RdpSessionSettings? Rdp, PsmGateway? Gateway);

public sealed record EmergencySearch(IReadOnlyList<PvwaAccount> Accounts, IReadOnlyList<string> Safes);

/// <summary>Error of the PVWA REST API, with the message to show.</summary>
public sealed class PvwaException : Exception
{
    public PvwaException(string message, HttpStatusCode? status = null)
        : base(message)
    {
        Status = status;
    }

    public HttpStatusCode? Status { get; }

    /// <summary>The session token expired or was refused: log in again.</summary>
    public bool IsUnauthorized => Status == HttpStatusCode.Unauthorized;
}

/// <summary>
/// PVWA REST API (on-premises 12.x to 14.x, same paths on Privilege Cloud's PVWA): SAML logon,
/// account search, PSM connection and password retrieval. The token stays in memory only.
/// </summary>
public sealed class PvwaClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _base;

    /// <param name="cookies">PVWA cookies of the browser session the token comes from ("name=value; ..."), or null.</param>
    /// <param name="headers">Other headers of the web session (X-...), sent with every call.</param>
    public PvwaClient(string baseUrl, string token, HttpMessageHandler? handler = null, string? cookies = null, IReadOnlyDictionary<string, string>? headers = null)
    {
        _base = Normalize(RequireHttps(baseUrl));
        Token = token;
        _http = handler is null ? new HttpClient(new HttpClientHandler { UseCookies = false }) : new HttpClient(handler, disposeHandler: false);
        if (!string.IsNullOrWhiteSpace(cookies))
        {
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", cookies);
        }

        _http.Timeout = TimeSpan.FromSeconds(60);
        if (token.Length > 0)
        {
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", token);
        }

        foreach (var header in headers ?? new Dictionary<string, string>())
        {
            _http.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
        }

        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public string Token { get; }

    /// <summary>"https://pvwa/PasswordVault" whatever the user typed (trailing slash, /v10/logon...).</summary>
    public static string Normalize(string baseUrl)
    {
        var url = baseUrl.Trim().TrimEnd('/');
        var vault = url.IndexOf("/PasswordVault", StringComparison.OrdinalIgnoreCase);
        return vault >= 0 ? url[..(vault + "/PasswordVault".Length)] : url + "/PasswordVault";
    }

    /// <summary>True for an absolute https URL with a host ("https://pvwa.corp.example/PasswordVault").</summary>
    public static bool IsHttps(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0;

    /// <summary>
    /// The URL itself when it is https; else <see cref="PvwaException"/>: the token, the session cookies
    /// and the SAML answer never go to the PVWA or the identity provider in clear.
    /// </summary>
    public static string RequireHttps(string url) =>
        IsHttps(url) ? url : throw new PvwaException(Loc.F("Pvwa_NotHttps", string.IsNullOrWhiteSpace(url) ? "?" : url.Trim()));

    /// <summary>
    /// True when <paramref name="candidate"/> is https on the same host and port as <paramref name="reference"/>
    /// (the HTML5 gateway): only those pages may use the clipboard or be opened in the session tab.
    /// </summary>
    public static bool IsSameHttpsOrigin(string reference, string? candidate) =>
        Uri.TryCreate(reference, UriKind.Absolute, out var expected) && expected.Scheme == Uri.UriSchemeHttps
        && Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, expected.Host, StringComparison.OrdinalIgnoreCase) && uri.Port == expected.Port;

    /// <summary>Page that starts the SAML logon in a browser (redirects to the identity provider, PingID here).</summary>
    public static string SamlStartUrl(string baseUrl) => Normalize(baseUrl) + "/v10/logon/saml";

    /// <summary>Exchanges the SAMLResponse posted by the identity provider for an API session token.</summary>
    /// <param name="cookies">
    /// Cookies of the PVWA from the browser that started the sign-in ("name=value; ..."). A SAML
    /// answer to a request started by the PVWA (SP-initiated) refers to that request: the PVWA
    /// checks it against its own session cookies, and refuses it ("Authentication failure") without them.
    /// </param>
    public static async Task<string> LogonWithSamlAsync(string baseUrl, string samlResponse, HttpMessageHandler? handler = null, CancellationToken cancel = default, string? cookies = null)
    {
        using var http = handler is null ? new HttpClient(new HttpClientHandler { UseCookies = false }) : new HttpClient(handler, disposeHandler: false);
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["concurrentSession"] = "true",
            ["apiUse"] = "true",
            ["SAMLResponse"] = samlResponse,
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, Normalize(RequireHttps(baseUrl)) + "/API/auth/SAML/Logon") { Content = form };
        if (!string.IsNullOrWhiteSpace(cookies))
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookies);
        }

        using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        Check(response, body);
        var token = JsonString(body).Trim();
        if (token.Length == 0)
        {
            throw new PvwaException(Loc.T("Pvwa_NoToken"));
        }

        return token;
    }

    /// <summary>True when the session works: the accounts list answers.</summary>
    public async Task<bool> IsSignedInAsync(CancellationToken cancel = default) => await CheckSessionAsync(cancel) is >= 200 and < 300;

    /// <summary>HTTP status of the accounts list with this session (diagnostic of the sign-in).</summary>
    public async Task<int> CheckSessionAsync(CancellationToken cancel = default)
    {
        using var response = await _http.GetAsync($"{_base}/API/Accounts?limit=1", cancel).ConfigureAwait(false);
        return (int)response.StatusCode;
    }

    /// <summary>Accounts whose name, user or address match, optionally in one safe only.</summary>
    public async Task<IReadOnlyList<PvwaAccount>> SearchAccountsAsync(string search, string? safeName = null, CancellationToken cancel = default)
    {
        var url = $"{_base}/API/Accounts?limit=100&search={Uri.EscapeDataString(search.Trim())}";
        if (!string.IsNullOrEmpty(safeName))
        {
            url += "&filter=" + Uri.EscapeDataString($"safeName eq {safeName}");
        }

        using var response = await _http.GetAsync(url, cancel).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        Check(response, body);
        using var json = JsonDocument.Parse(body);
        var list = new List<PvwaAccount>();
        if (Array(json.RootElement, "value") is { } value)
        {
            foreach (var a in value.EnumerateArray())
            {
                list.Add(new PvwaAccount(Str(a, "id"), Str(a, "userName"), Str(a, "address"), Str(a, "platformId"), Str(a, "safeName"), Str(a, "name")));
            }
        }

        return list;
    }

    /// <summary>
    /// "PVWA (SSO)" method: accounts whose user name starts with <paramref name="account"/> (full
    /// name or beginning, e.g. "zzagop0"), in <paramref name="domain"/> (address = the domain, or
    /// any domain when empty), optionally only in safes whose name contains one of <paramref name="safeFilter"/>.
    /// The lock of each account is read when the PVWA gives it (else Unknown).
    /// </summary>
    /// <param name="lockDetails">Ask each account's lock when the list does not give it (false: the caller asks them later with <see cref="AccountLockAsync"/>).</param>
    /// <param name="excludeSafes">Safes left out: those whose name ends with one of these (emergency safes).</param>
    public async Task<IReadOnlyList<PvwaSupportAccount>> SearchSupportAccountsAsync(string account, string domain, IReadOnlyList<string> safeFilter, CancellationToken cancel = default,
        bool lockDetails = true, IReadOnlyList<string>? excludeSafes = null)
    {
        const int Page = 100;
        // "ZZAGOP0 pp": account name starting with ZZAGOP0, address containing "pp" (like the PVWA web search).
        var query = PvwaSupport.ParseQuery(account);
        var name = query.Name;
        var search = string.Join(' ', new[] { name }.Concat(query.AddressWords));
        var searchType = query.AddressWords.Count > 0 ? "contains" : "startswith";
        var found = new List<(PvwaAccount Account, PvwaLock Lock)>();
        for (var offset = 0; offset < 2000; offset += Page)
        {
            var url = $"{_base}/API/Accounts?limit={Page}&offset={offset}&search={Uri.EscapeDataString(search)}&searchType={searchType}";
            using var response = await _http.GetAsync(url, cancel).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            Check(response, body);
            using var json = JsonDocument.Parse(body);
            var count = 0;
            if (Array(json.RootElement, "value") is { } value)
            {
                foreach (var a in value.EnumerateArray())
                {
                    count++;
                    var item = new PvwaAccount(Str(a, "id"), Str(a, "userName"), Str(a, "address"), Str(a, "platformId"), Str(a, "safeName"), Str(a, "name"));
                    if (query.Matches(item)
                        && (domain.Length == 0 || PvwaSupport.IsInDomain(item.Address, domain))
                        && (safeFilter.Count == 0 || safeFilter.Any(f => item.SafeName.Contains(f, StringComparison.OrdinalIgnoreCase)))
                        && (excludeSafes is null || !excludeSafes.Any(x => item.SafeName.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
                        && !found.Any(f => f.Account.Id == item.Id))
                    {
                        found.Add((item, PvwaSupport.LockOf(a)));
                    }
                }
            }

            if (count < Page)
            {
                break;
            }
        }

        // The accounts list rarely says who locked an account: ask the details the PVWA web page
        // uses (best effort, ignored when this PVWA does not have them), a few at a time.
        var ordered = found.OrderBy(f => f.Account.UserName, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Account.Address, StringComparer.OrdinalIgnoreCase).ToList();
        var locks = ordered.Select(f => f.Lock).ToArray();
        if (lockDetails)
        {
            using var gate = new SemaphoreSlim(LockParallelism);
            await Task.WhenAll(ordered.Select(async (f, i) =>
            {
                if (f.Lock.Known)
                {
                    return;
                }

                await gate.WaitAsync(cancel).ConfigureAwait(false);
                try
                {
                    locks[i] = await AccountLockAsync(f.Account.Id, cancel).ConfigureAwait(false);
                }
                finally
                {
                    gate.Release();
                }
            })).ConfigureAwait(false);
        }

        return ordered.Select((f, i) => new PvwaSupportAccount(f.Account, locks[i])).ToList();
    }

    /// <summary>Lock details asked at the same time (the PVWA web page does about as many).</summary>
    public const int LockParallelism = 6;

    /// <summary>Lock of one account from its details (PVWA web endpoints), or Unknown.</summary>
    public async Task<PvwaLock> AccountLockAsync(string accountId, CancellationToken cancel = default)
    {
        foreach (var path in new[] { $"/API/ExtendedAccounts/{Uri.EscapeDataString(accountId)}/overview", $"/API/ExtendedAccounts/{Uri.EscapeDataString(accountId)}" })
        {
            try
            {
                using var response = await _http.GetAsync(_base + path, cancel).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
                using var json = JsonDocument.Parse(body);
                var lockInfo = PvwaSupport.LockOf(json.RootElement);
                if (lockInfo.Known)
                {
                    return lockInfo;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
            {
                // Details not available on this PVWA: the lock stays unknown.
            }
        }

        return PvwaLock.Unknown;
    }

    /// <summary>Names of the safes the user can see whose name contains <paramref name="search"/> (all pages).</summary>
    public async Task<IReadOnlyList<string>> ListSafesAsync(string search, CancellationToken cancel = default)
    {
        const int Page = 100;
        var names = new List<string>();
        for (var offset = 0; offset < 10_000; offset += Page)
        {
            var url = $"{_base}/API/Safes?limit={Page}&offset={offset}&search={Uri.EscapeDataString(search)}";
            using var response = await _http.GetAsync(url, cancel).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            Check(response, body);
            using var json = JsonDocument.Parse(body);
            var items = Array(json.RootElement, "value") ?? Array(json.RootElement, "Safes");
            if (items is not { } array)
            {
                break;
            }

            var count = 0;
            foreach (var safe in array.EnumerateArray())
            {
                count++;
                if (Str(safe, "safeName") is { Length: > 0 } name)
                {
                    names.Add(name);
                }
            }

            if (count < Page)
            {
                break;
            }
        }

        return names;
    }

    /// <summary>
    /// Emergency search: only the safes whose name ends with one of <paramref name="safeSuffixes"/>
    /// (e.g. "..._WIN_SRVADM_EMG"), and only the accounts of the computer typed (address equal to the
    /// short name or the FQDN). Support accounts in other safes never show.
    /// </summary>
    public async Task<EmergencySearch> SearchEmergencyAsync(string computer, IReadOnlyList<string> safeSuffixes, CancellationToken cancel = default)
    {
        var safes = new List<string>();
        foreach (var suffix in safeSuffixes)
        {
            foreach (var safe in await ListSafesAsync(suffix, cancel).ConfigureAwait(false))
            {
                if (safe.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && !safes.Contains(safe, StringComparer.OrdinalIgnoreCase))
                {
                    safes.Add(safe);
                }
            }
        }

        var accounts = new List<PvwaAccount>();
        foreach (var safe in safes)
        {
            foreach (var account in await SearchAccountsAsync(computer, safe, cancel).ConfigureAwait(false))
            {
                // The PVWA filter is applied again here: a PVWA that ignores it must not show other safes.
                if (string.Equals(account.SafeName, safe, StringComparison.OrdinalIgnoreCase)
                    && IsSameComputer(account.Address, computer)
                    && !accounts.Any(a => a.Id == account.Id))
                {
                    accounts.Add(account);
                }
            }
        }

        return new EmergencySearch(accounts, safes);
    }

    /// <summary>"srv01" matches "srv01" and "srv01.corp.local"; "srv01.corp.local" matches both too.</summary>
    public static bool IsSameComputer(string address, string typed)
    {
        static string Short(string name) => name.Split('.')[0];
        var a = address.Trim();
        var t = typed.Trim();
        if (a.Length == 0 || t.Length == 0)
        {
            return false;
        }

        if (string.Equals(a, t, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // One of the two is a short name: compare the short names.
        return (!a.Contains('.') || !t.Contains('.')) && string.Equals(Short(a), Short(t), StringComparison.OrdinalIgnoreCase)
            && !System.Net.IPAddress.TryParse(a, out _) && !System.Net.IPAddress.TryParse(t, out _);
    }

    /// <summary>
    /// Asks the PSM connection of an account. Accept application/octet-stream asks an RDP file; a PVWA
    /// set to HTML5 only still answers with a gateway request (PSMGWURL + PSMGWRequest), returned as is.
    /// </summary>
    /// <param name="remoteMachine">
    /// Target machine for an account that is not tied to one (domain support account): sent as the
    /// PSMRemoteMachine connection parameter, like the machine typed on the PVWA web page. Null: none.
    /// </param>
    public async Task<PsmConnection> PsmConnectAsync(string accountId, string reason, string component, CancellationToken cancel = default, string? remoteMachine = null)
    {
        var body0 = new Dictionary<string, object> { ["ConnectionComponent"] = component };
        if (!string.IsNullOrWhiteSpace(reason))
        {
            body0["reason"] = reason;
        }

        if (!string.IsNullOrWhiteSpace(remoteMachine))
        {
            body0["ConnectionParams"] = new Dictionary<string, object>
            {
                ["PSMRemoteMachine"] = new Dictionary<string, string> { ["value"] = remoteMachine.Trim() },
            };
        }

        var payload = JsonSerializer.Serialize(body0);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_base}/API/Accounts/{Uri.EscapeDataString(accountId)}/PSMConnect")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
        using var response = await _http.SendAsync(request, cancel).ConfigureAwait(false);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
        var body = DecodeText(bytes);
        Check(response, body);
        if (GatewayOf(body) is { } gateway)
        {
            return new PsmConnection(null, gateway);
        }

        try
        {
            return new PsmConnection(ParseRdpFile(RdpTextOf(body)), null);
        }
        catch (PvwaException)
        {
            // Say what came back (type and JSON property names only, never values).
            throw new PvwaException(Loc.F("Pvwa_NotRdpDetail", response.Content.Headers.ContentType?.MediaType ?? "-", bytes.Length, JsonKeys(body)));
        }
    }

    /// <summary>
    /// "MFA caching" SSH key of the signed-in user (PVWA 12.6+): the key the Linux teams download from
    /// the PVWA web page for PuTTY, here kept in memory. No key password: it never touches the disk.
    /// </summary>
    public async Task<Adm.Core.Ssh.MfaSshKey> GenerateMfaSshKeyAsync(CancellationToken cancel = default)
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, object> { ["formats"] = Adm.Core.Ssh.MfaSshKey.Formats });
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_base}/API/Users/Secret/SSHKeys/Cache/")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        using var response = await _http.SendAsync(request, cancel).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        Adm.Core.Logging.AdmLog.Write(
            response.IsSuccessStatusCode ? Adm.Core.Logging.AdmLogLevel.Debug : Adm.Core.Logging.AdmLogLevel.Warn,
            Adm.Core.Logging.LogCategory.Pvwa,
            $"Demande de clé MFA {payload} : HTTP {(int)response.StatusCode}, réponse {Adm.Core.Ssh.MfaSshKey.Redacted(body)}");
        Check(response, body);
        return Adm.Core.Ssh.MfaSshKey.Parse(body);
    }

    /// <summary>CyberArk user name of the session (the "login" of the PSMP string); empty when the PVWA does not say.</summary>
    public async Task<string> CurrentUserNameAsync(CancellationToken cancel = default)
    {
        foreach (var path in new[] { "/WebServices/PIMServices.svc/User", "/API/Users/Self" })
        {
            try
            {
                using var response = await _http.GetAsync(_base + path, cancel).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
                using var json = JsonDocument.Parse(body);
                if (json.RootElement.ValueKind == JsonValueKind.Object && Str(json.RootElement, "UserName") is { Length: > 0 } name)
                {
                    return name;
                }
            }
            catch (JsonException)
            {
                // Not this one.
            }
        }

        return string.Empty;
    }

    /// <summary>HTML5 gateway request of a PSMConnect answer, or null when it is not one.</summary>
    public static PsmGateway? GatewayOf(string body)
    {
        var text = body.Trim();
        if (!text.StartsWith('{'))
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(text);
            string? url = null, request = null;
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                if (string.Equals(property.Name, "PSMGWURL", StringComparison.OrdinalIgnoreCase))
                {
                    url = property.Value.GetString();
                }
                else if (string.Equals(property.Name, "PSMGWRequest", StringComparison.OrdinalIgnoreCase))
                {
                    request = property.Value.GetString();
                }
            }

            return url is { Length: > 0 } && request is { Length: > 0 }
                && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                ? new PsmGateway(url, request)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Text of an RDP file: UTF-16 (mstsc's usual encoding, with or without BOM) or UTF-8.</summary>
    public static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 4 && bytes[1] == 0 && bytes[3] == 0)
        {
            return Encoding.Unicode.GetString(bytes);
        }

        return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
    }

    private static string JsonKeys(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == JsonValueKind.Object
                ? string.Join(", ", json.RootElement.EnumerateObject().Select(p => p.Name))
                : json.RootElement.ValueKind.ToString();
        }
        catch (JsonException)
        {
            return "-";
        }
    }

    /// <summary>Password of the account (shown to the user, never stored).</summary>
    public async Task<string> RetrievePasswordAsync(string accountId, string reason, CancellationToken cancel = default)
    {
        var payload = JsonSerializer.Serialize(new Dictionary<string, string> { ["reason"] = reason, ["ActionType"] = "show" });
        using var response = await _http.PostAsync(
            $"{_base}/API/Accounts/{Uri.EscapeDataString(accountId)}/Password/Retrieve",
            new StringContent(payload, Encoding.UTF8, "application/json"),
            cancel).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        Check(response, body);
        return JsonString(body);
    }

    /// <summary>Ends the PVWA session (best effort).</summary>
    public async Task LogoffAsync()
    {
        try
        {
            using var response = await _http.PostAsync($"{_base}/API/Auth/Logoff", new StringContent(string.Empty)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Already expired or unreachable: nothing to end.
        }
    }

    public void Dispose() => _http.Dispose();

    /// <summary>
    /// RDP file returned by PSMConnect: plain text, a JSON string, or base64 depending on the version.
    /// </summary>
    public static string RdpTextOf(string body)
    {
        var text = body.Trim();
        if (text.StartsWith('"'))
        {
            text = JsonString(text);
        }
        else if (text.StartsWith('{'))
        {
            text = RdpInJson(text);
        }

        if (!text.Contains(":s:", StringComparison.OrdinalIgnoreCase) && !text.Contains(":i:", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                text = DecodeText(Convert.FromBase64String(text));
            }
            catch (FormatException)
            {
                throw new PvwaException(Loc.T("Pvwa_NotRdp"));
            }
        }

        return text.TrimStart('﻿');
    }

    /// <summary>Some versions wrap the file in JSON ({"Data": "...", "Mime": ...}): take the string that holds it.</summary>
    private static string RdpInJson(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text);
            foreach (var property in json.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String || property.Value.GetString() is not { Length: > 0 } value)
                {
                    continue;
                }

                if (value.Contains("full address", StringComparison.OrdinalIgnoreCase))
                {
                    return value;
                }

                try
                {
                    var decoded = DecodeText(Convert.FromBase64String(value));
                    if (decoded.Contains("full address", StringComparison.OrdinalIgnoreCase))
                    {
                        return decoded;
                    }
                }
                catch (FormatException)
                {
                    // Not base64.
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON after all.
        }

        throw new PvwaException(Loc.T("Pvwa_NotRdp"));
    }

    /// <summary>Reads "key:type:value" lines of an RDP file into the settings of the embedded client.</summary>
    public static RdpSessionSettings ParseRdpFile(string rdp)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in rdp.Split('\n'))
        {
            var line = raw.Trim('\r', ' ', '\0');
            var first = line.IndexOf(':');
            var second = first < 0 ? -1 : line.IndexOf(':', first + 1);
            if (second > first + 1)
            {
                values[line[..first].Trim()] = line[(second + 1)..];
            }
        }

        if (!values.TryGetValue("full address", out var address) || address.Length == 0)
        {
            throw new PvwaException(Loc.T("Pvwa_NotRdp"));
        }

        var port = 3389;
        if (values.TryGetValue("server port", out var p) && int.TryParse(p, out var parsedPort))
        {
            port = parsedPort;
        }

        var host = address;
        var colon = address.LastIndexOf(':');
        if (colon > 0 && !address.EndsWith(']') && int.TryParse(address[(colon + 1)..], out var inline))
        {
            host = address[..colon];
            port = inline;
        }

        return new RdpSessionSettings
        {
            Server = host,
            Port = port,
            UserName = values.GetValueOrDefault("username") ?? string.Empty,
            Password = string.Empty,
            StartProgram = values.GetValueOrDefault("alternate shell") ?? string.Empty,
            UseNla = values.GetValueOrDefault("enablecredsspsupport") == "1",
        };
    }

    private static void Check(HttpResponseMessage response, string body)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var message = body;
        try
        {
            using var json = JsonDocument.Parse(body);
            message = Str(json.RootElement, "ErrorMessage") is { Length: > 0 } m ? m : Str(json.RootElement, "Details") is { Length: > 0 } d ? d : body;
        }
        catch (JsonException)
        {
            // Not JSON: keep the text.
        }

        message = message.Length > 300 ? message[..300] : message;
        throw response.StatusCode == HttpStatusCode.Unauthorized
            ? new PvwaException(Loc.T("Pvwa_SessionExpired"), response.StatusCode)
            : new PvwaException(Loc.F("Pvwa_Error", (int)response.StatusCode, message.Trim()), response.StatusCode);
    }

    private static string JsonString(string body)
    {
        var text = body.Trim();
        if (!text.StartsWith('"'))
        {
            return text;
        }

        try
        {
            return JsonSerializer.Deserialize<string>(text) ?? string.Empty;
        }
        catch (JsonException)
        {
            return text.Trim('"');
        }
    }

    private static JsonElement? Array(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.Array)
            {
                return property.Value;
            }
        }

        return null;
    }

    private static string Str(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.NameEquals(name) || string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() ?? string.Empty : property.Value.ToString();
            }
        }

        return string.Empty;
    }
}
