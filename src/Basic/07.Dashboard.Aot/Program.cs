using System.Diagnostics;
using System.Net;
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

        // Registers IWJbHost, IWJbClient, automatic DI resolution, and managed IHostedService lifecycle
        builder.Services.AddWJb(wjb =>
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

        var app = builder.Build();

        // Mount Native AOT Admin Dashboard UI + JSON Admin API endpoints (resolves IWJbHost from DI)
        app.MapWJbDashboard("/wjb");

        app.MapGet("/", static context =>
        {
            context.Response.Redirect("/wjb");
            return Task.CompletedTask;
        });

        // Resolve IWJbClient from DI to enqueue initial demo payloads
        var jobs = app.Services.GetRequiredService<IWJbClient>();
        for (var i = 1001; i <= 1015; i++)
        {
            await jobs.EnqueueAsync(new OrderWebhookJob(i, $"Customer-{i}"));
        }

        await jobs.EnqueueAsync(new OrderWebhookJob(9001, "VIP-Client-A", SimulateFailure: true));
        await jobs.EnqueueAsync(new OrderWebhookJob(9002, "VIP-Client-B", SimulateFailure: true));

        var bootMs = Stopwatch.GetElapsedTime(startTs).TotalMilliseconds;
        var baseUrl = "http://127.0.0.1" + ":5080";

        Console.WriteLine($"=== WJb v2 Native AOT Admin Dashboard Demo (booted in {bootMs:F2} ms) ===");
        Console.WriteLine($"Admin Dashboard : {baseUrl}/wjb");
        Console.WriteLine($"JSON Status     : {baseUrl}/wjb/api/status");
        Console.WriteLine($"DLQ Failed API  : {baseUrl}/wjb/api/admin/failed");
        Console.WriteLine("Press Ctrl+C to stop...");

        await app.RunAsync();
    }
}
