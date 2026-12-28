using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>
/// The Settings part: the only code that names or opens <c>settings.json</c>. Every change is checked against
/// <see cref="SettingsRules"/>, written whole to a new file, and moved over <c>settings.json</c>; only then does the
/// document it gives out change and is every subscriber handed the whole new document.
/// The app makes one store per folder: each store keeps its own document, so two over one folder would overwrite each other.
/// </summary>
public sealed partial class SettingsStore
{
    public const string FileName = "settings.json";

    private const string ReplacementFileName = "settings.json.new";
    private const string NotSavedReason = "The change could not be saved.";
    private const string OwnFolderReason = "That folder holds TranslationPortal's own files, so the file was not exported. Choose another place.";
    private const string NotExportedReason = "The file was not exported: TranslationPortal could not write it there. Choose another place.";
    private const string OwnFolderImportReason = "That is one of TranslationPortal's own files, not an exported file, so nothing was imported.";
    private const string NotReadReason = "TranslationPortal could not read that file, so nothing was imported.";
    private const string ChangedSinceReason = "Your settings changed after the file was compared with them, so nothing was imported. Import the file again.";
    private const string NotImportedReason = "The file was not imported: the change could not be saved. Everything is as it was.";

    // Far beyond any document the window can build; a larger file is not one, and is not read into memory.
    private const long MaxImportBytes = 64L * 1024 * 1024;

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
        if (IsLater(document.Version, BuildVersion))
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

    public SettingsResult CreateProfile(string name, Language userLanguage, Language callLanguage, string context, string? afterId = null, string voiceStyle = "")
    {
        var id = Guid.NewGuid().ToString("N");
        var result = Change(document => document with
        {
            Profiles = PlaceNewProfile(document, new Profile(id, name.Trim(), userLanguage, callLanguage, context, SettingsRules.TrimVoiceStyle(voiceStyle)), afterId),
            SelectedProfileId = document.Profiles.IsEmpty ? id : document.SelectedProfileId,
        });
        return result.IsSaved ? result with { ProfileId = id } : result;
    }

    public SettingsResult EditProfile(string id, string name, Language userLanguage, Language callLanguage, string context, string? voiceStyle = null) =>
        Change(document => document.FindProfile(id) is { } profile
            ? document with
            {
                Profiles = document.Profiles.Replace(
                    profile, new Profile(id, name.Trim(), userLanguage, callLanguage, context, voiceStyle is null ? profile.VoiceStyle : SettingsRules.TrimVoiceStyle(voiceStyle))),
            }
            : Refuse("That profile does not exist."));

    /// <summary>
    /// Deleting the incoming direction's own profile returns incoming to the profile governing outgoing; deleting that
    /// one leaves the directions it governed without a profile until the user selects another (G16).
    /// </summary>
    public SettingsResult DeleteProfile(string id) =>
        Change(document => document.FindProfile(id) is { } profile
            ? document with
            {
                Profiles = document.Profiles.Remove(profile),
                SelectedProfileId = document.SelectedProfileId == id ? null : document.SelectedProfileId,
                IncomingProfileId = document.IncomingProfileId == id ? null : document.IncomingProfileId,
            }
            : Refuse("That profile does not exist."));

    /// <summary>
    /// Selects the profile governing outgoing, and incoming too unless a separate incoming profile other than
    /// <paramref name="id"/> is selected: selecting the incoming profile for outgoing leaves one profile governing both (G16).
    /// </summary>
    public SettingsResult SelectProfile(string id) =>
        Change(document => document.FindProfile(id) is not null
            ? document with
            {
                SelectedProfileId = id,
                IncomingProfileId = document.SeparateIncomingProfileId == id ? null : document.SeparateIncomingProfileId,
            }
            : Refuse("That profile does not exist."));

    public SettingsResult AssignHotkey(HotkeyAction action, Hotkey hotkey) =>
        Change(document => document with { Hotkeys = document.Hotkeys.SetItem(action, hotkey) });

