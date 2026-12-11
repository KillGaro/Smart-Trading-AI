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
}
