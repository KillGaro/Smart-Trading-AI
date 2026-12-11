using Xunit;
using SmartTrading.Domain;

namespace SmartTrading.Tests;

public sealed class RiskGuardTests
{
    private readonly RiskGuard _guard = new();

    private static TradingSignal ValidSignal() => new(
        "BTCUSDT", TradingMarket.Spot, SignalDirection.Buy, 0.85m,
        "Тестовый сигнал", DateTimeOffset.UtcNow);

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
        var result = _guard.Evaluate(ValidSignal(), AppSettings.SafeDefaults, userApproved: true);

        Assert.False(result.Allowed);
        Assert.Contains("анализ", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ApprovalRequired_RejectsWithoutUserApproval()
    {
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.ApprovalRequired };

        var result = _guard.Evaluate(ValidSignal(), settings);

        Assert.False(result.Allowed);
        Assert.Contains("подтверждение", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ApprovalRequired_AllowsAfterUserApprovalInDemo()
    {
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.ApprovalRequired };

        var result = _guard.Evaluate(ValidSignal(), settings, userApproved: true);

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

        var result = _guard.Evaluate(ValidSignal(), settings);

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

        var result = _guard.Evaluate(ValidSignal(), settings);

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

        var result = _guard.Evaluate(ValidSignal(), settings, userApproved: true);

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

        var result = _guard.Evaluate(signal, settings, userApproved: true);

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

        var result = _guard.Evaluate(ValidSignal(), settings);

        Assert.False(result.Allowed);
        Assert.Contains("профиль риска", result.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HoldSignal_IsAlwaysRejected()
    {
        var signal = ValidSignal() with { Direction = SignalDirection.Hold };
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };

        Assert.False(_guard.Evaluate(signal, settings).Allowed);
    }

    [Theory]
    [InlineData(-0.01d)]
    [InlineData(1.01d)]
    public void ConfidenceOutsideRange_IsRejected(double confidence)
    {
        var signal = ValidSignal() with { Confidence = (decimal)confidence };
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };

        Assert.False(_guard.Evaluate(signal, settings).Allowed);
    }

    [Fact]
    public void EmptySymbol_IsRejected()
    {
        var signal = ValidSignal() with { Symbol = " " };
        var settings = AppSettings.SafeDefaults with { OperationMode = OperationMode.Automated };

        Assert.False(_guard.Evaluate(signal, settings).Allowed);
    }
}
