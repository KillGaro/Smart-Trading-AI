using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace SmartTrading.MarketData;

/// <summary>
/// Read-only client for Dzengi's unauthenticated public market-data API.
/// It does not access account data and cannot place or cancel orders.
/// </summary>
public sealed class DzengiMarketDataClient : IDisposable
{
    private static readonly Uri TickerEndpoint =
        new("https://marketcap.dzengi.com/api/v1/token_crypto/ticker");

    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public DzengiMarketDataClient(HttpClient? httpClient = null)
    {
        _ownsClient = httpClient is null;
        _http = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
    }

    public async Task<IReadOnlyList<DzengiMarketTicker>> GetTickersAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(
            TickerEndpoint, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return ParseTickers(document.RootElement);
    }

    public static IReadOnlyList<DzengiMarketTicker> ParseTickers(string json)
    {
        using var document = JsonDocument.Parse(json);
        return ParseTickers(document.RootElement);
    }

    private static IReadOnlyList<DzengiMarketTicker> ParseTickers(JsonElement root)
    {
        var results = new List<DzengiMarketTicker>();
        CollectTickers(root, results);

        return results
            .Where(x => !string.IsNullOrWhiteSpace(x.Symbol) && x.LastPrice > 0m)
            .GroupBy(x => x.Symbol, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.First())
            .OrderByDescending(x => x.QuoteVolume)
            .ThenBy(x => x.Symbol, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void CollectTickers(JsonElement element, ICollection<DzengiMarketTicker> results)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                CollectTickers(item, results);
            return;
        }

        if (element.ValueKind != JsonValueKind.Object)
            return;

        var symbol = ReadText(element, "symbol", "ticker", "code", "asset");
        if (string.IsNullOrWhiteSpace(symbol))
            symbol = ReadText(element, "name");

        var price = ReadDecimal(element, "lastPrice", "price", "last", "close", "currentPrice", "rate");
        if (!string.IsNullOrWhiteSpace(symbol) && price > 0m)
        {
            results.Add(new DzengiMarketTicker(
                symbol,
                price,
                ReadDecimal(element, "priceChangePercent", "changePercent", "change24hPercent", "changePercent24h"),
                ReadDecimal(element, "quoteVolume", "volume24h", "volume", "turnover"),
                ReadDecimal(element, "highPrice", "high24h", "high"),
                ReadDecimal(element, "lowPrice", "low24h", "low")));
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                CollectTickers(property.Value, results);
        }
    }

    private static string? ReadText(JsonElement element, params string[] names)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!names.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                continue;

            if (property.Value.ValueKind == JsonValueKind.String)
                return property.Value.GetString();
            if (property.Value.ValueKind == JsonValueKind.Number)
                return property.Value.GetRawText();
        }

        return null;
    }

    private static decimal ReadDecimal(JsonElement element, params string[] names)
    {
        var text = ReadText(element, names);
        return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0m;
    }

    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
    }
}

public sealed record DzengiMarketTicker(
    string Symbol,
    decimal LastPrice,
    decimal PriceChangePercent,
    decimal QuoteVolume,
    decimal HighPrice,
    decimal LowPrice);
