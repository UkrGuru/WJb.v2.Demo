# Atomic Continuation Commits in .NET 11: Packing Durable Workflow Batch Commits into 2 Set-Based SQL Queries

When building multi-step background pipelines in .NET—such as an order workflow `OrderPlaced → PaymentCharged → (InventoryReserved, ReceiptSent)`—sooner or later you hit the same distributed systems trap.

Ideally, we want to express business logic as clean, composable handlers: a step processes an input payload and returns the next payload (or a tuple of payloads for parallel fan-out). In production, however, where a worker container can be terminated by an `OOMKill` or restarted mid-deployment at any millisecond, a **window of vulnerability** opens between two operations:

1. Enqueuing the next workflow step (`INSERT PaymentCharged`).
2. Acknowledging the completed step (`DELETE OrderPlaced`).

If the process crashes between step 1 and step 2, another worker reclaims `OrderPlaced` once its lease expires—and the downstream step gets **enqueued twice**. Reverse the order and crash after `DELETE` but before `INSERT`, and **the order silently vanishes forever**.

Traditional ways out of this trap usually come with a heavy architectural tax:

* Deploying **RabbitMQ / Kafka + a transactional Outbox table** + a background relay worker.
* Leaking `DbTransaction` and `DbConnection` plumbing across every domain handler.
* Adopting heavyweight workflow orchestrators with dedicated server clusters.

