using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The profile editor's helpers, operated with a real pointer and keys through the composed app (G4, G16, G17, L6, P6):
/// Swap languages between the pickers, a new profile's name suggested from its pair until the user writes their own,
/// starter examples for an empty context, and Names &amp; terms lines appended to the context within its 2,000 UTF-16
/// units, never submitting the editor; none of them is part of the draft until it reaches a field, all of them are
/// disabled while a save is with the host, and the editor keeps its fit and its Save in place at every window size in both
/// themes.
/// </summary>
public sealed class ProfileEditorHelpersPageTests
{
    private const string Saved = "Work calls";

    public static TheoryData<int, int, bool, ThemeChoice> Sizes() => new()
    {
        { 1280, 800, false, ThemeChoice.Light },
        { 1280, 800, true, ThemeChoice.Dark },
        { 800, 580, false, ThemeChoice.Dark },
        { 533, 387, false, ThemeChoice.Light },
        { 533, 387, true, ThemeChoice.Dark },
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void A_new_profile_swaps_its_languages_and_follows_its_pair_with_a_suggested_name_until_the_user_writes_one(
        int width, int height, bool docked, ThemeChoice theme)
    {
        using var app = App(theme, TextSize.Standard, withSaved: docked);

        var result = OperateAtCssViewport(width, height, Open(app, docked, Click("nav-profiles"), Click("new-profile")), Inspection, page =>
        {
            var faults = new List<string>();
            void Fits(string when) => faults.AddRange(page.Evaluate<List<string>>("helperFaults()").Select(fault => when + ": " + fault));

            Assert.Equal("profile-name", FocusedId(page));
            Assert.True(Disabled(page, "swap-profile-languages"), "Swap is enabled with both languages empty.");
            Assert.Equal("Swap languages", page.Evaluate<string>("document.getElementById('swap-profile-languages').getAttribute('aria-label')"));
            Fits("opened");

            Pick(page, "profile-user-language", "j");
            Assert.Equal(["ja", ""], Pair(page));
            Assert.False(Disabled(page, "swap-profile-languages"), "Swap is disabled with one language chosen.");
            page.ClickId("swap-profile-languages");
            Assert.Equal(["", "ja"], Pair(page));
            Assert.Equal("", Value(page, "profile-name"));
            page.ClickId("swap-profile-languages");
            Assert.Equal(["ja", ""], Pair(page));

            Pick(page, "profile-call-language", "e");
            Assert.Equal("Japanese → English", Value(page, "profile-name"));
            Assert.False(Disabled(page, "save-profile"), "Save is disabled with a suggested name and both languages.");
            Fits("suggested");

            // By keys: Swap is reached by Tab from the first list and pressed by Enter; the untouched name follows the pair.
            page.Evaluate<bool>("(document.getElementById('profile-user-language').focus(), true)");
            page.Key("Tab", 9);
            Assert.Equal("swap-profile-languages", FocusedId(page));
            page.KeyWithText("Enter", 13, "\r");
            Assert.Equal(["en", "ja"], Pair(page));
            Assert.Equal("English → Japanese", Value(page, "profile-name"));
            Assert.Equal("swap-profile-languages", FocusedId(page));

            // Korean, which the selected engine lacks, swaps like any other and the line under the pickers still names it (G4).
            Pick(page, "profile-user-language", "k");
            Assert.Equal("Korean → Japanese", Value(page, "profile-name"));
            page.ClickId("swap-profile-languages");
            Assert.Equal(["ja", "ko"], Pair(page));
            Assert.Equal("Japanese → Korean", Value(page, "profile-name"));
            Assert.Contains("Korean", page.TextOf("profile-engine-note"), StringComparison.Ordinal);

            // The same language twice only re-voices (G17): Swap has nothing to swap, and the translation helpers step aside.
            Pick(page, "profile-call-language", "j");
            Assert.True(Disabled(page, "swap-profile-languages"), "Swap is enabled with the same language twice.");
            Assert.Equal("Japanese → Japanese", Value(page, "profile-name"));
            Assert.Equal("It only re-voices: Incoming is shown, not voiced.", page.TextOf("profile-language-note"));
            Assert.Equal(["hidden", "hidden"], Visibility(page));
            Fits("same language");
            Pick(page, "profile-call-language", "e");
            Assert.Equal(["visible", "visible"], Visibility(page));
            Assert.Equal("Japanese → English", Value(page, "profile-name"));

            // A name the user writes stays through picks and swaps, until they empty it, even one that reads as the suggestion.
            page.ClickId("profile-name");
            page.Key("a", 65, control: true);
            page.TypeText("Japanese → English");
            page.ClickId("swap-profile-languages");
            Assert.Equal("Japanese → English", Value(page, "profile-name"));
            page.ClickId("swap-profile-languages");
            page.ClickId("profile-name");
            page.Key("a", 65, control: true);
            page.TypeText("Tokyo friends");
            page.ClickId("swap-profile-languages");
            Pick(page, "profile-user-language", "m");
            Assert.Equal(["zh", "ja"], Pair(page));
            Assert.Equal("Tokyo friends", Value(page, "profile-name"));
            page.ClickId("profile-name");
            page.Key("a", 65, control: true);
            page.Key("Backspace", 8);
            page.ClickId("swap-profile-languages");
            Assert.Equal("Japanese → Mandarin Chinese", Value(page, "profile-name"));
            Fits("swapped");
            Assert.True(page.Evaluate<bool>("selectWhole('profile-user-language') && selectWhole('profile-call-language')"), "A language name is cut.");

            page.ClickId("save-profile");
            return (faults, intent: LastIntent(page, "create-profile"));
        });

        Assert.True(result.faults.Count == 0, string.Join("\n", result.faults));
        Assert.Equal("Japanese → Mandarin Chinese", (string?)result.intent["name"]);
        Assert.Equal("ja", (string?)result.intent["userLanguage"]);
        Assert.Equal("zh", (string?)result.intent["callLanguage"]);
    }

    [Fact]
    public void Edit_and_Duplicate_keep_their_names_when_their_languages_are_swapped()
    {
        using var app = App(ThemeChoice.Dark, TextSize.Standard, withSaved: true);

        var result = OperateAtCssViewport(1280, 800, Open(app, docked: false, Click("nav-profiles"), Click("edit-profile-0")), Inspection, page =>
        {
            Assert.Equal(["zh", "en"], Pair(page));
            page.ClickId("swap-profile-languages");
            Assert.Equal(["en", "zh"], Pair(page));
            var edited = Value(page, "profile-name");
            Assert.False(Disabled(page, "save-profile"), "A swapped edit leaves Save disabled.");
            page.ClickId("cancel-profile-edit");
            Assert.True(page.Evaluate<bool>("document.getElementById('profile-editor').hidden"), "Cancel asked about the swapped edit.");

            page.ClickId("profile-more-0");
            page.ClickId("duplicate-profile-0");
            page.ClickId("swap-profile-languages");
            Pick(page, "profile-call-language", "j");
            var duplicate = Value(page, "profile-name");
            var pair = Pair(page);

            // Emptied, a duplicate's name stays the user's to write: only a new profile's name is suggested.
            page.ClickId("profile-name");
            page.Key("a", 65, control: true);
            page.Key("Backspace", 8);
            page.ClickId("swap-profile-languages");
            return (edited, duplicate, pair, emptied: Value(page, "profile-name"));
        });

        Assert.Equal(Saved, result.edited);
        Assert.Equal(Saved + " (copy)", result.duplicate);
        Assert.Equal(["en", "ja"], result.pair);
        Assert.Equal("", result.emptied);
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Starter_examples_fill_an_empty_context_and_Names_and_terms_adds_lines_by_Enter_and_by_pointer_without_saving(
        int width, int height, ThemeChoice theme)
    {
        using var app = App(theme, TextSize.Standard, withSaved: false);

        var result = OperateAtCssViewport(width, height, Open(app, docked: false, Click("nav-profiles"), Click("new-profile")), Inspection, page =>
        {
            var faults = new List<string>();
            void Fits(string when) => faults.AddRange(page.Evaluate<List<string>>("helperFaults()").Select(fault => when + ": " + fault));
            // Examples wait for a pair that translates.
            Assert.Equal(["hidden", "visible"], Visibility(page));
            Pick(page, "profile-user-language", "j");
            Assert.Equal(["hidden", "visible"], Visibility(page));
            Pick(page, "profile-call-language", "e");
            Assert.Equal(["visible", "visible"], Visibility(page));
            Assert.Equal(["Gaming call", "Work meeting", "Casual chat", "Practice"], page.Evaluate<List<string>>(
                "[...document.querySelectorAll('#profile-context-starters button')].map((button) => button.textContent)"));
            Assert.Equal("Examples:", page.TextOf("profile-context-starters-label"));
            Fits("empty");

            page.ClickId("profile-starter-gaming");
            var starter = Value(page, "profile-context");
            Assert.DoesNotContain("\n", starter, StringComparison.Ordinal);
            Assert.StartsWith("We are playing an online game together.", starter, StringComparison.Ordinal);
            Assert.Equal("profile-context", FocusedId(page));
            Assert.Equal(["hidden", "visible"], Visibility(page));
            Fits("started");
            page.TypeText(" We play on weekends.");
            Assert.EndsWith("We play on weekends.", Value(page, "profile-context"), StringComparison.Ordinal);

            Assert.True(Disabled(page, "add-profile-term"), "Add is enabled with no name.");
            page.ClickId("profile-term-heard");
            page.TypeText("   ");
            Assert.True(Disabled(page, "add-profile-term"), "Add is enabled with a blank name.");
            var posted = page.Intents().Length;
            page.KeyWithText("Enter", 13, "\r");
            page.Key("a", 65, control: true);
            page.TypeText("ミカ");
            page.Key("Tab", 9);
            Assert.Equal("profile-term-as", FocusedId(page));
            page.TypeText("Captain M");
            page.KeyWithText("Enter", 13, "\r");
            var afterEnter = Value(page, "profile-context");
            Assert.Equal(["", ""], [Value(page, "profile-term-heard"), Value(page, "profile-term-as")]);
            Assert.Equal("profile-term-heard", FocusedId(page));

            page.TypeText("Kenji");
            page.ClickId("add-profile-term");
            Fits("added");
            var open = !page.Evaluate<bool>("document.getElementById('profile-editor').hidden");
            return (faults, afterEnter, context: Value(page, "profile-context"), open, posted, postedNow: page.Intents().Length,
                saveEnabled: !Disabled(page, "save-profile"));
        });

        Assert.True(result.faults.Count == 0, string.Join("\n", result.faults));
        Assert.True(result.open, "Enter or Add closed the editor.");
        Assert.Equal(result.posted, result.postedNow);
        Assert.EndsWith(" We play on weekends.\nNames & terms:\n- ミカ → Captain M", result.afterEnter, StringComparison.Ordinal);
        Assert.Equal(result.afterEnter + "\n- Kenji (keep exact name)", result.context);
        Assert.True(result.saveEnabled);
    }

    // 1,962 units leave room for exactly the 38 a first term line with an emoji takes; 1,963 do not, though by code points
    // the line would fit.
    [Theory]
    [InlineData(1962, true)]
    [InlineData(1963, false)]
    public void Names_and_terms_counts_UTF_16_units_and_adds_nothing_past_the_context_limit(int before, bool fits)
    {
        using var app = App(ThemeChoice.Light, TextSize.Standard, withSaved: false);

        var result = OperateAtCssViewport(800, 580, Open(app, docked: false, Click("nav-profiles"), Click("new-profile")), Inspection, page =>
        {
            Pick(page, "profile-user-language", "j");
            Pick(page, "profile-call-language", "e");
            page.ClickId("profile-context");
            page.TypeText(new string('x', before));
            page.ClickId("profile-term-heard");
            page.TypeText("😀");
            var enabled = !Disabled(page, "add-profile-term");
            var title = page.Evaluate<string>("document.getElementById('add-profile-term').title");
            var posted = page.Intents().Length;
            page.KeyWithText("Enter", 13, "\r");
            return (enabled, title, context: Value(page, "profile-context"), heard: Value(page, "profile-term-heard"),
                limit: page.TextOf("profile-context-limit"), saveEnabled: !Disabled(page, "save-profile"), posted, postedNow: page.Intents().Length,
                open: !page.Evaluate<bool>("document.getElementById('profile-editor').hidden"));
        });

        Assert.True(result.open);
        Assert.Equal(result.posted, result.postedNow);
        Assert.Equal(fits, result.enabled);
        if (fits)
        {
            Assert.Equal(new string('x', before) + "\nNames & terms:\n- 😀 (keep exact name)", result.context);
            Assert.Equal(2000, result.context.Length);
            Assert.Equal("2,000 / 2,000 characters", result.limit);
            Assert.True(result.saveEnabled);
            Assert.Equal("", result.heard);
        }
        else
        {
            Assert.Equal(new string('x', before), result.context);
            Assert.Equal("😀", result.heard);
            Assert.Equal("This line would take the context past its 2,000 characters.", result.title);
        }
    }

    [Fact]
    public void A_term_added_to_a_saved_context_with_Windows_line_breaks_saves_and_text_left_in_the_term_boxes_is_not_a_change()
    {
        using var app = App(ThemeChoice.Dark, TextSize.Standard, withSaved: true);

        var result = OperateAtCssViewport(1280, 800, Open(app, docked: false, Click("profile-chip"), Click("profile-menu-edit")), Inspection, page =>
        {
            // Words left in the boxes are no change: Save waits, Escape and Cancel close without asking, reopening empties them.
            page.ClickId("profile-term-heard");
            page.TypeText("Zed");
            var unchangedSave = Disabled(page, "save-profile");
            page.Key("Escape", 27);
            var closedByEscape = page.Evaluate<bool>("document.getElementById('profile-editor').hidden");
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            var reopened = Value(page, "profile-term-heard");
            page.ClickId("profile-term-heard");
            page.TypeText("Zed");
            page.ClickId("cancel-profile-edit");
            var closedByCancel = page.Evaluate<bool>("document.getElementById('profile-editor').hidden");

            // Added, the line is a change: Escape asks, Keep editing keeps it, and Save sends it whole.
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            page.ClickId("profile-term-heard");
            page.TypeText("ミカ");
            page.ClickId("profile-term-as");
            page.TypeText("Captain M");
            page.ClickId("add-profile-term");
            page.Key("Escape", 27);
            var asked = !page.Evaluate<bool>("document.getElementById('profile-discard').hidden");
            page.ClickId("keep-profile-draft");
            page.ClickId("save-profile");
            var pendingDisabled = page.Evaluate<List<string>>(
                "['swap-profile-languages', 'profile-starter-gaming', 'profile-term-heard', 'profile-term-as', 'add-profile-term']"
                + ".filter((id) => !document.getElementById(id).disabled)");
            return (unchangedSave, closedByEscape, reopened, closedByCancel, asked, pendingDisabled, intent: LastIntent(page, "edit-profile"));
        });

        Assert.True(result.unchangedSave, "Text in the term boxes enabled Save on an unchanged edit.");
        Assert.True(result.closedByEscape, "Escape asked about text left in the term boxes.");
        Assert.Equal("", result.reopened);
        Assert.True(result.closedByCancel);
        Assert.True(result.asked, "Escape dropped an added term unasked.");
        Assert.Empty(result.pendingDisabled);
        Assert.Equal("Line one\nLine two\nNames & terms:\n- ミカ → Captain M", (string?)result.intent["context"]);
        Assert.Equal(Saved, (string?)result.intent["name"]);
    }

    // The section stands near the top of a long context: the box scrolls toward the added line, not to the context's end.
    [Fact]
    public void A_term_added_to_a_Names_and_terms_section_above_later_paragraphs_is_scrolled_toward()
    {
        var later = string.Join("\n", Enumerable.Range(1, 30).Select(line => $"Line {line}: we talk about the quarterly plan."));
        using var app = App(ThemeChoice.Dark, TextSize.Standard, withSaved: true, savedContext: "Names & terms:\n- Mika → Captain M\n" + later);

        var result = OperateAtCssViewport(533, 387, Open(app, docked: false, Click("profile-chip"), Click("profile-menu-edit")), Inspection, page =>
        {
            page.ClickId("profile-term-heard");
            page.TypeText("Kenji");
            page.KeyWithText("Enter", 13, "\r");
            return page.Evaluate<double[]>("(() => { const box = document.getElementById('profile-context');"
                + " return [box.scrollTop, box.scrollHeight - box.clientHeight, box.value.indexOf('- Kenji'), box.value.length]; })()");
        });

        Assert.Equal(34, result[2]);
        Assert.True(result[1] > 0, "The context does not scroll.");
        Assert.True(result[0] < result[1] / 4, $"The box scrolled to {result[0]} of {result[1]}, away from the added line.");
    }

    [Fact]
    public void Mid_call_Edit_still_opens_on_the_context_with_the_helpers_below_it()
    {
        using var app = App(ThemeChoice.Light, TextSize.Standard, withSaved: true);

        var result = OperateAtCssViewport(800, 580, Open(app, docked: true, Click("profile-chip"), Click("profile-menu-edit")), Inspection, page =>
            (focused: FocusedId(page),
                caretAtEnd: page.Evaluate<bool>("(() => { const box = document.getElementById('profile-context'); return box.selectionStart === box.value.length; })()"),
                faults: page.Evaluate<List<string>>("helperFaults()")));

        Assert.Equal("profile-context", result.focused);
        Assert.True(result.caretAtEnd);
        Assert.True(result.faults.Count == 0, string.Join("\n", result.faults));
    }

    private static AppRig App(ThemeChoice theme, TextSize textSize, bool withSaved, string savedContext = "Line one\r\nLine two")
    {
        var app = new AppRig();
        try
        {
            app.Gemini.SetLanguages(Enum.GetValues<Language>());
            app.Gemini.SetReady(true);
            app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
            Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
            Assert.True(app.Settings.ChooseTextSize(textSize).IsSaved);
            foreach (var existing in app.Settings.Current.Profiles)
            {
                Assert.True(app.Settings.DeleteProfile(existing.Id).IsSaved);
            }

            if (withSaved)
            {
                var created = app.Settings.CreateProfile(Saved, Language.MandarinChinese, Language.English, savedContext);
                Assert.True(created.IsSaved);
                Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
            }

            app.PageLoaded();
            app.Settle();
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    // The app's messages so far delivered to the page, translating with the transcript docked beside or below when asked.
    private static PageStep[] Open(AppRig app, bool docked, params PageStep[] then)
    {
        if (docked)
        {
            Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
            app.Settle();
        }

        List<PageStep> steps = [.. app.Sent.Select(Deliver)];
        if (docked)
        {
            steps.Add(Deliver(WindowMessages.Entry(new TranscriptEntry(1, 1, Direction.Outgoing, "次は左です。", "Take the next left.",
                UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(220)))));
        }

        return [.. steps, .. then];
    }

    // A language chosen as a keyboard chooses one in a closed list: focus, then the arrow keys to the first whose name
    // starts with the letter.
    private static void Pick(PointerSession page, string id, string letter)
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

    private static string[] Pair(PointerSession page) => page.Evaluate<string[]>(
        "['profile-user-language', 'profile-call-language'].map((id) => document.getElementById(id).value)");

    private static string Value(PointerSession page, string id) =>
        page.Evaluate<string>("document.getElementById(" + JsonSerializer.Serialize(id) + ").value");

    private static bool Disabled(PointerSession page, string id) =>
        page.Evaluate<bool>("document.getElementById(" + JsonSerializer.Serialize(id) + ").disabled");

    private static string[] Visibility(PointerSession page) => page.Evaluate<string[]>(
        "['profile-context-starters', 'profile-terms'].map((id) => getComputedStyle(document.getElementById(id)).visibility)");

    private static string FocusedId(PointerSession page) => page.Evaluate<string>("document.activeElement?.id ?? ''");

    private static JsonNode LastIntent(PointerSession page, string name) =>
        page.Intents().Select(text => JsonNode.Parse(text)!).Last(intent => (string?)intent["name"] == name)["arguments"]!;

    /// <summary>
    /// <c>helperFaults()</c>: sideways overflow of the page or the dialog; the name not on its own row above one row of
    /// languages with Swap between them (while the dialog is wide enough for two lists); the same-language note off the
    /// context hint's line; a shown helper control leaving the dialog, cut, or missed by a hit at its centre once scrolled
    /// into the dialog's view; Save moved since the last call or missed by a hit. <c>selectWhole(id)</c>: the chosen
    /// language shows whole in its list box.
    /// </summary>
    private const string Inspection = """
        function selectWhole(id) {
          const select = document.getElementById(id);
          const style = getComputedStyle(select);
          const canvas = selectWhole.canvas || (selectWhole.canvas = document.createElement('canvas'));
          const context = canvas.getContext('2d');
          context.font = style.font;
          const room = select.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - 20;
          return context.measureText(select.options[select.selectedIndex].text).width <= room;
        }
        function helperFaults() {
          const faults = [];
          const tolerance = 1;
          const rect = (id) => document.getElementById(id).getBoundingClientRect();
          const main = document.querySelector('main');
          if (main.scrollWidth > main.clientWidth + tolerance) faults.push('main scrolls sideways');
          const editor = document.getElementById('profile-editor');
          const body = editor.querySelector('.dialog-body');
          if (body.scrollWidth > body.clientWidth + tolerance) faults.push('the dialog overflows sideways by ' + (body.scrollWidth - body.clientWidth));
          const [name, yours, swap, theirs] = ['profile-name', 'profile-user-language', 'swap-profile-languages', 'profile-call-language'].map(rect);
          if (name.bottom > yours.top + tolerance) faults.push('the name is not above the languages');
          if (editor.getBoundingClientRect().width >= 360) {
            if (Math.abs(yours.top - theirs.top) >= 1) faults.push('the languages are not on one row');
            if (!(yours.right <= swap.left + tolerance && swap.right <= theirs.left + tolerance)) faults.push('Swap is not between the languages');
            if (swap.bottom > yours.bottom + tolerance || swap.top < yours.top - tolerance) faults.push('Swap leaves the languages row');
          }
          if (Math.abs(rect('profile-language-note').top - rect('profile-context-hint').top) >= 1) faults.push('the language note takes a row of its own');
          const bodyBox = body.getBoundingClientRect();
          const parts = [...editor.querySelectorAll('#swap-profile-languages, #profile-context-starters :is(span, button), #profile-terms :is(.field-label, input, button)')]
            .filter((part) => getComputedStyle(part).visibility === 'visible');
          for (const part of parts) {
            const box = part.getBoundingClientRect();
            if (box.left < bodyBox.left - tolerance || box.right > bodyBox.right + tolerance) faults.push(part.id + ' leaves the dialog');
            if (part.tagName !== 'INPUT' && part.scrollWidth > part.clientWidth + tolerance) faults.push((part.id || part.textContent) + ' is cut');
            const top = body.scrollTop;
            part.scrollIntoView({ block: 'nearest', container: 'nearest' });
            const shown = part.getBoundingClientRect();
            const hit = document.elementFromPoint(shown.left + shown.width / 2, shown.top + shown.height / 2);
            if (!part.contains(hit)) faults.push((part.id || part.textContent) + ' is covered by ' + (hit ? hit.id || hit.className : 'nothing'));
            body.scrollTop = top;
          }
          const save = document.getElementById('save-profile');
          const box = save.getBoundingClientRect();
          if (window.savedSave && (Math.abs(box.top - window.savedSave.top) >= 1 || Math.abs(box.left - window.savedSave.left) >= 1))
            faults.push('Save moved from ' + JSON.stringify(window.savedSave) + ' to ' + JSON.stringify({ top: box.top, left: box.left }));
          window.savedSave = { top: box.top, left: box.left };
          const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
          if (!save.contains(hit)) faults.push('a hit at Save returns ' + (hit ? hit.id || hit.className : 'nothing'));
          return faults;
        }
        """;
}
