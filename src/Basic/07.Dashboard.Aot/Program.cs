using System.Diagnostics;
using WJb;
using WJb.UI;

public readonly record struct OrderWebhookJob(int OrderId, string Customer);

internal static class Program
{
    private static async Task Main(string[] args)
    {
        var startTs = Stopwatch.GetTimestamp();

        var builder = WebApplication.CreateSlimBuilder(args);
        builder.WebHost.UseUrls("http://127.0.0.1:5080");

        var app = builder.Build();

        await using var wjbHost = WJbHost.Create(wjb =>
        {
            // 1. Recurring scheduled job (can be manually triggered from the dashboard UI)
            wjb.Schedule(async (CancellationToken ct) =>
            {
                await Task.Delay(40, ct);
                return ActionResult.Success();
            })
            .EverySeconds(5);

            // 2. Payload-mapped job processed in background
            wjb.Map<OrderWebhookJob>(async (OrderWebhookJob job, CancellationToken ct) =>
            {
                await Task.Delay(25, ct);
                return ActionResult.Success();
            });
        });

        await wjbHost.StartAsync();

        // Mount lightweight Native AOT dashboard UI + JSON status endpoints
        app.MapWJbDashboard(wjbHost, "/wjb");
        app.MapGet("/", static context =>
        {
            context.Response.Redirect("/wjb");
            return Task.CompletedTask;
        });

        // Enqueue initial background payloads so dashboard metrics are populated immediately
        for (var i = 1001; i <= 1015; i++)
        {
            await wjbHost.EnqueueAsync(new OrderWebhookJob(i, $"Customer-{i}"));
        }

        var bootMs = Stopwatch.GetElapsedTime(startTs).TotalMilliseconds;
        Console.WriteLine($"=== WJb v2 Native AOT Dashboard Demo (booted in {bootMs:F2} ms) ===");
        Console.WriteLine("Dashboard UI : http://127.0.0");
        Console.WriteLine("JSON Status  : http://127.0.0");
        Console.WriteLine("Press Ctrl+C to stop...");

        await app.RunAsync();
        await wjbHost.StopAsync();
    }
}
