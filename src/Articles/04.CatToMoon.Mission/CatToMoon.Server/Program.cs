using CatToMoon.Server.Jobs;
using CatToMoon.Server.Services;
using CatToMoon.Shared.Models;
using System.Globalization;
using WJb;
using WJb.SqlServer;
using WJb.UI;

var builder = WebApplication.CreateBuilder(args);

var connString = builder.Configuration.GetConnectionString("SqlServer")
    ?? "Server=(localdb)\\mssqllocaldb2025;Database=CatToMoonDb;Trusted_Connection=True;TrustServerCertificate=True;";

double timeScale = double.TryParse(
    builder.Configuration["Mission:TimeScale"], NumberStyles.Float, CultureInfo.InvariantCulture,
    out var parsedScale) && parsedScale > 0 ? parsedScale : 1.0;

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, MissionJsonContext.Default);
});

var repo = new MissionRepository(connString);
builder.Services.AddSingleton(repo);

builder.Services.AddWJb(wjb =>
{
    wjb.UseSqlServer(opt =>
    {
        opt.ConnectionString = connString;
        opt.AutoCreateSchema = true;
        // Must exceed longest single job delay (25s) so active flights are not reclaimed prematurely
        opt.LeaseDuration = TimeSpan.FromSeconds(25 * timeScale);
        opt.MaxDeliveryAttempts = 10;
    });

    // Step 1: Launch (9s) -> LunarTransitPayload
    wjb.Map<LaunchPayload>(async (LaunchPayload job, MissionRepository db, IWJbClient client, CancellationToken ct) =>
    {
        await Task.Delay(TimeSpan.FromSeconds(9 * timeScale), ct);
        if (await db.ConsumeSimulatedCrashFlagAsync(job.MissionId, ct))
            throw new InvalidOperationException("Simulated worker crash during launch!");

        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.EarthOrbit, -15, -5,
            $"🚀 {job.CatName} reached Low Earth Orbit! Aligning trajectory to the Moon.", ct: ct);

        await client.EnqueueAsync(new TelemetryPingPayload(job.MissionId, 95, 85, "Orbit nominal"), ct);
        return new LunarTransitPayload(job.MissionId);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(3));

    // Step 2: Lunar Transit (15s) -> random or operator meteorite reroutes to hull repair
    wjb.Map<LunarTransitPayload>(async (LunarTransitPayload job, MissionRepository db, IWJbClient client, CancellationToken ct) =>
    {
        await Task.Delay(TimeSpan.FromSeconds(15 * timeScale), ct);
        if (await db.ConsumeSimulatedCrashFlagAsync(job.MissionId, ct))
            throw new InvalidOperationException("Simulated worker crash during lunar transit!");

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

        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.LunarApproach, -15, -10,
            "🌑 Moon in sight! Initiating descent into Tycho Crater.", ct: ct);

        await client.EnqueueAsync(new LunarLandingPayload(job.MissionId), ct);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(3));

    // Branch: Hull repair (9s) -> merges back into LunarLandingPayload
    wjb.Map<RepairHullPayload>(async (RepairHullPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(TimeSpan.FromSeconds(9 * timeScale), ct);
        if (await db.ConsumeSimulatedCrashFlagAsync(job.MissionId, ct))
            throw new InvalidOperationException("Simulated worker crash during hull repair!");

        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.LunarApproach, -5, -5,
            $"🔧 Hull patched ({job.DamageType}). Cat is safe, resuming lunar descent!",
            hullDamaged: false, ct: ct);

        return new LunarLandingPayload(job.MissionId);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(3));

    // Step 3: Lunar Landing (10s)
    wjb.Map<LunarLandingPayload>(async (LunarLandingPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(TimeSpan.FromSeconds(10 * timeScale), ct);
        if (await db.ConsumeSimulatedCrashFlagAsync(job.MissionId, ct))
            throw new InvalidOperationException("Simulated worker crash during lunar landing!");

        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.CraterMission, -15, -10,
            "🐾 Touchdown! Lunar module landed. Cat opens airlock and steps into the crater...", ct: ct);

        return new CraterMissionPayload(job.MissionId);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(3));

    // Step 4: Critical Crater Mission (15s)
    wjb.Map<CraterMissionPayload>(async (CraterMissionPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(TimeSpan.FromSeconds(15 * timeScale), ct);
        if (await db.ConsumeSimulatedCrashFlagAsync(job.MissionId, ct))
            throw new InvalidOperationException("Simulated worker crash inside lunar crater!");

        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.ReturnTransit, -10, -15,
            "💦 Crater mission accomplished! Cat purrs in relief, sealing hatch for Earth return!",
            craterDone: true, ct: ct);

        return new ReturnEarthPayload(job.MissionId);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(3));

    // Step 5: Return & Splashdown (14s)
    wjb.Map<ReturnEarthPayload>(async (ReturnEarthPayload job, MissionRepository db, CancellationToken ct) =>
    {
        await Task.Delay(TimeSpan.FromSeconds(14 * timeScale), ct);
        if (await db.ConsumeSimulatedCrashFlagAsync(job.MissionId, ct))
            throw new InvalidOperationException("Simulated worker crash during atmospheric reentry!");

        await db.UpdatePhaseAsync(job.MissionId, MissionPhase.LandedSafely, -15, -10,
            "🌍 Soft splashdown in the Pacific! Cat is home safe, zero state lost.", ct: ct);
    }, JobDeliveryMode.Durable)
    .WithRetry(maxRetries: 5, delay: TimeSpan.FromSeconds(3));

    // High-frequency telemetry (Hybrid mode)
    wjb.Map<TelemetryPingPayload>((TelemetryPingPayload ping) =>
    {
        Console.WriteLine($"[Telemetry Hybrid] Mission {ping.MissionId}: O2={ping.Oxygen}%, Fuel={ping.Fuel}% ({ping.Note})");
    }, JobDeliveryMode.Hybrid);

    // Built-in recurring cleanup every hour to keep public demo DB lean
    wjb.Schedule(async (MissionRepository db, CancellationToken ct) => await db.CleanupOldMissionsAsync(ct))
       .EveryHours(1);
});

