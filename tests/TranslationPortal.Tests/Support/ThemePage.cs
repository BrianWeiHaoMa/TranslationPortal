using System.Text.Json.Nodes;

namespace TranslationPortal.Tests.Support;

/// <summary>The theme's intent and its part of the view message, as the page sends and reads them, through the composed app.</summary>
internal static class ThemePage
{
    /// <summary>The page asks to choose <paramref name="choice"/> (<c>match-windows</c>, <c>light</c> or <c>dark</c>); returns the answer.</summary>
    public static JsonObject Choose(AppRig app, string choice, long id) =>
        HotkeysPage.Ask(app, "choose-theme", id, new JsonObject { ["theme"] = choice });

    /// <summary>The theme the page was last told to show, and the choice it was told the user made.</summary>
    public static (string Theme, string Choice) Shown(AppRig app)
    {
        app.Settle();
        var theme = app.View["theme"]!;
        return ((string)theme["shown"]!, (string)theme["choice"]!);
    }
}
