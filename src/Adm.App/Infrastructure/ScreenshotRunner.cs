using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Adm.App.ViewModels;
using Adm.Core.Models;

namespace Adm.App.Infrastructure;

/// <summary>
/// README screenshots, taken by the CI on demo data: ADM.exe --screenshots &lt;folder&gt; --demo &lt;adm-demo.json&gt;.
/// Imports the demo file (the import preview is the first picture), then captures the main window,
/// the themes and a few dialogs, and closes ADM. Never used by a normal start.
/// </summary>
internal static class ScreenshotRunner
{
    public static string? OutputFolder { get; private set; }

    public static string? DemoFile { get; private set; }

    public static bool IsEnabled => OutputFolder is not null && DemoFile is not null;

    public static void Parse(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--screenshots", StringComparison.OrdinalIgnoreCase))
            {
                OutputFolder = Path.GetFullPath(args[i + 1]);
            }
            else if (string.Equals(args[i], "--demo", StringComparison.OrdinalIgnoreCase))
            {
                DemoFile = Path.GetFullPath(args[i + 1]);
            }
        }
    }

    public static async void Start(Window window, MainViewModel main)
    {
        try
        {
            Directory.CreateDirectory(OutputFolder!);
            await RunAsync(window, main);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(OutputFolder!, "error.txt"), ex.ToString());
        }
        finally
        {
            Application.Current.Shutdown(0);
        }
    }

    private static async Task RunAsync(Window window, MainViewModel main)
    {
        window.WindowState = WindowState.Normal;
        window.Left = 0;
        window.Top = 0;
        Resize(window, 1920, 1080);
        await Settle();

        // 1. Import of the demo file: preview, then imported for the other pictures.
        main.ImportCommand.Execute(null);
        await Settle();
        var import = main.Tabs.OfType<ImportTabViewModel>().First();
        import.PreviewFile(DemoFile!);
        await Settle();
        Capture(window, "import.png");
        import.ImportCommand.Execute(null);
        await Settle();

        // 2. Main window: tree open, Home with favourites and last connections.
        main.PrepareScreenshots();
        await Settle();
        Capture(window, "main.png");

        // 3. Themes.
        foreach (var theme in new[] { Themes.Light, Themes.Gray, Themes.Blue, Themes.Dark })
        {
            ThemeManager.Apply(theme, null);
            main.OnThemeChanged();
            await Settle();
            Capture(window, $"theme-{theme}.png");
        }

        // 4. Dialogs, closed without saving.
        await CaptureDialog(() => main.AddEntryCommand.Execute(null), "add-entry.png");
        main.SelectByName("PAR-SQL01");
        await Settle();
        await CaptureDialog(() => main.EditCommand.Execute(null), "entry.png");
        main.SelectByName("Billing");
        await Settle();
        await CaptureDialog(() => main.EditCommand.Execute(null), "folder.png", dialog => SelectTab(dialog, "FieldsTab"));
        await CaptureDialog(() => main.SettingsCommand.Execute("Psm"), "settings.png");

        // 5. Journal of this run.
        main.JournalCommand.Execute(null);
        await Settle(2000);
        Capture(window, "journal.png");
    }

    private static async Task Settle(int milliseconds = 1200)
    {
        await Task.Delay(milliseconds);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void SelectTab(Window dialog, string name)
    {
        if (dialog.FindName(name) is TabItem tab)
        {
            tab.IsSelected = true;
        }
    }

    /// <summary>Opens a modal dialog with <paramref name="open"/>, captures it once drawn, then closes it (no change saved).</summary>
    private static async Task CaptureDialog(Action open, string file, Action<Window>? prepare = null)
    {
        var before = Application.Current.Windows.Cast<Window>().ToHashSet();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        var prepared = false;
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.Cast<Window>().FirstOrDefault(w => !before.Contains(w) && w.IsVisible);
            if (dialog is null)
            {
                return;
            }

            if (!prepared)
            {
                // The CI screen is small (1024 × 768): the dialog gets its designed size back.
                prepared = true;
                Resize(dialog, double.IsNaN(dialog.Width) ? dialog.ActualWidth : dialog.Width, double.IsNaN(dialog.Height) ? dialog.ActualHeight : dialog.Height);
                prepare?.Invoke(dialog);
                return;
            }

            timer.Stop();
            Capture(dialog, file);
            dialog.Close();
        };
        timer.Start();
        open();
        timer.Stop();
        await Settle(500);
    }

    /// <summary>
    /// Gives <paramref name="window"/> this size even when the screen is smaller (CI runners: 1024 × 768):
    /// Windows caps a window at the screen size unless WM_GETMINMAXINFO allows more.
    /// </summary>
    private static void Resize(Window window, double width, double height)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero && Hooked.Add(handle))
        {
            HwndSource.FromHwnd(handle)?.AddHook(AllowLargeWindow);
        }

        window.Width = width + 1;
        window.Height = height + 1;
        window.Width = width;
        window.Height = height;
    }

    private static readonly HashSet<IntPtr> Hooked = new();

    private static IntPtr AllowLargeWindow(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmGetMinMaxInfo = 0x0024;
        if (msg == WmGetMinMaxInfo)
        {
            var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            info.MaxSize = new NativePoint { X = 4000, Y = 4000 };
            info.MaxTrackSize = new NativePoint { X = 4000, Y = 4000 };
            Marshal.StructureToPtr(info, lParam, true);
            handled = true;
        }

        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    private static void Capture(Window window, string file)
    {
        window.UpdateLayout();
        var width = (int)Math.Ceiling(window.ActualWidth);
        var height = (int)Math.Ceiling(window.ActualHeight);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        // Background first: parts of a window without their own background stay transparent otherwise.
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(window.Background ?? (Brush)Application.Current.Resources["WindowBg"], null, new Rect(0, 0, width, height));
        }

        bitmap.Render(visual);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(OutputFolder!, file));
        encoder.Save(stream);
    }
}
