# WJb v2 — Production Patterns & Architectural Recipes

Real-world architectural patterns demonstrating **WJb v2** on **.NET 10+ (C# 15)** with **compile-time source generation** and **Native AOT** support.

---

## Prerequisites

- [.NET 11 SDK](https://microsoft.com)
- *(Optional)* SQL Server / LocalDB for `src/Basic/03.SqlServer.Cluster` and durable persistence scenarios
- *(Optional)* C++ build tools (`Desktop development with C++` on Windows or `clang` on Linux) for Native AOT publishing

---

## Core Demos (`src/Basic/`)

Foundational examples covering setup, delivery modes, SQL Server clustering, and raw throughput benchmarks:

| Project | Path | Description |
| :--- | :--- | :--- |
| **01.QuickStart.Console** | `src/Basic/01.QuickStart.Console` | Minimal console setup using `WJbApp.Create()`, `app.Map<T>()`, and `app.RunAsync()` |
| **02.DeliveryModes** | `src/Basic/02.DeliveryModes` | Comparing **In-Memory**, **Hybrid**, and **Durable** execution modes |
| **03.SqlServer.Cluster** | `src/Basic/03.SqlServer.Cluster` | Multi-node durable job processing backed by `WJb.SqlServer` |
| **04.Benchmarks** | `src/Basic/04.Benchmarks` | Throughput and allocation benchmarks for lock-free channels and source-generated dispatch |

---

## Article Companion Samples (`src/Articles/`)

Runnable end-to-end samples accompanying our deep-dive engineering articles:

| Sample | Path | Description |
| :--- | :--- | :--- |
| **01–03. Articles Series** | `src/Articles/` | Hands-on demonstrations of lock-free channels, zero-reflection source generators, and Native AOT job workers |

---

## Production Patterns (`src/Patterns/`)

Real-world architectural recipes written in a clean **Minimal API style** (`WJbApp.Create()` + typed `readonly record struct` payloads + chained jobs via `app.EnqueueAsync(...)`), complete with external SDK integration skeletons:

### 📨 Messaging & Workflows

| Pattern | Project Path | Description |
| :--- | :--- | :--- |
| **📥 Job Queues** | `src/Patterns/01.JobQueues` | Offload slow PDF generation from fast HTTP endpoints and chain email delivery |
| **⚡ Event Processing** | `src/Patterns/02.EventProcessing` | Fan out domain events (`OrderPlacedEvent`) into isolated analytics, loyalty, and webhook jobs |
| **🔔 Notifications & Retries** | `src/Patterns/03.Notifications` | Multi-channel user onboarding (Email → SMS) with transient failure re-queuing |
| **🔄 Workflow Automation** | `src/Patterns/04.WorkflowAutomation` | Multi-step order saga (Reserve Inventory → Charge Payment → Ship) with compensating rollback |

### ⚙️ Data & Compute

| Pattern | Project Path | Description |
| :--- | :--- | :--- |
| **📦 Bulk Processing** | `src/Patterns/10.BulkProcessing` | High-speed ingestion of 1,000+ catalog items with chained distributed cache invalidation |
| **🏭 ETL Pipelines** | `src/Patterns/11.EtlPipelines` | Staged Extract → Transform → Load pipeline with malformed payload filtering |
| **🧠 Background Compute** | `src/Patterns/12.BackgroundCompute` | CPU-bounded heavy report rendering with `SemaphoreSlim` throttling and cloud upload chaining |

### 📡 Monitoring & Integration

| Pattern | Project Path | Description |
| :--- | :--- | :--- |
| **🔗 System Integration** | `src/Patterns/20.SystemIntegration` | Outbox-style cross-system synchronization across external ERP and CRM APIs |
| **🩺 API & Website Monitoring** | `src/Patterns/21.ApiMonitoring` | Endpoint health probing with automated incident paging, re-verification, and auto-resolution |
| **📟 Device Telemetry (Native AOT)** | `src/Patterns/22.DeviceMonitoring` | Zero-allocation `readonly record struct` IoT telemetry stream with instant overheat actuator response |

---

## Quick Start

Run any sample or pattern directly from the repository root:

```bash
# Run the Quick Start sample
dotnet run --project src/Basic/01.QuickStart.Console

# Run a production pattern
dotnet run --project src/Patterns/01.JobQueues
```

### Publish as Native AOT

Every pattern uses zero runtime reflection and compiles cleanly with Native AOT:

```bash
dotnet publish src/Patterns/22.DeviceMonitoring -c Release -p:PublishAot=true
```

---

## Documentation & Resources

- **Documentation & Guides:** [https://wjb.pro](https://wjb.pro/docs/basic)
- **Architectural Patterns:** [https://wjb.pro](https://wjb.pro/patterns)
