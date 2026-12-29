# 08. Minimal Web API with Live Job Progress (`IProgress<T>`)

Demonstrates how to combine **`services.AddWJb(...)`**, **`IWJbClient`**, and strongly-typed **`IProgress<T>`** inside a Native AOT-ready ASP.NET Core Minimal API (`WebApplication.CreateSlimBuilder` + `JsonSerializerContext`) to enqueue long-running background jobs (`POST /jobs`) and poll real-time percentage progress (`GET /jobs` and `GET /jobs/{id}`), alongside the built-in **`WJb.UI`** dashboard (`/wjb`).

## Run & Test with `.http`

1. Start the project:
   ```bash
   dotnet run --project src/Basic/08.WebApiProgress
   ```
2. Open **`08.WebApiProgress.http`** in Visual Studio (or VS Code REST Client):
   * Send **`POST http://localhost:5102/jobs`** to enqueue a 5-second background job (`202 Accepted` + `jobId`).
   * Send **`GET http://localhost:5102/jobs`** repeatedly to watch live progress advance from `0%` to `100%` (`Done ✅`).
   * Open **`http://localhost:5102/wjb`** in your browser to inspect the built-in Admin Dashboard.

## Sample Output

### Live Job Progress via `.http` Client (`POST /jobs` & `GET /jobs`)
![Minimal Web API Live Progress](../../../assets/basic-08-01.jpg)
