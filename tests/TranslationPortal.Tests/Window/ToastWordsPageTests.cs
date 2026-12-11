using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// What a confirmation's toast says when a narrow window cuts it: what happened leads, the cleared conversation memory
/// (G24) and the cloud key the file holds not (G31) included, so a long profile name, file name or key is what is cut,
/// whole on hover. A selection's confirmation and the clearing it caused stay one toast however their messages arrive.
/// </summary>
public sealed class ToastWordsPageTests : IDisposable
{
    private const int Lifetime = 4000;

    // Seventy characters each.
    private const string LongName = "Work calls – Mandarin Chinese & English interpretation for client meet";
    private const string LongFile = "translation-portal-workstation-backup-2026-12-10-mandarin-e.tpsettings";
    private const string LongKey = "Launch the Second Programmable Application Key on the Keyboard's Rows";

    private readonly ScratchFolder elsewhere = new();

    public void Dispose() => elsewhere.Dispose();

    // A name of seventy characters fits beside a profile's outcome at 800 px; one of a hundred is cut, after the outcome.
    [Theory]
    [InlineData("select", "Conversation memory cleared · Profile selected: ", 70)]
    [InlineData("select", "Conversation memory cleared · Profile selected: ", 100)]
    [InlineData("delete", "Conversation memory cleared · Profile deleted: ", 70)]
    [InlineData("delete", "Conversation memory cleared · Profile deleted: ", 100)]
    [InlineData("export", "Everything saved was exported, with no cloud key, to ", 70)]
    [InlineData("hotkey", "The cancel hotkey is now ", 70)]
    public void At_800_x_580_a_confirmation_shows_what_happened_and_only_its_long_name_is_cut(string act, string outcome, int nameLength)
    {
        Assert.Equal(70, LongName.Length);
        Assert.Equal(70, LongFile.Length);
        var profileName = (LongName + " – " + LongName)[..nameLength];
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        // Conversation memory fills only while translating.
        if (act is "select" or "delete")
        {
            Assert.True((bool)app.PageAsks("translating", id: 1)["accepted"]!);
        }

        PageStep[] steps;
        string named;
        switch (act)
        {
            case "select":
                var chosen = app.Settings.CreateProfile(profileName, Language.Japanese, Language.English, "").ProfileId!;
                VoiceOne(app);
                Assert.True((bool)app.PageAsks(900, "select-profile", new() { ["id"] = chosen })["accepted"]!);
                (steps, named) = ([.. app.Sent.Select(Deliver)], $"“{profileName}”");
                break;
            case "delete":
                var deleted = app.Settings.CreateProfile(profileName, Language.Japanese, Language.English, "").ProfileId!;
                Assert.True(app.Settings.SelectProfile(deleted).IsSaved);
                app.Settle();
                VoiceOne(app);
                Assert.True((bool)app.PageAsks(900, "delete-profile", new() { ["id"] = deleted })["accepted"]!);
                (steps, named) = ([.. app.Sent.Select(Deliver)], $"“{profileName}”");
                break;
            case "export":
                app.FileNaming.NamedPath = elsewhere.File(LongFile);
                (steps, named) = (SettingsFilePage.Ask(app, [Click("nav-general"), Click("export-settings")], SettingsFileIntents.ExportName, accepted: true).Steps, LongFile);
                break;
            default:
                app.Keyboard.KeyNames[(KeyboardKey.F7.ScanCode, KeyboardKey.F7.Extended, 0)] = LongKey;
                Assert.True(Assign(app, "cancel", id: 900));
                Assert.Equal(LongKey, Words(PressForAssignment(app, KeyboardKey.F7), "cancel"));
                (steps, named) = ([.. app.Sent.Select(Deliver)], LongKey);
                break;
        }

        RunAtCssViewport(800, 580, [.. steps, Inspect(new { outcome, whole = outcome + named, cut = nameLength > 70 || act == "export" })], """
            function inspectPage({ outcome, whole, cut }) {
              const toasts = [...document.querySelectorAll('.toast')].filter(toast => toast.getClientRects().length > 0);
              if (toasts.length !== 1) throw new Error(toasts.length + ' toasts show');
              const words = toasts[0].querySelector('.toast-words');
              if (words.textContent !== whole || toasts[0].title !== whole) throw new Error('The toast says "' + words.textContent + '"');
              if (cut !== words.scrollWidth > words.clientWidth + 0.5) throw new Error('"' + whole + '" is ' + (cut ? 'not ' : '') + 'cut at ' + innerWidth);
              // The characters left of the ellipsis, which takes the last few pixels of the box.
              const box = words.getBoundingClientRect();
              const text = words.firstChild;
              const range = document.createRange();
              let seen = 0;
              for (; seen < text.length; seen++) {
                range.setStart(text, seen);
                range.setEnd(text, seen + 1);
                if (range.getBoundingClientRect().right > box.right - 12) break;
              }
              const visible = text.data.slice(0, seen);
              if (!visible.startsWith(outcome)) throw new Error('At ' + innerWidth + ' x ' + innerHeight + ' the toast shows only "' + visible + '"');
            }
            """);
    }

