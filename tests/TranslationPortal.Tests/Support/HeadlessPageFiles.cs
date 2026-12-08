using System.Text.Json;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The files one <see cref="HeadlessPage"/> run loads. The shipped page files are copied once for the whole test
/// process, unchanged, with the host stand-in beside them: Windows Defender scans each new file Edge opens, and a copy
/// of all of them per run was most of a run's time. A run adds only its own document (the page's, with the stand-in
/// before the page's script and the run's steps after it) and its steps, and deletes them when disposed.
/// </summary>
internal sealed class HeadlessPageFiles : IDisposable
{
    private const string PageScriptTag = "<script src=\"page.js\"></script>";
    // Read again after a failure, so one failed read is one check's failure.
    private static readonly Lazy<string> Index = new(ReadIndex, LazyThreadSafetyMode.PublicationOnly);
    private readonly string[] files;

    private HeadlessPageFiles(string[] files) => this.files = files;

    /// <summary>The address of the run's document: the page, or the frame around it.</summary>
    public string Address => new Uri(files[^1]).AbsoluteUri;

    /// <summary>
    /// Writes a run's document and steps. With <paramref name="frame"/> the page is in a frame of that size, which can
    /// match a monitor-clamped WebView even below Edge's minimum outer window width, and the frame's document ends
    /// holding the page's.
    /// </summary>
    public static HeadlessPageFiles ForRun(PageStep[] steps, bool appendReportElements = true, string inspectionScript = "", (int Width, int Height)? frame = null)
    {
        var folder = HeadlessEdge.LastingFolder("page", CopyPageFiles);
        var name = "run-" + Guid.NewGuid().ToString("N");
        var page = Path.Combine(folder, name + ".html");
        var run = new HeadlessPageFiles(frame is null ? [Path.Combine(folder, name + ".steps.js"), page] : [Path.Combine(folder, name + ".steps.js"), page, Path.Combine(folder, name + ".frame.html")]);
        try
        {
            File.WriteAllText(
                page,
                Index.Value.Replace(PageScriptTag, "<script src=\"host-stand-in.js\"></script>" + PageScriptTag + $"<script src=\"{name}.steps.js\"></script>", StringComparison.Ordinal));
            File.WriteAllText(
                run.files[0],
                $"const steps = {JsonSerializer.Serialize(steps.Select(step => new[] { step.Kind, step.Value }))};\nconst appendReport = {(appendReportElements ? "true" : "false")};\n{HeadlessPageInspection.HandlerScript}\n{inspectionScript}\n{HeadlessPage.TakeSteps}"
                + (frame is null ? "" : "\nparent.postMessage(document.documentElement.outerHTML, '*');"));
            if (frame is { } viewport)
            {
                File.WriteAllText(run.files[^1], $$"""
                    <!doctype html><meta charset="utf-8"><template id="result"></template>
                    <script>onmessage = event => document.getElementById('result').innerHTML = event.data;</script>
                    <iframe src="{{name}}.html" width="{{viewport.Width}}" height="{{viewport.Height}}" style="border:0"></iframe>
                    """);
            }

            return run;
        }
        catch
        {
            run.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (var file in files)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still open elsewhere, as by a scanner: the folder's deletion when the run ends takes it, and the
                // check's own result stands.
            }
        }
    }

    private static void CopyPageFiles(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(HeadlessPage.PageFolder))
        {
            // Over what a copy that failed part-way left: the folder is filled again until one copy completes.
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
        }

        File.WriteAllText(Path.Combine(folder, "host-stand-in.js"), HeadlessPage.HostStandIn);
    }

    private static string ReadIndex()
    {
        var index = File.ReadAllText(Path.Combine(HeadlessPage.PageFolder, "index.html"));
        Assert.Contains(PageScriptTag, index, StringComparison.Ordinal);
        return index;
    }
}
