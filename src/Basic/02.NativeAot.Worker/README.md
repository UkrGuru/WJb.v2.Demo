# 02.NativeAot.Worker

Demonstrates a long-running background worker (`WJbHost`) compiled with **Native AOT** (`<PublishAot>true</PublishAot>`) on **.NET 11 (C# 15)**. It combines typed payload handling (`Map<OrderCreated>`) with recurring scheduled tasks (`Schedule`) using compile-time source generation and zero reflection.

> **Prerequisite:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../../README.md)) before building or running this sample.

---

## How It Works

1. **Zero-Reflection Registration:** Uses `Map<OrderCreated>(...)` and `Schedule(...)` with C# 15 compile-time interceptors and source-generated UTF-8 JSON serialization, producing zero trimming or AOT warnings.
2. **Mixed Workload Execution:** Runs a 1-second recurring worker heartbeat alongside on-demand `OrderCreated` jobs inside a single `WJbHost` lifecycle.
3. **Sub-Millisecond Cold Startup:** Achieves **0.55 ms** host boot latency when compiled as a standalone Native AOT executable.

---

## Running (JIT)

```bash
dotnet run --project src/Basic/02.NativeAot.Worker -c Release
```

## Building & Running (Native AOT)

```bash
dotnet publish src/Basic/02.NativeAot.Worker -c Release -r win-x64 -p:PublishAot=true -o ./publish/worker
./publish/worker/02.NativeAot.Worker.exe
```

---

## Sample Results

### 1. JIT / Visual Studio Debugger (`19.47 ms` boot)
```text
=== WJb v2 Native AOT Worker (Booted in 19.47 ms) ===

[Map] Processed order #1001 ($49.90) [1/3]
[Map] Processed order #1002 ($129.00) [2/3]
[Map] Processed order #1003 ($19.50) [3/3]
[Schedule] Worker heartbeat #1

=== Done: 3 orders, 1 heartbeats ===
```

![Native AOT Worker (Debugger)](../../../assets/basic-02-01.jpg)

### 2. Native AOT (`win-x64` — `0.55 ms` boot)
```text
=== WJb v2 Native AOT Worker (Booted in 0.55 ms) ===

[Map] Processed order #1001 (\$49.90) [1/3]
[Map] Processed order #1002 (\$129.00) [2/3]
[Map] Processed order #1003 (\$19.50) [3/3]
[Schedule] Worker heartbeat #1

=== Done: 3 orders, 1 heartbeats ===
```

![Native AOT Worker (Standalone AOT)](../../../assets/basic-02-02.jpg)
