using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Voices under an engine offering eighteen languages (G7, G29): the switcher stays one row down to the smallest window and
/// at the larger text size, the governing languages one click away with their roles, every other language one choice
/// in the list after them; a language reached from the list shows its card, takes a chosen voice and a sample request,
/// and stays shown when a view arrives; Used now's lines still open their language. Operated in headless Edge with the
/// browser's own pointer and keys, the composed app answering the page's intents.
/// </summary>
public sealed class VoicesManyLanguagesPageTests
{
    private const string Switcher = """
        (() => {
          const switcher = document.querySelector('.voice-language-switch');
          const children = Array.from(switcher.children);
          const tops = new Set(children.map(child => Math.round(child.getBoundingClientRect().top)));
          const box = switcher.getBoundingClientRect();
          const inside = children.every(child => { const each = child.getBoundingClientRect(); return each.left >= box.left - 0.5 && each.right <= box.right + 0.5; });
          return [String(tops.size), String(inside && switcher.scrollWidth <= switcher.clientWidth + 1),
            ...children.filter(child => child.tagName === 'BUTTON').map(child => child.textContent + '|' + (child.scrollWidth <= child.clientWidth + 1 || child.title === child.textContent)),
            'list:' + Array.from(document.getElementById('voice-language-others').options).map(option => option.textContent).join(',')];
        })()
        """;

    private static AppRig KoreanAndEnglishUnderGemini(TextSize size)
    {
        var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        var created = app.Settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks(950, "choose-engine", new JsonObject { ["engine"] = "gemini" })["accepted"]!);
        // Gemini is in effect only once its preparation, off the page's thread, is done.
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        return app;
    }

    private static void Answer(AppRig app, PointerSession page, string name)
    {
        var intent = page.Intents().Select(text => JsonNode.Parse(text)!.AsObject()).Last(each => (string?)each["name"] == name);
        var at = app.Sent.Count;
        app.PageSays(intent.ToJsonString());
        app.Settle();
        foreach (var message in app.Sent.Skip(at))
        {
            page.Deliver(message);
        }
    }

    // The first shown element matching `selector`, scrolled into view and clicked at its middle with the real pointer.
    private static void ClickFirstShown(PointerSession page, string selector)
    {
        var middle = page.Evaluate<double[]>("(() => { const element = Array.from(document.querySelectorAll(" + System.Text.Json.JsonSerializer.Serialize(selector)
            + ")).find(each => each.checkVisibility()); element.scrollIntoView({ block: 'nearest' }); const box = element.getBoundingClientRect();"
            + " return [box.left + box.width / 2, box.top + box.height / 2]; })()");
        AssertHits(page, selector, middle);
        page.Move(middle[0], middle[1]);
        page.Press(middle[0], middle[1]);
        page.Release(middle[0], middle[1]);
    }

    // What the pointer would land on at `middle` is the target or inside it; otherwise, what covers it.
    private static void AssertHits(PointerSession page, string selector, double[] middle) => Assert.Equal("",
        page.Evaluate<string>("(() => { const at = document.elementFromPoint(" + middle[0].ToString(System.Globalization.CultureInfo.InvariantCulture) + ", "
            + middle[1].ToString(System.Globalization.CultureInfo.InvariantCulture) + "); const target = Array.from(document.querySelectorAll("
            + System.Text.Json.JsonSerializer.Serialize(selector) + ")).find(each => each.checkVisibility());"
            + " return at && (at === target || target.contains(at)) ? '' : " + System.Text.Json.JsonSerializer.Serialize(selector)
            + " + ' is covered by ' + (at ? at.tagName + '#' + at.id + '.' + at.className : 'nothing'); })()"));

    private static string Shown(PointerSession page) =>
        page.Evaluate<string>("Array.from(document.querySelectorAll('.voice-language')).filter(card => !card.hidden).map(card => card.id).join(',')");

    [Theory]
    [InlineData(1280, 800, TextSize.Standard)]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void The_switcher_is_one_row_and_every_language_is_reached_by_pointer_and_keys(int width, int height, TextSize size)
    {
        using var app = KoreanAndEnglishUnderGemini(size);

        var seen = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click("nav-voices")], "", page =>
        {
            var switcher = page.Evaluate<string[]>(Switcher);
            var opened = Shown(page);
            ClickFirstShown(page, "#voice-language-ko");
            var byPointer = Shown(page);
            page.Evaluate<bool>("(document.getElementById('voice-language-others').focus(), true)");
            page.KeyWithText("b", 0x42, "b");
            var byKeys = (Shown(page), page.Evaluate<string>("document.getElementById('voice-language-others').value"));
            ClickFirstShown(page, "#voices-pt .voice-use");
            Answer(app, page, "choose-voice");
            var afterView = Shown(page);
            ClickFirstShown(page, "#voices-pt .voice-sample");
            var sample = page.Intents().Select(text => JsonNode.Parse(text)!).Last(each => (string?)each["name"] == "sample-voice");
            ClickFirstShown(page, "#voices-used-incoming button");
            return (switcher, opened, byPointer, byKeys, afterView, sample, usedNow: Shown(page));
        });

        Assert.Equal("1", seen.switcher[0]);
        Assert.Equal("True", seen.switcher[1], ignoreCase: true);
        Assert.Equal(["English· the call hears you|true", "Korean· you hear the call|true"], seen.switcher[2..4].Select(each => each.Replace("|True", "|true", StringComparison.Ordinal)));
        Assert.Equal(
            "list:16 more languages,Japanese,Mandarin Chinese,Spanish,Brazilian Portuguese,French,German,Russian,Italian,"
            + "Polish,Turkish,Vietnamese,Indonesian,Dutch,Hindi,Cantonese,Filipino",
            seen.switcher[4]);
        Assert.Equal("voices-en", seen.opened);
        Assert.Equal("voices-ko", seen.byPointer);
        Assert.Equal(("voices-pt", "pt"), seen.byKeys);
        Assert.Equal("voices-pt", seen.afterView);
        Assert.Equal("pt-voice-2", app.Settings.Current.VoiceFor(EngineName.Gemini, Language.BrazilianPortuguese));
        Assert.Equal("pt", (string?)seen.sample["arguments"]!["language"]);
        Assert.Equal("voices-ko", seen.usedNow);
    }
}
