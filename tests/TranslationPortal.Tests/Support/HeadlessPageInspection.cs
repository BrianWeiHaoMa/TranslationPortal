using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Viewport-overflow, hit-test reachability, icon-mask rendering, and headless Edge screenshot helpers built on
/// <see cref="HeadlessPage"/> for visual and layout verification without external browser dependencies (F3, R8).
/// </summary>
public static class HeadlessPageInspection
{
    /// <summary>Asserts the document has no horizontal overflow beyond the CSS viewport.</summary>
    public static PageStep NoHorizontalOverflow() => new("no-horizontal-overflow", "");

    /// <summary>
    /// Asserts every visible element matching <paramref name="itemSelector"/> inside <paramref name="containerSelector"/>
    /// fits within the CSS viewport, is hit-test reachable at its center, and does not overlap any sibling match.
    /// </summary>
    public static PageStep ControlsFit(string containerSelector, string itemSelector) =>
        new("controls-fit", JsonSerializer.Serialize(new[] { containerSelector, itemSelector }));

    /// <summary>Asserts every visible icon matching <paramref name="selector"/> has non-zero size and a resolved SVG data-URL mask.</summary>
    public static PageStep IconRendered(string selector) => new("icon-rendered", selector);

    /// <summary>Asserts the panel with <paramref name="id"/> spans at least 90% of <c>.view</c>'s inner content width.</summary>
    public static PageStep FullViewWidth(string id) => new("full-view-width", id);

    /// <summary>
    /// Asserts every visible element matching <paramref name="selector"/> and its visible children fit horizontally
    /// without overflow, clipping, or ellipsis truncation.
    /// </summary>
    public static PageStep FitsWithoutClipping(string selector) => new("fits-without-clipping", selector);

    /// <summary>
    /// Asserts <c>#transcript</c> overflows vertically, starts anchored at the bottom, and scrolling to the top brings
    /// <paramref name="firstElementId"/> inside the visible transcript box without clipping.
    /// </summary>
    public static PageStep TranscriptScrollsCleanly(string firstElementId) => new("transcript-scrolls", firstElementId);

    public static PageStep ScrollToTranslationEnd(string id) => new("scroll-to-translation-end", id);

    /// <summary>
    /// Simulates a pointer click on the first element matching <paramref name="selector"/>: dispatches cancelable
    /// <c>mousedown</c>, blurs the active element only when <c>mousedown</c> was not prevented, then clicks.
    /// </summary>
    public static PageStep PointerClick(string selector) => new("pointer-click", selector);

    /// <summary>Focuses the element with <paramref name="id"/>.</summary>
    public static PageStep FocusId(string id) => new("focus-id", id);

    /// <summary>
    /// Asserts every visible container matching <paramref name="selector"/> is vertically scrollable, bounded to at most
    /// <paramref name="maxClientHeight"/> CSS pixels, overflows vertically, and has zero horizontal overflow.
    /// </summary>
    public static PageStep ScrollableContainerBounded(string selector, int maxClientHeight) =>
        new("scrollable-bounded", JsonSerializer.Serialize(new object[] { selector, maxClientHeight }));

    /// <summary>
    /// Asserts that inside the panel with <paramref name="paneId"/> nothing scrolls vertically but the panel's own
    /// <c>.page</c>: no other element is a scroll container that overflows vertically.
    /// </summary>
    public static PageStep PaneScrollsAsOne(string paneId) => new("pane-scrolls-as-one", paneId);

    /// <summary>
    /// Replaces the page's <c>setTimeout</c>, <c>clearTimeout</c> and <c>performance.now</c> with a clock that moves only when a check advances it,
    /// since every step shares one script turn and a page timer never fires by itself in a check.
    /// </summary>
    public static PageStep InstallPageTimers() => new("install-page-timers", "");

