namespace TranslationPortal.Settings;

/// <summary>The interface's theme as the user chose it; it matches Windows' app colour mode until they choose otherwise (G32).</summary>
public enum ThemeChoice
{
    MatchWindows,
    Light,
    Dark,
}

public static class ThemeChoiceNames
{
    private static readonly (ThemeChoice Value, string Name)[] Table =
    [
        (ThemeChoice.MatchWindows, "match-windows"),
        (ThemeChoice.Light, "light"),
        (ThemeChoice.Dark, "dark"),
    ];

    public static string Name(this ThemeChoice choice) =>
        Table.FirstOrDefault(entry => entry.Value == choice).Name
        ?? throw new ArgumentOutOfRangeException(nameof(choice), choice, "Not a known theme choice.");

    public static bool TryParse(string? name, out ThemeChoice choice)
    {
        foreach (var entry in Table)
        {
            if (entry.Name == name)
            {
                choice = entry.Value;
                return true;
            }
        }

        choice = default;
        return false;
    }
}
