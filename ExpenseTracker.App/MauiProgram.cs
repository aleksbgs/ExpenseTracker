using System.Net.Security;
using ExpenseTracker.App.Services;
using ExpenseTracker.App.ViewModels;
using Microsoft.Maui.Storage;

namespace ExpenseTracker.App;

public static class MauiProgram
{
    private const string SyncProtocolPreferenceKey = "expense_tracker_sync_protocol";

    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<ILocalExpenseStore, FileLocalExpenseStore>();
        builder.Services.AddSingleton<RestSyncClient>(_ => new RestSyncClient(CreateRestHttpClient()));
        builder.Services.AddSingleton<GrpcSyncClient>();
        builder.Services.AddSingleton<ISyncClient>(sp =>
        {
            var useGrpc = Preferences.Get(SyncProtocolPreferenceKey, false);
            return useGrpc
                ? sp.GetRequiredService<GrpcSyncClient>()
                : sp.GetRequiredService<RestSyncClient>();
        });
        builder.Services.AddSingleton<ExpenseRepository>();
        builder.Services.AddSingleton<MainPageViewModel>();
        builder.Services.AddSingleton<MainPage>();

        return builder.Build();
    }

    private static HttpClient CreateRestHttpClient()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (message, _, _, errors) =>
            {
                if (errors == SslPolicyErrors.None)
                {
                    return true;
                }

                var host = message?.RequestUri?.Host ?? string.Empty;
                return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                       || host == "127.0.0.1"
                       || host == "10.0.2.2";
            }
        };

        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
    }
}
