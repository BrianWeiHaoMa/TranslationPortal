namespace TranslationPortal.Tests.Support;

// The host inherits the test process's environment. No other collection may launch children during a change.
[CollectionDefinition(RealLocalEngine.Collection, DisableParallelization = true)]
public sealed class EngineHostCollection;

internal sealed class EngineHostEnvironment : IDisposable
{
    private readonly CleanupSteps cleanup = new();

    public static EngineHostEnvironment WithoutCard()
    {
        var environment = new EngineHostEnvironment();
        environment.Set("CUDA_VISIBLE_DEVICES", "-1");
        return environment;
    }

    public void Set(string name, string? value)
    {
        var original = Environment.GetEnvironmentVariable(name);
        cleanup.Add(() => Environment.SetEnvironmentVariable(name, original));
        Environment.SetEnvironmentVariable(name, value);
    }

    public void Dispose() => cleanup.Run();
}