builder.Services.AddHealthChecks().AddWJb();

var app = builder.Build();

await repo.EnsureSchemaAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.Use(async (context, next) =>
    {
        context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
        context.Response.Headers.TryAdd("X-Frame-Options", "DENY");
        context.Response.Headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
        await next();
    });
}

app.UseHttpsRedirection();

app.MapStaticAssets();
app.MapWJbDashboard("/wjb");
app.MapHealthChecks("/health");

// API 1: Start a new mission scoped to PilotId (max 1 active mission per pilot)
app.MapPost("/api/missions/start", async (StartMissionRequest req, MissionRepository db, IWJbClient jobs, CancellationToken ct) =>
{
    if (req.PilotId == Guid.Empty)
        return Results.BadRequest("PilotId is required.");

    if (await db.HasActiveMissionAsync(req.PilotId, ct))
    {
        var existing = await db.GetLatestMissionByPilotAsync(req.PilotId, ct);
        return Results.Ok(existing);
    }

    var missionId = Guid.NewGuid();
    var rawName = string.IsNullOrWhiteSpace(req.CatName) ? "Persik" : req.CatName.Trim();
    var catName = rawName.Length > 24 ? rawName[..24] : rawName;

    await db.CreateMissionAsync(missionId, req.PilotId, catName, ct);
    await jobs.EnqueueAsync(new LaunchPayload(missionId, catName), ct);

    var state = await db.GetMissionAsync(missionId, ct);
    return Results.Ok(state);
});

// API 2: Fetch latest mission for a specific pilot
app.MapGet("/api/missions/pilot/{pilotId:guid}/latest", async (Guid pilotId, MissionRepository db, CancellationToken ct) =>
{
    if (pilotId == Guid.Empty) return Results.BadRequest();
    var state = await db.GetLatestMissionByPilotAsync(pilotId, ct);
    return state is null ? Results.NotFound() : Results.Ok(state);
});

// API 3: Fetch specific mission telemetry
app.MapGet("/api/missions/{id:guid}", async (Guid id, MissionRepository db, CancellationToken ct) =>
{
    var state = await db.GetMissionAsync(id, ct);
    return state is null ? Results.NotFound() : Results.Ok(state);
});

// API 4: Global Spaceport Board (all active/recent cats across the server)
app.MapGet("/api/missions/board", async (MissionRepository db, CancellationToken ct) =>
{
    var board = await db.GetGlobalBoardAsync(ct);
    return Results.Ok(board);
});

// API 5: Idempotent batch sync of offline commands scoped to PilotId
app.MapPost("/api/missions/sync-commands", async (List<OfflineCommandDto> commands, MissionRepository db, IWJbClient jobs, CancellationToken ct) =>
{
    int applied = 0;
    foreach (var cmd in commands.OrderBy(c => c.QueuedAtClient))
    {
        if (cmd.PilotId == Guid.Empty || !await db.TryMarkCommandProcessedAsync(cmd.CommandId, ct))
            continue;

        applied++;
        switch (cmd.Type)
        {
            case CommandType.TriggerMeteorite:
                // Only set HullDamaged flag without spawning a duplicate job branch
                await db.UpdatePhaseAsync(cmd.MissionId, null, -5, -5,
                    "☄️ Manual meteorite triggered from Mission Control! Hull breach logged for transit check.",
                    hullDamaged: true, chaosIncrement: 1, expectedPilotId: cmd.PilotId, ct: ct);
                break;

            case CommandType.BoostThrusters:
                await db.UpdatePhaseAsync(cmd.MissionId, null, +20, 0,
                    "🔥 Orbital refueling (+20% fuel) synced from offline queue!",
                    chaosIncrement: 1, expectedPilotId: cmd.PilotId, ct: ct);
                break;

            case CommandType.EmergencyOxygenPatch:
                await db.UpdatePhaseAsync(cmd.MissionId, null, 0, +25,
                    "🫧 Emergency O2 canister (+25% oxygen) activated!",
                    chaosIncrement: 1, expectedPilotId: cmd.PilotId, ct: ct);
                break;

            case CommandType.SimulateWorkerCrash:
                await db.FlagSimulatedCrashAsync(cmd.MissionId, cmd.PilotId, ct);
                break;
        }
    }


    return Results.Ok(new { Applied = applied });
});

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;