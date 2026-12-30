using CatToMoon.Server.Jobs;
using CatToMoon.Server.Services;
using CatToMoon.Shared.Models;
using WJb;
using WJb.SqlServer;
using WJb.UI;

var builder = WebApplication.CreateBuilder(args);

var connString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=(localdb)\\mssqllocaldb2025;Database=CatToMoonDb;Trusted_Connection=True;TrustServerCertificate=True;";

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, MissionJsonContext.Default);
});

var repo = new MissionRepository(connString);
builder.Services.AddSingleton(repo);

// Register WJb v2 + SQL Server (short 5s LeaseDuration for fast recovery demo after crash)
builder.Services.AddWJb(wjb =>
{
    wjb.UseSqlServer(opt =>
    {
        opt.ConnectionString = connString;
        opt.AutoCreateSchema = true;
        opt.LeaseDuration = TimeSpan.FromSeconds(5);
        opt.MaxDeliveryAttempts = 10;
    });

    // Step 1: Launch -> returns LunarTransitPayload (atomic continuation)
    wjb.Map<LaunchPayload>(async (LaunchPayload job, MissionRepository db, IWJbClient client, CancellationToken ct) =>
    {
        await Task.Delay(1500, ct);
        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.EarthOrbit, -15, -5,
            $"🚀 {job.CatName} reached Low Earth Orbit! Aligning trajectory to the Moon.", ct: ct);

        await client.EnqueueAsync(new TelemetryPingPayload(job.MissionId, 95, 85, "Orbit nominal"), ct);
        return new LunarTransitPayload(job.MissionId);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(1));

    // Step 2: Lunar Transit (35% chance of random micrometeorite or manual PWA trigger)
    wjb.Map<LunarTransitPayload>(async (LunarTransitPayload job, MissionRepository db, IWJbClient client, CancellationToken ct) =>
    {
        await Task.Delay(2000, ct);
        var state = await db.GetMissionAsync(job.MissionId, ct);
        if (state is null) return;

        bool hitByRandomMeteorite = Random.Shared.Next(100) < 35;
        if (state.Value.HullDamaged || hitByRandomMeteorite)
        {
            await db.UpdatePhaseAsync(job.MissionId, MissionPhase.HullRepair, -10, -10,
                "☄️ ALERT! Micrometeorite impact detected! WJb rerouting workflow to emergency hull repair.",
                hullDamaged: true, chaosIncrement: 1, ct: ct);

            await client.EnqueueAsync(new RepairHullPayload(job.MissionId, "Breach in kibble storage bay"), ct);
            return;
        }

        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.LunarApproach, -20, -10,
            "🌑 Moon in sight! Initiating descent into Tycho Crater.", ct: ct);

        await client.EnqueueAsync(new LunarLandingPayload(job.MissionId), ct);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(1));

    // Branch: Hull repair job -> merges back into LunarLandingPayload
    wjb.Map<RepairHullPayload>(async (RepairHullPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(2000, ct);
        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.LunarApproach, -5, -10,
            $"🔧 Hull patched ({job.DamageType}). Cat is safe, resuming lunar descent!",
            hullDamaged: false, ct: ct);

        return new LunarLandingPayload(job.MissionId);
    }, JobDeliveryMode.Durable);

    // Step 3: Lunar Landing
    wjb.Map<LunarLandingPayload>(async (LunarLandingPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(1500, ct);
        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.CraterMission, -15, -10,
            "🐾 Touchdown! Lunar module landed. Cat opens airlock and steps into the crater...", ct: ct);

        return new CraterMissionPayload(job.MissionId);
    }, JobDeliveryMode.Durable);

    // Step 4: Critical Crater Mission
    wjb.Map<CraterMissionPayload>(async (CraterMissionPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(2500, ct);
        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.ReturnTransit, -10, -15,
            "💦 Crater mission accomplished! Cat purrs in relief, sealing hatch for Earth return!",
            craterDone: true, ct: ct);

        return new ReturnEarthPayload(job.MissionId);
    }, JobDeliveryMode.Durable);

    // Step 5: Return & Splashdown
    wjb.Map<ReturnEarthPayload>(async (ReturnEarthPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(2000, ct);
        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.LandedSafely, -15, -10,
            "🌍 Soft splashdown in the Pacific! Cat is home safe, zero state lost.", ct: ct);
    }, JobDeliveryMode.Durable);

    // High-frequency telemetry (Hybrid mode: batched flush to SQL Server)
    wjb.Map<TelemetryPingPayload>((TelemetryPingPayload ping) =>
    {
        Console.WriteLine($"[Telemetry Hybrid] Mission {ping.MissionId}: O2={ping.Oxygen}%, Fuel={ping.Fuel}% ({ping.Note})");
    }, JobDeliveryMode.Hybrid);
});

