namespace PlkControl.Services;

public interface IEventLogger
{
    Task LogAsync(PlkEvent @event);
}
