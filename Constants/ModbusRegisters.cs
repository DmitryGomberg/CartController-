namespace PlkControl.Constants;

/// <summary>
/// Параметры подключения (значения по умолчанию хранятся здесь,
/// переопределяются через Preferences).
/// </summary>
public static class ModbusConnectionSettings
{
    private const string DefaultHost = "192.168.1.99";
    private const int DefaultPort = 502;
    private const int DefaultUnitId = 16;
    private const int DefaultRequestTimeoutMs = 500;
    private const int DefaultReversePollIntervalMs = 700;

    public static string Host
    {
        get => Preferences.Get("conn_host", DefaultHost);
        set => Preferences.Set("conn_host", value);
    }

    public static int Port
    {
        get => Preferences.Get("conn_port", DefaultPort);
        set => Preferences.Set("conn_port", value);
    }

    public static byte UnitId
    {
        get => (byte)Preferences.Get("conn_unitid", DefaultUnitId);
        set => Preferences.Set("conn_unitid", (int)value);
    }

    public static int RequestTimeoutMs
    {
        get => Preferences.Get("conn_timeout", DefaultRequestTimeoutMs);
        set => Preferences.Set("conn_timeout", value);
    }

    public static int ReversePollIntervalMs
    {
        get => Preferences.Get("conn_pollinterval", DefaultReversePollIntervalMs);
        set => Preferences.Set("conn_pollinterval", value);
    }
}

/// <summary>
/// Адреса регистров Modbus (значения по умолчанию, переопределяются через Preferences).
/// </summary>
public static class ModbusRegisters
{
    private const int DefaultLeft = 4096;
    private const int DefaultTurnLeft = 4097;
    private const int DefaultTurnRight = 4098;
    private const int DefaultReverse = 4099;
    private const int DefaultRight = 4100;
    private const int DefaultTurnRightSlow = 4101;
    private const int DefaultTurnLeftSlow = 4102;

    public static ushort Left
    {
        get => (ushort)Preferences.Get("reg_left", DefaultLeft);
        set => Preferences.Set("reg_left", (int)value);
    }

    public static ushort TurnLeft
    {
        get => (ushort)Preferences.Get("reg_turnleft", DefaultTurnLeft);
        set => Preferences.Set("reg_turnleft", (int)value);
    }

    public static ushort TurnRight
    {
        get => (ushort)Preferences.Get("reg_turnright", DefaultTurnRight);
        set => Preferences.Set("reg_turnright", (int)value);
    }

    public static ushort Reverse
    {
        get => (ushort)Preferences.Get("reg_reverse", DefaultReverse);
        set => Preferences.Set("reg_reverse", (int)value);
    }

    public static ushort Right
    {
        get => (ushort)Preferences.Get("reg_right", DefaultRight);
        set => Preferences.Set("reg_right", (int)value);
    }

    public static ushort TurnRightSlow
    {
        get => (ushort)Preferences.Get("reg_turnrightslow", DefaultTurnRightSlow);
        set => Preferences.Set("reg_turnrightslow", (int)value);
    }

    public static ushort TurnLeftSlow
    {
        get => (ushort)Preferences.Get("reg_turnleftslow", DefaultTurnLeftSlow);
        set => Preferences.Set("reg_turnleftslow", (int)value);
    }

    public const ushort ActiveValue = 1;
    public const ushort InactiveValue = 0;
}
