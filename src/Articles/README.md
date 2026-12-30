# Technical Articles & Deep Dives (`src/Articles`)

Companion source code, compiler-generated artifacts, and architectural benchmarks for the **WJb v2** technical article series on **.NET 11 (C# 15)** and **Native AOT**. Each subfolder contains its own detailed `README.md`, code walkthrough, and runnable instructions.

---

## Companion Projects

* **[`01.Interceptors.Aot`](01.Interceptors.Aot)** — Replacing runtime reflection with C# 15 Interceptors and Source Generators (`<PublishAot>true</PublishAot>` with emitted generated files).
* **[`02.Benchmarks.Comparison`](02.Benchmarks.Comparison)** — Isolated multi-project benchmark suite (`02.Benchmarks.Comparison.slnx`) comparing `01.WJb.Aot`, `02.Quartz.Jit`, and `03.Hangfire.Jit` without polluting the main solution dependencies.
* **[`03.AtomicContinuations.SqlServer`](03.AtomicContinuations.SqlServer)** — Packing durable multi-step workflows into atomic, set-based SQL Server queries without external brokers.
* **[`04.CatToMoon.Mission`](04.CatToMoon.Mission)** — Fault-tolerant multi-pilot mission simulator combining a thin Blazor WebAssembly PWA (with offline IndexedDB command buffering), SQL Server durable/hybrid workflows, dynamic graph rerouting, and the built-in `WJb.UI` dashboard ([Live Demo](https://wjb.pro)).

---

## Quick Run Commands

Run, test, or publish the main companion projects from the repository root, or open `02.Benchmarks.Comparison.slnx` separately for comparative benchmarks:

    dotnet publish src/Articles/01.Interceptors.Aot -c Release -r win-x64 -p:PublishAot=true
    dotnet build src/Articles/02.Benchmarks.Comparison/02.Benchmarks.Comparison.slnx -c Release
    dotnet run --project src/Articles/03.AtomicContinuations.SqlServer -c Release
    dotnet run --project src/Articles/04.CatToMoon.Mission/CatToMoon.Server -c Release
    dotnet test src/Articles/04.CatToMoon.Mission/CatToMoon.Tests -c Release
