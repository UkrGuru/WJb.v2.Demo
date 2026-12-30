using CatToMoon.Shared.Models;
using Microsoft.Data.SqlClient;

namespace CatToMoon.Server.Services;

public sealed class MissionRepository(string connectionString)
{
    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        const string sql = """
            IF OBJECT_ID(N'dbo.CatMissions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.CatMissions (
                    MissionId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    PilotId UNIQUEIDENTIFIER NOT NULL,
                    CatName NVARCHAR(60) NOT NULL,
                    Phase TINYINT NOT NULL,
                    FuelPercent INT NOT NULL,
                    OxygenPercent INT NOT NULL,
                    HullDamaged BIT NOT NULL,
                    CraterMissionDone BIT NOT NULL,
                    ChaosEventsSurvived INT NOT NULL,
                    WorkerRetriesSurvived INT NOT NULL,
                    SimulateCrashNextStep BIT NOT NULL DEFAULT 0,
                    LastEventLog NVARCHAR(500) NOT NULL,
                    UpdatedAt DATETIMEOFFSET NOT NULL
                );

                CREATE INDEX IX_CatMissions_PilotId_UpdatedAt
                    ON dbo.CatMissions (PilotId, UpdatedAt DESC);

                CREATE INDEX IX_CatMissions_UpdatedAt
                    ON dbo.CatMissions (UpdatedAt DESC);
            END;

            IF OBJECT_ID(N'dbo.CatMissionLogs', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.CatMissionLogs (
                    LogId BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    MissionId UNIQUEIDENTIFIER NOT NULL,
                    Phase TINYINT NOT NULL,
                    Message NVARCHAR(500) NOT NULL,
                    CreatedAt DATETIMEOFFSET NOT NULL DEFAULT SYSDATETIMEOFFSET()
                );

                CREATE INDEX IX_CatMissionLogs_MissionId
                    ON dbo.CatMissionLogs (MissionId, LogId DESC);
            END;

            IF OBJECT_ID(N'dbo.ProcessedOfflineCommands', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ProcessedOfflineCommands (
                    CommandId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                    ProcessedAt DATETIMEOFFSET NOT NULL
                );
            END;
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> HasActiveMissionAsync(Guid pilotId, CancellationToken ct)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM dbo.CatMissions
            WHERE PilotId = @pilotId
              AND Phase NOT IN (6, 7)
              AND UpdatedAt > DATEADD(MINUTE, -15, SYSDATETIMEOFFSET());
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@pilotId", pilotId);
        return (int)(await cmd.ExecuteScalarAsync(ct) ?? 0) > 0;
    }

    public async Task CreateMissionAsync(Guid missionId, Guid pilotId, string catName, CancellationToken ct)
    {
        var initialLog = $"Cat {catName} boarded the capsule. Countdown initiated!";
        const string sql = """
            INSERT INTO dbo.CatMissions
            (MissionId, PilotId, CatName, Phase, FuelPercent, OxygenPercent, HullDamaged, CraterMissionDone, ChaosEventsSurvived, WorkerRetriesSurvived, SimulateCrashNextStep, LastEventLog, UpdatedAt)
            VALUES (@id, @pilotId, @name, @phase, 100, 100, 0, 0, 0, 0, 0, @log, SYSDATETIMEOFFSET());

