using System.Text.Json.Serialization;

namespace CatToMoon.Server.Jobs;

// Шаг 1: Старт с космодрома
public readonly record struct LaunchPayload(Guid MissionId, string CatName);

// Шаг 2: Выход на орбиту и перелет к Луне (тут возможен метеорит!)
public readonly record struct LunarTransitPayload(Guid MissionId, int Attempt = 1);

// Ветвление: Экстренный ремонт обшивки в космосе (если прилетел метеорит)
public readonly record struct RepairHullPayload(Guid MissionId, string DamageType);

// Шаг 3: Посадка в кратер
public readonly record struct LunarLandingPayload(Guid MissionId);

// Шаг 4: Главная цель миссии (кот делает свои дела в кратере)
public readonly record struct CraterMissionPayload(Guid MissionId);

// Шаг 5: Возврат домой и приводнение
public readonly record struct ReturnEarthPayload(Guid MissionId);

// Телеметрия (Hybrid mode — батчится в SQL Server без тормозов)
public readonly record struct TelemetryPingPayload(Guid MissionId, int Oxygen, int Fuel, string Note);

[JsonSerializable(typeof(LaunchPayload))]
[JsonSerializable(typeof(LunarTransitPayload))]
[JsonSerializable(typeof(RepairHullPayload))]
[JsonSerializable(typeof(LunarLandingPayload))]
[JsonSerializable(typeof(CraterMissionPayload))]
[JsonSerializable(typeof(ReturnEarthPayload))]
[JsonSerializable(typeof(TelemetryPingPayload))]
public partial class ServerJobsJsonContext : JsonSerializerContext;
