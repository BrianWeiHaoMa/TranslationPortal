using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>
/// The Settings part: the only code that names or opens <c>settings.json</c>. Every change is checked against
/// <see cref="SettingsRules"/>, written whole to a new file, and moved over <c>settings.json</c>; only then does the
/// document it gives out change and is every subscriber handed the whole new document.
/// The app makes one store per folder: each store keeps its own document, so two over one folder would overwrite each other.
/// </summary>
public sealed class SettingsStore
{
    public const string FileName = "settings.json";

    private const string ReplacementFileName = "settings.json.new";
    private const string NotSavedReason = "The change could not be saved.";

    private readonly object gate = new();
    private readonly List<Action<SettingsDocument>> subscribers = [];
    private readonly string documentPath;
    private readonly string replacementPath;
    private SettingsDocument current;
    private bool handingOut;

    private SettingsStore(string folder, SettingsDocument current)
    {
        Folder = folder;
        documentPath = Path.Combine(folder, FileName);
        replacementPath = Path.Combine(folder, ReplacementFileName);
        this.current = current;
    }

    /// <summary>The version of this build, which every document it writes carries.</summary>
    public static Version BuildVersion { get; } = Normalize(typeof(SettingsStore).Assembly.GetName().Version!);

    public string Folder { get; }

