using System.Diagnostics;
using System.Net.Sockets;

namespace Bridgeway.Web.Services.Chat;

/// <summary>
/// Development only: when the app starts, runs the local model's start script (LocalLlm:StartScript) unless something
/// is already listening on the LocalLlm:BaseUrl port. The model server runs in its own hidden window and keeps running
/// after the app stops, so restarting the app does not reload the model.
/// </summary>
internal sealed class LocalLlmLauncher(IConfiguration configuration, ILogger<LocalLlmLauncher> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = configuration.GetSection("LocalLlm");
        var script = settings["StartScript"];
        if (!settings.GetValue<bool>("Enabled") || string.IsNullOrWhiteSpace(script) ||
            !Uri.TryCreate(settings["BaseUrl"], UriKind.Absolute, out var baseUrl) || !baseUrl.IsLoopback)
            return;

        if (await IsListeningAsync(baseUrl, cancellationToken))
        {
            logger.LogInformation("Local model server is already running on port {Port}.", baseUrl.Port);
            return;
        }
        if (!File.Exists(script))
        {
            logger.LogWarning("Local model start script {Script} was not found; chat stays unavailable.", script);
            return;
        }

        try
        {
            var start = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = true, // its own process, no pipes back to this app, so it outlives the app
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(script)!
            };
            foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", script })
                start.ArgumentList.Add(argument);
            Process.Start(start);
            logger.LogInformation("Started the local model server ({Script}). Chat works once the model has loaded.", script);
        }
        catch (Exception failure)
        {
            logger.LogWarning(failure, "Could not start the local model server ({Script}).", script);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static async Task<bool> IsListeningAsync(Uri baseUrl, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            await client.ConnectAsync(baseUrl.Host, baseUrl.Port, timeout.Token);
            return true;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return false;
        }
    }
}
