# 04. Cat-to-Moon Mission Control (Blazor PWA + WJb v2 + SQL Server)

> **Live Demo:** Launch your own astronaut cat directly in your browser at **[https://wjb.pro](https://wjb.pro)** — simulate offline IndexedDB command buffering, trigger micrometeorite reroutes, inject worker crashes, and watch the live multi-pilot spaceport board.

Demonstrates how to build a fault-tolerant, multi-user mission simulator powered by **WJb v2**, **SQL Server**, and a thin **Blazor WebAssembly PWA** on **.NET 11 / C# 15** (`moon.wjb.pro`):

* **Zero-IP-Leak Thin PWA (`CatToMoon.Client.Pwa`)**: Keeps `WJb.dll` and `WJb.SqlServer.dll` strictly on the server while assigning each visitor an isolated, persistent `PilotId` in `localStorage`.
* **Offline Command Queue (IndexedDB)**: Buffers operator commands (`Trigger Meteorite`, `Refuel`, `O2 Patch`, `Inject Worker Crash`) locally in browser **IndexedDB** during network outages and flushes them idempotently (`CommandId` deduplication) upon reconnection.
* **Atomic Continuations & Dynamic Branching (`CatToMoon.Server`)**: Chains durable flight stages (`Launch` → `LunarTransit` → `LunarLanding` → `CraterMission` → `ReturnEarth`) via compile-time `readonly record struct` payloads and dynamically reroutes the graph to `RepairHullPayload` on micrometeorite impacts.
* **Durable + Hybrid Execution & Built-In UI**: Combines `JobDeliveryMode.Durable` state transitions with high-frequency `JobDeliveryMode.Hybrid` telemetry pings (`TelemetryPingPayload`), hourly recurring cleanup (`wjb.Schedule(...).EveryHours(1)`), and the zero-reflection **`WJb.UI`** dashboard at `/wjb`.
* **Automated Chaos & Concurrency Tests (`CatToMoon.Tests`)**: Includes xUnit v3 integration tests verifying command idempotency, cross-pilot isolation, crash-retry recovery, and 20 simultaneous flights without SQL deadlocks.

## Run

1. Ensure SQL Server or LocalDB is running (default connection string in `CatToMoon.Server/appsettings.json` targets `(localdb)\mssqllocaldb2025`; schema tables are created automatically on startup via `AutoCreateSchema = true`).
2. Start the host server:

```bash
dotnet run --project src/Articles/04.CatToMoon.Mission/CatToMoon.Server
```

3. Open **`https://localhost:52559`** (or the console URL printed on startup), enter an astronaut cat name, and click **Launch My Cat to Moon**.
4. Toggle **Simulate Offline Mode**, queue several chaos commands into **IndexedDB**, and uncheck it to watch idempotent batch synchronization.
5. Click **Inject Worker Crash (Retry)** mid-flight to verify automatic lease recovery and retry tracking in the **Flight Recorder Log**, and inspect the live queue at **`/wjb`**.
6. Run the xUnit v3 integration test suite to verify 20 concurrent missions and chaos invariants:

```bash
dotnet test src/Articles/04.CatToMoon.Mission/CatToMoon.Tests
```

## Sample Output

### Dynamic Workflow Rerouting (`HullRepair`) & Offline Queue Sync
![Cat-to-Moon Dynamic Rerouting & Offline Sync](../../../assets/article-04-01.jpg)

### Crater Mission Completion, Safe Splashdown (`LandedSafely`) & Spaceport Board
![Cat-to-Moon Splashdown & Spaceport Board](../../../assets/article-04-02.jpg)

### Built-in `WJb.UI` Native AOT Dashboard (`/wjb`)
![Cat-to-Moon WJb Dashboard](../../../assets/article-04-03.jpg)
