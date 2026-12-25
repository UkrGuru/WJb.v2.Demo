# WJb v2 — Official Demo & Examples

**NativeAOT-first**, **zero-dependency** background job scheduler and high-throughput message engine for **.NET 11 (C# 15)**.

* **Up to 3.37M jobs/sec** & **0.27 B/op** (Native AOT)
* **0.55 ms cold boot** with **0 trimming/AOT warnings**
* **Zero runtime reflection** — compile-time wiring via `WJb.Generators`
* **Zero external dependencies** — no DI container, `ILogger`, or ORM required

> **Packages & Licensing:** This repository is MIT-licensed and contains the full demo source code. The commercial `.nupkg` packages (`WJb`, `WJb.SqlServer`, `WJb.UI`) are distributed via [wjb.pro](https://wjb.pro) with **zero runtime DRM or telemetry**.

---

## Quick Preview

    using WJb;

    await using var engine = WJbApp.Create();

    // Compile-time wiring via C# 15 Interceptors (zero reflection)
    engine.Map<OrderNotice>(item => Console.WriteLine($"Sent #{item.Id}"));

    await engine.EnqueueAsync(new OrderNotice(101));
    await engine.RunAsync(); // Drains the queue and exits automatically

---

## Repository Map

Each subfolder is self-contained and provides its own setup guide, architecture notes, and runnable CLI commands:

* **[`src/Basic`](src/Basic)** — 5 progressive samples: minimal console workflow, Native AOT worker, SQL Server cluster, 1M-message benchmark, and live crypto stream pipeline.
* **[`src/Patterns`](src/Patterns)** — 10 production architectural recipes covering job queues, event fan-out, sagas, ETL pipelines, and Native AOT device telemetry.
* **[`src/Articles`](src/Articles)** — Deep-dive architectural guides covering C# 15 Interceptors and atomic SQL Server continuations.
* **[`docs`](docs)** — Reference manuals for the `WJb` core engine, `WJb.SqlServer` storage provider, and `WJb.UI` dashboard.

---

## Getting Started

1. **Install SDK:** Ensure the [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) is installed.
2. **Fetch Packages:** Download the signed `.nupkg` files from [wjb.pro](https://wjb.pro) into a local `./packages` folder.
3. **Configure Feed:** Point a root `nuget.config` file to `./packages` as a local package source:

    <?xml version="1.0" encoding="utf-8"?>
    <configuration>
      <packageSources>
        <add key="WJb-Local" value="./packages" />
      </packageSources>
    </configuration>

4. **Build & Run:** Open `WJb.v2.Demo.slnx` or run any project directly via `dotnet run --project <path> -c Release`.

---

## Links & License

* **Portal & Docs:** [wjb.pro](https://wjb.pro)
* **Author:** Oleksandr Viktor ([ukrguru.com](https://ukrguru.com))
* **License:** MIT (`LICENSE`) for demo code; perpetual commercial license for WJb packages.

[![WJb v2.x on DevHunt](https://devhunt.org/badge/wjb-v2x.svg)](https://devhunt.org/tool/wjb-v2x)