using System.Text.RegularExpressions;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The control loads only the app folder's files and the page opens no network connection (Composition Window, R3);
/// the WebView2 environment is made with crash reporting, autofill, and password saving off (the G2, N3 entry, S9).
/// </summary>
public sealed partial class PageFilesTests
{
    private static readonly string Product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
    private static readonly string Page = Path.Combine(Product, "Window", "Page");

    [Fact]
    public void The_page_files_name_no_address_outside_the_app_folder()
    {
        var files = Directory.EnumerateFiles(Page).ToList();
        Assert.NotEmpty(files);

        var addresses = files
            .SelectMany(path => OutsideAddress().Matches(File.ReadAllText(path)).Select(match => $"{Path.GetFileName(path)}: {match.Value}"))
            .ToList();

        Assert.Empty(addresses);
    }

    [Fact]
    public void The_page_allows_only_its_own_files_and_no_connection()
    {
        var index = File.ReadAllText(Path.Combine(Page, "index.html"));
        var policy = Regex.Match(index, "http-equiv=\"Content-Security-Policy\" content=\"([^\"]*)\"").Groups[1].Value;

        Assert.Contains("default-src 'none'", policy, StringComparison.Ordinal);
        Assert.Contains("script-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("connect-src 'none'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("http", policy, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_build_puts_the_page_files_in_the_app_folder()
    {
        foreach (var file in Directory.EnumerateFiles(Page))
        {
            Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(HeadlessPage.PageFolder, Path.GetFileName(file))));
        }
    }

    [Theory]
    [InlineData("https://translationportal.example/index.html", true)]
    [InlineData("https://translationportal.example/page.js", true)]
    [InlineData("https://TranslationPortal.example/page.css", true)]
    [InlineData("http://translationportal.example/index.html", false)]
    [InlineData("https://translationportal.example:8443/index.html", false)]
    [InlineData("https://translationportal.example.attacker.test/index.html", false)]
    [InlineData("https://someone@translationportal.example/index.html", false)]
    [InlineData("https://vb-audio.com/Cable/", false)]
    [InlineData("file:///C:/Windows/win.ini", false)]
    [InlineData("about:blank", false)]
    [InlineData("not an address", false)]
    public void The_control_may_load_only_the_pages_own_files(string address, bool allowed) =>
        Assert.Equal(allowed, WindowNavigation.IsPageFile(address));

    [Theory]
    [InlineData("https://vb-audio.com/Cable/", true)]
    [InlineData("http://example.com/", true)]
    [InlineData("https://translationportal.example/index.html", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("ms-settings:sound", false)]
    [InlineData("javascript:alert(1)", false)]
    public void Only_a_web_address_refused_to_the_control_goes_to_the_users_browser(string address, bool opens) =>
        Assert.Equal(opens, WindowNavigation.OpensInBrowser(address));

    [Fact]
    public void Only_the_main_window_names_the_control_and_it_makes_the_environment_with_the_private_options()
    {
        var namers = Directory.EnumerateFiles(Product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path).Contains("Microsoft.Web.WebView2", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(Product, path))
            .ToList();
        var window = File.ReadAllText(Path.Combine(Product, "Window", "MainWindow.cs"));

        Assert.Equal([Path.Combine("Window", "MainWindow.cs")], namers);
        Assert.Contains("IsCustomCrashReportingEnabled = true", window, StringComparison.Ordinal);
        Assert.Contains("IsGeneralAutofillEnabled = false", window, StringComparison.Ordinal);
        Assert.Contains("IsPasswordAutosaveEnabled = false", window, StringComparison.Ordinal);
    }

    [Fact]
    public void Page_stylesheets_contain_no_unreachable_sub_700_media_queries_while_keeping_dock_rules()
    {
        var cssFiles = Directory.EnumerateFiles(Page, "*.css").ToList();
        Assert.NotEmpty(cssFiles);

        var sub700Rules = cssFiles
            .SelectMany(path => MaxWidthMedia().Matches(File.ReadAllText(path))
                .Where(match => double.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) <= 700.0)
                .Select(match => $"{Path.GetFileName(path)}: {match.Value}"))
            .ToList();

        Assert.Empty(sub700Rules);
        Assert.Contains(".view-main.has-dock", File.ReadAllText(Path.Combine(Page, "page.css")), StringComparison.Ordinal);
    }

    // A scheme with an address, or a protocol-relative address, in markup, script, or style.
    [GeneratedRegex(@"(?i)\b(?:https?|wss?|ftp)://|(?:src|href|action)\s*=\s*[""']?//|url\(\s*[""']?//|@import")]
    private static partial Regex OutsideAddress();

    [GeneratedRegex(@"@media[^{]*(?:max-width\s*:\s*|width\s*<=\s*)(\d+(?:\.\d+)?)px")]
    private static partial Regex MaxWidthMedia();
}
