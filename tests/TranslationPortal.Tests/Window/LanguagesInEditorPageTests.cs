using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The profile editor under an engine that lacks a language (G4, G16): both pickers list every language some engine
/// offers, those the selected engine lacks under their own heading and still choosable; a line under the pickers names
/// the engine that offers a chosen one, in its place whether said or not; a Korean profile opens with Korean chosen and
/// its context edit saves Korean. Operated in headless Edge with the browser's own pointer and keys, the composed app
/// answering the page's intents.
/// </summary>
public sealed class LanguagesInEditorPageTests
{
    private const string Picked = """
        (id => { const select = document.getElementById(id); return [select.value, select.selectedOptions[0]?.textContent ?? '']; })
        """;

    private static AppRig EveryLanguageOnGemini(bool korean)
    {
        var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        if (korean)
        {
            var created = app.Settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "Friends from Seoul.");
            Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        }

        app.PageLoaded();
        app.Settle();
        return app;
    }

    private static string[] Chosen(PointerSession page, string id) => page.Evaluate<string[]>(Picked + "('" + id + "')");

    // The intent the page posted last under `name`, handed to the composed app; the app's answer and view go back to the page.
    private static JsonObject Answer(AppRig app, PointerSession page, string name)
    {
        var intent = page.Intents().Select(text => JsonNode.Parse(text)!.AsObject()).Last(each => (string?)each["name"] == name);
        var at = app.Sent.Count;
        app.PageSays(intent.ToJsonString());
        app.Settle();
        foreach (var message in app.Sent.Skip(at))
        {
            page.Deliver(message);
        }

        return intent;
    }

    [Fact]
    public void Under_the_local_engine_a_Korean_profile_opens_with_Korean_and_saves_a_context_edit_keeping_Korean()
    {
        using var app = EveryLanguageOnGemini(korean: true);
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("profile-chip"), Click("profile-menu-edit")], "", page =>
        {
            var opened = Chosen(page, "profile-user-language");
            var saveAtOpen = page.Evaluate<string[]>("[String(document.getElementById('save-profile').disabled), document.getElementById('save-profile').title]");
            var note = page.TextOf("profile-engine-note");
            page.ClickId("profile-context");
            page.Key("End", 0x23, control: true);
            page.TypeText("!");
            var saveAfterTyping = page.Evaluate<bool>("document.getElementById('save-profile').disabled");
            page.ClickId("save-profile");
            var intent = Answer(app, page, "edit-profile");
            page.ClickId("nav-profiles");
            return (opened, saveAtOpen, note, saveAfterTyping, intent, Row: page.Evaluate<string>(
                "Array.from(document.querySelectorAll('#profile-list .sub')).map(sub => sub.textContent).find(words => words.includes('Korean')) ?? ''"));
        });

        Assert.Equal(["ko", "Korean"], seen.opened);
        Assert.Equal(["true", "Nothing changed yet."], seen.saveAtOpen);
        Assert.Equal("Gemini offers Korean; Local engine does not.", seen.note);
        Assert.False(seen.saveAfterTyping, "One character typed in Context leaves Save unavailable.");
        Assert.Equal("ko", (string?)seen.intent["arguments"]!["userLanguage"]);
        Assert.Equal("en", (string?)seen.intent["arguments"]!["callLanguage"]);
        var saved = app.Settings.Current.Profiles.Single(profile => profile.Name == "Seoul friends");
        Assert.Equal((Language.Korean, Language.English, "Friends from Seoul.!"), (saved.UserLanguage, saved.CallLanguage, saved.Context));
        Assert.Equal("You speak Korean → the call hears English", seen.Row);
    }

    [Fact]
    public void Under_the_local_engine_a_new_profile_takes_Korean_by_keys_from_the_lacking_group_and_saves_it()
    {
        using var app = EveryLanguageOnGemini(korean: false);

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-profiles"), Click("new-profile")], "", page =>
        {
            var groups = page.Evaluate<string[][]>("""
                Array.from(document.getElementById('profile-user-language').children).filter(each => each.tagName === 'OPTGROUP')
                  .map(group => [group.label, ...Array.from(group.children).map(option => option.textContent + (option.disabled ? ' (disabled)' : ''))])
                """);
            var contextTop = page.Evaluate<double>("document.getElementById('profile-context').getBoundingClientRect().top");
            var lineBefore = page.TextOf("profile-engine-note");
            page.ClickId("profile-name");
            page.TypeText("Seoul friends");
            page.Evaluate<bool>("(document.getElementById('profile-user-language').focus(), true)");
            page.KeyWithText("k", 0x4B, "k");
            var picked = Chosen(page, "profile-user-language");
            var line = page.TextOf("profile-engine-note");
            var contextTopAfter = page.Evaluate<double>("document.getElementById('profile-context').getBoundingClientRect().top");
            page.Evaluate<bool>("(document.getElementById('profile-call-language').focus(), true)");
            page.KeyWithText("e", 0x45, "e");
            page.ClickId("save-profile");
            var intent = Answer(app, page, "create-profile");
            return (groups, contextTop, lineBefore, picked, line, contextTopAfter, intent);
        });

        Assert.Equal(
            [
                ["Offered by Local engine", "English", "Japanese", "Mandarin Chinese"],
                [
                    "Not offered by Local engine", "Korean", "Spanish", "Brazilian Portuguese", "French", "German", "Russian", "Italian",
                    "Polish", "Turkish", "Vietnamese", "Indonesian", "Dutch", "Hindi", "Cantonese", "Filipino",
                ],
            ],
            seen.groups);
        Assert.Equal("", seen.lineBefore);
        Assert.Equal(["ko", "Korean"], seen.picked);
        Assert.Equal("Gemini offers Korean; Local engine does not.", seen.line);
        Assert.Equal(seen.contextTop, seen.contextTopAfter);
        Assert.Equal("ko", (string?)seen.intent["arguments"]!["userLanguage"]);
        var saved = app.Settings.Current.Profiles.Single(profile => profile.Name == "Seoul friends");
        Assert.Equal((Language.Korean, Language.English), (saved.UserLanguage, saved.CallLanguage));
    }

    [Fact]
    public void Selecting_Gemini_with_the_editor_open_moves_the_marks_and_keeps_the_draft()
    {
        using var app = EveryLanguageOnGemini(korean: true);

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("profile-chip"), Click("profile-menu-edit")], "", page =>
        {
            page.ClickId("profile-context");
            page.TypeText("Draft words. ");
            var at = app.Sent.Count;
            Assert.True((bool)app.PageAsks(950, "choose-engine", new JsonObject { ["engine"] = "gemini" })["accepted"]!);
            // Gemini is in effect only once its preparation, off the page's thread, is done.
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
            foreach (var message in app.Sent.Skip(at))
            {
                page.Deliver(message);
            }

            return (Groups: page.Evaluate<int>("document.querySelectorAll('#profile-user-language optgroup, #profile-call-language optgroup').length"),
                Disabled: page.Evaluate<int>("document.querySelectorAll('#profile-user-language option:disabled').length"),
                Picked: Chosen(page, "profile-user-language"),
                Line: page.Evaluate<string[]>("[document.getElementById('profile-engine-note').textContent, String(document.getElementById('profile-engine-note').hidden)]"),
                Context: page.Evaluate<string>("document.getElementById('profile-context').value"),
                Open: page.Evaluate<bool>("!document.getElementById('profile-editor').hidden"));
        });

        Assert.True(seen.Open);
        Assert.Equal(0, seen.Groups);
        Assert.Equal(1, seen.Disabled);
        Assert.Equal(["ko", "Korean"], seen.Picked);
        Assert.Equal(["", "true"], seen.Line);
        Assert.Contains("Draft words. ", seen.Context, StringComparison.Ordinal);
    }
}
