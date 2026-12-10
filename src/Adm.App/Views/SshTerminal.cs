using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Adm.App.ViewModels;
using Adm.Core.Localization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Adm.App.Views;

/// <summary>
/// Terminal of an SSH tab: xterm.js (embedded in ADM.exe) in the built-in browser. Keys go to the
/// SSH session, its output is written in the terminal. Selecting text copies it, right-click pastes
/// (like PuTTY), Ctrl+Shift+C / Ctrl+Shift+V too. Kept alive while the tab is open.
/// </summary>
public sealed class SshTerminal : Grid
{
    private readonly WebView2 _browser = new();
    private SshTabViewModel? _tab;
    private bool _started;
    private bool _ready;
    private readonly List<string> _pending = new();

    public SshTerminal()
    {
        Children.Add(_browser);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Post(new { t = "focus" });
            }
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started || DataContext is not SshTabViewModel tab)
        {
            return;
        }

        _started = true;
        _tab = tab;
        tab.Output += bytes => Dispatcher.BeginInvoke(() => Post(new { t = "out", d = Convert.ToBase64String(bytes) }));
        tab.Notice += text => Dispatcher.BeginInvoke(() => Post(new { t = "text", d = $"\r\n\u001b[33m{text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal)}\u001b[0m\r\n" }));
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, folder);
            await _browser.EnsureCoreWebView2Async(environment);
            var core = _browser.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.WebMessageReceived += OnMessage;
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.NavigateToString(Page());
        }
        catch (WebView2RuntimeNotFoundException)
        {
            tab.IsError = true;
            tab.Status = Loc.T("Pvwa_NoWebView2");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            tab.IsError = true;
            tab.Status = ex.Message;
        }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_tab is not { } tab)
        {
            return;
        }

        try
        {
            using var json = JsonDocument.Parse(e.WebMessageAsJson);
            var root = json.RootElement;
            switch (root.GetProperty("t").GetString())
            {
                case "ready":
                    _ready = true;
                    _pending.ForEach(m => _browser.CoreWebView2?.PostWebMessageAsJson(m));
                    _pending.Clear();
                    _ = tab.StartAsync(Size(root, "c", 120), Size(root, "r", 32));
                    break;
                case "in":
                    tab.Send(root.GetProperty("d").GetString() ?? string.Empty);
                    break;
                case "size":
                    tab.Resize(Size(root, "c", 120), Size(root, "r", 32));
                    break;
                case "copy":
                    if (root.GetProperty("d").GetString() is { Length: > 0 } selected)
                    {
                        Clipboard.SetText(selected);
                    }

                    break;
                case "paste":
                    if (Clipboard.ContainsText())
                    {
                        tab.Send(Clipboard.GetText().Replace("\r\n", "\r", StringComparison.Ordinal).Replace('\n', '\r'));
                    }

                    break;
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Malformed message, or clipboard busy: ignored.
        }
    }

    private static uint Size(JsonElement root, string name, uint fallback) =>
        root.TryGetProperty(name, out var value) && value.TryGetUInt32(out var n) && n > 0 ? n : fallback;

    private void Post(object message)
    {
        var json = JsonSerializer.Serialize(message);
        if (!_ready || _browser.CoreWebView2 is null)
        {
            _pending.Add(json);
            return;
        }

        try
        {
            _browser.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
        {
            // Browser gone with the tab.
        }
    }

    /// <summary>The tab was closed: ends the session, frees the browser outside its own events.</summary>
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_tab is not { IsClosed: true })
        {
            return;
        }

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                _browser.Dispose();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
            {
                // Already gone.
            }
        };
        timer.Start();
    }

    private static string Resource(string name)
    {
        using var stream = typeof(SshTerminal).Assembly.GetManifestResourceStream("Terminal." + name)
            ?? throw new InvalidOperationException("Terminal." + name);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string? _page;

    /// <summary>The terminal page: xterm.js and its fit add-on inline, dark like a console.</summary>
    private static string Page() => _page ??= $$"""
        <!doctype html><html><head><meta charset="utf-8"><style>{{Resource("xterm.css")}}
        html,body{margin:0;height:100%;background:#0C0C0C;overflow:hidden}
        #t{position:absolute;left:8px;right:0;top:6px;bottom:4px}
        </style></head><body><div id="t"></div>
        <script>{{Resource("xterm.js")}}</script>
        <script>{{Resource("addon-fit.js")}}</script>
        <script>
        const post = m => window.chrome.webview.postMessage(m);
        const term = new Terminal({
          fontFamily: "'Cascadia Mono', Consolas, 'Courier New', monospace", fontSize: 14, cursorBlink: true,
          scrollback: 10000, allowProposedApi: false,
          theme: { background: '#0C0C0C', foreground: '#CCCCCC', cursor: '#FFFFFF', selectionBackground: '#264F78' }
        });
        const fit = new FitAddon.FitAddon();
        term.loadAddon(fit);
        term.open(document.getElementById('t'));
        try { fit.fit(); } catch (e) {}
        term.onData(d => post({ t: 'in', d }));
        term.onResize(s => post({ t: 'size', c: s.cols, r: s.rows }));
        term.onSelectionChange(() => { const s = term.getSelection(); if (s) post({ t: 'copy', d: s }); });
        term.attachCustomKeyEventHandler(e => {
          if (e.type !== 'keydown' || !e.ctrlKey || !e.shiftKey) return true;
          if (e.code === 'KeyC') { const s = term.getSelection(); if (s) post({ t: 'copy', d: s }); return false; }
          if (e.code === 'KeyV') { post({ t: 'paste' }); return false; }
          return true;
        });
        document.addEventListener('contextmenu', e => { e.preventDefault(); post({ t: 'paste' }); term.focus(); });
        new ResizeObserver(() => { try { fit.fit(); } catch (e) {} }).observe(document.getElementById('t'));
        const bytes = b64 => { const s = atob(b64); const a = new Uint8Array(s.length); for (let i = 0; i < s.length; i++) a[i] = s.charCodeAt(i); return a; };
        window.chrome.webview.addEventListener('message', e => {
          const m = e.data;
          if (m.t === 'out') term.write(bytes(m.d));
          else if (m.t === 'text') term.write(m.d);
          else if (m.t === 'focus') term.focus();
        });
        post({ t: 'ready', c: term.cols, r: term.rows });
        term.focus();
        </script></body></html>
        """;
}
