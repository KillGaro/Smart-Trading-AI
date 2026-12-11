using Xunit;
using System.Net;
using System.Text;
using SmartTrading.MarketData;

namespace SmartTrading.Tests;

public sealed class BinanceSpotMarketDataClientTests
{
    [Fact]
    public async Task GetTradingSymbolsAsync_ReturnsOnlyTradingSymbols()
    {
        const string json = """
        {
          "symbols": [
            { "symbol": "BTCUSDT", "baseAsset": "BTC", "quoteAsset": "USDT", "status": "TRADING" },
            { "symbol": "OLDUSDT", "baseAsset": "OLD", "quoteAsset": "USDT", "status": "BREAK" }
          ]
        }
        """;
        using var http = CreateClient(json);
        using var client = new BinanceSpotMarketDataClient(http);

        var symbols = await client.GetTradingSymbolsAsync();

        Assert.Single(symbols);
        Assert.Equal("BTCUSDT", symbols[0].Symbol);
    }

    [Fact]
    public async Task Get24hTickersAsync_ParsesAndSortsByQuoteVolume()
    {
        const string json = """
        [
          { "symbol": "ETHUSDT", "lastPrice": "2000.5", "priceChangePercent": "1.25", "quoteVolume": "500", "highPrice": "2100", "lowPrice": "1900" },
          { "symbol": "BTCUSDT", "lastPrice": "60000", "priceChangePercent": "-0.5", "quoteVolume": "900", "highPrice": "61000", "lowPrice": "59000" }
        ]
        """;
        using var http = CreateClient(json);
        using var client = new BinanceSpotMarketDataClient(http);

        var tickers = await client.Get24hTickersAsync();

        Assert.Equal("BTCUSDT", tickers[0].Symbol);
        Assert.Equal(60000m, tickers[0].LastPrice);
        Assert.Equal(900m, tickers[0].QuoteVolume);
    }

    private static HttpClient CreateClient(string json)
    {
        var handler = new StubHandler(json);
        return new HttpClient(handler) { BaseAddress = new Uri("https://unit.test/") };
    }

    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.StartsWith("https://unit.test/api/v3/", request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
