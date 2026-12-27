using System.Collections.Immutable;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// The profiles, which are selected, and the languages a profile may hold: every language some engine offers (G4), with
/// what the selected engine offers (<paramref name="Languages"/>, null with no engine) and what each engine offers.
/// </summary>
internal sealed record ProfilesView(
    ImmutableList<Profile> Items, string? SelectedId, string? IncomingId, IReadOnlySet<Language>? Languages, ImmutableArray<EngineLanguages> Engines)
{
    /// <summary>Every language some engine offers, in the languages' order.</summary>
    public IEnumerable<Language> Offered => Enum.GetValues<Language>().Where(language => Engines.Any(engine => engine.Languages.Contains(language)));

    public bool Equals(ProfilesView? other) => other is not null
        && Items == other.Items && SelectedId == other.SelectedId && IncomingId == other.IncomingId
        && (Languages is null ? other.Languages is null : other.Languages is not null && Languages.SetEquals(other.Languages))
        && Engines.SequenceEqual(other.Engines);

    public override int GetHashCode() => HashCode.Combine(Items, SelectedId, IncomingId, Engines.Length);
}

/// <summary>The languages one engine offers, in the languages' order, and whether it is ready (G21).</summary>
internal sealed record EngineLanguages(EngineName Engine, ImmutableArray<Language> Languages, bool IsReady, bool KeyUnreadable = false)
{
    public bool Equals(EngineLanguages? other) =>
        other is not null && Engine == other.Engine && IsReady == other.IsReady && KeyUnreadable == other.KeyUnreadable
        && Languages.SequenceEqual(other.Languages);

    public override int GetHashCode() => HashCode.Combine(Engine, Languages.Length);
}

public sealed partial class DirectionsPart
{
    /// <summary>
    /// Every language some engine offers, read on Directions' thread at the front of a profile save, before the worker
    /// enters Settings: a profile may hold any of them whichever engine is selected (G4).
    /// </summary>
    internal IReadOnlySet<Language> ReadProfileLanguages()
    {
        IReadOnlySet<Language> languages = new HashSet<Language>();
        thread.Post(() => languages = EnginesLanguages().SelectMany(engine => engine.Languages).ToHashSet());
        // The barrier also completes on a Directions fault, which would otherwise drop the catalogue query.
        thread.Drained().GetAwaiter().GetResult();
        return languages;
    }

    private ImmutableArray<EngineLanguages> EnginesLanguages() =>
        [.. Enum.GetValues<EngineName>().Where(engines.ContainsKey).Select(name => new EngineLanguages(
            name, [.. Enum.GetValues<Language>().Where(engines[name].Languages.Contains)], engines[name].IsReady,
            engines[name] is ICloudKeyControls { KeyStatus.IsUnreadable: true }))];
}
