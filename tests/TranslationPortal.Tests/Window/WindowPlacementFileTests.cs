using System.Text.Json;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

public sealed class WindowPlacementFileTests : IDisposable
{
    private readonly ScratchFolder folder = new();
    private static readonly WindowPlacement Previous = new(-1200, 40, 1000, 700, true);
    private static readonly WindowPlacement Next = new(50, 90, 1200, 800, false);

    public void Dispose() => folder.Dispose();

    [Fact]
    public void A_new_owner_reads_only_the_five_placement_fields_after_replacement()
    {
        var file = new WindowPlacementFile(folder.Path);
        Assert.Null(file.Read());
        file.Write(Previous);
        Assert.Equal(Previous, new WindowPlacementFile(folder.Path).Read());
        file.Write(Next);
        Assert.Equal(Next, new WindowPlacementFile(folder.Path).Read());
        using var json = JsonDocument.Parse(File.ReadAllBytes(folder.File("window.json")));
        Assert.Equal(["height", "maximized", "width", "x", "y"],
            json.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.False(File.Exists(folder.File("window.json.new")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{"x":0,"y":0,"width":800,"height":580}""")]
    [InlineData("""{"x":0,"y":0,"width":-1,"height":580,"maximized":false}""")]
    [InlineData("""{"x":0,"y":0,"width":800,"height":0,"maximized":false}""")]
    [InlineData("""{"x":2147483648,"y":0,"width":800,"height":580,"maximized":false}""")]
    public void Unusable_data_yields_no_saved_placement(string content)
    {
        File.WriteAllText(folder.File("window.json"), content);
        Assert.Null(new WindowPlacementFile(folder.Path).Read());
    }

    [Fact]
    public void A_locked_destination_prevents_replacement_and_preserves_last_completed_save()
    {
        var file = new WindowPlacementFile(folder.Path);
        file.Write(Previous);
        using (File.Open(folder.File("window.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(file.Read());
            file.Write(Next);
        }
        Assert.Equal(Previous, new WindowPlacementFile(folder.Path).Read());
        Assert.False(File.Exists(folder.File("window.json.new")));
    }

    [Fact]
    public void An_interrupted_locked_replacement_never_supplies_startup_bounds_and_a_later_save_recovers()
    {
        var file = new WindowPlacementFile(folder.Path);
        file.Write(Previous);
        var sibling = folder.File("window.json.new");
        using (File.Open(sibling, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            file.Write(Next);
            Assert.Equal(Previous, new WindowPlacementFile(folder.Path).Read());
        }
        file.Write(Next);
        Assert.Equal(Next, new WindowPlacementFile(folder.Path).Read());
        Assert.False(File.Exists(sibling));
    }
}
