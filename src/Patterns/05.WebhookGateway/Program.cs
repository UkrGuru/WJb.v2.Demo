using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using WJb;
using WJb.Patterns.WebhookGateway;

const string WebhookSecret = "whsec_demo_secret_key_2026";
var idempotencyStore = new ProcessedWebhookStore();
var processedCount = 0;

// 1. Initialize IWJbHost (supports StartAsync / StopAsync alongside ASP.NET Core)
await using var jobs = WJbHost.Create(wjb =>
{
    wjb.Map<IncomingWebhookJob>(async (IncomingWebhookJob job, CancellationToken ct) =>
    {
        // Guard against duplicate deliveries from external providers
        if (!idempotencyStore.TryBegin(job.EventId))
        {
            Console.WriteLine($"[Skip] Duplicate webhook ignored: {job.EventId}");
            return;
        }

        // Simulate downstream business logic (e.g., updating billing state)
        await Task.Delay(50, ct);

        var count = Interlocked.Increment(ref processedCount);
        var lag = (DateTimeOffset.UtcNow - job.ReceivedAt).TotalMilliseconds;
        Console.WriteLine($"[Worker #{count}] Processed {job.Provider}:{job.EventType} ({job.EventId}) | Queue lag: {lag:F1} ms");

    }, JobDeliveryMode.InMemory); // Switch to JobDeliveryMode.Hybrid or JobDeliveryMode.Durable with UseSqlServer(...)
});


await jobs.StartAsync();

// 2. Configure Native AOT Minimal API Gateway
var builder = WebApplication.CreateSlimBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning); // Keep console output focused on WJb workflow
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, WebhookJsonContext.Default);
});


await using var web = builder.Build();

web.MapPost("/webhooks/{provider}", async (
    string provider,
    HttpRequest request,
    CancellationToken ct) =>
{
    var sw = Stopwatch.StartNew();

    // Read raw body for HMAC signature verification
    using var reader = new StreamReader(request.Body, Encoding.UTF8);
    var rawBody = await reader.ReadToEndAsync(ct);

    var signature = request.Headers["X-Webhook-Signature"].ToString();
    if (!VerifyHmacSha256(rawBody, signature, WebhookSecret))
    {
        return Results.Unauthorized();
    }

    var dto = System.Text.Json.JsonSerializer.Deserialize(
        rawBody,
        WebhookJsonContext.Default.WebhookRequestDto);

    if (dto is null || string.IsNullOrWhiteSpace(dto.EventId))
    {
        return Results.BadRequest();
    }

    // Enqueue to WJb and return 202 Accepted immediately
    await jobs.EnqueueAsync(new IncomingWebhookJob(
        EventId: dto.EventId,
        Provider: provider,
        EventType: dto.EventType,
        RawPayload: rawBody,
        ReceivedAt: DateTimeOffset.UtcNow), ct);

    Console.WriteLine($"[HTTP 202] Accepted {dto.EventId} in {sw.Elapsed.TotalMicroseconds:F0} us");

    return Results.Accepted(
        value: new WebhookAcceptedResponse("queued", dto.EventId));
});

// 3. Run demo simulation against local Kestrel endpoint
var serverTask = web.RunAsync("http://localhost:5080");

using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5080") };
for (var i = 1; i <= 5; i++)
{
    var eventId = i == 4 ? "evt_003" : $"evt_{i:000}"; // Simulate duplicate evt_003
    var payload = $$"""{"EventId":"{{eventId}}","EventType":"payment.succeeded","Data":"amount=4900"}""";
    var sig = ComputeHmacSha256(payload, WebhookSecret);

    using var req = new HttpRequestMessage(HttpMethod.Post, "/webhooks/stripe")
    {
        Content = new StringContent(payload, Encoding.UTF8, "application/json")
    };
    req.Headers.Add("X-Webhook-Signature", sig);

    var resp = await http.SendAsync(req);
    Console.WriteLine($"[Client] Sent {eventId} -> {(int)resp.StatusCode} {resp.StatusCode}");
}

await Task.Delay(500);
await web.StopAsync();
await serverTask;
await jobs.StopAsync();

static string ComputeHmacSha256(string payload, string secret)
{
    var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(payload));
    return Convert.ToHexStringLower(hash);
}

static bool VerifyHmacSha256(string payload, string signature, string secret)
{
    if (string.IsNullOrEmpty(signature)) return false;
    var expected = ComputeHmacSha256(payload, secret);
    return CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(expected),
        Encoding.UTF8.GetBytes(signature.ToLowerInvariant()));
}

