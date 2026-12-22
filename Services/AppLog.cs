using System.Diagnostics;

namespace PlkControl.Services;

/// <summary>
/// Простой журнал внутри приложения: хранит последние строки и счётчики,
/// чтобы их можно было показать на экране «Логи».
/// </summary>
public static class AppLog
{
    private const int MaxLines = 500;
    private static readonly object Sync = new();
    private static readonly List<string> Lines = new();

    private static int _enqueued;
    private static int _sent;
    private static int _failed;

    public static event Action? Changed;

    public static int Enqueued => _enqueued;
    public static int Sent => _sent;
    public static int Failed => _failed;

    public static void CountEnqueued() => Interlocked.Increment(ref _enqueued);
    public static void CountSent() => Interlocked.Increment(ref _sent);
    public static void CountFailed() => Interlocked.Increment(ref _failed);

    public static void Info(string message) => Add("INFO", message);
    public static void Error(string message) => Add("ERR ", message);

    private static void Add(string level, string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}";
        Debug.WriteLine($"[PlkLog] {line}");

        lock (Sync)
        {
            Lines.Add(line);
            if (Lines.Count > MaxLines)
                Lines.RemoveRange(0, Lines.Count - MaxLines);
        }

        try { Changed?.Invoke(); } catch { }
    }

    /// <summary>Журнал одним текстом, новые строки сверху.</summary>
    public static string GetText()
    {
        lock (Sync)
        {
            var copy = new List<string>(Lines);
            copy.Reverse();
            return string.Join("\n", copy);
        }
    }

    public static void Clear()
    {
        lock (Sync) Lines.Clear();
        try { Changed?.Invoke(); } catch { }
    }
}
