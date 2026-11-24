using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>
/// Only Hotkeys' edge calls Windows' keyboard functions, through Raw Input; <c>RegisterHotKey</c> and low-level keyboard
/// hooks are used nowhere (the G8, G11 entry, S3).
/// </summary>
public sealed class HotkeysOwnershipTests
{
    private static readonly string Product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");

    [Fact]
    public void No_product_source_outside_hotkeys_names_its_edge()
    {
        var hotkeysFolder = Path.Combine(Product, "Hotkeys") + Path.DirectorySeparatorChar;

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(hotkeysFolder, "Edge"), "*.cs"));
        Assert.Empty(SourcesNaming("Hotkeys.Edge", except: hotkeysFolder));
    }

    [Fact]
    public void Only_the_keyboard_edge_calls_the_windows_keyboard_functions()
    {
        var edgeFolder = Path.Combine(Product, "Hotkeys", "Edge") + Path.DirectorySeparatorChar;

        Assert.Contains(Directory.EnumerateFiles(edgeFolder, "*.cs"), path => File.ReadAllText(path).Contains("RegisterRawInputDevices", StringComparison.Ordinal));
        Assert.Empty(SourcesNaming("user32", except: edgeFolder));
        Assert.Empty(SourcesNaming("RawInput", except: edgeFolder));
    }

    [Theory]
    [InlineData("RegisterHotKey")]
    [InlineData("SetWindowsHookEx")]
    [InlineData("WH_KEYBOARD_LL")]
    [InlineData("GetAsyncKeyState")]
    public void No_product_source_uses_hotkey_registration_or_keyboard_hooks(string name) =>
        Assert.Empty(SourcesNaming(name, except: null));

    private static List<string> SourcesNaming(string name, string? except) =>
        Directory.EnumerateFiles(Product, "*.cs", SearchOption.AllDirectories)
            .Where(path => except is null || !path.StartsWith(except, StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path).Contains(name, StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(RepositoryRoot.Path, path))
            .ToList();
}
