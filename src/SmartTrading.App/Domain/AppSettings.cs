namespace SmartTrading.Domain;

public sealed record AppSettings(
    AccountEnvironment Environment,
    OperationMode OperationMode,
    bool AllowLiveTrading,
    RiskProfile RiskProfile)
{
    public static AppSettings SafeDefaults { get; } =
        new(AccountEnvironment.SpotDemo, OperationMode.AnalysisOnly, false, RiskProfile.Conservative);
}
