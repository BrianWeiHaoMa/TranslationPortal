using System.ComponentModel;
using System.Runtime.InteropServices;
using TranslationPortal.Directions;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// Exporting everything saved to a file the user names (G31). The page sends no path and is sent none: the user names
/// the file at the window's edge, on the window's thread, and Settings writes it in request order behind the saves the
/// page asked before it. A cancel writes nothing and answers with nothing to say.
/// </summary>
internal sealed class SettingsFileIntents(IFileNaming naming, Action<Action> toWindowThread)
{
    public const string ExportName = "export-settings";

    internal const string SuggestedExportName = "TranslationPortal settings" + SettingsExportFile.Extension;

    // On the window's thread only: one file is named at a time.
    private bool choosing;

    public static bool Handles(string name) => name == ExportName;

    /// <summary>
    /// On the window's thread. <paramref name="stillAsked"/>, read on the window's thread, says whether the page that asked
    /// is still the one shown: a choice made for a page that has gone is not acted on, since nothing could say what came of it.
    /// </summary>
    public Task<IntentAnswer> Ask(Intent intent, SettingsIntents saves, Func<bool> stillAsked)
    {
        if (intent.Arguments.Count != 0)
        {
            return Task.FromResult(IntentAnswer.No("The page sent an export this version cannot read. Nothing was exported."));
        }

        if (choosing)
        {
            return Task.FromResult(IntentAnswer.No("A file is already being chosen."));
        }

        choosing = true;
        var answer = new TaskCompletionSource<IntentAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        // WebView2 asks for no modal dialog inside its message handler, which is where the intent arrived: the dialog opens on a later turn.
        toWindowThread(() =>
        {
            string? path;
            try
            {
                path = stillAsked() ? naming.NameFileToWrite(SuggestedExportName) : null;
            }
            catch (Exception e) when (e is Win32Exception or ExternalException or InvalidOperationException)
            {
                path = null;
                answer.SetResult(IntentAnswer.No("Windows could not show the file dialog. Nothing was exported."));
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

            saves.QueueExport(intent, path).ContinueWith(
                exported =>
                {
                    if (exported.IsCompletedSuccessfully)
                    {
                        answer.SetResult(exported.Result);
                    }
                    else
                    {
                        answer.SetException(exported.Exception!.InnerExceptions);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        });
        return answer.Task;
    }
}
