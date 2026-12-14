# WJb v2 — Official Demo & Examples

> **Licensing & Package Access:** This repository showcases the full source code, API surface, and benchmarks for **WJb v2**. The compiled packages (`WJb` with built-in `WJb.Generators`, and `WJb.SqlServer`) are commercial software distributed via the **WJb.Pro Downloads Portal** at [wjb.pro](https://wjb.pro). There are **no runtime license checks or phone-home telemetry** in the binaries — a perpetual license simply grants portal access to download the signed `.nupkg` files.

Interactive examples, Native AOT samples, SQL Server clustering demos, and throughput benchmarks for **WJb v2** — a **NativeAOT-first**, **zero-dependency** background job scheduler and high-throughput message engine for **.NET 11 (C# 15)**.

> **Looking for WJb v1.x?** See the legacy demo repository at [UkrGuru/WJb.Demo](https://github.com).

## Repository Structure

| Project | Description | Key Highlights |
| :--- | :--- | :--- |
| **[`01.QuickStart.Console`](src/01.QuickStart.Console)** | Minimalist workflow using `WJbApp` | Zero external dependencies, chained jobs (`EmailPayload` -> `LogPayload`), auto-exit on idle |
| **[`02.NativeAot.Worker`](src/02.NativeAot.Worker)** | Background worker compiled with `<PublishAot>true</PublishAot>` | **0 trimming/AOT warnings**, **< 1 ms cold boot**, recurring `Schedule` + `Map<T>` |
| **[`03.SqlServer.Cluster`](src/03.SqlServer.Cluster)** | Multi-node durable cluster on `WJb.SqlServer` | Competing nodes (`Node-A` & `Node-B`), `UPDLOCK/READPAST` atomic dequeue, zero duplicates |
| **[`04.Benchmarks`](src/04.Benchmarks)** | In-memory throughput & memory allocation benchmark | **2.25M+ jobs/sec** (JIT) / **4.2M+ jobs/sec** (Native AOT), **0.55 B/op** (zero hot-path allocations) |

---

## Quick Preview: `WJbApp` (Minimal Console & Workflow API)

```csharp
using WJb;

await using var app = WJbApp.Create();

app.Map<EmailPayload>(async (EmailPayload email, CancellationToken ct) =>
{
    Console.WriteLine($"[Action] SendEmail -> {email.To}");
    await app.EnqueueAsync(new LogPayload($"Email sent to {email.To}"), ct);
});

app.Map<LogPayload>((LogPayload log) =>
{
    Console.WriteLine($"[Action] Log -> {log.Message}");
});

await app.EnqueueAsync(new EmailPayload("user@test.com"));
await app.RunAsync(); // Drains all queued & chained jobs, then exits automatically
```

---

## Measured Performance (.NET 11)

### 1. Native AOT Cold Start (`02.NativeAot.Worker`)
* **Build:** `dotnet publish -c Release -r win-x64` (`PublishAot=true`, `TreatWarningsAsErrors=true`)
* **Trimming / AOT Warnings:** `0`
* **Cold Boot Time:** `0.77 ms`

### 2. In-Memory Throughput & Allocations (`04.Benchmarks`)
```text
Messages   : 1,000,000
Batch Size : 1,000
Elapsed    : 444.14 ms
Throughput : 2,251,529 jobs/sec
Allocated  : 550,200 bytes (0.55 B/op)
```
*(Under Native AOT `Release`, throughput reaches **~4.2M jobs/sec**).*

---

## Running the Demos

### Prerequisites
* A valid **WJb v2** perpetual license (`License ID` + `Email` from your purchase receipt) to access the [WJb.Pro Downloads Portal](https://wjb.pro)
* [.NET 11 SDK](https://microsoft.com)
* SQL Server or SQL Server LocalDB (only required for `03.SqlServer.Cluster`)

### Setup Local Package Feed
1. Log in to the **WJb.Pro Downloads Portal** at [wjb.pro](https://wjb.pro) using your `License ID` and `Email`.
2. Download the strong-name signed `.nupkg` files (`WJb` and `WJb.SqlServer`) into a local `./packages` folder in the repository root.
3. Add a `nuget.config` file in the root directory pointing to `./packages` (or register the local source via CLI):

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <add key="WJb-Local" value="./packages" />
  </packageSources>
</configuration>
```

### Run via CLI
```bash
# 1. Minimalist Quick Start
dotnet run --project src/01.QuickStart.Console -c Release

# 2. Native AOT Worker (Publish & Run Native Executable)
dotnet publish src/02.NativeAot.Worker -c Release -r win-x64
./src/02.NativeAot.Worker/bin/Release/net11.0/win-x64/publish/02.NativeAot.Worker.exe

# 3. Multi-Node SQL Server Cluster
dotnet run --project src/03.SqlServer.Cluster -c Release

# 4. 1M Messages Throughput Benchmark
dotnet run --project src/04.Benchmarks -c Release
```

---

## Package Documentation

* **[`WJb` Core Engine & Generators](docs/WJb.md)** — Full overview of `WJbApp`, `WJbHost`, Cron scheduling, SoA state architecture, and delivery modes (`InMemory`, `Hybrid`, `Durable`).
* **[`WJb.SqlServer` Storage Provider](docs/WJb.SqlServer.md)** — Durable SQL Server persistence, atomic lease fencing tokens, and cluster configuration.

---

## Licensing & Links

* **Official Website, Docs & Downloads Portal:** [wjb.pro](https://wjb.pro)
* **Author:** Oleksandr Viktor ([ukrguru.com](https://ukrguru.com))
* **Demo Repository License:** MIT (see `LICENSE`). The `WJb` (includes `WJb.Generators`) and `WJb.SqlServer` packages are perpetual commercial software with zero runtime DRM.
