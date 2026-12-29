using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Tests.Support;

// The child apphost runs this before Program so the test exercises the packaged detector without opening a window.
internal static partial class StartupHook
{
    internal static void Initialize()
    {
        if (Environment.GetEnvironmentVariable(HeldHostStep.Variable) is { } name)
        {
            System.Diagnostics.DiagnosticListener.AllListeners.Subscribe(new HostStepObserver(name));
            return;
        }

        if (HoldToThisProcess())
        {
            return;
        }

        RunInstallerRemoval();
        RunEngineHostCheck();
        RunCheck();
        Environment.Exit(0);
    }

    private static void RunCheck()
    {
        var scenario = Environment.GetEnvironmentVariable("TRANSLATIONPORTAL_SPEECH_CHECK");
        using var detector = new SpeechDetector(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        if (scenario == "locked-runtime")
        {
            using var locked = File.Open(Path.Combine(AppContext.BaseDirectory, "onnxruntime.dll"),
                FileMode.Open, FileAccess.Read, FileShare.None);
            ObserveFailure(detector);
        }

        if (scenario is "healthy" or "locked-runtime")
        {
            ObserveSpeech(detector);
        }
        else
        {
            ObserveFailure(detector);
        }
    }

    private static void ObserveFailure(SpeechDetector detector)
    {
        var block = new CapturedBlock(new float[512], new Instant(732421));
        var cause = detector.Take(block, _ => throw new InvalidOperationException("Failed capture emitted a boundary."));
        Console.WriteLine(cause);
    }

    private static void ObserveSpeech(SpeechDetector detector)
    {
        var block = new CapturedBlock(SpeechSamples.Vowels(1024), new Instant(732421));
        var cause = detector.Take(block, boundary =>
        {
            if (boundary is SpeechStarted && boundary.At == new Instant(1052421))
            {
                Console.WriteLine("Speech started at sample 512.");
                return true;
            }

            throw new InvalidOperationException("Unexpected boundary in the apphost.");
        });
        if (cause is not null)
        {
            Console.WriteLine(cause);
        }
    }
}
