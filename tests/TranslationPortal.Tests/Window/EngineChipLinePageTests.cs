using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The header's Engine chip says its engine, whether it is local or cloud, and what it lacks on one line inside its box
/// (G1), in every state the chip has, under the local engine, Gemini and the stand-in catalogue's longest name, at
/// `1280 × 800`, `964 × 800` and `800 × 580`: "Local engine" and "Gemini" stay whole, a word that does not fit is cut with
/// a sign and said whole on hover and in the chip's text, and no state moves the chip or the header's other controls.
/// </summary>
public sealed class EngineChipLinePageTests
{
    private const long Total = 4L * 1024 * 1024;

    private static string Models(bool ready, bool onDisk, long? arrived = null, string? failure = null, bool removing = false) =>
        WindowMessages.LocalModels(new LocalModelsState(ready, onDisk, Total, arrived, failure), removing);

    private static string Key(string engine, bool stored, bool isChecked) => new JsonObject
    {
        ["type"] = EngineMessages.CloudKeyType,
        ["engine"] = engine,
        ["stored"] = stored,
        ["checked"] = stored && isChecked,
        ["lastFour"] = stored ? "WX12" : null,
        ["busy"] = false,
        ["feedback"] = null,
    }.ToJsonString();

    // `view` with `name` in effect, as the host says it once that engine's preparation ended.
    private static string Selecting(string view, string name, string label, bool isLocal, bool ready)
    {
        var shown = JsonNode.Parse(view)!.AsObject();
        var engine = shown["engine"]!.AsObject();
        engine["name"] = name;
        engine["label"] = label;
        engine["isLocal"] = isLocal;
        engine["ready"] = ready;
        engine["unreadyReason"] = ready ? null : label + " is not ready.";
        engine["savedName"] = name;
        engine["preparingSubject"] = null;
        return shown.ToJsonString();
    }

    // What is wrong with the chip as the user now sees it, and where it and its neighbours stand.
    private const string Faults = """
        ((label, kind, cause, whole) => {
          const faults = [];
          const chip = document.getElementById('engine-chip');
          const name = document.getElementById('engine-name');
          const kindTag = document.getElementById('engine-kind');
          const readiness = document.getElementById('engine-readiness');
          const box = chip.getBoundingClientRect();
          const at = label + ' / ' + (cause || 'ready') + ': ';
          if (name.textContent !== label || kindTag.textContent !== kind || readiness.textContent !== (cause || readiness.textContent))
            faults.push(at + 'the chip says ' + name.textContent + ' / ' + kindTag.textContent + ' / ' + readiness.textContent);
          const shown = readiness.getClientRects().length > 0;
          if (shown !== Boolean(cause)) faults.push(at + 'the cause is ' + (shown ? 'shown' : 'not shown'));
          if (chip.scrollWidth > chip.clientWidth + 1) faults.push(at + 'the chip overflows by ' + (chip.scrollWidth - chip.clientWidth) + ' px');
          const parts = [name, kindTag, ...(shown ? [readiness.parentElement] : [])].map((part) => [part, part.getBoundingClientRect()]);
          let right = box.left;
          for (const [part, rect] of parts) {
            const id = part.id || part.className;
            if (rect.width < 1) faults.push(at + id + ' is cut to nothing');
            if (rect.left < right - 0.5) faults.push(at + id + ' is not after the part before it on one line');
            right = rect.right;
            if (rect.left < box.left - 0.5 || rect.right > box.right + 0.5 || rect.top < box.top - 0.5 || rect.bottom > box.bottom + 0.5)
              faults.push(at + id + ' leaves the chip');
            const middle = rect.top + rect.height / 2;
            if (Math.abs(middle - (box.top + box.height / 2)) > 2) faults.push(at + id + ' is not on the chip\'s line');
          }
          // Cut by any fraction of a pixel, as the ellipsis shows it: the text's own width against its box's.
          const cut = (element) => {
            const words = document.createRange();
            words.selectNodeContents(element);
            return words.getBoundingClientRect().width > element.getBoundingClientRect().width + 0.01;
          };
          if (cut(kindTag)) faults.push(at + 'the kind is cut');
          if ((label === 'Local engine' || label === 'Gemini') && cut(name)) faults.push(at + 'the name is cut');
          if ((whole || box.width >= 280) && shown && cut(readiness)) faults.push(at + 'the cause is cut where the chip has room');
          for (const [element, words] of [[name, label], [readiness, cause]]) {
            if (words && cut(element)) {
              if (!chip.title.includes(words)) faults.push(at + words + ' is cut without its whole text on hover');
              if (getComputedStyle(element).textOverflow !== 'ellipsis') faults.push(at + words + ' is cut without a sign');
            }
          }
          if (shown && readiness.parentElement.getBoundingClientRect().width < 6) faults.push(at + 'the cause has no sign left');
          if (!chip.textContent.includes(label + kind + (cause || ''))) faults.push(at + 'the chip\'s text is not its whole words: ' + chip.textContent);
          const place = ['#engine-chip', '#profile-chip', '.status .mode', '.status .incoming-mode'].map((selector) => {
            const rect = document.querySelector(selector).getBoundingClientRect();
            return selector + ' ' + [rect.left, rect.top, rect.width, rect.height].map(Math.round).join(',');
          }).join(' | ');
          return { faults, place };
        })
        """;

