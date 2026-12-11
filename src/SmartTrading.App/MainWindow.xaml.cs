using System.Collections.ObjectModel;
using System.Net.Http;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using SmartTrading.MarketData;
using SmartTrading.Security;

namespace SmartTrading;

public partial class MainWindow : Window
{
    private readonly DzengiMarketDataClient _dzengiClient = new();
    private readonly BinanceSpotMarketDataClient _marketClient = new();
    private readonly BinanceUsdMarginedFuturesMarketDataClient _futuresClient = new();
    private readonly ObservableCollection<SpotTicker24h> _tickers = [];
    private readonly ICollectionView _tickerView;
    private bool _isRefreshing;

    public MainWindow()
    {
        InitializeComponent();
        _tickerView = CollectionViewSource.GetDefaultView(_tickers);
        _tickerView.Filter = FilterTicker;
        MarketGrid.ItemsSource = _tickerView;
        UpdateDzengiCredentialStatus();
    }

    private bool FilterTicker(object item)
    {
        if (item is not SpotTicker24h ticker)
            return false;

        var query = TickerSearchBox?.Text?.Trim();
        return string.IsNullOrEmpty(query)
            || ticker.Symbol.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void TickerSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _tickerView.Refresh();
        UpdateTickerCount();
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        SetRefreshState(true);

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var marketIndex = MarketTypeSelector.SelectedIndex;
            SpotTicker24h[] rows;
            string marketName;

            if (marketIndex == 0)
            {
                var tickers = await _dzengiClient.GetTickersAsync(timeout.Token);
                rows = tickers.Select(x => new SpotTicker24h(
                    x.Symbol, x.LastPrice, x.PriceChangePercent, x.QuoteVolume, x.HighPrice, x.LowPrice))
                    .ToArray();
                marketName = "Dzengi · криптовалюты и токены";
            }
            else if (marketIndex == 2)
            {
                var symbolsTask = _futuresClient.GetTradingSymbolsAsync(timeout.Token);
                var tickersTask = _futuresClient.Get24hTickersAsync(timeout.Token);
                await Task.WhenAll(symbolsTask, tickersTask);

                var activeSymbols = symbolsTask.Result
                    .Select(x => x.Symbol)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                rows = tickersTask.Result
                    .Where(x => activeSymbols.Contains(x.Symbol))
                    .Select(x => new SpotTicker24h(x.Symbol, x.LastPrice, x.PriceChangePercent,
                        x.QuoteVolume, x.HighPrice, x.LowPrice))
                    .OrderByDescending(x => x.QuoteVolume)
                    .ToArray();
                marketName = "Binance USDⓈ-M Futures";
            }
            else
            {
                var symbolsTask = _marketClient.GetTradingSymbolsAsync(timeout.Token);
                var tickersTask = _marketClient.Get24hTickersAsync(timeout.Token);
                await Task.WhenAll(symbolsTask, tickersTask);

                var activeSymbols = symbolsTask.Result
                    .Where(x => string.Equals(x.QuoteAsset, "USDT", StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.Symbol)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                rows = tickersTask.Result
                    .Where(x => activeSymbols.Contains(x.Symbol))
                    .OrderByDescending(x => x.QuoteVolume)
                    .ToArray();
                marketName = "Binance Spot";
            }

            _tickers.Clear();
            foreach (var ticker in rows)
                _tickers.Add(ticker);

            _tickerView.Refresh();
            MarketSummaryText.Text = $"{rows.Length:N0} инструментов";
            MarketStatusText.Text = $"Обновлено: {DateTime.Now:HH:mm:ss} · {marketName}";
            ApplicationStatusText.Text = "СОСТОЯНИЕ: РЫНОЧНЫЕ ДАННЫЕ ПОЛУЧЕНЫ";
            UpdateTickerCount();
        }
        catch (OperationCanceledException)
        {
            MarketStatusText.Text = "Превышено время ожидания ответа биржи. Попробуйте ещё раз.";
            ApplicationStatusText.Text = "СОСТОЯНИЕ: ТАЙМАУТ ПОДКЛЮЧЕНИЯ";
        }
        catch (HttpRequestException ex)
        {
            MarketStatusText.Text = $"Ошибка сети или API биржи: {ex.Message}";
            ApplicationStatusText.Text = "СОСТОЯНИЕ: ОШИБКА ПОЛУЧЕНИЯ ДАННЫХ";
        }
        catch (Exception ex)
        {
            MarketStatusText.Text = $"Не удалось обновить рынок: {ex.Message}";
            ApplicationStatusText.Text = "СОСТОЯНИЕ: ОШИБКА";
        }
        finally
        {
            _isRefreshing = false;
            SetRefreshState(false);
        }
    }

    private void SetRefreshState(bool isRefreshing)
    {
        MarketStatusText.Text = isRefreshing ? "Загрузка списка инструментов и котировок…" : MarketStatusText.Text;
        ApplicationStatusText.Text = isRefreshing ? "СОСТОЯНИЕ: ЗАГРУЗКА РЫНКА" : ApplicationStatusText.Text;
        Mouse.OverrideCursor = isRefreshing ? Cursors.Wait : null;
    }

    private void UpdateTickerCount()
    {
        TickerCountText.Text = $"{_tickerView.Cast<object>().Count():N0} из {_tickers.Count:N0} инструментов";
    }

    private void UpdateDzengiCredentialStatus()
    {
        DzengiCredentialStatusText.Text = DzengiCredentialStore.Exists
            ? "Защищённый API-ключ сохранён локально. Проверка API ещё не выполнялась."
            : "API-ключ не сохранён на этом компьютере.";
    }

    private void SaveDzengiCredentials_Click(object sender, RoutedEventArgs e)
    {
        var apiKey = DzengiApiKeyBox.Text.Trim();
        var apiSecret = DzengiApiSecretBox.Password;

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
        {
            MessageBox.Show("Введите и API Key, и API Secret.", "Dzengi",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            DzengiCredentialStore.Save(apiKey, apiSecret);
            DzengiApiKeyBox.Clear();
            DzengiApiSecretBox.Clear();
            UpdateDzengiCredentialStatus();
            MessageBox.Show("Ключи зашифрованы и сохранены на этом компьютере.",
                "Dzengi", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception)
        {
            MessageBox.Show("Не удалось сохранить ключи. Проверьте, что приложение запущено в Windows под обычной учётной записью.",
                "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteDzengiCredentials_Click(object sender, RoutedEventArgs e)
    {
        if (!DzengiCredentialStore.Exists)
        {
            UpdateDzengiCredentialStatus();
            return;
        }

        var answer = MessageBox.Show("Удалить сохранённые API Key и Secret с этого компьютера?",
            "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
            return;

        try
        {
            DzengiCredentialStore.Delete();
            DzengiApiKeyBox.Clear();
            DzengiApiSecretBox.Clear();
            UpdateDzengiCredentialStatus();
        }
        catch (Exception)
        {
            MessageBox.Show("Не удалось удалить локально сохранённые данные.",
                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _dzengiClient.Dispose();
        _marketClient.Dispose();
        _futuresClient.Dispose();
        base.OnClosed(e);
    }
}
