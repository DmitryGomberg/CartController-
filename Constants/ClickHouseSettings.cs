namespace PlkControl.Constants;

public static class ClickHouseSettings
{
    private const string DefaultUrl = "http://10.0.2.2:8123";
    private const string DefaultDatabase = "plk_control";
    private const string DefaultTable = "plk_cart_events";

    public static string Url
    {
        get => Preferences.Get("ch_url", DefaultUrl);
        set => Preferences.Set("ch_url", value);
    }

    public static string Database
    {
        get => Preferences.Get("ch_db", DefaultDatabase);
        set => Preferences.Set("ch_db", value);
    }

    public static string Table
    {
        get => Preferences.Get("ch_table", DefaultTable);
        set => Preferences.Set("ch_table", value);
    }

    public static bool Enabled
    {
        get => Preferences.Get("ch_enabled", true);
        set => Preferences.Set("ch_enabled", value);
    }
}
