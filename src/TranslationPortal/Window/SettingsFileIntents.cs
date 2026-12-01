using System.ComponentModel;
using System.Runtime.InteropServices;
using TranslationPortal.Directions;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// Exporting everything saved to a file the user names, and importing such a file (G31). The page sends no path and is
/// sent none: the user names the file at the window's edge, on the window's thread, and Settings writes or reads it in
/// request order behind the saves the page asked before it. A cancel touches no file and answers with nothing to say.
/// </summary>
internal sealed class SettingsFileIntents(IFileNaming naming, Action<Action> toWindowThread)
{
    public const string ExportName = "export-settings";
    public const string ImportName = "import-settings";

    internal const string SuggestedExportName = "TranslationPortal settings" + SettingsExportFile.Extension;

    // On the window's thread only: one file is named at a time.
    private bool choosing;

    public static bool Handles(string name) => name is ExportName or ImportName;

    /// <summary>
    /// On the window's thread. <paramref name="stillAsked"/>, read on the window's thread, says whether the page that asked
    /// is still the one shown: a choice made for a page that has gone is not acted on, since nothing could say what came of it.
    /// </summary>
    public Task<IntentAnswer> Ask(Intent intent, SettingsIntents saves, SettingsImportIntents imports, Func<bool> stillAsked)
    {
        var exporting = intent.Name == ExportName;
        if (intent.Arguments.Count != 0)
        {
            return Task.FromResult(IntentAnswer.No(exporting
                ? "The page sent an export this version cannot read. Nothing was exported."
                : "The page sent an import this version cannot read. Nothing was imported."));
        }

        if (choosing)
        {
            return Task.FromResult(IntentAnswer.No("A file is already being chosen."));
        }

        if (!exporting && imports.IsWaiting)
        {
            return Task.FromResult(IntentAnswer.No("Replace everything or cancel the import shown first."));
        }

        var importFor = exporting ? 0 : imports.Asked();
        choosing = true;
        // Let WindowHost.WhenAnswered's ExecuteSynchronously continuation post directly to the window thread instead of queueing on the ThreadPool.
        var answer = new TaskCompletionSource<IntentAnswer>();
        // WebView2 asks for no modal dialog inside its message handler, which is where the intent arrived: the dialog opens on a later turn.
        toWindowThread(() =>
        {
            string? path;
            try
            {
                path = !stillAsked() ? null : exporting ? naming.NameFileToWrite(SuggestedExportName) : naming.NameFileToRead();
            }
            catch (Exception e) when (e is Win32Exception or ExternalException or InvalidOperationException)
            {
                path = null;
                answer.SetResult(IntentAnswer.No(exporting
                    ? "Windows could not show the file dialog. Nothing was exported."
                    : "Windows could not show the file dialog. Nothing was imported."));
            }
            finally
            {
                choosing = false;
            }

            if (answer.Task.IsCompleted)
            {
                return;
            }

            if (path is null || !stillAsked())
            {
                answer.SetResult(IntentAnswer.Yes);
                return;
            }

            var done = exporting ? saves.QueueExport(intent, path) : saves.QueueInOrder(intent, () => imports.Read(path, importFor));
            done.ContinueWith(
                finished =>
                {
                    if (finished.IsCompletedSuccessfully)
                    {
                        answer.SetResult(finished.Result);
                    }
                    else
                    {
                        answer.SetException(finished.Exception!.InnerExceptions);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        });
        return answer.Task;
    }
}
