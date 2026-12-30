using System.Text.Json.Serialization;

namespace CatToMoon.Shared.Models;

public enum MissionPhase : byte
{
    LaunchPad = 0,
    EarthOrbit = 1,
    LunarApproach = 2,
    HullRepair = 3,
    CraterMission = 4,
    ReturnTransit = 5,
    LandedSafely = 6,
    EmergencyAbort = 7
}

public enum CommandType : byte
{
    LaunchMission = 1,
    TriggerMeteorite = 2,
    BoostThrusters = 3,
    EmergencyOxygenPatch = 4,
    KillWorkerProcess = 5
}

public readonly record struct MissionTelemetry(
    Guid MissionId,
    string CatName,
    MissionPhase Phase,
    int FuelPercent,
    int OxygenPercent,
    bool HullDamaged,
    bool CraterMissionDone,
    int ChaosEventsSurvived,
    int WorkerRestartsSurvived,
    string LastEventLog,
    DateTimeOffset UpdatedAt
);

public readonly record struct OfflineCommandDto(
    Guid CommandId,
    Guid MissionId,
    CommandType Type,
    DateTimeOffset QueuedAtClient
);

public readonly record struct StartMissionRequest(string CatName);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(MissionTelemetry))]
[JsonSerializable(typeof(OfflineCommandDto))]
[JsonSerializable(typeof(List<OfflineCommandDto>))]
[JsonSerializable(typeof(StartMissionRequest))]
public partial class MissionJsonContext : JsonSerializerContext;
