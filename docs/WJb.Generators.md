# WJb.Generators

Compile-time Roslyn Incremental Source Generator (`IIncrementalGenerator`) and **C# Interceptor** engine for **WJb v2** (**.NET 10+ / C# 14+**).

`WJb.Generators` eliminates all runtime reflection, dynamic delegate compilation (`Expression.Compile`), and assembly scanning by rewriting registration call sites at compile time and generating Native AOT-safe UTF-8 JSON serializers.

---

## How It Works

When you install the **`WJb`** NuGet package, `WJb.Generators.dll` is automatically attached as a Roslyn analyzer (`analyzers/dotnet/cs/WJb.Generators.dll`), and `buildTransitive/WJb.props` enables the `WJb.Generated` interceptor namespace in your project.

During compilation, the generator inspects your syntax trees and emits three zero-overhead artifacts:

1. **Compile-Time Interceptors (`[InterceptsLocation]`):**
   * Rewrites `builder.Map<TPayload>(...)` and `app.Map<TPayload>(...)` calls into direct `RegisterMapped<TPayload>(...)` invocations with strongly-typed, zero-boxing `DirectActionHandler<TPayload>` adapters.
   * Rewrites `Map<TPayload, TProgress>(...)` calls into `RegisterMapped<TPayload, TProgress>(...)` invocations with `DirectProgressActionHandler<TPayload, TProgress>` adapters, injecting `IProgress<TProgress>?` when requested.
   * Rewrites `builder.Schedule(...)` and `builder.Schedule<TJob>()` calls into `builder.RegisterScheduled(...)` with direct DI resolution (`IServiceProvider.GetService(...)`) and deterministic `IDisposable` / `IAsyncDisposable` cleanup.
2. **Reflection-Free Payload Serializers (`IPayloadSerializer<TPayload>`):**
   * Generates bespoke `IPayloadSerializer<TPayload>` implementations backed by `System.Text.Json.Serialization.Metadata.JsonTypeInfo<TPayload>` and `IBufferWriter<byte>` for `Hybrid` and `Durable` delivery modes.
3. **Source-Generated JSON Context (`WJbAotJsonContext`):**
   * Emits a partial `JsonSerializerContext` decorated with `[JsonSerializable(typeof(...))]` for every distinct payload type (including scalars, enums, nullable types, arrays, `List<T>`, records, and deeply nested DTOs), ensuring full Native AOT and trimmer compatibility.

---

## Supported Signatures & Types

### Handler Return Types
All intercepted `Map<T>` and `Schedule` delegates support:
* `void`
* `Task`
* `ValueTask`
* `ActionResult`
* `Task<ActionResult>`
* `ValueTask<ActionResult>`

### Dependency Injection
Any parameter in an intercepted lambda or typed job constructor/method (other than `TPayload`, `IProgress<TProgress>`, and `CancellationToken`) is automatically resolved from the configured `IServiceProvider` at compile time without reflection.

### Payload Types (`TPayload`)
* **Primitives & Built-ins:** `string`, `byte`, `short`, `int`, `long`, `float`, `double`, `decimal`, `bool`, `Guid`, `DateTime`, `DateTimeOffset`, and `Nullable<T>` equivalents.
* **Enums:** Any C# `enum` type.
* **Collections:** Single-dimensional arrays (`T[]`) and `List<T>`.
* **Complex DTOs:** Classes, structs, `record`, `record struct` (both parameterized constructors and `init` / `set` object initializers), and nested types across multiple compilation files.

---

## Local Project Reference Setup (Without NuGet)

If you reference `WJb` and `WJb.Generators` directly via `<ProjectReference>` (e.g., in tests or local apps) instead of the NuGet package, configure your `.csproj` as follows:

```xml
<PropertyGroup>
    <InterceptorsNamespaces>\$(InterceptorsNamespaces);WJb.Generated</InterceptorsNamespaces>
</PropertyGroup>

<ItemGroup>
    <ProjectReference Include="path\to\WJb.csproj" />
    <ProjectReference Include="path\to\WJb.Generators.csproj"
                      OutputItemType="Analyzer"
                      ReferenceOutputAssembly="false" />
</ItemGroup>
```

---

## Debugging Generated Code

To inspect the generated C# interceptors and `WJbAotJsonContext` on disk during development, add the following property to your consuming `.csproj`:

```xml
<PropertyGroup>
    <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
    <CompilerGeneratedFilesOutputPath>\$(BaseIntermediateOutputPath)\Generated</CompilerGeneratedFilesOutputPath>
</PropertyGroup>
```
