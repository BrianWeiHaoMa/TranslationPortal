using System.Text.Json.Nodes;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Support;

/// <summary>General's export and import controls driven in the shipped page against the composed app (G31).</summary>
public static class SettingsFilePage
{
    // The page's steps, the host's handling of the one intent they post last, and the page shown the replies. A first ask
    // starts from everything the host sent so far; a later one continues the steps an earlier ask returned.
    public static (PageStep[] Steps, PageRun Shown) Ask(AppRig app, PageStep[] steps, string name, bool accepted)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(steps);
        app.Settle();
        PageStep[] prefix = steps[0].Kind == "deliver" ? steps : [.. app.Sent.Select(Deliver), .. steps];
        var asking = Run(prefix);
        var request = JsonNode.Parse(asking.Posted.Last(posted => posted.Contains("\"intent\"", StringComparison.Ordinal)))!.AsObject();
        Assert.Equal(name, (string?)request["name"]);
        // The page names no file and holds no document.
        Assert.Empty(request["arguments"]!.AsObject());
        var at = app.Sent.Count;
        // The intent's id is the page's own; the host answers it by that id.
        app.PageSays(request.ToJsonString());
        app.Settle();
        var replies = app.Sent.Skip(at).ToList();
        var answer = replies.Select(text => JsonNode.Parse(text)!.AsObject())
            .Single(message => (string?)message["type"] == WindowMessages.AnswerType);
        Assert.Equal(accepted, (bool)answer["accepted"]!);
        PageStep[] after = [.. prefix, .. replies.Select(Deliver)];
        return (after, Run(after));
    }
}
