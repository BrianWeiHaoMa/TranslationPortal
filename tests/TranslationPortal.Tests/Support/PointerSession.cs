using System.Text.Json;
using System.Text.Json.Nodes;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// A loaded page under real pointer input: <see cref="Move"/>, <see cref="Press"/> and <see cref="Release"/> are
/// dispatched by the browser itself, so <c>:hover</c> and <c>:active</c> hold as they do under a mouse, which
/// <see cref="HeadlessPage.PointerClick"/>'s script events never give. Made by <see cref="HeadlessPage.OperateAtCssViewport"/>.
/// </summary>
internal sealed class PointerSession(Func<string, JsonObject?, JsonNode> page)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The value of <paramref name="expression"/> in the page, awaited when it is a promise.</summary>
    public T Evaluate<T>(string expression)
    {
        var answer = page("Runtime.evaluate", new JsonObject { ["expression"] = expression, ["returnByValue"] = true, ["awaitPromise"] = true });
        if (answer["exceptionDetails"] is { } failure)
        {
            throw new InvalidOperationException($"The page threw: {failure.ToJsonString()}");
        }

        var value = answer["result"]!["value"];
        return value is null ? default! : value.Deserialize<T>(Web)!;
    }

    /// <summary>Has the page match <c>prefers-reduced-motion: reduce</c>, as Windows' animation effects turned off do.</summary>
    public void ReduceMotion() =>
        page("Emulation.setEmulatedMedia", new JsonObject { ["features"] = new JsonArray(new JsonObject { ["name"] = "prefers-reduced-motion", ["value"] = "reduce" }) });

    public void Move(double x, double y) => Mouse("mouseMoved", x, y, "none", 0);

    public void Press(double x, double y) => Mouse("mousePressed", x, y, "left", 1);

    public void Release(double x, double y) => Mouse("mouseReleased", x, y, "left", 0);

    /// <summary>A key pressed and released as the keyboard sends it, with Ctrl held when <paramref name="control"/>.</summary>
    public void Key(string key, int virtualKey, bool control = false)
    {
        foreach (var type in new[] { "rawKeyDown", "keyUp" })
        {
            page("Input.dispatchKeyEvent", new JsonObject
            {
                ["type"] = type,
                ["key"] = key,
                ["code"] = key,
                ["windowsVirtualKeyCode"] = virtualKey,
                ["modifiers"] = control ? 2 : 0,
            });
        }
    }

    private void Mouse(string type, double x, double y, string button, int buttons) =>
        page("Input.dispatchMouseEvent", new JsonObject
        {
            ["type"] = type,
            ["x"] = x,
            ["y"] = y,
            ["button"] = button,
            ["buttons"] = buttons,
            ["clickCount"] = button == "none" ? 0 : 1,
        });
}
