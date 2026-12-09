using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.SettingsFilePage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// "The import dialog as a grouped table" (G31): the host's comparison drawn as "What changes | On this PC now | From the
/// file" under a heading per group with its count, the total in the lede, every name exactly as saved, fitting the window
/// at 800 × 580 and 1280 × 800 in both themes. Through the composed app and headless Edge.
/// </summary>
public sealed partial class ImportTablePageTests : IDisposable
{
    private readonly ScratchFolder elsewhere = new();

    public void Dispose() => elsewhere.Dispose();

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void The_comparison_is_a_grouped_table_with_counts_and_names_verbatim(int width, int height, bool dark)
    {
        using var app = new AppRig();
        var settings = app.Settings;
        Assert.True(settings.CreateProfile("Work → Home", Language.English, Language.Japanese, "Ranked games").IsSaved);
        var work = settings.Current.Profiles[^1].Id;
        Assert.True(settings.SelectProfile(work).IsSaved);
        Assert.True(settings.ChooseMicrophone(new("mic-1", "Mic → USB")).IsSaved);
        Assert.True(settings.ChooseTheme(dark ? ThemeChoice.Light : ThemeChoice.Dark).IsSaved);
        var file = elsewhere.File("moved.tpsettings");
        Assert.True(settings.Export(file).IsSaved);
        // This PC then moves away from the file in every group.
        Assert.True(settings.EditProfile(work, "Home → Work", Language.Japanese, Language.English, "Casual chat").IsSaved);
        Assert.True(settings.CreateProfile("Only → here", Language.Japanese, Language.Japanese, "").IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        Assert.True(settings.ChooseMicrophone(new("mic-2", "Headset → Arctis")).IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        Assert.True(settings.ChooseTheme(dark ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        Assert.True(settings.SetRecentConversationLength(12).IsSaved);
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = file;

        var (steps, _) = Ask(app, [Click("nav-general"), Click("import-settings")], SettingsFileIntents.ImportName, accepted: true);
        // What the host sent: the rows the page draws, each as data.
        var expected = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == SettingsImportMessages.ImportType)["pending"]!["differences"]!.AsArray()
            .Select(row => new SettingsDifference((string)row!["group"]!, (string)row["label"]!, (string)row["before"]!, (string)row["after"]!))
            .ToList();
        var shown = RunAtCssViewport(width, height, [
            .. steps,
            NoHorizontalOverflow(),
            ControlsFit("#import-pending", "button:not(:disabled)"),
            WithinViewport("cancel-import"),
            WithinViewport("confirm-import"),
            FitsWithoutClipping("#import-differences"),
            ReadStyle("#import-pending", "width"),
        ]);

        Assert.Equal("cancel-import", shown.FocusedId);
        Assert.Contains("<thead><tr><th scope=\"col\">What changes</th><th scope=\"col\">On this PC now</th><th scope=\"col\">From the file</th></tr></thead>", shown.Dom, StringComparison.Ordinal);
        Assert.Equal(
            expected.GroupBy(row => row.Group).Select(group => $"{group.Key} · {group.Count()}"),
            GroupHeading().Matches(shown.Dom).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)));
        Assert.Equal(
            expected.Select(row => (row.Label, row.Before, row.After)),
            TableRow().Matches(shown.Dom).Select(match => (Decoded(match, 1), Decoded(match, 2), Decoded(match, 3))));
        Assert.Equal(["Profiles", "Hotkeys", "Devices and call app", "Voices", "Settings"], expected.Select(row => row.Group).Distinct());
        Assert.Contains(expected, row => row.Label == "Home → Work" && row.After == "Named “Work → Home” · English to Japanese · The file's context");
        Assert.Contains(expected, row => row.Label == "Only → here" && row.Before == "Japanese to Japanese");
        Assert.Equal($"Importing replaces your profiles and settings with the file's. {expected.Count} things change:", shown.TextOf("import-pending-lede"));
        var dialogWidth = double.Parse(shown.Styles["#import-pending width"].Replace("px", "", StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(dialogWidth, width >= 1280 ? 719 : 400, 721);
    }

    private static string Decoded(Match match, int group) => WebUtility.HtmlDecode(match.Groups[group].Value);

    [GeneratedRegex(@"<th scope=""rowgroup"" colspan=""3"">([^<]*)</th>")]
    private static partial Regex GroupHeading();

    [GeneratedRegex(@"<tr><th scope=""row"">([^<]*)</th><td data-column=""On this PC now"">([^<]*)</td><td data-column=""From the file"">([^<]*)</td></tr>")]
    private static partial Regex TableRow();
}
