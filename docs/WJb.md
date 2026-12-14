# WJb v2

**WJb v2** is a **NativeAOT-first**, **zero-dependency** background job scheduler and high-throughput message engine for **.NET 11 (C# 15)**.

Powered by Roslyn Source Generators and C# Interceptors — zero runtime reflection, zero assembly scanning, and flat Structure-of-Arrays (SoA) state management.

## Design Goals

* **NativeAOT First** — Full `PublishAot=true` and trimming compatibility with zero warnings.
* **Source Generator First** — Compile-time handler interception (`Map<T>` / `Schedule`) with zero boxing on the hot path.
* **Zero Core Dependencies** — `WJb` depends strictly on the .NET 11 BCL.
* **Deterministic & High Throughput** — Flat array state tables, lock-free queues, and batching.
* **No Runtime Reflection & No Assembly Scanning** — Predictable startup and low memory footprint.

## Packages

| Package | Description | Dependencies |
| :--- | :--- | :--- |
| **`WJb`** | Core runtime, scheduler, channels, and bundled C# 15 Source Generator | **None** (Pure .NET 11 BCL) |
| **`WJb.SqlServer`** | Durable SQL Server storage provider with atomic lease fencing tokens and batching | `WJb`, `Microsoft.Data.SqlClient` |

## Quick Start

```bash
dotnet add package WJb
```

### 1. Minimal App (`WJbApp` — Run & Exit When Idle)

Ideal for console utilities, batch processors, CLI tools, and integration workflows — `RunAsync()` executes all enqueued jobs, chained steps, and scheduled retries, then exits automatically once idle:

```csharp
using WJb;

public sealed record EmailPayload(string To);
public sealed record LogPayload(string Message);

await using var app = WJbApp.Create();

// Compile-time intercepted handlers with retry support (zero reflection, AOT-safe)
app.Map<EmailPayload>(async (EmailPayload email, CancellationToken ct) =>
{
    Console.WriteLine($"[Action] SendEmail -> {email.To}");
    await app.EnqueueAsync(new LogPayload($"Email sent to {email.To}"), ct);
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
      JobExecutor ──▶ ActionResult
                          │
            ┌─────────────┴─────────────┐
            ▼                           ▼
         Success                     Failure
            │                           │
            ▼                           ▼
       Save State               FailureCount++
                                        │
                                        ▼
                                 RetryScheduler
                                        │
                                        ▼
                                  NextRunTicks
```

## Performance

In-memory execution pipeline benchmark (Native AOT):

```text
Messages   : 1,000,000
Elapsed    : 233–240 ms
Throughput : ~4,150,000 – 4,277,941 jobs/sec
```

**Configuration:** `Release` | `.NET 11` | `Native AOT` | `In-Memory Queue & State` | `Zero Reflection`

*(Note: This benchmark measures core execution pipeline throughput without external network/database I/O).*

## Quality & Roadmap

* **Test Suite:** 136 passing xUnit v3 tests (Unit, Hardening & Edge-Cases, Contracts, Concurrency, Integration, Resilience, `WJbApp`, and Native AOT Packaging).

### Completed in v2.0.0
- [x] Core Runtime (Scheduler, Dispatcher, RunQueue, WorkerPool, RetryScheduler)
- [x] Minimal Console & Workflow API (`WJbApp` with auto-exit on idle and `.WithRetry(...)`)
- [x] Flat Structure-of-Arrays (SoA) `JobStateTable`
- [x] Zero-Allocation 5-Field UTC Cron Scheduling & Fluent `ScheduleBuilder` Validation
- [x] C# 15 Source Generator & Compile-Time Interceptors (bundled in `WJb`)
- [x] `InMemory`, `Hybrid` (Write-Behind), and `Durable` Delivery Modes
- [x] Batch Enqueue API (`EnqueueBatchAsync`)
- [x] SQL Server Durable Storage Provider with Fencing Tokens
- [x] Native AOT E2E Verification (`PublishAot=true`)

### Future
- [ ] Multi-Partition Cluster Coordinator
- [ ] Metrics & OpenTelemetry Integration
- [ ] Lightweight Monitoring Dashboard

---

## Release Notes — v2.0.0

First major release of **WJb v2**, re-architected from the ground up for **.NET 11 (C# 15)** and **Native AOT**.

### What's New
- **Zero-Dependency Core (`WJb`):** Built strictly on the .NET 11 BCL with bundled C# 15 Source Generators and compile-time interceptors (`Map<T>`, `Schedule`) — zero runtime reflection and zero assembly scanning.
- **Minimalist `WJbApp` & Full `WJbHost`:** Use `WJbApp` for instant console/script execution that drains and exits automatically, or `WJbHost` for long-running background workers.
- **High-Throughput Execution Pipeline:** Flat Structure-of-Arrays (`JobStateTable`), bounded lock-free `ChannelRunQueue`, `WorkerPool`, and batch ingestion (`EnqueueBatchAsync`) reaching **~4.2M jobs/sec** under Native AOT.
- **Pluggable Delivery Modes:** Seamless switching between `InMemory`, `Hybrid` (write-behind persistence via `HybridWriteBehindTracker`), and `Durable` (crash-safe execution with atomic `FencingToken` leases).
- **Scheduling & Resilience:** Support for `RunOnce`, `RunIn`, interval schedules, zero-allocation 5-field UTC `Cron` expressions, fail-fast builder validation, and configurable retry policies.
- **SQL Server Provider (`WJb.SqlServer`):** Dedicated storage package powered by `Microsoft.Data.SqlClient` for multi-instance distributed deployments.

## License

**WJb v2** is commercial, proprietary software. Any installation, development, evaluation, or production use requires a valid paid **Commercial License** (**Solo License** or **Organization License**) from Oleksandr Viktor (UkrGuru).

- **Solo License:** Perpetual license for one individual developer across personal, commercial, and client projects.
- **Organization License:** Perpetual license for unlimited developers within a single company, including full access to the private source code and test suite.

Obtain a license at [wjb.pro](https://wjb.pro) or [ukrguru.com](https://ukrguru.com). See the included `LICENSE` file for full terms.
