using PlkControl.Constants;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace PlkControl;

public partial class LogsPage : ContentPage
{
    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

    public class LogEntry
    {
        public DateTime EventDateTime { get; set; }
        public string EventType { get; set; } = "";
        public string Zone { get; set; } = "";
        public float WeightKg { get; set; }
        public string Mode { get; set; } = "";
        public bool Overload { get; set; }
        public string ErrorMessage { get; set; } = "";
        public string Host { get; set; } = "";
        public string UserOrLineId { get; set; } = "";

        public string TypeColor => EventType switch
        {
            "connect" => "#3FBE6E",
            "disconnect" => "#E0524F",
            "error" => "#E0524F",
            "weight" => Overload ? "#E0524F" : "#E0A83F",
            "zone" => "#2BC7B0",
            "reverse" => "#8A8B90",
            _ => "#6E6F75"
        };

        public string DisplayText => EventType switch
        {
            "connect" => $"Подключение ({Host})",
            "disconnect" => $"Отключение",
            "error" => $"Ошибка: {ErrorMessage}",
            "weight" => $"Вес: {WeightKg:F1} кг{(Overload ? " ⚠ ПЕРЕГРУЗ" : "")}",
            "zone" => $"Зона: {Zone}",
            "reverse" => $"Реверс: {(Zone == "True" ? "ВКЛ" : "ВЫКЛ")}",
            _ => EventType
        };
    }

    public LogsPage()
    {
        InitializeComponent();
        LoadSettings();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshLogsAsync();
    }

    private void LoadSettings()
    {
        UrlEntry.Text = ClickHouseSettings.Url;
    }

    private void OnBackClicked(object? sender, EventArgs e) => Navigation.PopAsync();

    private async void OnRefreshClicked(object? sender, EventArgs e)
    {
        await RefreshLogsAsync();
    }

    private async Task RefreshLogsAsync()
    {
        SetLoading(true);
        HideAll();

        try
        {
            var url = UrlEntry.Text?.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                ShowError("URL ClickHouse не указан");
                return;
            }

            if (!int.TryParse(LimitEntry.Text, out var limit) || limit <= 0)
                limit = 50;

            var query = $"SELECT EventDateTime, EventType, Zone, WeightKg, Mode, Overload, ErrorMessage, Host, UserOrLineId FROM plk_control.plk_cart_events ORDER BY EventDateTime DESC LIMIT {limit}";
            var fullUrl = $"{url.TrimEnd('/')}/?query={Uri.EscapeDataString(query)}&default_format=JSONEachRow";

            var response = await _httpClient.GetAsync(fullUrl);
            if (!response.IsSuccessStatusCode)
            {
                ShowError($"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                return;
            }

            var json = await response.Content.ReadAsStringAsync();
            var lines = json.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var logs = new ObservableCollection<LogEntry>();

            foreach (var line in lines)
            {
                try
                {
                    var entry = JsonSerializer.Deserialize<LogEntry>(line);
                    if (entry != null) logs.Add(entry);
                }
                catch { }
            }

            if (logs.Count > 0)
            {
                LogsCollection.ItemsSource = logs;
                StatsLabel.Text = $"Всего записей: {logs.Count} | Последнее: {logs[0].EventDateTime:yyyy-MM-dd HH:mm:ss}";
                StatsBorder.IsVisible = true;
                LogsBorder.IsVisible = true;
            }
            else
            {
                ShowError("Логи пусты");
            }
        }
        catch (Exception ex)
        {
            ShowError($"Ошибка: {ex.Message}");
        }
        finally
        {
            SetLoading(false);
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorBorder.IsVisible = true;
    }

    private void HideAll()
    {
        StatsBorder.IsVisible = false;
        LogsBorder.IsVisible = false;
        ErrorBorder.IsVisible = false;
    }

    private void SetLoading(bool loading)
    {
        LoadingIndicator.IsVisible = loading;
        LoadingIndicator.IsRunning = loading;
        RefreshButton.IsEnabled = !loading;
    }
}