In [WJb v2](https://wjb.pro)—a zero-reflection background job and workflow engine for .NET 10+ powered by C# Source Generators and built NativeAOT-first—we solved this directly inside the storage engine without changing the user-facing API or adding external message brokers.

---

## 1. What the Application Code Looks Like

From the developer's perspective, transactional transitions are completely invisible. At build time, `WJb.Generators` inspects the handler signatures and emits direct, reflection-free dispatch code:

```csharp
await using var host = WJbHost.Create(builder =>
{
    builder
        .UseDeliveryMode(JobDeliveryMode.Durable)
        .UseSqlServer(connectionString);

    // Step 1: Sequential transition (OrderPlaced -> PaymentCharged)
    builder.Map<OrderPlaced>((OrderPlaced cmd) =>
        new PaymentCharged(cmd.OrderId, cmd.Amount));

    // Step 2: Atomic Fan-Out into 2 parallel branches
    builder.Map<PaymentCharged>((PaymentCharged cmd) =>
        (new InventoryReserved(cmd.OrderId), new ReceiptSent(cmd.OrderId, cmd.Amount)));

    // Step 3a & 3b: Independent branch handlers
    builder.Map<InventoryReserved>((InventoryReserved _) => { /* ... */ });
    builder.Map<ReceiptSent>((ReceiptSent _) => { /* ... */ });
});
```

There is no manual transaction management and no explicit `Enqueue` calls inside domain handlers. Under the hood, however, every transition must be **indivisible**.

---

## 2. Architecture: `AsyncLocal` Buffering + Atomic Storage Contract

To preserve backward compatibility for custom storage implementations (`IWJbStorageProvider`) without polluting handler signatures with transaction objects, we split the mechanism into two layers:

### Layer 1: The Storage Contract (`AcknowledgeAndEnqueueBatchAsync`)

We added a default interface method to `IWJbStorageProvider`:

```csharp
ValueTask AcknowledgeAndEnqueueBatchAsync(
    ReadOnlyMemory<long> sequenceIds,
    ReadOnlyMemory<StoredPayloadEnvelope> nextEnvelopes,
    CancellationToken cancellationToken = default)
```

Simple providers fall back to sequential execution, while transactional providers like `WJb.SqlServer` override it to execute both operations inside a single `SqlTransaction`.

### Layer 2: Scoped Execution Buffering (`DurableContinuationScope`)

When `DurablePayloadPoller` dequeues a batch of jobs from SQL Server (using `UPDLOCK, READPAST` row hints), it opens a lightweight `AsyncLocal` buffer per job execution:

```csharp
internal static class DurableContinuationScope
{
    private static readonly AsyncLocal<List<StoredPayloadEnvelope>?> CurrentBuffer = new();
    // Begin() -> TryBuffer(envelope) -> End()
}
```

* When running in `Durable` mode, any continuation emitted by a handler (a single payload or a multi-branch fan-out tuple) is serialized to UTF-8 via `System.Text.Json` source generation and **buffered in memory** rather than triggering an immediate database round-trip.
* If a handler throws an exception, its `AsyncLocal` buffer is **discarded immediately**—zero partial continuations leak into the batch commit.
* All succeeded jobs in the batch pass their `SequenceId`s and buffered `nextEnvelopes` into a single `AcknowledgeAndEnqueueBatchAsync` call.

---

## 3. Compressing SQL: From N + M Round-Trips to 2 Set-Based Queries per Batch

A naive transactional commit for a batch of 64 jobs with 2-way fan-out would execute **64 `DELETE` statements + 128 `INSERT` statements = 192 database round-trips** inside a single transaction.

In `SqlServerStorageProvider`, we replaced row-by-row loops with **two set-based SQL commands** inside a single `SqlTransaction`:

1. **One set-based `DELETE` (or `UPDATE` when retaining completed audit history) for all acknowledged jobs in the batch:**

```sql
DELETE FROM [dbo].[WJb_PayloadQueue]
WHERE [SequenceId] IN (@p0, @p1, ..., @p63);
```

2. **One multi-row `INSERT` for all continuation branches emitted by the batch:**

```sql
INSERT INTO [dbo].[WJb_PayloadQueue]
    ([JobKey], [PartitionId], [Status], [PayloadUtf8], [EnqueuedUtcTicks], [LockedBy], [LockedUntilTicks])
VALUES
    (@k0, @p0, @s0, @b0, @t0, @lb0, @lu0),
    (@k1, @p1, @s1, @b1, @t1, @lb1, @lu1),
    ...;
```

To stay safely below SQL Server's hard limit of **2,100 parameters per query**, the command builder automatically chunks large batches: **1,000 IDs** per `DELETE` and **250 rows** (7 parameters per row = 1,750 parameters) per `INSERT`.

Instead of 192 round-trips, SQL Server executes **2 set-based queries and 1 `COMMIT` per batch**. If the connection drops before `COMMIT`, SQL Server rolls back both the `DELETE` and the `INSERT`. If it drops right after `COMMIT`, the current step is already removed and the continuations are already persisted.

---

## 4. Native AOT Benchmarks (.NET 11 + SQL Server)

You can inspect and run the full reproducible sample in [`WJb.v2.Demo` (`src/Articles/03.AtomicContinuations.SqlServer`)](https://github.com).

**Workload:** **1,000 orders**, each executing a **4-step fan-out pipeline** (`OrderPlaced → PaymentCharged → InventoryReserved + ReceiptSent` = **4,000 durable steps**). The timer runs until `host.StopAsync()` completes, ensuring every final SQL `ACK` commit is included in the measurement. Compiled with **Native AOT (`net11.0`, `win-x64`, Release)**.

> *Note: This sample models workflow state transitions, not real external payment gateways. External side effects (such as charging a card) still require idempotency keys under at-least-once handler execution.*

| Metric | Result (SQL Server LocalDB, Native AOT) |
| :--- | :--- |
| **Completed Workflows** | 1,000 (4,000 durable steps) |
| **Total Elapsed Time** | **386.75 ms** |
| **Step Throughput** | **10,343 durable steps/sec** |
| **Workflow Throughput** | **2,586 workflows/sec** |
| **External Brokers (Redis / RabbitMQ)** | **0** |

For reference, on a linear 3-step pipeline (`04.Benchmarks`), the same engine reaches **12,624 durable steps/sec** (**4,208 workflows/sec**) on SQL Server and **4,140,330 steps/sec** (**80.68 B/step**) in-memory.

---

## Real-World Impact on .NET 11 Native AOT

Publishing and running the standalone Native AOT binary (`dotnet publish -c Release -r win-x64 -p:PublishAot=true`) completes with **zero trimming warnings from the WJb core**, executing all **1,000 durable fan-out workflows (4,000 transactional steps)** in **420.81 ms** (**9,506 durable steps/sec**):

### Visual Studio Console Run (JIT / Debug)
![Visual Studio Console Output](../../../assets/article-03-01.jpg)

### Standalone Native AOT Execution (`win-x64`)
![Native AOT Console Output](../../../assets/article-03-02.jpg)

## Takeaway

Reliable multi-step workflows in .NET don't have to require external message brokers, distributed coordinators, or manual transaction plumbing in your domain code. Combining **C# Source Generators**, **scoped `AsyncLocal` buffering**, and **set-based SQL transactions** gives you atomic, crash-consistent durable continuations with at-least-once handler execution and over **10,300 transactional steps/sec** on plain SQL Server.

* Full source & Native AOT benchmark: [UkrGuru/WJb.v2.Demo (`03.AtomicContinuations.SqlServer`)](https://github.com/UkrGuru/WJb.v2.Demo/tree/main/src/Articles/03.AtomicContinuations.SqlServer)
* Documentation & licensing: [wjb.pro](https://wjb.pro)
