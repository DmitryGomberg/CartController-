using Microsoft.Extensions.Logging;
using PlkControl.Services;

namespace PlkControl;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                // fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        // PlkService — синглтон на всё время жизни приложения:
        // держит одно Modbus TCP соединение, состояние реверса и watchdog связи.
        builder.Services.AddSingleton<PlkService>();

        // MainPage создаётся через DI (нужен конструктор с PlkService).
        builder.Services.AddTransient<MainPage>();

        // SettingsPage для конфигурации параметров.
        builder.Services.AddTransient<SettingsPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
