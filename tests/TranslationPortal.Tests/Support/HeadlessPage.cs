using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The page's shipped files run in headless Microsoft Edge with the check in the host's place: each step delivers a
/// message as the host's text (as <c>PostWebMessageAsJson</c> does) or clicks a button, and the run gives back the
/// document as the page left it and every message the page posted, as JSON text (as <c>WebMessageAsJson</c> gives it),
/// each with the document's rendered text at the moment the page posted it.
/// The page's own files are copied unchanged; the run adds only a script before the page's that stands in for
/// <c>window.chrome.webview</c>, and one after it that takes the steps.
/// </summary>
public static class HeadlessPage
{
    private const string PageScriptTag = "<script src=\"page.js\"></script>";
    private static readonly Lazy<(int Width, int Height)> HeadlessChromeDelta = new(MeasureHeadlessChromeDelta);

    /// <summary>The page files the build copied into the app folder.</summary>
    public static string PageFolder { get; } = Path.Combine(AppContext.BaseDirectory, "Page");

    public static PageStep Deliver(string hostMessage) => new("deliver", hostMessage);

    public static PageStep ClickMode(string mode) => new("click", mode);

    /// <summary>Clicks the element with <paramref name="id"/>.</summary>
    public static PageStep Click(string id) => new("click-id", id);

    /// <summary>Selects an option in a device chooser and fires its change event.</summary>
    public static PageStep ChooseOption(string id, string value) =>
        new("choose-option", JsonSerializer.Serialize(new[] { id, value }));

    /// <summary>Enters synthetic text and fires the input event.</summary>
    public static PageStep TypeIn(string id, string value) =>
        new("type-in", JsonSerializer.Serialize(new[] { id, value }));

    /// <summary>Enters and commits a value in a numeric control.</summary>
    public static PageStep ChangeValue(string id, string value) =>
        new("change-value", JsonSerializer.Serialize(new[] { id, value }));

    public static PageStep SetValueWithoutFocus(string id, string value) =>
        new("set-value-without-focus", JsonSerializer.Serialize(new[] { id, value }));

    public static PageStep CommitValue(string id, bool enter = false) => new(enter ? "enter-value" : "commit-value", id);

    public static PageStep StepValueUp(string id) => new("step-value-up", id);

    public static PageStep Reveal(string id) => new("reveal", id);

    public static PageStep RevealNearest(string id) => new("reveal-nearest", id);

    public static PageStep WithinViewport(string id) => new("within-viewport", id);

    public static PageStep TextInView(string id) => new("text-in-view", id);

    /// <summary>
    /// Presses and lets go of <paramref name="key"/> (a <c>KeyboardEvent.key</c>) with the element focused. Space or
    /// Enter on an enabled button then clicks it, as the browser does, unless the page cancelled the press; a press the
    /// page did not cancel is posted as <c>stand-in-key-passed</c>.
    /// </summary>
    public static PageStep PressKey(string id, string key) => new("press-key", JsonSerializer.Serialize(new[] { id, key }));

    /// <summary>Reads <paramref name="property"/> of the first element matching <paramref name="selector"/> as computed; see <see cref="PageRun.Styles"/>.</summary>
    public static PageStep ReadStyle(string selector, string property) =>
        new("read-style", JsonSerializer.Serialize(new[] { selector, property }));

    /// <summary>Checks the current DOM with the viewport run's inspectPage(expected) function.</summary>
    internal static PageStep Inspect<T>(T expected) => new("inspect", JsonSerializer.Serialize(expected));

    /// <summary>From here on the stand-in clipboard refuses every write, as Windows can.</summary>
    public static PageStep RefuseClipboard() => new("refuse-clipboard", "");

    public static PageRun Run(params PageStep[] steps) => Run(null, null, steps);

    public static PageRun RunAtSize(int width, int height, params PageStep[] steps) => Run((width, height), null, steps);

    /// <summary>
    /// Runs at an exact CSS-pixel viewport by compensating for headless Edge's outer window chrome at scale 1 and
    /// asserting that the measured <c>window.innerWidth</c> and <c>window.innerHeight</c> match.
    /// </summary>
    public static PageRun RunAtCssViewport(int width, int height, params PageStep[] steps) =>
        RunAtCssViewport(width, height, steps, "");

