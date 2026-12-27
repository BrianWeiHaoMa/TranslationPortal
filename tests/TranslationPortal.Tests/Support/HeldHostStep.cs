using System.Diagnostics;

namespace TranslationPortal.Tests.Support;

/// <summary>Holds the real host dispatcher inside Whisper, leaving the queue open to new requests and abandons.</summary>
internal sealed class HeldHostStep : IDisposable
{
    internal const string Variable = "TRANSLATIONPORTAL_STEP_EVENTS";
    internal const string ResumeOnAbandon = "TRANSLATIONPORTAL_RESUME_ON_ABANDON";
    private readonly CleanupSteps cleanup = new();
    private readonly EventWaitHandle arm;
    private readonly EventWaitHandle entered;
    private readonly EventWaitHandle release;
    private readonly Semaphore queued;
    private readonly EventWaitHandle abandoned;

    public HeldHostStep(bool releaseOnAbandon = false)
    {
        try
        {
            var name = $"TranslationPortal-{Guid.NewGuid():N}-";
            arm = cleanup.Own(new EventWaitHandle(false, EventResetMode.AutoReset, name + "arm"));
            entered = cleanup.Own(new EventWaitHandle(false, EventResetMode.AutoReset, name + "entered"));
            release = cleanup.Own(new EventWaitHandle(false, EventResetMode.AutoReset, name + "release"));
            queued = cleanup.Own(new Semaphore(0, int.MaxValue, name + "queued"));
            abandoned = cleanup.Own(new EventWaitHandle(false, EventResetMode.AutoReset, name + "abandoned"));
            cleanup.Add(Release);
            var environment = cleanup.Own(EngineHostEnvironment.WithoutCard());
            environment.Set(Variable, name);
            environment.Set(ResumeOnAbandon, releaseOnAbandon ? "1" : null);
            environment.Set("DOTNET_STARTUP_HOOKS", typeof(HeldHostStep).Assembly.Location);
        }
        catch (Exception error)
        {
            cleanup.RollBack(error);
        }
    }

    public void HoldNextRecognition() => arm.Set();

    public void WaitUntilRunning() => Assert.True(entered.WaitOne(EventWait.Limit), "Whisper reported no recognition progress.");

    public void WaitUntilQueued(int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            Assert.True(queued.WaitOne(EventWait.Limit), $"Only {i} of {count} requests queued behind the running step.");
        }
    }

    public void WaitUntilAbandoned() => Assert.True(abandoned.WaitOne(EventWait.Limit), "The host did not process the abandon.");

    public void Release() => release.Set();

    public void Dispose() => cleanup.Run();
}

// Loaded only by the startup hook in the child. Diagnostic callbacks run on the thread reporting each stage.
internal sealed class HostStepObserver(string name) : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
{
    public void OnNext(DiagnosticListener listener)
    {
        if (listener.Name == "TranslationPortal.EngineHost")
        {
            listener.Subscribe(this);
        }
    }

    public void OnNext(KeyValuePair<string, object?> stage)
    {
        switch (stage.Key)
        {
            case "Recognizing":
                {
                    using (var arm = EventWaitHandle.OpenExisting(name + "arm"))
                    {
                        if (!arm.WaitOne(0))
                        {
                            return;
                        }
                    }

                    using var entered = EventWaitHandle.OpenExisting(name + "entered");
                    using var release = EventWaitHandle.OpenExisting(name + "release");
                    entered.Set();
                    release.WaitOne();
                    break;
                }
            case "QueuedBehindRunning":
                {
                    using var queued = Semaphore.OpenExisting(name + "queued");
                    queued.Release();
                    break;
                }
            case "Abandoned":
                {
                    // Resume in the host itself so a descheduled test thread cannot use up the cancellation grace.
                    if (Environment.GetEnvironmentVariable(HeldHostStep.ResumeOnAbandon) is not null)
                    {
                        using var release = EventWaitHandle.OpenExisting(name + "release");
                        release.Set();
                    }

                    using var abandoned = EventWaitHandle.OpenExisting(name + "abandoned");
                    abandoned.Set();
                    break;
                }
        }
    }

    public void OnCompleted() { }

    public void OnError(Exception error) => throw error;
}
