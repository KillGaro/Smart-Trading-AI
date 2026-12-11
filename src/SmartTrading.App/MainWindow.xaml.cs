using System.Windows;

namespace SmartTrading;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show(
            "Подключение Binance будет добавлено следующим этапом.\n\nНе вставляйте API-ключи в чат или исходный код.",
            "Smart Trading AI",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }
}