    internal static PageRun RunAtCssViewport(int width, int height, PageStep[] steps, string inspectionScript)
    {
        var (deltaWidth, deltaHeight) = HeadlessChromeDelta.Value;
        var run = Run((width + deltaWidth, height + deltaHeight), null, steps, forceScaleOne: true, inspectionScript: inspectionScript);
        Assert.Equal(width, run.ViewportWidth);
        Assert.Equal(height, run.ViewportHeight);
        return run;
    }

    /// <summary>Runs with the system's colour-scheme preference dark or light, as Windows' mode would set it.</summary>
    public static PageRun RunWithSystemScheme(bool dark, params PageStep[] steps) => Run(null, dark, steps);

    internal static string PreparePageFolder(string destination, PageStep[] steps, bool appendReportElements = true, string inspectionScript = "")
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(PageFolder))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        var indexPath = Path.Combine(destination, "index.html");
        var index = File.ReadAllText(indexPath);
        Assert.Contains(PageScriptTag, index, StringComparison.Ordinal);
        File.WriteAllText(
            indexPath,
            index.Replace(PageScriptTag, "<script src=\"host-stand-in.js\"></script>" + PageScriptTag + "<script src=\"steps.js\"></script>", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(destination, "host-stand-in.js"), HostStandIn);
        File.WriteAllText(
            Path.Combine(destination, "steps.js"),
            $"const steps = {JsonSerializer.Serialize(steps.Select(step => new[] { step.Kind, step.Value }))};\nconst appendReport = {(appendReportElements ? "true" : "false")};\n{HeadlessPageInspection.HandlerScript}\n{inspectionScript}\n{TakeSteps}");
        return indexPath;
    }

    // A frame can match a monitor-clamped WebView even below Edge's minimum outer window width.
    internal static PageRun RunInFrame(int width, int height, params PageStep[] steps) =>
        RunInFrame(width, height, steps, "");

    internal static PageRun RunInFrame(int width, int height, PageStep[] steps, string inspectionScript)
    {
        var run = Run(null, null, steps, inspectionScript: inspectionScript, frame: (width, height));
        Assert.Equal(width, run.ViewportWidth);
        Assert.Equal(height, run.ViewportHeight);
        return run;
    }

    private static PageRun Run((int Width, int Height)? size, bool? systemDark, PageStep[] steps, bool forceScaleOne = false, string inspectionScript = "", (int Width, int Height)? frame = null)
    {
        using var scratch = new ScratchFolder();
        var indexPath = PreparePageFolder(Path.Combine(scratch.Path, "page"), steps, inspectionScript: inspectionScript);
        if (frame is { } viewport)
        {
            var folder = Path.GetDirectoryName(indexPath)!;
            File.AppendAllText(Path.Combine(folder, "steps.js"), "\nparent.postMessage(document.documentElement.outerHTML, '*');");
            indexPath = Path.Combine(folder, "frame.html");
            File.WriteAllText(indexPath, $$"""
                <!doctype html><meta charset="utf-8"><template id="result"></template>
                <script>onmessage = event => document.getElementById('result').innerHTML = event.data;</script>
                <iframe src="index.html" width="{{viewport.Width}}" height="{{viewport.Height}}" style="border:0"></iframe>
                """);
        }

        var dom = DumpDom(indexPath, Path.Combine(scratch.Path, "profile"), size, systemDark, forceScaleOne);
        var stepError = Regex.Match(dom, "<pre id=\"stand-in-error\">(.*?)</pre>", RegexOptions.Singleline);
        Assert.False(stepError.Success, $"Page step failed: {WebUtility.HtmlDecode(stepError.Groups[1].Value)}");
        var posted = Regex.Match(dom, "<pre id=\"stand-in-posted\">(.*?)</pre>", RegexOptions.Singleline);
        Assert.True(posted.Success, $"The page did not finish its steps:\n{dom}");
        var messages = JsonSerializer.Deserialize<List<string>>(WebUtility.HtmlDecode(posted.Groups[1].Value))!;
        var shown = Regex.Match(dom, "<pre id=\"stand-in-shown\">(.*?)</pre>", RegexOptions.Singleline);
        var displayWhenPosted = JsonSerializer.Deserialize<PostDisplay[]>(WebUtility.HtmlDecode(shown.Groups[1].Value))!;
        var controls = Regex.Match(dom, "<pre id=\"stand-in-controls\">(.*?)</pre>", RegexOptions.Singleline);
        var state = JsonSerializer.Deserialize<ControlState>(WebUtility.HtmlDecode(controls.Groups[1].Value))!;
        return new PageRun(dom[..posted.Index], messages, displayWhenPosted.Select(post => post.Text).ToArray(),
            displayWhenPosted.Select(post => post.TranslationVisible).ToArray(), state.VisibleIds, state.SelectedValues, state.FieldValues)
        {
            TranslationStartVisibleWhenPosted = displayWhenPosted.Select(post => post.TranslationStartVisible).ToArray(),
            RecognitionVisibleWhenPosted = displayWhenPosted.Select(post => post.RecognitionVisible).ToArray(),
            RecognitionStartVisibleWhenPosted = displayWhenPosted.Select(post => post.RecognitionStartVisible).ToArray(),
            Styles = state.Styles,
            Clipboard = state.Clipboard,
            SystemPrefersDark = state.SystemPrefersDark,
            FocusedId = state.FocusedId,
            ViewportWidth = state.ViewportWidth,
            ViewportHeight = state.ViewportHeight,
        };
    }

    private static (int Width, int Height) MeasureHeadlessChromeDelta()
    {
        const int probeWidth = 800;
        const int probeHeight = 600;
        using var scratch = new ScratchFolder();
        var probePath = Path.Combine(scratch.Path, "probe.html");
        File.WriteAllText(
            probePath,
            "<!doctype html><html><body><pre id=\"vp\"></pre><script>document.getElementById('vp').textContent=JSON.stringify({Width:innerWidth,Height:innerHeight});</script></body></html>");
        var dom = DumpDom(probePath, Path.Combine(scratch.Path, "profile"), (probeWidth, probeHeight), null, forceScaleOne: true);
        var match = Regex.Match(dom, "<pre id=\"vp\">(.*?)</pre>", RegexOptions.Singleline);
        Assert.True(match.Success, $"Could not measure headless Edge viewport chrome:\n{dom}");
        var measured = JsonSerializer.Deserialize<ViewportDimensions>(WebUtility.HtmlDecode(match.Groups[1].Value))!;
        return (probeWidth - measured.Width, probeHeight - measured.Height);
    }

    private sealed record ViewportDimensions(int Width, int Height);

    private sealed record PostDisplay(string Text, bool TranslationVisible, bool TranslationStartVisible, bool RecognitionVisible, bool RecognitionStartVisible);

    private sealed record ControlState(
        string[] VisibleIds,
        Dictionary<string, string> SelectedValues,
        Dictionary<string, string> FieldValues,
        Dictionary<string, string> Styles,
        string[] Clipboard,
        bool SystemPrefersDark,
        string FocusedId,
        int ViewportWidth,
        int ViewportHeight);

    private static string DumpDom(string index, string profile, (int Width, int Height)? size, bool? systemDark, bool forceScaleOne = false)
    {
        var arguments = new List<string>();
        if (forceScaleOne)
        {
            arguments.Add("--force-device-scale-factor=1");
        }

        if (size is { } window)
        {
            arguments.Add($"--window-size={window.Width},{window.Height}");
        }

        if (systemDark is { } dark)
        {
            // Blink's preferredColorScheme: 0 is dark and 1 is light (Edge 158 here); the run reports what the page saw.
            arguments.Add($"--blink-settings=preferredColorScheme={(dark ? 0 : 1)}");
        }

        arguments.AddRange(["--headless", "--disable-gpu", "--no-first-run", "--disable-extensions", $"--user-data-dir={profile}", "--dump-dom", new Uri(index).AbsoluteUri]);
        return HeadlessEdge.Run(arguments, "Headless Edge did not finish within 30 seconds.").Output;
    }

    // Stands in for WebView2's window.chrome.webview: messages the page posts are kept as JSON text, each with the
    // document's rendered text as it was when the page posted it. Text written to the clipboard is kept in order.
    private const string HostStandIn = """
        'use strict';
        window.standInPosted = [];
        window.standInShown = [];
        window.standInClipboard = [];
        window.standInClipboardRefuses = false;
        Object.defineProperty(navigator, 'clipboard', {
          value: {
            // Answers within the step that writes, so a later step sees the page's result before its timers end it.
            writeText(text) {
              const refused = window.standInClipboardRefuses;
              if (!refused) window.standInClipboard.push(text);
              return { then: (done, failed) => refused ? failed(new DOMException('Write permission denied.', 'NotAllowedError')) : done() };
            },
          },
        });
        (() => {
          function textVisible(line, fragment = 'all') {
            if (!line) {
              return false;
            }
            const text = document.createRange();
            text.selectNodeContents(line);
            // A visible fragment can leave the rest of a wrapped translation clipped.
            const boxes = Array.from(text.getClientRects()).filter((box) => box.width > 0 && box.height > 0);
            const checkedBoxes = fragment === 'first' ? boxes.slice(0, 1) : fragment === 'last' ? boxes.slice(-1) : boxes;
            return checkedBoxes.length > 0 && checkedBoxes.every((box) => {
              const inset = 0.5;
              return [box.left + inset, box.right - inset].every((x) =>
                [box.top + inset, box.bottom - inset].every((y) =>
                  line.contains(document.elementFromPoint(x, y))));
            });
          }
          window.standInTextVisible = textVisible;
          const webview = new EventTarget();
          webview.postMessage = (message) => {
            window.standInPosted.push(JSON.stringify(message));
            // The entry's row in the list, or its copy, holding the same text, in the strip pinned under a scrolled-up list.
            const visible = (part, fragment) => {
              const line = message.type === 'acknowledged' && document.getElementById('entry-' + message.number + '-' + part);
              const pinned = line && document.getElementById('pinned-' + line.id);
              return textVisible(line, fragment) || Boolean(pinned && pinned.textContent === line.textContent && textVisible(pinned, fragment));
            };
            window.standInShown.push({ Text: document.body.innerText, TranslationVisible: visible('translated'),
              TranslationStartVisible: visible('translated', 'first'), RecognitionVisible: visible('recognized'),
              RecognitionStartVisible: visible('recognized', 'first') });
          };
          window.chrome = window.chrome || {};
          window.chrome.webview = webview;
        })();
        """;

    private const string TakeSteps = """
        window.standInStyles = {};
        try {
        for (const [kind, value] of steps) {
          if (kind === 'deliver') {
            window.chrome.webview.dispatchEvent(new MessageEvent('message', { data: JSON.parse(value) }));
          } else if (kind === 'click') {
            document.querySelector('.mode [data-mode="' + value + '"]').click();
          } else if (kind === 'click-id') {
            document.getElementById(value).click();
          } else if (kind === 'choose-option') {
            const [id, option] = JSON.parse(value);
            const select = document.getElementById(id);
            if (select.disabled || !Array.from(select.options).some((item) => item.value === option && !item.disabled)) {
              throw new Error('Option ' + option + ' is unavailable in #' + id);
            }
            select.value = option;
            select.dispatchEvent(new Event('change', { bubbles: true }));
          } else if (kind === 'type-in' || kind === 'change-value' || kind === 'set-value-without-focus') {
            const [id, text] = JSON.parse(value);
            const input = document.getElementById(id);
            if (input.disabled) {
              throw new Error('Input #' + id + ' is disabled');
            }
            if (kind === 'change-value') {
              input.focus();
            }
            input.value = text;
            input.dispatchEvent(new Event('input', { bubbles: true }));
            if (kind !== 'type-in') {
              input.dispatchEvent(new Event('change', { bubbles: true }));
            }
            if (kind === 'change-value') {
              input.blur();
            }
          } else if (kind === 'commit-value' || kind === 'step-value-up') {
            const input = document.getElementById(value);
            input.focus();
            if (kind === 'step-value-up') {
              input.stepUp();
              input.dispatchEvent(new Event('input', { bubbles: true }));
            }
            input.dispatchEvent(new Event('change', { bubbles: true }));
            if (kind === 'commit-value') {
              input.blur();
            }
          } else if (kind === 'enter-value') {
            const input = document.getElementById(value);
            input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
          } else if (kind === 'reveal' || kind === 'reveal-nearest') {
            const control = document.getElementById(value);
            control.scrollIntoView({ block: kind === 'reveal' ? 'center' : 'nearest' });
            const box = control.getBoundingClientRect();
            const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            if (!control.contains(hit)) {
              throw new Error('Cannot scroll to #' + value);
            }
          } else if (kind === 'within-viewport') {
            const box = document.getElementById(value).getBoundingClientRect();
            if (box.width <= 0 || box.height <= 0 || box.left < 0 || box.top < 0 || box.right > innerWidth || box.bottom > innerHeight) {
              throw new Error('#' + value + ' does not fit in the viewport');
            }
          } else if (kind === 'press-key') {
            const [id, key] = JSON.parse(value);
            const target = document.getElementById(id);
            target.focus();
            const down = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true });
            target.dispatchEvent(down);
            if (!down.defaultPrevented) {
              window.chrome.webview.postMessage({ type: 'stand-in-key-passed', key });
              if ((key === ' ' || key === 'Enter') && target.tagName === 'BUTTON' && !target.disabled) {
                target.click();
              }
            }
            target.dispatchEvent(new KeyboardEvent('keyup', { key, bubbles: true, cancelable: true }));
          } else if (kind === 'inspect') {
            inspectPage(JSON.parse(value));
          } else if (kind === 'read-style') {
            const [selector, property] = JSON.parse(value);
            const target = document.querySelector(selector);
            if (!target) {
              throw new Error('No element matches ' + selector);
            }
            window.standInStyles[selector + ' ' + property] = getComputedStyle(target).getPropertyValue(property);
          } else if (kind === 'refuse-clipboard') {
            window.standInClipboardRefuses = true;
          } else if (kind === 'text-in-view') {
            if (!window.standInTextVisible(document.getElementById(value))) {
              throw new Error('Text clipped in #' + value);
            }
          } else {
            runInspectionStep(kind, value);
          }
        }
        if (appendReport) {
          const controls = document.createElement('pre');
          controls.id = 'stand-in-controls';
          function isVisible(item) {
            const box = item.getBoundingClientRect();
            return box.width > 0 && box.height > 0 && box.right > 0 && box.bottom > 0
              && box.left < innerWidth && box.top < innerHeight && getComputedStyle(item).visibility === 'visible';
          }
          controls.textContent = JSON.stringify({
            VisibleIds: Array.from(document.querySelectorAll('[id]')).filter(isVisible).map((item) => item.id),
            SelectedValues: Object.fromEntries(Array.from(document.querySelectorAll('select[id]'), (item) => [item.id, item.value])),
            FieldValues: Object.fromEntries(Array.from(document.querySelectorAll('input[id]'), (item) => [item.id, item.type === 'checkbox' ? String(item.checked) : item.type === 'password' && item.value ? 'nonempty' : item.value])),
            Styles: window.standInStyles,
            Clipboard: window.standInClipboard,
            SystemPrefersDark: matchMedia('(prefers-color-scheme: dark)').matches,
            FocusedId: document.activeElement ? document.activeElement.id : '',
            ViewportWidth: innerWidth,
            ViewportHeight: innerHeight,
          });
          const posted = document.createElement('pre');
          posted.id = 'stand-in-posted';
          posted.textContent = JSON.stringify(window.standInPosted);
          const shown = document.createElement('pre');
          shown.id = 'stand-in-shown';
          shown.textContent = JSON.stringify(window.standInShown);
          document.body.append(posted, shown, controls);
        }
        } catch (err) {
          const failure = document.createElement('pre');
          failure.id = 'stand-in-error';
          failure.textContent = err && err.message ? err.message : String(err);
          document.body.append(failure);
        }
        """;
}

