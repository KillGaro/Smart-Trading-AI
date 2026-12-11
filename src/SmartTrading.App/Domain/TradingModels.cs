namespace SmartTrading.Domain;

public enum TradingMarket { Spot, UsdMarginedFutures }
public enum AccountEnvironment { SpotDemo, FuturesDemo, SpotReal, FuturesReal }
public enum OperationMode { AnalysisOnly, ApprovalRequired, Automated }
public enum SignalDirection { Buy, Sell, Hold }

public sealed record TradingSignal(
    string Symbol,
    TradingMarket Market,
    SignalDirection Direction,
    decimal Confidence,
    string Rationale,
    DateTimeOffset CreatedAt);

public sealed record RiskProfile(
    string Name,
    decimal MaxRiskPerTradePercent,
    decimal MaxDailyLossPercent,
    int MaxOpenPositions,
    int MaxLeverage)
{
    public static RiskProfile Conservative { get; } =
        new("Консервативный", 0.5m, 2m, 3, 1);
}
