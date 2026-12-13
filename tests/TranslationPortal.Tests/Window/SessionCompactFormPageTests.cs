using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class SessionCompactFormPageTests
{
    private sealed record SideCards(bool Compact, bool Scrolls, Dictionary<string, string> Fonts, Dictionary<string, string> Heights);

    private static SideCards Measure(int width, int height, Func<AppRig, SessionFitStates> state)
    {
        using var rig = new AppRig();
        var page = RunAtCssViewport(width, height, [.. state(rig).Shown(), Inspect(true)],
            SessionFitStates.Inspection + "function inspectPage() { report(sideCards()); }");
        return JsonSerializer.Deserialize<SideCards>(page.TextOf("fit-report"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 624)]
    public void The_compact_form_keeps_every_text_and_control_at_the_full_forms_size(int width, int height)
    {
        var full = Measure(1280, 800, SessionFitStates.Fullest);
        var compact = Measure(width, height, SessionFitStates.Fullest);
        Assert.False(full.Compact);
        Assert.True(compact.Compact);
        Assert.NotEmpty(compact.Fonts);
        foreach (var (element, size) in compact.Fonts)
        {
            Assert.True(full.Fonts.TryGetValue(element, out var fullSize), $"{element} shows only in the compact form");
            Assert.True(size == fullSize, $"{element} is {size} in the compact form and {fullSize} in the full form");
        }

        foreach (var (element, size) in compact.Heights)
        {
            Assert.True(full.Heights.TryGetValue(element, out var fullSize), $"{element} shows only in the compact form");
            Assert.True(size == fullSize, $"{element} is {size} in the compact form and {fullSize} in the full form");
        }
    }

    [Theory]
    [InlineData(1280, 624, true)]
    [InlineData(1280, 720, true)]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, false)]
    public void The_three_cards_show_whole_without_scrolling(int width, int height, bool fullest)
    {
        var cards = Measure(width, height, fullest ? SessionFitStates.Fullest : SessionFitStates.Ordinary);
        Assert.False(cards.Scrolls, $"The side column scrolls at {width} x {height}");
    }

    [Fact]
    public void Everything_in_the_fullest_state_is_within_the_columns_reach_at_800_x_580()
    {
        using var rig = new AppRig();
        RunAtCssViewport(800, 580, [.. SessionFitStates.Fullest(rig).Shown(), Inspect(true)], SessionFitStates.Inspection + Reach + """
            function inspectPage() {
              everythingReachable('fullest');
              const heading = document.querySelector('.recent-row h2');
              const range = document.createRange();
              range.selectNodeContents(heading.querySelector('button') ?? heading); // The heading's words, which open the Translation context.
              // The fullest card tells a budget eviction, so its count is the button that explains it.
              const count = document.getElementById('conversation-cap-info');
              if (count.hidden) throw new Error('The fullest state does not mark its budget eviction');
              const row = [heading, count, document.getElementById('session-conversation-length'), document.getElementById('empty-conversation')]
                .map(element => element.getBoundingClientRect());
              if (range.getClientRects().length !== 1 || row.some(box => box.top >= row[0].bottom || box.bottom <= row[0].top)) {
                throw new Error('Conversation memory, its count, its limit and Clear are not one row');
              }
            }
            """);
    }

    // The ordinary state's unassigned keys show as chips that set them, as tall as the fullest state's reminders, so the
    // ordinary state takes the full form from 1280 x 800.
    [Theory]
    [InlineData(true, 720)]
    [InlineData(false, 800)]
    public void A_refusal_above_the_view_at_1280_wide_leaves_every_card_in_reach_and_its_dismissal_restores_the_form(bool fullest, int height)
    {
        var refusal = SessionFitStates.Refusal();
        using var rig = new AppRig();
        var state = fullest ? SessionFitStates.Fullest(rig) : SessionFitStates.Ordinary(rig);
        var page = RunAtCssViewport(1280, height, [.. state.Shown(), Inspect("before"),
            state.Show(view => view["outgoing"]!["setback"] = refusal.DeepClone()), Inspect("refused"), Inspect("dismiss"), Inspect("after")],
            SessionFitStates.Inspection + Reach + """
            let before;
            const forms = [];
            function inspectPage(step) {
              const refusal = document.getElementById('refusal');
              if (step === 'dismiss') {
                refusal.querySelector('.message-close').click();
                return;
              }
              if ((step === 'refused') === refusal.hidden) throw new Error(step + ': the refusal is ' + (refusal.hidden ? 'hidden' : 'shown'));
              everythingReachable(step);
              forms.push(sideCards().compact ? 'compact' : 'full');
              report(forms);
            }
            """);
        var forms = JsonSerializer.Deserialize<string[]>(page.TextOf("fit-report"))!;
        Assert.Equal(forms[0], forms[2]);
        Assert.Equal(fullest ? "compact" : "full", forms[0]);
        Assert.Equal("compact", forms[1]);
    }

    [Theory]
    [InlineData(800, 580, true)]
    [InlineData(800, 580, false)]
    [InlineData(1280, 800, true)]
    [InlineData(1280, 800, false)]
    public void State_changes_move_no_control_within_its_card_and_never_change_the_form(int width, int height, bool fullest)
    {
        using var rig = new AppRig();
        var state = fullest ? SessionFitStates.Fullest(rig) : SessionFitStates.Ordinary(rig);
        List<PageStep> steps = [.. state.Shown()];
        var revision = 1000L;
        void Observe(string name, string mode = "off", string style = "push-to-talk", string? next = null, bool capturing = false,
            bool ownVoice = false, bool incoming = false, bool listening = false)
        {
            steps.Add(state.Show(view =>
            {
                view["outgoing"]!["mode"] = mode;
                view["outgoing"]!["carriesOwnVoice"] = mode == "pass-through" || ownVoice;
                view["outgoingSettings"]!["originalVolume"] = ownVoice ? 0.3 : 0;
                view["outgoingSettings"]!["captureStyle"] = next ?? style;
                view["outgoingSettings"]!["effectiveCaptureStyle"] = style;
                view["incoming"]!["on"] = incoming;
                view["incoming"]!["listeningActive"] = listening;
                view["microphoneMeter"]!["revision"] = ++revision;
                view["microphoneMeter"]!["sessionRevision"] = revision;
                view["microphoneMeter"]!["capturing"] = capturing;
            }));
            if (capturing)
            {
                steps.Add(Deliver(new JsonObject { ["type"] = WindowMessages.MicrophoneLevelType, ["revision"] = revision, ["peak"] = 0.6 }.ToJsonString()));
            }

            steps.Add(Inspect(name));
        }

        Observe("off");
        Observe("translating", "translating");
        Observe("capturing", "translating", capturing: true);
        Observe("capture style changed mid-utterance", "translating", next: "open-mic", capturing: true);
        Observe("open mic finishing ended", "translating", style: "open-mic");
        Observe("pass-through", "pass-through");
        Observe("own voice above silent", "translating", ownVoice: true);
        Observe("incoming on", incoming: true);
        Observe("listening with incoming off", listening: true);
        Observe("incoming off");
        RunAtCssViewport(width, height, [.. steps], SessionFitStates.Inspection + """
            let baseline;
            function placed() {
              return [...side.querySelectorAll('.side-card')].map(card => {
                const origin = card.getBoundingClientRect();
                const controls = [...card.querySelectorAll('.speak, .ctl, button, input, .side-foot')].filter(each => each.getClientRects().length);
                return [origin.width, origin.height, ...controls.map(each => {
                  const box = each.getBoundingClientRect();
                  return [each.id || each.className, box.x - origin.x, box.y - origin.y, box.width, box.height];
                })];
              });
            }
            function inspectPage(step) {
              const now = JSON.stringify({ compact: side.classList.contains('is-compact'), placed: placed() });
              baseline ??= now;
              if (now !== baseline) throw new Error(step + ': the side cards changed from ' + baseline + ' to ' + now);
              if (step === 'capturing' && side.scrollHeight > side.clientHeight + 1) {
                side.scrollTop = side.scrollHeight;
                side.dispatchEvent(new Event('scroll'));
                if (JSON.stringify({ compact: side.classList.contains('is-compact'), placed: placed() }) !== baseline) {
                  throw new Error('scrolled while capturing: the side cards changed');
                }
                side.scrollTop = 0;
                side.dispatchEvent(new Event('scroll'));
              }
            }
            """);
    }

    [Fact]
    public void Returning_to_Session_during_a_capture_keeps_the_form_at_1280_x_800()
    {
        using var rig = new AppRig();
        var state = SessionFitStates.Ordinary(rig);
        var page = RunAtCssViewport(1280, 800, [.. state.Shown(), Inspect("idle"),
            state.Show(view =>
            {
                view["microphoneMeter"]!["revision"] = 900;
                view["microphoneMeter"]!["sessionRevision"] = 900;
                view["microphoneMeter"]!["capturing"] = true;
            }),
            Deliver(new JsonObject { ["type"] = WindowMessages.MicrophoneLevelType, ["revision"] = 900, ["peak"] = 0.6 }.ToJsonString()),
            Inspect("capturing"), Click("nav-incoming"), Click("nav-session"), Inspect("back on Session")],
            SessionFitStates.Inspection + """
            const forms = [];
            function inspectPage(step) {
              forms.push(step + ': ' + (side.classList.contains('is-compact') ? 'compact' : 'full'));
              report(forms);
            }
            """);
        Assert.Equal(["idle: full", "capturing: full", "back on Session: full"], JsonSerializer.Deserialize<string[]>(page.TextOf("fit-report"))!);
    }

    [Fact]
    public void The_level_a_missing_device_and_active_listening_show_in_place_at_800_x_580()
    {
        using var rig = new AppRig();
        var state = SessionFitStates.Ordinary(rig);
        RunAtCssViewport(800, 580, [.. state.Shown(),
            state.Show(view =>
            {
                view["microphoneMeter"]!["revision"] = 900;
                view["microphoneMeter"]!["sessionRevision"] = 900;
                view["microphoneMeter"]!["capturing"] = true;
            }),
            Deliver(new JsonObject { ["type"] = WindowMessages.MicrophoneLevelType, ["revision"] = 900, ["peak"] = 0.6 }.ToJsonString()),
            Inspect("capturing"),
            state.Show(view =>
            {
                view["incoming"]!["on"] = false;
                view["headphones"]!["present"] = false;
            }),
            Inspect("headphones missing"),
            state.Show(view =>
            {
                view["outgoing"]!["mode"] = "off";
                view["outgoing"]!["passThroughLacks"] = new JsonArray("microphone");
                view["outgoing"]!["translatingLacks"] = new JsonArray("microphone");
            }),
            Inspect("microphone missing"),
            state.Show(view =>
            {
                view["incoming"]!["on"] = false;
                view["incoming"]!["listeningActive"] = true;
            }),
            Inspect("listening with Incoming off")], SessionFitStates.Inspection + """
            const probe = document.createElement('span');
            probe.style.color = 'var(--red)';
            document.body.append(probe);
            function whole(element, step) {
              const box = element.getBoundingClientRect();
              const hit = document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2);
              if (box.width === 0 || box.top < 0 || box.left < 0 || box.bottom > innerHeight || box.right > innerWidth || !element.contains(hit)) {
                throw new Error(step + ': #' + element.id + ' is not whole and uncovered at ' + JSON.stringify(box) + ' under ' + hit?.outerHTML.slice(0, 80));
              }
            }
            function saysMissing(says, card, step) {
              const state = says.querySelector('.device-state');
              if (!state || !card.contains(says) || !window.standInTextVisible(state)) throw new Error(step + ': the missing device is not said in its card');
              if (getComputedStyle(state).color !== getComputedStyle(probe).color) throw new Error(step + ': the missing device is not red');
            }
            function inspectPage(step) {
              if (side.scrollTop !== 0) throw new Error(step + ': the column was scrolled');
              if (step === 'capturing') {
                whole(document.getElementById('session-microphone-level'), step);
              } else if (step === 'headphones missing') {
                saysMissing(document.getElementById('session-headphones-name'), document.getElementById('incoming-summary'), step);
              } else if (step === 'microphone missing') {
                // The Outgoing box's title names it, in red, in place of Off.
                const title = document.getElementById('session-outgoing-speak-title');
                if (!document.querySelector('.side-card.out').contains(title) || !window.standInTextVisible(title)
                    || !title.textContent.startsWith('Microphone')) throw new Error(step + ': the missing device is not said in its card');
                if (getComputedStyle(title).color !== getComputedStyle(probe).color) throw new Error(step + ': the missing device is not red');
              } else {
                const activity = document.getElementById('incoming-summary-activity');
                // Read as a block, the box's text: a glyph run is taller than its 1.3 line, so the line's own corners miss it.
                if (!activity.textContent.startsWith('Listening') || !window.standInTextVisible(activity.closest('.speak-text'))) {
                  throw new Error(step + ': the Incoming status says "' + activity.textContent + '"');
                }
              }
            }
            """);
    }

    [Fact]
    public void Unchosen_and_missing_headphones_fit_whole_beside_Incomings_heading_at_800_x_580()
    {
        using var rig = new AppRig();
        var state = SessionFitStates.Ordinary(rig);
        // Without headphones Incoming is off (G21).
        PageStep Lacking(string? name) => state.Show(view =>
        {
            view["incoming"]!["on"] = false;
            view["headphones"]!["name"] = name;
            view["headphones"]!["present"] = false;
        });
        RunAtCssViewport(800, 580, [.. state.Shown(),
            Lacking(null),
            Inspect(new { step = "unchosen", says = "No headphones", title = "No headphones chosen" }),
            Lacking(SessionFitStates.LongHeadphones),
            Inspect(new { step = "long name missing", says = "not connected", title = SessionFitStates.LongHeadphones + " · not connected" }),
            Lacking("Headphones"),
            Inspect(new { step = "short name missing", says = "not connected", title = "Headphones · not connected" })],
            SessionFitStates.Inspection + """
            function inspectPage({ step, says: words, title }) {
              const says = document.getElementById('session-headphones-name');
              if (!side.classList.contains('is-compact')) throw new Error(step + ': the compact form is not showing');
              if (says.scrollWidth > says.clientWidth) {
                throw new Error(step + ': "' + says.textContent + '" needs ' + says.scrollWidth + ' px in ' + says.clientWidth + ' px');
              }
              const parts = [...says.children].filter(part => part.getClientRects().length > 0);
              for (const part of parts) {
                if (part.scrollWidth > part.clientWidth) {
                  throw new Error(step + ': "' + part.textContent + '" is cut to ' + part.clientWidth + ' of ' + part.scrollWidth + ' px');
                }
              }
              const state = says.querySelector('.device-state');
              if (parts.length !== 1 || parts[0] !== state || state.textContent !== words || !window.standInTextVisible(state)) {
                throw new Error(step + ': the line shows "' + parts.map(part => part.textContent).join('') + '", not "' + words + '"');
              }
              if (says.title !== title) throw new Error(step + ': the title is "' + says.title + '"');
            }
            """);
    }

    private const string Reach = """
        function everythingReachable(step) {
          const bounds = side.getBoundingClientRect();
          for (const element of side.querySelectorAll('.side-card :is(h2, .speak, .ctl, button, input, .side-foot)')) {
            if (!element.getClientRects().length) continue;
            element.scrollIntoView({ block: 'nearest' });
            const box = element.getBoundingClientRect();
            const hit = document.elementFromPoint(Math.max(box.x + 2, Math.min(box.x + box.width / 2, bounds.right - 2)), box.y + box.height / 2);
            if (box.top < bounds.top - 0.5 || box.bottom > bounds.bottom + 0.5 || box.bottom > innerHeight || !(element.contains(hit) || hit?.contains(element))) {
              throw new Error(step + ': ' + (element.id || element.className) + ' is beyond the column\'s reach at ' + JSON.stringify(box));
            }
          }
          side.scrollTop = 0;
        }
        """;
}
