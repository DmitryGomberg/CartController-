using PlkControl.Constants;
using PlkControl.Services;

namespace PlkControl;

public partial class MainPage : ContentPage
{
    private readonly PlkService _plkService;
    private bool _joystickLocked;
    private bool _autoReconnect = true;
    private CancellationTokenSource? _reconnectCts;

    public MainPage(PlkService plkService)
    {
        InitializeComponent();
        _plkService = plkService;
        _plkService.ConnectionStatusChanged += OnConnectionStatusChanged;
        _plkService.ReverseStateChanged += OnReverseStateChanged;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        IpLabel.Text = ModbusConnectionSettings.Host;
        await TryConnectAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _autoReconnect = false;
        _reconnectCts?.Cancel();
        _plkService.Disconnect();
    }

    private async Task TryConnectAsync()
    {
        try { await _plkService.ConnectAsync(); }
        catch (Exception ex)
        { System.Diagnostics.Debug.WriteLine($"Ошибка подключения к ПЛК: {ex.Message}"); }
    }

    private void StartAutoReconnect()
    {
        _reconnectCts?.Cancel();
        _reconnectCts = new CancellationTokenSource();
        var ct = _reconnectCts.Token;

        _ = Task.Run(async () =>
        {
            while (_autoReconnect && !ct.IsCancellationRequested)
            {
                await Task.Delay(3000, ct);
                if (ct.IsCancellationRequested) break;
                if (_plkService.Status == ConnectionStatus.Connected) break;

                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    AutoConnectLabel.IsVisible = true;
                    StatusText.Text = "Переподключение...";
                    StatusIndicator.Fill = Color.FromArgb("#E0A83F");
                });

                await TryConnectAsync();
            }
        }, ct);
    }

    private async void OnSettingsClicked(object? sender, EventArgs e)
    {
        _autoReconnect = false;
        _reconnectCts?.Cancel();
        await Navigation.PushAsync(new SettingsPage());
    }

    private async void OnJoystickZoneChanged(JoystickZone zone)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            JoystickLogLabel.Text = zone switch
            {
                JoystickZone.None => "Зона: —",
                JoystickZone.Up => "Зона: Вперёд",
                JoystickZone.NorthEast => "Зона: Вправо (полн.)",
                JoystickZone.NorthRightSlow => "Зона: Вправо (мал.)",
                JoystickZone.NorthLeftSlow => "Зона: Влево (мал.)",
                JoystickZone.NorthWest => "Зона: Влево (полн.)",
                JoystickZone.East => "Зона: Восток",
                JoystickZone.West => "Зона: Запад",
                _ => $"Зона: {zone}",
            };
        });

        if (_joystickLocked) return;
        try { await _plkService.SetZoneAsync(zone); }
        catch (Exception ex)
        { System.Diagnostics.Debug.WriteLine($"Ошибка записи в ПЛК: {ex.Message}"); }
    }

    private async void OnReverseClicked(object? sender, EventArgs e)
    {
        try { await _plkService.ToggleReverseAsync(); }
        catch (Exception ex)
        { System.Diagnostics.Debug.WriteLine($"Ошибка переключения реверса: {ex.Message}"); }
    }

    private async void OnConnectClicked(object? sender, EventArgs e)
    {
        _autoReconnect = true;
        IpLabel.Text = ModbusConnectionSettings.Host;
        await TryConnectAsync();
    }

    private void OnStopClicked(object? sender, EventArgs e)
    {
        _autoReconnect = false;
        _reconnectCts?.Cancel();
        _plkService.Disconnect();
    }

    private void OnConnectionStatusChanged(ConnectionStatus status)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            switch (status)
            {
                case ConnectionStatus.Connected:
                    AutoConnectLabel.IsVisible = false;
                    StatusIndicator.Fill = Color.FromArgb("#3FBE6E");
                    StatusText.Text = "Подключено";
                    ConnectButton.IsEnabled = true;
                    _joystickLocked = false;
                    _reconnectCts?.Cancel();
                    break;

                case ConnectionStatus.Connecting:
                    AutoConnectLabel.IsVisible = true;
                    StatusIndicator.Fill = Color.FromArgb("#E0A83F");
                    StatusText.Text = "Подключение...";
                    ConnectButton.IsEnabled = false;
                    _joystickLocked = true;
                    break;

                case ConnectionStatus.Error:
                    AutoConnectLabel.IsVisible = false;
                    StatusIndicator.Fill = Color.FromArgb("#E0524F");
                    StatusText.Text = "Ошибка связи";
                    ConnectButton.IsEnabled = true;
                    _joystickLocked = true;
                    if (_autoReconnect)
                        StartAutoReconnect();
                    break;

                case ConnectionStatus.Disconnected:
                    AutoConnectLabel.IsVisible = false;
                    StatusIndicator.Fill = Color.FromArgb("#E0524F");
                    StatusText.Text = "Не подключено";
                    ConnectButton.IsEnabled = true;
                    _joystickLocked = true;
                    if (_autoReconnect)
                        StartAutoReconnect();
                    break;
            }
        });
    }

    private void OnReverseStateChanged(bool isActive)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ReverseStatusLabel.Text = isActive ? "Реверс" : "Норм.";
            ReverseButton.BackgroundColor = isActive ? Color.FromArgb("#3FBE6E") : Color.FromArgb("#2C2D33");
        });
    }
}
