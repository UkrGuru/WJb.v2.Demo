# 01.QuickStart.Console

Demonstrates the minimal `WJbApp` workflow on **.NET 11 (C# 15)** with zero external dependencies. It registers compile-time intercepted job handlers, chains multiple payloads inside a single execution pass, and exits automatically once the queue drains.

> **Prerequisite:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../../README.md)) before building or running this sample.

---

## How It Works

1. **Zero-Reflection Mapping:** Registers strongly typed handlers via `app.Map<EmailPayload>(...)` and `app.Map<LogPayload>(...)` using C# 15 compile-time interceptors.
2. **Job Chaining:** Enqueues an initial `EmailPayload`, which triggers a follow-up `LogPayload` upon completion.
3. **Run-Until-Idle Lifecycle:** Drains all queued and chained jobs via `await app.RunAsync()` and shuts down cleanly as soon as the queue is empty.

---

## Running

```bash
dotnet run --project src/Basic/01.QuickStart.Console -c Release
```

---

## Sample Output

```text
=== WJb v2 Quick Start ===

[Action] SendEmail -> user@test.com via smtp.local
[Action] Log -> Email sent to user@test.com

=== Completed ===
```

![QuickStart Console Demo](../../../assets/basic-01-01.jpg)