builder.Services.AddHealthChecks().AddWJb();

var app = builder.Build();

// Ensure mission schema and record crash recovery if process restarted mid-flight
await repo.EnsureSchemaAsync();
await repo.IncrementWorkerRestartsAsync();

// Serve .NET 11 Blazor WASM fingerprinted static assets
app.MapStaticAssets();

// Built-in Native AOT WJb.UI monitoring dashboard
app.MapWJbDashboard("/wjb");
app.MapHealthChecks("/health");

// API 1: Start a new Cat-to-Moon mission
app.MapPost("/api/missions/start", async (StartMissionRequest req, MissionRepository db, IWJbClient jobs, CancellationToken ct) =>
{
    var missionId = Guid.NewGuid();
    var catName = string.IsNullOrWhiteSpace(req.CatName) ? "Barsik" : req.CatName.Trim();

    await db.CreateMissionAsync(missionId, catName, ct);
    await jobs.EnqueueAsync(new LaunchPayload(missionId, catName), ct);

    var state = await db.GetMissionAsync(missionId, ct);
    return Results.Ok(state);
});

// API 2: Fetch current telemetry for PWA client
app.MapGet("/api/missions/{id:guid}", async (Guid id, MissionRepository db, CancellationToken ct) =>
{
    var state = await db.GetMissionAsync(id, ct);
    return state is null ? Results.NotFound() : Results.Ok(state);
});

// API 3: Idempotent batch sync of offline commands from PWA IndexedDB
app.MapPost("/api/missions/sync-commands", async (List<OfflineCommandDto> commands, MissionRepository db, IWJbClient jobs, CancellationToken ct) =>
{
    int applied = 0;
    foreach (var cmd in commands.OrderBy(c => c.QueuedAtClient))
    {
        if (!await db.TryMarkCommandProcessedAsync(cmd.CommandId, ct))
            continue;

        applied++;
        switch (cmd.Type)
        {
            case CommandType.TriggerMeteorite:
                await db.UpdatePhaseAsync(cmd.MissionId, MissionPhase.HullRepair, -5, -5,
                    "☄️ Manual meteorite triggered from Mission Control! Hull breach logged.", hullDamaged: true, chaosIncrement: 1, ct: ct);
                await jobs.EnqueueAsync(new RepairHullPayload(cmd.MissionId, "Operator-triggered meteorite"), ct);
                break;

            case CommandType.BoostThrusters:
                await db.UpdatePhaseAsync(cmd.MissionId, MissionPhase.EarthOrbit, +20, 0,
                    "🔥 Orbital refueling (+20% fuel) synced from offline queue!", chaosIncrement: 1, ct: ct);
                break;

            case CommandType.EmergencyOxygenPatch:
                await db.UpdatePhaseAsync(cmd.MissionId, MissionPhase.CraterMission, 0, +25,
                    "🫧 Emergency O2 canister (+25% oxygen) activated!", chaosIncrement: 1, ct: ct);
                break;

            case CommandType.KillWorkerProcess:
                _ = Task.Run(async () =>
                {
                    await Task.Delay(300);
                    Environment.FailFast("CHAOS TEST: Operator killed the worker process mid-flight!");
                });
                break;
        }
    }

    return Results.Ok(new { Applied = applied });
});

app.MapGet("/api/missions/latest", async (MissionRepository db, CancellationToken ct) =>
{
    var state = await db.GetLatestMissionAsync(ct);
    return state is null ? Results.NotFound() : Results.Ok(state);
});


app.MapFallbackToFile("index.html");

app.Run();
