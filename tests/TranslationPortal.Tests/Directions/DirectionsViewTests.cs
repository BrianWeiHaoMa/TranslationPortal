using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>What Directions' view state says beside the mode: the selected engine and whether it is local or cloud (G1), and intents it cannot act on.</summary>
public sealed class DirectionsViewTests
{
    [Fact]
    public void The_view_names_the_selected_engine_and_whether_it_is_local_or_cloud_following_a_saved_change()
    {
        using var rig = new DirectionsRig();

        Assert.Equal(EngineName.Local, rig.View.Engine);
        Assert.True(rig.View.EngineIsLocal);

        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();
        Assert.Equal(EngineName.Gemini, rig.View.Engine);
        Assert.False(rig.View.EngineIsLocal);
    }

    [Fact]
    public void A_view_is_sent_only_when_it_changes()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var sent = rig.Views.Count;

        rig.Release(HotkeyAction.PassThrough);
        rig.Local.SetReady(true);
        rig.Settle();

        Assert.Equal(sent, rig.Views.Count);
        Assert.All(rig.Views.Zip(rig.Views.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
    }

    [Theory]
    [InlineData("outgoing-mode", "mode", "loud")]
    [InlineData("outgoing-mode", "kind", "off")]
    [InlineData("incoming-mode", "mode", "loud")]
    [InlineData("incoming-mode", "kind", "off")]
    [InlineData("unknown-mode", "mode", "off")]
    public void An_intent_it_cannot_act_on_is_refused_with_a_reason_and_changes_nothing(string name, string argument, string value)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var before = rig.View;

        var answer = rig.Ask(new Intent(name, new Dictionary<string, string> { [argument] = value }));

        Assert.False(answer.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(answer.Reason));
        Assert.Equal(before, rig.View);
    }

    [Fact]
    public async Task An_intent_handed_once_directions_has_stopped_is_refused_at_once_rather_than_left_unanswered()
    {
        var rig = new DirectionsRig();
        rig.Dispose();

        var answer = rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off));

        Assert.True(answer.IsCompleted);
        Assert.False((await answer).Accepted);
    }
}
