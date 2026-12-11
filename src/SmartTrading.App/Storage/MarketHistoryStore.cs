using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using SmartTrading.Domain;

namespace SmartTrading.Storage;

/// <summary>
/// Local SQLite storage for market candles and non-sensitive application events.
/// No exchange credentials or private account data are stored here.
/// </summary>
public sealed class MarketHistoryStore : IAsyncDisposable
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _initializationLock = new(1, 1);
    private bool _initialized;
    private bool _disposed;

    public MarketHistoryStore(string? databasePath = null)
    {
        databasePath ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmartTradingAI",
            "market-history.db");

        var fullPath = Path.GetFullPath(databasePath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            // Do not pool file-backed connections. Disposing a connection must
            // release SQLite/WAL file handles (notably for Windows cleanup and upgrades).
            Pooling = false
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_initialized)
            return;

        await _initializationLock.WaitAsync(cancellationToken);
        try
        {
            if (_initialized)
                return;

            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                PRAGMA journal_mode = WAL;
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS market_candles (
                    market TEXT NOT NULL,
                    symbol TEXT NOT NULL,
                    interval TEXT NOT NULL,
                    open_time_ticks INTEGER NOT NULL,
                    open_price TEXT NOT NULL,
                    high_price TEXT NOT NULL,
                    low_price TEXT NOT NULL,
                    close_price TEXT NOT NULL,
                    volume TEXT NOT NULL,
                    PRIMARY KEY (market, symbol, interval, open_time_ticks)
                );

                CREATE INDEX IF NOT EXISTS ix_market_candles_series
                    ON market_candles (market, symbol, interval, open_time_ticks DESC);

                CREATE TABLE IF NOT EXISTS application_events (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    event_type TEXT NOT NULL,
                    occurred_at_ticks INTEGER NOT NULL,
                    details TEXT NULL
                );

                CREATE INDEX IF NOT EXISTS ix_application_events_time
                    ON application_events (occurred_at_ticks DESC);
                """;
            await command.ExecuteNonQueryAsync(cancellationToken);
            _initialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    public async Task SaveCandlesAsync(
        string market,
        string symbol,
        string interval,
        IEnumerable<MarketCandle> candles,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(market);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(interval);
        ArgumentNullException.ThrowIfNull(candles);

        var batch = candles.ToArray();
        if (batch.Any(candle => !candle.IsValid))
            throw new ArgumentException("Пакет содержит некорректную OHLCV-свечу.", nameof(candles));

        if (batch.Length == 0)
            return;

        await InitializeAsync(cancellationToken);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        using var transaction = connection.BeginTransaction();

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO market_candles
                (market, symbol, interval, open_time_ticks, open_price,
                 high_price, low_price, close_price, volume)
            VALUES
                ($market, $symbol, $interval, $openTime, $open, $high, $low, $close, $volume)
            ON CONFLICT (market, symbol, interval, open_time_ticks) DO UPDATE SET
                open_price = excluded.open_price,
                high_price = excluded.high_price,
                low_price = excluded.low_price,
                close_price = excluded.close_price,
                volume = excluded.volume;
            """;

        var marketParameter = command.Parameters.Add("$market", SqliteType.Text);
        var symbolParameter = command.Parameters.Add("$symbol", SqliteType.Text);
        var intervalParameter = command.Parameters.Add("$interval", SqliteType.Text);
        var timeParameter = command.Parameters.Add("$openTime", SqliteType.Integer);
        var openParameter = command.Parameters.Add("$open", SqliteType.Text);
        var highParameter = command.Parameters.Add("$high", SqliteType.Text);
        var lowParameter = command.Parameters.Add("$low", SqliteType.Text);
        var closeParameter = command.Parameters.Add("$close", SqliteType.Text);
        var volumeParameter = command.Parameters.Add("$volume", SqliteType.Text);

        marketParameter.Value = market.Trim();
        symbolParameter.Value = symbol.Trim().ToUpperInvariant();
        intervalParameter.Value = interval.Trim();

        foreach (var candle in batch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            timeParameter.Value = candle.OpenTime.UtcDateTime.Ticks;
            openParameter.Value = Format(candle.Open);
            highParameter.Value = Format(candle.High);
            lowParameter.Value = Format(candle.Low);
            closeParameter.Value = Format(candle.Close);
            volumeParameter.Value = Format(candle.Volume);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        transaction.Commit();
    }

    public async Task<IReadOnlyList<MarketCandle>> GetCandlesAsync(
        string market,
        string symbol,
        string interval,
        int limit = 500,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(market);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(interval);
        if (limit is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(limit), "Лимит должен быть от 1 до 100000.");

        await InitializeAsync(cancellationToken);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT open_time_ticks, open_price, high_price, low_price, close_price, volume
            FROM (
                SELECT open_time_ticks, open_price, high_price, low_price, close_price, volume
                FROM market_candles
                WHERE market = $market AND symbol = $symbol AND interval = $interval
                ORDER BY open_time_ticks DESC
                LIMIT $limit
            )
            ORDER BY open_time_ticks ASC;
            """;
        command.Parameters.AddWithValue("$market", market.Trim());
        command.Parameters.AddWithValue("$symbol", symbol.Trim().ToUpperInvariant());
        command.Parameters.AddWithValue("$interval", interval.Trim());
        command.Parameters.AddWithValue("$limit", limit);

        var candles = new List<MarketCandle>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            candles.Add(new MarketCandle(
                new DateTimeOffset(reader.GetInt64(0), TimeSpan.Zero),
                Parse(reader.GetString(1)),
                Parse(reader.GetString(2)),
                Parse(reader.GetString(3)),
                Parse(reader.GetString(4)),
                Parse(reader.GetString(5))));
        }

        return candles;
    }

    public async Task<long> AppendEventAsync(
        string eventType,
        string? details = null,
        DateTimeOffset? occurredAt = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        if (eventType.Length > 128)
            throw new ArgumentOutOfRangeException(nameof(eventType), "Тип события слишком длинный.");
        if (details?.Length > 4_000)
            throw new ArgumentOutOfRangeException(nameof(details), "Описание события слишком длинное.");

        await InitializeAsync(cancellationToken);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO application_events (event_type, occurred_at_ticks, details)
            VALUES ($eventType, $occurredAt, $details);
            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue("$eventType", eventType.Trim());
        command.Parameters.AddWithValue(
            "$occurredAt", (occurredAt ?? DateTimeOffset.UtcNow).UtcDateTime.Ticks);
        command.Parameters.AddWithValue("$details", (object?)details ?? DBNull.Value);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }

    public async Task<IReadOnlyList<StoredMarketEvent>> GetRecentEventsAsync(
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 10_000)
            throw new ArgumentOutOfRangeException(nameof(limit), "Лимит должен быть от 1 до 10000.");

        await InitializeAsync(cancellationToken);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, event_type, occurred_at_ticks, details
            FROM application_events
            ORDER BY occurred_at_ticks DESC, id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        var events = new List<StoredMarketEvent>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            events.Add(new StoredMarketEvent(
                reader.GetInt64(0),
                reader.GetString(1),
                new DateTimeOffset(reader.GetInt64(2), TimeSpan.Zero),
                reader.IsDBNull(3) ? null : reader.GetString(3)));
        }

        return events;
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static string Format(decimal value) =>
        value.ToString(CultureInfo.InvariantCulture);

    private static decimal Parse(string value) =>
        decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            _disposed = true;
            _initializationLock.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
