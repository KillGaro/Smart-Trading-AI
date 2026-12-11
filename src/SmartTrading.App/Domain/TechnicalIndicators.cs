namespace SmartTrading.Domain;

/// <summary>
/// A completed OHLCV candle. Prices and volume are decimal to avoid binary
/// floating-point rounding in indicator calculations.
/// </summary>
public sealed record MarketCandle(
    DateTimeOffset OpenTime,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close,
    decimal Volume)
{
    public bool IsValid =>
        Open > 0m &&
        High > 0m &&
        Low > 0m &&
        Close > 0m &&
        Volume >= 0m &&
        High >= Low &&
        High >= Open &&
        High >= Close &&
        Low <= Open &&
        Low <= Close;
}

/// <summary>
/// Deterministic, side-effect-free technical indicator calculations.
/// Results are aligned with the input series; warm-up positions are null.
/// These calculations are analytical only and never create trading orders.
/// </summary>
public static class TechnicalIndicators
{
    public static IReadOnlyList<decimal?> SimpleMovingAverage(
        IReadOnlyList<decimal> values, int period)
    {
        ArgumentNullException.ThrowIfNull(values);
        ValidatePeriod(period);

        var result = new decimal?[values.Count];
        decimal sum = 0m;

        for (var i = 0; i < values.Count; i++)
        {
            sum += values[i];
            if (i >= period)
                sum -= values[i - period];

            if (i >= period - 1)
                result[i] = sum / period;
        }

        return result;
    }

    public static IReadOnlyList<decimal?> ExponentialMovingAverage(
        IReadOnlyList<decimal> values, int period)
    {
        ArgumentNullException.ThrowIfNull(values);
        ValidatePeriod(period);

        var result = new decimal?[values.Count];
        if (values.Count < period)
            return result;

        var seed = values.Take(period).Sum() / period;
        var multiplier = 2m / (period + 1m);
        var ema = seed;
        result[period - 1] = ema;

        for (var i = period; i < values.Count; i++)
        {
            ema = (values[i] - ema) * multiplier + ema;
            result[i] = ema;
        }

        return result;
    }

    /// <summary>
    /// Wilder RSI. The first value is available after period price changes
    /// (at index period); values are in the inclusive range 0..100.
    /// </summary>
    public static IReadOnlyList<decimal?> RelativeStrengthIndex(
        IReadOnlyList<decimal> closingPrices, int period = 14)
    {
        ArgumentNullException.ThrowIfNull(closingPrices);
        ValidatePeriod(period);

        var result = new decimal?[closingPrices.Count];
        if (closingPrices.Count <= period)
            return result;

        decimal gains = 0m;
        decimal losses = 0m;
        for (var i = 1; i <= period; i++)
        {
            var change = closingPrices[i] - closingPrices[i - 1];
            if (change > 0m) gains += change;
            else losses -= change;
        }

        var averageGain = gains / period;
        var averageLoss = losses / period;
        result[period] = CalculateRsi(averageGain, averageLoss);

        for (var i = period + 1; i < closingPrices.Count; i++)
        {
            var change = closingPrices[i] - closingPrices[i - 1];
            var gain = Math.Max(change, 0m);
            var loss = Math.Max(-change, 0m);
            averageGain = ((averageGain * (period - 1)) + gain) / period;
            averageLoss = ((averageLoss * (period - 1)) + loss) / period;
            result[i] = CalculateRsi(averageGain, averageLoss);
        }

        return result;
    }

    private static decimal CalculateRsi(decimal averageGain, decimal averageLoss)
    {
        if (averageLoss == 0m)
            return averageGain == 0m ? 50m : 100m;
        if (averageGain == 0m)
            return 0m;

        var relativeStrength = averageGain / averageLoss;
        return 100m - (100m / (1m + relativeStrength));
    }

    private static void ValidatePeriod(int period)
    {
        if (period <= 0)
            throw new ArgumentOutOfRangeException(nameof(period), "Период должен быть больше нуля.");
    }
}
