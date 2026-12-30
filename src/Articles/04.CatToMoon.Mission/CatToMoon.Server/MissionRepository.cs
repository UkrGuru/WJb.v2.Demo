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
                    CatName NVARCHAR(100) NOT NULL,
                    Phase TINYINT NOT NULL,
                    FuelPercent INT NOT NULL,
                    OxygenPercent INT NOT NULL,
                    HullDamaged BIT NOT NULL,
                    CraterMissionDone BIT NOT NULL,
                    ChaosEventsSurvived INT NOT NULL,
                    WorkerRestartsSurvived INT NOT NULL,
                    LastEventLog NVARCHAR(500) NOT NULL,
                    UpdatedAt DATETIMEOFFSET NOT NULL
                );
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

    public async Task CreateMissionAsync(Guid missionId, string catName, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO dbo.CatMissions
            (MissionId, CatName, Phase, FuelPercent, OxygenPercent, HullDamaged, CraterMissionDone, ChaosEventsSurvived, WorkerRestartsSurvived, LastEventLog, UpdatedAt)
            VALUES (@id, @name, @phase, 100, 100, 0, 0, 0, 0, @log, SYSDATETIMEOFFSET());
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);
        cmd.Parameters.AddWithValue("@name", catName);
        cmd.Parameters.AddWithValue("@phase", (byte)MissionPhase.LaunchPad);
        cmd.Parameters.AddWithValue("@log", $"Cat {catName} boarded the capsule. Countdown initiated!");
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<MissionTelemetry?> GetMissionAsync(Guid missionId, CancellationToken ct)
    {
        const string sql = """
            SELECT MissionId, CatName, Phase, FuelPercent, OxygenPercent, HullDamaged,
                   CraterMissionDone, ChaosEventsSurvived, WorkerRestartsSurvived, LastEventLog, UpdatedAt
            FROM dbo.CatMissions WHERE MissionId = @id;
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        return new MissionTelemetry(
            MissionId: reader.GetGuid(0),
            CatName: reader.GetString(1),
            Phase: (MissionPhase)reader.GetByte(2),
            FuelPercent: reader.GetInt32(3),
            OxygenPercent: reader.GetInt32(4),
            HullDamaged: reader.GetBoolean(5),
            CraterMissionDone: reader.GetBoolean(6),
            ChaosEventsSurvived: reader.GetInt32(7),
            WorkerRestartsSurvived: reader.GetInt32(8),
            LastEventLog: reader.GetString(9),
            UpdatedAt: reader.GetDateTimeOffset(10)
        );
    }

    public async Task UpdatePhaseAsync(
        Guid missionId,
        MissionPhase phase,
        int fuelDelta,
        int oxygenDelta,
        string logMessage,
        bool? hullDamaged = null,
        bool? craterDone = null,
        int chaosIncrement = 0,
        CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.CatMissions
            SET Phase = @phase,
                FuelPercent = CASE WHEN FuelPercent + @fuel < 0 THEN 0 WHEN FuelPercent + @fuel > 100 THEN 100 ELSE FuelPercent + @fuel END,
                OxygenPercent = CASE WHEN OxygenPercent + @oxy < 0 THEN 0 WHEN OxygenPercent + @oxy > 100 THEN 100 ELSE OxygenPercent + @oxy END,
                HullDamaged = COALESCE(@hull, HullDamaged),
                CraterMissionDone = COALESCE(@crater, CraterMissionDone),
                ChaosEventsSurvived = ChaosEventsSurvived + @chaos,
                LastEventLog = @log,
                UpdatedAt = SYSDATETIMEOFFSET()
            WHERE MissionId = @id;
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", missionId);
        cmd.Parameters.AddWithValue("@phase", (byte)phase);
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
        var result = (int)(await cmd.ExecuteScalarAsync(ct) ?? 0);
        return result == 1;
    }

    public async Task IncrementWorkerRestartsAsync(CancellationToken ct = default)
    {
        const string sql = """
            UPDATE dbo.CatMissions
            SET WorkerRestartsSurvived = WorkerRestartsSurvived + 1,
                LastEventLog = N'⚡ Worker restarted after a crash! WJb v2 restored the transaction from SQL Server.'
            WHERE Phase NOT IN (6, 7);
            """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<MissionTelemetry?> GetLatestMissionAsync(CancellationToken ct)
    {
        const string sql = """
        SELECT TOP 1 MissionId, CatName, Phase, FuelPercent, OxygenPercent, HullDamaged,
               CraterMissionDone, ChaosEventsSurvived, WorkerRestartsSurvived, LastEventLog, UpdatedAt
        FROM dbo.CatMissions
        ORDER BY UpdatedAt DESC;
        """;

        await using var conn = new SqlConnection(connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        return new MissionTelemetry(
            MissionId: reader.GetGuid(0),
            CatName: reader.GetString(1),
            Phase: (MissionPhase)reader.GetByte(2),
            FuelPercent: reader.GetInt32(3),
            OxygenPercent: reader.GetInt32(4),
            HullDamaged: reader.GetBoolean(5),
            CraterMissionDone: reader.GetBoolean(6),
            ChaosEventsSurvived: reader.GetInt32(7),
            WorkerRestartsSurvived: reader.GetInt32(8),
            LastEventLog: reader.GetString(9),
            UpdatedAt: reader.GetDateTimeOffset(10)
        );
    }

}
