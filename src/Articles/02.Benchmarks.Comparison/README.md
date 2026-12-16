# Hangfire & Quartz.NET vs. Native AOT: Benchmarking Background Job Engines in .NET 11

Traditional .NET background job libraries like **Hangfire** and **Quartz.NET** were architected for long-running monoliths where a ~90–120 ms process startup and hundreds of megabytes of GC pressure were acceptable. In modern cloud-native environments—Kubernetes pods, serverless workers, and **Native AOT** microservices in **.NET 11**—runtime reflection, expression tree compilation, and per-job heap allocations directly translate into latency and infrastructure cost.

To provide a fair, reproducible comparison, we isolated three standalone .NET 11 console projects and separated the benchmark into two distinct questions:
1. **Engine Efficiency (JIT vs. JIT):** Identical workload (`10,000` jobs enqueued one-by-one) measured with `BenchmarkDotNet` against a raw `Channel<T>` baseline.
2. **Native AOT Impact:** External process cold-start (`Start -> 1st Job -> Exit`) and `PeakWorkingSet64` across 5 runs per engine.

## Environment & Test Rig

- **OS:** Windows 11 (10.0.26300.10253), High Performance power plan
- **SDK & Runtime:** .NET SDK `11.0.101`, .NET `11.0.1` (X64 RyuJIT AVX2)
- **Benchmark Runner:** `BenchmarkDotNet v0.16.0-preview.2` (`[MemoryDiagnoser]`, 15–30 iterations)
- **Packages:** `WJb 2.0.0`, `Quartz 4.10.0`, `Hangfire.Core 1.8.25` + `Hangfire.MemoryStorage 1.8.1.2`

## 1. Engine Throughput & Allocations (JIT vs. JIT, 10,000 Jobs)

All engines run on the same .NET 11 JIT runtime and execute **10,000 jobs one-by-one** (`EnqueueAsync` / `ScheduleJob` / `Enqueue`), signaled via `TaskCompletionSource` without busy-wait loops. A raw bounded `Channel<T>` serves as the theoretical lower bound.

| Engine / Scenario | Mean (10K jobs) | StdDev | Throughput (jobs/sec) | Gen0 / Gen1 | Total Allocated | vs. Hangfire |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **`Channel<T>` (Raw Baseline, 1-by-1)** | 1.287 ms | 0.166 ms | 7,770,008 | — | **0 B** | — |
| **WJb v2 (`EnqueueAsync`, 1-by-1)** | **4.104 ms** | 0.213 ms | **2,436,647** | — | **0 B** | **234x faster** |
| **Quartz.NET (`RAMJobStore`, 1-by-1)** | 69.36 ms | 23.08 ms | 144,175 | 1000 / — | 77.05 MB | 13.8x faster |
| **Hangfire (`MemoryStorage`, 1-by-1)** | 959.1 ms | 18.52 ms | 10,426 | 52000 / 14000 | 942.19 MB | 1x (baseline) |
| *WJb v2 (`EnqueueBatchAsync`, 10K batch)\** | ***2.801 ms*** | *0.033 ms* | ***3,570,154*** | — | *161.12 KB\*\** | ***342x faster*** |

*\*Batch ingestion (`ReadOnlyMemory<T>`) is a native WJb v2 capability with no direct equivalent in Quartz.NET or Hangfire.*  
*\*\*161,120 B is solely the `WorkItemStruct[10_000]` array allocated inside the benchmark method itself; the WJb engine adds **0 B**.*

## 2. Cold Start & Peak Memory Footprint (External Process Probe)

To include OS process creation and .NET runtime initialization, each binary was invoked externally 5 times (`Start -> Enqueue 1st Job -> Execute -> Exit`) via PowerShell `Measure-Command`, reporting median wall-clock time and OS `PeakWorkingSet64`.

| Engine & Compilation Mode | Median Cold Start + 1st Job | Peak RAM (`PeakWorkingSet64`) | Native AOT (`<PublishAot>true</PublishAot>`) |
| :--- | :---: | :---: | :---: |
| **WJb v2 (Native AOT)** | **13.04 ms** *(0.97 ms in-process)* | **9.84 MB** | ✅ Zero trimming warnings |
| **WJb v2 (JIT)** | 61.72 ms | 23.68 MB | ✅ Supported |
| **Quartz.NET (JIT)** | 86.75 ms | 32.85 MB | ⚠️ Reflection / partial support |
| **Hangfire (JIT)** | 119.76 ms | 38.61 MB | ❌ Runtime reflection & `Expression.Compile()` |

> **AOT Gain on WJb v2 alone:** Enabling `<PublishAot>true</PublishAot>` cuts external cold-start time by **4.7x** (`61.72 ms -> 13.04 ms`) and shrinks peak process memory by **2.4x** (`23.68 MB -> 9.84 MB`).