    /// <summary>Runs, in order, every page timer due within the next <paramref name="milliseconds"/> of the installed clock.</summary>
    public static PageStep AdvancePageTimers(int milliseconds) => new("advance-page-timers", milliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The words of each confirmation toast in the run's final page, in order; install the page timers first so none has ended.</summary>
    public static IReadOnlyList<string> ToastsShown(PageRun run) =>
        [.. Regex.Matches(run.Dom, @"<span class=""toast-words"">([^<]*)</span>").Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))];

    /// <summary>
    /// Captures a PNG screenshot of the shipped page after running <paramref name="steps"/> in headless Microsoft Edge.
    /// </summary>
    public static void CaptureScreenshot(string outputPath, int width, int height, params PageStep[] steps)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        using var scratch = new ScratchFolder();
        var indexPath = HeadlessPage.PreparePageFolder(Path.Combine(scratch.Path, "page"), steps, appendReportElements: false);

        var (_, errors) = HeadlessEdge.Run(
            [
                "--headless",
                "--disable-gpu",
                "--hide-scrollbars",
                "--force-device-scale-factor=1",
                $"--window-size={width},{height}",
                "--no-first-run",
                "--disable-extensions",
                $"--user-data-dir={Path.Combine(scratch.Path, "profile")}",
                $"--screenshot={Path.GetFullPath(outputPath)}",
                new Uri(indexPath).AbsoluteUri,
            ],
            "Headless Edge screenshot capture did not finish within 30 seconds.");
        Assert.True(File.Exists(outputPath) && new FileInfo(outputPath).Length > 0,
            $"Headless Edge did not write a screenshot to {outputPath}. stderr: {errors}");
    }

    /// <summary>
    /// Defines <c>profileNameStartsProblem()</c>: with a separate profile, each direction's name on the chip shows its
    /// first characters inside the chip beside its direction's icon; returns what is wrong, or an empty string.
    /// </summary>
    internal const string ProfileNameStartsScript = """
        function profileNameStartsProblem() {
          const chip = document.getElementById('profile-chip').getBoundingClientRect();
          const parts = [...document.querySelectorAll('#active-profile .profile-direction')];
          if (parts.length !== 2) return 'expected two direction names, saw ' + parts.length;
          for (const part of parts) {
            const iconEl = part.querySelector('.icon');
            const icon = iconEl.getBoundingClientRect();
            const name = part.querySelector('.direction-name');
            const box = name.getBoundingClientRect();
            const start = document.createRange();
            start.setStart(name.firstChild, 0);
            start.setEnd(name.firstChild, Math.min(2, name.textContent.length));
            const first = start.getBoundingClientRect();
            const inside = (r) => r.left >= chip.left - 0.5 && r.right <= chip.right + 0.5 && r.width > 0;
            if (!inside(icon) || !inside(first) || first.right > box.right + 0.5)
              return 'start of "' + name.textContent + '" or its direction is not on the chip';
            const hit = document.elementFromPoint(first.left + first.width / 2, first.top + first.height / 2);
            if (!name.contains(hit)) return 'start of "' + name.textContent + '" is covered';
            const iconStyle = getComputedStyle(iconEl);
            if (iconStyle.visibility !== 'visible' || Number(iconStyle.opacity) === 0
                || document.elementFromPoint(icon.left + icon.width / 2, icon.top + icon.height / 2) !== iconEl)
              return 'direction icon beside "' + name.textContent + '" is not seen';
          }
          return '';
        }
        """;

    internal const string HandlerScript = """
        window.standInInstallTimers = () => {
          let now = 0;
          let nextId = 1;
          const timers = new Map();
          window.setTimeout = (callback, delay = 0, ...args) => {
            const id = nextId++;
            timers.set(id, { at: now + Math.max(0, Number(delay) || 0), run: () => callback(...args) });
            return id;
          };
          window.clearTimeout = id => timers.delete(id);
          // Elapsed time the page measures moves with the same clock.
          Object.defineProperty(performance, 'now', { configurable: true, value: () => now });
          window.standInAdvanceTimers = milliseconds => {
            const end = now + milliseconds;
            while (true) {
              const next = [...timers].filter(([, timer]) => timer.at <= end)
                .sort((left, right) => left[1].at - right[1].at || left[0] - right[0])[0];
              if (!next) break;
              const [id, timer] = next;
              timers.delete(id);
              now = timer.at;
              timer.run();
            }
            now = end;
          };
        };
        function isRenderedVisible(el) {
          const style = getComputedStyle(el);
          const box = el.getBoundingClientRect();
          return style.display !== 'none' && style.visibility === 'visible' && box.width > 0 && box.height > 0 && !el.closest('[hidden]');
        }
        function checkControlsFit(value) {
          const [containerSelector, itemSelector] = JSON.parse(value);
          const container = document.querySelector(containerSelector);
          if (!container) {
            throw new Error('No container matches ' + containerSelector);
          }
          const items = Array.from(container.querySelectorAll(itemSelector)).filter(isRenderedVisible);
          if (items.length === 0) {
            throw new Error('No visible controls matched ' + itemSelector + ' inside ' + containerSelector);
          }
          const boxes = items.map((el) => ({ el, box: el.getBoundingClientRect(), label: el.id || el.className || el.tagName }));
          for (const { el, box, label } of boxes) {
            if (box.left < -0.5 || box.top < -0.5 || box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5) {
              throw new Error('Control ' + label + ' clips viewport ' + innerWidth + 'x' + innerHeight + ' at [' + [box.left, box.top, box.right, box.bottom].map((n) => n.toFixed(1)).join(', ') + ']');
            }
            const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            if (!hit || (!el.contains(hit) && !hit.contains(el))) {
              throw new Error('Control ' + label + ' is obscured at its center by ' + (hit ? (hit.id || hit.className || hit.tagName) : 'null'));
            }
          }
          for (let i = 0; i < boxes.length; i++) {
            for (let j = i + 1; j < boxes.length; j++) {
              const a = boxes[i];
              const b = boxes[j];
              if (a.el.contains(b.el) || b.el.contains(a.el)) {
                continue;
              }
              const overlapX = Math.min(a.box.right, b.box.right) - Math.max(a.box.left, b.box.left);
              const overlapY = Math.min(a.box.bottom, b.box.bottom) - Math.max(a.box.top, b.box.top);
              if (overlapX > 1 && overlapY > 1) {
                throw new Error('Controls overlap: ' + a.label + ' [' + [a.box.left, a.box.top, a.box.right, a.box.bottom].map((n) => n.toFixed(1)).join(',') + '] and ' + b.label + ' [' + [b.box.left, b.box.top, b.box.right, b.box.bottom].map((n) => n.toFixed(1)).join(',') + ']');
              }
            }
          }
        }
        function checkFitsWithoutClipping(value) {
          const elements = Array.from(document.querySelectorAll(value)).filter(isRenderedVisible);
          if (elements.length === 0) {
            throw new Error('No visible element matched ' + value);
          }
          for (const el of elements) {
            const label = el.id || el.className || el.tagName;
            const box = el.getBoundingClientRect();
            if (el.scrollWidth > el.clientWidth + 0.5) {
              throw new Error('Element ' + label + ' overflows horizontally at ' + innerWidth + 'x' + innerHeight + ': scrollWidth=' + el.scrollWidth + ' > clientWidth=' + el.clientWidth);
            }
            for (const child of Array.from(el.children)) {
              const cStyle = getComputedStyle(child);
              if (cStyle.display === 'none' || cStyle.visibility === 'hidden' || child.closest('[hidden]')) {
                continue;
              }
              const cBox = child.getBoundingClientRect();
              if (cBox.width <= 0 || cBox.height <= 0 || cBox.left < box.left - 0.5 || cBox.right > box.right + 0.5 || child.scrollWidth > child.clientWidth + 0.5) {
                throw new Error('Child of ' + label + ' clips or overflows at ' + innerWidth + 'x' + innerHeight + ': child=[' + cBox.left.toFixed(1) + ',' + cBox.right.toFixed(1) + '] scroll=' + child.scrollWidth + '/' + child.clientWidth + ', parent=[' + box.left.toFixed(1) + ',' + box.right.toFixed(1) + ']');
              }
            }
          }
        }
        function runInspectionStep(kind, value) {
          if (kind === 'no-horizontal-overflow') {
            const rootOverflow = document.documentElement.scrollWidth - innerWidth;
            const bodyOverflow = document.body.scrollWidth - innerWidth;
            if (rootOverflow > 1 || bodyOverflow > 1) {
              throw new Error('Horizontal overflow at ' + innerWidth + 'x' + innerHeight + ': root=' + document.documentElement.scrollWidth + ', body=' + document.body.scrollWidth);
            }
          } else if (kind === 'controls-fit') {
            checkControlsFit(value);
          } else if (kind === 'icon-rendered') {
            const icons = Array.from(document.querySelectorAll(value)).filter(isRenderedVisible);
            if (icons.length === 0) {
              throw new Error('No visible icon matched ' + value);
            }
            for (const icon of icons) {
              const style = getComputedStyle(icon);
              const mask = style.maskImage || style.webkitMaskImage || '';
              if (!mask.includes('data:image/svg+xml')) {
                throw new Error('Icon ' + icon.className + ' did not resolve an SVG data mask: ' + mask);
              }
            }
          } else if (kind === 'full-view-width') {
            const panel = document.getElementById(value);
            const view = document.querySelector('.view');
            if (!panel || !view) {
              throw new Error('Missing #' + value + ' or .view');
            }
            const viewStyle = getComputedStyle(view);
            const inner = view.clientWidth - parseFloat(viewStyle.paddingLeft) - parseFloat(viewStyle.paddingRight);
            const width = panel.getBoundingClientRect().width;
            if (width < inner * 0.9) {
              throw new Error('#' + value + ' width ' + width.toFixed(1) + ' is narrower than 90% of .view inner width ' + inner.toFixed(1));
            }
          } else if (kind === 'fits-without-clipping') {
            checkFitsWithoutClipping(value);
          } else if (kind === 'scroll-to-translation-end') {
            const line = document.getElementById(value);
            const list = document.getElementById('transcript');
            if (!window.standInTextVisible(line, 'first')) {
              throw new Error('The first line of #' + value + ' is clipped before scrolling');
            }
            list.scrollTop += Math.max(0, line.getBoundingClientRect().bottom - list.getBoundingClientRect().bottom);
            if (!window.standInTextVisible(line, 'last')) {
              throw new Error('Cannot scroll to the final line of #' + value);
            }
          } else if (kind === 'transcript-scrolls') {
            const list = document.getElementById('transcript');
            const first = document.getElementById(value);
            if (!list || !first) {
              throw new Error('Missing #transcript or #' + value);
            }
            const style = getComputedStyle(list);
            if (style.overflowY === 'hidden' || style.overflowY === 'clip') {
              throw new Error('#transcript is not scrollable: overflow-y=' + style.overflowY);
            }
            if (list.scrollHeight <= list.clientHeight + 1) {
              throw new Error('#transcript did not overflow vertically: scrollHeight=' + list.scrollHeight + ', clientHeight=' + list.clientHeight);
            }
            if (list.scrollTop <= 0) {
              throw new Error('#transcript did not anchor at bottom: scrollTop=' + list.scrollTop);
            }
            list.scrollTop = 0;
            const paneBox = list.getBoundingClientRect();
            const firstBox = first.getBoundingClientRect();
            if (firstBox.top < paneBox.top - 1 || firstBox.bottom > paneBox.bottom + 1) {
              throw new Error('Scrolling #transcript to top did not reveal #' + value + ': item=[' + firstBox.top.toFixed(1) + ',' + firstBox.bottom.toFixed(1) + '], pane=[' + paneBox.top.toFixed(1) + ',' + paneBox.bottom.toFixed(1) + ']');
            }
          } else if (kind === 'pointer-click') {
            const target = document.querySelector(value);
            if (!target) {
              throw new Error('No element matches ' + value);
            }
            const down = new MouseEvent('mousedown', { bubbles: true, cancelable: true });
            target.dispatchEvent(down);
            if (!down.defaultPrevented && document.activeElement && document.activeElement !== target && typeof document.activeElement.blur === 'function') {
              document.activeElement.blur();
            }
            target.click();
          } else if (kind === 'focus-id') {
            const target = document.getElementById(value);
            if (!target) {
              throw new Error('Missing #' + value);
            }
            target.focus();
          } else if (kind === 'install-page-timers') {
            window.standInInstallTimers();
          } else if (kind === 'advance-page-timers') {
            if (!window.standInAdvanceTimers) {
              throw new Error('Install the page timers before advancing them');
            }
            window.standInAdvanceTimers(Number(value));
          } else if (kind === 'pane-scrolls-as-one') {
            const pane = document.getElementById(value);
            const own = pane.querySelector(':scope > .page');
            const scrolling = [pane, ...pane.querySelectorAll('*')].filter((element) =>
              ['auto', 'scroll'].includes(getComputedStyle(element).overflowY) && element.scrollHeight > element.clientHeight + 1);
            const others = scrolling.filter((element) => element !== own);
            if (others.length > 0) {
              throw new Error('#' + value + ' scrolls inside ' + others.map((element) => element.id || element.className).join(', '));
            }
          } else if (kind === 'scrollable-bounded') {
            const [selector, maxHeight] = JSON.parse(value);
            const containers = Array.from(document.querySelectorAll(selector)).filter(isRenderedVisible);
            if (containers.length === 0) {
              throw new Error('No visible container matched ' + selector);
            }
            for (const container of containers) {
              const style = getComputedStyle(container);
              if (style.overflowY !== 'auto' && style.overflowY !== 'scroll') {
                throw new Error('Container ' + selector + ' is not scrollable: overflow-y=' + style.overflowY);
              }
              if (container.clientHeight > maxHeight + 1) {
                throw new Error('Container ' + selector + ' exceeded max height ' + maxHeight + ': clientHeight=' + container.clientHeight);
              }
              if (container.scrollHeight <= container.clientHeight + 1) {
                throw new Error('Container ' + selector + ' did not overflow vertically: scrollHeight=' + container.scrollHeight + ', clientHeight=' + container.clientHeight);
              }
              if (container.scrollWidth > container.clientWidth + 1) {
                throw new Error('Container ' + selector + ' overflowed horizontally: scrollWidth=' + container.scrollWidth + ' > clientWidth=' + container.clientWidth);
              }
            }
          }
        }
        """;
}
