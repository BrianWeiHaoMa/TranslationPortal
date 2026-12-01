using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Support;

/// <summary>Drives outgoing controls in the shipped page and hands its messages to the composed app.</summary>
public static class OutgoingControlsPage
{
    public const string Style = "outgoing-capture-style";
    public const string StylePushToTalk = "outgoing-capture-push-to-talk";
    public const string StyleOpenMic = "outgoing-capture-open-mic";
    public const string Pause = "open-mic-pause";
    public const string Maximum = "open-mic-maximum";
    public const string Voice = "outgoing-voice-volume";
    public const string Original = "outgoing-original-volume";
    public const string MonitorVolume = "monitor-volume";
    public const string LagLimit = "outgoing-lag-limit";
    public const string Outgoing = "nav-outgoing";
    public const string CaptureStatus = "capture-style-status";

    public static PageStep ChooseCaptureStyle(string style) => Click($"outgoing-capture-{style}");

    public static string SelectedCaptureStyle(PageRun page)
    {
        var matches = Regex.Matches(page.Dom, """<button\b[^>]*data-capture-style="([^"]+)"[^>]*>""");
        var selected = new List<string>();
        foreach (Match match in matches)
        {
            var tag = match.Value;
            var isChecked = tag.Contains("aria-checked=\"true\"", StringComparison.Ordinal);
            var hasSelectedClass = Regex.IsMatch(tag, "class=\"[^\"]*\\bis-selected\\b[^\"]*\"");
            Assert.Equal(isChecked, hasSelectedClass);
            if (isChecked)
            {
                selected.Add(match.Groups[1].Value);
            }
        }

        return Assert.Single(selected);
    }

    public static PageStep Show(AppRig app) => Deliver(app.View.ToJsonString());

    public static IEnumerable<string> Intents(PageRun page) =>
        page.Posted.Where(message => (string?)JsonNode.Parse(message)!["type"] == WindowMessages.IntentType);

    public static JsonObject Answer(AppRig app, long id) =>
        app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Single(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);

    public static int SendIntents(AppRig app, PageRun page, long firstId = 1)
    {
        var next = firstId;
        foreach (var text in Intents(page))
        {
            var intent = JsonNode.Parse(text)!.AsObject();
            intent["id"] = next;
            app.PageSays(intent.ToJsonString());
            var answer = Answer(app, next++);
            Assert.True((bool)answer["accepted"]!, answer.ToJsonString());
        }

        return (int)(next - firstId);
    }

    public static void StartTranslatingFromPage(AppRig app) =>
        Assert.Equal(1, SendIntents(app, Run(Show(app), ClickMode("translating")), 9));

    public static RecognizeGiven CompleteSpeech(AppRig app, string translation)
    {
        var captured = app.Steps.EndRecognize("テスト");
        app.Steps.EndTranslate(translation);
        const int endpointRate = 48_000;
        var clip = new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromMilliseconds(200), endpointRate), endpointRate);
        Assert.Equal(translation, app.Steps.EndSynthesize(clip).Text);
        return captured;
    }

    public static void AcknowledgeOnOutgoingView(AppRig app, int number, string translation)
    {
        var entry = app.Entry(number);
        var page = RunAtSize(800, 560, Show(app), Click(Outgoing), Deliver(entry.ToJsonString()));
        var acknowledgment = page.AcknowledgmentIndex(number, (int)entry["revision"]!);
        Assert.True(page.TranslationVisibleWhenPosted[acknowledgment]);
        Assert.Contains(translation, page.ShownWhenPosted[acknowledgment], StringComparison.Ordinal);
        app.PageSays(page.Posted[acknowledgment]);
    }
}
