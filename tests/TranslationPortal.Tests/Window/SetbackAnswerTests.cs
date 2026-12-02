using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

public sealed class SetbackAnswerTests
{
    [Fact]
    public void Only_refusals_explained_by_a_setback_suppress_the_answer_note()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var refused = app.PageAsks("translating");
        Assert.NotNull(app.View["outgoing"]!["setback"]);
        Assert.True((bool?)refused["coveredBySetback"]);

        var covered = Run([.. app.Sent.Select(Deliver)]);
        Assert.True(covered.IsHidden("note"));
        Assert.False(covered.IsHidden("refusal"));

        var malformed = app.PageAsks("unavailable", 2);
        Assert.False((bool)malformed["accepted"]!);
        Assert.False((bool?)malformed["coveredBySetback"] ?? false);
        Assert.False(string.IsNullOrWhiteSpace((string?)malformed["reason"]));
        PageStep[] responses = [.. app.Sent.Select(Deliver)];
        var standalone = Run(responses);
        Assert.False(standalone.IsHidden("note"));
        Assert.Equal((string?)malformed["reason"], standalone.TextOf("note-text"));
        var dismissed = Run([.. responses, PointerClick("#note .message-close"), Deliver(app.View.ToJsonString())]);
        Assert.True(dismissed.IsHidden("note"));
    }
}
