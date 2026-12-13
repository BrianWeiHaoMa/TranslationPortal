using System.Net;
using System.Net.Http.Headers;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// A stopped download resumed from the bytes it kept with an HTTP <c>Range</c>, verified whole before it takes its name,
/// and a download refused before its first request when the drive lacks room for what it still needs (G2, State Models, R3).
/// </summary>
public sealed class LocalModelResumeTests
{
    private const string Interrupted = "translation.gguf";
    private const long Total = 2_691_440;

    public enum Stop
    {
        Cancel,
        SourceFails,
        StoreCloses,
    }

    [Theory]
    [InlineData(Stop.Cancel)]
    [InlineData(Stop.SourceFails)]
    [InlineData(Stop.StoreCloses)]
    public async Task A_download_stopped_halfway_keeps_its_bytes_and_the_next_asks_only_for_the_rest(Stop stop)
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        // Closed here as well, so a failed step never leaves its download running; closing twice is harmless.
        using var stopped = Open(data, source);
        var heard = new HeardModelStates(stopped);
        var hold = source.HoldInBody(Interrupted);

        Assert.True(stopped.StartDownload());
        await hold.Reached;
        switch (stop)
        {
            case Stop.Cancel:
                stopped.CancelDownload();
                heard.WaitUntilEnded();
                break;
            case Stop.SourceFails:
                hold.Fail();
                heard.WaitUntilEnded();
                Assert.Equal(LocalModelDownloadFailure.Network, stopped.State.Failure);
                break;
            case Stop.StoreCloses:
                break;
        }

        stopped.Dispose();
        Assert.Equal(hold.At, new FileInfo(Partial(data, source)).Length);
        using var models = Open(data, source);
        Assert.Equal(40_000 + hold.At, models.KeptBytes);
        Assert.False(models.State.IsReady);
        var resumed = new HeardModelStates(models);
        var before = source.Requests.Count;

        Assert.True(models.StartDownload());
        resumed.WaitUntilEnded();

