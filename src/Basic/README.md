# WJb v2 — Basic Examples (`src/Basic`)

This directory contains four foundational samples demonstrating the core API, Native AOT compatibility, SQL Server clustering, and raw throughput of **WJb v2** on **.NET 11 (C# 15)**.

> **Note:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../README.md)) before building or running these projects.

## 1. `01.QuickStart.Console`
Demonstrates the minimal `WJbApp` workflow with zero dependencies:
* Registers compile-time intercepted handlers via `app.Map<T>(...)` without reflection.
* Chains `EmailPayload` into `LogPayload` inside a single run.
* Drains queued jobs via `await app.RunAsync()` and exits when idle.

Run: `dotnet run --project src/Basic/01.QuickStart.Console -c Release`

## 2. `02.NativeAot.Worker`
Demonstrates a long-running `WJbHost` built with `<PublishAot>true</PublishAot>`:
* Combines a 1-second recurring heartbeat (`Schedule`) with typed payload handling (`Map<OrderCreated>`).
* Uses source-generated UTF-8 JSON serialization with zero trimming or AOT warnings.
* Logs cold startup latency (`0.77 ms`).

Publish & Run: `dotnet publish src/Basic/02.NativeAot.Worker -c Release -r win-x64 -p:PublishAot=true -o ./publish/worker`

## 3. `03.SqlServer.Cluster`
Demonstrates multi-node durable execution backed by `WJb.SqlServer`:
* Runs two competing worker nodes (`Node-A` and `Node-B`) against SQL Server (`(localdb)\mssqllocaldb` or `WJB_SQL_CONNECTION`).
* Uses `JobDeliveryMode.Durable` to process 20 `InvoiceJob` records atomically without duplicates.
* Prints per-node completion statistics.

Run: `dotnet run --project src/Basic/03.SqlServer.Cluster -c Release`

## 4. `04.Benchmarks`
Measures in-memory throughput and GC allocations across 1,000,000 messages (batch size 1,000):
* Performs warmup and explicit GC collection before timing with `Stopwatch` and `GC.GetTotalAllocatedBytes`.
* Reaches ~2.25M jobs/sec under JIT and ~4.2M jobs/sec under Native AOT at ~0.55 B/op.

Publish & Run: `dotnet publish src/Basic/04.Benchmarks -c Release -r win-x64 -p:PublishAot=true -o ./publish/bench`
