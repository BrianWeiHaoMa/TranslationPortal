using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

public sealed class ProfileIntentTests
{
    private static readonly TimeSpan WaitLimit = EventWait.Limit;

    [Fact]
    public void Page_selects_the_first_profile_on_creation_and_reopens_the_saved_profiles()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.PageLoaded();
            Assert.True(Ask(app, 1, "create-profile", Fields("First", "ja", "en", "One")));
            var first = Assert.Single(app.Settings.Current.Profiles);
            Assert.Equal(first.Id, (string?)app.View["profiles"]!["selectedId"]);
            Assert.True(Ask(app, 2, "create-profile", Fields("Second", "en", "zh", "Two")));
            var second = app.Settings.Current.Profiles[1];
            Assert.True(Ask(app, 3, "select-profile", Target(second.Id)));
            Assert.True(Ask(app, 4, "edit-profile", Fields("Second revised", "en", "ja", "Changed", second.Id)));
            Assert.Equal(first, app.Settings.Current.Profiles[0]);
            Assert.Equal(second.Id, app.Settings.Current.SelectedProfileId);
        }

        using var reopened = new AppRig(storage: storage);
        reopened.PageLoaded();
        var profiles = reopened.View["profiles"]!;
        Assert.Equal("First", (string?)profiles["items"]![0]!["name"]);
        var selected = profiles["items"]![1]!;
        Assert.Equal((string?)selected["id"], (string?)profiles["selectedId"]);
        Assert.Equal("Second revised", (string?)selected["name"]);
        Assert.Equal("Changed", (string?)selected["context"]);
        Assert.Equal("en", (string?)selected["userLanguage"]);
        Assert.Equal("ja", (string?)selected["callLanguage"]);
    }

    [Fact]
    public void After_a_restart_a_held_sentence_is_translated_under_the_restored_profile_with_its_context()
    {
        const string context = "My friend ミカ is always called Captain M in English.";
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage) { AcknowledgeEachEntry = true })
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            Assert.True(Ask(app, 1, "create-profile", Fields("Captain", "ja", "en", context)));
            Assert.True(Ask(app, 2, "create-profile", Fields("Plain", "ja", "en", "")));
            var captain = app.Settings.Current.Profiles.Single(profile => profile.Name == "Captain");
            var plain = app.Settings.Current.Profiles.Single(profile => profile.Name == "Plain");
            Assert.True(Ask(app, 3, "select-profile", Target(plain.Id)));
            app.Tap(KeyboardKey.F9);
            Assert.Equal("translating", app.Mode);
            app.Hold();
            app.Steps.EndRecognize("ミカが来た。");
            Assert.Equal("", app.Steps.EndTranslate("Mika is here.").Context);
            Assert.True(Ask(app, 4, "select-profile", Target(captain.Id)));
        }

        // The same data folder, started again: the saved selection and its context govern the first held sentence (G23).
        using var restarted = new AppRig(storage: storage) { AcknowledgeEachEntry = true };
        restarted.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
        restarted.Local.SetReady(true);
        restarted.PageLoaded();
        Assert.Equal("off", restarted.Mode);
        restarted.Tap(KeyboardKey.F9);
        Assert.Equal("translating", restarted.Mode);
        restarted.Hold();
        restarted.Steps.EndRecognize("ミカが来た。");
        var given = restarted.Steps.EndTranslate("Captain M is here.");
        Assert.Equal((Language.Japanese, Language.English, context), (given.From, given.To, given.Context));
        restarted.Steps.EndSynthesize();
        restarted.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)restarted.Entry(1)["outcome"]);
        Assert.Equal("Captain M is here.", (string?)restarted.Entry(1)["translated"]);
    }

    [Fact]
    public void Deleting_the_selected_profile_turns_translating_off_with_the_warning_and_remedy()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        var selected = app.Settings.Current.SelectedProfile!;
        Assert.True(Ask(app, 1, "create-profile", Fields("Other", "en", "ja", "")));
        Assert.True(Ask(app, 5, "create-profile", Fields("Keep", "zh", "en", "")));
        app.Tap(KeyboardKey.F9);
        app.Advance(TimeSpan.FromSeconds(1));
        var from = headphones.HandedToEveryStream.Length;
        Assert.True(Ask(app, 2, "delete-profile", Target(app.Settings.Current.Profiles[1].Id)));
        Assert.Equal("translating", app.Mode);
        Assert.Equal(selected.Id, (string?)app.View["profiles"]!["selectedId"]);
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        app.Settle();
        var page = HeadlessPage.Run(HeadlessPage.Deliver(app.View.ToJsonString()), HeadlessPage.Click("nav-profiles"));
        Assert.True(page.IsShown("outgoing-now"));
        Assert.Contains("your own voice", page.TextOf("outgoing-now"), StringComparison.Ordinal);
        Assert.Equal(selected.Name, page.TextOf("active-profile"));
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.All(headphones.HandedToEveryStream[from..], sample => Assert.Equal(0f, sample));

        Assert.True(Ask(app, 3, "delete-profile", Target(selected.Id)));
        Assert.Equal("off", app.Mode);
        Assert.Equal("Keep", Assert.Single(app.Settings.Current.Profiles).Name);
        Assert.Null(app.View["profiles"]!["selectedId"]);
        var setback = app.View["outgoing"]!["setback"]!;
        Assert.False((bool)setback["refused"]!);
        var item = Assert.Single(setback["items"]!.AsArray())!;
        Assert.Equal("profile", (string?)item["lack"]);
        Assert.Contains("select one", (string)item["remedy"]!, StringComparison.Ordinal);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Contains(headphones.HandedToEveryStream[from..], sample => sample != 0f);
        Assert.Empty(app.ClipFrames());
        Assert.False((bool)app.PageAsks("translating", 4)["accepted"]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Failed_profile_saves_keep_the_list_selection_and_running_mode(bool blockReplace)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);
        var prior = app.Settings.Current;
        using (blockReplace
            ? File.Open(Path.Combine(app.Settings.Folder, SettingsStore.FileName), FileMode.Open, FileAccess.Read, FileShare.Read)
            : app.DenyCreatingSettingsFiles())
        {
            Assert.False(Ask(app, 1, "create-profile", Fields("Unsaved", "en", "ja", "")));
            Assert.False(Ask(app, 2, "delete-profile", Target(prior.SelectedProfileId!)));
        }

        app.PageFails();
        var since = app.Sent.Count;
        app.PageLoaded();
        var recovered = HeadlessPage.Run([.. app.Sent.Skip(since).Select(HeadlessPage.Deliver), HeadlessPage.Click("nav-profiles")]);
        Assert.True(recovered.IsShown("save-feedback"));
        Assert.Contains("could not be saved", recovered.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Equal("translating", app.Mode);
        Assert.Same(prior, app.Settings.Current);
        Assert.Equal(prior.SelectedProfileId, (string?)app.View["profiles"]!["selectedId"]);
        Assert.Single(app.View["profiles"]!["items"]!.AsArray());
    }

    [Fact]
    public void The_host_counts_utf16_and_refuses_bad_pairs_and_malformed_arguments()
    {
        using var app = new AppRig();
        // No engine offers Mandarin Chinese here, so neither side of a profile may hold it (G4).
        app.Local.SetLanguages(Language.English, Language.Japanese);
        app.Gemini.SetLanguages(Language.English, Language.Japanese);
        app.PageLoaded();
        var context = new string('x', 1998) + "🎧";
        Assert.True(Ask(app, 1, "create-profile", Fields("At limit", "ja", "en", context)));
        Assert.False(Ask(app, 2, "create-profile", Fields("Over limit", "ja", "en", context + "x")));
        Assert.False(Ask(app, 3, "create-profile", Fields("Unsupported user language", "zh", "en", "")));
        Assert.False(Ask(app, 4, "create-profile", Fields("Unsupported call language", "en", "zh", "")));
        Assert.False(Ask(app, 5, "create-profile", Fields("Unknown language", "JA", "en", "")));
        Assert.False(Ask(app, 6, "edit-profile", Fields("Missing target", "ja", "en", "", "missing")));
        Assert.False(Ask(app, 7, "create-profile", new JsonObject { ["name"] = "Missing fields" }));
        Assert.False(Ask(app, 8, "select-profile", new JsonObject { ["id"] = 42 }));
        var profile = Assert.Single(app.Settings.Current.Profiles);
        Assert.Equal(context, profile.Context);
        Assert.Equal(profile.Id, app.Settings.Current.SelectedProfileId);
    }

    [Theory]
    [InlineData("\"context\":\"\\ud83d\"")]
    [InlineData("\"\\ud83d\":\"context\"")]
    public void A_half_character_in_a_page_submission_is_refused(string brokenMember)
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.PageSays($$$"""
            {"type":"intent","id":1,"name":"create-profile","arguments":{"name":"Broken","userLanguage":"ja","callLanguage":"en",{{{brokenMember}}}}}
            """);
        Assert.False((bool)Answer(app, 1)!["accepted"]!);
        Assert.Empty(app.Settings.Current.Profiles);
    }

    [Fact]
    public void The_window_confirms_a_profile_edit_after_the_saved_profile_governs_the_next_hold()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);
        var selected = app.Settings.Current.SelectedProfile!;
        var changed = Fields(selected.Name, "ja", "en", "New context", selected.Id);
        using var takingDocument = new ManualResetEventSlim();
        using var allowDocument = new ManualResetEventSlim();
        var reads = 0;
        app.Local.ReadingLanguages = () =>
        {
            // The save first reads the catalogue, then Directions reads it at the new stamp for the committed document.
            if (++reads == 2)
            {
                takingDocument.Set();
                allowDocument.Wait();
            }
        };
        try
        {
            app.WindowThread.Run(() => app.Host.Receive(Message(1, "edit-profile", changed)));
            Assert.True(takingDocument.Wait(WaitLimit), "Directions did not take the saved document.");
            Assert.Equal("New context", app.Settings.Current.SelectedProfile?.Context);
            app.WindowThread.Drain();
            Assert.Null(Answer(app, 1));
        }
        finally
        {
            allowDocument.Set();
        }

        Assert.True(SpinWait.SpinUntil(() => Answer(app, 1) is not null, WaitLimit), "No answer to the edit.");
        var delivered = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        var newView = delivered.FindIndex(message => (string?)message["type"] == "view"
            && message["profiles"]!["items"] is JsonArray { Count: > 0 } profiles
            && (string?)profiles[0]!["context"] == "New context");
        var answer = delivered.FindIndex(message => (string?)message["type"] == "answer" && (long?)message["id"] == 1);
        Assert.InRange(newView, 0, answer - 1);
        app.Hold();
        app.Steps.EndRecognize("Synthetic speech");
        Assert.Equal("New context", Assert.Single(app.Steps.Given<TranslateGiven>()).Context);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_queued_edit_is_saved_whichever_engine_is_effective_when_it_reaches_the_save(bool stillOffered)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var selected = app.Settings.Current.SelectedProfile!;
        app.Gemini.SetLanguages(stillOffered ? [Language.English, Language.Japanese] : [Language.English, Language.MandarinChinese]);
        app.Gemini.SetReady(true);
        app.PageLoaded();
        using var preparation = app.Gemini.HoldPreparation();
        app.PageChoosesEngine(EngineName.Gemini, 1);
        await preparation.Entered.WaitAsync(WaitLimit);
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);
        Assert.True(Ask(app, 2, "edit-profile", Fields(selected.Name, "ja", "en", "While Local is effective", selected.Id)));

        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var headphones = app.Edge.AddHeadphones();
        using var subscription = app.Settings.Subscribe(document =>
        {
            if (document.Headphones?.Id == headphones.Endpoint.Id)
            {
                entered.Set();
                release.Wait();
            }
        });
        try
        {
            app.WindowThread.Run(() => app.Host.Receive(Message(3, "choose-headphones", new JsonObject { ["endpointId"] = headphones.Endpoint.Id })));
            Assert.True(entered.Wait(WaitLimit), "The earlier save never reached Settings.");
            app.WindowThread.Run(() => app.Host.Receive(Message(4, "edit-profile", Fields(selected.Name, "ja", "en", "Queued edit", selected.Id))));
            preparation.Finish();
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        }
        finally
        {
            release.Set();
        }

        Assert.True(SpinWait.SpinUntil(() => Answer(app, 4) is not null, WaitLimit), "No answer to the queued edit.");
        // A profile with a language the selected engine does not offer stays saved; its direction lacks that language (G4, G21).
        Assert.True((bool)Answer(app, 4)!["accepted"]!);
        Assert.Equal("Queued edit", app.Settings.Current.SelectedProfile?.Context);
        if (!stillOffered)
        {
            Assert.False((bool)app.PageAsks("translating", 5)["accepted"]!);
            Assert.Contains("engine-language", app.View["outgoing"]!["setback"]!["items"]!.AsArray().Select(item => (string?)item!["lack"]));
        }
    }

    [Fact]
    public void Under_the_local_engine_a_profile_in_a_language_only_another_engine_offers_is_created_edited_and_shown()
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Language.English, Language.Japanese, Language.MandarinChinese, Language.Korean);
        app.PageLoaded();
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);

        Assert.True(Ask(app, 1, "create-profile", Fields("Seoul friends", "ko", "en", "")));
        var created = Assert.Single(app.Settings.Current.Profiles);
        Assert.Equal((Language.Korean, Language.English), (created.UserLanguage, created.CallLanguage));
        Assert.True(Ask(app, 2, "edit-profile", Fields("Seoul friends", "en", "ko", "Friends from Seoul.", created.Id)));
        var edited = Assert.Single(app.Settings.Current.Profiles);
        Assert.Equal((Language.English, Language.Korean, "Friends from Seoul."), (edited.UserLanguage, edited.CallLanguage, edited.Context));
        var shown = Assert.Single(app.View["profiles"]!["items"]!.AsArray())!;
        Assert.Equal(("en", "ko", "English → Korean"), ((string?)shown["userLanguage"], (string?)shown["callLanguage"], (string?)shown["languagePair"]));
    }

    [Theory]
    [InlineData("pt-BR")]
    [InlineData("KO")]
    [InlineData("Korean")]
    [InlineData("ar")]
    public void A_language_name_outside_those_translationportal_offers_is_refused_and_nothing_is_saved(string language)
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.PageLoaded();

        Assert.False(Ask(app, 1, "create-profile", Fields("Odd", language, "en", "")));
        Assert.False(Ask(app, 2, "create-profile", Fields("Odd", "en", language, "")));
        Assert.Empty(app.Settings.Current.Profiles);
    }

    [Fact]
    public void A_language_no_registered_engine_offers_is_neither_offered_nor_saved()
    {
        using var app = new AppRig();
        app.PageLoaded();

        Assert.DoesNotContain("ko", app.View["profiles"]!["languages"]!.AsArray().Select(language => (string?)language!["id"]));
        Assert.False(Ask(app, 1, "create-profile", Fields("Seoul friends", "ko", "en", "")));
        Assert.Empty(app.Settings.Current.Profiles);

        app.Gemini.SetLanguages(Language.English, Language.Japanese, Language.MandarinChinese, Language.Korean);
        app.WaitForView(view => view["profiles"]!["languages"]!.AsArray().Any(language => (string?)language!["id"] == "ko"));
        Assert.True(Ask(app, 2, "create-profile", Fields("Seoul friends", "ko", "en", "")));
    }

    [Fact]
    public void Page_selects_and_clears_a_separate_incoming_profile_persisting_and_emptying_conversation()
    {
        using var storage = new ScratchFolder();
        string p1;
        string p2;
        using (var app = new AppRig(storage: storage) { AcknowledgeEachEntry = true })
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            p1 = app.Settings.Current.SelectedProfileId!;
            Assert.True(Ask(app, 1, "create-profile", Fields("Incoming Mandarin", "zh", "en", "Keep concise.")));
            p2 = app.Settings.Current.Profiles[1].Id;

            // Start translating and voice one turn into RecentConversation.
            app.Tap(KeyboardKey.F9);
            app.Hold();
            app.Steps.EndRecognize("first");
            app.Steps.EndTranslate("first translated");
            app.Steps.EndSynthesize();
            app.Advance(TimeSpan.FromSeconds(1));

            // Bad arguments are refused.
            Assert.False(Ask(app, 2, "select-incoming-profile", Target("missing")));
            Assert.False(Ask(app, 3, "clear-incoming-profile", Target(p2)));

            // Selecting P2 for incoming persists, updates view.profiles.incomingId, and empties RecentConversation.
            Assert.True(Ask(app, 4, "select-incoming-profile", Target(p2)));
            Assert.Equal(p2, app.Settings.Current.IncomingProfileId);
            Assert.Equal(p2, (string?)app.View["profiles"]!["incomingId"]);

            app.Hold();
            app.Steps.EndRecognize("second");
            Assert.Empty(app.Steps.EndTranslate("second translated").Conversation);
            app.Steps.EndSynthesize();
            app.Advance(TimeSpan.FromSeconds(1));
        }

        // Persisted across restart; clearing returns to one shared profile.
        using (var reopened = new AppRig(storage: storage))
        {
            reopened.PageLoaded();
            Assert.Equal(p1, (string?)reopened.View["profiles"]!["selectedId"]);
            Assert.Equal(p2, (string?)reopened.View["profiles"]!["incomingId"]);
            Assert.True(Ask(reopened, 1, "clear-incoming-profile", new JsonObject()));
            Assert.Null(reopened.Settings.Current.IncomingProfileId);
            Assert.Null(reopened.View["profiles"]!["incomingId"]);
        }
    }

    internal static bool Ask(AppRig app, long id, string name, JsonObject arguments)
    {
        app.PageSays(Message(id, name, arguments));
        app.Settle();
        return (bool)Answer(app, id)!["accepted"]!;
    }

    private static JsonObject? Answer(AppRig app, long id) =>
        app.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).SingleOrDefault(message =>
            (string?)message["type"] == "answer" && (long?)message["id"] == id);

    private static string Message(long id, string name, JsonObject arguments) =>
        new JsonObject { ["type"] = "intent", ["id"] = id, ["name"] = name, ["arguments"] = arguments }.ToJsonString();

    private static JsonObject Target(string id) => new() { ["id"] = id };

    internal static JsonObject Fields(string name, string userLanguage, string callLanguage, string context, string? id = null)
    {
        var fields = new JsonObject
        {
            ["name"] = name,
            ["userLanguage"] = userLanguage,
            ["callLanguage"] = callLanguage,
            ["context"] = context,
        };
        if (id is not null)
        {
            fields["id"] = id;
        }

        return fields;
    }
}
