using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Composed check through <see cref="AppRig"/> and <see cref="HeadlessPage"/> for product Done-when check 7 (G24, G25, R8):
/// listening <c>Heard</c> question feeding outgoing pronoun translation, emptying recent conversation, selecting another
/// engine clearing recent conversation, and restarting with Listening saved on recognizing nothing until the user's
/// first committed direction switch.
/// </summary>
public sealed class ListeningAcceptanceTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    private static JsonObject SendIntent(AppRig app, long id, string name, JsonObject? arguments = null)
    {
        app.PageSays(new JsonObject
        {
            ["type"] = WindowMessages.IntentType,
            ["id"] = id,
            ["name"] = name,
            ["arguments"] = arguments ?? new JsonObject(),
        }.ToJsonString());
        return app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
    }

    [Fact]
    public void Product_check_7_listening_feeds_recent_conversation_clears_on_empty_and_engine_change_and_waits_for_first_switch_after_restart()
    {
        using var folder = new ScratchFolder();
        {
            using var app = new AppRig(storage: folder) { AcknowledgeEachEntry = true };
            app.MakeEverythingPresent();
            app.Gemini.SetReady(true);
            var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
            app.Settle();
            app.PageLoaded();

            Assert.True((bool)SendIntent(app, 1, "choose-call-app", new() { ["path"] = Discord.Path })["accepted"]!);
            Assert.True((bool)SendIntent(app, 2, "set-incoming-pause", new() { ["value"] = "200" })["accepted"]!);
            Assert.True((bool)SendIntent(app, 3, "set-listening", new() { ["value"] = "true" })["accepted"]!);
            Assert.Equal(SettingsRules.DefaultRecentConversationLength, app.Settings.Current.RecentConversationLength);

            // Switch outgoing to Translating (incoming stays off) -> unlocks Listening.
            Assert.True((bool)app.PageAsks("translating", id: 4)["accepted"]!);
            Assert.False((bool)app.View["incoming"]!["on"]!);
            Assert.True((bool)app.View["incoming"]!["listeningActive"]!);

            // Friend asks "Has your sister found her keys?" -> transcript shows it Heard, not voiced.
            discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
            app.Advance(TimeSpan.FromMilliseconds(1500));
            app.Steps.EndRecognize("Has your sister found her keys?");
            app.Settle();
            Assert.Equal("heard", (string?)app.Entry(1)["outcome"]);
            Assert.Equal("Has your sister found her keys?", (string?)app.Entry(1)["recognized"]);

            // User answers 「まだ探している」 -> outgoing translate receives the Heard question in conversation.
            app.Hold();
            app.Steps.EndRecognize("まだ探している");
            var firstOutgoing = app.Steps.EndTranslate("She is still looking for them.");
            Assert.Equal(
                [new ConversationTurn(Direction.Incoming, "Has your sister found her keys?", null)],
                firstOutgoing.Conversation);
            app.Steps.EndSynthesize();
            app.Advance(TimeSpan.FromMilliseconds(400));
            Assert.Equal("voiced", (string?)app.Entry(2)["outcome"]);

            // Empty recent conversation -> repeating the answer receives an empty conversation.
            Assert.True((bool)SendIntent(app, 5, "empty-conversation")["accepted"]!);
            app.Hold();
            app.Steps.EndRecognize("まだ探している");
            var afterEmpty = app.Steps.EndTranslate("Still looking.");
            Assert.Empty(afterEmpty.Conversation);
            app.Steps.EndSynthesize();
            app.Advance(TimeSpan.FromMilliseconds(400));

            // Friend asks again; once transcript shows it, user selects another engine (Gemini) and answers -> empty conversation.
            discord.LoopbackEndpoint.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
            app.Advance(TimeSpan.FromMilliseconds(1500));
            app.Steps.EndRecognize("Has your sister found her keys?");
            app.Settle();
            Assert.Equal("heard", (string?)app.Entry(4)["outcome"]);

            Assert.True((bool)SendIntent(app, 6, "choose-engine", new() { ["engine"] = "gemini" })["accepted"]!);
            app.WaitForView(view => (string?)view["engine"]?["name"] == "gemini");
            app.Settle();
            app.Hold();
            app.Steps.EndRecognize("まだ探している");
            var afterEngineSwitch = app.Steps.EndTranslate("Still looking.");
            Assert.Empty(afterEngineSwitch.Conversation);
            app.Steps.EndSynthesize();
            app.Advance(TimeSpan.FromMilliseconds(400));

            // Verify the rendered page shows Listening in header and Heard on entry 1.
            var rendered = Run([.. app.Sent.Select(Deliver)]);
            Assert.False(rendered.IsHidden("listening-indicator"));
            Assert.Equal("Heard", rendered.TextOf("entry-1-outcome"));
        }

        // Restart with Listening still saved on: friend's speech appears only after the user's first committed direction switch (G25).
        using var restarted = new AppRig(storage: folder) { AcknowledgeEachEntry = true };
        restarted.MakeEverythingPresent();
        restarted.Gemini.SetReady(true);
        var discordRestarted = restarted.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        restarted.Settle();
        restarted.PageLoaded();

        Assert.True((bool)restarted.View["incoming"]!["settings"]!["listening"]!);
        Assert.False((bool)restarted.View["incoming"]!["listeningActive"]!);
        Assert.Null(discordRestarted.LoopbackEndpoint);
        Assert.Empty(restarted.EntriesSent);

        // User's first committed switch (Pass-through) unlocks Listening -> friend's speech now appears as Heard.
        Assert.True((bool)restarted.PageAsks("pass-through", id: 1)["accepted"]!);
        restarted.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        Assert.True((bool)restarted.View["incoming"]!["listeningActive"]!);
        Assert.NotNull(discordRestarted.LoopbackEndpoint);

        discordRestarted.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        restarted.Advance(TimeSpan.FromMilliseconds(1500));
        restarted.Steps.EndRecognize("Can you hear me now?");
        restarted.Settle();

        Assert.Equal("heard", (string?)restarted.Entry(1)["outcome"]);
        Assert.Equal("Can you hear me now?", (string?)restarted.Entry(1)["recognized"]);
    }
}
