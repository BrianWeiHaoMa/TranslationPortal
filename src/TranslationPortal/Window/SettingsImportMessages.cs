using System.Text.Json.Nodes;

namespace TranslationPortal.Window;

/// <summary>
/// The import's message to the page, beside <see cref="WindowMessages"/>: <c>settings-import</c>, with the file waiting for
/// the user's answer by its name alone (never a path) and each difference it would make (its group, what it is, and how it reads here and in the file), or null when none waits; and why
/// the last import ended unanswered, or null (G31).
/// </summary>
internal static class SettingsImportMessages
{
    public const string ImportType = "settings-import";

    public static string State(SettingsImportState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new JsonObject
        {
            ["type"] = ImportType,
            ["pending"] = state.File is null ? null : new JsonObject
            {
                ["file"] = state.File,
                ["differences"] = new JsonArray([.. state.Differences.Select(difference => (JsonNode?)new JsonObject
                {
                    ["group"] = difference.Group,
                    ["label"] = difference.Label,
                    ["before"] = difference.Before,
                    ["after"] = difference.After,
                })]),
            },
            ["notice"] = state.Notice,
        }.ToJsonString();
    }
}
