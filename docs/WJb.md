# WJb v2

**WJb v2** is a **NativeAOT-first**, **zero-dependency** background job scheduler and high-throughput message engine for **.NET 10+**.

Powered by Roslyn Source Generators and C# Interceptors — zero runtime reflection, zero assembly scanning, and flat Structure-of-Arrays (SoA) state management.

## Design Goals

* **NativeAOT First** — Full `PublishAot=true` and trimming compatibility with zero warnings.
* **Source Generator First** — Compile-time handler interception (`Map<T>` / `Schedule`) with zero boxing on the hot path.
* **Zero Core Dependencies** — `WJb` depends strictly on the .NET 10+ BCL (no `Microsoft.Extensions.*` overhead).
* **Deterministic & High Throughput** — Flat array state tables, lock-free queues, and batching.
* **No Runtime Reflection & No Assembly Scanning** — Predictable startup and low memory footprint.

## Packages

| Package | Description | Dependencies |
| :--- | :--- | :--- |
| **`WJb`** | Core runtime, scheduler, channels, and bundled Roslyn Source Generator | **None** (Pure .NET 10+ BCL) |
| **`WJb.SqlServer`** | Durable SQL Server storage provider with atomic lease fencing tokens and batching | `WJb`, `Microsoft.Data.SqlClient` |
| **`WJb.UI`** | Lightweight embedded Admin Dashboard, live pause/resume/trigger controls, DLQ recovery & Native AOT JSON endpoints | `WJb` |

## Quick Start

```bash
dotnet add package WJb
```

### 1. Minimal App (`WJbApp` — Run & Exit When Idle)

Ideal for console utilities, batch processors, CLI tools, and compile-time workflows — `RunAsync()` executes all enqueued jobs, declarative return-based continuations, and scheduled retries, then exits automatically once idle:

```csharp
using WJb;

public readonly record struct EmailPayload(string To);
public readonly record struct LogPayload(string Message);

await using var app = WJbApp.Create();

// Compile-time intercepted handlers with zero-closure continuation and retry support
app.Map<EmailPayload>((EmailPayload email) =>
{
    Console.WriteLine($"[Action] SendEmail -> {email.To}");
    return new LogPayload($"Email sent to {email.To}");
})
.WithRetry(maxRetries: 3, delay: TimeSpan.FromSeconds(1));

app.Map<LogPayload>((LogPayload log) =>
{
    Console.WriteLine($"[Action] Log -> {log.Message}");
});

await app.EnqueueAsync(new EmailPayload("user@test.com"));
await app.RunAsync();
```

### 2. Long-Running Background Host (`WJbHost` — Cron, Intervals & Batching)

For background services and daemons running recurring schedules alongside high-throughput queues:

```csharp
using WJb;

public readonly record struct OrderCreated(long OrderId, decimal Amount);

await using var host = WJbHost.Create(builder =>
{
    // High-throughput payload handler
    builder.Map<OrderCreated>(static (OrderCreated order) =>
    {
        Console.WriteLine($"Processing order #{order.OrderId} for {order.Amount:C}");
    });

    // Recurring scheduled job (interval)
    builder.Schedule("cleanup-cache", TimeSpan.FromMinutes(5), static () =>
    {
        Console.WriteLine("Cache cleaned.");
    });

    // 5-field UTC Cron schedule with retries and concurrency limit
    builder.Schedule("daily-report", static (_, _) =>
    {
        Console.WriteLine("Generating UTC report...");
        return ValueTask.FromResult(ActionResult.Success());
    })
    .MaxConcurrency(1)
    .Retry(count: 3, delay: TimeSpan.FromSeconds(5))
    .Cron("0 3 * * *");
});

await host.StartAsync();

// Single or high-throughput batch enqueue
await host.EnqueueAsync(new OrderCreated(1001, 49.90m));
await host.EnqueueBatchAsync(
[
    new OrderCreated(1002, 19.00m),
    new OrderCreated(1003, 99.50m)
]);

await host.StopAsync();
```

