using System.Reflection;
using TranslationPortal.Audio;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>Only Audio reaches its Windows edge, and the virtual microphone keeps exactly its two inputs (R2).</summary>
public sealed class AudioOwnershipTests
{
    [Fact]
    public void No_product_source_outside_audio_names_the_windows_edge()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var audioFolder = Path.Combine(product, "Audio") + Path.DirectorySeparatorChar;

        var offenders = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.StartsWith(audioFolder, StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path).Contains("Audio.Edge", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(RepositoryRoot.Path, path))
            .ToList();

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(audioFolder, "Edge"), "*.cs"));
        Assert.Empty(offenders);
    }

    [Fact]
    public void Only_the_windows_edge_names_NAudio()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var edgeFolder = Path.Combine(product, "Audio", "Edge") + Path.DirectorySeparatorChar;

        var offenders = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.StartsWith(edgeFolder, StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path).Contains("NAudio", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(RepositoryRoot.Path, path))
            .ToList();

        Assert.Contains(Directory.EnumerateFiles(edgeFolder, "*.cs"), path => File.ReadAllText(path).Contains("using NAudio", StringComparison.Ordinal));
        Assert.Empty(offenders);
    }

    /// <summary>
    /// Who records from the virtual microphone is asked of Windows' audio sessions on its recording endpoint alone: never
    /// of a call app's files, registry, or pipes (N1), and no session's volume or mute is touched (R2).
    /// </summary>
    [Fact]
    public void Who_records_from_the_virtual_microphone_is_read_from_windows_audio_sessions_alone()
    {
        var reader = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Audio", "Edge", "WindowsCaptureSessions.cs"));

        Assert.Contains("device.AudioSessionManager", reader, StringComparison.Ordinal);
        foreach (var word in new[] { "Registry", "File.", "FileStream", "Pipe", "Process.", "SimpleAudioVolume", "Volume", "Mute", "SetDuckingPreference" })
        {
            Assert.DoesNotContain(word, reader, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Every public operation of Audio, listed so that any new one fails here until it is placed: the virtual
    /// microphone's two inputs are the microphone's gain (set and confirmed) and <c>Play</c>; the headphone operations
    /// never reach it, as <c>HeadphonesTests</c> observe at the edge.
    /// </summary>
    [Fact]
    public void The_virtual_microphones_only_inputs_are_the_microphone_gain_and_the_clip()
    {
        var operations = typeof(AudioRouter)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(method => method.Name)
            .Order()
            .ToList();

        string[] virtualMicrophone = ["ConfirmMicrophoneGainThrough", "Play", "SetMicrophoneGain", "Stop"];
        string[] headphones = ["ChooseHeadphones", "PlayOnHeadphones", "PlaySound", "SetMonitorVolume", "SoundsPlayed", "StopOnHeadphones"];
        string[] neither = ["ChooseCallApp", "ChooseMicrophone", "OpenCallAppCapture", "OpenMicrophoneCapture", "Shutdown"];
        Assert.Equal(virtualMicrophone.Concat(headphones).Concat(neither).Order(), operations);
    }
}
