using System.Text.Json.Nodes;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The open mic timing meter on Settings → Outgoing, beside <see cref="WindowMessages"/> (Composition Window, G9, G10):
/// the view's <c>openMicPreview</c>, what the meter can show and the visit whose Test timing runs; and
/// <c>open-mic-meter</c>, one reading for one page and visit, numbers and a phase only (N3, R4). The page sends
/// <c>open-mic-meter-visit</c> with its visit while it shows the meter uncovered, or null, as it does for Audio's chooser,
/// and asks with the intent <c>open-mic-preview</c> (<c>on</c>: <c>true</c> or <c>false</c>, and that <c>visit</c>).
/// </summary>
public static class OpenMicMeterMessages
{
    public const string ReadingType = "open-mic-meter";
    public const string VisitType = "open-mic-meter-visit";

    /// <summary>The page's meter visit, or null when the message is another type; a visit that is not a positive number or null is no message.</summary>
    internal static PageMessage? ReadVisit(string type, JsonObject message)
    {
        if (type != VisitType || !message.TryGetPropertyValue("visit", out var visit))
        {
            return null;
        }

        return visit switch
        {
            null => new PageOpenMicMeter(null),
            JsonValue scalar when scalar.TryGetValue<int>(out var number) && number > 0 => new PageOpenMicMeter(number),
            _ => null,
        };
    }

    public static JsonObject Preview(OpenMicPreviewView preview) => new()
    {
        ["state"] = State(preview.State),
        ["visit"] = preview.Visit,
        ["failure"] = preview.Failure,
        ["failureVisit"] = preview.FailureVisit,
    };

    public static string Reading(OpenMicMeterReading reading) => new JsonObject
    {
        ["type"] = ReadingType,
        ["visit"] = reading.Visit,
        ["live"] = reading.Live,
        ["phase"] = reading.Phase switch
        {
            OpenMicMeterPhase.Listening => "listening",
            OpenMicMeterPhase.Speaking => "speaking",
            OpenMicMeterPhase.Pause => "pause",
            _ => "failed",
        },
        ["speechMilliseconds"] = reading.SpeechMilliseconds,
        ["maximumMilliseconds"] = reading.MaximumMilliseconds,
        ["pauseMilliseconds"] = reading.PauseMilliseconds,
        ["pauseLengthMilliseconds"] = reading.PauseLengthMilliseconds,
        ["ends"] = reading.Ends,
        ["lastCut"] = reading.LastCut switch
        {
            SpeechCut.Pause => "pause",
            SpeechCut.Maximum => "maximum",
            _ => null,
        },
        ["lastLengthMilliseconds"] = reading.LastLengthMilliseconds,
        ["peak"] = reading.Peak,
    }.ToJsonString();

    private static string State(OpenMicPreviewState state) => state switch
    {
        OpenMicPreviewState.Available => "available",
        OpenMicPreviewState.Testing => "testing",
        OpenMicPreviewState.Live => "live",
        OpenMicPreviewState.PassThrough => "pass-through",
        OpenMicPreviewState.Busy => "busy",
        _ => "no-microphone",
    };
}

/// <summary>The page shows the open mic timing meter uncovered in visit <paramref name="Visit"/>, or no longer shows it (null).</summary>
public sealed record PageOpenMicMeter(int? Visit) : PageMessage;

public sealed partial class WindowHost
{
    /// <summary>A meter reading reaches only the page it was taken for, in order behind the views before it.</summary>
    public void OpenMicMeterChanged(OpenMicMeterReading reading) =>
        toWindowThread(() => SendForPage(OpenMicMeterMessages.Reading(reading), reading.PageGeneration));
}