## Delivery & Persistence Modes

```bash
dotnet add package WJb.SqlServer
```

```text
MemoryJobStateStorage  ──▶  FileJobStateStorage  ──▶  SqlServerStorageProvider
```

Runtime components are completely decoupled from storage implementations:

* **`JobDeliveryMode.InMemory`** — Maximum throughput via lock-free in-memory channels.
* **`JobDeliveryMode.Hybrid`** — Instant in-memory execution with background write-behind persistence to durable storage.
* **`JobDeliveryMode.Durable`** — Crash-safe persistence with atomic lease fencing tokens (`FencingToken`) for multi-instance deployments.

## Architecture & Execution Flow

```text
Scheduler / MappedJobChannel
           │
           ▼
      Dispatcher
           │
           ▼
    ChannelRunQueue
           │
           ▼
    Worker / WorkerPool
           │
           ▼
      JobExecutor ──▶ ActionResult / Continuation
                          │
            ┌─────────────┴─────────────┐
            ▼                           ▼
         Success                     Failure
            │                           │
            ▼                           ▼
  Save State & Enqueue Next      FailureCount++
                                        │
                                        ▼
                                 RetryScheduler
                                        │
                                        ▼
                                  NextRunTicks
```
---

## Observability & Progress Reporting

WJb v2 includes zero-allocation **`System.Diagnostics.Metrics`** (`Meter: "WJb"`) out of the box, plus opt-in per-job **`IProgress<T>`** reporting with zero overhead when unused:

```csharp
using WJb;

public readonly record struct ExportJob(int TotalRows);

await using var host = WJbHost.Create(builder =>
{
    builder.Map<ExportJob, int>(async (ExportJob job, IProgress<int>? progress, CancellationToken ct) =>
    {
        for (var pct = 25; pct <= 100; pct += 25)
        {
            await Task.Delay(50, ct);
            progress?.Report(pct);
        }
    });
});

await host.StartAsync();

// Enqueue with live progress updates (or omit progress for zero-overhead fast path)
var progress = new Progress<int>(pct => Console.WriteLine($"Export progress: {pct}%"));
await host.EnqueueAsync(new ExportJob(10_000), progress);

await host.StopAsync();
```

Monitor live throughput, queue depth, failure rate, and latency histograms via `dotnet-counters`:

```bash
dotnet-counters monitor --process-id <PID> --counters WJb
```

## Performance

In-memory execution pipeline benchmark (Native AOT):

```text
Messages   : 1,000,000
Elapsed    : 233–240 ms
Throughput : ~4,150,000 – 4,277,941 jobs/sec
```

**Configuration:** `Release` | `.NET 10+` | `Native AOT` | `In-Memory Queue & State` | `Zero Reflection`

*(Note: This benchmark measures core execution pipeline throughput without external network/database I/O).*

## Quality & Roadmap

* **Test Suite:** 221 passing xUnit v3 tests (193 core/workflow/UI tests + 28 SQL Server integration, durable workflow, concurrency, admin triage, lease heartbeat, and Native AOT packaging tests).

### Completed in v2.0.0
- [x] Core Runtime (Scheduler, Dispatcher, RunQueue, WorkerPool, RetryScheduler)
- [x] Minimal Console & Workflow API (`WJbApp` with auto-exit on idle and `.WithRetry(...)`)
- [x] Compile-Time Workflows, Conditional Stopping (`TNext?`), Branching & Parallel Fan-Out (`(T1?, T2?, ...)`)
- [x] Flat Structure-of-Arrays (SoA) `JobStateTable`
- [x] Zero-Allocation 5-Field UTC Cron Scheduling & Fluent `ScheduleBuilder` Validation
- [x] Roslyn Source Generator & Compile-Time Interceptors (bundled in `WJb`)
- [x] `InMemory`, `Hybrid` (Write-Behind), and `Durable` Delivery Modes
- [x] Batch Enqueue API (`EnqueueBatchAsync`)
- [x] Built-in `System.Diagnostics.Metrics` (`Meter: "WJb"`) & Opt-In `IProgress<T>` Reporting
- [x] Admin & Dead-Letter Queue (DLQ) API (`host.Admin`: live per-job stats, pause/resume, DLQ inspection, staggered requeue, and purge)
- [x] SQL Server Durable Storage Provider with Fencing Tokens & Automatic Lease Heartbeat
- [x] Lightweight Admin & Monitoring Dashboard (`WJb.UI`) with Native AOT JSON Endpoints
- [x] Native AOT E2E Verification (`PublishAot=true`) on .NET 10+

