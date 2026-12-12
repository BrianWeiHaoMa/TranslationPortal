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
/// Cross-checks the tray menu's words against the shipped page's header for the same view, with one cloud provider
/// through the composition and with several engines from the stand-in catalogue.
/// </summary>
public sealed class TrayMenuHeaderWordsPageTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void The_tray_menu_matches_the_headers_words_with_one_provider_and_with_several_engines()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Gemini.SetReady(true);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 11)["accepted"]!);
        var view = LatestView(app);

        var header = ReadHeaderWords([.. app.Sent.Select(Deliver)]);
        var menu = TrayMenu.ItemsFor(view, startWithWindows: null);
        var sections = menu.Where(item => item.Act == TrayMenuAct.None && item.Children.Count > 0).ToList();
        Assert.Equal(header.GroupLabels, sections.Select(section => section.Text));

        var outgoingMenu = sections.Single(section => section.Text == header.GroupLabels[0]).Children;
        Assert.Equal(header.Outgoing.Select(button => (button.Text, button.Active)),
            outgoingMenu.Select(item => (item.Text, item.Checked)));

        var incomingMenu = sections.Single(section => section.Text == header.GroupLabels[1]).Children;
        Assert.Equal(header.Incoming.Select(button => (button.Text, button.Active)),
            incomingMenu.Select(item => (item.Text, item.Checked)));

        var engineMenu = sections.Single(section => section.Text == header.GroupLabels[2]).Children;
        Assert.Equal(header.Engines, engineMenu.Select(item => item.Text));
        Assert.Equal(header.SelectedEngine, Assert.Single(engineMenu, item => item.Checked).Text);

        var multiHeader = ReadHeaderWords([.. StandInEngineCatalogue.Messages(app.Sent).Select(Deliver)]);
        IReadOnlyList<TrayEngineChoice> manyEngines =
        [
            new("local", WindowMessages.EngineLabel(EngineName.Local), IsReady: true),
            .. StandInEngineCatalogue.Providers.Select(provider => new TrayEngineChoice(provider.Name, provider.Label, provider.Stored)),
        ];
        var manyMenu = TrayMenu.ItemsFor(view, startWithWindows: null, manyEngines)
            .Single(item => item.Text == "Engine").Children;

        Assert.Equal(multiHeader.Engines, manyMenu.Select(item => item.Text));
        Assert.Equal(multiHeader.SelectedEngine, Assert.Single(manyMenu, item => item.Checked).Text);
        Assert.Equal(TrayMenuAct.None, manyMenu.Single(item => item.Text == multiHeader.SelectedEngine).Act);
        Assert.Equal(TrayMenuAct.Ask, manyMenu.Single(item => item.Text == "Aurora").Act);
        Assert.Equal(TrayMenuAct.ReadyEngine, manyMenu.Single(item => item.Text == "Cirrus").Act);
        Assert.Equal("cirrus", manyMenu.Single(item => item.Text == "Cirrus").Engine);
    }

    private static HeaderWords ReadHeaderWords(PageStep[] steps) =>
        OperateAtCssViewport(1280, 800, steps, "", page =>
        {
            page.ClickId("engine-chip");
            return page.Evaluate<HeaderWords>("""
                (() => {
                  const groupLabels = Array.from(document.querySelectorAll('header.status .status-group > .status-label'),
                    (el) => el.childNodes[0].textContent.trim());
                  const outgoing = Array.from(document.querySelectorAll('.mode [data-mode]'),
                    (el) => ({ text: el.textContent.trim(), active: el.getAttribute('aria-pressed') === 'true' }));
                  const incoming = Array.from(document.querySelectorAll('.incoming-mode [data-incoming]'),
                    (el) => ({ text: el.textContent.trim(), active: el.getAttribute('aria-pressed') === 'true' }));
                  const selectedEngine = document.getElementById('engine-name').textContent.trim();
                  const engines = Array.from(document.querySelectorAll('#engine-menu [id^="engine-menu-"]:not(#engine-menu-manage)'),
                    (el) => Array.from(el.childNodes).filter((node) => node.nodeType === Node.TEXT_NODE).map((node) => node.textContent).join('').trim());
                  return { groupLabels, outgoing, incoming, selectedEngine, engines };
                })()
                """);
        });

    private static DirectionsView LatestView(AppRig app)
    {
        app.Settle();
        app.WindowThread.Drain();
        DirectionsView? view = null;
        app.WindowThread.Run(() => view = app.Host.LatestView);
        return view!;
    }

    private sealed record ButtonWord(string Text, bool Active);

    private sealed record HeaderWords(
        string[] GroupLabels, ButtonWord[] Outgoing, ButtonWord[] Incoming, string SelectedEngine, string[] Engines);
}