## Benchmark Verification Screenshots

### 1. WJb v2 — BenchmarkDotNet (Channel<T> Baseline, OneByOne, Batch)
![WJb v2 BenchmarkDotNet Results](../../../assets/article-02-01.jpg)

### 2. Quartz.NET — BenchmarkDotNet (RAMJobStore, OneByOne)
![Quartz.NET BenchmarkDotNet Results](../../../assets/article-02-02.jpg)

### 3. Hangfire — BenchmarkDotNet (MemoryStorage, OneByOne)
![Hangfire BenchmarkDotNet Results](../../../assets/article-02-03.jpg)

### 4. External Cold Start & Peak RAM Probe (5 Runs per Engine)
![External Cold Start & Peak RAM Probe](../../../assets/article-02-04.jpg)

## Why WJb v2 Allocates 0 Bytes on the Hot Path

1. **Value-Type Payloads (`readonly record struct`)**
   Instead of boxing arguments into `object[]` or populating string-keyed `JobDataMap` dictionaries, WJb v2 passes `readonly record struct` payloads by value directly through bounded channels.
2. **Compile-Time Wiring via C# 15 Interceptors**
   During compilation, `WJb.Generators` intercepts `wjb.Map<TPayload>(...)` calls and emits strongly typed dispatchers—eliminating assembly scanning, `Expression.Compile()`, and `MethodInfo.Invoke()`.
3. **Architecture Scope Note (In-Memory vs. Durable)**
   All benchmarks above measure pure in-memory engine dispatch (`JobDeliveryMode.InMemory`, `RAMJobStore`, `MemoryStorage`). Note that Hangfire's `MemoryStorage` still serializes expression arguments via JSON internally, which explains its `942.19 MB` allocation across 10,000 jobs. When persistence is required, **WJb v2** switches to `JobDeliveryMode.Hybrid` or `JobDeliveryMode.Durable` with **`WJb.SqlServer` (`UseSqlServer(...)`)**, using source-generated UTF-8 JSON serializers and distributed fencing-token leases without runtime reflection or external brokers.

## Reproducing the Benchmarks

Run all commands below from the `src/` directory:

## Reproducing the Benchmarks

Run all commands below from the `src/` directory:

```powershell
# 1. Run BenchmarkDotNet suites (JIT)
dotnet run --project Articles/02.Benchmarks.Comparison/01.WJb.Aot -c Release
dotnet run --project Articles/02.Benchmarks.Comparison/02.Quartz.Jit -c Release
dotnet run --project Articles/02.Benchmarks.Comparison/03.Hangfire.Jit -c Release

# 2. Publish AOT and build JIT targets for external cold-start probe
dotnet publish Articles/02.Benchmarks.Comparison/01.WJb.Aot -c Release -r win-x64 -p:PublishAot=true -o ./publish/wjb-aot | Out-Null
dotnet build Articles/02.Benchmarks.Comparison/01.WJb.Aot -c Release | Out-Null
dotnet build Articles/02.Benchmarks.Comparison/02.Quartz.Jit -c Release | Out-Null
dotnet build Articles/02.Benchmarks.Comparison/03.Hangfire.Jit -c Release | Out-Null

# 3. Run 5 external cold-start & peak RAM probes per engine
1..5 | ForEach-Object { ms = (Measure-Command o = ./publish/wjb-aot/01.WJb.Aot.exe --cold }).TotalMilliseconds; Write-Output ("WJb AOT  Run {0}: {1,6:F2} ms | {2}" -f \$_, ms, (o -join " | ")) }
1..5 | ForEach-Object { ms = (Measure-Command o = dotnet Articles/02.Benchmarks.Comparison/01.WJb.Aot/bin/Release/net11.0/01.WJb.Aot.dll --cold }).TotalMilliseconds; Write-Output ("WJb JIT  Run {0}: {1,6:F2} ms | {2}" -f \$_, ms, (o -join " | ")) }
1..5 | ForEach-Object { ms = (Measure-Command o = dotnet Articles/02.Benchmarks.Comparison/02.Quartz.Jit/bin/Release/net11.0/02.Quartz.Jit.dll --cold }).TotalMilliseconds; Write-Output ("Quartz   Run {0}: {1,6:F2} ms | {2}" -f \$_, ms, (o -join " | ")) }
1..5 | ForEach-Object { ms = (Measure-Command o = dotnet Articles/02.Benchmarks.Comparison/03.Hangfire.Jit/bin/Release/net11.0/03.Hangfire.Jit.dll --cold }).TotalMilliseconds; Write-Output ("Hangfire Run {0}: {1,6:F2} ms | {2}" -f \$_, ms, (o -join " | ")) }
```
