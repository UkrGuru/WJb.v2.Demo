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
    SimulateWorkerCrash = 5
}

public readonly record struct MissionLogEntry(
    MissionPhase Phase,
    string Message,
    DateTimeOffset CreatedAt
);

public readonly record struct MissionTelemetry(
    Guid MissionId,
    Guid PilotId,
    string CatName,
    MissionPhase Phase,
    int FuelPercent,
    int OxygenPercent,
    bool HullDamaged,
    bool CraterMissionDone,
    int ChaosEventsSurvived,
    int WorkerRetriesSurvived,
    string LastEventLog,
    DateTimeOffset UpdatedAt,
    List<MissionLogEntry> FlightLogs
);

public readonly record struct OfflineCommandDto(
    Guid CommandId,
    Guid PilotId,
    Guid MissionId,
    CommandType Type,
    DateTimeOffset QueuedAtClient
);

public readonly record struct StartMissionRequest(Guid PilotId, string CatName);

public readonly record struct BoardMissionItem(
    Guid MissionId,
    string CatName,
    MissionPhase Phase,
    int ChaosEventsSurvived,
    DateTimeOffset UpdatedAt
);

public readonly record struct SpaceportBoardDto(
    int ActiveInSpace,
    int SafelyLandedTotal,
    int TotalChaosSurvived,
    List<BoardMissionItem> RecentMissions
);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(MissionLogEntry))]
[JsonSerializable(typeof(List<MissionLogEntry>))]
[JsonSerializable(typeof(MissionTelemetry))]
[JsonSerializable(typeof(OfflineCommandDto))]
[JsonSerializable(typeof(List<OfflineCommandDto>))]
[JsonSerializable(typeof(StartMissionRequest))]
[JsonSerializable(typeof(BoardMissionItem))]
[JsonSerializable(typeof(SpaceportBoardDto))]
public partial class MissionJsonContext : JsonSerializerContext;
