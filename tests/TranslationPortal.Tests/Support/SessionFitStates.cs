using System.Text.Json.Nodes;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The states Session's side cards are fitted in, delivered to the page as the host sends them. <i>Fullest</i>: five
/// hotkeys assigned, each a combination like <c>Ctrl + Shift + F8</c>; Outgoing translating in push-to-talk with own
/// voice above silent; Incoming on for a call app whose name is forty characters; the Listening switch on; microphone
/// and headphones present with forty-character names; twenty of twenty utterances held. <i>Ordinary</i>: the same with
/// short names and the three optional hotkeys unassigned. Nothing is being captured.
/// </summary>
internal sealed class SessionFitStates
{
    public const string LongCallApp = "Studio Conference and Interpretation Desk";
    public const string LongMicrophone = "Studio Condenser Microphone (USB Audio 2)";
    public const string LongHeadphones = "Studio Monitor Headphones (USB Audio Dev)";

    private readonly AppRig rig;
    private readonly bool fullest;

    private SessionFitStates(AppRig rig, bool fullest)
    {
        this.rig = rig;
        this.fullest = fullest;
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
    }

    public static SessionFitStates Fullest(AppRig rig) => new(rig, fullest: true);

    public static SessionFitStates Ordinary(AppRig rig) => new(rig, fullest: false);

    /// <summary>The loaded page's messages, the state's hotkeys and the state's view.</summary>
    public PageStep[] Shown() => [.. rig.Sent.Select(Deliver), Deliver(Hotkeys()), Show()];

    /// <summary>The state's view, changed by <paramref name="change"/> first when one is given.</summary>
    public PageStep Show(Action<JsonObject>? change = null)
    {
        var view = View();
        change?.Invoke(view);
        return Deliver(view.ToJsonString());
    }

    public JsonObject View()
    {
        var view = rig.View.DeepClone().AsObject();
        view["outgoing"]!["mode"] = "translating";
        view["outgoing"]!["carriesOwnVoice"] = true;
        view["outgoingSettings"]!["captureStyle"] = "push-to-talk";
        view["outgoingSettings"]!["effectiveCaptureStyle"] = "push-to-talk";
        view["outgoingSettings"]!["originalVolume"] = 0.3;
        view["incoming"]!["on"] = true;
        view["incoming"]!["settings"]!["listening"] = true;
        view["incoming"]!["callApp"]!["name"] = fullest ? LongCallApp : "Discord";
        view["incoming"]!["callApp"]!["state"] = "present";
        view["microphone"]!["name"] = fullest ? LongMicrophone : "Headset Microphone";
        view["headphones"]!["name"] = fullest ? LongHeadphones : "Headphones";
        view["headphones"]!["present"] = true;
        // The fullest card tells a budget eviction too; the budget leaves at most one fewer than the length (P7).
        view["recentConversation"]!["count"] = fullest ? 19 : 20;
        view["recentConversation"]!["length"] = 20;
        view["recentConversation"]!["capEviction"] = fullest ? "oldest-dropped" : "none";
        view["recentConversation"]!["canEmpty"] = true;
        view["microphoneMeter"]!["capturing"] = false;
        return view;
    }

    public string Hotkeys()
    {
        var message = HotkeysPage.Latest(rig);
        var keys = new Dictionary<string, string>
        {
            ["push-to-talk"] = "F8",
            ["pass-through"] = "F9",
            ["off"] = "F10",
            ["cancel"] = "F11",
            ["incoming"] = "F12",
            ["clear-conversation"] = "F7",
            ["replay"] = "F6",
        };
        foreach (var row in message["rows"]!.AsArray())
        {
            var hotkey = (string)row!["hotkey"]!;
            var optional = hotkey is not ("push-to-talk" or "pass-through");
            row["words"] = fullest || !optional ? "Ctrl + Shift + " + keys[hotkey] : null;
        }

        return message.ToJsonString();
    }

    /// <summary>An outgoing refusal above the view, as a switch refused for want of every device sends it.</summary>
    public static JsonNode Refusal()
    {
        using var refused = new AppRig();
        refused.PageLoaded();
        refused.PageAsks("translating", 1);
        return refused.View["outgoing"]!["setback"]!.DeepClone();
    }

    /// <summary>
    /// Page script: <c>sideCards()</c> says which form shows, whether the column scrolls, and the size of every text and
    /// control in the side cards, keyed so the same element matches across runs; <c>report(value)</c> leaves a value in
    /// <c>#fit-report</c> for the run's document.
    /// </summary>
    public const string Inspection = """
        const side = document.querySelector('.side');
        function report(value) {
          let out = document.getElementById('fit-report');
          if (!out) { out = document.createElement('pre'); out.id = 'fit-report'; document.body.append(out); }
          out.textContent = JSON.stringify(value);
        }
        function keyOf(element) {
          if (element.id) return '#' + element.id;
          const card = element.closest('.side-card');
          const kind = element.tagName.toLowerCase() + [...element.classList].map(name => '.' + name).join('');
          return card.getAttribute('aria-label') + ' ' + kind + '[' + [...card.querySelectorAll(kind)].indexOf(element) + ']';
        }
        function sideCards() {
          const shown = element => element.getClientRects().length > 0 && getComputedStyle(element).visibility !== 'hidden';
          const fonts = {};
          for (const element of side.querySelectorAll('.side-card *')) {
            if (!shown(element) || element.matches('.icon, input, meter')) continue;
            if ([...element.childNodes].some(node => node.nodeType === Node.TEXT_NODE && node.textContent.trim())) {
              fonts[keyOf(element)] = getComputedStyle(element).fontSize;
            }
          }
          const heights = {};
          for (const element of side.querySelectorAll('.switch-track, .seg, .btn-small, .ctl, .mini-range')) {
            if (!shown(element)) continue;
            const box = element.getBoundingClientRect();
            heights[keyOf(element)] = element.matches('.switch-track') ? box.width + ' x ' + box.height : String(box.height);
          }
          return { compact: side.classList.contains('is-compact'), scrolls: side.scrollHeight > side.clientHeight + 1, fonts, heights };
        }
        """;
}
