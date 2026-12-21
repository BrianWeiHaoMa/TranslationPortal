using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Checked switches default to teal and only Incoming-owned switches use violet, determined by belonging to
/// Incoming rather than by card or per-switch non-Incoming ID overrides (G32).
/// </summary>
public sealed class SwitchAccentPageTests
{
    [Theory]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.Light)]
    public void Every_switch_checks_in_teal_except_Incoming_owned_switches_including_a_newly_added_switch(ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var second = app.Settings.CreateProfile("Second profile", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectIncomingProfile(second).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        Assert.True(app.Settings.SetPushToTalkTapsCancel(true).IsSaved);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks(10, "start-headphone-test")["accepted"]!);
        app.Settle();

        var view = app.View.DeepClone().AsObject();
        view["startWithWindows"] = new JsonObject { ["on"] = true, ["available"] = true, ["note"] = "" };

        RunAtCssViewport(1280, 800,
        [
            .. app.Sent.Select(Deliver),
            Deliver(view.ToJsonString()),
            Click("profile-chip"),
            Inspect(true),
        ], """
            function inspectPage() {
              function probe(prop, token) {
                const el = document.createElement('span');
                el.style[prop] = 'var(' + token + ')';
                document.body.append(el);
                const val = getComputedStyle(el)[prop];
                el.remove();
                return val;
              }
              const tealFill = probe('backgroundColor', '--teal-fill');
              const tealEdge = probe('borderTopColor', '--teal');
              const violetFill = probe('backgroundColor', '--violet-fill');
              const violetEdge = probe('borderTopColor', '--violet');

              // A newly added switch outside any card must default to teal (proving no per-id or per-card override rule).
              const added = document.createElement('button');
              added.type = 'button';
              added.id = 'synthetic-future-switch';
              added.className = 'switch-track';
              added.setAttribute('role', 'switch');
              added.setAttribute('aria-checked', 'true');
              document.body.append(added);

              const incomingIds = new Set(['listening', 'session-listening', 'context-listening', 'separate-incoming-toggle', 'profile-menu-separate']);
              const requiredIds = [
                'listening', 'session-listening', 'context-listening', 'separate-incoming-toggle', 'profile-menu-separate',
                'headphone-test-switch', 'close-to-tray-switch', 'start-with-windows-switch',
                'push-to-talk-taps-switch', 'synthetic-future-switch',
              ];
              const tracks = [...document.querySelectorAll('.switch-track')];
              const seen = new Set();
              const errors = [];
              for (const track of tracks) {
                const owner = track.matches('button.switch-track') ? track
                  : (track.previousElementSibling?.matches('.switch-input') ? track.previousElementSibling : track.closest('[aria-checked]'));
                const id = owner?.id || '(unnamed)';
                seen.add(id);
                const checked = owner instanceof HTMLInputElement ? owner.checked : owner?.getAttribute('aria-checked') === 'true';
                if (!checked) {
                  errors.push('Switch ' + id + ' was not checked during audit');
                  continue;
                }
                const style = getComputedStyle(track);
                const expectViolet = incomingIds.has(id);
                const wantFill = expectViolet ? violetFill : tealFill;
                const wantEdge = expectViolet ? violetEdge : tealEdge;
                if (style.backgroundColor !== wantFill || style.borderTopColor !== wantEdge) {
                  errors.push(id + ' checked as ' + style.backgroundColor + ' / ' + style.borderTopColor
                    + ', expected ' + (expectViolet ? 'violet' : 'teal') + ' (' + wantFill + ' / ' + wantEdge + ')');
                }
              }
              for (const id of requiredIds) {
                if (!seen.has(id)) errors.push('Required switch #' + id + ' was missing from the audit');
              }
              added.remove();
              if (errors.length) throw new Error(errors.join('\n'));
            }
            """);
    }
}
