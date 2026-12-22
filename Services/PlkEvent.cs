namespace PlkControl.Services;

public enum EventMode
{
    Hand,
    Auto
}

public enum EventType
{
    Connect,
    Disconnect,
    Zone,
    Reverse,
    Weight,
    Error,
    Settings
}

public class PlkEvent
{
    public DateTime EventDateTime { get; set; } = DateTime.UtcNow;
    public byte CartId { get; set; } = 1;
    public byte LineId { get; set; } = 1;
    public EventMode Mode { get; set; } = EventMode.Hand;
    public EventType EventType { get; set; }
    public string? Zone { get; set; }
    public bool ReverseState { get; set; }
    public float WeightKg { get; set; }
    public bool Overload { get; set; }
    public string? ErrorMessage { get; set; }
    public string? Host { get; set; }
    public string? UserOrLineId { get; set; }
}