/// <summary>One step a <see cref="HeadlessPage"/> run takes.</summary>
public sealed record PageStep(string Kind, string Value);

/// <summary>
/// The document a <see cref="HeadlessPage"/> run left, up to what the run added; what the page posted; and, for each
/// message posted, the document's rendered text at that moment.
/// </summary>
public sealed record PageRun(
    string Dom,
    IReadOnlyList<string> Posted,
    IReadOnlyList<string> ShownWhenPosted,
    IReadOnlyList<bool> TranslationVisibleWhenPosted,
    IReadOnlyList<string> VisibleIds,
    IReadOnlyDictionary<string, string> SelectedValues,
    IReadOnlyDictionary<string, string> FieldValues)
{
    /// <summary>Each <see cref="HeadlessPage.ReadStyle"/> value, keyed by its selector, a space, and its property.</summary>
    public IReadOnlyDictionary<string, string> Styles { get; init; } = new Dictionary<string, string>();

    public IReadOnlyList<bool> TranslationStartVisibleWhenPosted { get; init; } = [];

    /// <summary>For each message posted, whether an acknowledged entry's recognized line was wholly visible and uncovered.</summary>
    public IReadOnlyList<bool> RecognitionVisibleWhenPosted { get; init; } = [];

    public IReadOnlyList<bool> RecognitionStartVisibleWhenPosted { get; init; } = [];

    /// <summary>Every text the page wrote to the clipboard, in order, by the end of the run's steps.</summary>
    public IReadOnlyList<string> Clipboard { get; init; } = [];

    /// <summary>Whether the page's own colour-scheme query said dark.</summary>
    public bool SystemPrefersDark { get; init; }

    /// <summary>The id of the element holding focus once the steps ended, empty when it has none.</summary>
    public string FocusedId { get; init; } = "";

    /// <summary>The measured CSS viewport width (<c>window.innerWidth</c>) at the end of the run.</summary>
    public int ViewportWidth { get; init; }

    /// <summary>The measured CSS viewport height (<c>window.innerHeight</c>) at the end of the run.</summary>
    public int ViewportHeight { get; init; }

    public int AcknowledgmentIndex(int number, int revision) => Enumerable.Range(0, Posted.Count).Single(index =>
        JsonNode.Parse(Posted[index]) is JsonObject message
        && (string?)message["type"] == "acknowledged"
        && (int)message["number"]! == number && (int)message["revision"]! == revision);

    /// <summary>Whether the document has an element with <paramref name="id"/>.</summary>
    public bool Has(string id) => Dom.Contains($"id=\"{id}\"", StringComparison.Ordinal);

    /// <summary>Whether the element has a visible layout box intersecting the viewport.</summary>
    public bool IsShown(string id) => VisibleIds.Contains(id, StringComparer.Ordinal);

    /// <summary>The number of each transcript row, in the order the document shows them.</summary>
    public List<int> RowNumbers() =>
        Regex.Matches(Dom, "<li[^>]*\\bdata-number=\"(\\d+)\"").Select(row => int.Parse(row.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();

    /// <summary>Whether the element with <paramref name="id"/> carries the <c>disabled</c> attribute.</summary>
    public bool IsDisabled(string id)
    {
        var tag = Regex.Match(Dom, $"<\\w+[^>]*\\bid=\"{Regex.Escape(id)}\"[^>]*>");
        Assert.True(tag.Success, $"No element #{id}.");
        return Regex.IsMatch(tag.Value, "\\sdisabled(=\"[^\"]*\")?[\\s>]");
    }

    /// <summary>The text of the element with <paramref name="id"/>, decoded.</summary>
    public string TextOf(string id)
    {
        var element = Regex.Match(Dom, $"<(\\w+)[^>]*\\bid=\"{Regex.Escape(id)}\"[^>]*>(.*?)</\\1>", RegexOptions.Singleline);
        Assert.True(element.Success, $"No element #{id} in:\n{Dom}");
        return WebUtility.HtmlDecode(element.Groups[2].Value);
    }

    /// <summary>Whether the element with <paramref name="id"/> carries the <c>hidden</c> attribute.</summary>
    public bool IsHidden(string id)
    {
        var tag = Regex.Match(Dom, $"<\\w+[^>]*\\bid=\"{Regex.Escape(id)}\"[^>]*>");
        Assert.True(tag.Success, $"No element #{id}.");
        return Regex.IsMatch(tag.Value, "\\shidden(=\"[^\"]*\")?[\\s>]");
    }

    /// <summary>The modes the mode buttons show pressed.</summary>
    public List<string> ModesPressed() =>
        Regex.Matches(Dom, "<button[^>]*>")
            .Select(tag => tag.Value)
            .Where(tag => tag.Contains("data-mode=", StringComparison.Ordinal) && tag.Contains("aria-pressed=\"true\"", StringComparison.Ordinal))
            .Select(tag => Regex.Match(tag, "data-mode=\"([^\"]+)\"").Groups[1].Value)
            .ToList();

    /// <summary>The incoming modes the incoming switch buttons show pressed.</summary>
    public List<string> IncomingModesPressed() =>
        Regex.Matches(Dom, "<button[^>]*>")
            .Select(tag => tag.Value)
            .Where(tag => tag.Contains("data-incoming=", StringComparison.Ordinal) && tag.Contains("aria-pressed=\"true\"", StringComparison.Ordinal))
            .Select(tag => Regex.Match(tag, "data-incoming=\"([^\"]+)\"").Groups[1].Value)
            .ToList();
}
