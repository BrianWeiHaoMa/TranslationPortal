using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Whether an engine is ready (G21) is said once on the page: through a key's save and its removal, the header's chip,
/// the engine's card in Engines and Session's Engine row say the same at every message the composition sends, in the
/// order it sends them, and a stored key that could not be checked says Unchecked in each.
/// </summary>
public sealed class EngineStatesAgreePageTests
{
    private const string Candidate = "synthetic-agreement-key-M3N4";

    // Each place's word for the selected engine (ready, unchecked, or not ready) against the host's latest word on it,
    // and Gemini's Select, while Gemini is not the engine in effect, against Gemini's.
    private const string Inspection = """
        function inspectPage({ Step, Expect, GeminiReady }) {
          const label = document.getElementById('engine-name').textContent;
          const card = [...document.querySelectorAll('.engine-card')].find(item => item.querySelector('h2').textContent === label);
          if (!card) throw new Error('Step ' + Step + ': no card for ' + label);
          const word = text => text === 'Unchecked' ? 'unchecked' : text === 'Ready' ? 'ready' : 'not ready';
          const cause = document.getElementById('engine-readiness');
          const chip = cause.hidden || cause.textContent === '' ? 'ready' : word(cause.textContent);
          const pill = word(card.querySelector('.card-head .state').textContent);
          const row = word(document.getElementById('setup-engine-state').textContent);
          if (chip !== Expect || pill !== Expect || row !== Expect)
            throw new Error('Step ' + Step + ', ' + label + ': host ' + Expect + ', chip ' + chip + ', card ' + pill + ', Session ' + row);
          if (GeminiReady !== null) {
            const offered = !document.getElementById('select-gemini').hidden || !document.getElementById('select-gemini-badge').hidden;
            if (offered !== GeminiReady) throw new Error('Step ' + Step + ': Gemini ready ' + GeminiReady + ' but Select offered ' + offered);
          }
          window.__said = (window.__said || []).concat([label + ':' + chip]);
          document.body.dataset.said = window.__said.join('|');
        }
        """;

    // The host's latest word on each engine's readiness, and on whether its stored key is unchecked, message by message.
    private sealed class HostWord
    {
        private readonly Dictionary<string, bool> ready = [];
        private readonly Dictionary<string, bool> isUnchecked = [];
        private string selected = "";

        public void Take(string text)
        {
            var message = JsonNode.Parse(text)!.AsObject();
            switch ((string?)message["type"])
            {
                case WindowMessages.ViewType:
                    selected = (string)message["engine"]!["name"]!;
                    foreach (var engine in message["engines"]!.AsArray())
                    {
                        ready[(string)engine!["name"]!] = (bool)engine["ready"]!;
                    }

                    break;
                case EngineMessages.CloudKeyType:
                    var name = (string)message["engine"]!;
                    ready[name] = (bool)message["stored"]!;
                    isUnchecked[name] = (bool)message["stored"]! && !(bool)message["checked"]!;
                    break;
                case WindowMessages.LocalModelsType:
                    ready["local"] = (bool)message["ready"]!;
                    break;
            }
        }

        public PageStep Said(int step) => Inspect(new
        {
            Step = step,
            Expect = !ready.GetValueOrDefault(selected) ? "not ready" : isUnchecked.GetValueOrDefault(selected) ? "unchecked" : "ready",
            GeminiReady = selected == "gemini" ? (bool?)null : ready.GetValueOrDefault("gemini"),
        });
    }

    [Fact]
    public void Through_a_key_save_and_its_removal_the_chip_the_card_and_Session_say_the_hosts_latest_word_at_every_message()
    {
        var engine = new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved)),
        };
        var source = ScriptedModelSource.ThreeFiles();
        using var app = new AppRig(gemini: engine, openLocalModels: path => Open(path, source), scriptedCloud: true);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        var loaded = app.Sent.Count;
        app.PageSays(AppRig.EnterGeminiKey(900, Candidate));
        app.Settle();
        var saved = app.Sent.Count;
        app.PageSays(new JsonObject
        {
            ["type"] = WindowMessages.IntentType,
            ["id"] = 901,
            ["name"] = CloudKeyIntents.RemoveName,
            ["arguments"] = new JsonObject { ["engine"] = "gemini" },
        }.ToJsonString());
        app.Settle();

        // The save selected Gemini, which then lost its key: both changes are walked message by message.
        Assert.Equal("gemini", (string?)app.View["engine"]!["name"]);
        var host = new HostWord();
        foreach (var message in app.Sent.Take(loaded))
        {
            host.Take(message);
        }

        PageStep[] steps = [.. app.Sent.Take(loaded).Select(Deliver), host.Said(loaded),
            .. app.Sent.Skip(loaded).SelectMany((message, index) =>
            {
                host.Take(message);
                return new[] { Deliver(message), host.Said(loaded + index + 1) };
            })];
        var page = RunAtCssViewport(1280, 800, steps, Inspection);

        var said = page.Dom;
        Assert.Contains("data-said=\"", said, StringComparison.Ordinal);
        var words = said.Split("data-said=\"")[1].Split('"')[0].Split('|');
        Assert.Equal(app.Sent.Count - loaded + 1, words.Length);
        Assert.Equal("Local engine:not ready", words[0]);
        Assert.Contains("Gemini:unchecked", words[..(saved - loaded + 1)]);
        Assert.Equal("Gemini:not ready", words[^1]);
    }
}
