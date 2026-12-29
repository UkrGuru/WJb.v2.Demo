# 09. Blazor Server Dashboard Integration

Demonstrates how to integrate **WJb v2** directly into an **ASP.NET Core Blazor Web App** (`InteractiveServer`) without any separate Blazor UI NuGet package:

* Injects **`IWJbClient`** to trigger a 3-step declarative workflow (`ImportCustomersInput` → `ReportInput` → `EmailInput`) via compile-time return-based continuations.
* Injects **`IWJbHost`** to render live `WJbHostSnapshot` counters (`Enqueued`, `Completed`, `Active`) and manage the Dead-Letter Queue via **`Host.Admin`** (`RequeueFailedAsync` / `PurgeFailedAsync`).
* Tracks real-time step progress (`0%` → `100%`) and filters runs by UTC date (`<InputDate>`) while keeping the built-in **`WJb.UI`** dashboard mounted at `/wjb`.

## Run

```bash
dotnet run --project src/Basic/09.BlazorDashboard
```

1. Open **`http://localhost:5000`** (or the console URL printed on startup) in your browser.
2. Click **▶ Run Demo Workflow** to watch all 3 steps execute sequentially and stream live progress updates (`0%` → `100%`).
3. Click **⚠ Simulate Failure (DLQ)** to inspect failed items and test one-click **Requeue All** / **Purge** recovery.
4. Click **Open built-in WJb.UI (/wjb)** to view the standalone Native AOT Admin Dashboard running side by side.

## Sample Output

### Live Workflow Execution (`generate-report` at 75%)
![Blazor Workflow Progress](../../../assets/basic-09-01.jpg)

### All 3 Workflow Steps Completed (`100%`)
![Blazor Workflow Completed](../../../assets/basic-09-02.jpg)
