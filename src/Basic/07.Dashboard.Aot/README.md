# 07. Native AOT Admin Dashboard (`WJb.UI`)

Demonstrates **`WJb.UI`** running inside a Native AOT ASP.NET Core `WebApplication.CreateSlimBuilder` host (`<PublishAot>true</PublishAot>`) using **`services.AddWJb(...)`**, **`IWJbClient`** injection, and **`app.MapWJbDashboard("/wjb")`** with zero Blazor Server state, zero reflection, and full **`IWJbAdmin`** operational controls.

## Run or Publish (Native AOT)

### Run directly
```bash
dotnet run -c Release
```

### Publish & run Native AOT binary
```bash
dotnet publish -c Release -r win-x64 -o ./publish/dashboard
./publish/dashboard/07.Dashboard.Aot.exe
```

Open **`http://127.0.0`** in your browser to inspect live counters, pause/resume jobs, trigger scheduled tasks on demand, and manage the Dead-Letter Queue (DLQ).

## Features Demonstrated

* **Native ASP.NET Core DI & Hosting (`services.AddWJb` & `IWJbClient`):** Registers `IWJbHost`, `IWJbClient`, automatic service injection, and managed `IHostedService` lifecycle in a single call, with parameterless `app.MapWJbDashboard("/wjb")` mounting.
* **Live Telemetry Cards:** Real-time `Enqueued`, `Completed`, `Pending Queue`, `DLQ Failed`, and `Active Workers` counters with 2-second auto-refresh.
* **Job Lifecycle Controls (`IWJbAdmin`):**
  * **Pause / Resume:** Dynamically halt or resume execution for individual jobs without restarting the host.
  * **Trigger:** Manually enqueue recurring scheduled jobs on demand.
* **Dead-Letter Queue (DLQ) Management:**
  * Inspect failed payloads, attempt counts, UTC failure timestamps, and error messages.
  * **Requeue Batch / Staggered Requeue:** Re-process failed items immediately or with a staggered delay (`+5s` spacing) to prevent downstream spikes.
  * **Purge DLQ:** Clean up non-recoverable failed records per job or across the entire queue.

## Endpoints Exposed

* **`GET /wjb`** — Self-contained dark-mode Admin HTML dashboard.
* **`GET /wjb/api/status`** — Pure `Utf8JsonWriter` host & per-job stats snapshot.
* **`GET /wjb/api/admin/stats`** — Standalone per-job admin metrics & disabled state.
* **`GET /wjb/api/admin/failed`** — Inspect Dead-Letter Queue items (`jobId`, `limit`).
* **`POST /wjb/api/jobs/{id}/trigger`** — Manually enqueue a scheduled job.
* **`POST /wjb/api/jobs/{id}/pause` & `/resume`** — Toggle job execution state.
* **`POST /wjb/api/admin/failed/requeue` & `/purge`** — Batch-requeue or purge DLQ records.

## Sample Output

![Native AOT Console Startup](../../../assets/basic-07-01.jpg)
![WJb v2 Admin Dashboard & DLQ Table](../../../assets/basic-07-02.jpg)
![JSON Telemetry Snapshot (/wjb/api/status)](../../../assets/basic-07-03.jpg)
![Dead-Letter Queue JSON API (/wjb/api/admin/failed)](../../../assets/basic-07-04.jpg)