        Assert.True(models.State.IsReady);
        Assert.Equal(40_000 + hold.At, resumed.All[0].ArrivedBytes);
        var asked = source.Requests.Skip(before).ToList();
        Assert.Equal([Interrupted, "voice.onnx"], asked.Select(request => request.Address.Segments[^1]));
        Assert.Equal($"bytes={hold.At}-", asked[0].Range);
        Assert.Null(asked[1].Range);
        AssertEveryFileExact(data, source);
    }

    [Fact]
    public void A_kept_half_that_was_altered_fails_whole_file_verification_is_deleted_and_the_next_download_recovers()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var half = source.Bytes(Interrupted)[..1_310_720];
        half[100] ^= 0x5A;
        WritePartial(data, source, half);
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.Equal(new LocalModelsState(false, true, Total, null, LocalModelDownloadFailure.Mismatch), models.State);
        Assert.Equal("bytes=1310720-", source.Requests.Single(request => request.Address.Segments[^1] == Interrupted).Range);
        Assert.False(File.Exists(Partial(data, source)));
        Assert.False(File.Exists(source.Stored(data.Path, Interrupted)));
        Assert.Equal(40_000, models.KeptBytes);
        AssertRecovers(data, source, models, heard);
    }

    [Fact]
    public void A_server_ignoring_the_range_restarts_the_file_from_its_first_byte()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        source.IgnoresRange = true;
        WritePartial(data, source, source.Bytes(Interrupted)[..2_000_000]);
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.True(models.State.IsReady);
        Assert.Equal("bytes=2000000-", source.Requests.Single(request => request.Address.Segments[^1] == Interrupted).Range);
        AssertEveryFileExact(data, source);
        // The arrival moved back when the file started over, which the page reads as a new measurement.
        var arrivals = heard.All.Where(state => state.ArrivedBytes is not null).Select(state => state.ArrivedBytes!.Value).ToList();
        Assert.Contains(arrivals.Zip(arrivals.Skip(1)), pair => pair.Second < pair.First);
    }

    [Fact]
    public void A_range_not_satisfiable_deletes_the_partial_and_the_next_download_recovers()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        WritePartial(data, source, source.Bytes(Interrupted)[..1_000]);
        source.Answer(Interrupted, () => new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.Equal(LocalModelDownloadFailure.Mismatch, models.State.Failure);
        Assert.False(File.Exists(Partial(data, source)));
        AssertRecovers(data, source, models, heard);
    }

    [Theory]
    [InlineData("bytes", 999, 2_621_439, 2_621_440)]
    [InlineData("bytes", 1_000, 2_621_438, 2_621_440)]
    [InlineData("bytes", 1_000, 2_621_439, 2_621_441)]
    [InlineData("items", 1_000, 2_621_439, 2_621_440)]
    [InlineData(null, 0, 0, 0)]
    public void A_partial_answer_naming_other_bytes_deletes_the_partial_and_the_next_download_recovers(string? unit, long from, long to, long length)
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var bytes = source.Bytes(Interrupted);
        WritePartial(data, source, bytes[..1_000]);
        source.Answer(Interrupted, () =>
        {
            var content = new ByteArrayContent(bytes[1_000..]);
            if (unit is not null)
            {
                content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, length) { Unit = unit };
            }

            return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
        });
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.Equal(LocalModelDownloadFailure.Mismatch, models.State.Failure);
        Assert.False(File.Exists(Partial(data, source)));
        Assert.False(File.Exists(source.Stored(data.Path, Interrupted)));
        AssertRecovers(data, source, models, heard);
    }

    [Fact]
    public void A_partial_answer_to_a_request_for_the_whole_file_is_not_kept()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var bytes = source.Bytes(Interrupted);
        source.Answer(Interrupted, () => ScriptedModelSource.Partial(bytes, 0, new ByteArrayContent(bytes)));
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.Equal(LocalModelDownloadFailure.Mismatch, models.State.Failure);
        Assert.False(File.Exists(Partial(data, source)));
        AssertRecovers(data, source, models, heard);
    }

    [Fact]
    public void A_whole_partial_left_by_a_kill_is_verified_and_named_without_a_request()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        WritePartial(data, source, source.Bytes(Interrupted));
        using var models = Open(data, source);
        Assert.False(models.State.IsReady);
        Assert.Equal(source.Bytes(Interrupted).Length, models.KeptBytes);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.True(models.State.IsReady);
        Assert.Equal(["recognition.bin", "voice.onnx"], source.Requests.Select(request => request.Address.Segments[^1]));
        AssertEveryFileExact(data, source);
    }

    [Fact]
    public void A_whole_partial_that_was_altered_is_never_named_and_the_file_downloads_from_its_start()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        var altered = source.Bytes(Interrupted).ToArray();
        altered[^1] ^= 0x5A;
        WritePartial(data, source, altered);
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.True(models.State.IsReady);
        Assert.Null(source.Requests.Single(request => request.Address.Segments[^1] == Interrupted).Range);
        AssertEveryFileExact(data, source);
    }

    [Fact]
    public void A_partial_longer_than_its_file_is_not_kept_and_the_file_downloads_from_its_start()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        WritePartial(data, source, [.. source.Bytes(Interrupted), 0, 1, 2]);
        using var models = Open(data, source);
        Assert.Equal(0, models.KeptBytes);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();

        Assert.True(models.State.IsReady);
        Assert.All(source.Requests, request => Assert.Null(request.Range));
        AssertEveryFileExact(data, source);
    }

    [Fact]
    public async Task The_transport_lets_through_one_open_ended_byte_range_and_no_other_header()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var address = ScriptedModelSource.Address(Interrupted);
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answered =
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

        using (var ranged = Request(address, request => request.Headers.Range = new RangeHeaderValue(1, null)))
        {
            Assert.Equal(HttpStatusCode.OK, (await LocalModelTransport.SendAsync(ranged, source.Manifest, default, answered)).StatusCode);
        }

        Action<HttpRequestMessage>[] refused =
        [
            request => request.Headers.Range = new RangeHeaderValue(0, null),
            request => request.Headers.Range = new RangeHeaderValue(5, 10),
            request => request.Headers.Range = new RangeHeaderValue(null, 10),
            request => request.Headers.Range = new RangeHeaderValue { Unit = "items", Ranges = { new RangeItemHeaderValue(5, null) } },
            request => request.Headers.Range = new RangeHeaderValue { Ranges = { new RangeItemHeaderValue(5, null), new RangeItemHeaderValue(9, null) } },
            request =>
            {
                request.Headers.Range = new RangeHeaderValue(5, null);
                request.Headers.Add("X-Extra", "1");
            },
            request => request.Headers.Add("X-Extra", "1"),
            request => request.Headers.UserAgent.ParseAdd("TranslationPortal/1"),
            request => request.Content = new StringContent("x"),
        ];
        foreach (var change in refused)
        {
            using var request = Request(address, change);
            Assert.Throws<ArgumentException>(() => { _ = LocalModelTransport.SendAsync(request, source.Manifest, default, answered); });
        }

        using var elsewhere = Request(new Uri("https://huggingface.co/example/models/resolve/main/translation.gguf"),
            request => request.Headers.Range = new RangeHeaderValue(5, null));
        Assert.Throws<ArgumentException>(() => { _ = LocalModelTransport.SendAsync(elsewhere, source.Manifest, default, answered); });
    }

    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, true)]
    [InlineData(null, true)]
    public async Task A_download_needing_more_than_the_free_space_is_refused_before_any_request_or_progress(long? spare, bool starts)
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        source.FreeBytes = spare is null ? null : Total + spare;
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.Equal(starts, models.StartDownload());

        if (starts)
        {
            heard.WaitUntilEnded();
            Assert.True(models.State.IsReady);
            return;
        }

        await models.Told.WaitAsync(EventWait.Limit);
        Assert.Empty(source.Requests);
        Assert.DoesNotContain(heard.All, state => state.ArrivedBytes is not null);
        Assert.Equal(new LocalModelsState(false, false, Total, null, LocalModelDownloadFailure.Space), models.State);
        Assert.Equal(LocalModelDownloadFailure.Space, models.TryStartDownload());
        Assert.Empty(source.Requests);

        source.FreeBytes = Total;
        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();
        Assert.True(models.State.IsReady);
    }

    [Fact]
    public void The_free_space_is_measured_against_the_bytes_still_needed_not_the_total()
    {
        using var data = new ScratchFolder();
        var source = ScriptedModelSource.ThreeFiles();
        WritePartial(data, source, source.Bytes(Interrupted)[..2_600_000]);
        var needed = Total - 2_600_000;
        source.FreeBytes = needed - 1;
        using var models = Open(data, source);
        var heard = new HeardModelStates(models);

        Assert.False(models.StartDownload());
        Assert.Empty(source.Requests);
        Assert.True(File.Exists(Partial(data, source)));

        source.FreeBytes = needed;
        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();
        Assert.True(models.State.IsReady);
        AssertEveryFileExact(data, source);
    }

    [Fact]
    public void The_files_a_download_deletes_first_count_as_room()
    {
        using var data = new ScratchFolder();
        var earlier = ScriptedModelSource.ThreeFiles(revision: 1);
        using (var first = Open(data, earlier))
        {
            var heardFirst = new HeardModelStates(first);
            Assert.True(first.StartDownload());
            heardFirst.WaitUntilEnded();
        }

        var later = ScriptedModelSource.ThreeFiles(revision: 2);
        later.FreeBytes = 0;
        using var models = Open(data, later);
        var heard = new HeardModelStates(models);

        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();
        Assert.True(models.State.IsReady);
        AssertEveryFileExact(data, later);
    }

    private static LocalModels Open(ScratchFolder data, ScriptedModelSource source) =>
        LocalModels.Open(data.Path, source.Manifest, source.Send, source.FreeSpace);

    private static string Partial(ScratchFolder data, ScriptedModelSource source) =>
        source.Stored(data.Path, Interrupted) + LocalModelManifest.TemporaryEnding;

    private static void WritePartial(ScratchFolder data, ScriptedModelSource source, byte[] bytes)
    {
        Directory.CreateDirectory(Path.Combine(data.Path, "models"));
        File.WriteAllBytes(Partial(data, source), bytes);
    }

    private static HttpRequestMessage Request(Uri address, Action<HttpRequestMessage> change)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, address);
        change(request);
        return request;
    }

    private static void AssertRecovers(ScratchFolder data, ScriptedModelSource source, LocalModels models, HeardModelStates heard)
    {
        using (var reopened = LocalModels.Open(data.Path, source.Manifest, (_, _) => throw new InvalidOperationException("Unexpected request.")))
        {
            Assert.False(reopened.State.IsReady);
        }

        var before = source.Requests.Count;
        Assert.True(models.StartDownload());
        heard.WaitUntilEnded();
        Assert.True(models.State.IsReady);
        Assert.All(source.Requests.Skip(before), request => Assert.Null(request.Range));
        AssertEveryFileExact(data, source);
    }

    private static void AssertEveryFileExact(ScratchFolder data, ScriptedModelSource source)
    {
        var folder = Path.Combine(data.Path, "models");
        Assert.Equal(source.Names.Select(source.StoredName).Order(), Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order());
        foreach (var name in source.Names)
        {
            Assert.Equal(source.Bytes(name), File.ReadAllBytes(source.Stored(data.Path, name)));
        }
    }
}
