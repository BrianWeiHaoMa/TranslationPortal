using System.Collections.Concurrent;
using TranslationPortal.Engines;
using Whisper.net;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Runs the host's requests one at a time, in the order they arrived, on one thread. An abandon removes a waiting request,
/// or stops the running one, which is then answered <see cref="EngineHostWire.Causes.Abandoned"/> once the model has
/// stopped computing it.
/// </summary>
internal sealed class HostSteps
{
    private readonly Action<EngineHostAnswer> answer;
    private readonly BlockingCollection<EngineHostRequest> waiting = [];
    private readonly HashSet<long> queued = [];
    private readonly HashSet<long> abandoned = [];
    private readonly object gate = new();
    private (long Id, CancellationTokenSource Abandon)? running;
    private WhisperFactory? recognition;
    private HostTranslation? translation;
    private HostVoice? voice;
    private EnglishFrontEnd? english;

    internal HostSteps(Action<EngineHostAnswer> answer)
    {
        this.answer = answer;
        new Thread(Run) { IsBackground = true, Name = "Engine host steps" }.Start();
    }

    internal void Take(EngineHostRequest request)
    {
        lock (gate)
        {
            if (request.Op != EngineHostWire.Abandon)
            {
                queued.Add(request.Id);
                waiting.Add(request);
            }
            else if (running is { } step && step.Id == request.Id)
            {
                step.Abandon.Cancel();
            }
            else if (queued.Contains(request.Id))
            {
                abandoned.Add(request.Id);
            }
        }
    }

    private void Run()
    {
        foreach (var request in waiting.GetConsumingEnumerable())
        {
            using var abandon = new CancellationTokenSource();
            lock (gate)
            {
                queued.Remove(request.Id);
                if (abandoned.Remove(request.Id))
                {
                    answer(new(request.Id, Cause: EngineHostWire.Causes.Abandoned));
                    continue;
                }

                running = (request.Id, abandon);
            }

            var answered = request.Op switch
            {
                EngineHostWire.Load => Load(request),
                EngineHostWire.Recognize => Recognize(request, abandon.Token),
                EngineHostWire.Translate => Translate(request, abandon.Token),
                EngineHostWire.Synthesize => Synthesize(request, abandon.Token),
                _ => new EngineHostAnswer(request.Id, Cause: EngineHostWire.Causes.StepFailed),
            };
            bool wasAbandoned;
            lock (gate)
            {
                running = null;
                wasAbandoned = abandon.IsCancellationRequested;
            }

            // An abandon that arrived while the step was ending still wins: its result, or a model it loaded, is not kept.
            if (wasAbandoned && answered.Cause != EngineHostWire.Causes.Abandoned)
            {
                if (request.Op == EngineHostWire.Load)
                {
                    Unload();
                }

                answered = new(request.Id, Cause: EngineHostWire.Causes.Abandoned);
            }

            answer(answered);
        }
    }

    /// <summary>
    /// Loads the recognition model and, when the request names them, the translation model and the voice model with its
    /// voices and front end; any failing loads none.
    /// </summary>
    private EngineHostAnswer Load(EngineHostRequest request)
    {
        try
        {
            Unload();
            var loaded = WhisperFactory.FromPath(request.RecognitionModel ?? throw new ArgumentException("No recognition model."));
            try
            {
                // Whisper.net 1.9.1 reports a model it could not load only when the first builder is made.
                _ = loaded.CreateBuilder();
            }
            catch
            {
                loaded.Dispose();
                throw;
            }

            recognition = loaded;
            translation = request.TranslationModel is { } model ? HostTranslation.Load(model) : null;
            voice = request.VoiceModel is { } voiceModel ? HostVoice.Load(voiceModel, request.Voices ?? new Dictionary<string, string>()) : null;
            english = voice is null ? null : EnglishFrontEnd.Load();
            return new(request.Id);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Unload();
            return new(request.Id, Cause: EngineHostWire.Causes.LoadFailed);
        }
    }

    private void Unload()
    {
        recognition?.Dispose();
        recognition = null;
        translation?.Dispose();
        translation = null;
        voice?.Dispose();
        voice = null;
        english = null;
    }

    /// <summary>
    /// The text spoken in the voice as one whole clip; a language whose front end is not here, or a voice not loaded or not
    /// of that language, fails the step.
    /// </summary>
    private EngineHostAnswer Synthesize(EngineHostRequest request, CancellationToken abandon)
    {
        if (voice is null || request.Text is null || request.Voice is null)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }

        try
        {
            // Each language's front end turns text into the phonemes the one voice model speaks.
            var phonemes = request.Language switch
            {
                "en" => english?.Phonemes(request.Text, request.Voice),
                _ => null,
            };
            var clip = phonemes is null ? null : voice.Speak(phonemes, request.Voice, abandon);
            return abandon.IsCancellationRequested ? new(request.Id, Cause: EngineHostWire.Causes.Abandoned)
                : clip is null ? new(request.Id, Cause: EngineHostWire.Causes.StepFailed)
                : new(request.Id, Samples: EngineHostWire.Samples(clip), SampleRate: HostVoice.SampleRate);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(request.Id, Cause: abandon.IsCancellationRequested ? EngineHostWire.Causes.Abandoned : EngineHostWire.Causes.StepFailed);
        }
    }

    private EngineHostAnswer Translate(EngineHostRequest request, CancellationToken abandon)
    {
        if (translation is null)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }

        try
        {
            return translation.Translate(request, abandon);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(request.Id, Cause: abandon.IsCancellationRequested ? EngineHostWire.Causes.Abandoned : EngineHostWire.Causes.StepFailed);
        }
    }

    private EngineHostAnswer Recognize(EngineHostRequest request, CancellationToken abandon)
    {
        // Recognition is told its language and never guesses one (Composition Engines): only the three stored names.
        if (recognition is null || request.Language is not ("en" or "ja" or "zh") || request.Samples is null)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }

        try
        {
            var samples = EngineHostWire.Samples(request.Samples);
            if (RecognizedText.IsSilent(samples))
            {
                return new(request.Id, Cause: EngineHostWire.Causes.NoSpeech);
            }

            var text = RecognizeAsync(recognition, request.Language, samples, abandon).GetAwaiter().GetResult();
            return text is null
                ? new(request.Id, Cause: EngineHostWire.Causes.NoSpeech)
                : new(request.Id, Text: text);
        }
        catch (OperationCanceledException) when (abandon.IsCancellationRequested)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.Abandoned);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(request.Id, Cause: EngineHostWire.Causes.StepFailed);
        }
    }

    private static async Task<string?> RecognizeAsync(WhisperFactory factory, string language, float[] samples, CancellationToken abandon)
    {
        var processor = factory.CreateBuilder()
            .WithLanguage(language)
            .WithThreads(Math.Max(1, Environment.ProcessorCount / 2))
            .Build();
        try
        {
            List<string> segments = [];
            await foreach (var segment in processor.ProcessAsync(samples, abandon))
            {
                segments.Add(segment.Text);
            }

            return RecognizedText.From(segments);
        }
        finally
        {
            // Whisper.net's enumeration ends at an abandon before the model stops; this waits until it has stopped.
            await processor.DisposeAsync();
        }
    }
}
