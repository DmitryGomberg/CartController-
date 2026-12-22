using PlkControl.Constants;

namespace PlkControl;

public partial class SettingsPage : ContentPage
{
    public SettingsPage()
    {
        InitializeComponent();
        LoadSettings();
    }

    private void LoadSettings()
    {
        HostEntry.Text = ModbusConnectionSettings.Host;
        PortEntry.Text = ModbusConnectionSettings.Port.ToString();
        UnitIdEntry.Text = ModbusConnectionSettings.UnitId.ToString();
        TimeoutEntry.Text = ModbusConnectionSettings.RequestTimeoutMs.ToString();

        LeftEntry.Text = ModbusRegisters.Left.ToString();
        TurnLeftEntry.Text = ModbusRegisters.TurnLeft.ToString();
        TurnRightEntry.Text = ModbusRegisters.TurnRight.ToString();
        TurnRightSlowEntry.Text = ModbusRegisters.TurnRightSlow.ToString();
        TurnLeftSlowEntry.Text = ModbusRegisters.TurnLeftSlow.ToString();
        RightEntry.Text = ModbusRegisters.Right.ToString();
        ReverseEntry.Text = ModbusRegisters.Reverse.ToString();

        ChUrlEntry.Text = ClickHouseSettings.Url;
        ChEnabledCheck.IsChecked = ClickHouseSettings.Enabled;
    }

    private void SaveSettings()
    {
        ModbusConnectionSettings.Host = HostEntry.Text?.Trim() ?? "192.168.1.99";
        ModbusConnectionSettings.Port = int.TryParse(PortEntry.Text, out var port) ? port : 502;
        ModbusConnectionSettings.UnitId = byte.TryParse(UnitIdEntry.Text, out var uid) ? uid : (byte)16;
        ModbusConnectionSettings.RequestTimeoutMs = int.TryParse(TimeoutEntry.Text, out var t) ? t : 500;

        ModbusRegisters.Left = ushort.TryParse(LeftEntry.Text, out var v) ? v : (ushort)4096;
        ModbusRegisters.TurnLeft = ushort.TryParse(TurnLeftEntry.Text, out v) ? v : (ushort)4097;
        ModbusRegisters.TurnRight = ushort.TryParse(TurnRightEntry.Text, out v) ? v : (ushort)4098;
        ModbusRegisters.TurnRightSlow = ushort.TryParse(TurnRightSlowEntry.Text, out v) ? v : (ushort)4101;
        ModbusRegisters.TurnLeftSlow = ushort.TryParse(TurnLeftSlowEntry.Text, out v) ? v : (ushort)4102;
        ModbusRegisters.Right = ushort.TryParse(RightEntry.Text, out v) ? v : (ushort)4100;
        ModbusRegisters.Reverse = ushort.TryParse(ReverseEntry.Text, out v) ? v : (ushort)4099;

        ClickHouseSettings.Url = ChUrlEntry.Text?.Trim() ?? "http://192.168.137.1:8123";
        ClickHouseSettings.Enabled = ChEnabledCheck.IsChecked;
    }

    private void OnBackClicked(object? sender, EventArgs e)
    {
        SaveSettings();
        Navigation.PopAsync();
    }

    private void OnResetClicked(object? sender, EventArgs e)
    {
        Preferences.Clear();
        LoadSettings();
    }
}
