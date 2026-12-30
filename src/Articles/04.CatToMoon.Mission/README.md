# Cat-to-Moon Mission Control (`WJb v2` + `.NET 11` + Blazor PWA)

An interactive, fault-tolerant demo showcasing how **WJb v2** orchestrates multi-step background workflows with atomic SQL Server continuations, dynamic workflow branching, offline client command buffering (IndexedDB), and zero-data-loss crash recovery on **.NET 11 / C# 15**.

## Architecture Highlights

- **Zero-Reflection & Native AOT-Ready (`net11.0`)**: All job payloads and telemetry models use `readonly record struct` and compile-time `JsonSerializerContext` source generation.
- **Thin Blazor WebAssembly PWA (`CatToMoon.Client.Pwa`)**:
  - Contains zero references to proprietary server assemblies (`WJb.dll` stays strictly on the server).
  - Supports **Simulated Offline Mode**: operator commands (`Trigger Meteorite`, `Refuel`, `O2 Patch`, `Kill Worker Process`) are queued locally in browser **IndexedDB** and synced idempotently once connectivity is restored.
- **Atomic Continuations & Dynamic Branching (`CatToMoon.Server`)**:
  - Each flight stage (`Launch` -> `LunarTransit` -> `LunarLanding` -> `CraterMission` -> `ReturnEarth`) chains cleanly via WJb v2 continuations backed by `WJb.SqlServer`.
  - Random or operator-triggered micrometeorites dynamically reroute the execution graph to an emergency `RepairHullPayload` job before resuming descent.
- **Chaos & Crash Recovery**:
  - Clicking **Kill Worker Process** invokes `Environment.FailFast` mid-flight.
  - Upon worker restart (after the configured 5-second `LeaseDuration`), `WJb.SqlServer` automatically reclaims the in-flight transaction and brings the astronaut cat safely back to Earth.
- **Live Queue Telemetry**: Includes the built-in `WJb.UI` dashboard mounted at `/wjb`.

## Project Structure

- `CatToMoon.Shared` — Zero-allocation `readonly record struct` contracts and AOT JSON source-generation context.
- `CatToMoon.Client.Pwa` — Standalone Blazor WebAssembly PWA with a lightweight JS Interop IndexedDB command buffer.
- `CatToMoon.Server` — ASP.NET Core `.NET 11` host running `WJb v2`, `WJb.SqlServer`, `WJb.UI` (`/wjb`), and idempotent Minimal API endpoints.

## Running the Demo

1. Ensure SQL Server (or LocalDB) is running and check the connection string in `CatToMoon.Server/appsettings.json`.
2. Start the server host:
   ```bash
   dotnet run --project CatToMoon.Server
   ```
3. Open the Mission Control PWA in your browser (`https://localhost:52559`) and click **Open WJb v2 Dashboard** (`/wjb`) in a second tab to watch SQL-backed job orchestration in real time.
