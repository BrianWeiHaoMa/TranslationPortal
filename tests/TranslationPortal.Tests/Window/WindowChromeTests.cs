using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using TranslationPortal.Audio;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Tests.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Native window chrome for <see cref="MainWindow"/>: DWM dark title-bar attribute, theme-matched form and WebView2
/// background colours from before first show through live theme switches, Windows colour-mode flips, and WebView2
/// control replacement, plus the embedded multi-size application icon (F1, F3, F4, G32, R9, S8, S12).
/// </summary>
public sealed partial class WindowChromeTests
{
    private static readonly string ProductRoot = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
    private static readonly string IconPath = Path.Combine(ProductRoot, "Window", "TranslationPortal.ico");

    [Fact]
    public void Chrome_background_colours_match_page_stylesheet_bg_tokens()
    {
        var css = File.ReadAllText(Path.Combine(ProductRoot, "Window", "Page", "page.css"));
        var blocks = ThemeBlock().Matches(css);
        Assert.Equal(2, blocks.Count);
        var darkBg = BgToken().Match(blocks[0].Value).Groups[1].Value;
        var lightBg = BgToken().Match(blocks[1].Value).Groups[1].Value;

        Assert.Equal(ColorTranslator.FromHtml(darkBg), WindowChrome.DarkBackground);
        Assert.Equal(ColorTranslator.FromHtml(lightBg), WindowChrome.LightBackground);
        Assert.Equal(Color.FromArgb(0x0F, 0x13, 0x18), WindowChrome.BackgroundColor(dark: true));
        Assert.Equal(Color.FromArgb(0xF3, 0xF5, 0xF8), WindowChrome.BackgroundColor(dark: false));
    }

