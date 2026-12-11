using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The profile editor fits its text (L6, G17): the name has a row of its own above the two languages, so a long name
/// and "Mandarin Chinese" show whole at 1280 × 800, and so does a language as long as "Brazilian Portuguese"; a list box
/// cuts a longer choice with an ellipsis and keeps its whole text in its title. Mid-call at 800 × 580, with the
/// transcript docked, the context, its limit, the same-language note and the discard question are in view or reachable
/// by the dialog's own scroll, and Save and Cancel can be hit throughout. The context box keeps its padding under the
/// keyboard. Through the page's files in headless Edge with the browser's own key input, the composed app supplying the
/// view.
/// </summary>
public sealed class ProfileEditorFitPageTests
{
    private const string Name = "Work calls – Mandarin";
    private static readonly string LongContext = string.Join("\n", Enumerable.Range(1, 14).Select(line => $"Line {line}: we talk about the quarterly plan."));

    [Fact]
    public void A_long_name_and_Mandarin_Chinese_show_whole_at_1280_by_800()
    {
        var fit = OperateAtCssViewport(1280, 800, [.. App(translating: false), Click("profile-chip"), Click("profile-menu-edit")], Measure, page =>
            page.Evaluate<Dictionary<string, JsonElement>>("measureEditor()"));

        Assert.Equal(Name, fit["name"].GetString());
        Assert.True(fit["nameWhole"].GetBoolean(), "The name is cut.");
        Assert.Equal("Mandarin Chinese", fit["user"].GetString());
        Assert.True(fit["userWhole"].GetBoolean(), "Mandarin Chinese is cut.");
        Assert.True(fit["callWhole"].GetBoolean(), "English is cut.");
        Assert.Equal("ellipsis", fit["overflow"].GetString());
        Assert.Equal("Mandarin Chinese", fit["userTitle"].GetString());
    }

    // No engine offers Brazilian Portuguese yet: the page is handed a view whose languages include it.
    [Fact]
    public void A_language_as_long_as_Brazilian_Portuguese_shows_whole_at_1280_by_800()
    {
        PageStep[] steps = [.. App(translating: false, change: view =>
            view["profiles"]!["languages"]!.AsArray().Add(new JsonObject { ["id"] = "pt-BR", ["label"] = "Brazilian Portuguese" })),
            Click("profile-chip"), Click("profile-menu-edit"), ChooseOption("profile-call-language", "pt-BR")];
        var fit = OperateAtCssViewport(1280, 800, steps, Measure, page => page.Evaluate<Dictionary<string, JsonElement>>("measureEditor()"));

        Assert.Equal("Brazilian Portuguese", fit["call"].GetString());
        Assert.True(fit["callWhole"].GetBoolean(), "Brazilian Portuguese is cut.");
        Assert.Equal("Brazilian Portuguese", fit["callTitle"].GetString());
    }

    [Fact]
    public void Mid_call_at_800_by_580_every_part_of_the_editor_is_in_reach_and_Save_and_Cancel_can_be_hit()
    {
        var reach = OperateAtCssViewport(800, 580, [.. App(translating: true), Click("profile-chip"), Click("profile-menu-edit")], Measure, page =>
        {
            var found = new List<string>();
            void Check(string when, bool contextInView = true)
            {
                foreach (var fault in page.Evaluate<List<string>>($"reachFaults({(contextInView ? "true" : "false")})"))
                {
                    found.Add(when + ": " + fault);
                }
            }

            Check("opened");
            page.Evaluate<bool>("(() => { const call = document.getElementById('profile-call-language'); call.value = 'zh'; call.dispatchEvent(new Event('change', { bubbles: true })); return true; })()");
            Assert.True(page.Evaluate<bool>("!document.getElementById('profile-language-note').hidden && document.getElementById('profile-language-note').textContent.length > 0"));
            Check("same language");
            page.Key("x", 88);
            page.Key("Escape", 27);
            Assert.True(page.Evaluate<bool>("!document.getElementById('profile-discard').hidden"), "Escape did not ask.");
            // The question takes the body's lower part, so the context box is reached by the dialog's scroll there.
            Check("asked to discard", contextInView: false);
            return found;
        });

        Assert.True(reach.Count == 0, string.Join("\n", reach));
    }

