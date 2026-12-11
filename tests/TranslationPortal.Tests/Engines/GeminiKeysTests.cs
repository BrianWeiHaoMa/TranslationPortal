using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

public sealed class GeminiKeysTests
{
    private const string OldKey = "example-original-A1B2";
    private const string NewKey = "example-replacement-C3D4";
    [CurrentUserDpapiFact]
    public async Task AcceptedKeyIsProtectedForThisUserAndReopensChecked()
    {
        using var folder = new ScratchFolder();
        var keys = Open(folder);

        Assert.Equal(new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved), await keys.EnterAsync(OldKey));

        AssertProtectedKey(folder.File("gemini.key"), OldKey);
        Assert.Equal(folder.File("gemini.key"), Assert.Single(Directory.EnumerateFileSystemEntries(folder.Path)));
        AssertEntry(keys, OldKey, isChecked: true);
        AssertEntry(GeminiKeys.Open(folder.Path), OldKey, isChecked: true);
    }

    [CurrentUserDpapiFact]
    public async Task ReopeningReadingAndRemovingAStoredKeyDoNotSend()
    {
        using var folder = new ScratchFolder();
        Assert.Equal(new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved), await Open(folder).EnterAsync(OldKey));

        var reopened = GeminiKeys.Open(folder.Path, (_, _) => throw new InvalidOperationException("Unexpected request."));
        AssertEntry(reopened, OldKey, isChecked: true);
        Assert.True(await reopened.RemoveAsync());
        Assert.False(reopened.Status.IsStored);
    }

    [CurrentUserDpapiTheory]
    [InlineData(HttpStatusCode.OK, GeminiKeyCheckResult.Accepted)]
    [InlineData(HttpStatusCode.ServiceUnavailable, GeminiKeyCheckResult.Unchecked)]
    public async Task AStoredKeyAuthorizesAnEngineSendAndTheReplyDoesNotCarryTheRequest(HttpStatusCode status, GeminiKeyCheckResult check)
    {
        using var folder = new ScratchFolder();
        Assert.Equal(new(check, GeminiKeyChange.Saved), await Open(folder, status).EnterAsync(OldKey));
        var inspect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        HttpContent? sentContent = null;
        var keys = GeminiKeys.Open(folder.Path, async (request, cancel) =>
        {
            await inspect.Task;
            Assert.Equal(HttpMethod.Post, request.Method);
            sentContent = Assert.IsType<StringContent>(request.Content);
            Assert.Equal("synthetic body", await sentContent.ReadAsStringAsync(cancel));
            Assert.Equal(OldKey, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/placeholder:generateContent", request.RequestUri!.AbsoluteUri);
            Assert.DoesNotContain(OldKey, request.ToString(), StringComparison.Ordinal);
            return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request };
        });

        var pending = keys.SendAsync(
            HttpMethod.Post, "models/placeholder:generateContent", () => new StringContent("synthetic body"), default);
        inspect.SetResult();
        using var response = await pending;
        Assert.NotNull(response);
        Assert.Null(response.RequestMessage);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => sentContent!.ReadAsStringAsync());
        Assert.True(await keys.RemoveAsync());
        Assert.Null(await keys.SendAsync(
            HttpMethod.Post, "models/placeholder:generateContent", () => throw new InvalidOperationException("Unexpected request."), default));
    }

    [CurrentUserDpapiFact]
    public async Task AnInconclusiveResponseReplacesTheKeyAndReopensUnchecked()
    {
        using var folder = new ScratchFolder();
        await Open(folder).EnterAsync(OldKey);
        var keys = Open(folder, HttpStatusCode.TooManyRequests, "{\"error\":{\"status\":\"RESOURCE_EXHAUSTED\"}}");

        Assert.Equal(new(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved), await keys.EnterAsync(NewKey));

        AssertEntry(keys, NewKey, isChecked: false);
        AssertEntry(GeminiKeys.Open(folder.Path), NewKey, isChecked: false);
    }

    [CurrentUserDpapiFact]
    public async Task NoProviderAnswerSavesTheKeyAsUnchecked()
    {
        using var folder = new ScratchFolder();
        var keys = GeminiKeys.Open(folder.Path, (_, _) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("Synthetic connection failure.")));

        Assert.Equal(new(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved), await keys.EnterAsync(NewKey));

        AssertEntry(keys, NewKey, isChecked: false);
        AssertEntry(GeminiKeys.Open(folder.Path), NewKey, isChecked: false);
    }

    [CurrentUserDpapiFact]
    public async Task AnExplicitlyRejectedReplacementLeavesThePreviousDifferentKeyAndMark()
    {
        using var folder = new ScratchFolder();
        await Open(folder, HttpStatusCode.ServiceUnavailable).EnterAsync(OldKey);
        var keys = Open(folder, HttpStatusCode.BadRequest, GeminiKeyCheckTests.InvalidKey);
        Assert.Equal(new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged), await keys.EnterAsync(NewKey));
        AssertEntry(keys, OldKey, isChecked: false);
        AssertEntry(GeminiKeys.Open(folder.Path), OldKey, isChecked: false);
    }

    [CurrentUserDpapiFact]
    public async Task ReenteringAnExplicitlyRejectedSavedKeyRemovesIt()
    {
        using var folder = new ScratchFolder();
        Assert.Equal(new(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved), await Open(folder, HttpStatusCode.ServiceUnavailable).EnterAsync(OldKey));
        var keys = Open(folder, HttpStatusCode.BadRequest, GeminiKeyCheckTests.InvalidKey);

        using (File.Open(folder.File("gemini.key"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.RemovalFailed), await keys.EnterAsync(OldKey));
            AssertEntry(keys, OldKey, isChecked: false);
            AssertEntry(GeminiKeys.Open(folder.Path), OldKey, isChecked: false);
        }

        Assert.Equal(new(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Removed), await keys.EnterAsync(OldKey));
        Assert.False(keys.Status.IsStored);
        Assert.False(GeminiKeys.Open(folder.Path).Status.IsStored);
    }

    [CurrentUserDpapiTheory]
    [InlineData("x", null)]
    [InlineData("abcd", null)]
    [InlineData("abcde", "bcde")]
    public async Task StatusNeverContainsTheWholeKey(string candidate, string? expectedEnding)
    {
        using var folder = new ScratchFolder();
        var keys = Open(folder);
        await keys.EnterAsync(candidate);

        Assert.Equal(expectedEnding, keys.Status.LastFour);
        Assert.Equal(expectedEnding, GeminiKeys.Open(folder.Path).Status.LastFour);
    }

    [CurrentUserDpapiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DenyingCreationLeavesThePreviousState(bool hadKey)
    {
        using var folder = new ScratchFolder();
        var keys = Open(folder);
        if (hadKey)
        {
            await keys.EnterAsync(OldKey);
        }

        using (folder.DenyCreatingFiles())
        {
            Assert.Equal(new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.SaveFailed), await keys.EnterAsync(NewKey));
        }

        var reopened = GeminiKeys.Open(folder.Path);
        if (hadKey)
        {
            AssertEntry(keys, OldKey, isChecked: true);
            AssertEntry(reopened, OldKey, isChecked: true);
        }
        else
        {
            Assert.False(keys.Status.IsStored);
            Assert.False(reopened.Status.IsStored);
            Assert.False(File.Exists(folder.File("gemini.key")));
        }
    }

    [CurrentUserDpapiFact]
    public async Task AFileHandleBlockingReplacementAndRemovalLeavesTheKeyUsable()
    {
        using var folder = new ScratchFolder();
        var keys = Open(folder);
        await keys.EnterAsync(OldKey);

        using (File.Open(folder.File("gemini.key"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.SaveFailed), await keys.EnterAsync(NewKey));
            AssertEntry(keys, OldKey, isChecked: true);
            AssertEntry(GeminiKeys.Open(folder.Path), OldKey, isChecked: true);

            Assert.False(await keys.RemoveAsync());
            AssertEntry(keys, OldKey, isChecked: true);
            AssertEntry(GeminiKeys.Open(folder.Path), OldKey, isChecked: true);
        }

        Assert.True(await keys.RemoveAsync());
        Assert.False(keys.Status.IsStored);
        Assert.False(GeminiKeys.Open(folder.Path).Status.IsStored);
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder.Path));
    }

    [CurrentUserDpapiTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReopeningDiscardsAnOrphanReplacementEvenWhenItIsAValidProtectedKey(bool hadKey)
    {
        using var folder = new ScratchFolder();
        var keys = Open(folder);
        if (hadKey)
        {
            await keys.EnterAsync(OldKey);
        }

        using var interrupted = new ScratchFolder();
        await Open(interrupted).EnterAsync(NewKey);
        var abandoned = folder.File("gemini.key.new");
        File.Copy(interrupted.File("gemini.key"), abandoned);
        AssertProtectedKey(abandoned, NewKey);

        using (File.Open(abandoned, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(await keys.RemoveAsync());
            Assert.Equal(hadKey, keys.Status.IsStored);
        }

        var reopened = GeminiKeys.Open(folder.Path);
        if (hadKey)
        {
            AssertEntry(reopened, OldKey, isChecked: true);
        }
        else
        {
            Assert.False(reopened.Status.IsStored);
        }

        Assert.False(File.Exists(folder.File("gemini.key.new")));
    }

    [CurrentUserDpapiFact]
    public async Task ARemovalWhileACheckIsOutstandingAlsoRemovesTheNewlyCheckedKey()
    {
        using var folder = new ScratchFolder();
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var keys = GeminiKeys.Open(folder.Path, (_, _) => reply.Task);

        var enter = keys.EnterAsync(NewKey);
        Assert.False(keys.Status.IsStored);
        var remove = keys.RemoveAsync();
        reply.SetResult(new HttpResponseMessage(HttpStatusCode.OK));

        Assert.Equal(new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved), await enter);
        Assert.True(await remove);
        Assert.False(keys.Status.IsStored);
        Assert.False(GeminiKeys.Open(folder.Path).Status.IsStored);
    }

    [CurrentUserDpapiFact]
    public async Task KeyChangesNeverTouchTheSettingsDocument()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.ChooseEngine(EngineName.Gemini).IsSaved);
        var original = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        var keys = Open(folder);

        await keys.EnterAsync(OldKey);
        Assert.Equal(original, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        await keys.RemoveAsync();
        Assert.Equal(original, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    // Checking a stored unchecked key again sends only the model-list request with the key, marks it checked on
    // acceptance, and keeps it stored and unchecked on any other answer, a rejection included: only the user removes it (G3).
    [CurrentUserDpapiTheory]
    [InlineData(HttpStatusCode.OK, "", GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Unchanged, false)]
    [InlineData(HttpStatusCode.BadRequest, GeminiKeyCheckTests.InvalidKey, GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged, false)]
    public async Task CheckingAStoredUncheckedKeyAgainMarksItCheckedOnlyOnAcceptanceAndNeverRemovesIt(
        HttpStatusCode status, string body, GeminiKeyCheckResult check, GeminiKeyChange change, bool isChecked)
    {
        using var folder = new ScratchFolder();
        await Open(folder, HttpStatusCode.ServiceUnavailable).EnterAsync(OldKey);
        var reply = GeminiKeyCheckTests.Reply(status, body);
        var requests = 0;
        var keys = GeminiKeys.Open(folder.Path, (request, cancel) =>
        {
            requests++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models", request.RequestUri!.AbsoluteUri);
            Assert.Equal(OldKey, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            return reply(request, cancel);
        });

        Assert.Equal(new GeminiKeyEntryResult(check, change), await keys.RecheckAsync());
        Assert.Equal(1, requests);
        AssertEntry(keys, OldKey, isChecked);
        AssertEntry(GeminiKeys.Open(folder.Path), OldKey, isChecked);
    }

    [CurrentUserDpapiFact]
    public async Task CheckingAgainWithNoUncheckedKeyStoredSendsNothing()
    {
        using var folder = new ScratchFolder();
        var keys = GeminiKeys.Open(folder.Path, (_, _) => throw new InvalidOperationException("Unexpected request."));
        Assert.Null(await keys.RecheckAsync());
        Assert.Equal(new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved), await Open(folder).EnterAsync(OldKey));
        keys = GeminiKeys.Open(folder.Path, (_, _) => throw new InvalidOperationException("Unexpected request."));
        Assert.Null(await keys.RecheckAsync());
        AssertEntry(keys, OldKey, isChecked: true);
    }

    [CurrentUserDpapiTheory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void A_key_file_an_earlier_build_wrote_opens_as_stored_with_its_mark_and_last_four(byte mark, bool isChecked)
    {
        using var folder = new ScratchFolder();
        // The earlier build's frame, written here byte by byte: format 1, the checked mark, the key's UTF-8, protected for this user.
        File.WriteAllBytes(folder.File("gemini.key"),
            ProtectedData.Protect([1, mark, .. Encoding.UTF8.GetBytes(OldKey)], null, DataProtectionScope.CurrentUser));

        var keys = GeminiKeys.Open(folder.Path, (_, _) => throw new InvalidOperationException("Unexpected request."));

        AssertEntry(keys, OldKey, isChecked);
    }

    private static CloudKeys Open(ScratchFolder folder, HttpStatusCode status = HttpStatusCode.OK, string body = "") =>
        GeminiKeys.Open(folder.Path, GeminiKeyCheckTests.Reply(status, body));

    private static void AssertEntry(CloudKeys keys, string key, bool isChecked)
    {
        Assert.True(keys.Status.IsStored);
        Assert.Equal(isChecked, keys.Status.IsChecked);
        Assert.Equal(key[^4..], keys.Status.LastFour);
        Assert.DoesNotContain(key, JsonSerializer.Serialize(keys.Status), StringComparison.Ordinal);
    }

    private static void AssertProtectedKey(string path, string key)
    {
        var bytes = File.ReadAllBytes(path);
        var plaintextKey = Encoding.UTF8.GetBytes(key);
        Assert.True(bytes.AsSpan().IndexOf(plaintextKey) < 0, "The file contains the unprotected key.");
        var decrypted = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
        Assert.True(decrypted.AsSpan().EndsWith(plaintextKey), "The protected file does not contain the entered key.");
    }
}
