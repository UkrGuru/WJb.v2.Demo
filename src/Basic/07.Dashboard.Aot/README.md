# 07. Lightweight Native AOT Dashboard (`WJb.UI`)

Demonstrates **`WJb.UI`** running inside a Native AOT ASP.NET Core `WebApplication.CreateSlimBuilder` host (`<PublishAot>true</PublishAot>`) with zero Blazor Server state and zero reflection.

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

Open **`http://127.0.0`** in your browser to inspect live counters, job schedules, failure counts, and trigger scheduled jobs on demand.

## Endpoints Exposed

* **`GET /wjb`** — Self-contained dark-mode HTML dashboard with 2-second auto-refresh.
* **`GET /wjb/api/status`** — Pure `Utf8JsonWriter` snapshot (`enqueued`, `completed`, `failed`, `active`, `jobs[]`).
* **`POST /wjb/api/jobs/{id}/trigger`** — Manually enqueues a scheduled job by its ID.

## Sample Output

![WJb v2 Native AOT Dashboard](../../../assets/basic-07-01.jpg)
