# 06.PqcMigration.Aot

A minimal, self-contained Native AOT background worker demonstrating **Post-Quantum Cryptography (PQC)** data-at-rest batch migration using **WJb v2** (`WJbApp`) and native .NET 10+ cryptographic primitives (`MLKem` and `MLDsa`).

## What It Demonstrates

- **Hybrid PQC Encryption Pipeline:** Combines **ML-KEM-768** (Kyber) for quantum-resistant key encapsulation with **AES-256-GCM** for payload encryption and **ML-DSA-65** (Dilithium) for integrity signatures.
- **Zero-Reflection Payload-Driven Orchestration:** Uses `app.Map<PqcBatchJob>(...)` and explicit batch chaining compiled at build time via WJb v2 C# Source Generators and Interceptors—with zero external package dependencies.
- **Memory Hygiene:** Immediately wipes derived shared secrets from memory via `CryptographicOperations.ZeroMemory`.

## Prerequisites

- **.NET 10 SDK** or **.NET 11 SDK**
- OS with native PQC support:
  - **Windows:** Windows 11 24H2+ / Windows Server 2025 (Windows CNG PQC)
  - **Linux:** Distributions with **OpenSSL 3.5+**

## Run & Publish

### Run in JIT mode
```bash
dotnet run -f net11.0
```

### Publish & Run as Native AOT (`win-x64`)
```bash
dotnet publish -c Release -r win-x64 -f net11.0
.\bin\Release\net11.0\win-x64\publish\06.PqcMigration.Aot.exe
```

## Sample Output

```text
=== WJb v2: Post-Quantum Cryptography (ML-KEM + ML-DSA) Batch Migration ===
Platform PQC Support -> ML-KEM: True, ML-DSA: True
[Batch] Processed IDs 1..500 (500 records) in 190 ms
[Batch] Processed IDs 501..1000 (500 records) in 208 ms
[Batch] Processed IDs 1001..1500 (500 records) in 206 ms
[Batch] Processed IDs 1501..2000 (500 records) in 206 ms
[Batch] Processed IDs 2001..2500 (500 records) in 211 ms

[DONE] Migrated 2,500 records in 1025 ms (2,438 records/sec).
```

## Production Scaling Options

To scale this minimal in-memory `WJbApp` example to enterprise workloads (terabytes of data at rest), WJb v2 provides the following architectural building blocks out of the box:

- **Persistent Multi-Node Execution (`WJb.SqlServer` + `WJbHost`):** Switch from `WJbApp` to `WJbHost.Create(...)` with `.UseSqlServer(...)` and `JobDeliveryMode.Durable` to distribute PQC batches across multiple worker nodes with distributed leasing and crash recovery.
- **Atomic Continuations (`AcknowledgeAndEnqueueBatchAsync`):** When backed by `WJb.SqlServer`, commit batch completion and enqueue the next step atomically inside a single database transaction so no batch is ever lost or duplicated on failure.
- **Fan-Out Partitioning (`EnqueueBatchAsync`):** Seed multiple independent partition ranges (e.g., sharded by tenant or primary key range) in a single set-based call to saturate multi-core CPUs across a cluster.
- **Adaptive Concurrency & Retry Policies:** Configure `.MaxConcurrency(n)` to cap CPU utilization during peak hours and chain `.WithRetry(maxRetries, delay, exponentialBackoff: true)` to handle transient storage or HSM errors.
- **Dead-Letter Queue & Live Monitoring (`WJb.UI` & `IWJbAdmin`):** Embed the Native AOT web dashboard (`MapWJbDashboard`) and health checks (`AddHealthChecks().AddWJb()`) to monitor throughput (`GetSnapshot()`) and inspect or requeue failed batches (`RequeueFailedAsync<PqcBatchJob>`).
- **HSM / KMS Key Offloading:** Inject a key-management service via DI (`UseServices` or `AddWJb`) to load keys from Azure Key Vault, AWS KMS, or PKCS#11 HSM instead of ephemeral in-memory keys.