    [Fact]
    public void The_context_box_keeps_its_padding_after_ArrowUp_to_the_first_line_and_after_Ctrl_End_then_Ctrl_Home()
    {
        var tops = OperateAtCssViewport(800, 580, [.. App(translating: true), Click("profile-chip"), Click("profile-menu-edit")], Measure, page =>
        {
            Assert.True(page.Evaluate<bool>("document.activeElement.id === 'profile-context' && document.activeElement.scrollHeight > document.activeElement.clientHeight"));
            for (var line = 0; line < 20; line++)
            {
                page.Key("ArrowUp", 38);
            }

            var afterArrows = page.Evaluate<double>("document.getElementById('profile-context').scrollTop");
            var caret = page.Evaluate<int>("document.getElementById('profile-context').selectionStart");
            page.Key("End", 35, control: true);
            var atEnd = page.Evaluate<double>("document.getElementById('profile-context').scrollTop");
            page.Key("Home", 36, control: true);
            return (afterArrows, caret, atEnd, afterHome: page.Evaluate<double>("document.getElementById('profile-context').scrollTop"));
        });

        Assert.True(tops.caret < 50, $"ArrowUp left the caret at {tops.caret}.");
        Assert.Equal(0, tops.afterArrows);
        Assert.True(tops.atEnd > 0);
        Assert.Equal(0, tops.afterHome);
    }

    private static PageStep[] App(bool translating, Action<JsonObject>? change = null)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var created = app.Settings.CreateProfile(Name, Language.MandarinChinese, Language.English, LongContext);
        Assert.True(created.IsSaved);
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        }

        app.Settle();
        var view = app.View.DeepClone().AsObject();
        change?.Invoke(view);
        return [.. app.Sent.Select(Deliver), Deliver(view.ToJsonString())];
    }

    /// <summary>
    /// <c>measureEditor()</c>: the name and both languages as shown, whether each shows whole, the list boxes' overflow
    /// and titles. <c>reachFaults(contextInView)</c>: each part of the editor neither in view nor reachable by the dialog's scroll,
    /// the context box's first 40 px out of the unscrolled view when asked, and each of Save and Cancel a hit test at its
    /// centre misses.
    /// </summary>
    private const string Measure = """
        function textWidth(element, text) {
          const canvas = textWidth.canvas || (textWidth.canvas = document.createElement('canvas'));
          const context = canvas.getContext('2d');
          context.font = getComputedStyle(element).font;
          return context.measureText(text).width;
        }
        function selectWhole(select) {
          const style = getComputedStyle(select);
          // The list box's arrow takes about 20 px of its content box.
          const room = select.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - 20;
          return textWidth(select, select.options[select.selectedIndex].text) <= room;
        }
        function measureEditor() {
          const name = document.getElementById('profile-name');
          const user = document.getElementById('profile-user-language');
          const call = document.getElementById('profile-call-language');
          return {
            name: name.value, nameWhole: name.scrollWidth <= name.clientWidth,
            user: user.options[user.selectedIndex].text, userWhole: selectWhole(user), userTitle: user.title,
            call: call.options[call.selectedIndex].text, callWhole: selectWhole(call), callTitle: call.title,
            overflow: getComputedStyle(user).textOverflow,
          };
        }
        function reachFaults(contextInView) {
          const faults = [];
          const body = document.querySelector('#profile-editor .dialog-body');
          const scrolls = ['auto', 'scroll'].includes(getComputedStyle(body).overflowY);
          const bodyBox = body.getBoundingClientRect();
          const parts = ['profile-name', 'profile-user-language', 'profile-call-language', 'profile-context', 'profile-context-limit', 'profile-language-note', 'profile-discard'];
          for (const id of parts) {
            const part = document.getElementById(id);
            if (!part || part.hidden || part.closest('[hidden]') || !part.getClientRects().length) continue;
            const box = part.getBoundingClientRect();
            const inView = box.top >= 0 && box.bottom <= innerHeight && box.left >= 0 && box.right <= innerWidth;
            const reachable = body.contains(part) && scrolls && box.left >= bodyBox.left - 1 && box.right <= bodyBox.right + 1;
            if (!inView && !reachable) faults.push(id + ' is out of reach at ' + Math.round(box.top) + '-' + Math.round(box.bottom));
          }
          const context = document.getElementById('profile-context').getBoundingClientRect();
          if (contextInView && (body.scrollTop !== 0 || context.top < bodyBox.top - 1 || context.top + 40 > bodyBox.bottom + 1))
            faults.push('the context box is not in view: ' + Math.round(context.top) + ' in ' + Math.round(bodyBox.top) + '-' + Math.round(bodyBox.bottom) + ', scrolled ' + body.scrollTop);
          const actions = [...document.querySelectorAll('#profile-editor .dialog-actions button, #profile-discard button')].filter(button => button.getClientRects().length);
          for (const button of actions) {
            const box = button.getBoundingClientRect();
            const x = box.left + box.width / 2, y = box.top + box.height / 2;
            if (y > innerHeight || y < 0) {
              if (!(body.contains(button) && scrolls)) faults.push(button.id + ' is out of view');
              continue;
            }
            const hit = document.elementFromPoint(x, y);
            if (!body.contains(button) && !(hit && (hit === button || button.contains(hit)))) faults.push('a hit at ' + button.id + ' returns ' + (hit ? hit.id || hit.className : 'nothing'));
          }
          return faults;
        }
        """;
}
