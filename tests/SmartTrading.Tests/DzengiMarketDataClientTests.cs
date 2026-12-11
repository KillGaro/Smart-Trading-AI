using System.Net;
using SmartTrading.MarketData;
using Xunit;

namespace SmartTrading.Tests;

public sealed class DzengiMarketDataClientTests
{
    [Fact]
    public void ParseTickers_ParsesPublicTickerRowsAndSortsByVolume()
    {
        const string json = """
        {
          "data": [
            {
              "symbol": "ETH/USD",
              "price": "3200.50",
              "changePercent": "1.25",
              "volume24h": "500",
              "high24h": "3300",
              "low24h": "3100"
            },
            {
              "symbol": "BTC/USD",
              "lastPrice": "62000",
              "priceChangePercent": "-0.5",
              "quoteVolume": "900",
              "highPrice": "63000",
              "lowPrice": "61000"
            }
          ]
        }
        """;

        var tickers = DzengiMarketDataClient.ParseTickers(json);

        Assert.Equal(2, tickers.Count);
        Assert.Equal("BTC/USD", tickers[0].Symbol);
        Assert.Equal(62000m, tickers[0].LastPrice);
        Assert.Equal(900m, tickers[0].QuoteVolume);
        Assert.Equal(1.25m, tickers[1].PriceChangePercent);
    }

    [Fact]
    public void ParseTickers_IgnoresRowsWithoutUsablePrice()
    {
        const string json = """
        [
          { "symbol": "BTC/USD", "price": "0" },
          { "symbol": "ETH/USD", "price": "not-a-number" },
          { "symbol": "XRP/USD", "price": "2.5" }
        ]
        """;

        var tickers = DzengiMarketDataClient.ParseTickers(json);

        var ticker = Assert.Single(tickers);
        Assert.Equal("XRP/USD", ticker.Symbol);
        Assert.Equal(2.5m, ticker.LastPrice);
    }

    [Fact]
    public async Task GetTickersAsync_UsesAbsolutePublicEndpointWithoutCredentials()
    {
        var handler = new RecordingHandler(request =>
        {
            Assert.Equal(
                "https://marketcap.dzengi.com/api/v1/token_crypto/ticker",
                request.RequestUri?.AbsoluteUri);
            Assert.Null(request.Headers.Authorization);
            Assert.DoesNotContain(request.Headers, header =>
                header.Key.Contains("api-key", StringComparison.OrdinalIgnoreCase) ||
                header.Key.Contains("apiKey", StringComparison.OrdinalIgnoreCase));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""[{ "symbol": "BTC/USD", "price": "65000" }]""")
            };
        });

        using var httpClient = new HttpClient(handler);
        using var client = new DzengiMarketDataClient(httpClient);

        var ticker = Assert.Single(await client.GetTickersAsync());

        Assert.Equal("BTC/USD", ticker.Symbol);
        Assert.Equal(65000m, ticker.LastPrice);
    }

    [Fact]
    public async Task GetTickersAsync_PropagatesHttpErrors()
    {
        var handler = new RecordingHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        using var httpClient = new HttpClient(handler);
        using var client = new DzengiMarketDataClient(httpClient);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetTickersAsync());
    }

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(responder(request));
        }
    }
}
