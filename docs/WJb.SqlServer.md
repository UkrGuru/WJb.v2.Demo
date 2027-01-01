# WJb.SqlServer

Distributed, crash-safe **SQL Server** storage provider for **WJb v2** on **.NET 10+**.

Designed for multi-instance cluster deployments with monotonic **Fencing Tokens**, lock-free queue claiming (`UPDLOCK, READPAST, ROWLOCK`), **transactional atomic workflow continuations**, automatic payload lease heartbeats, persistent Dead-Letter Queue (DLQ), batch write-behind ingestion, and zero runtime reflection.

---

## Installation

```bash
dotnet add package WJb
dotnet add package WJb.SqlServer
```

---

## Quick Start

```csharp
using WJb;
using WJb.SqlServer;

public readonly record struct OrderCreated(long OrderId, decimal Amount);
public readonly record struct ReceiptRequested(long OrderId);

await using var host = WJbHost.Create(builder =>
{
    // Configure SQL Server persistence (auto-creates schema tables on startup by default)
    builder.UseSqlServer("Server=localhost;Database=MyApp;Trusted_Connection=True;TrustServerCertificate=True;");

    // Durable workflow step: persisted to SQL Server with transactional atomic continuation
    builder.Map<OrderCreated, ReceiptRequested>(
        async (OrderCreated order, CancellationToken ct) =>
        {
            Console.WriteLine($"Processing order #{order.OrderId} for {order.Amount:C}");
            await Task.CompletedTask;
            return new ReceiptRequested(order.OrderId);
        },
        JobDeliveryMode.Durable);

    builder.Map<ReceiptRequested>(
        (ReceiptRequested receipt) =>
        {
            Console.WriteLine($"Receipt queued for order #{receipt.OrderId}");
        },
        JobDeliveryMode.Durable);

    // Cluster-wide singleton recurring job protected by distributed leases
    builder.Schedule("reconcile-payments", static (_, _) =>
    {
        Console.WriteLine("Running distributed reconciliation...");
        return ValueTask.FromResult(ActionResult.Success());
    })
    .Cron("*/15 * * * *");
});

await host.StartAsync();

await host.EnqueueAsync(new OrderCreated(1001, 99.95m));

await host.StopAsync();
```

---

## Configuration Options

Use the overload `UseSqlServer(Action<SqlServerStorageOptions>)` to customize table names, lease timeouts, node identity, max delivery attempts, and payload retention:

```csharp
builder.UseSqlServer(options =>
{
    options.ConnectionString = "Server=localhost;Database=MyApp;Trusted_Connection=True;TrustServerCertificate=True;";
    options.SchemaName = "dbo";
    options.TableName = "WJb_JobStates";
    options.QueueTableName = "WJb_PayloadQueue";
    options.AutoCreateSchema = true;
    options.RetainCompletedPayloads = false; // false = DELETE on ack; true = mark Status = 2
    options.LeaseDuration = TimeSpan.FromSeconds(30);
    options.MaxLeaseExtensions = 10;         // Max background heartbeat renewals (0 = disabled)
    options.MaxDeliveryAttempts = 5;
    options.NodeId = $"{Environment.MachineName}:worker-1";
});
```

### Production Schema Control (Optional)

In environments where application runtime accounts lack DDL permissions (`db_ddladmin`), disable `AutoCreateSchema` and initialize the schema explicitly during deployment:

```csharp
// 1. Deployment / CI/CD step:
await WJbSqlServerExtensions.EnsureSchemaCreatedAsync(connectionString);

// 2. Application runtime (DML permissions only):
builder.UseSqlServer(options =>
{
    options.ConnectionString = connectionString;
    options.AutoCreateSchema = false;
});
```

---

## How Distributed Safety Works

1. **Atomic Schema Initialization (`sp_getapplock`):**
   * When multiple nodes start simultaneously against a fresh database, `EnsureSchemaAsync` acquires a transaction-scoped `sp_getapplock`, creates custom schemas if missing, and idempotently initializes tables, constraints, and indexes without race conditions.