    public SettingsDocument Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }

    /// <summary>
    /// Makes Settings over <paramref name="folder"/>. With no <c>settings.json</c> the document is the defaults and
    /// nothing is written. A file this build cannot read whole, or one a later build wrote, throws
    /// <see cref="SettingsUnreadableException"/> rather than be replaced by the defaults.
    /// </summary>
    public static SettingsStore Open(string folder)
    {
        var defaults = SettingsDocument.Defaults(BuildVersion);
        var path = Path.Combine(folder, FileName);
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new SettingsStore(folder, defaults);
        }

        var document = SettingsJson.Read(bytes, defaults);
        if (Normalize(document.Version) > BuildVersion)
        {
            throw new SettingsUnreadableException($"settings.json was written by a later version ({document.Version}).");
        }

        if (SettingsRules.Check(document) is { } reason)
        {
            throw new SettingsUnreadableException($"settings.json breaks a rule: {reason}");
        }

        return new SettingsStore(folder, document);
    }

    /// <summary>Hands <paramref name="handler"/> the current document at once, then each saved document whole.</summary>
    public IDisposable Subscribe(Action<SettingsDocument> handler)
    {
        lock (gate)
        {
            subscribers.Add(handler);
            try
            {
                HandOut([handler], current);
            }
            catch
            {
                subscribers.Remove(handler);
                throw;
            }
        }

        return new Subscription(this, handler);
    }

    public SettingsResult CreateProfile(string name, Language userLanguage, Language callLanguage, string context)
    {
        var id = Guid.NewGuid().ToString("N");
        var result = Change(document => document with
        {
            Profiles = document.Profiles.Add(new Profile(id, name.Trim(), userLanguage, callLanguage, context)),
        });
        return result.IsSaved ? result with { ProfileId = id } : result;
    }

    public SettingsResult EditProfile(string id, string name, Language userLanguage, Language callLanguage, string context) =>
        Change(document => document.FindProfile(id) is { } profile
            ? document with
            {
                Profiles = document.Profiles.Replace(profile, new Profile(id, name.Trim(), userLanguage, callLanguage, context)),
            }
            : Refuse("That profile does not exist."));

    /// <summary>Deleting the selected profile leaves none selected until the user selects another (G16).</summary>
    public SettingsResult DeleteProfile(string id) =>
        Change(document => document.FindProfile(id) is { } profile
            ? document with
            {
                Profiles = document.Profiles.Remove(profile),
                SelectedProfileId = document.SelectedProfileId == id ? null : document.SelectedProfileId,
            }
            : Refuse("That profile does not exist."));

    public SettingsResult SelectProfile(string id) =>
        Change(document => document.FindProfile(id) is not null
            ? document with { SelectedProfileId = id }
            : Refuse("That profile does not exist."));

    public SettingsResult AssignHotkey(HotkeyAction action, Hotkey hotkey) =>
        Change(document => document with { Hotkeys = document.Hotkeys.SetItem(action, hotkey) });

    /// <summary>Whether <paramref name="action"/> can return to unassigned: off and cancel can; push-to-talk and pass-through always keep a hotkey (G8, G11).</summary>
    public static bool CanClearHotkey(HotkeyAction action) => action is HotkeyAction.Off or HotkeyAction.Cancel;

    /// <summary>Returns the off or cancel hotkey to unassigned; push-to-talk and pass-through always keep one (G8, G11).</summary>
    public SettingsResult ClearHotkey(HotkeyAction action) =>
        Change(document => CanClearHotkey(action)
            ? document with { Hotkeys = document.Hotkeys.Remove(action) }
            : Refuse("Push-to-talk and pass-through always have a hotkey; give it another key instead."));

    public SettingsResult ChooseMicrophone(DeviceChoice microphone) =>
        Change(document => document with { Microphone = microphone });

    public SettingsResult ChooseHeadphones(DeviceChoice headphones) =>
        Change(document => document with { Headphones = headphones });

    public SettingsResult ChooseEngine(EngineName engine) =>
        Change(document => document with { Engine = engine });

    /// <summary>Stores a voice by name; whether the engine offers it is checked where the voice is used.</summary>
    public SettingsResult ChooseVoice(EngineName engine, Language language, string voice) =>
        Change(document => document with { Voices = document.Voices.SetItem(new VoiceSlot(engine, language), voice) });

    public SettingsResult SetOutgoingCaptureStyle(OutgoingCaptureStyle style) =>
        Change(document => document with { OutgoingCaptureStyle = style });

    public SettingsResult SetOpenMicPauseMilliseconds(int milliseconds) =>
        Change(document => document with { OpenMicPauseMilliseconds = milliseconds });

    public SettingsResult SetOpenMicMaximumMilliseconds(int milliseconds) =>
        Change(document => document with { OpenMicMaximumMilliseconds = milliseconds });

    public SettingsResult SetOutgoingVoiceVolume(double volume) =>
        Change(document => document with { OutgoingVoiceVolume = volume });

    public SettingsResult SetOutgoingOriginalVolume(double volume) =>
        Change(document => document with { OutgoingOriginalVolume = volume });

    public SettingsResult SetModeSoundsSilenced(bool silenced) =>
        Change(document => document with { ModeSoundsSilenced = silenced });

    public SettingsResult SetMonitorVolume(double volume) =>
        Change(document => document with { MonitorVolume = volume });

    public SettingsResult SetRecentConversationLength(int length) =>
        Change(document => document with { RecentConversationLength = length });

    /// <summary>Sets the outgoing lag limit in milliseconds, or none with null (G27).</summary>
    public SettingsResult SetOutgoingLagLimitMilliseconds(int? milliseconds) =>
        Change(document => document with { OutgoingLagLimitMilliseconds = milliseconds });

    public SettingsResult ChooseTheme(ThemeChoice theme) =>
        Change(document => Enum.IsDefined(theme) ? document with { Theme = theme } : Refuse("That is not a theme."));

    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));

    private static SettingsDocument Refuse(string reason) => throw new RefusedChange(reason);

    private SettingsResult Change(Func<SettingsDocument, SettingsDocument> edit)
    {
        lock (gate)
        {
            // A change made from inside a subscriber would reach later subscribers before the document it replaces.
            if (handingOut)
            {
                throw new InvalidOperationException("A subscriber may not change settings while it is handed a document.");
            }

            SettingsDocument next;
            try
            {
                next = edit(current) with { Version = BuildVersion };
            }
            catch (RefusedChange refused)
            {
                return new SettingsResult(SettingsOutcome.Refused, refused.Message);
            }

            if (SettingsRules.Check(next) is { } reason)
            {
                return new SettingsResult(SettingsOutcome.Refused, reason);
            }

            if (!TryReplaceFile(SettingsJson.Write(next)))
            {
                return new SettingsResult(SettingsOutcome.NotSaved, NotSavedReason);
            }

            // Only now, with the new document under settings.json, does anyone see it.
            current = next;
            HandOut(subscribers.ToArray(), next);
            return new SettingsResult(SettingsOutcome.Saved);
        }
    }

    /// <summary>Hands the document to every subscriber, even when one throws; the exceptions are thrown afterwards.</summary>
    private void HandOut(Action<SettingsDocument>[] handlers, SettingsDocument document)
    {
        var failures = new List<Exception>();
        var outer = handingOut;
        handingOut = true;
        try
        {
            foreach (var handler in handlers)
            {
                try
                {
                    handler(document);
                }
                catch (Exception e)
                {
                    failures.Add(e);
                }
            }
        }
        finally
        {
            handingOut = outer;
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("A settings subscriber failed.", failures);
        }
    }

    /// <summary>
    /// Writes the whole document to a new file, closes it, then moves it over <c>settings.json</c>, so a kill at any
    /// moment leaves the old document or the new one whole under that name (S4). A replacement file left by a kill is
    /// deleted by the next save and never read.
    /// </summary>
    private bool TryReplaceFile(byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            // Deleted first, so the new document always goes into a new file of its own.
            File.Delete(replacementPath);
            using (var replacement = new FileStream(replacementPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                replacement.Write(bytes);
            }

            File.Move(replacementPath, documentPath, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(replacementPath);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Left for the next save, which deletes it first.
            }

            return false;
        }
    }

    private void Unsubscribe(Action<SettingsDocument> handler)
    {
        lock (gate)
        {
            subscribers.Remove(handler);
        }
    }

    private sealed class RefusedChange(string reason) : Exception(reason);

    private sealed class Subscription(SettingsStore store, Action<SettingsDocument> handler) : IDisposable
    {
        public void Dispose() => store.Unsubscribe(handler);
    }
}
