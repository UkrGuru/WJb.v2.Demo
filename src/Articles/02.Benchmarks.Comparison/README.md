# Hangfire & Quartz.NET vs. Native AOT: Benchmarking Background Job Engines in .NET 11

Traditional .NET background job libraries like **Hangfire** and **Quartz.NET** were architected for long-running monoliths where an ~80–100 ms startup and ~65–85 MB baseline memory footprint were negligible. In modern cloud-native environments—Kubernetes pods, serverless workers, and **Native AOT** microservices in **.NET 11**—runtime reflection, expression tree compilation, and per-job heap allocations become direct infrastructure costs.

To measure the real-world difference, we isolated three standalone .NET 11 console projects—each executing the exact same workload: cold-starting the engine, running the first job, and dispatching **10,000 background jobs** in memory.

## Benchmark Results (.NET 11, Release, Windows x64)

| Metric | Hangfire (JIT) | Quartz.NET (JIT) | WJb v2 (JIT) | WJb v2 (Native AOT) | Gain (AOT vs. Hangfire) |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Cold Start + 1st Job** | 82.51 ms | 44.37 ms | 23.98 ms | **0.97 ms** | **85x faster** |
| **10,000 Jobs Execution** | 660.97 ms | 203.24 ms | 13.29 ms | **2.34 ms** | **282x faster** |
| **Throughput (jobs/sec)** | 15,129 | 49,202 | 752,604 | **4,279,356** | **283x higher** |
| **Allocated / Job** | 67,668.74 B | 8,506.55 B | 119.02 B | **88.65 B** | **763x less** |
| **Peak RAM (WorkingSet)** | 85.15 MB | 66.03 MB | 28.45 MB | **10.73 MB** | **7.9x less** |
| **Native AOT Support** | ❌ Reflection / Expressions | ⚠️ Partial / Workarounds | ✅ Full (`<PublishAot>true</PublishAot>`) | ✅ Full | Zero trimming warnings |

## Console Run Verification

### 1. WJb v2 — Native AOT (`01.WJb.Aot.exe`)
![WJb v2 Native AOT Benchmark](../../../assets/article-02-01.jpg)

### 2. WJb v2 — JIT (`01.WJb.Aot`)
![WJb v2 JIT Benchmark](../../../assets/article-02-02.jpg)

### 3. Quartz.NET — JIT (`02.Quartz.Jit`)
![Quartz.NET JIT Benchmark](../../../assets/article-02-03.jpg)

### 4. Hangfire — JIT (`03.Hangfire.Jit`)
![Hangfire JIT Benchmark](../../../assets/article-02-04.jpg)

## Why WJb v2 Reaches 4.28M Jobs/Sec and 0.97 ms Cold Start

1. **Zero-Allocation Value-Type Contracts (`readonly record struct`)**
   Instead of boxing arguments into `object[]` or populating string-keyed `JobDataMap` dictionaries, WJb v2 passes `readonly record struct` payloads by value directly through bounded channels.
2. **Compile-Time Wiring via C# 15 Interceptors**
   During compilation, `WJb.Generators` intercepts `wjb.Map<TPayload>(...)` calls and emits strongly typed dispatchers. There is zero assembly scanning, zero `Expression.Compile()`, and zero `MethodInfo.Invoke()` on the hot path.
3. **Lock-Free Batch Ingestion (`EnqueueBatchAsync`)**
   Using `ReadOnlyMemory<TPayload>`, callers can enqueue bursts of jobs in a single pass with near-zero per-item allocation overhead.
4. **Native AOT Execution**
   Compiling `01.WJb.Aot` with `<PublishAot>true</PublishAot>` eliminates JIT warmup entirely, dropping cold start + first job execution to **0.97 ms** and total process RSS to **10.73 MB**.

## Isolated Benchmark Projects

Each engine lives in its own isolated project under `src/Articles/02.Benchmarks.Comparison/` to prevent dependency pollution (for example, `Hangfire.Core` transitively brings `Newtonsoft.Json` and reflection-heavy assemblies into the process):

- **`01.WJb.Aot`** — `WJb` v2 using `JobDeliveryMode.InMemory`, `readonly record struct WorkItemStruct(long Id, int Value)`, and `EnqueueBatchAsync`.
- **`02.Quartz.Jit`** — `Quartz` 3.13.1 using `StdSchedulerFactory` (`RAMJobStore`) and `IJob`.
- **`03.Hangfire.Jit`** — `Hangfire.Core` 1.8.17 + `Hangfire.MemoryStorage` with `SchedulePollingInterval = 1ms`.

### Fair-Comparison Note: In-Memory vs. Durable Storage

All three projects use in-memory stores (`JobDeliveryMode.InMemory`, `RAMJobStore`, `MemoryStorage`) to isolate **engine dispatch overhead** from disk or network I/O. Note that Hangfire's `MemoryStorage` still serializes expression arguments via JSON internally, which accounts for its ~67.6 KB allocation per job even without a database.

When durability is required in production, **WJb v2** switches seamlessly to `JobDeliveryMode.Hybrid` or `JobDeliveryMode.Durable` with **`WJb.SqlServer` (`UseSqlServer(...)`)**, using compile-time UTF-8 JSON serializers and distributed fencing-token leases—still without runtime reflection or external brokers like Redis or RabbitMQ.

## Reproducing the Benchmarks

```bash
# 1. WJb v2 (Native AOT)
cd src/Articles/02.Benchmarks.Comparison/01.WJb.Aot
dotnet publish -c Release -r win-x64 -o ./publish
./publish/01.WJb.Aot.exe

# 2. WJb v2 (JIT)
dotnet run -c Release

# 3. Quartz.NET (JIT)
cd ../02.Quartz.Jit
dotnet run -c Release

# 4. Hangfire (JIT)
cd ../03.Hangfire.Jit
dotnet run -c Release
```
