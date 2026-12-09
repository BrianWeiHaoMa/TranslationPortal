using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Window;

namespace TranslationPortal.Start;

/// <summary>Starts Audio on the one clock, reporting to <paramref name="listener"/>.</summary>
public delegate AudioRouter AudioStart(IClock clock, IAudioListener listener);

/// <summary>Starts Hotkeys on the one clock, with its assignments from <paramref name="settings"/>, reporting to <paramref name="receiver"/>.</summary>
public delegate HotkeysPart HotkeysStart(IClock clock, SettingsStore settings, HotkeyReceiver receiver);

/// <summary>
/// The one place the parts are started together and handed each other's intakes (Composition): Directions, which
/// starts Audio as its listener, the window's host joined to it, and Hotkeys handing each key to Directions. Every part
/// reads the one clock it is given (R7). The app runs it on Windows' audio and keyboard; a check, on their stand-ins.
/// </summary>
public sealed class RunningParts
{
    private readonly HotkeysPart hotkeys;
    private readonly DirectionsPart directions;
    private readonly AudioRouter audio;
    private readonly SettingsIntents saving;
    private readonly HotkeyIntents hotkeyChanges;
    private readonly GeminiKeyIntents? keyChanges;
    private readonly LocalModelIntents? modelChanges;
    private readonly WindowTheme theme;
    private readonly SettingsImportIntents imports;
    private LocalEngine? local;
    private LocalModels? models;
    private bool shutDown;

    private RunningParts(
        HotkeysPart hotkeys, DirectionsPart directions, AudioRouter audio, SettingsIntents saving, HotkeyIntents hotkeyChanges,
        GeminiKeyIntents? keyChanges, LocalModelIntents? modelChanges, WindowTheme theme, SettingsImportIntents imports)
    {
        this.hotkeys = hotkeys;
        this.directions = directions;
        this.audio = audio;
        this.saving = saving;
        this.hotkeyChanges = hotkeyChanges;
        this.keyChanges = keyChanges;
        this.modelChanges = modelChanges;
        this.theme = theme;
        this.imports = imports;
    }

    public DirectionsPart Directions => directions;

    /// <summary>
    /// Starts the parts with both engines: the local engine over the one store of the models, its host started from
    /// <paramref name="hostPath"/>, and the cloud engine over the key owner. <see cref="Shutdown"/> ends the engine host
    /// and closes <paramref name="localModels"/>.
    /// </summary>
    internal static RunningParts StartWithEngines(
        IClock clock, SettingsStore settings, AudioStart startAudio, HotkeysStart startHotkeys, LocalModels localModels, string hostPath,
        GeminiKeys keys, WindowHost host) =>
        StartWithEngines(clock, settings, startAudio, startHotkeys, localModels, hostPath, new GeminiEngine(keys), host);

    /// <summary>As the other overload, with <paramref name="cloud"/> as the cloud engine beside the local one.</summary>
    internal static RunningParts StartWithEngines(
        IClock clock, SettingsStore settings, AudioStart startAudio, HotkeysStart startHotkeys, LocalModels localModels, string hostPath,
        IEngine cloud, WindowHost host)
    {
        var local = new LocalEngine(localModels, hostPath, EngineHostContainment.Contain);
        try
        {
            var parts = Start(clock, settings, startAudio, startHotkeys, [local, cloud], host);
            parts.local = local;
            parts.models = localModels;
            return parts;
        }
        catch
        {
            local.Shutdown();
            localModels.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Starts the parts over <paramref name="settings"/> with <paramref name="engines"/>, the window's
    /// <paramref name="host"/> as Directions' listener. A part that fails to start ends every part already started, as
    /// <see cref="Shutdown"/> does, and its failure is thrown.
    /// </summary>
    public static RunningParts Start(
        IClock clock, SettingsStore settings, AudioStart startAudio, HotkeysStart startHotkeys, IEnumerable<IEngine> engines, WindowHost host)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(startAudio);
        ArgumentNullException.ThrowIfNull(startHotkeys);
        ArgumentNullException.ThrowIfNull(engines);
        ArgumentNullException.ThrowIfNull(host);
        AudioRouter? audio = null;
        DirectionsPart? directions = null;
        HotkeysPart? hotkeys = null;
        SettingsIntents? saving = null;
        HotkeyIntents? hotkeyChanges = null;
        WindowTheme? theme = null;
        SettingsImportIntents? imports = null;
        try
        {
            var registered = engines.ToArray();
            var localEngine = registered.OfType<LocalEngine>().SingleOrDefault();
            directions = DirectionsPart.Start(
                clock, settings, listener => audio = startAudio(clock, listener), registered, host,
                localEngine is null ? null : name =>
                {
                    if (name == EngineName.Local)
                    {
                        localEngine.Release();
                    }
                },
                startInPassThrough: host.Startup?.Current.StartInPassThrough == true);
            hotkeys = startHotkeys(clock, settings, directions.HandKey);
            saving = new SettingsIntents(settings, audio!, directions, registered);
            hotkeyChanges = new HotkeyIntents(hotkeys, settings);
            var keyControls = registered.OfType<IGeminiKeyControls>().SingleOrDefault();
            var keyChanges = keyControls is null ? null : new GeminiKeyIntents(keyControls, directions, saving);
            var modelChanges = localEngine is null ? null : new LocalModelIntents(localEngine, directions);
            theme = new WindowTheme(settings, host.ColourMode);
            imports = new SettingsImportIntents(settings, directions, hotkeyChanges.Say);
            host.Quit.Attach(directions, audio!.SoundsPlayed, clock);
            host.Attach(directions, saving, keyChanges, modelChanges, hotkeyChanges, theme, imports);
            return new RunningParts(hotkeys, directions, audio!, saving, hotkeyChanges, keyChanges, modelChanges, theme, imports);
        }
        catch
        {
            theme?.Dispose();
            saving?.Dispose();
            imports?.Dispose();
            hotkeys?.Shutdown();
            hotkeyChanges?.Dispose();
            directions?.Dispose();
            audio?.Shutdown();
            throw;
        }
    }

    /// <summary>
    /// Closes the audio streams before waiting for outstanding saves, a key check or a removal of the models, then ends
    /// the other parts; a running download of the models ends without waiting for its file.
    /// A second call does nothing.
    /// </summary>
    public void Shutdown()
    {
        if (shutDown)
        {
            return;
        }

        shutDown = true;
        // Unsubscribing from Settings can wait for a write already in progress.
        audio.Shutdown();
        // Windows' reports of its colour mode reach the window no more; unsubscribing can wait for a save, so after Audio.
        theme.Dispose();
        hotkeys.Shutdown();
        // Hotkeys' shutdown withdrew any assignment waiting; this waits for one being saved.
        hotkeyChanges.Dispose();
        // A stored key can still queue an engine choice and drain Directions.
        keyChanges?.WaitForCompletion();
        // The queued saves still need the Directions catalogue and must hand over their committed documents.
        saving.Dispose();
        // After the saves: a confirmed import in the queue still answers.
        imports.Dispose();
        // The host ends first, so no step Directions still holds waits on it; none starts afterwards.
        local?.Shutdown();
        directions.Dispose();
        // A removal in progress finishes deleting before the store closes.
        modelChanges?.WaitForCompletion();
        models?.Dispose();
    }
}
