using System.Net;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The one owner of every provider's key, opened over one data folder as Gemini and as a second provider that exists
/// only here (G3, State Cloud key): each key reaches only its own provider, and one provider's changes leave the other's
/// key as it was. Every request is answered here; nothing reaches a provider (R8).
/// </summary>
public sealed class CloudKeysTests
{
    private const string GeminiKey = "synthetic-gemini-key-G1G2";
    private const string OtherKey = "synthetic-other-key-K3K4";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_unreadable_key_blocks_sending_and_ordinary_entry_until_a_local_retry_restores_its_mark(bool isChecked)
    {
        using var folder = new ScratchFolder();
        var path = folder.File("gemini.key");
        byte[] saved = [0xA5, (byte)(isChecked ? 1 : 0)];
        File.WriteAllBytes(path, saved);
        var sent = new Requests();
        var protection = new KeyProtection();
        var keys = CloudKeys.Open(folder.Path, GeminiProvider.Keys, sent.Accept, protection);
        var engine = new GeminiEngine(keys);
        var changes = 0;
        engine.ReadinessChanged += () => changes++;
        Assert.False(engine.IsReady);
        Assert.True(keys.Status.IsUnreadable);
        Assert.Null(keys.Status.LastFour);
        Assert.NotNull(await engine.Prepare(default));
        Assert.Null(await keys.SendAsync(HttpMethod.Post, "interactions", () => new StringContent(""), default));
        Assert.Null(await keys.RecheckAsync());
        Assert.Equal(CloudKeyChange.Unchanged, (await keys.EnterAsync(GeminiKey)).Change);
        Assert.False(await keys.RetryReadAsync());
        Assert.False(await keys.RetryReadAsync());
        Assert.Equal(3, protection.Reads);
        Assert.Equal(0, changes);
        Assert.Equal(saved, File.ReadAllBytes(path));
        protection.Fails = false;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.False(await keys.RetryReadAsync());
            Assert.True(keys.Status.IsUnreadable);
            Assert.Equal(3, protection.Reads);
        }