    private sealed record Seen(string[] Faults, string Place);

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(964, 800)]
    [InlineData(800, 580)]
    // Either side of each width where the chip's icon, its whole cause or its own width changes.
    [InlineData(957, 580)]
    [InlineData(958, 580)]
    [InlineData(1079, 580)]
    [InlineData(1080, 580)]
    [InlineData(1123, 580)]
    [InlineData(1124, 580)]
    [InlineData(1314, 800)]
    [InlineData(1315, 800)]
    public void Every_state_says_name_kind_and_cause_on_one_line_and_moves_nothing(int width, int height)
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        rig.Settle();
        var composition = rig.View.ToJsonString();
        var catalogue = StandInEngineCatalogue.WithCatalogue(composition);
        var longest = StandInEngineCatalogue.Providers.MaxBy(provider => provider.Label.Length)!;
        // At 964 px the chip has the room for its longest cause; wherever it is 280 px wide, too (the check reads it).
        var whole = width == 964;
        (string[] Messages, string Label, string Kind, string Cause)[] states =
        [
            ([Key("gemini", false, false), Models(false, false), Selecting(composition, "local", "Local engine", true, false)], "Local engine", "Local", "Not downloaded"),
            ([Models(false, true, arrived: (long)(Total * 0.365))], "Local engine", "Local", "36%"),
            ([Models(false, true, failure: LocalModelDownloadFailure.Network)], "Local engine", "Local", "Failed"),
            ([Models(false, true, removing: true)], "Local engine", "Local", "Removing…"),
            ([Models(true, true), Selecting(composition, "local", "Local engine", true, true)], "Local engine", "Local", ""),
            ([Selecting(composition, "gemini", "Gemini", false, false)], "Gemini", "Cloud", "No key"),
            ([Key("gemini", true, false), Selecting(composition, "gemini", "Gemini", false, true)], "Gemini", "Cloud", "Unchecked"),
            ([Key("gemini", true, true)], "Gemini", "Cloud", ""),
            ([.. StandInEngineCatalogue.KeyStates(), Key(longest.Name, true, false), Selecting(catalogue, longest.Name, longest.Label, false, true)], longest.Label, "Cloud", "Unchecked"),
            ([Key(longest.Name, false, false), Selecting(catalogue, longest.Name, longest.Label, false, false)], longest.Label, "Cloud", "No key"),
            ([Key(longest.Name, true, true), Selecting(catalogue, longest.Name, longest.Label, false, true)], longest.Label, "Cloud", ""),
            ([Selecting(catalogue, "local", "Local engine", true, false), Models(false, false)], "Local engine", "Local", "Not downloaded"),
        ];

        var seen = OperateAtCssViewport(width, height, [.. rig.Sent.Select(Deliver)], "", page => states.Select(state =>
        {
            foreach (var message in state.Messages)
            {
                page.Deliver(message);
            }

            var arguments = string.Join(", ", new object[] { state.Label, state.Kind, state.Cause, whole }.Select(value => JsonSerializer.Serialize(value)));
            return page.Evaluate<Seen>(Faults + "(" + arguments + ")");
        }).ToArray());

        Assert.True(seen.All(state => state.Faults.Length == 0), string.Join(Environment.NewLine, seen.SelectMany(state => state.Faults)));
        Assert.Single(seen.Select(state => state.Place).Distinct());
    }
}