2. **Split-Brain Lease Protection (`FencingToken`):**
   * Scheduled jobs are claimed via an atomic `UPDATE ... OUTPUT inserted.[FencingToken]` that increments `[FencingToken]` on every lease acquisition.
   * When a node finishes executing a job, `CompleteLeaseAsync` commits the updated state **only if `[FencingToken] = @FencingToken`**. If a node stalls past `LeaseDuration` and another node steals the lease, the stale node's commit is silently rejected.
3. **High-Throughput Queue Dequeue (`UPDLOCK, READPAST, ROWLOCK`):**
   * Worker nodes claim pending payloads in batches (`DequeuePayloadBatchAsync`) without blocking each other on locked rows, automatically reclaiming expired leases (`[Status] = 1 AND [LockedUntilTicks] <= @NowTicks`) if a worker crashes mid-flight.
4. **Transactional Atomic Continuations (`AcknowledgeAndEnqueueBatchAsync`):**
   * When a `Durable` handler returns a continuation payload (or tuple fan-out), `WJb.SqlServer` acknowledges the completed step and inserts the downstream step(s) in a **single atomic SQL transaction** — preventing lost steps or duplicate downstream triggers on crash.
5. **Automatic Payload Lease Heartbeat & Dead-Letter Queue (DLQ):**
   * In-flight `Durable` payloads automatically renew their `LockedUntilTicks` lease in the background (up to `MaxLeaseExtensions`) so long-running jobs are never stolen by peer nodes, while unresponsive workers still expire cleanly.
   * Payloads exceeding `MaxDeliveryAttempts` move atomically into the Dead-Letter Queue (`*_DeadLetters`) where they can be inspected, requeued with optional staggered delays, or purged via `host.Admin` or `WJb.UI`.

---

## Durable Workflow Throughput

Measured under **Native AOT (`PublishAot=true`, `win-x64`, `Release`)** executing 3-stage `Durable` workflows (`WfStep1 -> WfStep2 -> WfStep3`) with atomic SQL Server continuations:

```text
Workflow Chains : 2,000 (6,000 executed steps)
Elapsed Time    : 475.30 ms
Throughput      : 4,208 workflows/sec (12,624 steps/sec)
```

---

## Database Schema

When `AutoCreateSchema` is `true` (default), `WJb.SqlServer` creates three tables with covering polling indexes:

* **`[dbo].[WJb_JobStates]`** — Stores scheduled job metadata (`JobKey`, `Status`, `NextRunTicks`, `LastRunTicks`, `FailureCount`, `FencingToken`, `LockedBy`, `LockedUntilTicks`, `RowVersion`).
* **`[dbo].[WJb_PayloadQueue]`** — Stores serialized UTF-8 payloads (`SequenceId`, `JobKey`, `PartitionId`, `Status`, `DeliveryCount`, `PayloadUtf8`, `EnqueuedUtcTicks`, `LockedBy`, `LockedUntilTicks`).
* **`[dbo].[WJb_PayloadQueue_DeadLetters]`** — Stores failed payloads (`SequenceId`, `JobKey`, `PayloadUtf8`, `ErrorMessage`, `AttemptCount`, `FailedUtcTicks`) for admin triage, staggered requeue, or purge.

---

## Native AOT Usage Notes

`WJb` and `WJb.SqlServer` are fully compatible with `PublishAot=true` and emit zero trim or AOT warnings of their own. However, upstream `Microsoft.Data.SqlClient` currently produces `IL2104`, `IL3053`, and `IL2026` warnings during `ilc` compilation. If your AOT project enables `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, suppress those upstream warnings in your `.csproj`:

```xml
<PropertyGroup>
    <NoWarn>\$(NoWarn);IL2104;IL3053;IL2026</NoWarn>
</PropertyGroup>
```

---

## License

**WJb v2** is commercial, proprietary software. Any installation, development, evaluation, or production use requires a valid paid **Commercial License** (**Solo License** or **Organization License**) from Oleksandr Viktor (UkrGuru).

- **Solo License:** Perpetual license for one individual developer across personal, commercial, and client projects.
- **Organization License:** Perpetual license for unlimited developers within a single company, including full access to the private source code and test suite.

Obtain a license at [wjb.pro](https://wjb.pro) or [ukrguru.com](https://ukrguru.com). See the included `LICENSE` file for full terms.