        Assert.True(await keys.RetryReadAsync());
        Assert.True(engine.IsReady);
        Assert.Equal(new CloudKeyStatus(true, isChecked, "1234"), keys.Status);
        Assert.Equal(1, changes);
        Assert.False(await keys.RetryReadAsync());
        Assert.Equal(4, protection.Reads);
        Assert.Empty(sent.Seen);
        Assert.Equal(saved, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Read_denial_and_malformed_payload_are_not_missing()
    {
        using var folder = new ScratchFolder();
        var path = folder.File("gemini.key");
        Directory.CreateDirectory(path);
        Assert.Throws<UnauthorizedAccessException>(() => File.ReadAllBytes(path));
        var protection = new KeyProtection { Fails = false };
        var keys = CloudKeys.Open(folder.Path, GeminiProvider.Keys, Unsent, protection);
        Assert.True(keys.Status.IsUnreadable);
        Assert.False(await keys.RetryReadAsync());
        Directory.Delete(path);
        File.WriteAllBytes(path, [0xA5, 2]);
        Assert.False(await keys.RetryReadAsync());
        Assert.True(keys.Status.IsUnreadable);
        var reopened = CloudKeys.Open(folder.Path, GeminiProvider.Keys, Unsent, protection);
        Assert.True(reopened.Status.IsUnreadable);
        Assert.False(reopened.Status.IsStored);
        Assert.True(await keys.RemoveAsync());
        Assert.False(File.Exists(path));
        Assert.Equal(default, keys.Status);
    }

    [Fact]
    public async Task Only_a_successful_explicit_change_replaces_or_deletes_an_unreadable_key()
    {
        using var folder = new ScratchFolder();
        var path = folder.File("gemini.key");
        byte[] original = [0xA5, 0];
        File.WriteAllBytes(path, original);
        var sent = new Requests();
        var protection = new KeyProtection();
        var reject = true;
        var keys = CloudKeys.Open(folder.Path, GeminiProvider.Keys,
            (request, token) => reject ? sent.Reject(request, token) : sent.Accept(request, token), protection);
        Task<CloudKeyEntryResult> Replace() => keys.EnterAsync(GeminiKey, replaceUnreadable: true);

        Assert.Equal(new(CloudKeyCheckResult.Rejected, CloudKeyChange.Unchanged), await Replace());
        Assert.Equal(original, File.ReadAllBytes(path));
        reject = false;
        Assert.Equal(CloudKeyChange.SaveFailed, (await Replace()).Change);
        Assert.Equal(original, File.ReadAllBytes(path));
        protection.Fails = false;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(CloudKeyChange.SaveFailed, (await Replace()).Change);
            Assert.False(await keys.RemoveAsync());
            Assert.True(keys.Status.IsUnreadable);
            Assert.Equal(original, File.ReadAllBytes(path));
            Assert.False(File.Exists(folder.File("gemini.key.new")));
        }

        Assert.Equal(new(CloudKeyCheckResult.Accepted, CloudKeyChange.Saved), await Replace());
        Assert.Equal(4, sent.Seen.Count);
        Assert.Equal(new CloudKeyStatus(true, true, GeminiKey[^4..]), keys.Status);
        Assert.Equal(new byte[] { 0xA5, 1 }, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Retry_waits_for_a_replacement_and_never_overwrites_its_result()
    {
        using var folder = new ScratchFolder();
        File.WriteAllBytes(folder.File("gemini.key"), [0xA5, 0]);
        var protection = new KeyProtection();
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var keys = CloudKeys.Open(folder.Path, GeminiProvider.Keys, (_, _) => held.Task, protection);
        protection.Fails = false;
        var replacement = keys.EnterAsync(GeminiKey, replaceUnreadable: true);
        var retry = keys.RetryReadAsync();
        var waited = !retry.IsCompleted;
        held.SetResult(new HttpResponseMessage(HttpStatusCode.OK));
        Assert.Equal(CloudKeyChange.Saved, (await replacement.WaitAsync(EventWait.Limit)).Change);
        Assert.False(await retry.WaitAsync(EventWait.Limit));
        Assert.True(waited);
        Assert.Equal(1, protection.Reads);
        Assert.Equal(new CloudKeyStatus(true, true, GeminiKey[^4..]), keys.Status);
    }

    // A provider no product registers: its own file name, destination and key header.
    private static readonly CloudProvider Other = new(
        "Example", "example.key", new Uri("https://api.example.invalid/v2/"), "x-example-key", "keys/self",
        (root, status) => status == HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Each_key_check_goes_to_its_own_provider_with_its_own_header_and_a_rejection_stores_nothing_for_either()
    {
        using var folder = new ScratchFolder();
        var sent = new Requests();
        var gemini = CloudKeys.Open(folder.Path, GeminiProvider.Keys, sent.Reject);
        var other = CloudKeys.Open(folder.Path, Other, sent.Reject);

        Assert.Equal(new(CloudKeyCheckResult.Rejected, CloudKeyChange.Unchanged), await gemini.EnterAsync(GeminiKey));
        Assert.Equal(new(CloudKeyCheckResult.Rejected, CloudKeyChange.Unchanged), await other.EnterAsync(OtherKey));

        Assert.Equal(
            [
                ("https://generativelanguage.googleapis.com/v1beta/models", "x-goog-api-key", GeminiKey),
                ("https://api.example.invalid/v2/keys/self", "x-example-key", OtherKey),
            ],
            sent.Seen);
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder.Path));
        Assert.False(gemini.Status.IsStored);
        Assert.False(other.Status.IsStored);
    }

    [Fact]
    public async Task A_request_for_another_host_or_with_a_host_header_is_refused_before_it_is_sent_for_either_provider()
    {
        Assert.Throws<ArgumentException>(() =>
            CloudTransport.CreateRequest(Other, HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models", OtherKey));
        Assert.Throws<ArgumentException>(() =>
            CloudTransport.CreateRequest(GeminiProvider.Keys, HttpMethod.Get, "https://api.example.invalid/v2/keys/self", GeminiKey));

        // A request built for one provider is refused by the other's send, and so is one whose Host header was changed.
        using var forOther = CloudTransport.CreateRequest(Other, HttpMethod.Get, "keys/self", OtherKey);
        await Assert.ThrowsAsync<ArgumentException>(() => CloudTransport.SendAsync(GeminiProvider.Keys, forOther, default, Unsent));
        using var hosted = CloudTransport.CreateRequest(Other, HttpMethod.Get, "keys/self", OtherKey);
        hosted.Headers.Host = "generativelanguage.googleapis.com";
        await Assert.ThrowsAsync<ArgumentException>(() => CloudTransport.SendAsync(Other, hosted, default, Unsent));

        Assert.Equal((false, true, false, false), CloudTransport.ConnectionOptions);
    }

    [Fact]
    public void Geminis_engine_refuses_a_key_owner_opened_for_another_provider()
    {
        using var folder = new ScratchFolder();

        // Gemini's speech goes wherever its owner sends: another provider's owner would carry an utterance there.
        Assert.Throws<ArgumentException>(() => new GeminiEngine(CloudKeys.Open(folder.Path, Other, Unsent)));
        Assert.Equal(EngineName.Gemini, new GeminiEngine(CloudKeys.Open(folder.Path, GeminiProvider.Keys, Unsent)).Name);
    }

    [Fact]
    public void Opening_one_provider_deletes_only_its_own_replacement_file_left_by_a_kill()
    {
        using var folder = new ScratchFolder();
        File.WriteAllBytes(folder.File("gemini.key.new"), [1, 2, 3]);
        File.WriteAllBytes(folder.File("example.key.new"), [4, 5, 6]);

        var other = CloudKeys.Open(folder.Path, Other, Unsent);

        Assert.False(other.Status.IsStored);
        Assert.False(File.Exists(folder.File("example.key.new")));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(folder.File("gemini.key.new")));

        CloudKeys.Open(folder.Path, GeminiProvider.Keys, Unsent);
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder.Path));
    }

