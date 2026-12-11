using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Voices view one language at a time: the switcher puts the governing profiles' languages first, each by the role
/// it plays (G16; a same-language incoming profile is shown, never voiced, G13), and opens on the language the call hears
/// you in; the local engine's voices by readable name over accent or gender (P3) in tiles of one height with the chosen
/// one marked by words (G7); Used now's lines open their language; and each card says what its samples say (G29).
/// </summary>
public sealed class VoicesSwitcherPageTests
{
    private static readonly string[] English = [.. LocalVoices.Of(Language.English)];
    private static readonly string[] Japanese = [.. LocalVoices.Of(Language.Japanese)];
    private static readonly string[] Mandarin = [.. LocalVoices.Of(Language.MandarinChinese)];

    [Fact]
    public void One_profile_puts_the_call_language_first_and_opens_on_it()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"),
            Inspect(new { check = "switcher", expected = "en|the call hears you;ja|you hear the call;zh|" })], Inspection);

        Assert.False(page.IsHidden("voices-en"));
        Assert.True(page.IsHidden("voices-ja"));
        Assert.True(page.IsHidden("voices-zh"));
        Assert.Equal("Japanese · ja-voice-1", VoicesPage.WordsOf(page, "voices-used-incoming"));
    }

    [Fact]
    public void A_separate_incoming_profile_gives_its_own_language_the_role_of_what_you_hear()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var incoming = app.Settings.CreateProfile("Mandarin Call", Language.MandarinChinese, Language.English, "Friends");
        Assert.True(app.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        app.Settle();
        app.PageLoaded();

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"),
            Inspect(new { check = "switcher", expected = "en|the call hears you;zh|you hear the call;ja|" })], Inspection);

    }

    [Fact]
    public void A_language_both_directions_voice_says_so()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var incoming = app.Settings.CreateProfile("English Listener", Language.English, Language.MandarinChinese, "Friends");
        Assert.True(app.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        app.Settle();
        app.PageLoaded();

        RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"),
            Inspect(new { check = "switcher", expected = "en|both directions;ja|;zh|" })], Inspection);
    }

    [Fact]
    public void A_same_language_profile_gives_no_language_the_role_of_what_you_hear()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var profile = app.Settings.Current.SelectedProfile!;
        Assert.True(app.Settings.EditProfile(profile.Id, profile.Name, Language.Japanese, Language.Japanese, profile.Context).IsSaved);
        app.Settle();
        app.PageLoaded();

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"),
            Inspect(new { check = "switcher", expected = "ja|the call hears you;en|;zh|" })], Inspection);

        Assert.False(page.IsHidden("voices-ja"));
        Assert.Equal("Japanese · ja-voice-1", VoicesPage.WordsOf(page, "voices-used-outgoing"));
        Assert.Equal("Not voiced · shown in the transcript", VoicesPage.WordsOf(page, "voices-used-incoming"));
    }

    [Fact]
    public void Without_a_profile_the_languages_keep_the_engines_order_without_roles()
    {
        using var app = new AppRig();
        app.Local.SetReady(true);
        app.PageLoaded();

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"),
            Inspect(new { check = "switcher", expected = "en|;ja|;zh|" })], Inspection);

        Assert.False(page.IsHidden("voices-en"));
        Assert.Equal("No profile selected", VoicesPage.WordsOf(page, "voices-used-outgoing"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void The_local_voices_show_readable_names_in_tiles_of_one_height_and_keep_their_own_names_on_the_wire(int width, int height)
    {
        using var app = new AppRig(local: new ScriptedEngine(EngineName.Local)
        {
            NamedVoices = new Dictionary<Language, IReadOnlyList<string>>
            {
                [Language.English] = English,
                [Language.Japanese] = Japanese,
                [Language.MandarinChinese] = Mandarin,
            },
        });
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.English, "bf_isabella").IsSaved);
        app.Settle();
        app.PageLoaded();

        var page = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"),
            Inspect(new { check = "tiles", fold = width == 1280, expected = "" }),
            FocusId("use-voice-en-am_adam"), PressKey("use-voice-en-am_adam", " "),
        ], Inspection);

        Assert.Contains(""">Heart</span><span class="tag is-local">Default</span>""", page.Dom, StringComparison.Ordinal);
        Assert.Contains(""">American · female</span>""", page.Dom, StringComparison.Ordinal);
        Assert.Contains(""">Isabella</span></div><span class="voice-detail" title="British · female">British · female</span>""", page.Dom, StringComparison.Ordinal);
        Assert.Contains(""">Kumo</span></div><span class="voice-detail" title="male">male</span>""", page.Dom, StringComparison.Ordinal);
        Assert.False(page.IsHidden("in-use-voice-en-bf_isabella"));
        Assert.Equal("Isabella", VoicesPage.WordsOf(page, "voices-used-outgoing")[^8..]);

        // The page asks by the engine's own name, which is what is saved.
        var chosen = Assert.Single(page.Posted, message => message.Contains("choose-voice", StringComparison.Ordinal));
        app.PageSays(chosen);
        Assert.Equal("am_adam", app.Settings.Current.VoiceFor(EngineName.Local, Language.English));
        Assert.Contains("\"am_adam\"", File.ReadAllText(Path.Combine(app.Settings.Folder, "settings.json")), StringComparison.Ordinal);
    }

    [Fact]
    public void Used_now_lines_open_their_language_and_break_only_between_words()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var incoming = app.Settings.CreateProfile("Mandarin Call With A Rather Long Name", Language.MandarinChinese, Language.English, "Friends");
        Assert.True(app.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        app.Settle();
        app.PageLoaded();

        foreach (var (width, height) in new[] { (800, 580), (1280, 800) })
        {
            RunAtCssViewport(width, height, [
                .. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"), Inspect(new { check = "used-now", expected = "zh" }),
            ], Inspection);
        }
    }

    [Fact]
    public void Each_card_says_what_its_samples_say()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent(new(16_000, 1)).Sound = _ => 0.25f;
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test"}""");
        app.WaitForView(view => (bool)view["headphoneTest"]!["active"]!);
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人");
        app.Steps.EndTranslate("Two enemies on the right.");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));

        var page = Run([.. app.Sent.Select(Deliver), Click("nav-voices")]);

        Assert.Equal("Samples say your last test in English: “Two enemies on the right.”", VoicesPage.WordsOf(page, "voices-en-sample-hint"));
        Assert.Equal("Samples say a short stock sentence until a test in headphones is voiced in Japanese.", page.TextOf("voices-ja-sample-hint"));
    }

    [Fact]
    public void A_sample_message_stays_in_sight_when_the_user_opens_another_language()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        Assert.False(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "en", "en-voice-2", id: 901)));

        RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-voices"), Click("voice-language-ja"),
            Inspect(new { check = "aside", expected = "voice-language-en" }),
        ], Inspection);

    }

    private const string Inspection = """
        function inspectPage({ check, fold, expected }) {
          const found = inspectVoices(check, fold);
          if (found !== expected) throw new Error(check + ': expected ' + JSON.stringify(expected) + ', found ' + JSON.stringify(found));
        }

        function inspectVoices(check, fold) {
          const pane = document.getElementById('voices-view');
          const scroller = pane.querySelector(':scope > .page');
          const tolerance = 1;
          if (check === 'switcher') {
            const pressed = [...pane.querySelectorAll('.voice-language-choice[aria-pressed="true"]')];
            const choices = [...pane.querySelectorAll('.voice-language-choice')];
            if (pressed.length !== 1 || pressed[0] !== choices[0]) throw new Error('the first choice is not the one open');
            if ([...pane.querySelectorAll('.voice-language')].filter((card) => !card.hidden).length !== 1) throw new Error('not one card shown');
            return choices.map((choice) => choice.dataset.language + '|'
              + (choice.querySelector('.voice-language-role')?.textContent.replace(/^· /, '') ?? '')).join(';');
          }
          if (check === 'tiles') {
            const issues = [];
            for (const code of ['en', 'ja', 'zh']) {
              document.getElementById('voice-language-' + code).click();
              scroller.scrollTop = 0;
              const card = document.getElementById('voices-' + code);
              const rows = [...card.querySelectorAll('.voice-row')];
              const heights = [...new Set(rows.map((row) => Math.round(row.getBoundingClientRect().height)))];
              if (Math.max(...heights) - Math.min(...heights) > tolerance) issues.push(code + ': tile heights ' + heights.join(', '));
              for (const part of card.querySelectorAll('.voice-name, .voice-detail, .voice-name-line, .voice-controls')) {
                if (part.scrollWidth > part.clientWidth + tolerance) issues.push(code + ': ' + part.textContent + ' is cut');
              }
              for (const row of rows) {
                const box = row.getBoundingClientRect();
                for (const part of row.querySelectorAll('.voice-description, .voice-controls')) {
                  const inner = part.getBoundingClientRect();
                  if (inner.right > box.right + tolerance || inner.left < box.left - tolerance) issues.push(row.textContent + ' spills');
                }
              }
              if (fold && code === 'ja') {
                const page = scroller.getBoundingClientRect();
                const edges = card.getBoundingClientRect();
                if (edges.bottom > page.top + scroller.clientHeight + tolerance) issues.push('the Japanese card ends below the fold');
              }
            }
            document.getElementById('voice-language-en').click();
            return issues.join('\n');
          }
          if (check === 'used-now') {
            const issues = [];
            for (const line of [document.getElementById('voices-used-outgoing'), document.getElementById('voices-used-incoming')]) {
              const walker = document.createTreeWalker(line, NodeFilter.SHOW_TEXT);
              for (let node = walker.nextNode(); node; node = walker.nextNode()) {
                for (const match of node.textContent.matchAll(/\S+/g)) {
                  const range = document.createRange();
                  range.setStart(node, match.index);
                  range.setEnd(node, match.index + match[0].length);
                  const lines = new Set([...range.getClientRects()].map((rect) => Math.round(rect.top)));
                  if (lines.size > 1) issues.push(match[0] + ' breaks across lines');
                }
              }
            }
            if (issues.length) throw new Error(issues.join('\n'));
            document.querySelector('#voices-used-incoming .voices-used-link').click();
            const open = pane.querySelector('.voice-language-choice[aria-pressed="true"]');
            if (document.getElementById('voices-zh').hidden) throw new Error('Mandarin did not open');
            return open.dataset.language;
          }
          if (check === 'aside') {
            const panel = document.getElementById('voice-sample-setback');
            if (panel.hidden || !isRenderedVisible(panel)) throw new Error('the message is out of sight');
            const box = panel.getBoundingClientRect();
            const page = scroller.getBoundingClientRect();
            if (box.bottom < page.top || box.top > page.top + scroller.clientHeight) throw new Error('the message is outside the pane');
            panel.querySelector('.message-close').focus();
            panel.querySelector('.message-close').click();
            return document.activeElement.id;
          }
          throw new Error('unknown check ' + check);
        }
        """;
}
