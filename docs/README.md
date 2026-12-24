# Package Documentation (`docs`)

Full API manuals and architecture specifications for the commercial **WJb v2** packages (`WJb`, `WJb.SqlServer`, `WJb.UI`) on **.NET 11 (C# 15)**.

> **Why are these files here?** Because the compiled `.nupkg` packages are distributed through the [WJb.Pro Downloads Portal](https://wjb.pro) after license activation, these package-bundled READMEs are mirrored here so you can evaluate the complete API surface, delivery modes, SQL Server schema, and HTTP endpoints before purchasing a license.

---

## Included Manuals

* **[`WJb.md`](WJb.md)** — Core runtime (`WJbApp` and `WJbHost`), C# 15 compile-time interceptors, Cron scheduling, SoA state architecture, and delivery modes (`InMemory`, `Hybrid`, `Durable`).
* **[`WJb.SqlServer.md`](WJb.SqlServer.md)** — Durable SQL Server storage provider, monotonic fencing tokens, non-blocking queue dequeue, lease heartbeats, and database schema.
* **[`WJb.UI.md`](WJb.UI.md)** — Zero-reflection Native AOT Minimal API admin dashboard, live pause/resume/trigger controls, and Dead-Letter Queue (DLQ) endpoints.

---

## Getting the Packages

1. Obtain a perpetual Solo or Organization license at [wjb.pro](https://wjb.pro) (zero runtime DRM or phone-home telemetry).
2. Download the signed `.nupkg` files from the portal into your local `./packages` folder (see the [root README](../README.md#getting-started)).
