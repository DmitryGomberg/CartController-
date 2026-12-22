using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PlkControl.Services;

public class ClickHouseEventLogger : IEventLogger, IDisposable
{
    private const int MaxQueue = 10_000;

    private readonly HttpClient _httpClient;
    private readonly string _insertUrl;
    private readonly bool _enabled;
    private readonly ConcurrentQueue<PlkEvent> _pendingQueue = new();
    private readonly Task _processorTask;
    private readonly CancellationTokenSource _cts = new();

    // Имена полей = имена колонок в таблице (PascalCase, ClickHouse учитывает регистр)
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = null
    };

    public ClickHouseEventLogger(string url, string database, string table, bool enabled = true)
    {
        _enabled = enabled;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        _insertUrl = $"{url.TrimEnd('/')}/?database={database}" +
                     $"&date_time_input_format=best_effort" +
                     $"&query=INSERT+INTO+{table}+FORMAT+JSONEachRow";

        AppLog.Info($"Логгер создан. enabled={enabled}, url={_insertUrl}");

        _processorTask = Task.Run(() => ProcessQueueAsync(_cts.Token));
    }

    public Task LogAsync(PlkEvent @event)
    {
        if (!_enabled)
        {
            AppLog.Info($"LogAsync({@event.EventType}) ПРОПУЩЕН: логгер выключен (enabled=false)");
            return Task.CompletedTask;
        }

        if (_pendingQueue.Count >= MaxQueue)
        {
            AppLog.Error($"Очередь переполнена ({MaxQueue}), событие {@event.EventType} отброшено");
            return Task.CompletedTask;
        }

        _pendingQueue.Enqueue(@event);
        AppLog.CountEnqueued();
        AppLog.Info($"В очередь: {@event.EventType} (в очереди: {_pendingQueue.Count})");
        return Task.CompletedTask;
    }

    private async Task ProcessQueueAsync(CancellationToken ct)
    {
        AppLog.Info("Фоновая отправка запущена");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_pendingQueue.TryDequeue(out var evt))
                    await SendEventAsync(evt);
                else
                    await Task.Delay(200, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                // Раньше такая ошибка молча убивала фоновую задачу
                AppLog.Error($"Сбой в цикле отправки: {ex.GetType().Name}: {ex.Message}");
                await Task.Delay(1000);
            }
        }

        AppLog.Info("Фоновая отправка остановлена");
    }

    private async Task SendEventAsync(PlkEvent evt)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var utc = evt.EventDateTime.Kind == DateTimeKind.Local
                ? evt.EventDateTime.ToUniversalTime()
                : evt.EventDateTime;

            var row = new
            {
                EventDate = utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                EventDateTime = utc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                evt.CartId,
                evt.LineId,
                Mode = evt.Mode.ToString(),                              // 'Hand' | 'Auto'
                EventType = evt.EventType.ToString().ToLowerInvariant(), // 'connect', 'zone', ...
                Zone = evt.Zone ?? "",
                evt.ReverseState,
                evt.WeightKg,
                evt.Overload,
                ErrorMessage = evt.ErrorMessage ?? "",
                Host = evt.Host ?? "",
                UserOrLineId = evt.UserOrLineId ?? ""
            };

            var json = JsonSerializer.Serialize(row, _jsonOptions);
            using var content = new StringContent(json + "\n", Encoding.UTF8, "application/json");
            using var response = await _httpClient.PostAsync(_insertUrl, content);

            if (response.IsSuccessStatusCode)
            {
                AppLog.CountSent();
                AppLog.Info($"OK {(int)response.StatusCode}: {evt.EventType} отправлено за {sw.ElapsedMilliseconds} мс");
                return;
            }

            var body = await response.Content.ReadAsStringAsync();
            AppLog.CountFailed();
            AppLog.Error($"ClickHouse вернул {(int)response.StatusCode} на {evt.EventType}: {Trim(body)}");
            AppLog.Error($"Отправленный JSON: {json}");

            // 4xx — ошибка в данных/доступе, повтор не поможет, событие отбрасываем.
            // 5xx — сервер временно недоступен, пробуем ещё раз.
            if ((int)response.StatusCode >= 500)
            {
                _pendingQueue.Enqueue(evt);
                await Task.Delay(1000);
            }
        }
        catch (Exception ex)
        {
            AppLog.CountFailed();
            var inner = ex.InnerException != null ? $" | причина: {ex.InnerException.Message}" : "";
            AppLog.Error($"Не удалось отправить {evt.EventType}: {ex.GetType().Name}: {ex.Message}{inner}");
            _pendingQueue.Enqueue(evt);
            await Task.Delay(1000);
        }
    }

    private static string Trim(string s) => s.Length <= 300 ? s.Trim() : s[..300].Trim() + "…";

    public void Dispose()
    {
        _cts.Cancel();
        try { _processorTask.Wait(TimeSpan.FromSeconds(5)); } catch { }
        _httpClient.Dispose();
        _cts.Dispose();
    }
}
