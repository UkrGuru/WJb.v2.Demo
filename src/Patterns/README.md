# Production Patterns & Architectural Recipes (`src/Patterns`)

Real-world architectural recipes demonstrating **WJb v2** on **.NET 10+ (C# 15)** with **compile-time source generation** and **Native AOT** support. Each subfolder contains its own runnable sample, architecture notes, and integration skeleton.

---

## Messaging & Workflows

* **[`01.JobQueues`](01.JobQueues)** — Offload slow PDF generation from fast HTTP endpoints and chain email delivery.
* **[`02.EventProcessing`](02.EventProcessing)** — Fan out domain events (`OrderPlacedEvent`) into isolated analytics, loyalty, and webhook jobs.
* **[`03.Notifications`](03.Notifications)** — Multi-channel user onboarding (Email → SMS) with transient failure re-queuing.
* **[`04.WorkflowAutomation`](04.WorkflowAutomation)** — Multi-step order saga (Reserve Inventory → Charge Payment → Ship) with compensating rollback.
* **[`05.WebhookGateway`](05.WebhookGateway)** — Validate HMAC signatures, enqueue external webhooks in ~40–70 µs (`202 Accepted`), and deduplicate retries.
* **[`06.PqcMigration.Aot`](06.PqcMigration.Aot)** — Post-Quantum Cryptography (`MLKem` + `MLDsa` + `AesGcm`) batch data-at-rest migration in Native AOT (~2,400+ records/sec) with zero external dependencies.

---

## Data & Compute

* **[`10.BulkProcessing`](10.BulkProcessing)** — High-speed ingestion of 1,000+ catalog items with chained distributed cache invalidation.
* **[`11.EtlPipelines`](11.EtlPipelines)** — Staged Extract → Transform → Load pipeline with malformed payload filtering.
* **[`12.BackgroundCompute`](12.BackgroundCompute)** — CPU-bounded heavy report rendering with `SemaphoreSlim` throttling and cloud upload chaining.
* **[`13.RateLimiting`](13.RateLimiting)** — Throttle outbound API calls using `TokenBucketRateLimiter` to absorb bursts without hitting `429 Too Many Requests`.

---

## Monitoring & Integration

* **[`20.SystemIntegration`](20.SystemIntegration)** — Outbox-style cross-system synchronization across external ERP and CRM APIs.
* **[`21.ApiMonitoring`](21.ApiMonitoring)** — Endpoint health probing with automated incident paging, re-verification, and auto-resolution.
* **[`22.DeviceMonitoring`](22.DeviceMonitoring)** — Zero-allocation `readonly record struct` IoT telemetry stream with instant overheat actuator response.
* **[`23.DbPolling`](23.DbPolling)** — Bridge legacy SQL staging tables into WJb via a non-overlapping `.EverySeconds(1)` poller and batch fan-out.
* **[`24.FileWatcher`](24.FileWatcher)** — Deduplicate `FileSystemWatcher` events, wait for write-lock release, and archive imported files safely.
* **[`25.DynamicSchedules`](25.DynamicSchedules)** — Drive multi-tenant recurring schedules from a database table with runtime pause, resume, and interval updates.

---

## Migrations (Before → After)

* **[`30.MigrateHangfire`](30.MigrateHangfire)** — Replace runtime reflection, `Expression<Action<T>>`, and untyped `object[]` arguments with Native AOT typed payloads and `.WithRetry(...)`.
* **[`31.MigrateQuartz`](31.MigrateQuartz)** — Replace verbose `IJob` classes, `JobBuilder`, and `TriggerBuilder` boilerplate with fluent `.Schedule().Cron()` and `.EverySeconds()` pipelines.
* **[`32.MigrateChannels`](32.MigrateChannels)** — Upgrade hand-rolled `Channel<T>` and `BackgroundService` loops with bounded backpressure, automatic retries, and Dead-Letter Queue (DLQ) recovery.
* **[`33.MigrateBrokers`](33.MigrateBrokers)** — Eliminate external RabbitMQ/Redis clusters and Outbox table ceremony by running durable queues directly on SQL Server via `WJb.SqlServer`.

---

## Quick Run Commands

Run or publish any pattern in Release mode from the repository root (see each subfolder's `README.md` for specific details):

    dotnet run --project src/Patterns/01.JobQueues -c Release
    dotnet run --project src/Patterns/30.MigrateHangfire -c Release
    dotnet publish src/Patterns/22.DeviceMonitoring -c Release -r win-x64 -p:PublishAot=true

---

## Documentation & Resources

* **Documentation & Guides:** [wjb.pro/docs/basic](https://wjb.pro/docs/basic)
* **Architectural Patterns:** [wjb.pro/patterns](https://wjb.pro/patterns)
