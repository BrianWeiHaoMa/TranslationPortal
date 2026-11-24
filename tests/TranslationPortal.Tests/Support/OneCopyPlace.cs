namespace TranslationPortal.Tests.Support;

/// <summary>
/// The checks that take the product's one-copy place, in the check's process or by starting the built executable: the
/// place is one per sign-in, so they run one at a time.
/// </summary>
[CollectionDefinition(Name)]
public sealed class OneCopyPlace
{
    public const string Name = "The one-copy place";
}