    /// <summary>Whether <paramref name="action"/> can return to unassigned: every one but push-to-talk and pass-through, which always keep a hotkey (G8, G11).</summary>
    public static bool CanClearHotkey(HotkeyAction action) => action is not (HotkeyAction.PushToTalk or HotkeyAction.PassThrough);

    /// <summary>Returns an optional hotkey to unassigned; push-to-talk and pass-through always keep one (G8, G11).</summary>
    public SettingsResult ClearHotkey(HotkeyAction action) =>
        Change(document => CanClearHotkey(action)
            ? document with { Hotkeys = document.Hotkeys.Remove(action) }
            : Refuse($"Push-to-talk and {Hotkey.TranslateOnOffLabel} always have a hotkey; give it another key instead."));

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
        Change(document => document with { OutgoingVoiceVolume = volume }, voiceVolumeEdit: true);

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

    /// <summary>
    /// Writes everything saved to <paramref name="path"/> as an export file (G31, State Export and import), stamped with
    /// this build's version, which is the build that wrote it. Refuses a path in Settings' own folder, so an export never
    /// replaces <c>settings.json</c>, the file about to replace it, or the cloud key file (R5). Changes nothing saved.
    /// </summary>
    public SettingsResult Export(string path)
    {
        string target;
        try
        {
            target = Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new SettingsResult(SettingsOutcome.NotSaved, NotExportedReason);
        }

        if (IsDeviceOrVerbatim(target))
        {
            return new SettingsResult(SettingsOutcome.NotSaved, NotExportedReason);
        }

        if (IsInOwnFolder(target))
        {
            return new SettingsResult(SettingsOutcome.Refused, OwnFolderReason);
        }

        byte[] bytes;
        lock (gate)
        {
            bytes = SettingsExportFile.Encode(current with { Version = BuildVersion });
        }

        return WriteExport(target, bytes);
    }

    /// <summary>
    /// Reads and checks the export file at <paramref name="path"/> once (G31, State Export and import) and pairs its
    /// document with the saved one it would replace. Changes nothing saved, and opens nothing in Settings' own folder.
    /// </summary>
    public SettingsImportReading ReadImport(string path)
    {
        string source;
        try
        {
            source = Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new SettingsImportReading(null, NotReadReason);
        }

        // settings.json, the file about to replace it, the cloud key file, the window-placement and startup files are never opened as an export file (R5);
        // any other file, wherever it is, is judged by its bytes.
        if (IsDeviceOrVerbatim(source) || IsOwnFile(source))
        {
            return new SettingsImportReading(null, OwnFolderImportReason);
        }

        byte[] bytes;
        try
        {
            using var file = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > MaxImportBytes)
            {
                return new SettingsImportReading(null, "The file is far larger than any settings file, so nothing was imported.");
            }

            bytes = new byte[file.Length];
            file.ReadExactly(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new SettingsImportReading(null, NotReadReason);
        }

        SettingsDocument document;
        try
        {
            document = SettingsExportFile.Decode(bytes, BuildVersion);
        }
        catch (ImportRefusedException refused)
        {
            return new SettingsImportReading(null, refused.Message);
        }

        return new SettingsImportReading(new SettingsImport(document, Current), null);
    }

    /// <summary>
    /// Replaces everything saved with the import's document, exactly, by the one move every change makes (G31): a failure
    /// or a kill leaves the whole document before it. Refused when another document was saved after the import was read.
    /// </summary>
    public SettingsResult Import(SettingsImport import)
    {
        ArgumentNullException.ThrowIfNull(import);
        var result = Change(
            document => ReferenceEquals(document, import.Replaces) ? import.Document : Refuse(ChangedSinceReason),
            explicitEngineChoice: true, chooseMicrophone: true, chooseHeadphones: true);
        return result.Outcome == SettingsOutcome.NotSaved ? result with { Reason = NotImportedReason } : result;
    }

