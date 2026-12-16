using System.Text.Json.Nodes;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The first-time close-to-tray notice shown inside the window when <c>Keep running when I close the window</c> is on and
/// this PC has not yet recorded an answer that hid the window (<see cref="StartupChoices.CloseToTrayNoticeShown"/>).
/// Only the answer that hides records the mark and hides the window; cancelling, a second close, a page reload or failure,
/// hiding from the tray icon, or a kill leaves it unrecorded so the next close asks again (E3). When no page can answer,
/// the close hides immediately without recording and keeps every direction running. Choosing <c>quit</c> runs the existing
/// shutdown path so directions go off with their sounds (G30). Runs on the window's thread.
/// </summary>
internal sealed class CloseToTrayIntents(Action quitApp)
{
    public const string QuestionType = "close-to-tray-question";
    public const string AnswerName = "close-to-tray-answer";

    /// <summary>Set on a <see cref="QuestionType"/> message that takes the open question off the page.</summary>
    public const string DismissedField = "dismissed";

    private long requests;
    private (long Request, long Generation)? asked;
    private Action? hide;

    public static bool Handles(string name) => name == AnswerName;

    /// <summary>A first-close-to-tray question is currently open on the page.</summary>
    public bool HasOpenQuestion => asked is not null;

    /// <summary>The window's own act for hiding to the notification area once the user confirms.</summary>
    public void ShowIn(Action hideWindow) => hide = hideWindow;

    /// <summary>
    /// The user closed the window with <c>Keep running when I close the window</c> on; true holds the window shown with the
    /// first-close question on the page, false lets the caller hide immediately. <paramref name="listening"/> is the page
    /// generation that has loaded and listens, or null when no page can answer.
    /// </summary>
    public bool HoldClose(StartupFile? startup, long? listening, Action<string> toPage)
    {
        if (startup is null || startup.Current.CloseToTrayNoticeShown)
        {
            Dismiss(toPage);
            return false;
        }

        if (listening is not { } generation)
        {
            asked = null;
            return false;
        }

        if (asked is { } open && open.Generation == generation)
        {
            return true;
        }

        asked = (++requests, generation);
        toPage(new JsonObject
        {
            ["type"] = QuestionType,
            ["request"] = requests,
        }.ToJsonString());
        return true;
    }

    /// <summary>
    /// The page asked can answer no more (it failed, went, or was loaded again): the pending question ends unrecorded and
    /// the window stays open without quitting, so a live call keeps running and the next close asks again.
    /// </summary>
    public void PageGone() => asked = null;

    /// <summary>The page's answer to question <c>request</c>: <c>hide</c>, <c>quit</c>, or <c>cancel</c>.</summary>
    public IntentAnswer Answer(Intent intent, long generation, StartupFile? startup, bool closesToTray)
    {
        var arguments = intent.Arguments;
        if (!arguments.TryGetValue("request", out var requestText) || !long.TryParse(requestText, out var request)
            || !arguments.TryGetValue("answer", out var answer) || answer is not ("hide" or "quit" or "cancel"))
        {
            return IntentAnswer.No("The answer must name the question and be hide, quit, or cancel.");
        }

        if (asked != (request, generation))
        {
            return IntentAnswer.No("That question is no longer open.");
        }

        asked = null;
        if (answer == "hide" && !closesToTray)
        {
            return IntentAnswer.No("That question is no longer open.");
        }

        if (answer == "hide")
        {
            // A record that cannot be written leaves the mark unset so the next close asks again, while hiding still runs.
            startup?.Update(choices => choices with { CloseToTrayNoticeShown = true });
            hide?.Invoke();
        }
        else if (answer == "quit")
        {
            quitApp();
        }

        return IntentAnswer.Yes;
    }

    /// <summary>Takes any open question off the page through <paramref name="toPage"/> without recording.</summary>
    public void Dismiss(Action<string> toPage)
    {
        if (asked is not { } open)
        {
            return;
        }

        asked = null;
        toPage(new JsonObject
        {
            ["type"] = QuestionType,
            ["request"] = open.Request,
            [DismissedField] = true,
        }.ToJsonString());
    }
}
