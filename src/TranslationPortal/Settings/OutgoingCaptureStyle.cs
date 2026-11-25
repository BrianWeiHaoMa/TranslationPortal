namespace TranslationPortal.Settings;

public enum OutgoingCaptureStyle
{
    PushToTalk,
    OpenMic,
}

public static class OutgoingCaptureStyleNames
{
    private static readonly (OutgoingCaptureStyle Value, string Name)[] Table =
    [
        (OutgoingCaptureStyle.PushToTalk, "push-to-talk"),
        (OutgoingCaptureStyle.OpenMic, "open-mic"),
    ];

    public static string Name(this OutgoingCaptureStyle style) =>
        Table.FirstOrDefault(entry => entry.Value == style).Name
        ?? throw new ArgumentOutOfRangeException(nameof(style), style, "Not a known capture style.");

    public static bool TryParse(string? name, out OutgoingCaptureStyle style)
    {
        foreach (var entry in Table)
        {
            if (entry.Name == name)
            {
                style = entry.Value;
                return true;
            }
        }

        style = default;
        return false;
    }
}
