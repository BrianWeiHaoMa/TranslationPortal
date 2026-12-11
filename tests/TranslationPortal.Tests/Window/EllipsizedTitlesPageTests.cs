using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Wherever a name can be cut with an ellipsis, its whole text is its title, and stays so when the text changes: the
/// three Audio lists after another device or program is chosen, the Active profiles pickers after a profile is renamed,
/// the Profile menu's items and the profile rows' context. Through the page's files in headless Edge, the composed app
/// supplying the view.
/// </summary>
public sealed class EllipsizedTitlesPageTests
{
    private const string FirstMicrophone = "Studio Condenser Microphone (USB Audio 2) – left channel input";
    private const string OtherMicrophone = "Headset Microphone (Realtek(R) High Definition Audio - USB Audio CODEC Wireless Headset)";

    [Fact]
    public void An_audio_list_names_its_shown_choice_whole_in_its_title_after_another_is_chosen()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        JsonObject Chosen(string id)
        {
            var view = app.View.DeepClone().AsObject();
            var microphone = view["microphone"]!.AsObject();
            microphone["options"] = new JsonArray(
                new JsonObject { ["id"] = "mic-first", ["name"] = FirstMicrophone },
                new JsonObject { ["id"] = "mic-other", ["name"] = OtherMicrophone });
            microphone["endpointId"] = id;
            microphone["name"] = id == "mic-first" ? FirstMicrophone : OtherMicrophone;
            microphone["present"] = true;
            return view;
        }

        var titles = OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Deliver(Chosen("mic-first").ToJsonString()), Deliver(Chosen("mic-other").ToJsonString()), Click("nav-audio-devices")], "",
            page => page.Evaluate<List<string[]>>("""
                ['microphone-choice', 'headphones-choice', 'call-app-choice'].map(id => {
                  const select = document.getElementById(id);
                  return [id, select.title, select.options[select.selectedIndex]?.text ?? ''];
                })
                """));

        Assert.All(titles, title => Assert.Equal(title[2], title[1]));
        Assert.Contains(OtherMicrophone, titles[0][1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_renamed_profile_is_named_whole_in_the_pickers_title_and_menu_items_and_rows_carry_their_whole_text()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "We are playing Apex Legends with friends from work.").IsSaved);
        app.PageLoaded();
        app.Settle();
        var renamed = app.View.DeepClone().AsObject();
        renamed["profiles"]!["items"]![0]!["name"] = "Apex Legends ranked evenings with the Tuesday group";

        var titles = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(renamed.ToJsonString()), Click("nav-profiles"), Click("profile-chip")], "",
            page => page.Evaluate<List<string[]>>("""
                [...document.querySelectorAll('#active-profile-outgoing, #profile-menu .menu-item-name, .profile-list .preview')]
                  .map(element => [element.id || element.className, element.title, element.tagName === 'SELECT' ? element.options[element.selectedIndex].text : element.textContent])
                """));

        Assert.True(titles.Count >= 3, string.Join(", ", titles.Select(title => title[0])));
        Assert.All(titles, title => Assert.Equal(title[2], title[1]));
        Assert.Contains("Tuesday group", titles[0][1], StringComparison.Ordinal);
    }
}
