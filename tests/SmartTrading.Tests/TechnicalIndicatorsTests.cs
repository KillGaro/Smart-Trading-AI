using SmartTrading.Domain;
using Xunit;

namespace SmartTrading.Tests;

public sealed class TechnicalIndicatorsTests
{
    [Fact]
    public void SimpleMovingAverage_AlignsWarmupAndRollingValues()
    {
        var result = TechnicalIndicators.SimpleMovingAverage([1m, 2m, 3m, 4m, 5m], 3);

        Assert.Null(result[0]);
        Assert.Null(result[1]);
        Assert.Equal(2m, result[2]);
        Assert.Equal(3m, result[3]);
        Assert.Equal(4m, result[4]);
    }

    [Fact]
    public void ExponentialMovingAverage_SeedsWithFirstPeriodAverage()
    {
        var result = TechnicalIndicators.ExponentialMovingAverage([1m, 2m, 3m, 4m], 3);

        Assert.Null(result[0]);
        Assert.Null(result[1]);
        Assert.Equal(2m, result[2]);
        Assert.Equal(3m, result[3]);
    }

    [Fact]
    public void RelativeStrengthIndex_Returns100ForOnlyGains()
    {
        var result = TechnicalIndicators.RelativeStrengthIndex([1m, 2m, 3m, 4m], 2);

        Assert.Null(result[0]);
        Assert.Null(result[1]);
        Assert.Equal(100m, result[2]);
        Assert.Equal(100m, result[3]);
    }

    [Fact]
    public void RelativeStrengthIndex_ReturnsZeroForOnlyLosses()
    {
        var result = TechnicalIndicators.RelativeStrengthIndex([4m, 3m, 2m, 1m], 2);

        Assert.Equal(0m, result[2]);
        Assert.Equal(0m, result[3]);
    }

    [Fact]
    public void Indicators_RejectNonPositivePeriods()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TechnicalIndicators.SimpleMovingAverage([1m, 2m], 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TechnicalIndicators.ExponentialMovingAverage([1m, 2m], -1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TechnicalIndicators.RelativeStrengthIndex([1m, 2m], 0));
    }

    [Fact]
    public void MarketCandle_ValidatesOhlcvRelationships()
    {
        var valid = new MarketCandle(DateTimeOffset.UtcNow, 10m, 12m, 9m, 11m, 100m);
        var invalid = valid with { High = 8m };

        Assert.True(valid.IsValid);
        Assert.False(invalid.IsValid);
    }
}