    /// <summary>Whether a document carrying <paramref name="version"/> was written by a build later than <paramref name="build"/>.</summary>
    internal static bool IsLater(Version version, Version build) =>
        new Version(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0))
            > new Version(build.Major, build.Minor, Math.Max(build.Build, 0), Math.Max(build.Revision, 0));

    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));

    // A device or verbatim path skips the normalization the folder check relies on.
    private static bool IsDeviceOrVerbatim(string fullPath) =>
        fullPath.StartsWith(@"\\?\", StringComparison.Ordinal) || fullPath.StartsWith(@"\\.\", StringComparison.Ordinal);

    private bool IsOwnFile(string fullPath) =>
        string.Equals(Path.GetDirectoryName(fullPath), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder)), StringComparison.OrdinalIgnoreCase)
        && ((string[])[FileName, ReplacementFileName, .. EngineRegistry.KeyFileNames, WindowPlacementNames.FileName, WindowPlacementNames.Replacement,
                StartupFileNames.FileName, StartupFileNames.Replacement])
            .Contains(Path.GetFileName(fullPath), StringComparer.OrdinalIgnoreCase);

    private bool IsInOwnFolder(string fullPath)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder));
        return string.Equals(fullPath, folder, StringComparison.OrdinalIgnoreCase)
            || fullPath.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Writes a new file of its own beside the target and moves it over the target, so a kill or a failed write never
    /// leaves an earlier export cut short, and a name linked to another file replaces the name, not that file's bytes.
    /// </summary>
    private SettingsResult WriteExport(string target, byte[] bytes)
    {
        if (Path.GetDirectoryName(target) is not { Length: > 0 } directory)
        {
            return new SettingsResult(SettingsOutcome.NotSaved, NotExportedReason);
        }

        // A short name of its own, so a target name near Windows' limit still has room beside it.
        var name = $"{Guid.NewGuid():N}.partial";
        var partial = Path.Combine(directory, name);
        try
        {
            using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
            }

            // The new file seen in Settings' own folder: the target's folder is that folder under another name (a junction).
            if (File.Exists(Path.Combine(Folder, name)))
            {
                File.Delete(partial);
                return new SettingsResult(SettingsOutcome.Refused, OwnFolderReason);
            }

            File.Move(partial, target, overwrite: true);
            return new SettingsResult(SettingsOutcome.Saved);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(partial);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Its own name: nothing reads it, and it replaces nothing.
            }

            return new SettingsResult(SettingsOutcome.NotSaved, NotExportedReason);
        }
    }

    private static SettingsDocument Refuse(string reason) => throw new RefusedChange(reason);

    private SettingsResult Change(Func<SettingsDocument, SettingsDocument> edit, bool explicitEngineChoice = false,
        bool chooseMicrophone = false, bool chooseHeadphones = false, bool voiceVolumeEdit = false, VolumeMatchWrite? match = null)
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

            if (!TryReplaceFile(SettingsJson.Write(next), match))
            {
                if (match is { Cancelled: true })
                {
                    return new SettingsResult(SettingsOutcome.Refused, "The volume test ended before the change was saved.");
                }

                return new SettingsResult(SettingsOutcome.NotSaved, NotSavedReason);
            }

            // Only now, with the new document under settings.json, does anyone see it.
            RecordVolumeMatchChange(next, voiceVolumeEdit || explicitEngineChoice || chooseMicrophone || chooseHeadphones);
            current = next;
            RecordDeviceChoices(chooseMicrophone, chooseHeadphones);
            if (explicitEngineChoice)
            {
                Interlocked.Increment(ref engineChoiceVersion);
            }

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
    private bool TryReplaceFile(byte[] bytes, VolumeMatchWrite? match)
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

            if (match?.BeginMove() == false)
            {
                File.Delete(replacementPath);
                return false;
            }

            File.Move(replacementPath, documentPath, overwrite: true);
            match?.ConfirmMove();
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
