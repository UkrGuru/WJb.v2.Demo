# 04.Benchmarks

Measures raw in-memory throughput, multi-step workflow continuation pipelines, and SQL Server durable throughput with managed heap allocations for **WJb v2** on **.NET 11 (C# 15)**.

> **Prerequisite:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../../README.md)) before building or running this sample.

---

## Methodology

1. **Warmup:** Executes a warmup pass to stabilize JIT/AOT code paths, channels, SQL connection pools, and execution plans.
2. **GC Isolation:** Forces a full blocking collection (`GC.Collect()` + `GC.WaitForPendingFinalizers()`) before taking baseline allocation measurements.
3. **Measurement:** Times ingestion and end-to-end completion using `Stopwatch` and `GC.GetTotalAllocatedBytes(precise: true)`.

---

## Running (JIT)

```bash
dotnet run --project src/Basic/04.Benchmarks -c Release
```

## Building & Running (Native AOT)

```bash
dotnet publish src/Basic/04.Benchmarks -c Release -r win-x64 -p:PublishAot=true -o ./publish/bench
./publish/bench/04.Benchmarks.exe
```

---

## 1. Multi-Step Workflow & Continuation Results (Native AOT, .NET 11)

Measures a 3-step sequential workflow pipeline (`Order -> Payment -> Ship`) across both **In-Memory** channels and **SQL Server Durable** storage using **Atomic Continuation Commit** (`AcknowledgeAndEnqueueBatchAsync`) and **set-based SQL** (`DELETE ... WHERE SequenceId IN (...)` + multi-row `INSERT`).

| Execution Mode | Chains | Total Steps | Elapsed | Step Throughput | Workflow Throughput | Total Allocated | Bytes / Step |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **In-Memory 3-Step Workflow** | 10,000 | 30,000 | 7.33 ms | **4,091,988 steps/sec** | **1,363,996 workflows/sec** | 2,422,016 B | **80.73 B/step** |
| **SQL Server Durable 3-Step Workflow** | 2,000 | 6,000 | 599.06 ms | **10,016 durable steps/sec** | **3,339 workflows/sec** | 24,827,848 B | **4,137.97 B/step** |

> *Note: Each durable transition atomically acknowledges the completed step and persists the next step inside a single `SqlTransaction`, preventing duplicate continuations or lost workflow steps on node crashes.*

---

## 2. Raw In-Memory Ingestion Results (.NET 11)

Measures raw single-step ingestion and execution across **1,000,000 messages** (batch size **1,000**).

| Runtime Mode | Messages | Batch Size | Elapsed | Throughput | Total Allocated | Bytes / Op |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **JIT (Release)** | 1,000,000 | 1,000 | 485.19 ms | **2,061,064 jobs/sec** | 550,032 B | **0.55 B/op** |
| **Native AOT (`win-x64`)** | 1,000,000 | 1,000 | 297.06 ms | **3,366,349 jobs/sec** | 270,392 B | **0.27 B/op** |

> *Note: Native AOT compilation (`04.Benchmarks` on `net11.0` `win-x64`) completes in ~16.7 s and cuts per-operation allocations in half (0.27 B/op).*

### JIT (Release)
![Benchmarks JIT (Release)](../../../assets/basic-04-01.jpg)

### Native AOT (`win-x64`)
![Benchmarks Native AOT](../../../assets/basic-04-02.jpg)
