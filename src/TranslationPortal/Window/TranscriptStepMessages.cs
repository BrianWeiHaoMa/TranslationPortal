using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// Where an entry's delay went, as the entry message carries it (Composition Window): each step's milliseconds, the
/// translation's null when nothing was translated (G17), the wait outside the steps, and where the local models
/// served the steps.
/// </summary>
internal static class TranscriptStepMessages
{
    internal static JsonObject? Steps(StepTimes? steps) => steps is null ? null : new JsonObject
    {
        ["recognizeMilliseconds"] = Milliseconds(steps.Recognize),
        ["translateMilliseconds"] = steps.Translate is { } translate ? Milliseconds(translate) : null,
        ["synthesizeMilliseconds"] = Milliseconds(steps.Synthesize),
        ["waitedMilliseconds"] = Milliseconds(steps.Waited),
        ["hardware"] = HardwareName(steps.Hardware),
    };

    /// <summary>
    /// What the page calls where the local models run: <c>graphics-card</c>, <c>processor-card-failed</c>,
    /// <c>processor-no-card</c>, <c>processor-chosen</c> (Processor only, G2), or null.
    /// </summary>
    internal static string? HardwareName(LocalModelsHardware? hardware) => hardware switch
    {
        LocalModelsHardware.GraphicsCard => "graphics-card",
        LocalModelsHardware.ProcessorAfterCardFailed => "processor-card-failed",
        LocalModelsHardware.ProcessorWithoutCard => "processor-no-card",
        LocalModelsHardware.ProcessorByChoice => "processor-chosen",
        _ => null,
    };

    /// <summary>A span as the page is sent it: whole milliseconds, rounded.</summary>
    internal static long Milliseconds(TimeSpan span) => (long)Math.Round(span.TotalMilliseconds);
}
