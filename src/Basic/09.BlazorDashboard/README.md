# 04. Cat-to-Moon Mission Control (Blazor PWA + WJb v2 + SQL Server)

Demonstrates how to build a fault-tolerant, multi-user mission simulator powered by **WJb v2**, **SQL Server**, and a thin **Blazor WebAssembly PWA** on **.NET 11 / C# 15** (`moon.wjb.pro`):

* **Zero-IP-Leak Thin PWA (`CatToMoon.Client.Pwa`)**: Keeps `WJb.dll` and `WJb.SqlServer.dll` strictly on the server while assigning each visitor a persistent `PilotId` in `localStorage`.
* **Offline Command Queue (IndexedDB)**: Buffers operator commands (`Trigger Meteorite`, `Refuel`, `O2 Patch`, `Inject Worker Crash`) locally in browser **IndexedDB** during simulated network outages and flushes them idempotently upon reconnection.
* **Atomic Continuations & Dynamic Branching (`CatToMoon.Server`)**: Chains flight stages (`Launch` → `LunarTransit` → `LunarLanding` → `CraterMission` → `ReturnEarth`) via compile-time `readonly record struct` payloads and dynamically reroutes the graph to `RepairHullPayload` on micrometeorite impacts.
* **Flight Recorder & Multi-Pilot Spaceport Board**: Persists full step-by-step telemetry logs in SQL Server (`CatMissionLogs`), runs hourly recurring cleanup (`wjb.Schedule(...).EveryHours(1)`), and exposes the built-in **`WJb.UI`** dashboard at `/wjb`.
* **Automated Chaos & Concurrency Tests (`CatToMoon.Tests`)**: Includes xUnit v3 integration tests verifying idempotency, pilot isolation, crash-retry recovery, and 20 simultaneous flights without SQL deadlocks.

## Run

```bash
dotnet run --project src/Articles/04.CatToMoon.Mission/CatToMoon.Server
```

1. Open **`https://localhost:52559`** (or the console URL printed on startup) in your browser and enter an astronaut cat name to launch.
2. Toggle **Simulate Offline Mode**, queue several chaos commands into **IndexedDB**, and uncheck it to watch idempotent batch synchronization.
3. Click **💥 Inject Worker Crash (Retry)** mid-flight to verify fault recovery in the **Flight Recorder Log** and inspect the live queue at **`/wjb`**.
4. Run the integration test suite (`dotnet test src/Articles/04.CatToMoon.Mission/CatToMoon.Tests`) to verify 20 concurrent missions and chaos invariants.

## Sample Output

### Mid-Flight Chaos, Offline IndexedDB Queue & Crash Recovery
![Cat-to-Moon Flight Chaos & Recovery](../../../assets/article-04-01.jpg)

### Safe Splashdown (`LandedSafely`) & Multi-Pilot Spaceport Board
![Cat-to-Moon Splashdown & Spaceport Board](../../../assets/article-04-02.jpg)

### Built-in `WJb.UI` Dashboard (`/wjb`)
![Cat-to-Moon WJb Dashboard](../../../assets/article-04-03.jpg)
