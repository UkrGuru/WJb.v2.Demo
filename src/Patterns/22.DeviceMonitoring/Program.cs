using System.Diagnostics;
using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var telemetrySdk = new TelemetryStorageSdk();
var actuatorSdk = new ActuatorControlSdk();

const double OverheatThresholdC = 85.0;
int totalReadingsProcessed = 0;

await using var app = WJbApp.Create();

// Step 1: Hot-path telemetry ingestion (zero-allocation struct payload)
app.Map<SensorReadingJob>(async (SensorReadingJob reading, CancellationToken ct) =>
{
    await telemetrySdk.AppendAsync(reading, ct);
    Interlocked.Increment(ref totalReadingsProcessed);

    // Threshold breach -> chain immediate hardware protection job
    if (reading.TemperatureC > OverheatThresholdC)
    {
        await app.EnqueueAsync(new TriggerCoolingJob(reading.DeviceId, reading.TemperatureC), ct);
    }
});

// Step 2: Hardware actuator response on overheat
app.Map<TriggerCoolingJob>(async (TriggerCoolingJob job, CancellationToken ct) =>
{
    await actuatorSdk.EngageCoolingAsync(job.DeviceId, job.TemperatureC, ct);
});

Console.WriteLine("=== Pattern 22: Device Telemetry (Native AOT) ===\n");

var sw = Stopwatch.StartNew();
long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

// Simulate burst of telemetry packets from edge sensors (2 devices report overheating)
for (int i = 0; i < 500; i++)
{
    int deviceId = 4000 + (i % 10);
    double temp = i switch
    {
        120 => 88.4,
        375 => 91.2,
        _ => 42.0 + (i % 15) * 0.5
    };

    await app.EnqueueAsync(new SensorReadingJob(deviceId, temp, nowUnix + i));
}

await app.RunAsync();
sw.Stop();

Console.WriteLine($"\n[Summary] Ingested {totalReadingsProcessed} sensor packets in {sw.Elapsed.TotalMilliseconds:F2} ms");
Console.WriteLine("=== Device telemetry stream completed ===");

// ============================================================================
// Zero-Allocation Telemetry Payloads (Blittable value types)
// ============================================================================
public readonly record struct SensorReadingJob(int DeviceId, double TemperatureC, long TimestampUnix);
public readonly record struct TriggerCoolingJob(int DeviceId, double TemperatureC);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class TelemetryStorageSdk
{
    public ValueTask AppendAsync(SensorReadingJob reading, CancellationToken ct)
    {
        // TODO: Write to TimescaleDB, InfluxDB, QuestDB, or ring buffer
        return ValueTask.CompletedTask;
    }
}

public sealed class ActuatorControlSdk
{
    public async Task EngageCoolingAsync(int deviceId, double temperatureC, CancellationToken ct)
    {
        // TODO: Publish MQTT command / Modbus register write to industrial controller
        await Task.Delay(1, ct);
        Console.WriteLine($"  -> [Actuator] OVERHEAT ({temperatureC:F1}°C) on Device #{deviceId}: cooling fan engaged!");
    }
}
