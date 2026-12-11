using System.Net.Http;
using System.Text.Json;

namespace SmartTrading.MarketData;

public sealed record FuturesSymbol(
    string Symbol,
    string BaseAsset,
    string QuoteAsset,
    string ContractType,
    string Status);

public sealed record FuturesTicker24h(
    string Symbol,
    decimal LastPrice,
    decimal PriceChangePercent,
    decimal QuoteVolume,
    decimal HighPrice,
    decimal LowPrice);

/// <summary>
/// Read-only Binance USDⓈ-M Futures public market-data client.
/// It does not sign requests or expose account/order operations.
/// </summary>
public sealed class BinanceUsdMarginedFuturesMarketDataClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsClient;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public BinanceUsdMarginedFuturesMarketDataClient(HttpClient? httpClient = null)
    {
        _ownsClient = httpClient is null;
        _http = httpClient ?? new HttpClient
        {
            BaseAddress = new Uri("https://fapi.binance.com/"),
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    public async Task<IReadOnlyList<FuturesSymbol>> GetTradingSymbolsAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(
            "fapi/v1/exchangeInfo", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var payload = await JsonSerializer.DeserializeAsync<ExchangeInfoResponse>(
            stream, JsonOptions, cancellationToken);

        return (payload?.Symbols ?? [])
            .Where(x => string.Equals(x.Status, "TRADING", StringComparison.OrdinalIgnoreCase))
            .Where(x => string.Equals(x.QuoteAsset, "USDT", StringComparison.OrdinalIgnoreCase))
            .Select(x => new FuturesSymbol(x.Symbol, x.BaseAsset, x.QuoteAsset, x.ContractType, x.Status))
            .OrderBy(x => x.Symbol, StringComparer.Ordinal)
            .ToArray();
    }

    public async Task<IReadOnlyList<FuturesTicker24h>> Get24hTickersAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(
            "fapi/v1/ticker/24hr", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var payload = await JsonSerializer.DeserializeAsync<List<TickerResponse>>(
            stream, JsonOptions, cancellationToken);

        return (payload ?? [])
            .Select(x => new FuturesTicker24h(
                x.Symbol,
                ParseDecimal(x.LastPrice),
                ParseDecimal(x.PriceChangePercent),
                ParseDecimal(x.QuoteVolume),
                ParseDecimal(x.HighPrice),
                ParseDecimal(x.LowPrice)))
            .OrderByDescending(x => x.QuoteVolume)
            .ToArray();
    }

    private static decimal ParseDecimal(string? value) =>
        decimal.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0m;

    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
    }

    private sealed class ExchangeInfoResponse
    {
        public List<SymbolResponse> Symbols { get; set; } = [];
    }

    private sealed class SymbolResponse
    {
        public string Symbol { get; set; } = "";
        public string BaseAsset { get; set; } = "";
        public string QuoteAsset { get; set; } = "";
        public string ContractType { get; set; } = "";
        public string Status { get; set; } = "";
    }

    private sealed class TickerResponse
    {
        public string Symbol { get; set; } = "";
        public string LastPrice { get; set; } = "0";
        public string PriceChangePercent { get; set; } = "0";
        public string QuoteVolume { get; set; } = "0";
        public string HighPrice { get; set; } = "0";
        public string LowPrice { get; set; } = "0";
    }
}
