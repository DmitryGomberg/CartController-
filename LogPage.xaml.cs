using System.Diagnostics;
using System.Globalization;
using System.Text;
using PlkControl.Constants;
using PlkControl.Services;

namespace PlkControl;

public partial class LogPage : ContentPage
{
    public LogPage()
    {
        InitializeComponent();
        // Единый источник адреса — ClickHouseSettings (тот же, что использует логгер и остальные экраны)
        UrlEntry.Text = ClickHouseSettings.Url;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        UrlEntry.Text = ClickHouseSettings.Url;
        AppLog.Changed += OnLogChanged;
        Refresh();
    }

    protected override void OnDisappearing()
    {
        AppLog.Changed -= OnLogChanged;
        base.OnDisappearing();
    }

    private void OnLogChanged() => MainThread.BeginInvokeOnMainThread(Refresh);

    private void Refresh()
    {
        StatsLabel.Text = $"В очередь: {AppLog.Enqueued}   Отправлено: {AppLog.Sent}   Ошибок: {AppLog.Failed}";
        var text = AppLog.GetText();
        LogLabel.Text = string.IsNullOrEmpty(text) ? "(журнал пуст)" : text;
    }

    private async void OnCopyClicked(object? sender, EventArgs e)
    {
        await Clipboard.Default.SetTextAsync(AppLog.GetText());
        await DisplayAlert("Логи", "Журнал скопирован в буфер обмена", "OK");
    }

    private void OnClearClicked(object? sender, EventArgs e) => AppLog.Clear();

    /// <summary>
    /// Проверка прямо из приложения: ping, SELECT 1 и тестовая вставка.
    /// Если здесь всё OK, а события не уходят — проблема в самом логгере/настройках.
    /// </summary>
    private async void OnTestClicked(object? sender, EventArgs e)
    {
        var url = (UrlEntry.Text ?? "").Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(url))
        {
            await DisplayAlert("Логи", "Введите адрес ClickHouse", "OK");
            return;
        }

        // Сохраняем в общие настройки, чтобы адрес применился во всём приложении
        ClickHouseSettings.Url = url;

        var db = ClickHouseSettings.Database;
        var table = ClickHouseSettings.Table;

        AppLog.Info($"=== Проверка соединения: {url} (БД {db}, таблица {table}, enabled={ClickHouseSettings.Enabled}) ===");

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        await Step("GET /ping", () => http.GetAsync($"{url}/ping"));
        await Step("SELECT 1", () => http.GetAsync($"{url}/?query=SELECT+1"));

        var now = DateTime.UtcNow;
        var json = "{\"EventDate\":\"" + now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\"," +
                   "\"EventDateTime\":\"" + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\"," +
                   "\"CartId\":1,\"LineId\":1,\"Mode\":\"Hand\",\"EventType\":\"settings\",\"Zone\":\"\"," +
                   "\"ReverseState\":false,\"WeightKg\":0,\"Overload\":false,\"ErrorMessage\":\"\"," +
                   "\"Host\":\"log-page-test\",\"UserOrLineId\":\"log-page-test\"}\n";

        await Step("INSERT тестовой строки", () =>
        {
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            return http.PostAsync(
                $"{url}/?database={db}&date_time_input_format=best_effort&query=INSERT+INTO+{table}+FORMAT+JSONEachRow",
                content);
        });

        AppLog.Info("=== Проверка завершена. Адрес в логгере применится после перезапуска приложения ===");
    }

    private static async Task Step(string name, Func<Task<HttpResponseMessage>> action)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var response = await action();
            var body = (await response.Content.ReadAsStringAsync()).Trim();
            if (body.Length > 200) body = body[..200] + "…";

            if (response.IsSuccessStatusCode)
                AppLog.Info($"{name}: OK {(int)response.StatusCode} за {sw.ElapsedMilliseconds} мс. Ответ: {body}");
            else
                AppLog.Error($"{name}: ОШИБКА {(int)response.StatusCode}. Ответ: {body}");
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException != null ? $" | причина: {ex.InnerException.Message}" : "";
            AppLog.Error($"{name}: {ex.GetType().Name}: {ex.Message}{inner}");
        }
    }
}