            INSERT INTO dbo.CatMissionLogs (MissionId, Phase, Message)
            VALUES (@id, @phase, @log);
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);
        cmd.Parameters.AddWithValue("@pilotId", pilotId);
        cmd.Parameters.AddWithValue("@name", catName);
        cmd.Parameters.AddWithValue("@phase", (byte)MissionPhase.LaunchPad);
        cmd.Parameters.AddWithValue("@log", initialLog);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<MissionTelemetry?> GetMissionAsync(Guid missionId, CancellationToken ct)
    {
        const string sql = """
            SELECT MissionId, PilotId, CatName, Phase, FuelPercent, OxygenPercent, HullDamaged,
                   CraterMissionDone, ChaosEventsSurvived, WorkerRetriesSurvived, LastEventLog, UpdatedAt
            FROM dbo.CatMissions WHERE MissionId = @id;
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);

        MissionTelemetry? mission = null;
        await using (var cmd = new SqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@id", missionId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                mission = MapTelemetry(reader, []);
        }

        if (mission is null) return null;

        var logs = await GetMissionLogsAsync(conn, mission.Value.MissionId, ct);
        return mission.Value with { FlightLogs = logs };
    }

    public async Task<MissionTelemetry?> GetLatestMissionByPilotAsync(Guid pilotId, CancellationToken ct)
    {
        const string sql = """
            SELECT TOP 1 MissionId, PilotId, CatName, Phase, FuelPercent, OxygenPercent, HullDamaged,
                   CraterMissionDone, ChaosEventsSurvived, WorkerRetriesSurvived, LastEventLog, UpdatedAt
            FROM dbo.CatMissions
            WHERE PilotId = @pilotId
            ORDER BY UpdatedAt DESC;
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);

        MissionTelemetry? mission = null;
        await using (var cmd = new SqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@pilotId", pilotId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                mission = MapTelemetry(reader, []);
        }

        if (mission is null) return null;

        var logs = await GetMissionLogsAsync(conn, mission.Value.MissionId, ct);
        return mission.Value with { FlightLogs = logs };
    }

    private static async Task<List<MissionLogEntry>> GetMissionLogsAsync(SqlConnection conn, Guid missionId, CancellationToken ct)
    {
        const string sql = """
            SELECT TOP 25 Phase, Message, CreatedAt
            FROM dbo.CatMissionLogs
            WHERE MissionId = @id
            ORDER BY LogId DESC;
            """;

        var logs = new List<MissionLogEntry>(25);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            logs.Add(new MissionLogEntry(
                Phase: (MissionPhase)reader.GetByte(0),
                Message: reader.GetString(1),
                CreatedAt: reader.GetDateTimeOffset(2)
            ));
        }

        logs.Reverse();
        return logs;
    }

    public async Task<bool> ConsumeSimulatedCrashFlagAsync(Guid missionId, CancellationToken ct)
    {
        const string sql = """
            DECLARE @currentPhase TINYINT;
            SELECT @currentPhase = Phase FROM dbo.CatMissions WHERE MissionId = @id AND SimulateCrashNextStep = 1;

            IF @currentPhase IS NOT NULL
            BEGIN
                DECLARE @msg NVARCHAR(500) = N'💥 Simulated worker crash! WJb v2 caught the fault and retrying step cleanly...';
                UPDATE dbo.CatMissions
                SET SimulateCrashNextStep = 0,
                    WorkerRetriesSurvived = WorkerRetriesSurvived + 1,
                    ChaosEventsSurvived = ChaosEventsSurvived + 1,
                    LastEventLog = @msg,
                    UpdatedAt = SYSDATETIMEOFFSET()
                WHERE MissionId = @id;

                INSERT INTO dbo.CatMissionLogs (MissionId, Phase, Message)
                VALUES (@id, @currentPhase, @msg);

                SELECT 1;
            END
            ELSE
                SELECT 0;
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);
        return (int)(await cmd.ExecuteScalarAsync(ct) ?? 0) == 1;
    }

    public async Task FlagSimulatedCrashAsync(Guid missionId, Guid pilotId, CancellationToken ct)
    {
        const string sql = """
            DECLARE @currentPhase TINYINT;
            SELECT @currentPhase = Phase FROM dbo.CatMissions WHERE MissionId = @id AND PilotId = @pilotId AND Phase NOT IN (6, 7);

            IF @currentPhase IS NOT NULL
            BEGIN
                DECLARE @msg NVARCHAR(500) = N'⚠️ Fault injection armed! Next job execution will throw a transient worker crash...';
                UPDATE dbo.CatMissions
                SET SimulateCrashNextStep = 1,
                    LastEventLog = @msg,
                    UpdatedAt = SYSDATETIMEOFFSET()
                WHERE MissionId = @id;

                INSERT INTO dbo.CatMissionLogs (MissionId, Phase, Message)
                VALUES (@id, @currentPhase, @msg);
            END
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);
        cmd.Parameters.AddWithValue("@pilotId", pilotId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdatePhaseAsync(
        Guid missionId,
        MissionPhase? phase,
        int fuelDelta,
        int oxygenDelta,
        string logMessage,
        bool? hullDamaged = null,
        bool? craterDone = null,
        int chaosIncrement = 0,
        Guid? expectedPilotId = null,
        CancellationToken ct = default)
    {
        const string sql = """
            DECLARE @finalPhase TINYINT;

            UPDATE dbo.CatMissions
            SET @finalPhase = Phase = COALESCE(@phase, Phase),
                FuelPercent = CASE WHEN FuelPercent + @fuel < 0 THEN 0 WHEN FuelPercent + @fuel > 100 THEN 100 ELSE FuelPercent + @fuel END,
                OxygenPercent = CASE WHEN OxygenPercent + @oxy < 0 THEN 0 WHEN OxygenPercent + @oxy > 100 THEN 100 ELSE OxygenPercent + @oxy END,
                HullDamaged = COALESCE(@hull, HullDamaged),
                CraterMissionDone = COALESCE(@crater, CraterMissionDone),
                ChaosEventsSurvived = ChaosEventsSurvived + @chaos,
                LastEventLog = @log,
                UpdatedAt = SYSDATETIMEOFFSET()
            WHERE MissionId = @id
              AND Phase NOT IN (6, 7)
              AND (@pilotId IS NULL OR PilotId = @pilotId);

            IF @@ROWCOUNT > 0
            BEGIN
                INSERT INTO dbo.CatMissionLogs (MissionId, Phase, Message)
                VALUES (@id, @finalPhase, @log);
            END
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);
        cmd.Parameters.AddWithValue("@pilotId", (object?)expectedPilotId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@phase", phase.HasValue ? (byte)phase.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@fuel", fuelDelta);
        cmd.Parameters.AddWithValue("@oxy", oxygenDelta);
        cmd.Parameters.AddWithValue("@hull", (object?)hullDamaged ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@crater", (object?)craterDone ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@chaos", chaosIncrement);
        cmd.Parameters.AddWithValue("@log", logMessage);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> TryMarkCommandProcessedAsync(Guid commandId, CancellationToken ct)
    {
        const string sql = """
            IF EXISTS (SELECT 1 FROM dbo.ProcessedOfflineCommands WHERE CommandId = @id)
                SELECT 0;
            ELSE
            BEGIN
                INSERT INTO dbo.ProcessedOfflineCommands (CommandId, ProcessedAt) VALUES (@id, SYSDATETIMEOFFSET());
                SELECT 1;
            END
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", commandId);
        return (int)(await cmd.ExecuteScalarAsync(ct) ?? 0) == 1;
    }

    public async Task<SpaceportBoardDto> GetGlobalBoardAsync(CancellationToken ct)
    {
        const string statsSql = """
            SELECT
                COUNT(CASE WHEN Phase NOT IN (6, 7) AND UpdatedAt > DATEADD(MINUTE, -15, SYSDATETIMEOFFSET()) THEN 1 END),
                COUNT(CASE WHEN Phase = 6 THEN 1 END),
                ISNULL(SUM(ChaosEventsSurvived), 0)
            FROM dbo.CatMissions;
            """;

        const string recentSql = """
            SELECT TOP 10 MissionId, CatName, Phase, ChaosEventsSurvived, UpdatedAt
            FROM dbo.CatMissions
            ORDER BY UpdatedAt DESC;
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);

        int active = 0, landed = 0, chaos = 0;
        await using (var statsCmd = new SqlCommand(statsSql, conn))
        await using (var r = await statsCmd.ExecuteReaderAsync(ct))
        {
            if (await r.ReadAsync(ct))
            {
                active = r.GetInt32(0);
                landed = r.GetInt32(1);
                chaos = r.GetInt32(2);
            }
        }

        var recent = new List<BoardMissionItem>(10);
        await using (var listCmd = new SqlCommand(recentSql, conn))
        await using (var r = await listCmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                recent.Add(new BoardMissionItem(
                    MissionId: r.GetGuid(0),
                    CatName: r.GetString(1),
                    Phase: (MissionPhase)r.GetByte(2),
                    ChaosEventsSurvived: r.GetInt32(3),
                    UpdatedAt: r.GetDateTimeOffset(4)
                ));
            }
        }

        return new SpaceportBoardDto(active, landed, chaos, recent);
    }

    public async Task CleanupOldMissionsAsync(CancellationToken ct)
    {
        const string sql = """
            DELETE FROM dbo.CatMissionLogs WHERE CreatedAt < DATEADD(HOUR, -24, SYSDATETIMEOFFSET());
            DELETE FROM dbo.CatMissions WHERE UpdatedAt < DATEADD(HOUR, -24, SYSDATETIMEOFFSET());
            DELETE FROM dbo.ProcessedOfflineCommands WHERE ProcessedAt < DATEADD(HOUR, -24, SYSDATETIMEOFFSET());
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static MissionTelemetry MapTelemetry(SqlDataReader reader, List<MissionLogEntry> logs) => new(
        MissionId: reader.GetGuid(0),
        PilotId: reader.GetGuid(1),
        CatName: reader.GetString(2),
        Phase: (MissionPhase)reader.GetByte(3),
        FuelPercent: reader.GetInt32(4),
        OxygenPercent: reader.GetInt32(5),
        HullDamaged: reader.GetBoolean(6),
        CraterMissionDone: reader.GetBoolean(7),
        ChaosEventsSurvived: reader.GetInt32(8),
        WorkerRetriesSurvived: reader.GetInt32(9),
        LastEventLog: reader.GetString(10),
        UpdatedAt: reader.GetDateTimeOffset(11),
        FlightLogs: logs
    );
}
