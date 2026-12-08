using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// What the interface says of a same-language profile, which only re-voices (G17): its entries' one text and stage
/// words, revealed before they are acknowledged (G18); the editor's sentence; the voice-only mark on rows, the chip and
/// its menu; and Incoming's status while one governs it (G13). Through the shipped page in headless Edge and, where the
/// host decides, the app's composition on stand-ins.
/// </summary>
public sealed class SameLanguageProfilesPageTests
{
    private const string Recognized = "右に敵が二人いる、気をつけて";
    private const string LongName = "Japanese practice with the Tuesday group";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly (int Width, int Height)[] Sizes = [(800, 580), (1280, 800)];

    public static TheoryData<int, int> SizeCases()
    {
        TheoryData<int, int> cases = new();
        foreach (var (width, height) in Sizes)
        {
            cases.Add(width, height);
        }

        return cases;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_same_language_outgoing_entry_waits_to_be_voiced_in_one_line_and_is_copied_with_its_text_once(bool isTest)
    {
        var opened = SameLanguage(1, 1, null) with { IsTest = isTest };
        var recognized = opened with { Revision = 2, RecognizedText = Recognized };
        var voicing = recognized with { Revision = 3, Delay = TimeSpan.FromMilliseconds(800) };
        var voiced = voicing with { Revision = 4, Outcome = UtteranceOutcome.Voiced };
        // A Mandarin one and a Mandarin line of a two-language entry, to compare their faces.
        var mandarin = new TranscriptEntry(2, 2, Direction.Outgoing, "左边有两个人", null, null, null,
            RecognizedLanguage: Language.MandarinChinese, TranslatedLanguage: Language.MandarinChinese);
        var mandarinToEnglish = mandarin with { Number = 3, TranslatedLanguage = Language.English };

        var page = RunAtCssViewport(800, 580, [
            Deliver(WindowMessages.Entry(opened)), Inspect(new { stage = "Recognizing", lines = 0, measure = false }),
            Deliver(WindowMessages.Entry(recognized)), Inspect(new { stage = "Waiting to be voiced", lines = 1, measure = true }),
            Deliver(WindowMessages.Entry(voicing)), Inspect(new { stage = "Voicing", lines = 1, measure = true }),
            Deliver(WindowMessages.Entry(voiced)), Inspect(new { stage = "Voiced", lines = 1, measure = true }),
            Click("entry-1-copy"),
            Deliver(WindowMessages.Entry(mandarin)), Deliver(WindowMessages.Entry(mandarinToEnglish)),
            ReadStyle("#entry-2-recognized", "font-family"), ReadStyle("#entry-3-recognized", "font-family"),
        ], """
            let height;
            function inspectPage({ stage, lines, measure }) {
              const row = document.getElementById('entry-1');
              if (document.getElementById('entry-1-outcome').textContent !== stage) throw Error('The entry reads ' + document.getElementById('entry-1-outcome').textContent + ', not ' + stage);
              if (row.innerText.includes('Translating')) throw Error('The entry says Translating: ' + row.innerText);
              const shown = row.querySelectorAll('.line');
              if (shown.length !== lines) throw Error('The entry shows ' + shown.length + ' text lines');
              if (lines && (shown[0].id !== 'entry-1-recognized' || shown[0].lang !== 'ja')) throw Error('The one line is not the recognized Japanese');
              if (!measure) return;
              const now = row.getBoundingClientRect().height;
              height ??= now;
              if (Math.abs(now - height) > 0.5) throw Error('The row changed height from ' + height + ' to ' + now + ' at ' + stage);
            }
            """);

        var heading = isTest ? "Outgoing · Test" : "Outgoing";
        Assert.Equal(heading + "\nRecognized: " + Recognized + "\nVoiced · 0.8 s delay", Assert.Single(page.Clipboard));
        Assert.Equal("zh", LangOf(page, "entry-2-recognized"));
        Assert.Equal(page.Styles["#entry-3-recognized font-family"], page.Styles["#entry-2-recognized font-family"]);

        var whole = Run(Deliver(WindowMessages.Entry(voiced)), Click("copy-transcript"));
        Assert.Equal(heading + "\nRecognized: " + Recognized + "\nVoiced · 0.8 s delay", Assert.Single(whole.Clipboard));
        Assert.DoesNotContain("Translated:", Assert.Single(whole.Clipboard), StringComparison.Ordinal);
    }

    [Fact]
    public void Entries_of_two_languages_or_without_marks_read_as_before_and_a_same_language_incoming_one_reads_heard()
    {
        var twoLanguages = new TranscriptEntry(1, 2, Direction.Outgoing, Recognized, null, null, null,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English);
        var noMarks = new TranscriptEntry(2, 2, Direction.Outgoing, Recognized, null, null, null);
        var heard = new TranscriptEntry(3, 2, Direction.Incoming, "Nice, let's push now", null, UtteranceOutcome.Heard, null,
            RecognizedLanguage: Language.English, TranslatedLanguage: Language.English);
        var translated = twoLanguages with { Number = 4, TranslatedText = "Two enemies on the right" };

        var page = Run(
            Deliver(WindowMessages.Entry(twoLanguages)), Deliver(WindowMessages.Entry(noMarks)),
            Deliver(WindowMessages.Entry(heard)), Deliver(WindowMessages.Entry(translated)),
            Click("entry-1-copy"), Click("entry-3-copy"), Click("entry-4-copy"));

        Assert.Equal("Translating", page.TextOf("entry-1-outcome"));
        Assert.Equal("Translating", page.TextOf("entry-2-outcome"));
        Assert.Equal("Heard", page.TextOf("entry-3-outcome"));
        Assert.False(page.Has("entry-3-translated"));
        Assert.Equal("Waiting to be voiced", page.TextOf("entry-4-outcome"));
        Assert.Equal(
            [
                "Outgoing\nRecognized: " + Recognized + "\nTranslating",
                "Incoming\nRecognized: Nice, let's push now\nHeard",
                "Outgoing\nRecognized: " + Recognized + "\nTranslated: Two enemies on the right\nWaiting to be voiced",
            ],
            page.Clipboard);
    }

    [Theory]
    [InlineData("nav-session")]
    [InlineData("nav-outgoing")]
    public void The_text_about_to_be_voiced_is_in_view_and_uncovered_when_its_revision_is_acknowledged(string view)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var earlier = Enumerable.Range(1, 8).Select(number => Deliver(WindowMessages.Entry(new TranscriptEntry(
            number, 4, Direction.Outgoing, "長い発話 " + number, "Gather at the north entrance when the doors open and keep the line clear.",
            UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900), RecognizedLanguage: Language.Japanese,
            TranslatedLanguage: Language.English)))).ToArray();
        var opened = SameLanguage(9, 1, null);
        var recognized = SameLanguage(9, 2, Recognized);
        var voicing = recognized with { Revision = 3, Delay = TimeSpan.FromMilliseconds(700) };
        PageStep[] start = [Deliver(app.View.ToJsonString()), Click(view), .. earlier, Deliver(WindowMessages.Entry(opened))];

