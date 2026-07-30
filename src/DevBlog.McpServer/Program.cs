using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DevBlog.McpServer;

public class Program
{
    // MCP istemcisi bu process'i hangi çalışma dizininden başlatırsa başlatsın doğru dosyayı
    // bulmak için AppContext.BaseDirectory (derlenmiş dll'in bulunduğu dizin) esas alınıyor;
    // Environment.CurrentDirectory'ye güvenilmiyor.
    public static readonly string SqliteDbPath = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "DevBlog.Api", "devblog.db"));

    public static async Task Main(string[] args)
    {
        var envPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".env");
        if (File.Exists(envPath))
        {
            DotNetEnv.Env.Load(envPath);
        }

        var builder = Host.CreateApplicationBuilder(args);

        builder.Logging.AddConsole(options =>
        {
            options.LogToStandardErrorThreshold = LogLevel.Trace;
        });

        builder.Services.AddHttpClient<VoyageAiClient>();

        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new()
                {
                    Name = "devblog-data",
                    Version = "1.0.0",
                };
            })
            .WithStdioServerTransport()
            .WithToolsFromAssembly()
            .WithResourcesFromAssembly();

        var host = builder.Build();
        await host.RunAsync();
    }
}
