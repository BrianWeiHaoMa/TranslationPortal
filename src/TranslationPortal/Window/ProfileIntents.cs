using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

internal static class ProfileIntents
{
    public static IntentAnswer Save(Intent intent, SettingsStore settings, DirectionsPart directions, bool editing)
    {
        var args = intent.Arguments;
        var id = args.GetValueOrDefault("id");
        if (args.Count != (editing ? 5 : 4) || (editing && string.IsNullOrEmpty(id))
            || !args.TryGetValue("name", out var name) || !args.TryGetValue("context", out var context)
            || !LanguageNames.TryParse(args.GetValueOrDefault("userLanguage"), out var userLanguage)
            || !LanguageNames.TryParse(args.GetValueOrDefault("callLanguage"), out var callLanguage))
        {
            return IntentAnswer.No("Use the profile editor to name the profile and choose both languages. The profile was not saved.");
        }

        var languages = directions.ReadProfileLanguages();
        if (languages is null || languages.Count == 0)
        {
            return IntentAnswer.No("Choose an available engine before saving a profile. The profile was not saved.");
        }

        if (!languages.Contains(userLanguage) || !languages.Contains(callLanguage))
        {
            return IntentAnswer.No("The selected engine does not offer both languages. Choose from its languages and save again.");
        }

        var result = editing
            ? settings.EditProfile(id!, name, userLanguage, callLanguage, context)
            : settings.CreateProfile(name, userLanguage, callLanguage, context);
        return Confirm(result, directions, editing ? "Profile changes saved." : "Profile created.");
    }

    public static IntentAnswer ApplyToProfile(
        Intent intent, Func<string, SettingsResult> change, DirectionsPart directions, string confirmation)
    {
        if (intent.Arguments.Count != 1 || string.IsNullOrEmpty(intent.Arguments.GetValueOrDefault("id")))
        {
            return IntentAnswer.No("Choose a profile from the list. The change was not saved.");
        }

        return Confirm(change(intent.Arguments["id"]), directions, confirmation);
    }

    public static IntentAnswer ClearIncoming(Intent intent, SettingsStore settings, DirectionsPart directions)
    {
        if (intent.Arguments.Count != 0)
        {
            return IntentAnswer.No("Returning to one shared profile takes no arguments. The change was not saved.");
        }

        return Confirm(settings.SelectIncomingProfile(null), directions, "Incoming now uses the same profile as outgoing.");
    }

    private static IntentAnswer Confirm(SettingsResult result, DirectionsPart directions, string confirmation)
    {
        if (!result.IsSaved)
        {
            return IntentAnswer.No(result.Reason!);
        }

        // A hold begun after confirmation must find the new governing profile even if Directions was busy during the write.
        directions.Drained().GetAwaiter().GetResult();
        return new IntentAnswer(true, confirmation);
    }
}
