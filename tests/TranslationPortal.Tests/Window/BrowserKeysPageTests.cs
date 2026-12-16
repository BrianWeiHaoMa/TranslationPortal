using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Operated page checks (real pointer and key input) proving that browser refresh, print, and developer-tools keys are
/// prevented on the page without losing an open profile draft, while Ctrl+F and text-editing shortcuts remain allowed
/// (F3, G16, S9).
/// </summary>
public sealed class BrowserKeysPageTests
{
    [Fact]
    public void Refresh_print_and_devtools_keys_are_prevented_and_preserve_an_open_profile_draft_while_find_and_editing_stay_allowed()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.Evaluate<bool>("""
                window.observedKeys = [];
                window.unloaded = 0;
                window.addEventListener('beforeunload', () => window.unloaded++);
                window.addEventListener('keydown', (event) => {
                  window.observedKeys.push({
                    key: event.key,
                    ctrl: event.ctrlKey,
                    shift: event.shiftKey,
                    prevented: event.defaultPrevented,
                  });
                });
                true
                """);

            // Open the profile editor and type an unsaved draft with real pointer and keyboard input.
            page.ClickId("nav-profiles");
            page.ClickId("edit-profile-0");
            Assert.Equal("profile-name", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("a", 0x41, control: true);
            page.Key("Backspace", 0x08);
            page.TypeText("Unsaved Draft");
            Assert.Equal("Unsaved Draft", page.Evaluate<string>("document.getElementById('profile-name').value"));

            // Every browser refresh, print, and DevTools shortcut must be default-prevented and leave the draft untouched.
            page.Evaluate<bool>("(window.observedKeys.length = 0, true)");
            page.Key("F5", 0x74);
            page.Key("F5", 0x74, control: true);
            page.Key("r", 0x52, control: true);
            page.Key("R", 0x52, control: true, shift: true);
            page.Key("p", 0x50, control: true);
            page.Key("F12", 0x7B);
            page.Key("I", 0x49, control: true, shift: true);

            var suppressed = page.Evaluate<bool[]>("window.observedKeys.map((entry) => entry.prevented)");
            Assert.Equal(7, suppressed.Length);
            Assert.All(suppressed, Assert.True);
            Assert.Equal(0, page.Evaluate<int>("window.unloaded"));
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-editor').hidden"));
            Assert.Equal("Unsaved Draft", page.Evaluate<string>("document.getElementById('profile-name').value"));

            // Ctrl+F and clipboard/editing shortcuts must NOT be prevented.
            page.Evaluate<bool>("(window.observedKeys.length = 0, true)");
            page.Key("f", 0x46, control: true);
            page.Key("a", 0x41, control: true);
            page.Key("c", 0x43, control: true);
            page.Key("v", 0x56, control: true);
            var allowed = page.Evaluate<bool[]>("window.observedKeys.map((entry) => entry.prevented)");
            Assert.Equal(4, allowed.Length);
            Assert.All(allowed, Assert.False);
            return true;
        });
    }
}
