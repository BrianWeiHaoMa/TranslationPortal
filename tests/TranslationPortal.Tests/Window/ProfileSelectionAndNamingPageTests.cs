using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OperatedPageSession;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Live profile-editor selection status, non-colliding new-profile name suggestions, and disambiguated labels for
/// same-name, same-language-pair profiles across the header Profile menu, Active profiles pickers, and General's
/// import comparison table (F3, G16, G17, G31, R8).
/// </summary>
public sealed class ProfileSelectionAndNamingPageTests
{
    [Fact]
    public void Editing_a_saved_profile_updates_the_editor_lede_live_across_selection_changes_without_losing_draft_focus_or_discard_guard()
    {
        using var app = CreateApp();
        var first = CreateProfile(app, "Apex", Language.Japanese, Language.English, "Original Apex context");
        var second = CreateProfile(app, "Banter", Language.MandarinChinese, Language.English, "Banter context");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        app.Settle();

        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-profiles");
            page.ClickId("edit-profile-0");
            Assert.Equal("Selected for both directions · saved changes apply from the next utterance.", page.TextOf("profile-editor-lede"));

            page.ClickId("profile-context");
            page.Key("End", 35);
            page.TypeText(" — edited");
            const string draft = "Original Apex context — edited";
            Assert.Equal(draft, Value(page, "profile-context"));

            // Operate #profile-chip across unselected, Incoming-only, both directions, and Outgoing-only while keeping menu focus.
            page.ClickId("profile-chip");
            PickInMenuAndCheck(app, page, "profile-menu-item-1", "Saved changes apply from the next utterance.", ref intentCursor, ref sentCursor);
            page.ClickId("profile-menu-separate");
            PickInMenuAndCheck(app, page, "profile-menu-incoming-0", "Selected for Incoming · saved changes apply from the next utterance.", ref intentCursor, ref sentCursor);
            PickInMenuAndCheck(app, page, "profile-menu-item-0", "Selected for both directions · saved changes apply from the next utterance.", ref intentCursor, ref sentCursor);
            PickInMenuAndCheck(app, page, "profile-menu-incoming-1", "Selected for Outgoing · saved changes apply from the next utterance.", ref intentCursor, ref sentCursor);

            // Closing the menu leaves the editor, draft, and "Discard changes?" guard intact.
            page.Key("Escape", 27);
            Assert.True(IsHidden(page, "profile-menu"));
            Assert.False(IsHidden(page, "profile-editor"));
            Assert.True(IsHidden(page, "profile-discard"));
            page.Key("Escape", 27);
            Assert.False(IsHidden(page, "profile-discard"));
            Assert.Equal("keep-profile-draft", FocusedId(page));
            page.ClickId("keep-profile-draft");
            Assert.Equal("profile-context", FocusedId(page));
            Assert.Equal(draft, Value(page, "profile-context"));

            // A host view selection change while #profile-context is focused preserves focus, caret selection, and draft.
            page.Evaluate<bool>("(() => { const box = document.getElementById('profile-context'); box.focus(); box.setSelectionRange(4, 11); return true; })()");
            Assert.True(app.Settings.SelectProfile(second).IsSaved);
            app.Settle();
            DeliverNew(app, page, ref sentCursor);
            Assert.Equal("Saved changes apply from the next utterance.", page.TextOf("profile-editor-lede"));
            Assert.Equal("profile-context", FocusedId(page));
            Assert.Equal([4, 11], CaretRange(page, "profile-context"));

            page.ClickId("save-profile");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.True(IsHidden(page, "profile-editor"));
            return true;
        });

        Assert.Equal("Original Apex context — edited", app.Settings.Current.FindProfile(first)!.Context);
        Assert.Equal("Banter context", app.Settings.Current.FindProfile(second)!.Context);
        Assert.Equal(second, app.Settings.Current.SelectedProfileId);
    }

    [Fact]
    public void Selection_updates_preserve_New_and_Duplicate_ledes_and_the_same_language_revoicing_notice()
    {
        using var app = CreateApp();
        var first = CreateProfile(app, "Apex", Language.Japanese, Language.English, "Original Apex context");
        var second = CreateProfile(app, "Banter", Language.MandarinChinese, Language.English, "Banter context");
        var sameLang = CreateProfile(app, "Solo JP", Language.Japanese, Language.Japanese, "Voice only");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        app.Settle();

        var sentCursor = app.Sent.Count;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-profiles");

            page.ClickId("new-profile");
            const string expectedNewLede = "Choose your language, the call’s language, and context for translations.";
            Assert.Equal(expectedNewLede, page.TextOf("profile-editor-lede"));
            Assert.True(app.Settings.SelectProfile(second).IsSaved);
            app.Settle();
            DeliverNew(app, page, ref sentCursor);
            Assert.Equal(expectedNewLede, page.TextOf("profile-editor-lede"));
            page.ClickId("cancel-profile-edit");

            page.ClickId("profile-more-0");
            page.ClickId("duplicate-profile-0");
            const string expectedDuplicateLede = "Duplicated from Apex.";
            Assert.Equal(expectedDuplicateLede, page.TextOf("profile-editor-lede"));
            Assert.True(app.Settings.SelectProfile(first).IsSaved);
            app.Settle();
            DeliverNew(app, page, ref sentCursor);
            Assert.Equal(expectedDuplicateLede, page.TextOf("profile-editor-lede"));
            page.ClickId("cancel-profile-edit");

            page.ClickId("edit-profile-2");
            Assert.Equal("Saved changes apply from the next utterance.", page.TextOf("profile-editor-lede"));
            Assert.Equal("It only re-voices: Incoming is shown, not voiced.", page.TextOf("profile-language-note"));
            Assert.True(app.Settings.SelectProfile(sameLang).IsSaved);
            app.Settle();
            DeliverNew(app, page, ref sentCursor);
            Assert.Equal("Selected for both directions · saved changes apply from the next utterance.", page.TextOf("profile-editor-lede"));
            Assert.Equal("It only re-voices: Incoming is shown, not voiced.", page.TextOf("profile-language-note"));
            return true;
        });
    }

    [Fact]
    public void Creating_new_profiles_for_the_same_language_pair_suggests_distinct_names_respecting_custom_input_and_whitespace()
    {
        using var app = CreateApp();
        app.PageLoaded();
        app.Settle();

        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-profiles");

            page.ClickId("create-first-profile");
            PickLanguage(page, "profile-user-language", "j");
            PickLanguage(page, "profile-call-language", "e");
            Assert.Equal("Japanese → English", Value(page, "profile-name"));
            page.ClickId("save-profile");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);

            page.ClickId("new-profile");
            PickLanguage(page, "profile-user-language", "j");
            PickLanguage(page, "profile-call-language", "e");
            Assert.Equal("Japanese → English (2)", Value(page, "profile-name"));

            page.ClickId("swap-profile-languages");
            Assert.Equal("English → Japanese", Value(page, "profile-name"));
            page.ClickId("swap-profile-languages");
            Assert.Equal("Japanese → English (2)", Value(page, "profile-name"));

            page.ClickId("profile-name");
            page.Key("a", 65, control: true);
            page.TypeText("My custom name");
            page.ClickId("swap-profile-languages");
            Assert.Equal("My custom name", Value(page, "profile-name"));
            page.ClickId("swap-profile-languages");

            page.ClickId("profile-name");
            page.Key("a", 65, control: true);
            page.Key("Backspace", 8);
            page.ClickId("swap-profile-languages");
            Assert.Equal("English → Japanese", Value(page, "profile-name"));
            page.ClickId("swap-profile-languages");
            Assert.Equal("Japanese → English (2)", Value(page, "profile-name"));

            page.ClickId("save-profile");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);

            page.ClickId("new-profile");
            PickLanguage(page, "profile-user-language", "j");
            PickLanguage(page, "profile-call-language", "e");
            Assert.Equal("Japanese → English (3)", Value(page, "profile-name"));
            page.ClickId("save-profile");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);

            Assert.True(app.Settings.CreateProfile("English  →  Japanese", Language.English, Language.Japanese, "").IsSaved);
            app.Settle();
            DeliverNew(app, page, ref sentCursor);

            page.ClickId("new-profile");
            PickLanguage(page, "profile-user-language", "e");
            PickLanguage(page, "profile-call-language", "j");
            Assert.Equal("English → Japanese (2)", Value(page, "profile-name"));
            return true;
        });

        Assert.Equal(
            ["Japanese → English", "Japanese → English (2)", "Japanese → English (3)", "English  →  Japanese"],
            app.Settings.Current.Profiles.Select(profile => profile.Name));
    }

    [Fact]
    public void Colliding_same_name_same_pair_profiles_are_visibly_distinguished_across_pickers_header_and_delete_warning()
    {
        using var app = CreateApp();
        var work1 = CreateProfile(app, "Work", Language.Japanese, Language.English, "Client A");
        CreateProfile(app, "Work", Language.Japanese, Language.English, "Client B");
        CreateProfile(app, "Team  sync", Language.Japanese, Language.English, "Morning");
        CreateProfile(app, "Team sync", Language.Japanese, Language.English, "Evening");
        CreateProfile(app, "Work", Language.MandarinChinese, Language.English, "Mandarin team");
        CreateProfile(app, "Casual", Language.English, Language.Japanese, "Friends");
        Assert.True(app.Settings.SelectProfile(work1).IsSaved);
        app.PageLoaded();
        app.Settle();

        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("profile-chip");
            Assert.Equal(
                ["Work #1", "Work #2", "Team sync #1", "Team sync #2", "Work", "Casual"],
                MenuItemNames(page, "profile-menu-item-"));

            page.ClickId("profile-menu-separate");
            Assert.Equal(
                ["Work #1", "Work #2", "Team sync #1", "Team sync #2", "Work", "Casual"],
                MenuItemNames(page, "profile-menu-incoming-"));
            page.ClickId("profile-menu-incoming-1");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);

            Assert.Contains("Work #1", page.TextOf("profile-menu-edit"), StringComparison.Ordinal);
            Assert.Contains("Work #2", page.TextOf("profile-menu-edit-incoming"), StringComparison.Ordinal);
            Assert.Equal("Outgoing: Work #1, Japanese to English. Incoming: Work #2, English to Japanese.",
                page.Evaluate<string>("document.getElementById('profile-chip').title"));
            page.Key("Escape", 27);

            page.ClickId("nav-profiles");
            Assert.Equal(
                ["Work #1 (JA → EN)", "Work #2 (JA → EN)", "Team sync #1 (JA → EN)", "Team sync #2 (JA → EN)", "Work (ZH → EN)", "Casual (EN → JA)"],
                SelectOptionTexts(page, "active-profile-outgoing"));
            Assert.Equal(
                ["Work #1 (EN → JA)", "Work #2 (EN → JA)", "Team sync #1 (EN → JA)", "Team sync #2 (EN → JA)", "Work (EN → ZH)", "Casual (JA → EN)"],
                SelectOptionTexts(page, "active-profile-incoming"));

            // A literal "Work #1" in another language pair is never shadowed by a generated "#1" suffix in delete prompts.
            Assert.True(app.Settings.CreateProfile("Work #1", Language.MandarinChinese, Language.English, "").IsSaved);
            app.Settle();
            DeliverNew(app, page, ref sentCursor);
            page.ClickId("profile-more-0");
            page.ClickId("delete-profile-0");
            var firstDelete = page.TextOf("delete-profile-name");
            page.ClickId("cancel-profile-deletion");
            page.ClickId("profile-more-6");
            page.ClickId("delete-profile-6");
            var literalDelete = page.TextOf("delete-profile-name");
            Assert.Contains("“Work #2”", firstDelete, StringComparison.Ordinal);
            Assert.Contains("“Work #1”", literalDelete, StringComparison.Ordinal);
            Assert.NotEqual(firstDelete, literalDelete);
            return true;
        });
    }

    [Fact]
    public void General_import_preview_renders_distinct_saved_anchored_rows_for_reordered_edited_deleted_and_added_colliding_profiles()
    {
        using var app = CreateApp();
        var work1 = CreateProfile(app, "Work", Language.Japanese, Language.English, "Client A");
        var work2 = CreateProfile(app, "Work", Language.Japanese, Language.English, "Client B");
        var space1 = CreateProfile(app, "Team  sync", Language.Japanese, Language.English, "Morning");
        CreateProfile(app, "Team sync", Language.Japanese, Language.English, "Evening");
        var diffPair = CreateProfile(app, "Work", Language.MandarinChinese, Language.English, "Mandarin team");
        var unique = CreateProfile(app, "Casual", Language.English, Language.Japanese, "Friends");
        Assert.True(app.Settings.SelectProfile(work1).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(work2).IsSaved);
        app.PageLoaded();
        app.Settle();

        using var exportScratch = new ScratchFolder();
        var current = app.Settings.Current;
        var reorderedAndEdited = current with
        {
            Profiles =
            [
                current.FindProfile(work2)! with { Context = "Updated B" },
                current.FindProfile(work1)!,
                current.FindProfile(space1)!,
                current.FindProfile(diffPair)!,
                current.FindProfile(unique)!,
                new Profile("added-work", "Work", Language.Japanese, Language.English, "Client C"),
            ],
            SelectedProfileId = work2,
            IncomingProfileId = null,
        };
        var importPath = Path.Combine(exportScratch.Path, "colliding-profiles.tpsettings");
        File.WriteAllBytes(importPath, SettingsExportFile.Encode(reorderedAndEdited));
        app.FileNaming.NamedFileToRead = importPath;

        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-general");
            page.ClickId("import-settings");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.False(IsHidden(page, "import-pending"));

            var tableRows = page.Evaluate<string[][]>(
                "[...document.querySelectorAll('#import-differences tbody tr:not(.import-group)')]"
                + ".map((tr) => [...tr.children].map((cell) => cell.innerText.trim()))");
            Assert.Contains(tableRows, row => row.SequenceEqual(["Work #2 (Japanese to English)", "This PC's context", "The file's context"]));
            Assert.Contains(tableRows, row => row.SequenceEqual(["Team sync #2", "Japanese to English", "Deleted"]));
            Assert.Contains(tableRows, row => row.SequenceEqual(["Work #3", "Not on this PC", "Added, Japanese to English"]));
            Assert.Contains(tableRows, row => row.SequenceEqual(["Order of the profiles", "This PC's order", "The file's order"]));
            Assert.Contains(tableRows, row => row.SequenceEqual(["Selected profile", "Work #1 (Japanese to English)", "Work #2 (Japanese to English)"]));
            Assert.Contains(tableRows, row => row.SequenceEqual(["Incoming profile", "Work #2 (Japanese to English)", "Same as outgoing"]));
            return true;
        });
    }

    [Fact]
    public void SettingsComparison_keeps_consistent_saved_anchored_labels_across_reorders_whitespace_added_literals_and_multi_pair_edits()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var a = new Profile("a", "Work", Language.Japanese, Language.English, "one");
        var b = new Profile("b", "Work  ", Language.Japanese, Language.English, "two");
        var diffPair = new Profile("c", "Work", Language.MandarinChinese, Language.English, "three");
        var unique = new Profile("d", "Unique", Language.English, Language.Japanese, "four");
        var saved = defaults with { Profiles = [a, b, diffPair, unique], SelectedProfileId = "a" };

        // Reordering colliding profiles and swapping selection still maps a -> #1 and b -> #2, never #1 -> #1.
        var reorderedSwap = saved with { Profiles = [b, a, diffPair, unique], SelectedProfileId = "b" };
        Assert.Equal(
            [
                "Profiles | Order of the profiles | This PC's order | The file's order",
                "Profiles | Selected profile | Work #1 (Japanese to English) | Work #2 (Japanese to English)",
            ],
            ComparisonRows(saved, reorderedSwap));

        // Deleting a different-pair profile or selecting a unique profile keeps plain labels unchanged.
        var nonColliding = saved with { Profiles = [a, b, unique], SelectedProfileId = "d" };
        var nonCollidingRows = ComparisonRows(saved, nonColliding);
        Assert.Contains("Profiles | Work | Mandarin Chinese to English | Deleted", nonCollidingRows);
        Assert.Contains("Profiles | Selected profile | Work #1 (Japanese to English) | Unique (English to Japanese)", nonCollidingRows);

        // An added profile literally named "Work #1" never shifts the saved profiles' #1 and #2 labels.
        var savedPair = defaults with { Profiles = [a, b], SelectedProfileId = "a" };
        var addedLiteral = savedPair with
        {
            Profiles = [a, b with { Context = "changed" }, new Profile("lit", "Work #1", Language.Japanese, Language.English, "")],
            SelectedProfileId = "b",
        };
        Assert.Equal(
            [
                "Profiles | Work #2 | This PC's context | The file's context",
                "Profiles | Work #1 (from file) | Not on this PC | Added, Japanese to English",
                "Profiles | Selected profile | Work #1 (Japanese to English) | Work #2 (Japanese to English)",
            ],
            ComparisonRows(savedPair, addedLiteral));

        // Context-only edits to same-name profiles of different language pairs still identify each language pair.
        var splitPairs = defaults with { Profiles = [a, diffPair], SelectedProfileId = "a" };
        var splitEdits = splitPairs with { Profiles = [a with { Context = "x" }, diffPair with { Context = "y" }] };
        Assert.Equal(
            [
                "Profiles | Work (Japanese to English) | This PC's context | The file's context",
                "Profiles | Work (Mandarin Chinese to English) | This PC's context | The file's context",
            ],
            ComparisonRows(splitPairs, splitEdits));
    }

    private static void PickInMenuAndCheck(AppRig app, PointerSession page, string itemId, string expectedLede, ref int intentCursor, ref int sentCursor)
    {
        page.ClickId(itemId);
        AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
        Assert.True(MenuHasFocus(page, "profile-menu"));
        Assert.False(IsHidden(page, "profile-editor"));
        Assert.Equal(expectedLede, page.TextOf("profile-editor-lede"));
    }

    private static AppRig CreateApp()
    {
        var app = new AppRig();
        try
        {
            app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
            foreach (var existing in app.Settings.Current.Profiles)
            {
                Assert.True(app.Settings.DeleteProfile(existing.Id).IsSaved);
            }

            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private static string CreateProfile(AppRig app, string name, Language user, Language call, string context)
    {
        var created = app.Settings.CreateProfile(name, user, call, context);
        Assert.True(created.IsSaved);
        return created.ProfileId!;
    }

    private static void PickLanguage(PointerSession page, string id, string letter)
    {
        var select = "document.getElementById(" + JsonSerializer.Serialize(id) + ")";
        var target = page.Evaluate<int>("[..." + select + ".options].findIndex((option) => !option.disabled && option.text.toLowerCase().startsWith("
            + JsonSerializer.Serialize(letter) + "))");
        Assert.True(target >= 0, "No language starts with " + letter);
        page.Evaluate<bool>("(" + select + ".focus(), true)");
        for (var press = 0; press < 40 && page.Evaluate<int>(select + ".selectedIndex") != target; press++)
        {
            if (page.Evaluate<int>(select + ".selectedIndex") < target)
            {
                page.Key("ArrowDown", 40);
            }
            else
            {
                page.Key("ArrowUp", 38);
            }
        }

        Assert.Equal(target, page.Evaluate<int>(select + ".selectedIndex"));
    }

    private static string Value(PointerSession page, string id) =>
        page.Evaluate<string>("document.getElementById(" + JsonSerializer.Serialize(id) + ").value");

    private static bool IsHidden(PointerSession page, string id) =>
        page.Evaluate<bool>("document.getElementById(" + JsonSerializer.Serialize(id) + ").hidden");

    private static string FocusedId(PointerSession page) =>
        page.Evaluate<string>("document.activeElement?.id ?? ''");

    private static bool MenuHasFocus(PointerSession page, string menuId) =>
        page.Evaluate<bool>("document.getElementById(" + JsonSerializer.Serialize(menuId) + ").contains(document.activeElement)");

    private static int[] CaretRange(PointerSession page, string id) =>
        page.Evaluate<int[]>("(() => { const box = document.getElementById(" + JsonSerializer.Serialize(id) + "); return [box.selectionStart, box.selectionEnd]; })()");

    private static string[] MenuItemNames(PointerSession page, string idPrefix) =>
        page.Evaluate<string[]>(
            "[...document.querySelectorAll('#profile-menu button[id^=\"' + " + JsonSerializer.Serialize(idPrefix)
            + " + '\"] .menu-item-name')].map((el) => el.innerText.trim())");

    private static string[] SelectOptionTexts(PointerSession page, string id) =>
        page.Evaluate<string[]>(
            "[...document.getElementById(" + JsonSerializer.Serialize(id) + ").options].map((option) => option.text.replace(/[ \\t\\r\\n\\f]+/g, ' ').trim())");

    private static List<string> ComparisonRows(SettingsDocument saved, SettingsDocument file) =>
        [.. SettingsComparison.Differences(saved, file, hotkey => $"key {hotkey.ScanCode}/{hotkey.VirtualKey}/{hotkey.Modifiers}")
            .Select(row => $"{row.Group} | {row.Label} | {row.Before} | {row.After}")];
}
