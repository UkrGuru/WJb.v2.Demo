# 04.Benchmarks

Measures raw in-memory throughput, multi-step workflow continuation pipelines, and SQL Server durable throughput with managed heap allocations for **WJb v2** on **.NET 10 LTS** and **.NET 11 (C# 15)**.

> **Prerequisite:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../../README.md)) before building or running this sample.

---

## Methodology

1. **Warmup:** Executes a warmup pass to stabilize JIT/AOT code paths, channels, SQL connection pools, and execution plans.
2. **GC Isolation:** Forces a full blocking collection (`GC.Collect()` + `GC.WaitForPendingFinalizers()`) before taking baseline allocation measurements.
3. **Measurement:** Times ingestion and end-to-end completion using `Stopwatch` and `GC.GetTotalAllocatedBytes(precise: true)`.

---

## Running (JIT)

```bash
dotnet run --project src/Basic/04.Benchmarks -c Release -f net10.0
dotnet run --project src/Basic/04.Benchmarks -c Release -f net11.0
```

## Building & Running (Native AOT)

```bash
dotnet publish src/Basic/04.Benchmarks -c Release -f net11.0 -r win-x64 -p:PublishAot=true -o ./publish/bench
./publish/bench/04.Benchmarks.exe
```

---

## 1. Multi-Step Workflow & Continuation Results (.NET 10 vs .NET 11)

Measures a 3-step sequential workflow pipeline (`Order -> Payment -> Ship`) across both **In-Memory** channels and **SQL Server Durable** storage using **Atomic Continuation Commit** (`AcknowledgeAndEnqueueBatchAsync`) and **set-based SQL** (`DELETE ... WHERE SequenceId IN (...)` + multi-row `INSERT`).

### In-Memory 3-Step Workflow (10,000 Chains / 30,000 Steps)

| Runtime Mode | Elapsed | Step Throughput | Workflow Throughput | Total Allocated | Bytes / Step |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Native AOT (`net11.0`, `win-x64`)** | 9.56 ms | **3,138,995 steps/sec** | **1,046,332 workflows/sec** | 4,582,024 B | **152.73 B/step** |
| **JIT (`net11.0`, `Release`)** | 17.50 ms | **1,713,825 steps/sec** | **571,275 workflows/sec** | 3,923,000 B | **130.77 B/step** |
| **JIT (`net10.0`, `Release`)** | 21.22 ms | **1,413,861 steps/sec** | **471,287 workflows/sec** | 3,388,952 B | **112.97 B/step** |

### SQL Server Durable 3-Step Workflow (2,000 Chains / 6,000 Durable Steps)

| Runtime Mode | Elapsed | Step Throughput | Workflow Throughput | Total Allocated | Bytes / Step |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Native AOT (`net11.0`, `win-x64`)** | 516.11 ms | **11,625 durable steps/sec** | **3,875 workflows/sec** | 24,820,144 B | **4,136.69 B/step** |
| **JIT (`net10.0`, `Release`)** | 551.65 ms | **10,876 durable steps/sec** | **3,625 workflows/sec** | 25,859,624 B | **4,309.94 B/step** |
| **JIT (`net11.0`, `Release`)** | 586.38 ms | **10,232 durable steps/sec** | **3,411 workflows/sec** | 25,758,264 B | **4,293.04 B/step** |

> *Note: Each durable transition atomically acknowledges the completed step and persists the next step inside a single `SqlTransaction`, preventing duplicate continuations or lost workflow steps on node crashes.*

---

## 2. Raw In-Memory Ingestion Results (.NET 11)

Measures raw single-step ingestion and execution across **1,000,000 messages** (batch size **1,000**).

| Runtime Mode | Messages | Batch Size | Elapsed | Throughput | Total Allocated | Bytes / Op |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **JIT (Release)** | 1,000,000 | 1,000 | 485.19 ms | **2,061,064 jobs/sec** | 550,032 B | **0.55 B/op** |
| **Native AOT (`win-x64`)** | 1,000,000 | 1,000 | 297.06 ms | **3,366,349 jobs/sec** | 270,392 B | **0.27 B/op** |

> *Note: Native AOT compilation (`04.Benchmarks` on `net11.0` `win-x64`) completes in **15.3 s** and cuts per-operation allocations in half (0.27 B/op).*

### JIT (`net10.0` & `net11.0` Release)
![Benchmarks JIT (Release)](../../../assets/basic-04-01.jpg)

### Native AOT (`net11.0`, `win-x64`)
![Benchmarks Native AOT](../../../assets/basic-04-02.jpg)
