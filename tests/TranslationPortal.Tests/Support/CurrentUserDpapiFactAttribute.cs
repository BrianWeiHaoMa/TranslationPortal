using System.Security.Cryptography;

namespace TranslationPortal.Tests.Support;

public sealed class CurrentUserDpapiFactAttribute : FactAttribute
{
    public CurrentUserDpapiFactAttribute() => Skip = CurrentUserDpapi.SkipReason;
}

public sealed class CurrentUserDpapiTheoryAttribute : TheoryAttribute
{
    public CurrentUserDpapiTheoryAttribute() => Skip = CurrentUserDpapi.SkipReason;
}

internal static class CurrentUserDpapi
{
    internal static string? SkipReason { get; } = CheckAccess();

    private static string? CheckAccess()
    {
        try
        {
            ProtectedData.Protect([0], null, DataProtectionScope.CurrentUser);
            return null;
        }
        catch (CryptographicException error) when (!Environment.UserInteractive && error.HResult == unchecked((int)0x80070005))
        {
            return "This headless Windows logon was denied current-user DPAPI access. Run under a signed-in Windows account.";
        }
    }
}
