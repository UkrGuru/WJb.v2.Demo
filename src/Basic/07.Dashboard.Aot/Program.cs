using System.Diagnostics;
using WJb;
using WJb.UI;

public readonly record struct OrderWebhookJob(int OrderId, string Customer, bool SimulateFailure = false);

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
            // wjb.UseMemoryStorage();

            // 1. Recurring scheduled job (supports Pause / Resume / Trigger from Admin UI)
            wjb.Schedule(async (CancellationToken ct) =>
            {
                await Task.Delay(40, ct);
                return ActionResult.Success();
            })
            .EverySeconds(5);

            // 2. Payload-mapped job with retry & Dead-Letter Queue (DLQ) support
            wjb.Map<OrderWebhookJob>(async (OrderWebhookJob job, CancellationToken ct) =>
            {
                await Task.Delay(25, ct);

                if (job.SimulateFailure)
                    return ActionResult.Failure($"Webhook endpoint returned 503 for Order #{job.OrderId}", "HTTP_503");

                return ActionResult.Success();
            });
        });

        await wjbHost.StartAsync();

        // Mount Native AOT Admin Dashboard UI + JSON Admin API endpoints
        app.MapWJbDashboard(wjbHost, "/wjb");
        app.MapGet("/", static context =>
        {
            context.Response.Redirect("/wjb");
            return Task.CompletedTask;
        });

        // Enqueue successful payloads + 2 failing payloads to populate Live Metrics & DLQ immediately
        for (var i = 1001; i <= 1015; i++)
        {
            await wjbHost.EnqueueAsync(new OrderWebhookJob(i, $"Customer-{i}"));
        }

        await wjbHost.EnqueueAsync(new OrderWebhookJob(9001, "VIP-Client-A", SimulateFailure: true));
        await wjbHost.EnqueueAsync(new OrderWebhookJob(9002, "VIP-Client-B", SimulateFailure: true));

        var bootMs = Stopwatch.GetElapsedTime(startTs).TotalMilliseconds;
        var baseUrl = "http://127.0.0.1" + ":5080";

        Console.WriteLine($"=== WJb v2 Native AOT Admin Dashboard Demo (booted in {bootMs:F2} ms) ===");
        Console.WriteLine($"Admin Dashboard : {baseUrl}/wjb");
        Console.WriteLine($"JSON Status     : {baseUrl}/wjb/api/status");
        Console.WriteLine($"DLQ Failed API  : {baseUrl}/wjb/api/admin/failed");
        Console.WriteLine("Press Ctrl+C to stop...");

        await app.RunAsync();
        await wjbHost.StopAsync();
    }
}