        // The last entry, with the transcript scrolled to its top and the chip's menu open.
        var last = RunAtCssViewport(800, 580, [
            .. start, Reveal("entry-1"), Click("profile-chip"), Deliver(WindowMessages.Entry(recognized)),
            Reveal("entry-1"), Deliver(WindowMessages.Entry(voicing)),
        ]);
        Assert.True(last.RecognitionVisibleWhenPosted[last.AcknowledgmentIndex(9, 2)], "The text to be voiced was clipped or covered.");
        Assert.True(last.RecognitionVisibleWhenPosted[last.AcknowledgmentIndex(9, 3)], "The text being voiced was clipped or covered.");
        Assert.True(last.IsHidden("profile-menu"));

        // Not the last entry: newer captures below it, the transcript at its end, again when its voicing starts.
        var newer = Enumerable.Range(10, 4).Select(number => Deliver(WindowMessages.Entry(SameLanguage(number, 1, null)))).ToArray();
        var above = RunAtCssViewport(800, 580, [.. start, .. newer, Deliver(WindowMessages.Entry(recognized)), Reveal("entry-13"), Deliver(WindowMessages.Entry(voicing))]);
        Assert.True(above.RecognitionVisibleWhenPosted[above.AcknowledgmentIndex(9, 2)], "Text above newer captures was clipped.");
        Assert.True(above.RecognitionVisibleWhenPosted[above.AcknowledgmentIndex(9, 3)], "Text starting to be voiced above newer captures was clipped.");

