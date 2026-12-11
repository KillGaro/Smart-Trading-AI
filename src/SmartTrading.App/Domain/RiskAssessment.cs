namespace SmartTrading.Domain;

/// <summary>
/// Risk figures calculated for one proposed order. Daily loss and open
/// positions describe the projected account state after that order.
/// </summary>
public sealed record RiskAssessment(
    decimal PlannedRiskPercent,
    decimal ProjectedDailyLossPercent,
    int OpenPositionsAfterTrade,
    int RequestedLeverage);
