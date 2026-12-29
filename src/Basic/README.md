# Basic Examples & Benchmarks (`src/Basic`)

Progressive, runnable samples for **WJb v2** on **.NET 10 LTS** and **.NET 11 (C# 15)**. Each subfolder contains its own detailed `README.md`, architecture notes, and specific CLI flags.

---

## Sample Projects

* **[`01.QuickStart.Console`](01.QuickStart.Console)** — Minimal console setup showing job chaining and automatic shutdown when idle.
* **[`02.NativeAot.Worker`](02.NativeAot.Worker)** — Ahead-of-time compiled background service featuring recurring schedules and zero trim warnings.
* **[`03.SqlServer.Cluster`](03.SqlServer.Cluster)** — Multi-instance durable processing using atomic SQL locking to prevent duplicate execution.
* **[`04.Benchmarks`](04.Benchmarks)** — High-volume memory and speed test measuring batched message dispatch and multi-step workflows.
* **[`05.CryptoProbe.Aot`](05.CryptoProbe.Aot)** — Real-time WebSocket market feed and technical indicator pipeline compiled with Native AOT.
* **[`06.Observability.Counters`](06.Observability.Counters)** — Live `System.Diagnostics.Metrics` (`dotnet-counters`) telemetry and opt-in `IProgress<T>` reporting.
* **[`07.Dashboard.Aot`](07.Dashboard.Aot)** — Zero-reflection Native AOT admin dashboard (`WJb.UI`), live pause/resume controls, and DLQ triage.
* **[`08.WebApiProgress`](08.WebApiProgress)** — Native AOT-ready Minimal Web API combining `services.AddWJb(...)`, `IWJbClient`, and `IProgress<T>` polling via `.http` requests.
* **[`09.BlazorDashboard`](09.BlazorDashboard)** — Blazor Server (`InteractiveServer`) integration injecting `IWJbClient` and `IWJbHost` directly to drive a 3-step workflow with live progress and date filtering.

---

## Summary Benchmarks (.NET 11)

* **Cold Startup (`02.NativeAot.Worker`):** `0.55 ms` on Windows x64 (`PublishAot=true`, 0 warnings).
* **JIT Throughput (`04.Benchmarks`):** `2.06M jobs/sec` (`485.19 ms` for 1M messages, `0.55 B/op`).
* **Native AOT Throughput (`04.Benchmarks`):** `3.37M jobs/sec` (`297.06 ms` for 1M messages, `0.27 B/op`).

---

## Quick Run Commands

Run any sample in Release mode from the repository root (see each project's own `README.md` for custom arguments and database setup):

    dotnet run --project src/Basic/01.QuickStart.Console -c Release
    dotnet publish src/Basic/02.NativeAot.Worker -c Release -r win-x64 -p:PublishAot=true
    dotnet run --project src/Basic/03.SqlServer.Cluster -c Release
    dotnet publish src/Basic/04.Benchmarks -c Release -f net11.0 -r win-x64 -p:PublishAot=true
    dotnet run --project src/Basic/05.CryptoProbe.Aot -c Release
    dotnet run --project src/Basic/06.Observability.Counters -c Release
    dotnet publish src/Basic/07.Dashboard.Aot -c Release -r win-x64 -p:PublishAot=true
    dotnet run --project src/Basic/08.WebApiProgress -c Release
    dotnet run --project src/Basic/09.BlazorDashboard -c Release
