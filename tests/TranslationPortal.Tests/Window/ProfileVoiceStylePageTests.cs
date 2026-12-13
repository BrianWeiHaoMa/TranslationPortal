using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The profile editor's Voice style field (G16, L6): below the context, with its limit shown and nothing typed past it,
/// reached and operated by real pointer and key input, kept by the changed-draft question, carried by a duplicate, and
/// said on the profile's row. Through the page's files in headless Edge, the composed app supplying the view, with
/// Gemini's eighteen languages offered.
/// </summary>
public sealed class ProfileVoiceStylePageTests
{
    private const string Style = "calm and friendly";

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark, TextSize.Standard, false)]
    [InlineData(800, 580, ThemeChoice.Light, TextSize.Standard, false)]
    [InlineData(800, 580, ThemeChoice.Dark, TextSize.Standard, true)]
    // At 150 % the window zooms the page: 1280 × 800 and 800 × 580 windows give these CSS viewports.
    [InlineData(853, 533, ThemeChoice.Light, TextSize.Largest, false)]
    [InlineData(533, 387, ThemeChoice.Dark, TextSize.Largest, true)]
    [InlineData(533, 387, ThemeChoice.Light, TextSize.Largest, false)]
    public void A_style_only_edit_is_typed_to_its_limit_by_keyboard_and_saved_by_pointer_with_the_field_in_reach(
        int width, int height, ThemeChoice theme, TextSize textSize, bool translating)
    {
        var steps = App(theme, textSize, translating);
        var result = OperateAtCssViewport(width, height, steps, Inspection, page =>
        {
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-editor').hidden"));
            Assert.Equal(Style, page.Evaluate<string>("document.getElementById('profile-voice-style').value"));
            Assert.Equal("17 / 100 characters", page.TextOf("profile-voice-style-limit"));
            Assert.True(page.Evaluate<bool>("document.getElementById('save-profile').disabled"), "Save is enabled before any change.");
            var faults = new List<string>();
            faults.AddRange(page.Evaluate<List<string>>("styleFaults()").Select(fault => "opened: " + fault));

            // Tab reaches the field from wherever the editor put the focus, and the browser brings it into view.
            for (var press = 0; press < 8 && page.Evaluate<string>("document.activeElement.id") != "profile-voice-style"; press++)
            {
                page.Key("Tab", 9);
            }

            Assert.Equal("profile-voice-style", page.Evaluate<string>("document.activeElement.id"));
            faults.AddRange(page.Evaluate<List<string>>("styleFaults()").Select(fault => "focused: " + fault));
            faults.AddRange(page.Evaluate<List<string>>("wholeInBody('profile-voice-style')"));
            faults.AddRange(page.Evaluate<List<string>>("wholeInBody('profile-voice-style-limit')"));
            faults.AddRange(page.Evaluate<List<string>>("hitFaults('profile-voice-style-limit')"));
            faults.AddRange(page.Evaluate<List<string>>("hitFaults('profile-voice-style')"));

            // Select all and type over it, past the limit: the field keeps 100 characters and says so.
            page.Key("a", 65, control: true);
            page.TypeText(new string('w', 105));
            Assert.Equal(new string('w', 100), page.Evaluate<string>("document.getElementById('profile-voice-style').value"));
            Assert.Equal("100 / 100 characters", page.TextOf("profile-voice-style-limit"));
            Assert.True(page.Evaluate<bool>("document.getElementById('profile-voice-style-limit').classList.contains('is-full')"));
            page.Key("Backspace", 8);
            page.KeyWithText("z", 90, "z");
            faults.AddRange(page.Evaluate<List<string>>("styleFaults()").Select(fault => "typed: " + fault));
            Assert.False(page.Evaluate<bool>("document.getElementById('save-profile').disabled"), "A style-only edit leaves Save disabled.");
            faults.AddRange(page.Evaluate<List<string>>("hitFaults('save-profile')"));
            page.ClickId("save-profile");
            return (faults, intents: page.Intents());
        });

        Assert.True(result.faults.Count == 0, string.Join("\n", result.faults));
        var saved = JsonNode.Parse(result.intents.Last())!;
        Assert.Equal("edit-profile", (string?)saved["name"]);
        Assert.Equal(new string('w', 99) + "z", (string?)saved["arguments"]!["voiceStyle"]);
        Assert.Equal("Work calls", (string?)saved["arguments"]!["name"]);
    }

    [Fact]
    public void An_unsaved_style_asks_before_Escape_or_leaving_the_view_drops_it_and_Keep_editing_keeps_it()
    {
        var result = OperateAtCssViewport(1280, 800, App(ThemeChoice.Dark, TextSize.Standard, translating: false), Inspection, page =>
        {
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            page.ClickId("profile-voice-style");
            page.Key("End", 35);
            page.TypeText(", a little slow");

            page.Key("Escape", 27);
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-discard').hidden"), "Escape dropped the style unasked.");
            Assert.Equal("keep-profile-draft", page.Evaluate<string>("document.activeElement.id"));
            // Escape on the question keeps editing, and the focus returns to the field.
            page.Key("Escape", 27);
            Assert.True(page.Evaluate<bool>("document.getElementById('profile-discard').hidden"));
            Assert.Equal("profile-voice-style", page.Evaluate<string>("document.activeElement.id"));
            Assert.Equal(Style + ", a little slow", page.Evaluate<string>("document.getElementById('profile-voice-style').value"));

            // A press that would leave the view asks too; Keep editing keeps the draft where it was.
            page.ClickId("nav-general");
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-discard').hidden"), "Leaving the view dropped the style unasked.");
            page.ClickId("keep-profile-draft");
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-editor').hidden"));
            Assert.Equal(Style + ", a little slow", page.Evaluate<string>("document.getElementById('profile-voice-style').value"));

            page.Key("Escape", 27);
            page.ClickId("discard-profile-draft");
            Assert.True(page.Evaluate<bool>("document.getElementById('profile-editor').hidden"));
            var dropped = page.Intents();

            // Opened again, the editor shows the saved style, not the dropped one.
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            return (dropped, value: page.Evaluate<string>("document.getElementById('profile-voice-style').value"));
        });

        Assert.Empty(result.dropped);
        Assert.Equal(Style, result.value);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(533, 387)]
    public void A_style_clicked_into_shows_its_limit_and_cleared_by_keyboard_is_saved_as_none(int width, int height)
    {
        var result = OperateAtCssViewport(width, height, App(ThemeChoice.Dark, TextSize.Largest, translating: true), Inspection, page =>
        {
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");
            page.ClickId("profile-voice-style");
            var faults = page.Evaluate<List<string>>("wholeInBody('profile-voice-style')");
            faults.AddRange(page.Evaluate<List<string>>("wholeInBody('profile-voice-style-limit')"));
            faults.AddRange(page.Evaluate<List<string>>("hitFaults('profile-voice-style-limit')"));
            page.Key("a", 65, control: true);
            page.Key("Backspace", 8);
            Assert.Equal("0 / 100 characters", page.TextOf("profile-voice-style-limit"));
            Assert.False(page.Evaluate<bool>("document.getElementById('save-profile').disabled"), "Clearing the style leaves Save disabled.");
            page.ClickId("save-profile");
            return (faults, intents: page.Intents());
        });

        Assert.True(result.faults.Count == 0, string.Join("\n", result.faults));
        var saved = JsonNode.Parse(result.intents.Last())!;
        Assert.Equal("edit-profile", (string?)saved["name"]);
        Assert.Equal("", (string?)saved["arguments"]!["voiceStyle"]);
    }

    [Fact]
    public void A_duplicate_opens_with_its_sources_style_and_saves_it_after_the_source()
    {
        var result = OperateAtCssViewport(1280, 800, App(ThemeChoice.Light, TextSize.Standard, translating: false), Inspection, page =>
        {
            page.ClickId("nav-profiles");
            page.ClickId("profile-more-0");
            page.ClickId("duplicate-profile-0");
            Assert.Equal(Style, page.Evaluate<string>("document.getElementById('profile-voice-style').value"));
            Assert.Equal("Work calls (copy)", page.Evaluate<string>("document.getElementById('profile-name').value"));
            page.ClickId("save-profile");
            return page.Intents();
        });

        var created = JsonNode.Parse(result.Last())!;
        Assert.Equal("create-profile", (string?)created["name"]);
        Assert.Equal(Style, (string?)created["arguments"]!["voiceStyle"]);
        Assert.NotNull((string?)created["arguments"]!["afterId"]);
    }

    [Fact]
    public void A_new_profile_is_made_with_a_style_from_the_pointer_and_keyboard_among_eighteen_languages()
    {
        var result = OperateAtCssViewport(800, 580, App(ThemeChoice.Dark, TextSize.Standard, translating: false), Inspection, page =>
        {
            page.ClickId("nav-profiles");
            page.ClickId("new-profile");
            Assert.Equal(18, page.Evaluate<int>("document.querySelectorAll('#profile-call-language option:not([value=\"\"])').length"));
            Assert.Equal("", page.Evaluate<string>("document.getElementById('profile-voice-style').value"));
            Assert.Equal("0 / 100 characters", page.TextOf("profile-voice-style-limit"));
            page.TypeText("Cantonese chat");
            page.Evaluate<bool>("(() => { for (const [id, value] of [['profile-user-language', 'en'], ['profile-call-language', 'yue']]) { const select = document.getElementById(id); select.value = value; select.dispatchEvent(new Event('change', { bubbles: true })); } return true; })()");
            page.ClickId("profile-voice-style");
            page.TypeText("cheerful");
            var faults = page.Evaluate<List<string>>("styleFaults()");
            page.KeyWithText("Enter", 13, "\r");
            return (faults, intents: page.Intents());
        });

        Assert.True(result.faults.Count == 0, string.Join("\n", result.faults));
        var created = JsonNode.Parse(result.intents.Last())!;
        Assert.Equal("create-profile", (string?)created["name"]);
        Assert.Equal("cheerful", (string?)created["arguments"]!["voiceStyle"]);
        Assert.Equal("yue", (string?)created["arguments"]!["callLanguage"]);
    }

    [Fact]
    public void A_profiles_row_says_its_style_and_its_deletion_names_it_while_a_profile_without_one_reads_as_before()
    {
        var result = OperateAtCssViewport(1280, 800, App(ThemeChoice.Dark, TextSize.Standard, translating: false, plain: true), Inspection, page =>
        {
            page.ClickId("nav-profiles");
            var previews = page.Evaluate<List<string>>("[...document.querySelectorAll('#profiles-view .list-row')].map((row) => [...row.querySelectorAll('.preview')].map((each) => each.textContent).join(' | '))");
            var overflow = page.Evaluate<bool>("[...document.querySelectorAll('#profiles-view .list-row .preview')].every((each) => getComputedStyle(each).textOverflow === 'ellipsis' && each.getBoundingClientRect().right <= each.closest('.list-row').getBoundingClientRect().right + 1)");
            page.ClickId("profile-more-0");
            page.ClickId("delete-profile-0");
            var styled = page.TextOf("delete-profile-name");
            page.ClickId("cancel-profile-deletion");
            page.ClickId("profile-more-1");
            page.ClickId("delete-profile-1");
            return (previews, overflow, styled, plain: page.TextOf("delete-profile-name"));
        });

        Assert.Equal(["We talk about the quarterly plan. | Voice style: " + Style, ""], result.previews);
        Assert.True(result.overflow, "A preview overflows its row.");
        Assert.StartsWith("This removes “Work calls”, including its languages, context and voice style.", result.styled, StringComparison.Ordinal);
        Assert.Equal("This removes “Plain”, including its languages and context.", result.plain);
    }

    private static PageStep[] App(ThemeChoice theme, TextSize textSize, bool translating, bool plain = false)
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.ChooseTextSize(textSize).IsSaved);
        foreach (var existing in app.Settings.Current.Profiles)
        {
            Assert.True(app.Settings.DeleteProfile(existing.Id).IsSaved);
        }

        var created = app.Settings.CreateProfile("Work calls", Language.MandarinChinese, Language.English, "We talk about the quarterly plan.", voiceStyle: Style);
        Assert.True(created.IsSaved);
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        if (plain)
        {
            Assert.True(app.Settings.CreateProfile("Plain", Language.Japanese, Language.English, "").IsSaved);
        }

        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    /// <summary>
    /// <c>styleFaults()</c>: the Voice style field, its hint and its limit each neither in view nor reachable by the
    /// dialog's scroll, the field not below the context's limit, the hint and limit overlapping, and any sideways overflow
    /// of the dialog or the page. <c>hitFaults(id)</c>: a hit test at the control's centre that misses it.
    /// </summary>
    private const string Inspection = """
        function styleFaults() {
          const faults = [];
          const body = document.querySelector('#profile-editor .dialog-body');
          const scrolls = ['auto', 'scroll'].includes(getComputedStyle(body).overflowY);
          const bodyBox = body.getBoundingClientRect();
          for (const id of ['profile-voice-style', 'profile-voice-style-hint', 'profile-voice-style-limit']) {
            const part = document.getElementById(id);
            if (!part || !part.getClientRects().length) { faults.push(id + ' is not shown'); continue; }
            const box = part.getBoundingClientRect();
            const inView = box.top >= bodyBox.top - 1 && box.bottom <= bodyBox.bottom + 1 && box.left >= bodyBox.left - 1 && box.right <= bodyBox.right + 1;
            const reachable = body.contains(part) && scrolls && box.left >= bodyBox.left - 1 && box.right <= bodyBox.right + 1;
            if (!inView && !reachable) faults.push(id + ' is out of reach');
          }
          const field = document.getElementById('profile-voice-style').getBoundingClientRect();
          if (field.top < document.getElementById('profile-context-limit').getBoundingClientRect().bottom - 1) faults.push('the field is not below the context');
          const hint = document.getElementById('profile-voice-style-hint').getBoundingClientRect();
          const limit = document.getElementById('profile-voice-style-limit').getBoundingClientRect();
          if (hint.right > limit.left + 1 && hint.left < limit.right - 1 && hint.bottom > limit.top + 1 && hint.top < limit.bottom - 1) faults.push('the hint and the limit overlap');
          if (body.scrollWidth > body.clientWidth + 1) faults.push('the dialog overflows sideways by ' + (body.scrollWidth - body.clientWidth));
          const main = document.querySelector('main');
          if (main.scrollWidth > main.clientWidth + 1) faults.push('the page overflows sideways');
          return faults;
        }
        function wholeInBody(id) {
          const body = document.querySelector('#profile-editor .dialog-body').getBoundingClientRect();
          const box = document.getElementById(id).getBoundingClientRect();
          return box.top >= body.top - 1 && box.bottom <= body.bottom + 1 ? [] : [id + ' focused shows ' + Math.round(box.top) + '-' + Math.round(box.bottom) + ' in a body of ' + Math.round(body.top) + '-' + Math.round(body.bottom)];
        }
        function hitFaults(id) {
          const control = document.getElementById(id);
          const box = control.getBoundingClientRect();
          const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
          return hit === control || control.contains(hit) ? [] : ['a hit at ' + id + ' returns ' + (hit ? hit.id || hit.className : 'nothing')];
        }
        """;
}
