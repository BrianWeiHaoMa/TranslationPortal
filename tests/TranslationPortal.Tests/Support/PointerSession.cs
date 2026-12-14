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

    /// <summary>Moves the pointer to (<paramref name="x"/>, <paramref name="y"/>) while holding the left button down.</summary>
    public void DragTo(double x, double y) => Mouse("mouseMoved", x, y, "left", 1);

    /// <summary>The page's CSS viewport made <paramref name="width"/> × <paramref name="height"/>, as a resized window makes it.</summary>
    public void ResizeViewport(int width, int height) =>
        page("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = width, ["height"] = height, ["deviceScaleFactor"] = 1, ["mobile"] = false });

    /// <summary>The element with <paramref name="id"/> scrolled into view, then clicked at its middle with the left button.</summary>
    public void ClickId(string id)
    {
        var middle = Evaluate<double[]>(
            "(() => { const element = document.getElementById(" + JsonSerializer.Serialize(id) + "); element.scrollIntoView({ block: 'nearest' });"
            + " const box = element.getBoundingClientRect(); return [box.left + box.width / 2, box.top + box.height / 2]; })()");
        Move(middle[0], middle[1]);
        Press(middle[0], middle[1]);
        Release(middle[0], middle[1]);
    }

    /// <summary>A message from the host arriving now, as the page's WebView would hand it over.</summary>
    public void Deliver(string hostMessage) =>
        Evaluate<bool>("(window.chrome.webview.dispatchEvent(new MessageEvent('message', { data: " + hostMessage + " })), true)");

    /// <summary>The text of the element with <paramref name="id"/> as it stands now.</summary>
    public string TextOf(string id) => Evaluate<string>("document.getElementById(" + JsonSerializer.Serialize(id) + ").textContent");

    /// <summary>
    /// Hands the page's intents after the first <paramref name="relayed"/> to <paramref name="app"/>, and its messages
    /// sent meanwhile back to the page; returns the intents relayed so far.
    /// </summary>
    public int Relay(AppRig app, int relayed)
    {
        var intents = Intents();
        var sentBefore = app.Sent.Count;
        foreach (var intent in intents.Skip(relayed))
        {
            app.PageSays(intent);
        }

        app.Settle();
        foreach (var message in app.Sent.Skip(sentBefore).ToArray())
        {
            Deliver(message);
        }

        return intents.Length;
    }

    /// <summary>Every intent the page has posted so far, in order.</summary>
    public string[] Intents() => Evaluate<string[]>("window.standInPosted.filter((message) => JSON.parse(message).type === 'intent')");

    /// <summary>Text typed into the focused field, as the keyboard's characters would enter it.</summary>
    public void TypeText(string text) => page("Input.insertText", new JsonObject { ["text"] = text });

    /// <summary>An input method composing <paramref name="text"/> in the focused field, not yet committed.</summary>
    public void Compose(string text) =>
        page("Input.imeSetComposition", new JsonObject { ["text"] = text, ["selectionStart"] = text.Length, ["selectionEnd"] = text.Length });

    public void Press(double x, double y) => Mouse("mousePressed", x, y, "left", 1);

    public void Release(double x, double y) => Mouse("mouseReleased", x, y, "left", 0);

    /// <summary>
    /// <paramref name="button"/> (<c>left</c>, <c>middle</c>, <c>right</c>, <c>back</c> or <c>forward</c>, as DevTools
    /// names them) going down, alone among the mouse's buttons.
    /// </summary>
    public void Press(double x, double y, string button) => Mouse("mousePressed", x, y, button, ButtonMask(button));

    public void Release(double x, double y, string button) => Mouse("mouseReleased", x, y, button, 0);

    /// <summary>
    /// The mouse wheel turned over (<paramref name="x"/>, <paramref name="y"/>), down by <paramref name="deltaY"/> CSS
    /// pixels. The scroll it starts can glide over several frames: wait for it to settle before measuring or clicking.
    /// </summary>
    public void Wheel(double x, double y, double deltaY) =>
        page("Input.dispatchMouseEvent", new JsonObject
        {
            ["type"] = "mouseWheel",
            ["x"] = x,
            ["y"] = y,
            ["deltaX"] = 0,
            ["deltaY"] = deltaY,
        });

    /// <summary>The wheel tilted over (<paramref name="x"/>, <paramref name="y"/>), right by <paramref name="deltaX"/> CSS pixels.</summary>
    public void WheelSideways(double x, double y, double deltaX) =>
        page("Input.dispatchMouseEvent", new JsonObject
        {
            ["type"] = "mouseWheel",
            ["x"] = x,
            ["y"] = y,
            ["deltaX"] = deltaX,
            ["deltaY"] = 0,
        });

    /// <summary>
    /// Waits until <paramref name="elementId"/>'s scroll position matches <paramref name="conditionExpression"/>
    /// (with <c>list</c> bound to the element) and stays unchanged for three consecutive animation frames.
    /// </summary>
    public bool WaitForScrollSettled(string elementId, string conditionExpression = "true") =>
        Evaluate<bool>($$"""
            new Promise(resolve => {
              const list = document.getElementById({{JsonSerializer.Serialize(elementId)}});
              let last = -1;
              let still = 0;
              let frames = 0;
              function tick() {
                if (({{conditionExpression}}) && list.scrollTop === last) {
                  if (++still >= 3) { resolve(true); return; }
                } else {
                  still = 0;
                  last = list.scrollTop;
                }
                if (++frames >= 120) { resolve(false); return; }
                requestAnimationFrame(tick);
              }
              requestAnimationFrame(tick);
            })
            """);

    /// <summary>A key pressed and released as the keyboard sends it, with Ctrl/Shift held when requested.</summary>
    public void Key(string key, int virtualKey, bool control = false, bool shift = false)
    {
        var modifiers = (control ? 2 : 0) | (shift ? 8 : 0);
        foreach (var type in new[] { "rawKeyDown", "keyUp" })
        {
            page("Input.dispatchKeyEvent", new JsonObject
            {
                ["type"] = type,
                ["key"] = key,
                ["code"] = key,
                ["windowsVirtualKeyCode"] = virtualKey,
                ["modifiers"] = modifiers,
            });
        }
    }

    /// <summary>
    /// A key going down and up with the character it types, so a focused control acts on it as on a keyboard's Enter.
    /// </summary>
    public void KeyWithText(string key, int virtualKey, string text)
    {
        page("Input.dispatchKeyEvent", new JsonObject
        {
            ["type"] = "keyDown",
            ["key"] = key,
            ["code"] = key,
            ["windowsVirtualKeyCode"] = virtualKey,
            ["text"] = text,
        });
        page("Input.dispatchKeyEvent", new JsonObject { ["type"] = "keyUp", ["key"] = key, ["code"] = key, ["windowsVirtualKeyCode"] = virtualKey });
    }

    // DevTools' buttons bitmask, as MouseEvent.buttons has it.
    private static int ButtonMask(string button) => button switch
    {
        "left" => 1,
        "right" => 2,
        "middle" => 4,
        "back" => 8,
        "forward" => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, "Not a mouse button."),
    };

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
