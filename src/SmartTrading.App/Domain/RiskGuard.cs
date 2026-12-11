namespace SmartTrading.Domain;

public sealed record RiskDecision(bool Allowed, string Reason)
{
    public static RiskDecision Reject(string reason) => new(false, reason);
    public static RiskDecision Approve() => new(true, "Проверки риска пройдены.");
}

/// <summary>
/// Pure pre-trade policy. The assessment must describe the resulting account
/// state after the proposed order; this class never places orders.
/// </summary>
public sealed class RiskGuard
{
    public RiskDecision Evaluate(
        TradingSignal signal,
        AppSettings settings,
        RiskAssessment assessment,
        bool userApproved = false)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(settings.RiskProfile);
        ArgumentNullException.ThrowIfNull(assessment);

        if (!Enum.IsDefined(settings.Environment))
            return RiskDecision.Reject("Выбрана неизвестная среда торгового счёта.");

        if (!Enum.IsDefined(settings.OperationMode))
            return RiskDecision.Reject("Выбран неизвестный режим работы.");

        if (!Enum.IsDefined(signal.Market))
            return RiskDecision.Reject("Указан неизвестный тип рынка.");

        if (!Enum.IsDefined(signal.Direction))
            return RiskDecision.Reject("Указано неизвестное направление сигнала.");

        if (string.IsNullOrWhiteSpace(signal.Symbol))
            return RiskDecision.Reject("Не указан торговый символ.");

        if (signal.Direction == SignalDirection.Hold)
            return RiskDecision.Reject("Сигнал HOLD не создаёт заявку.");

        if (signal.Confidence is < 0m or > 1m)
            return RiskDecision.Reject("Уверенность сигнала должна быть от 0 до 1.");

        if (string.IsNullOrWhiteSpace(signal.Rationale))
            return RiskDecision.Reject("У сигнала отсутствует обоснование.");

        var profile = settings.RiskProfile;
        if (profile.MaxRiskPerTradePercent is <= 0m or > 100m
            || profile.MaxDailyLossPercent is <= 0m or > 100m
            || profile.MaxOpenPositions <= 0
            || profile.MaxLeverage < 1)
            return RiskDecision.Reject("Профиль риска содержит недопустимые ограничения.");

        if (assessment.PlannedRiskPercent is <= 0m or > 100m
            || assessment.ProjectedDailyLossPercent is < 0m or > 100m
            || assessment.OpenPositionsAfterTrade < 1
            || assessment.RequestedLeverage < 1)
            return RiskDecision.Reject("Расчётные параметры сделки содержат недопустимые значения.");

        if (assessment.PlannedRiskPercent > profile.MaxRiskPerTradePercent)
            return RiskDecision.Reject("Риск новой сделки превышает лимит на одну сделку.");

        if (assessment.ProjectedDailyLossPercent > profile.MaxDailyLossPercent)
            return RiskDecision.Reject("Прогнозируемая дневная просадка превышает установленный лимит.");

        if (assessment.OpenPositionsAfterTrade > profile.MaxOpenPositions)
            return RiskDecision.Reject("Количество открытых позиций после сделки превысит установленный лимит.");

        if (assessment.RequestedLeverage > profile.MaxLeverage)
            return RiskDecision.Reject("Запрошенное кредитное плечо превышает лимит профиля риска.");

        var accountIsSpot = settings.Environment is AccountEnvironment.SpotDemo or AccountEnvironment.SpotReal;
        if ((signal.Market == TradingMarket.Spot) != accountIsSpot)
            return RiskDecision.Reject("Тип сигнала не соответствует выбранному типу торгового счёта.");

        var isRealEnvironment = settings.Environment is AccountEnvironment.SpotReal or AccountEnvironment.FuturesReal;
        if (isRealEnvironment && !settings.AllowLiveTrading)
            return RiskDecision.Reject("Реальная торговля отключена в настройках.");

        if (isRealEnvironment && !userApproved)
            return RiskDecision.Reject("Для каждой реальной сделки требуется отдельное подтверждение пользователя.");

        if (settings.OperationMode == OperationMode.AnalysisOnly)
            return RiskDecision.Reject("В режиме анализа размещение заявок запрещено.");

        if (settings.OperationMode == OperationMode.ApprovalRequired && !userApproved)
            return RiskDecision.Reject("Требуется подтверждение пользователя.");

        return RiskDecision.Approve();
    }
}
