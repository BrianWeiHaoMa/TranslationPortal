using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The one definition of every message between the host and the page (Composition Window: "The host defines every
/// message's shape"). Each is a JSON object with a <c>type</c>. To the page: <c>view</c>, the whole view state, and
/// <c>answer</c>, an intent accepted or refused with its reason. From the page: <c>loaded</c>, once it listens, and
/// <c>intent</c>, a name with string arguments and a number the answer repeats.
/// </summary>
public static class WindowMessages
{
    public const string ViewType = "view";
    public const string AnswerType = "answer";
    public const string LoadedType = "loaded";
    public const string IntentType = "intent";

    // The one table of the names the page is sent for what a mode lacks.
    private static readonly (OutgoingLacks Value, string Name)[] LackNames =
    [
        (OutgoingLacks.Microphone, "microphone"),
        (OutgoingLacks.VirtualMicrophone, "virtual-microphone"),
        (OutgoingLacks.Profile, "profile"),
        (OutgoingLacks.EngineNotReady, "engine-not-ready"),
        (OutgoingLacks.EngineLanguage, "engine-language"),
    ];

    // What the window calls each engine (P3, P4).
    private static readonly (EngineName Value, string Label)[] EngineLabels =
    [
        (EngineName.Local, "Local engine"),
        (EngineName.Gemini, "Gemini"),
    ];

    /// <summary>The whole view state, as the page is sent it.</summary>
    public static string View(DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var message = new JsonObject
        {
            ["type"] = ViewType,
            ["outgoing"] = new JsonObject
            {
                ["mode"] = OutgoingModeNames.Name(view.Mode),
                ["passThroughLacks"] = Lacks(view.PassThroughLacks),
                ["translatingLacks"] = Lacks(view.TranslatingLacks),
                ["setback"] = view.Setback is { } setback
                    ? new JsonObject
                    {
                        ["mode"] = OutgoingModeNames.Name(setback.Mode),
                        ["refused"] = setback.Refused,
                        ["lacked"] = Lacks(setback.Lacked),
                    }
                    : null,
                ["carriesOwnVoice"] = view.TranslatingCarriesOwnVoice,
            },
            ["engine"] = new JsonObject
            {
                ["name"] = view.Engine.Name(),
                ["label"] = EngineLabels.First(entry => entry.Value == view.Engine).Label,
                ["isLocal"] = view.EngineIsLocal,
            },
        };
        return message.ToJsonString();
    }

    /// <summary>The answer to the page's intent numbered <paramref name="id"/>.</summary>
    public static string Answer(long id, IntentAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var message = new JsonObject
        {
            ["type"] = AnswerType,
            ["id"] = id,
            ["accepted"] = answer.Accepted,
            ["reason"] = answer.Reason,
        };
        return message.ToJsonString();
    }

    /// <summary>
    /// Reads one message from the page: a <see cref="PageLoaded"/>, a <see cref="PageIntent"/>, or null for text that
    /// is not a message this host knows. An intent whose name or arguments are malformed is a <see cref="PageIntent"/>
    /// with no intent, so it can still be answered.
    /// </summary>
    public static PageMessage? Read(string json)
    {
        try
        {
            return ReadMessage(JsonNode.Parse(json));
        }
        catch (Exception e) when (e is JsonException or ArgumentException)
        {
            // Not JSON, or an object naming a property twice, which the node only finds when it is first read.
            return null;
        }
    }

    private static PageMessage? ReadMessage(JsonNode? node)
    {
        if (node is not JsonObject message || !TryString(message["type"], out var type))
        {
            return null;
        }

        if (type == LoadedType)
        {
            return new PageLoaded();
        }

        if (type != IntentType || message["id"] is not JsonValue idValue || !idValue.TryGetValue<long>(out var id))
        {
            return null;
        }

        if (!TryString(message["name"], out var name) || !TryArguments(message["arguments"], out var arguments))
        {
            return new PageIntent(id, null);
        }

        return new PageIntent(id, new Intent(name, arguments));
    }

    private static JsonArray Lacks(OutgoingLacks lacks) =>
        new([.. LackNames.Where(entry => lacks.HasFlag(entry.Value)).Select(entry => (JsonNode)JsonValue.Create(entry.Name))]);

    private static bool TryString(JsonNode? node, out string value)
    {
        if (node is JsonValue scalar && scalar.TryGetValue<string>(out var text))
        {
            value = text;
            return true;
        }

        value = "";
        return false;
    }

    private static bool TryArguments(JsonNode? node, out IReadOnlyDictionary<string, string> arguments)
    {
        var read = new Dictionary<string, string>();
        arguments = read;
        if (node is null)
        {
            return true;
        }

        if (node is not JsonObject given)
        {
            return false;
        }

        try
        {
            foreach (var (key, value) in given)
            {
                if (!TryString(value, out var text))
                {
                    return false;
                }

                read[key] = text;
            }
        }
        catch (ArgumentException)
        {
            // An argument named twice.
            return false;
        }

        return true;
    }
}

/// <summary>A message the page sent.</summary>
public abstract record PageMessage;

/// <summary>The page has loaded and listens.</summary>
public sealed record PageLoaded : PageMessage;

/// <summary>An intent numbered <paramref name="Id"/>; <paramref name="Intent"/> is null when the page sent it malformed.</summary>
public sealed record PageIntent(long Id, Intent? Intent) : PageMessage;
