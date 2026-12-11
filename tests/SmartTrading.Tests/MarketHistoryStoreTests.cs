using Microsoft.Data.Sqlite;
using SmartTrading.Domain;
using SmartTrading.Storage;
using Xunit;

namespace SmartTrading.Tests;

public sealed class MarketHistoryStoreTests
{
    [Fact]
    public async Task SaveAndGetCandles_PreservesDecimalPrecisionAndChronologicalOrder()
    {
        var path = CreateDatabasePath();
        try
        {
            await using var store = new MarketHistoryStore(path);
            var start = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
            var candles = new[]
            {
                new MarketCandle(start.AddMinutes(1), 2.123456789m, 2.5m, 2m, 2.234567891m, 10.25m),
                new MarketCandle(start, 1.123456789m, 1.5m, 1m, 1.234567891m, 9.75m)
            };

            await store.SaveCandlesAsync("Dzengi", "btc/usd", "1m", candles);
            var result = await store.GetCandlesAsync("Dzengi", "BTC/USD", "1m");

            Assert.Equal(2, result.Count);
            Assert.Equal(start, result[0].OpenTime);
            Assert.Equal(1.123456789m, result[0].Open);
            Assert.Equal(1.234567891m, result[0].Close);
            Assert.Equal(2.234567891m, result[1].Close);
        }
        finally
        {
            DeleteDatabaseFiles(path);
        }
    }

    [Fact]
    public async Task SaveCandles_UpsertsExistingCandleInsteadOfDuplicating()
    {
        var path = CreateDatabasePath();
        try
        {
            await using var store = new MarketHistoryStore(path);
            var time = DateTimeOffset.UtcNow;
            await store.SaveCandlesAsync("Dzengi", "BTC/USD", "1m",
                [new MarketCandle(time, 10m, 12m, 9m, 11m, 100m)]);
            await store.SaveCandlesAsync("Dzengi", "BTC/USD", "1m",
                [new MarketCandle(time, 10m, 13m, 9m, 12m, 150m)]);

            var candle = Assert.Single(await store.GetCandlesAsync("Dzengi", "BTC/USD", "1m"));
            Assert.Equal(13m, candle.High);
            Assert.Equal(12m, candle.Close);
            Assert.Equal(150m, candle.Volume);
        }
        finally
        {
            DeleteDatabaseFiles(path);
        }
    }

    [Fact]
    public async Task SaveCandles_RejectsInvalidOhlcv()
    {
        var path = CreateDatabasePath();
        try
        {
            await using var store = new MarketHistoryStore(path);
            var invalid = new MarketCandle(DateTimeOffset.UtcNow, 10m, 8m, 9m, 10m, 1m);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                store.SaveCandlesAsync("Dzengi", "BTC/USD", "1m", [invalid]));
        }
        finally
        {
            DeleteDatabaseFiles(path);
        }
    }

    [Fact]
    public async Task Events_AreStoredAndReturnedNewestFirst()
    {
        var path = CreateDatabasePath();
        try
        {
            await using var store = new MarketHistoryStore(path);
            var older = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
            var newer = older.AddMinutes(1);

            var firstId = await store.AppendEventAsync("MarketConnected", "Dzengi", older);
            var secondId = await store.AppendEventAsync("MarketRefresh", "12 tickers", newer);
            var events = await store.GetRecentEventsAsync();

            Assert.Equal(2, events.Count);
            Assert.Equal(secondId, events[0].Id);
            Assert.Equal(firstId, events[1].Id);
            Assert.Equal("MarketRefresh", events[0].EventType);
        }
        finally
        {
            DeleteDatabaseFiles(path);
        }
    }

    [Fact]
    public async Task GetCandles_EnforcesRequestedLimit()
    {
        var path = CreateDatabasePath();
        try
        {
            await using var store = new MarketHistoryStore(path);
            var start = DateTimeOffset.UtcNow;
            var candles = Enumerable.Range(0, 5)
                .Select(i => new MarketCandle(start.AddMinutes(i), 10m, 20m, 9m, 11m + i, 100m))
                .ToArray();

            await store.SaveCandlesAsync("Dzengi", "BTC/USD", "1m", candles);
            var result = await store.GetCandlesAsync("Dzengi", "BTC/USD", "1m", limit: 2);

            Assert.Equal(2, result.Count);
            Assert.Equal(candles[3].OpenTime, result[0].OpenTime);
            Assert.Equal(candles[4].OpenTime, result[1].OpenTime);
        }
        finally
        {
            DeleteDatabaseFiles(path);
        }
    }

    private static string CreateDatabasePath() =>
        Path.Combine(Path.GetTempPath(), $"smart-trading-{Guid.NewGuid():N}.db");

    private static void DeleteDatabaseFiles(string path)
    {
        // Microsoft.Data.Sqlite pools connections after Dispose. Clear only this
        // test database's pool before removing its database and WAL sidecar files.
        using (var poolKey = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Pooling = true
        }.ToString()))
        {
            SqliteConnection.ClearPool(poolKey);
        }

        foreach (var file in new[] { path, path + "-shm", path + "-wal" })
        {
            if (File.Exists(file))
                File.Delete(file);
        }
    }
}