        // A reloaded page sent every entry again.
        var reloaded = RunAtCssViewport(800, 580, [Deliver(app.View.ToJsonString()), Click(view), .. earlier, Deliver(WindowMessages.Entry(recognized)), .. newer]);
        Assert.True(reloaded.RecognitionVisibleWhenPosted[reloaded.AcknowledgmentIndex(9, 2)], "Text sent again after a reload was clipped.");

        // A change of view while it waits brings it into view.
        RunAtCssViewport(800, 580, [
            .. start, .. newer, Deliver(WindowMessages.Entry(recognized)), Reveal("entry-13"),
            Click(view == "nav-session" ? "nav-outgoing" : "nav-session"), TextInView("entry-9-recognized"),
        ]);
    }

    [Fact]
    public void Through_the_composition_the_page_shows_the_recognized_text_waiting_and_only_its_acknowledgment_releases_the_clip()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var practice = app.Settings.CreateProfile("Practice", Language.Japanese, Language.Japanese, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(practice).IsSaved);
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);

        app.Hold();
        app.Steps.EndRecognize(Recognized);
        var synthesized = app.Steps.EndSynthesize();
        app.Advance(Second);
        Assert.Empty(app.ClipFrames());

        Assert.Equal(Recognized, synthesized.Text);
        var entries = app.EntriesSent.Where(entry => (int)entry["number"]! == 1).ToList();
        Assert.All(entries, entry =>
        {
            Assert.Null((string?)entry["translated"]);
            Assert.Equal("ja", (string?)entry["recognizedLanguage"]);
            Assert.Equal("ja", (string?)entry["translatedLanguage"]);
        });
        var carrying = entries.First(entry => (string?)entry["recognized"] == Recognized);

        var page = Run([.. app.Sent.Select(Deliver)]);
        Assert.Equal("Waiting to be voiced", page.TextOf("entry-1-outcome"));
        var acknowledgment = page.AcknowledgmentIndex(1, (int)carrying["revision"]!);
        Assert.True(page.RecognitionVisibleWhenPosted[acknowledgment]);
        Assert.Contains(Recognized, page.ShownWhenPosted[acknowledgment], StringComparison.Ordinal);

        app.PageSays(page.Posted[acknowledgment]);
        app.Advance(Second);
        Assert.NotEmpty(app.ClipFrames());
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
    }

    [Theory]
    [MemberData(nameof(SizeCases))]
    public void The_editor_says_a_profile_only_re_voices_as_soon_as_both_languages_match_and_moves_nothing(int width, int height)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Ranked squad", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("Practice", Language.Japanese, Language.Japanese, "Casual chat.").IsSaved);
        app.PageLoaded();
        PageStep[] open = [Deliver(app.View.ToJsonString()), Click("nav-profiles")];

        RunAtCssViewport(width, height, [
            .. open, Click("new-profile"), Inspect(new { says = false }),
            ChooseOption(UserLanguage, "ja"), Inspect(new { says = false }),
            ChooseOption(CallLanguage, "ja"), Inspect(new { says = true }),
            ChooseOption(CallLanguage, "en"), Inspect(new { says = false }),
            ChooseOption(UserLanguage, "en"), ChooseOption(CallLanguage, "en"), Inspect(new { says = true }),
        ], EditorInspection);
        RunAtCssViewport(width, height, [
            .. open, Click("duplicate-profile-0"), Inspect(new { says = false }),
            ChooseOption(CallLanguage, "ja"), Inspect(new { says = true }),
            ChooseOption(UserLanguage, "zh"), Inspect(new { says = false }),
        ], EditorInspection);
        RunAtCssViewport(width, height, [
            .. open, Click("edit-profile-1"), Inspect(new { says = true }),
            ChooseOption(UserLanguage, "en"), Inspect(new { says = false }),
            ChooseOption(UserLanguage, "ja"), Inspect(new { says = true }),
        ], EditorInspection);
    }

    [Theory]
    [MemberData(nameof(SizeCases))]
    public void Rows_the_chip_and_its_menu_mark_a_same_language_profile_voice_only_inside_their_sizes(int width, int height)
    {
        using var app = new AppRig();
        var same = app.Settings.CreateProfile(LongName, Language.Japanese, Language.Japanese, "").ProfileId!;
        var pair = app.Settings.CreateProfile(LongName, Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(same).IsSaved);
        app.PageLoaded();
        var sameForBoth = app.View.ToJsonString();
        Assert.True(app.Settings.SelectProfile(pair).IsSaved);
        app.Settle();
        var pairForBoth = app.View.ToJsonString();
        Assert.True(app.Settings.SelectIncomingProfile(same).IsSaved);
        app.Settle();
        var sameForIncoming = app.View.ToJsonString();
        Assert.True(app.Settings.SelectProfile(same).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(pair).IsSaved);
        app.Settle();
        var sameForOutgoing = app.View.ToJsonString();

        RunAtCssViewport(width, height, [
            Deliver(pairForBoth), Inspect(new { state = "pair" }),
            Deliver(sameForBoth), Inspect(new { state = "same" }),
            Click("nav-profiles"), Inspect(new { state = "same-rows" }),
            Deliver(sameForIncoming), Inspect(new { state = "same-incoming" }),
            Click("profile-chip"), Inspect(new { state = "menu" }),
            Deliver(sameForOutgoing), Inspect(new { state = "same-outgoing" }),
        ], MarkInspection);
    }

    [Theory]
    [MemberData(nameof(SizeCases))]
    public void Incoming_status_says_the_call_is_shown_and_not_voiced_while_a_same_language_profile_governs_it(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: DirectionsRig.Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.MakeHeadphonesPresent();
        var same = app.Settings.CreateProfile("Practice", Language.Japanese, Language.Japanese, "").ProfileId!;
        var pair = app.Settings.CreateProfile("Ranked squad", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(pair).IsSaved);
        app.Settle();
        app.PageLoaded();
        var off = app.View.ToJsonString();
        Assert.False((bool)app.View["incoming"]!["sameLanguage"]!);
        Assert.True(app.Settings.SelectProfile(same).IsSaved);
        app.Settle();
        var sameOff = app.View.DeepClone().AsObject();
        Assert.True((bool)app.PageAsksIncoming("on", id: 1)["accepted"]!);
        var sameAsOne = View(app, expectSameLanguage: true);
        Assert.True(app.Settings.SelectIncomingProfile(pair).IsSaved);
        var pairAsOwn = View(app, expectSameLanguage: false);
        Assert.True(app.Settings.SelectIncomingProfile(null).IsSaved);
        var sameAgain = View(app, expectSameLanguage: true);
        Assert.True(app.Settings.SelectProfile(pair).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(same).IsSaved);
        var sameAsOwn = View(app, expectSameLanguage: true);
        Assert.True((bool)app.View["incoming"]!["on"]!);
        // The host's view while Incoming is being turned on: on not yet, pending.
        sameOff["incoming"]!["pending"] = true;
        var samePending = sameOff.ToJsonString();

        RunAtCssViewport(width, height, [
            Deliver(off), Inspect(new { session = "Off", header = "· off · Discord" }),
            Deliver(sameAsOne), Inspect(new { session = "Call shown · not voiced", header = "· shown, not voiced · Discord" }),
            Deliver(pairAsOwn), Inspect(new { session = "Translating in headphones", header = "· translating · Discord" }),
            Deliver(sameAgain), Inspect(new { session = "Call shown · not voiced", header = "· shown, not voiced · Discord" }),
            Deliver(sameAsOwn), Inspect(new { session = "Call shown · not voiced", header = "· shown, not voiced · Discord" }),
            Deliver(samePending), Inspect(new { session = "Starting…", header = "· starting…" }),
        ], """
            let geometry;
            function inspectPage({ session, header }) {
              const activity = document.getElementById('incoming-summary-activity');
              const now = document.getElementById('incoming-now');
              if (activity.textContent !== session) throw Error('Session says ' + activity.textContent + ', not ' + session);
              if (now.textContent !== header || now.title !== header) throw Error('The header says ' + now.textContent + ', not ' + header);
              for (const words of [activity.textContent, now.textContent]) {
                if (words.toLowerCase().includes('translat') && !session.startsWith('Translating')) throw Error('Says translating: ' + words);
              }
              const status = document.querySelector('.status');
              const boxes = [document.getElementById('incoming-summary-status'), status, ...status.querySelectorAll('.status-group')]
                .map(element => { const r = element.getBoundingClientRect(); return [r.x, r.y, r.width, r.height].join(','); }).join(' | ');
              geometry ??= boxes;
              if (geometry !== boxes) throw Error('Moved from ' + geometry + ' to ' + boxes + ' at ' + session);
              const nowBox = now.getBoundingClientRect();
              // The label is the phrase's slot: below 1080 px its group is display: contents and has no box.
              const slot = now.closest('.status-label').getBoundingClientRect();
              if (nowBox.right > slot.right + 0.5 || nowBox.left < slot.left - 0.5) throw Error('The header phrase leaves its slot');
            }
            """);
    }

    private const string UserLanguage = "profile-user-language";
    private const string CallLanguage = "profile-call-language";

    private const string EditorInspection = """
        let geometry;
        let lede;
        let hint;
        function inspectPage({ says }) {
          const body = document.querySelector('#profile-editor .dialog-body');
          body.scrollTop = 0;
          const boxes = ['profile-editor-title', 'profile-name', 'profile-user-language', 'profile-call-language', 'profile-context',
            'profile-context-limit', 'profile-language-note', 'cancel-profile-edit', 'save-profile']
            .map(id => { const r = document.getElementById(id).getBoundingClientRect(); return id + ':' + [r.x, r.y, r.width, r.height].join(','); }).join(' | ');
          geometry ??= boxes;
          if (geometry !== boxes) throw Error('The editor moved from ' + geometry + ' to ' + boxes);
          const ledeNow = document.getElementById('profile-editor-lede').textContent;
          lede ??= ledeNow;
          if (lede !== ledeNow) throw Error('The lede changed to ' + ledeNow);
          const note = document.getElementById('profile-language-note');
          const contextHint = document.getElementById('profile-context-hint');
          hint ??= contextHint.getBoundingClientRect().height;
          if (Math.abs(contextHint.getBoundingClientRect().height - hint) > 0.5) throw Error('The context hint changed height');
          const described = ['profile-user-language', 'profile-call-language']
            .every(id => (document.getElementById(id).getAttribute('aria-describedby') || '').split(' ').includes(note.id));
          if (says) {
            if (note.textContent !== sameLanguageEditorWords || !/only re-voices/.test(note.textContent)) throw Error('No sentence: ' + note.textContent);
            if (getComputedStyle(contextHint).visibility !== 'hidden' || document.getElementById('profile-context').getAttribute('aria-describedby') !== 'profile-context-limit')
              throw Error('The context hint still speaks of translations');
            if (!described) throw Error('The sentence is not tied to the language fields');
            if (!window.standInTextVisible(note)) throw Error('The sentence is not visible');
          } else {
            if (note.textContent !== '' || contextHint.textContent !== 'The engine uses this context for translations.' || getComputedStyle(contextHint).visibility !== 'visible')
              throw Error('The hints read ' + note.textContent + contextHint.textContent);
            if (document.getElementById('profile-context').getAttribute('aria-describedby') !== 'profile-context-hint profile-context-limit') throw Error('The context lost its hint');
            if (['profile-user-language', 'profile-call-language'].some(id => document.getElementById(id).hasAttribute('aria-describedby')))
              throw Error('A language field is still described by the sentence');
          }
        }
        """;

    private static readonly string MarkInspection = $$"""
        let chip;
        const name = {{System.Text.Json.JsonSerializer.Serialize(LongName)}};
        function box(element) { const r = element.getBoundingClientRect(); return [r.x, r.y, r.width, r.height].join(','); }
        function fits(element) {
          if (element.scrollWidth > element.clientWidth + 1) throw Error('#' + element.id + ' overflows: ' + element.textContent);
          const r = element.getBoundingClientRect();
          if (r.right > innerWidth + 0.5) throw Error('#' + element.id + ' leaves the window');
        }
        function inspectPage({ state }) {
          const status = document.querySelector('.status');
          // The chip sizes to its name, so only its width may change.
          const chipBox = document.getElementById('profile-chip').getBoundingClientRect();
          const geometry = [...[status, ...status.querySelectorAll('.status-group')].map(box),
            [chipBox.x, chipBox.y, chipBox.height].join(',')].join(' | ');
          chip ??= geometry;
          if (chip !== geometry) throw Error('The header moved from ' + chip + ' to ' + geometry + ' at ' + state);
          const active = document.getElementById('active-profile');
          const pair = document.getElementById('active-profile-pair');
          const profileChip = document.getElementById('profile-chip');
          const words = profileChip.title + ' ' + (profileChip.getAttribute('aria-label') || '');
          if (state === 'pair') {
            if (pair.textContent !== 'JA → EN' || active.title !== name) throw Error('A two-language profile reads ' + pair.textContent);
            fits(pair);
          } else if (state === 'same' || state === 'same-rows') {
            if (pair.textContent !== 'JA · voice only' || active.title !== name || active.textContent !== name) throw Error('The chip reads ' + profileChip.textContent);
            fits(pair);
          } else if (state === 'same-incoming' || state === 'same-outgoing') {
            const sameDirection = state === 'same-incoming' ? 'Incoming' : 'Outgoing';
            const pairDirection = state === 'same-incoming' ? 'Outgoing' : 'Incoming';
            const pairWords = pairDirection === 'Outgoing' ? 'Japanese to English' : 'English to Japanese';
            for (const said of [profileChip.title, profileChip.getAttribute('aria-label')]) {
              if (!said.includes(sameDirection + ': ' + name + ', Japanese · voice only') || !said.includes(pairDirection + ': ' + name + ', ' + pairWords))
                throw Error('The chip says ' + said);
            }
          }
          if (/Japanese to Japanese|JA ⇄ JA|JA → JA/.test(words + profileChip.textContent)) throw Error('A language beside itself: ' + words);
          if (state === 'same-rows' || state === 'same-incoming' || state === 'same-outgoing') {
            const subs = [...document.querySelectorAll('#profile-list .sub')];
            for (const sub of subs) fits(sub);
            const expected = state === 'same-rows' ? ['Japanese · voice only', 'You speak Japanese → the call hears English']
              : state === 'same-incoming' ? ['The call speaks Japanese · voice only', 'You speak Japanese → the call hears English']
              : ['You speak Japanese · voice only', 'The call speaks English → you hear Japanese'];
            const shown = subs.map(sub => sub.textContent);
            if (shown.join('|') !== expected.join('|')) throw Error('Rows read ' + shown.join('|'));
          }
          if (state === 'menu') {
            const choices = ['profile-menu-item-0', 'profile-menu-item-1', 'profile-menu-incoming-0', 'profile-menu-incoming-1'].map(id => document.getElementById(id));
            const expected = ['JA · voice only', 'JA → EN', 'JA · voice only', 'EN → JA'];
            choices.forEach((choice, index) => {
              if (!choice.textContent.endsWith(expected[index])) throw Error('#' + choice.id + ' reads ' + choice.textContent);
              if (choice.title !== name) throw Error('#' + choice.id + ' lost its full name');
              fits(choice);
            });
            if (!choices[0].getAttribute('aria-label').endsWith(name + ', JA · voice only')) throw Error('Accessible name: ' + choices[0].getAttribute('aria-label'));
          }
        }
        """;

    private static TranscriptEntry SameLanguage(int number, int revision, string? recognized) =>
        new(number, revision, Direction.Outgoing, recognized, null, null, null,
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.Japanese);

    private static string LangOf(PageRun page, string id) =>
        System.Text.RegularExpressions.Regex.Match(page.Dom, "id=\"" + id + "\"[^>]*lang=\"([^\"]+)\"|lang=\"([^\"]+)\"[^>]*id=\"" + id + "\"") is { Success: true } match
            ? match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value
            : "";

    private static string View(AppRig app, bool expectSameLanguage)
    {
        app.Settle();
        Assert.Equal(expectSameLanguage, (bool)app.View["incoming"]!["sameLanguage"]!);
        return app.View.ToJsonString();
    }
}