    [Fact]
    public void An_engine_selection_named_as_being_prepared_before_its_save_answers_keeps_its_toast_and_takes_the_clearing()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var selected = SelectionConfirmations.Engine(EngineName.Gemini).Reason!;
        var merged = SelectionConfirmations.ClearedClause + " · " + selected;
        PageStep[] confirmed = [.. app.Sent.Select(Deliver), InstallPageTimers(), Preparing(app, EngineName.Gemini), Saved(selected, EngineName.Gemini)];
        Assert.Equal([selected], ToastsShown(Run([.. confirmed, AdvancePageTimers(Lifetime * 5)])));

        PageStep[] tookEffect = [.. confirmed, AdvancePageTimers(Lifetime * 5), Emptied(EngineName.Gemini), Preparing(app, null)];
        Assert.Equal([merged], ToastsShown(Run(tookEffect)));
        Assert.Equal([merged], ToastsShown(Run([.. tookEffect, AdvancePageTimers(Lifetime - 1)])));
        Assert.Empty(ToastsShown(Run([.. tookEffect, AdvancePageTimers(Lifetime)])));
    }

    [Fact]
    public void An_engine_selection_replaced_by_another_confirmation_still_says_the_clearing_when_it_comes()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var selected = SelectionConfirmations.Engine(EngineName.Gemini).Reason!;
        PageStep[] replaced = [.. app.Sent.Select(Deliver), InstallPageTimers(), Saved(selected, EngineName.Gemini), Preparing(app, EngineName.Gemini),
            AdvancePageTimers(1000), Deliver(WindowMessages.SaveFeedback([], SaveFeedback.ChangeSaved))];
        Assert.Equal([SaveFeedback.ChangeSaved], ToastsShown(Run(replaced)));

        // The other confirmation is not held by the engine's preparation, and the clearing is said whenever it comes.
        Assert.Empty(ToastsShown(Run([.. replaced, AdvancePageTimers(Lifetime)])));
        const string alone = "Conversation memory cleared for the new engine.";
        Assert.Equal([alone], ToastsShown(Run([.. replaced, Emptied(EngineName.Gemini), Preparing(app, null)])));
        Assert.Equal([alone], ToastsShown(Run([.. replaced, AdvancePageTimers(Lifetime * 5), Emptied(EngineName.Gemini), Preparing(app, null)])));
    }

    private static void VoiceOne(AppRig app)
    {
        app.Hold();
        app.Steps.EndRecognize("Hello");
        app.Steps.EndTranslate("Hi");
        app.Steps.EndSynthesize();
        app.Acknowledge(1);
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (int)app.View["recentConversation"]!["count"]!);
    }

    private static PageStep Preparing(AppRig app, EngineName? engine)
    {
        var view = app.View.DeepClone().AsObject();
        view["engine"]!["preparingSubject"] = engine is { } named ? SelectionConfirmations.Subject(named) : null;
        return Deliver(view.ToJsonString());
    }

    private static PageStep Saved(string words, EngineName engine) =>
        Deliver(WindowMessages.SaveFeedback([], words, SelectionConfirmations.Subject(engine)));

    private static PageStep Emptied(EngineName engine) => Deliver(new JsonObject
    {
        ["type"] = ConversationMessages.EmptiedType,
        ["text"] = "Conversation memory cleared for the new engine.",
        ["clause"] = SelectionConfirmations.ClearedClause,
        ["subject"] = SelectionConfirmations.Subject(engine),
    }.ToJsonString());
}
