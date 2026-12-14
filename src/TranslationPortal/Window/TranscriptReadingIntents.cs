using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The page asking for readings over one transcript text (<c>read-transcript</c>, with <c>language</c> <c>ja</c> or
/// <c>zh</c> and the <c>text</c>), answered by a <c>transcript-readings</c> message carrying the request's id and the
/// text's pieces, then accepted. Readings are display alone: nothing here touches Directions, an engine, or a file
/// (G18, N3, R4), and requests are read one at a time, off the window's thread.
/// </summary>
internal sealed class TranscriptReadingIntents(string appFolder)
{
    public const string ReadName = "read-transcript";
    public const string ReadingsType = "transcript-readings";

    /// <summary>The longest text read, in UTF-16 code units: an entry's text is far shorter.</summary>
    public const int MaxTextLength = 20_000;

    private readonly TranscriptReadings readings = new(appFolder);
    private readonly Lock gate = new();
    private Task queue = Task.CompletedTask;

    public static bool Handles(string name) => name == ReadName;

    /// <summary>How many texts have been read: none until the page first asks.</summary>
    public int TextsRead => readings.TextsRead;

    /// <summary>
    /// Reads the text the intent names, handing <paramref name="send"/> the readings message before the answer; refused,
    /// with nothing sent, for anything but a language that takes readings and a text within <see cref="MaxTextLength"/>.
    /// A request whose page has gone by its turn (<paramref name="wanted"/> false) is passed over unread.
    /// </summary>
    public Task<IntentAnswer> Ask(long id, Intent intent, Action<string> send, Func<bool>? wanted = null)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(send);
        var arguments = intent.Arguments ?? new Dictionary<string, string>();
        if (arguments.Count != 2
            || !arguments.TryGetValue("language", out var name) || !LanguageNames.TryParse(name, out var language) || !TranscriptReadings.Reads(language)
            || !arguments.TryGetValue("text", out var text) || text.Length is 0 or > MaxTextLength)
        {
            return Task.FromResult(IntentAnswer.No("Readings are shown over Japanese or Mandarin Chinese text only."));
        }

        lock (gate)
        {
            var read = queue.ContinueWith(
                _ =>
                {
                    if (wanted?.Invoke() == false)
                    {
                        return IntentAnswer.No("The page that asked has gone.");
                    }

                    send(Message(id, readings.Read(text, language)));
                    return IntentAnswer.Yes;
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
            queue = read;
            return read;
        }
    }

    /// <summary>The readings of request <paramref name="id"/>: its text's pieces in order, each with its reading or null.</summary>
    public static string Message(long id, IReadOnlyList<ReadingPiece> pieces) => new JsonObject
    {
        ["type"] = ReadingsType,
        ["id"] = id,
        ["pieces"] = new JsonArray([.. pieces.Select(piece => (JsonNode)new JsonArray(JsonValue.Create(piece.Text), piece.Reading is null ? null : JsonValue.Create(piece.Reading)))]),
    }.ToJsonString();
}
