using TranslationPortal.Clock;
using TranslationPortal.Probe;

namespace TranslationPortal.Tests.Probe;

/// <summary>The microphone mode's measure of contiguity: each block exactly where the frames before it end.</summary>
public sealed class MicrophoneModeTests
{
    private const int Rate = 48_000;
    private static readonly Instant Start = new(10_000_000);

    [Fact]
    public void Blocks_each_starting_where_the_frames_before_end_are_contiguous()
    {
        var contiguity = new Contiguity();

        // 441-frame blocks at 48 kHz do not land on whole ticks: each is placed from the first block, not the last.
        for (var block = 0; block < 1000; block++)
        {
            contiguity.Add(Start.PlusFrames(block * 441L, Rate), 441, Rate, Start.PlusFrames((block + 1) * 441L, Rate) + TimeSpan.FromMilliseconds(5));
        }

        Assert.Equal(0, contiguity.Breaks);
        Assert.Equal(1000, contiguity.Blocks);
        Assert.Equal(441_000, contiguity.Frames);
        Assert.Equal(TimeSpan.FromMilliseconds(5), contiguity.LeastDelay);
    }

    [Fact]
    public void A_block_off_its_place_by_any_amount_is_a_break_with_its_size_and_counting_restarts_from_it()
    {
        var contiguity = new Contiguity();
        contiguity.Add(Start, 480, Rate, Start + TimeSpan.FromMilliseconds(20));
        contiguity.Add(Start.PlusFrames(480, Rate) + TimeSpan.FromTicks(1), 480, Rate, Start + TimeSpan.FromMilliseconds(30));
        contiguity.Add(Start.PlusFrames(960, Rate) + TimeSpan.FromTicks(1), 480, Rate, Start + TimeSpan.FromMilliseconds(40));
        contiguity.Add(Start.PlusFrames(1440, Rate) - TimeSpan.FromMilliseconds(3), 480, Rate, Start + TimeSpan.FromMilliseconds(50));

        Assert.Equal(2, contiguity.Breaks);
        Assert.Equal(TimeSpan.FromMilliseconds(3) + TimeSpan.FromTicks(1), contiguity.LargestBreak);
    }
}
