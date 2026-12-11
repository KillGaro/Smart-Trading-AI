namespace SmartTrading.Domain;

public sealed record RiskDecision(bool Allowed, string Reason)
{
    public static RiskDecision Reject(string reason) => new(false, reason);
    public static RiskDecision Approve() => new(true, "Проверки риска пройдены.");
}

/// <summary>
/// Pure pre-trade policy. This class does not place orders and is deliberately
/// independent from exchange clients and AI providers.
/// </summary>
public sealed class RiskGuard
{
    public RiskDecision Evaluate(TradingSignal signal, AppSettings settings, bool userApproved = false)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(settings.RiskProfile);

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

        if (settings.RiskProfile.MaxRiskPerTradePercent is <= 0m or > 100m
            || settings.RiskProfile.MaxDailyLossPercent is <= 0m or > 100m
            || settings.RiskProfile.MaxOpenPositions <= 0
            || settings.RiskProfile.MaxLeverage < 1)
            return RiskDecision.Reject("Профиль риска содержит недопустимые ограничения.");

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
