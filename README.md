# WJb v2 — Official Demo & Examples

**NativeAOT-first**, **zero-dependency** background job scheduler and high-throughput message engine for **.NET 10 LTS & .NET 11 (C# 15)**.

* **Up to 3.37M jobs/sec** & **0.27 B/op** (Native AOT) · **12,624 durable steps/sec** on SQL Server
* **0.55 ms cold boot** with **0 trimming/AOT warnings**
* **Zero runtime reflection** — compile-time wiring via `WJb.Generators`
* **Zero external dependencies** — no DI container, `ILogger`, or ORM required

![WJb.UI Native AOT Dark-Mode Dashboard](assets/basic-07-02.jpg)

> **Packages & Licensing:** This repository is MIT-licensed and contains the full demo source code. The commercial `.nupkg` packages (`WJb`, `WJb.SqlServer`, `WJb.UI`) are distributed via [wjb.pro](https://wjb.pro) with **zero runtime DRM or telemetry**.

---

## Evaluate Without a License (No `.nupkg` Required)

You can inspect the generated C# interceptor code, architecture patterns, and benchmark results right away without installing commercial packages:

1. **Inspect Compile-Time Wiring:** Browse [`src/Articles/01.Interceptors.Aot`](src/Articles/01.Interceptors.Aot) or read the [WJb v2 Documentation](https://wjb.pro/docs) to see how `WJb.Generators` wires `app.Map<T>(...)` at compile time without reflection.
2. **Review Production Recipes:** Explore [Architectural Patterns](https://wjb.pro/patterns) for Atomic Continuation Commits, SQL Server outbox clustering, and DLQ recovery.
3. **Check Benchmark Methodology:** Compare Native AOT and JIT numbers against Quartz.NET and Hangfire in the [Benchmark Suite](https://wjb.pro/articles/benchmarks-comparison).

---

## Prerequisites & Package Setup (To Build & Run)

To compile and run the solutions locally, you need:

* **.NET 10 SDK (LTS)** or **.NET 11 SDK**
* **SQL Server / LocalDB** (only required for `03.SqlServer.Cluster` and SQL persistence samples)
* **Commercial `.nupkg` packages** (`WJb`, `WJb.SqlServer`, `WJb.UI`) from the [WJb.Pro Downloads Portal](https://wjb.pro/downloads)

### Quick Setup

1. Clone this repository:
   ```bash
   git clone https://github.com/UkrGuru/WJb.v2.Demo.git
   cd WJb.v2.Demo
   ```
2. Place your downloaded `.nupkg` files (`WJb.2.x.x.nupkg`, `WJb.SqlServer.2.x.x.nupkg`, `WJb.UI.2.x.x.nupkg`) into the local `./packages` folder (already configured in `nuget.config`).
3. Restore and run any sample:
   ```bash
   dotnet run --project src/Basic/01.QuickStart.Console
   ```

---

## Repository Map

| Folder / Project | What's Inside |
| :--- | :--- |
| **[`src/Basic`](src/Basic)** | Core scenarios, Native AOT workers, SQL Server clustering, benchmarks, and UI dashboard. |
| ↳ [`01.QuickStart.Console`](src/Basic/01.QuickStart.Console) | Minimal setup and in-memory job execution. |
| ↳ [`02.NativeAot.Worker`](src/Basic/02.NativeAot.Worker) | Standalone Native AOT background worker. |
| ↳ [`03.SqlServer.Cluster`](src/Basic/03.SqlServer.Cluster) | Multi-node durable persistence, Hybrid Mode, and atomic transactions. |
| ↳ [`04.Benchmarks`](src/Basic/04.Benchmarks) | Performance comparison suite (AOT & JIT). |
| ↳ [`05.CryptoProbe.Aot`](src/Basic/05.CryptoProbe.Aot) | High-throughput batch ingestion and live stream processing under AOT. |
| ↳ [`06.Observability.Counters`](src/Basic/06.Observability.Counters) | Live `System.Diagnostics.Metrics` (`dotnet-counters`) telemetry and opt-in `IProgress<T>` reporting. |
| ↳ [`07.Dashboard.Aot`](src/Basic/07.Dashboard.Aot) | ASP.NET Core DI (`AddWJb`) & built-in dark-mode monitoring UI (`MapWJbDashboard`) on Native AOT. |
| ↳ [`08.WebApiProgress`](src/Basic/08.WebApiProgress) | Native AOT-ready Minimal Web API with `IWJbClient` and real-time `IProgress<T>` polling via `.http`. |
| ↳ [`09.BlazorDashboard`](src/Basic/09.BlazorDashboard) | Blazor Server (`InteractiveServer`) integration driving a 3-step workflow with live progress and date filtering. |
| **[`src/Patterns`](src/Patterns)** | Production recipes for pipelines, outbox clustering, DLQ recovery, and migrations. |
| **[`src/Articles`](src/Articles)** | Companion code for technical deep-dives and compiler-generated interceptors. |

---

## Publishing as Native AOT

Any `.Aot` sample can be compiled into a single zero-reflection native binary with ~0.55 ms cold startup:

```bash
dotnet publish src/Basic/07.Dashboard.Aot -c Release -r win-x64 -p:PublishAot=true
```
*(Replace `win-x64` with `linux-x64` or `osx-arm64` for your target OS.)*

---

## Resources & Links

* **Website & Licensing:** [wjb.pro](https://wjb.pro)
* **Documentation:** [wjb.pro/docs](https://wjb.pro/docs)
* **Architecture Patterns:** [wjb.pro/patterns](https://wjb.pro/patterns)
* **License:** Demo source code is licensed under MIT. WJb v2 libraries require a commercial license from [wjb.pro](https://wjb.pro/license).

---

[![WJb v2.x on DevHunt](https://devhunt.org/badge/wjb-v2x.svg)](https://devhunt.org/tool/wjb-v2x)