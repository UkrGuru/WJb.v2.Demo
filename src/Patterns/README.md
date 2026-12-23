# WJb v2 — Production Patterns & Architectural Recipes

Real-world architectural patterns demonstrating **WJb v2** on **.NET 10+ (C# 15)** with **compile-time source generation** and **Native AOT** support.

---

## Prerequisites

- [.NET 10+ SDK](https://microsoft.com)
- *(Optional)* C++ build tools (`Desktop development with C++` on Windows or `clang` on Linux) for Native AOT publishing

---

## Available Patterns

Real-world architectural recipes written in a clean **Minimal API style** (`WJbApp.Create()` + typed `readonly record struct` payloads + chained jobs via `app.EnqueueAsync(...)`), complete with external SDK integration skeletons:

### 📨 Messaging & Workflows

| Pattern | Project | Description |
| :--- | :--- | :--- |
| **📥 Job Queues** | [`01.JobQueues`](./01.JobQueues) | Offload slow PDF generation from fast HTTP endpoints and chain email delivery |
| **⚡ Event Processing** | [`02.EventProcessing`](./02.EventProcessing) | Fan out domain events (`OrderPlacedEvent`) into isolated analytics, loyalty, and webhook jobs |
| **🔔 Notifications & Retries** | [`03.Notifications`](./03.Notifications) | Multi-channel user onboarding (Email → SMS) with transient failure re-queuing |
| **🔄 Workflow Automation** | [`04.WorkflowAutomation`](./04.WorkflowAutomation) | Multi-step order saga (Reserve Inventory → Charge Payment → Ship) with compensating rollback |

### ⚙️ Data & Compute

| Pattern | Project | Description |
| :--- | :--- | :--- |
| **📦 Bulk Processing** | [`10.BulkProcessing`](./10.BulkProcessing) | High-speed ingestion of 1,000+ catalog items with chained distributed cache invalidation |
| **🏭 ETL Pipelines** | [`11.EtlPipelines`](./11.EtlPipelines) | Staged Extract → Transform → Load pipeline with malformed payload filtering |
| **🧠 Background Compute** | [`12.BackgroundCompute`](./12.BackgroundCompute) | CPU-bounded heavy report rendering with `SemaphoreSlim` throttling and cloud upload chaining |

### 📡 Monitoring & Integration

| Pattern | Project | Description |
| :--- | :--- | :--- |
| **🔗 System Integration** | [`20.SystemIntegration`](./20.SystemIntegration) | Outbox-style cross-system synchronization across external ERP and CRM APIs |
| **🩺 API & Website Monitoring** | [`21.ApiMonitoring`](./21.ApiMonitoring) | Endpoint health probing with automated incident paging, re-verification, and auto-resolution |
| **📟 Device Telemetry (Native AOT)** | [`22.DeviceMonitoring`](./22.DeviceMonitoring) | Zero-allocation `readonly record struct` IoT telemetry stream with instant overheat actuator response |

---

## Quick Start

Run any pattern directly from this directory (`src/Patterns`):

```bash
dotnet run --project 01.JobQueues
```

### Publish as Native AOT

Every pattern uses zero runtime reflection and compiles cleanly with Native AOT:

```bash
dotnet publish 22.DeviceMonitoring -c Release -p:PublishAot=true
```

---

## Documentation & Resources

- **Documentation & Guides:** [https://wjb.pro](https://wjb.pro/docs/basic)
- **Architectural Patterns:** [https://wjb.pro](https://wjb.pro/patterns)
