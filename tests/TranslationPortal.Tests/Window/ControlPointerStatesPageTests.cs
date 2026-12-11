using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Every control answers the pointer: on every view of the live and first-run setups, in both themes, each enabled
/// control of every family looks different hovered than at rest, and pressed than hovered, read while the browser
/// itself holds the pointer over it and down on it; a disabled one looks the same in all three. Text stays at least
/// 4.5:1 hovered and pressed; the selected rail item has a leading accent and differs from a hovered one; a pressed
/// segment differs from a hovered one. The looks change over 120 ms, and at once under reduced motion. Through the
/// page's files in headless Edge, the composed app supplying the view.
/// </summary>
public sealed class ControlPointerStatesPageTests
{
    private static readonly string[] Families =
        ["button", "segment", "choice card", "switch", "slider", "rail item", "chip", "menu item", "entry button", "tab"];

    public static TheoryData<string, string> Setups() => new()
    {
        { "live", "dark" }, { "live", "light" }, { "first-run", "dark" }, { "first-run", "light" },
    };

    [Theory]
    [MemberData(nameof(Setups))]
    public void Every_family_changes_under_a_held_pointer_and_a_disabled_control_does_not(string setup, string theme)
    {
        var families = new HashSet<string>();
        var faults = OperateAtCssViewport(1280, 800, ControlCensus.Setup(setup, theme), ControlCensus.Inspection, page =>
        {
            var found = new List<string>();
            var seen = new HashSet<string>();
            var chosenSegments = new HashSet<string>();
            var hoveredSegments = new HashSet<string>();
            page.Evaluate<object>("tpCensus.quiet()");
            foreach (var view in ControlCensus.Views)
            {
                page.Evaluate<bool>(ControlCensus.Open(view));
                foreach (var control in page.Evaluate<List<Control>>("tpCensus.controls()").Where(control => control.Family != ""))
                {
                    if (control.Family == "menu item" || seen.Add(view[^1] + control.Key) is false)
                    {
                        continue;
                    }

                    var looks = Operate(page, control);
                    found.AddRange(Judge($"{setup} {theme} {view[^1]}", control, looks));
                    if (control.Family == "segment" && !control.Disabled)
                    {
                        (control.Selected ? chosenSegments : hoveredSegments).Add(control.Selected ? looks.Rest.Look : looks.Hovered.Look);
                    }
                    if (!control.Disabled)
                    {
                        families.Add(control.Family);
                    }
                }
            }

            // The Profile chip's menu, opened as a click opens it, for its items; a press outside it closes it, so it is
            // opened again before each item.
            const string OpenMenu = "document.getElementById('nav-session').click(); if (document.getElementById('profile-menu').hidden) document.getElementById('profile-chip').click(); tpCensus.settle()";
            page.Evaluate<bool>(OpenMenu);
            var items = page.Evaluate<List<Control>>("tpCensus.controls()").Where(control => control.Family == "menu item").Select(control => control.Key).ToList();
            Assert.NotEmpty(items);
            foreach (var key in items)
            {
                page.Evaluate<bool>(OpenMenu);
                var control = page.Evaluate<List<Control>>("tpCensus.controls()").Single(control => control.Key == key);
                found.AddRange(Judge($"{setup} {theme} profile menu", control, Operate(page, control)));
                families.Add(control.Family);
            }

            found.AddRange(chosenSegments.Intersect(hoveredSegments).Select(look => $"{setup} {theme}: a pressed segment looks as a hovered one: {look}"));
            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
        var expected = setup == "live" ? Families : Families.Except(["entry button"]).ToArray();
        Assert.Empty(expected.Except(families));
    }

    [Theory]
    [InlineData("dark")]
    [InlineData("light")]
    public void The_selected_rail_item_has_a_leading_accent_and_differs_from_a_hovered_one(string theme)
    {
        var (selected, hovered) = OperateAtCssViewport(1280, 800, ControlCensus.Setup("live", theme), ControlCensus.Inspection, page =>
        {
            page.Evaluate<object>("tpCensus.quiet()");
            var controls = page.Evaluate<List<Control>>("tpCensus.controls()");
            var current = controls.Single(control => control.Key == "#nav-session");
            var other = controls.Single(control => control.Key == "#nav-profiles");
            var looks = Operate(page, other);
            return (page.Evaluate<ControlLook>($"tpCensus.look('{current.Key}')"), looks.Hovered);
        });

        Assert.NotEqual("", selected.Accent);
        Assert.Equal("", hovered.Accent);
        Assert.NotEqual(selected.Look, hovered.Look);
    }

    [Theory]
    [InlineData(false, "0.12s")]
    [InlineData(true, "0s")]
    public void The_looks_change_over_120_ms_and_at_once_under_reduced_motion(bool reduced, string duration)
    {
        var durations = OperateAtCssViewport(1280, 800, ControlCensus.Setup("live", "dark"), ControlCensus.Inspection, page =>
        {
            if (reduced)
            {
                page.ReduceMotion();
            }

            return page.Evaluate<List<string>>("""
                tpCensus.controls().filter(control => control.family && control.family !== 'slider')
                  .map(control => control.family + ' ' + control.key + ' ' + tpCensus.look(control.key).transition.split(',')[0])
                """);
        });

        Assert.NotEmpty(durations);
        Assert.All(durations, line => Assert.EndsWith(" " + duration, line));
    }

    private static Looks Operate(PointerSession page, Control control)
    {
        var away = page.Evaluate<Point>("tpCensus.neutral()");
        page.Move(away.X, away.Y);
        var rest = page.Evaluate<ControlLook>($"tpCensus.look({System.Text.Json.JsonSerializer.Serialize(control.Key)})");
        page.Move(control.X, control.Y);
        var hovered = page.Evaluate<ControlLook>($"tpCensus.look({System.Text.Json.JsonSerializer.Serialize(control.Key)})");
        page.Press(control.X, control.Y);
        var pressed = page.Evaluate<ControlLook>($"tpCensus.look({System.Text.Json.JsonSerializer.Serialize(control.Key)})");
        page.Move(away.X, away.Y);
        page.Release(away.X, away.Y);
        return new Looks(rest, hovered, pressed);
    }

    private static IEnumerable<string> Judge(string where, Control control, Looks looks)
    {
        var name = $"{where}: {control.Family} {control.Key}";
        if (control.Disabled)
        {
            if (looks.Hovered.Look != looks.Rest.Look || looks.Pressed.Look != looks.Rest.Look)
            {
                yield return $"{name} is disabled and changes: {looks.Rest.Look} / {looks.Hovered.Look} / {looks.Pressed.Look}";
            }

            yield break;
        }

        if (looks.Hovered.Look == looks.Rest.Look)
        {
            yield return $"{name} does not change hovered: {looks.Rest.Look}";
        }

        if (looks.Pressed.Look == looks.Hovered.Look)
        {
            yield return $"{name} does not change pressed: {looks.Hovered.Look}";
        }

        foreach (var (state, look) in new[] { ("hovered", looks.Hovered), ("pressed", looks.Pressed) })
        {
            if (look.Contrast is { } ratio && ratio < 4.5)
            {
                yield return $"{name} text is {ratio:0.00}:1 {state}";
            }
        }
    }

    private sealed record Control(string Key, string Family, double X, double Y, bool Disabled, bool Selected);

    private sealed record ControlLook(string Look, string Accent, double? Contrast, string Transition);

    private sealed record Looks(ControlLook Rest, ControlLook Hovered, ControlLook Pressed);

    private sealed record Point(double X, double Y);
}
