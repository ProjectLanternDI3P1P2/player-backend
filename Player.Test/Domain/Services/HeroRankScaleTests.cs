using FluentAssertions;
using Player.Application.Features.MatchmakingUseCase;

namespace Player.Test.Domain.Services;

public sealed class HeroRankScaleTests
{
    [Theory]
    [InlineData(1, 100, 0)]
    [InlineData(100, 100, 100)]
    [InlineData(2, 3, 50)]
    [InlineData(1, 1, 0)]
    [InlineData(500, 100, 100)] // a position past the end is the end
    public void Percentile_PutsTheBestAtZeroAndTheLastAtOneHundred(
        long rank,
        long ranked,
        int expected
    ) => HeroRankScale.Percentile(rank, ranked).Should().Be(expected);

    [Theory]
    [InlineData(null, 100)]
    [InlineData(0L, 100)]
    [InlineData(-3L, 100)]
    public void Percentile_NoPosition_IsUnranked(long? rank, long ranked) =>
        HeroRankScale.Percentile(rank, ranked).Should().Be(HeroRankScale.Unranked);

    [Fact]
    public void Percentile_AnEmptyRanking_IsUnranked() =>
        HeroRankScale.Percentile(1, 0).Should().Be(HeroRankScale.Unranked);

    [Fact]
    public void Percentile_NeverLeavesTheScale()
    {
        for (long ranked = 1; ranked <= 40; ranked++)
        for (long rank = 1; rank <= ranked; rank++)
            HeroRankScale.Percentile(rank, ranked).Should().BeInRange(0, 100);
    }
}
