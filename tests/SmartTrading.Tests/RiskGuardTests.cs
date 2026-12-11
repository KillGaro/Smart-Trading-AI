using Xunit;
using SmartTrading.Domain;

namespace SmartTrading.Tests;

public sealed class RiskGuardTests
{
    private readonly RiskGuard _guard = new();

    private static TradingSignal ValidSignal() => new(
        "BTCUSDT", TradingMarket.Spot, SignalDirection.Buy, 0.85m,
        "Тестовый сигнал", DateTimeOffset.UtcNow);

    private static RiskAssessment ValidAssessment() => new(0.25m, 1m, 1, 1);

    [Fact]
    public void SafeDefaults_StartInSpotDemo_AndAnalysisOnly()
    {
        var settings = AppSettings.SafeDefaults;

        Assert.Equal(AccountEnvironment.SpotDemo, settings.Environment);
        Assert.Equal(OperationMode.AnalysisOnly, settings.OperationMode);
        Assert.False(settings.AllowLiveTrading);
    }

    [Fact]
    public void AnalysisOnly_AlwaysRejectsOrder()
    {
        var result = _guard.Evaluate(ValidSignal(), AppSettings.SafeDefaults, ValidAssessment(), userApproved: true);

        Assert.False(result.Allowed);
        Assert.Contains("анализ", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ApprovalRequired_RejectsWithoutUserApproval()
    {
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.ApprovalRequired };

        var result = _guard.Evaluate(ValidSignal(), settings, ValidAssessment());

        Assert.False(result.Allowed);
        Assert.Contains("подтверждение", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ApprovalRequired_AllowsAfterUserApprovalInDemo()
    {
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.ApprovalRequired };

        var result = _guard.Evaluate(ValidSignal(), settings, ValidAssessment(), userApproved: true);

        Assert.True(result.Allowed);
    }

    [Fact]
    public void RealEnvironment_IsRejectedUnlessExplicitlyEnabled()
    {
        var settings = AppSettings.SafeDefaults with
        {
            Environment = AccountEnvironment.SpotReal,
            OperationMode = OperationMode.Automated
        };

        var result = _guard.Evaluate(ValidSignal(), settings, ValidAssessment());

        Assert.False(result.Allowed);
        Assert.Contains("отключена", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RealAutomatedTrading_RequiresApprovalForEveryOrder()
    {
        var settings = AppSettings.SafeDefaults with
        {
            Environment = AccountEnvironment.SpotReal,
            OperationMode = OperationMode.Automated,
            AllowLiveTrading = true
        };

        var result = _guard.Evaluate(ValidSignal(), settings, ValidAssessment());

        Assert.False(result.Allowed);
        Assert.Contains("отдельное подтверждение", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RealTrading_AllowsOnlyAfterExplicitApprovalAndOptIn()
    {
        var settings = AppSettings.SafeDefaults with
        {
            Environment = AccountEnvironment.SpotReal,
            OperationMode = OperationMode.ApprovalRequired,
            AllowLiveTrading = true
        };

        var result = _guard.Evaluate(ValidSignal(), settings, ValidAssessment(), userApproved: true);

        Assert.True(result.Allowed);
    }

    [Theory]
    [InlineData(AccountEnvironment.SpotDemo, TradingMarket.UsdMarginedFutures)]
    [InlineData(AccountEnvironment.FuturesDemo, TradingMarket.Spot)]
    [InlineData(AccountEnvironment.SpotReal, TradingMarket.UsdMarginedFutures)]
    [InlineData(AccountEnvironment.FuturesReal, TradingMarket.Spot)]
    public void SignalMarket_MustMatchAccountEnvironment(
        AccountEnvironment environment, TradingMarket market)
    {
        var signal = ValidSignal() with { Market = market };
        var settings = AppSettings.SafeDefaults with
        {
            Environment = environment,
            OperationMode = OperationMode.Automated,
            AllowLiveTrading = true
        };

        var result = _guard.Evaluate(signal, settings, ValidAssessment(), userApproved: true);

        Assert.False(result.Allowed);
        Assert.Contains("не соответствует", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InvalidRiskProfile_IsRejected()
    {
        var settings = AppSettings.SafeDefaults with
        {
            OperationMode = OperationMode.Automated,
            RiskProfile = RiskProfile.Conservative with { MaxOpenPositions = 0 }
        };

        var result = _guard.Evaluate(ValidSignal(), settings, ValidAssessment());

        Assert.False(result.Allowed);
        Assert.Contains("профиль риска", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0.51, 1, 1, 1, "одну сделку")]
    [InlineData(0.25, 2.01, 1, 1, "дневная просадка")]
    [InlineData(0.25, 1, 4, 1, "открытых позиций")]
    [InlineData(0.25, 1, 1, 2, "плечо")]
    public void Assessment_ExceedingAnyRiskLimit_IsRejected(
        double plannedRisk, double projectedDailyLoss, int openPositions, int leverage, string reason)
    {
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };
        var assessment = new RiskAssessment((decimal)plannedRisk, (decimal)projectedDailyLoss, openPositions, leverage);

        var result = _guard.Evaluate(ValidSignal(), settings, assessment);

        Assert.False(result.Allowed);
        Assert.Contains(reason, result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0, 1, 1, 1)]
    [InlineData(0.25, -0.01, 1, 1)]
    [InlineData(0.25, 1, 0, 1)]
    [InlineData(0.25, 1, 1, 0)]
    public void InvalidAssessment_IsRejected(
        double plannedRisk, double projectedDailyLoss, int openPositions, int leverage)
    {
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };
        var assessment = new RiskAssessment((decimal)plannedRisk, (decimal)projectedDailyLoss, openPositions, leverage);

        Assert.False(_guard.Evaluate(ValidSignal(), settings, assessment).Allowed);
    }

    [Fact]
    public void HoldSignal_IsAlwaysRejected()
    {
        var signal = ValidSignal() with { Direction = SignalDirection.Hold };
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };

        Assert.False(_guard.Evaluate(signal, settings, ValidAssessment()).Allowed);
    }

    [Theory]
    [InlineData(-0.01d)]
    [InlineData(1.01d)]
    public void ConfidenceOutsideRange_IsRejected(double confidence)
    {
        var signal = ValidSignal() with { Confidence = (decimal)confidence };
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };

        Assert.False(_guard.Evaluate(signal, settings, ValidAssessment()).Allowed);
    }

    [Fact]
    public void EmptySymbol_IsRejected()
    {
        var signal = ValidSignal() with { Symbol = " " };
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };

        Assert.False(_guard.Evaluate(signal, settings, ValidAssessment()).Allowed);
    }
}