### Future
- [ ] Transactional Atomic Batch Commit (`AcknowledgeAndEnqueueBatchAsync`) for SQL Server Durable Continuations
- [ ] Multi-Partition Cluster Coordinator

---

### What's New
- **Zero-Dependency Core (`WJb`):** Built strictly on the .NET 10+ BCL with bundled Roslyn Source Generators and compile-time interceptors (`Map<T>`, `Schedule`) — zero runtime reflection and zero assembly scanning.
- **Minimalist `WJbApp` & Full `WJbHost`:** Use `WJbApp` for instant console/script execution that drains and exits automatically, or `WJbHost` for long-running background workers.
- **Compile-Time Workflows, Branching & Fan-Out:** Return `TNext` to chain steps with zero closures, return `null` (`TNext?`) to halt cleanly, or return a value tuple `(T1?, T2?, ...)` for saga compensation branching and parallel fan-out—unrolled at compile time with zero boxing.
- **High-Throughput Execution Pipeline:** Flat Structure-of-Arrays (`JobStateTable`), bounded lock-free `ChannelRunQueue`, `WorkerPool`, and batch ingestion (`EnqueueBatchAsync`) reaching **~4.2M jobs/sec** under Native AOT.
- **Pluggable Delivery Modes:** Seamless switching between `InMemory`, `Hybrid` (write-behind persistence via `HybridWriteBehindTracker`), and `Durable` (crash-safe execution with atomic `FencingToken` leases and automatic lease heartbeat).
- **Admin & Dead-Letter Queue (DLQ) Operations (`host.Admin`):** Inspect per-job queue depth and DLQ counts (`GetStatsAsync`), pause or resume specific job types (`PauseAsync<T>` / `ResumeAsync<T>`), inspect failed payloads (`GetFailedAsync`), perform staggered recovery (`RequeueFailedAsync` with `maxCount` and `delayTicks`), or purge poison messages (`PurgeFailedAsync`).
- **Scheduling & Resilience:** Support for `RunOnce`, `RunIn`, interval schedules, zero-allocation 5-field UTC `Cron` expressions, fail-fast builder validation, and configurable retry policies.
- **SQL Server Provider (`WJb.SqlServer`):** Dedicated storage package powered by `Microsoft.Data.SqlClient` for multi-instance distributed deployments.
- **Lightweight Admin Dashboard (`WJb.UI`):** Embedded dark-mode dashboard and Native AOT JSON endpoints (`/wjb`, `/wjb/api/status`, `/wjb/api/admin/stats`, `/wjb/api/admin/failed`, pause/resume controls, manual triggers, and full DLQ management) with zero external dependencies.
- **Built-in Observability & Opt-In Progress:** Native `System.Diagnostics.Metrics` (`wjb.jobs.enqueued`, `wjb.jobs.completed`, `wjb.jobs.failed`, `wjb.jobs.active`, `wjb.jobs.duration`) compatible with `dotnet-counters` and OpenTelemetry, plus zero-overhead per-job `IProgress<T>` via `Map<TPayload, TProgress>`.

## License

**WJb v2** is commercial, proprietary software. Any installation, development, evaluation, or production use requires a valid paid **Commercial License** (**Solo License** or **Organization License**) from Oleksandr Viktor (UkrGuru).

- **Solo License:** Perpetual license for one individual developer across personal, commercial, and client projects.
- **Organization License:** Perpetual license for teams and organizations across internal and commercial deployments.
