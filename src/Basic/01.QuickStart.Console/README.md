# Replacing Runtime Reflection with C# 15 Interceptors for Background Jobs in .NET 11

Traditional .NET background job libraries—such as Hangfire or Quartz.NET—were designed in the JIT era. Their architectures rely heavily on runtime reflection: serializing `Expression<Action>` trees into strings, scanning assemblies at startup, invoking `ActivatorUtilities`, and resolving deep DI graphs on the fly.

With **.NET 11** and **C# 15**, the ecosystem has firmly shifted toward **Native AOT**, instant cold starts, and predictable memory footprints. When you compile a reflection-based job engine with `<PublishAot>true</PublishAot>`, you immediately run into trimming warnings (`IL2026`, `IL3050`), missing runtime type metadata, and production failures.

When architecting **WJb v2**, we dropped runtime reflection altogether and moved handler binding, dispatching, lifecycle management, and serialization to compile time using **Roslyn Source Generators** and **C# 15 Interceptors**.

---

## The Cost of Runtime Reflection and Expression Trees

In conventional .NET schedulers, enqueueing a background job typically looks like this:

```csharp
// Classic approach: expression trees + runtime reflection
BackgroundJob.Enqueue<IEmailService>(x => x.SendWelcomeAsync(userId));
```

Under the hood, that single call triggers an expensive chain of operations:

1. Parsing the `Expression` tree every time a job is enqueued.
2. Extracting `MethodInfo`, parameter types, and serializing arguments via reflection.
3. Discovering target types and resolving dependencies through `IServiceProvider` at execution time.
4. Heap allocations on every call and broken Native AOT trimming unless you manually annotate everything with `[DynamicallyAccessedMembers]`.

In microservices, serverless functions, and high-throughput workers, this becomes a direct bottleneck—increasing cold start latency, RSS memory usage, and GC pressure on the hot path.

---

## WJb v2 Architecture: Zero-Reflection at Compile Time

We designed **WJb v2** around three core principles:

* **Zero-allocation struct contracts** (`readonly record struct`) passed through internal channels without GC overhead.
* **A clean, declarative API** (`WJbHost.Create` and `WJbApp.Create`) with no marker interfaces, attributes, or base classes.
* **Compile-time wiring via `WJb.Generators`**, which analyzes `.Map<TPayload>(...)` and `.Schedule<TJob>()` call sites during compilation and rewrites them using **C# 15 Interceptors** into strongly typed generated code.

### 1. What the Developer Writes

You define a lightweight `readonly record struct` payload and register either a lambda delegate via `.Map<TPayload>(...)` or a scheduled job class via `.Schedule<TJob>()`:

```csharp
using Microsoft.Extensions.DependencyInjection;
using WJb;

var services = new ServiceCollection();
services.AddSingleton<IEmailSender, ConsoleEmailSender>();
services.AddSingleton<AppMetrics>();

await using var serviceProvider = services.BuildServiceProvider();

await using var host = WJbHost.Create(wjb =>
{
    wjb.UseServices(serviceProvider);

    // Intercepted by WJbInterceptors.Intercept_Map_SendEmailJob_0
    wjb.Map<SendEmailJob>(async (SendEmailJob job, IEmailSender sender, AppMetrics metrics, CancellationToken ct) =>
    {
        await sender.SendAsync(job.UserId, job.Template, ct);
        metrics.IncrementProcessed();
    }, JobDeliveryMode.InMemory);

    // Intercepted by WJbInterceptors.Intercept_ScheduleTyped_CleanupJob_0
    wjb.Schedule<CleanupJob>().EverySeconds(1);
});

await host.StartAsync();

await host.EnqueueAsync(new SendEmailJob(42, "welcome"));
await host.EnqueueAsync(new SendEmailJob(43, "onboarding"));
await host.EnqueueAsync(new SendEmailJob(44, "pro-tip"));

public readonly record struct SendEmailJob(long UserId, string Template);

public sealed class CleanupJob(AppMetrics metrics) : IAsyncDisposable
{
    public ValueTask ExecuteAsync(CancellationToken ct) => ValueTask.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
```

### 2. What It Expands Into at Compile Time

At runtime, `WJbBuilder.Map<TPayload>(Delegate handler, ...)` is never actually called—executing it directly would require `DynamicInvoke` and parameter reflection.

Instead, **`WJbSourceGenerator` emits a `file static class WJbInterceptors`** and intercepts both call sites via `[InterceptsLocation]`, redirecting them to `RegisterMapped<TPayload>` and `RegisterScheduled<TJob>` alongside a compile-time UTF-8 payload serializer (`PayloadSerializer_SendEmailJob.Instance`):

