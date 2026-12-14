# 04.Benchmarks

Measures raw in-memory throughput and managed heap allocations for **WJb v2** on **.NET 11 (C# 15)** across **1,000,000 messages** (batch size **1,000**).

> **Prerequisite:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../../README.md)) before building or running this sample.

---

## Methodology

1. **Warmup:** Processes 10,000 messages (batch size 500) to stabilize JIT compilation and internal channels.
2. **GC Isolation:** Forces a full blocking collection (`GC.Collect()` + `GC.WaitForPendingFinalizers()`) before taking baseline allocation measurements.
3. **Measurement:** Times `EnqueueBatchAsync<BenchJob>` ingestion and completion across 1,000,000 messages using `Stopwatch` and `GC.GetTotalAllocatedBytes(precise: true)`.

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

## Benchmark Results (.NET 11)

| Runtime Mode | Messages | Batch Size | Elapsed | Throughput | Total Allocated | Bytes / Op |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **JIT (Release)** | 1,000,000 | 1,000 | 485.19 ms | **2,061,064 jobs/sec** | 550,032 B | **0.55 B/op** |
| **Native AOT (`win-x64`)** | 1,000,000 | 1,000 | 297.06 ms | **3,366,349 jobs/sec** | 270,392 B | **0.27 B/op** |

> *Note: Native AOT compilation (`04.Benchmarks` on `net11.0` `win-x64`) completes in ~5.9 s and cuts per-operation allocations in half (0.27 B/op).*

### 1. JIT (Release)
![Benchmarks JIT (Release)](../../../assets/basic-04-01.jpg)

### 2. Native AOT (`win-x64`)
![Benchmarks Native AOT](../../../assets/basic-04-02.jpg)
