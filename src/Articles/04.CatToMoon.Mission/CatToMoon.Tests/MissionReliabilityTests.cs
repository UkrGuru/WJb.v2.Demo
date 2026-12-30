using System.Net.Http.Json;
using CatToMoon.Shared.Models;
using Xunit;

namespace CatToMoon.Tests;

public sealed class MissionReliabilityTests(CatToMoonFactory factory) : IClassFixture<CatToMoonFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task ChaosFlight_WithMeteoriteAndWorkerCrash_LandsOnceAndCompletesCraterMission()
    {
        var ct = TestContext.Current.CancellationToken;
        var pilotId = Guid.NewGuid();
        var startRes = await _client.PostAsJsonAsync(
            "/api/missions/start",
            new StartMissionRequest(pilotId, "ChaosBarsik"),
            MissionJsonContext.Default.StartMissionRequest,
            ct);

        startRes.EnsureSuccessStatusCode();
        var mission = await startRes.Content.ReadFromJsonAsync(MissionJsonContext.Default.MissionTelemetry, ct);
        Assert.NotEqual(Guid.Empty, mission.MissionId);

        // Inject chaos commands mid-flight: meteorite + refuel + O2 + simulated worker crash
        var commands = new List<OfflineCommandDto>
        {
            new(Guid.NewGuid(), pilotId, mission.MissionId, CommandType.TriggerMeteorite, DateTimeOffset.UtcNow),
            new(Guid.NewGuid(), pilotId, mission.MissionId, CommandType.BoostThrusters, DateTimeOffset.UtcNow.AddMilliseconds(5)),
            new(Guid.NewGuid(), pilotId, mission.MissionId, CommandType.EmergencyOxygenPatch, DateTimeOffset.UtcNow.AddMilliseconds(10)),
            new(Guid.NewGuid(), pilotId, mission.MissionId, CommandType.SimulateWorkerCrash, DateTimeOffset.UtcNow.AddMilliseconds(15))
        };

        var syncRes = await _client.PostAsJsonAsync("/api/missions/sync-commands", commands, MissionJsonContext.Default.ListOfflineCommandDto, ct);
        syncRes.EnsureSuccessStatusCode();

        var finalState = await WaitForCompletionAsync(mission.MissionId, TimeSpan.FromSeconds(15), ct);

        Assert.Equal(MissionPhase.LandedSafely, finalState.Phase);
        Assert.True(finalState.CraterMissionDone, "Cat must complete the crater mission before returning.");
        Assert.True(finalState.WorkerRetriesSurvived >= 1, "Simulated worker crash must be caught and retried by WJb v2.");

        // Invariant: Flight log must have EXACTLY ONE LandedSafely entry (no duplicate parallel branches)
        int splashdowns = finalState.FlightLogs.Count(l => l.Phase == MissionPhase.LandedSafely);
        Assert.Equal(1, splashdowns);
    }

    [Fact]
    public async Task OfflineSync_DuplicateCommandIds_AreAppliedIdempotentlyOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var pilotId = Guid.NewGuid();
        var startRes = await _client.PostAsJsonAsync(
            "/api/missions/start",
            new StartMissionRequest(pilotId, "IdempotentCat"),
            MissionJsonContext.Default.StartMissionRequest,
            ct);
        var mission = await startRes.Content.ReadFromJsonAsync(MissionJsonContext.Default.MissionTelemetry, ct);

        var fixedCmdId = Guid.NewGuid();
        var batch = new List<OfflineCommandDto>
        {
            new(fixedCmdId, pilotId, mission.MissionId, CommandType.BoostThrusters, DateTimeOffset.UtcNow)
        };

        // Send the exact same offline batch 3 times
        for (int i = 0; i < 3; i++)
        {
            var res = await _client.PostAsJsonAsync("/api/missions/sync-commands", batch, MissionJsonContext.Default.ListOfflineCommandDto, ct);
            res.EnsureSuccessStatusCode();
        }

        var finalState = await WaitForCompletionAsync(mission.MissionId, TimeSpan.FromSeconds(15), ct);

        // ChaosEventsSurvived must reflect only 1 manual boost (plus at most 1 random meteorite)
        Assert.InRange(finalState.ChaosEventsSurvived, 1, 2);
    }

    [Fact]
    public async Task PilotIsolation_CannotTamperWithAnotherPilotsMission()
    {
        var ct = TestContext.Current.CancellationToken;
        var pilotA = Guid.NewGuid();
        var pilotB = Guid.NewGuid();

        var startB = await _client.PostAsJsonAsync(
            "/api/missions/start",
            new StartMissionRequest(pilotB, "ProtectedCat"),
            MissionJsonContext.Default.StartMissionRequest,
            ct);
        var missionB = await startB.Content.ReadFromJsonAsync(MissionJsonContext.Default.MissionTelemetry, ct);

        // Pilot A attempts to inject a crash into Pilot B's mission
        var maliciousBatch = new List<OfflineCommandDto>
        {
            new(Guid.NewGuid(), pilotA, missionB.MissionId, CommandType.SimulateWorkerCrash, DateTimeOffset.UtcNow)
        };

        await _client.PostAsJsonAsync("/api/missions/sync-commands", maliciousBatch, MissionJsonContext.Default.ListOfflineCommandDto, ct);

        var finalB = await WaitForCompletionAsync(missionB.MissionId, TimeSpan.FromSeconds(60), ct);
        Assert.Equal(0, finalB.WorkerRetriesSurvived);
        Assert.Equal(MissionPhase.LandedSafely, finalB.Phase);
    }

    [Fact]
    public async Task ConcurrentLoad_20PilotsLaunchingSimultaneously_AllLandSafelyWithoutDeadlocks()
    {
        var ct = TestContext.Current.CancellationToken;
        const int pilotCount = 20;

        var launchTasks = Enumerable.Range(1, pilotCount).Select(async i =>
        {
            var pilotId = Guid.NewGuid();
            var res = await _client.PostAsJsonAsync(
                "/api/missions/start",
                new StartMissionRequest(pilotId, $"Astronaut_{i}"),
                MissionJsonContext.Default.StartMissionRequest,
                ct);
            res.EnsureSuccessStatusCode();
            return await res.Content.ReadFromJsonAsync(MissionJsonContext.Default.MissionTelemetry, ct);
        });

        var missions = await Task.WhenAll(launchTasks);

        var completionTasks = missions.Select(m => WaitForCompletionAsync(m.MissionId, TimeSpan.FromSeconds(60), ct));
        var results = await Task.WhenAll(completionTasks);

        Assert.All(results, state =>
        {
            Assert.Equal(MissionPhase.LandedSafely, state.Phase);
            Assert.True(state.CraterMissionDone);
            Assert.Equal(1, state.FlightLogs.Count(l => l.Phase == MissionPhase.LandedSafely));
        });
    }

    private async Task<MissionTelemetry> WaitForCompletionAsync(Guid missionId, TimeSpan timeout, CancellationToken testCt)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(testCt);
        timeoutCts.CancelAfter(timeout);

        while (!timeoutCts.IsCancellationRequested)
        {
            var state = await _client.GetFromJsonAsync(
                $"/api/missions/{missionId}",
                MissionJsonContext.Default.MissionTelemetry,
                timeoutCts.Token);

            if (state.Phase is MissionPhase.LandedSafely or MissionPhase.EmergencyAbort)
                return state;

            await Task.Delay(150, timeoutCts.Token);
        }

        throw new TimeoutException($"Mission {missionId} did not complete within {timeout}.");
    }
}