```csharp
// Actual code emitted by WJbSourceGenerator (with <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>)
namespace WJb.Generated
{
    file sealed class PayloadSerializer_SendEmailJob : global::WJb.IPayloadSerializer<global::SendEmailJob>
    {
        public static readonly PayloadSerializer_SendEmailJob Instance = new();

        public void Serialize(global::System.Buffers.IBufferWriter<byte> bufferWriter, global::SendEmailJob payload)
        {
            using var writer = new global::System.Text.Json.Utf8JsonWriter(bufferWriter);
            writer.WriteStartObject();
            writer.WriteNumber("UserId"u8, payload.UserId);
            writer.WriteString("Template"u8, payload.Template);
            writer.WriteEndObject();
            writer.Flush();
        }

        public global::SendEmailJob Deserialize(global::System.ReadOnlySpan<byte> utf8Json)
            => WJbAotJsonContext.Deserialize_SendEmailJob(utf8Json);
    }

    file static class WJbInterceptors
    {
        [InterceptsLocation(1, "qLaC8VolfTl7nOzR02nawSYDAABQcm9ncmFtLmNz")]
        public static WJbBuilder Intercept_Map_SendEmailJob_0(
            this WJbBuilder builder,
            Delegate handler,
            global::WJb.JobDeliveryMode deliveryMode)
        {
            var typed = (global::System.Func<global::SendEmailJob, global::IEmailSender, global::AppMetrics, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task>)handler;
            return builder.RegisterMapped<global::SendEmailJob>((payload, services, ct) =>
            {
                if (services is null)
                    throw new InvalidOperationException("IServiceProvider is not configured. Call UseServices(...) during setup.");

                var arg_1 = (global::IEmailSender)(services.GetService(typeof(global::IEmailSender))
                    ?? throw new InvalidOperationException("Service global::IEmailSender is not registered in IServiceProvider."));
                var arg_2 = (global::AppMetrics)(services.GetService(typeof(global::AppMetrics))
                    ?? throw new InvalidOperationException("Service global::AppMetrics is not registered in IServiceProvider."));

                return AwaitVoidAsync(typed(payload, arg_1, arg_2, ct));

                static async ValueTask<ActionResult> AwaitVoidAsync(Task task)
                {
                    await task.ConfigureAwait(false);
                    return ActionResult.Success();
                }
            }, deliveryMode, PayloadSerializer_SendEmailJob.Instance);
        }

        [InterceptsLocation(1, "qLaC8VolfTl7nOzR02nawbcEAABQcm9ncmFtLmNz")]
        public static ScheduleBuilder<global::CleanupJob> Intercept_ScheduleTyped_CleanupJob_0(this WJbBuilder builder)
        {
            return builder.RegisterScheduled<global::CleanupJob>((services, ct) =>
            {
                if (services is null)
                    throw new InvalidOperationException("IServiceProvider is not configured. Call builder.UseServices(...) in WJbHost.Create().");

                var ctorArg_0 = (global::AppMetrics)(services!.GetService(typeof(global::AppMetrics))
                    ?? throw new InvalidOperationException("Service global::AppMetrics is not registered in IServiceProvider."));
                var job = new global::CleanupJob(ctorArg_0);

                return AwaitVoidAsync(job, job.ExecuteAsync(ct));

                static async ValueTask<ActionResult> AwaitVoidAsync(global::CleanupJob instance, ValueTask task)
                {
                    try { await task.ConfigureAwait(false); return ActionResult.Success(); }
                    finally { await instance.DisposeAsync().ConfigureAwait(false); }
                }
            });
        }
    }
}
```

To both the JIT and Native AOT compiler, this generated code is indistinguishable from hand-written C#:

* Zero `DynamicInvoke`, `Expression.Compile()`, or `MethodInfo.Invoke()`.
* Zero assembly scanning on startup, and automatic `try / finally` disposal for `IDisposable` / `IAsyncDisposable` scheduled jobs.
* Deterministic, reflection-free UTF-8 JSON serialization (`"UserId"u8`, `"Template"u8`) for persistent `JobDeliveryMode.Hybrid` and `JobDeliveryMode.Durable` modes.

---

## Real-World Impact on .NET 11 Native AOT

Publishing the standalone Native AOT binary (`dotnet publish -c Release -r win-x64` with `<PublishAot>true</PublishAot>` and `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`) completes cleanly with **zero trimming warnings (`IL2026` / `IL3050`)**, executing the entire host initialization and 3 background jobs in **1.13 ms**:

![Native AOT Publish and Execution](../../../assets/article-01-01.jpg)

*(Debug / Console run verification:)*

![Native AOT Console Output](../../../assets/article-01-02.jpg)

Across our benchmarks and AOT probes, moving job wiring from runtime to compile time delivers three measurable gains:

1. **100% Native AOT & Trimming Compatibility.** Zero `IL2026` or `IL3050` warnings. The trimmer sees direct references to payload types, constructors, services, and serializers, safely stripping unused code.
2. **Instant Cold Starts.** Because there is no startup type discovery or metadata building, our Native AOT binary (`01.Interceptors.Aot`) processes its workload in **1.13 ms** (and our minimal `05.CryptoProbe.Aot` probe exits in **0.55 ms**).
3. **Millions of Jobs/Sec with Near-Zero Allocations.** Eliminating reflection and passing `readonly record struct` payloads through channels yields **3,366,349 jobs/sec** at **0.27 B/op** under Native AOT (and **2,061,064 jobs/sec** at **0.55 B/op** under JIT).

---

## Try It Yourself & Explore the Code

You can inspect the generated C# 15 interceptor files (`<EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>`), run the benchmarks locally, and test zero-broker SQL Server clustering in our public demo repository:

* **Companion Project (`01.Interceptors.Aot`):** [https://github.com](https://github.com)
* **Demo Repository (.NET 11 / C# 15):** [https://github.com](https://github.com)
* **Documentation & Architecture:** [wjb.pro](https://wjb.pro)

How are you handling background processing or source-generated DI patterns in your .NET 11 / Native AOT services? Feel free to share your setup or questions in the comments!