    [Theory]
    [InlineData(ThemeChoice.Dark, false, true)]
    [InlineData(ThemeChoice.Light, true, false)]
    [InlineData(ThemeChoice.MatchWindows, true, true)]
    [InlineData(ThemeChoice.MatchWindows, false, false)]
    public void Main_window_applies_resolved_theme_to_title_bar_and_backgrounds_before_first_show(
        ThemeChoice savedChoice, bool windowsDark, bool expectedDark)
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.ChooseTheme(savedChoice).IsSaved);

        var expectedColor = WindowChrome.BackgroundColor(expectedDark);
        Color backColor = default;
        Color webViewBackColor = default;
        Color webViewDefaultBg = default;
        List<(nint Hwnd, bool Dark)> titleBarCalls = [];

        RunOnSta(() =>
        {
            var clock = new StandInClock();
            var edge = new StandInAudioEdge(clock);
            var keyboard = new StandInKeyboardEdge();
            var colourMode = new StandInColourMode();
            colourMode.StartIn(windowsDark);
            var host = new WindowHost(action => action(), colourMode, new StandInFileNaming());
            using var window = new MainWindow(host, HeadlessPage.PageFolder, Path.Combine(folder.Path, "WebView2"), (hwnd, dark) => titleBarCalls.Add((hwnd, dark)));
            var handle = window.Handle;
            var parts = RunningParts.Start(
                clock,
                settings,
                (_, listener) => AudioRouter.Start(edge, listener),
                (c, s, r) => HotkeysPart.Start(keyboard, c, s, r),
                [],
                host);
            try
            {
                var webView = Assert.Single(window.Controls.OfType<WebView2>());
                backColor = window.BackColor;
                webViewBackColor = webView.BackColor;
                webViewDefaultBg = webView.DefaultBackgroundColor;
                Assert.NotEmpty(titleBarCalls);
                Assert.Equal(handle, titleBarCalls[^1].Hwnd);
                Assert.Equal(expectedDark, titleBarCalls[^1].Dark);
            }
            finally
            {
                parts.Shutdown();
            }
        });

        Assert.Equal(expectedColor, backColor);
        Assert.Equal(expectedColor, webViewBackColor);
        Assert.Equal(expectedColor, webViewDefaultBg);
    }

    [Fact]
    public void Live_theme_switches_and_windows_colour_mode_flips_update_title_bar_and_backgrounds()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        List<bool> titleBarDarkHistory = [];

        RunOnSta(() =>
        {
            var clock = new StandInClock();
            var edge = new StandInAudioEdge(clock);
            var keyboard = new StandInKeyboardEdge();
            var colourMode = new StandInColourMode();
            colourMode.StartIn(false);
            var host = new WindowHost(action => action(), colourMode, new StandInFileNaming());
            using var window = new MainWindow(host, HeadlessPage.PageFolder, Path.Combine(folder.Path, "WebView2"), (_, dark) => titleBarDarkHistory.Add(dark));
            _ = window.Handle;
            var parts = RunningParts.Start(
                clock,
                settings,
                (_, listener) => AudioRouter.Start(edge, listener),
                (c, s, r) => HotkeysPart.Start(keyboard, c, s, r),
                [],
                host);
            try
            {
                var webView = Assert.Single(window.Controls.OfType<WebView2>());
                Assert.Equal(WindowChrome.LightBackground, window.BackColor);
                Assert.Equal(WindowChrome.LightBackground, webView.DefaultBackgroundColor);
                Assert.False(titleBarDarkHistory[^1]);

                // Match Windows: Windows flips to Dark.
                colourMode.Report(true);
                Assert.Equal(WindowChrome.DarkBackground, window.BackColor);
                Assert.Equal(WindowChrome.DarkBackground, webView.DefaultBackgroundColor);
                Assert.True(titleBarDarkHistory[^1]);

                // User explicitly chooses Light: stays Light even as Windows stays Dark or flips.
                Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved);
                Assert.Equal(WindowChrome.LightBackground, window.BackColor);
                Assert.Equal(WindowChrome.LightBackground, webView.DefaultBackgroundColor);
                Assert.False(titleBarDarkHistory[^1]);

                var countBeforeIgnoredFlip = titleBarDarkHistory.Count;
                colourMode.Report(false);
                colourMode.Report(true);
                Assert.Equal(countBeforeIgnoredFlip, titleBarDarkHistory.Count);
                Assert.Equal(WindowChrome.LightBackground, window.BackColor);

                // User chooses Dark, then Match Windows while Windows is Light.
                Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
                Assert.Equal(WindowChrome.DarkBackground, window.BackColor);
                Assert.Equal(WindowChrome.DarkBackground, webView.DefaultBackgroundColor);
                Assert.True(titleBarDarkHistory[^1]);

                colourMode.Report(false);
                Assert.True(settings.ChooseTheme(ThemeChoice.MatchWindows).IsSaved);
                Assert.Equal(WindowChrome.LightBackground, window.BackColor);
                Assert.Equal(WindowChrome.LightBackground, webView.DefaultBackgroundColor);
                Assert.False(titleBarDarkHistory[^1]);
            }
            finally
            {
                parts.Shutdown();
            }
        });
    }

    [Fact]
    public void Replacing_webview_control_after_browser_exit_preserves_theme_background_and_tracks_future_switches()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved);

        RunOnSta(() =>
        {
            var clock = new StandInClock();
            var edge = new StandInAudioEdge(clock);
            var keyboard = new StandInKeyboardEdge();
            var colourMode = new StandInColourMode();
            colourMode.StartIn(false);
            var host = new WindowHost(action => action(), colourMode, new StandInFileNaming());
            using var window = new MainWindow(host, HeadlessPage.PageFolder, Path.Combine(folder.Path, "WebView2"), (_, _) => { });
            _ = window.Handle;
            var parts = RunningParts.Start(
                clock,
                settings,
                (_, listener) => AudioRouter.Start(edge, listener),
                (c, s, r) => HotkeysPart.Start(keyboard, c, s, r),
                [],
                host);
            try
            {
                var original = Assert.Single(window.Controls.OfType<WebView2>());
                Assert.Equal(WindowChrome.DarkBackground, original.DefaultBackgroundColor);

                var reloaded = false;
                window.HandleBrowserProcessExited(() => reloaded = true);
                Assert.True(reloaded);
                var replaced = Assert.Single(window.Controls.OfType<WebView2>());
                Assert.NotSame(original, replaced);
                Assert.Equal(WindowChrome.DarkBackground, replaced.BackColor);
                Assert.Equal(WindowChrome.DarkBackground, replaced.DefaultBackgroundColor);

                // Live theme switch after control replacement updates the new control.
                Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved);
                Assert.Equal(WindowChrome.LightBackground, replaced.BackColor);
                Assert.Equal(WindowChrome.LightBackground, replaced.DefaultBackgroundColor);
            }
            finally
            {
                parts.Shutdown();
            }
        });
    }

    [Fact]
    public void Navigation_address_carries_resolved_theme_and_light_boot_paints_light_before_host_view_arrives()
    {
        var darkUri = WindowNavigation.PageAddressForTheme(dark: true);
        var lightUri = WindowNavigation.PageAddressForTheme(dark: false);
        Assert.Equal("https://translationportal.example/index.html?theme=dark", darkUri.AbsoluteUri);
        Assert.Equal("https://translationportal.example/index.html?theme=light", lightUri.AbsoluteUri);
        Assert.True(WindowNavigation.IsPageFile(darkUri.AbsoluteUri));
        Assert.True(WindowNavigation.IsPageFile(lightUri.AbsoluteUri));

        // Load index.html?theme=light directly in headless Edge with no host messages delivered:
        // theme-init.js must set data-theme="light" before first paint so light startup/recovery never flashes dark.
        var fileUrl = new Uri(Path.Combine(HeadlessPage.PageFolder, "index.html")).AbsoluteUri + "?theme=light";
        var start = new ProcessStartInfo(HeadlessPage.EdgePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in new[]
                 {
                     "--headless",
                     "--disable-gpu",
                     "--no-first-run",
                     "--disable-extensions",
                     "--dump-dom",
                     fileUrl,
                 })
        {
            start.ArgumentList.Add(arg);
        }

        using var edge = Process.Start(start);
        Assert.NotNull(edge);
        var dom = edge.StandardOutput.ReadToEnd();
        Assert.True(edge.WaitForExit(30_000));
        Assert.Contains("data-theme=\"light\"", dom, StringComparison.Ordinal);
    }

    [Fact]
    public void Try_set_title_bar_dark_mode_handles_zero_and_real_handles_without_throwing()
    {
        Assert.False(WindowChrome.TrySetTitleBarDarkMode(0, dark: true));
        Assert.False(WindowChrome.TrySetTitleBarDarkMode(0, dark: false));

        RunOnSta(() =>
        {
            var host = new WindowHost(_ => { }, new StandInColourMode(), new StandInFileNaming());
            using var window = new MainWindow(host, HeadlessPage.PageFolder, Path.GetTempPath());
            _ = WindowChrome.TrySetTitleBarDarkMode(window.Handle, dark: true);
            _ = WindowChrome.TrySetTitleBarDarkMode(window.Handle, dark: false);
        });
    }

    [Fact]
    public void Multi_size_icon_covers_16_to_256_px_is_embedded_in_window_and_exe_and_ships_no_loose_ico()
    {
        Assert.True(File.Exists(IconPath), $"Expected icon at {IconPath}.");
        var diskBytes = File.ReadAllBytes(IconPath);

        using var resourceStream = typeof(MainWindow).Assembly.GetManifestResourceStream(WindowChrome.IconResourceName);
        Assert.NotNull(resourceStream);
        using var ms = new MemoryStream();
        resourceStream.CopyTo(ms);
        var resourceBytes = ms.ToArray();
        Assert.Equal(diskBytes, resourceBytes);

        // Parse ICO header (ICONDIR + ICONDIRENTRY) and verify multi-size frames covering 16..256 px.
        Assert.True(diskBytes.Length > 22);
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(diskBytes.AsSpan(0, 2)));
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(diskBytes.AsSpan(2, 2)));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(diskBytes.AsSpan(4, 2));
        var sizes = new List<int>(count);
        byte[]? frame256 = null;
        for (var i = 0; i < count; i++)
        {
            var offset = 6 + (i * 16);
            var width = diskBytes[offset] == 0 ? 256 : diskBytes[offset];
            var height = diskBytes[offset + 1] == 0 ? 256 : diskBytes[offset + 1];
            var bytesInRes = BinaryPrimitives.ReadInt32LittleEndian(diskBytes.AsSpan(offset + 8, 4));
            var imageOffset = BinaryPrimitives.ReadInt32LittleEndian(diskBytes.AsSpan(offset + 12, 4));
            Assert.Equal(width, height);
            sizes.Add(width);
            if (width == 256)
            {
                frame256 = diskBytes[imageOffset..(imageOffset + bytesInRes)];
            }
        }

        foreach (var requiredSize in new[] { 16, 20, 24, 32, 48, 64, 256 })
        {
            Assert.Contains(requiredSize, sizes);
        }

        Assert.NotNull(frame256);

        // MainWindow loads the icon from the embedded resource rather than WinForms' generic default Form icon.
        RunOnSta(() =>
        {
            var host = new WindowHost(_ => { }, new StandInColourMode(), new StandInFileNaming());
            using var window = new MainWindow(host, HeadlessPage.PageFolder, Path.GetTempPath());
            using var defaultForm = new Form();
            using var expectedIcon = WindowChrome.LoadAppIcon();
            Assert.NotNull(window.Icon);
            Assert.Equal(IconBytes(expectedIcon), IconBytes(window.Icon!));
            Assert.NotEqual(IconBytes(defaultForm.Icon!), IconBytes(window.Icon!));
        });

        // TranslationPortal.exe embeds the application icon (<ApplicationIcon>): verify its 256x256 icon frame is in the PE.
        var exePath = Path.Combine(EngineHostDeploymentTests.AppFolder, "TranslationPortal.exe");
        Assert.True(File.Exists(exePath), $"Expected built executable at {exePath}.");
        var exeBytes = File.ReadAllBytes(exePath);
        Assert.True(exeBytes.AsSpan().IndexOf(frame256) >= 0, "TranslationPortal.exe does not embed TranslationPortal.ico's 256x256 icon frame.");
        using var associated = Icon.ExtractAssociatedIcon(exePath);
        Assert.NotNull(associated);
        Assert.True(associated.Width > 0 && associated.Height > 0);

        // No loose .ico file is placed in Window/Page/, built Page/, or the app output folder.
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(ProductRoot, "Window", "Page"), "*.ico", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(HeadlessPage.PageFolder, "*.ico", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(EngineHostDeploymentTests.AppFolder, "*.ico", SearchOption.AllDirectories));
    }

    private static byte[] IconBytes(Icon icon)
    {
        using var stream = new MemoryStream();
        icon.Save(stream);
        return stream.ToArray();
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [GeneratedRegex(@":root(\[data-theme=""light""\])? \{[^}]*\}")]
    private static partial Regex ThemeBlock();

    [GeneratedRegex(@"--bg:\s*(#[0-9a-fA-F]{6})\b")]
    private static partial Regex BgToken();
}
