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

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_import_table_with_every_group_longest_voice_and_longest_label_fits_and_operates(int width, int height)
    {
        using var app = CreateFullComparisonRig(out var file);
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = file;
        var (steps, _) = Ask(app, [Click("nav-general"), Click("import-settings")], SettingsFileIntents.ImportName, accepted: true);

        OperateAtCssViewport(width, height, steps, "", page =>
        {
            var check = page.Evaluate<ImportDialogFit>(InspectImportDialogScript);
            Assert.Empty(check.Faults);
            Assert.Equal(5, check.Groups.Length);
            Assert.Contains("Gongitsune", check.Text, StringComparison.Ordinal);
            Assert.Contains("Alloy", check.Text, StringComparison.Ordinal);
            Assert.Contains("Keep running when I close the window", check.Text, StringComparison.Ordinal);
            Assert.Contains("10 seconds", check.Text, StringComparison.Ordinal);
            Assert.Contains("70%", check.Text, StringComparison.Ordinal);
            Assert.Contains("70.00000000000001%", check.Text, StringComparison.Ordinal);

            page.ClickId("cancel-import");
            Assert.Contains(page.Intents(), intent => intent.Contains("\"cancel-import\"", StringComparison.Ordinal));
            return true;
        });

        OperateAtCssViewport(width, height, steps, "", page =>
        {
            page.ClickId("confirm-import");
            Assert.Contains(page.Intents(), intent => intent.Contains("\"confirm-import\"", StringComparison.Ordinal));
            return true;
        });
    }

    private AppRig CreateFullComparisonRig(out string exportedFile)
    {
        var app = new AppRig(local: new ScriptedEngine(EngineName.Local)
        {
            NamedVoices = new Dictionary<Language, IReadOnlyList<string>>
            {
                [Language.English] = LocalVoices.Of(Language.English),
                [Language.Japanese] = LocalVoices.Of(Language.Japanese),
                [Language.MandarinChinese] = LocalVoices.Of(Language.MandarinChinese),
            },
        });
        var settings = app.Settings;
        Assert.True(settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Ranked callouts").IsSaved);
        var profileId = settings.Current.Profiles[^1].Id;
        Assert.True(settings.SelectProfile(profileId).IsSaved);
        Assert.True(settings.ChooseMicrophone(new("mic-1", "USB Condenser Microphone")).IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.Japanese, "jf_gongitsune").IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.English, "af_alloy").IsSaved);
        Assert.True(settings.SetOutgoingVoiceVolume(0.7).IsSaved);
        Assert.True(settings.SetOutgoingLagLimitMilliseconds(10000).IsSaved);
        Assert.True(settings.SetCloseToTray(true).IsSaved);
        exportedFile = elsewhere.File("full-groups.tpsettings");
        Assert.True(settings.Export(exportedFile).IsSaved);

        Assert.True(settings.EditProfile(profileId, "Apex – Japanese Ranked", Language.English, Language.Japanese, "Updated").IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        Assert.True(settings.ChooseMicrophone(new("mic-2", "Broadcast Headset Microphone")).IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.Japanese, "jf_tebukuro").IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.English, "af_heart").IsSaved);
        Assert.True(settings.SetOutgoingVoiceVolume(0.7000000000000001).IsSaved);
        Assert.True(settings.SetOpenMicMaximumMilliseconds(45000).IsSaved);
        Assert.True(settings.SetOutgoingLagLimitMilliseconds(null).IsSaved);
        Assert.True(settings.SetCloseToTray(false).IsSaved);
        Assert.True(settings.SetListening(true).IsSaved);
        Assert.True(settings.SetPressSoundSilenced(true).IsSaved);
        return app;
    }

    private const string InspectImportDialogScript = """
        (() => {
          const dialog = document.getElementById('import-pending');
          const body = dialog.querySelector('.dialog-body');
          const table = document.getElementById('import-differences');
          const dRect = dialog.getBoundingClientRect();
          const faults = [];
          if (dialog.hidden) faults.push('dialog is hidden');
          if (dialog.scrollWidth > dialog.clientWidth + 1) faults.push('dialog horizontal overflow');
          if (body.scrollWidth > body.clientWidth + 1) faults.push('dialog-body horizontal overflow');
          if (table.scrollWidth > table.clientWidth + 1) faults.push('import-table horizontal overflow');
          const groups = Array.from(table.querySelectorAll('tr.import-group th'), (el) => el.textContent.trim());
          const rows = Array.from(table.querySelectorAll('tbody tr:not(.import-group)'));
          if (rows.length === 0) faults.push('no data rows');
          for (const row of rows) {
            const cells = Array.from(row.children);
            if (cells.length !== 3) { faults.push('row does not have 3 cells'); continue; }
            const rects = cells.map((cell) => cell.getBoundingClientRect());
            for (let i = 0; i < cells.length; i++) {
              const text = cells[i].textContent.trim();
              if (!text) faults.push('empty cell in ' + cells[0].textContent);
              if (rects[i].width < 24 || rects[i].height < 12) faults.push('unreadable cell: ' + text);
              if (rects[i].left < dRect.left - 1 || rects[i].right > dRect.right + 1) faults.push('cell outside dialog: ' + text);
            }
            for (let i = 0; i < rects.length; i++) {
              for (let j = i + 1; j < rects.length; j++) {
                const overlapX = Math.min(rects[i].right, rects[j].right) - Math.max(rects[i].left, rects[j].left);
                const overlapY = Math.min(rects[i].bottom, rects[j].bottom) - Math.max(rects[i].top, rects[j].top);
                if (overlapX > 1 && overlapY > 1) faults.push('overlapping cells in ' + cells[0].textContent);
              }
            }
          }
          const confirm = document.getElementById('confirm-import').getBoundingClientRect();
          const cancel = document.getElementById('cancel-import').getBoundingClientRect();
          if (confirm.bottom > window.innerHeight + 1 || confirm.right > window.innerWidth + 1) faults.push('confirm-import outside viewport');
          if (cancel.bottom > window.innerHeight + 1 || cancel.right > window.innerWidth + 1) faults.push('cancel-import outside viewport');
          return { faults, groups, text: table.textContent };
        })()
        """;

    private sealed record ImportDialogFit(string[] Faults, string[] Groups, string Text);

    private static string Decoded(Match match, int group) => WebUtility.HtmlDecode(match.Groups[group].Value);

    [GeneratedRegex(@"<th scope=""rowgroup"" colspan=""3"">([^<]*)</th>")]
    private static partial Regex GroupHeading();

    [GeneratedRegex(@"<tr><th scope=""row"">([^<]*)</th><td data-column=""On this PC now"">([^<]*)</td><td data-column=""From the file"">([^<]*)</td></tr>")]
    private static partial Regex TableRow();
}