    [Fact]
    public async Task One_providers_check_in_progress_holds_neither_the_others_removal_nor_its_entry()
    {
        using var folder = new ScratchFolder();
        var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gemini = CloudKeys.Open(folder.Path, GeminiProvider.Keys, (_, _) => held.Task);
        var other = CloudKeys.Open(folder.Path, Other, new Requests().Reject);

        var geminiEntry = gemini.EnterAsync(GeminiKey);
        try
        {
            Assert.False(geminiEntry.IsCompleted);

            Assert.True(await other.RemoveAsync().WaitAsync(EventWait.Limit));
            Assert.Equal(
                new(CloudKeyCheckResult.Rejected, CloudKeyChange.Unchanged), await other.EnterAsync(OtherKey).WaitAsync(EventWait.Limit));
            Assert.False(geminiEntry.IsCompleted);
        }
        finally
        {
            // Released even when the check fails, so a held change never outlives it.
            held.TrySetResult(Rejection(HttpStatusCode.BadRequest, """{"error":{"message":"API key not valid. Please pass a valid API key."}}"""));
        }

        Assert.Equal(new(CloudKeyCheckResult.Rejected, CloudKeyChange.Unchanged), await geminiEntry.WaitAsync(EventWait.Limit));
    }

    [CurrentUserDpapiFact]
    public async Task Entering_replacing_checking_again_and_removing_one_providers_key_leave_the_others_file_and_status()
    {
        using var folder = new ScratchFolder();
        var sent = new Requests();
        var gemini = CloudKeys.Open(folder.Path, GeminiProvider.Keys, sent.Accept);
        var other = CloudKeys.Open(folder.Path, Other, sent.CannotTell);
        Assert.Equal(new(CloudKeyCheckResult.Accepted, CloudKeyChange.Saved), await gemini.EnterAsync(GeminiKey));
        var geminiFile = File.ReadAllBytes(folder.File("gemini.key"));
        var geminiStatus = gemini.Status;

        Assert.Equal(new(CloudKeyCheckResult.Unchecked, CloudKeyChange.Saved), await other.EnterAsync(OtherKey));
        Assert.Equal(new(CloudKeyCheckResult.Unchecked, CloudKeyChange.Saved), await other.EnterAsync(OtherKey + "X"));
        Assert.Equal(new(CloudKeyCheckResult.Unchecked, CloudKeyChange.Unchanged), await other.RecheckAsync());
        var otherFile = File.ReadAllBytes(folder.File("example.key"));
        var otherStatus = other.Status;
        Assert.Equal(geminiFile, File.ReadAllBytes(folder.File("gemini.key")));
        Assert.Equal(geminiStatus, gemini.Status);
        Assert.Equal(geminiStatus, CloudKeys.Open(folder.Path, GeminiProvider.Keys, Unsent).Status);

        Assert.True(await gemini.RemoveAsync());
        Assert.Equal(otherFile, File.ReadAllBytes(folder.File("example.key")));
        Assert.Equal(otherStatus, other.Status);
        Assert.Equal(new CloudKeyStatus(true, false, (OtherKey + "X")[^4..]), otherStatus);

        Assert.True(await other.RemoveAsync());
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder.Path));
    }

    [CurrentUserDpapiFact]
    public async Task A_stored_keys_requests_go_only_to_its_own_providers_destination_in_its_own_header()
    {
        using var folder = new ScratchFolder();
        var sent = new Requests();
        var gemini = CloudKeys.Open(folder.Path, GeminiProvider.Keys, sent.Accept);
        var other = CloudKeys.Open(folder.Path, Other, sent.Accept);
        await gemini.EnterAsync(GeminiKey);
        await other.EnterAsync(OtherKey);
        sent.Seen.Clear();

        using var _ = await other.SendAsync(HttpMethod.Post, "speak", () => new StringContent("{}"), default);
        using var __ = await gemini.SendAsync(HttpMethod.Post, "interactions", () => new StringContent("{}"), default);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            other.SendAsync(HttpMethod.Post, "https://generativelanguage.googleapis.com/v1beta/interactions", () => new StringContent("{}"), default));

        Assert.Equal(
            [
                ("https://api.example.invalid/v2/speak", "x-example-key", OtherKey),
                ("https://generativelanguage.googleapis.com/v1beta/interactions", "x-goog-api-key", GeminiKey),
            ],
            sent.Seen);
    }

    private static Task<HttpResponseMessage> Unsent(HttpRequestMessage request, CancellationToken cancel) =>
        throw new InvalidOperationException("Unexpected request.");

    private static HttpResponseMessage Rejection(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body) };

    /// <summary>Records where each request went and every key header it carried, then answers it.</summary>
    private sealed class Requests
    {
        public List<(string Url, string Header, string Key)> Seen { get; } = [];

        public Task<HttpResponseMessage> Reject(HttpRequestMessage request, CancellationToken cancel)
        {
            Record(request);
            return Task.FromResult(request.RequestUri!.Host == "api.example.invalid"
                ? Rejection(HttpStatusCode.Unauthorized, "{}")
                : Rejection(HttpStatusCode.BadRequest, """{"error":{"message":"API key not valid. Please pass a valid API key."}}"""));
        }

        public Task<HttpResponseMessage> Accept(HttpRequestMessage request, CancellationToken cancel)
        {
            Record(request);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }

        public Task<HttpResponseMessage> CannotTell(HttpRequestMessage request, CancellationToken cancel)
        {
            Record(request);
            return Task.FromResult(Rejection(HttpStatusCode.ServiceUnavailable, "{}"));
        }

        private void Record(HttpRequestMessage request)
        {
            string[] headers = ["x-goog-api-key", "x-example-key"];
            var carried = headers.Where(header => request.Headers.Contains(header)).ToArray();
            var header = Assert.Single(carried);
            lock (Seen)
            {
                Seen.Add((request.RequestUri!.AbsoluteUri, header, Assert.Single(request.Headers.GetValues(header))));
            }
        }
    }
}
