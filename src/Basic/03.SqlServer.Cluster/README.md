# 03.SqlServer.Cluster

Demonstrates multi-node durable job processing backed by **WJb.SqlServer** on **.NET 11 (C# 15)**. Two competing worker nodes (`Node-A` and `Node-B`) claim and process 20 `InvoiceJob` records atomically from SQL Server with zero duplicate executions.

> **Prerequisite:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../../README.md)) before building or running this sample.

---

## How It Works

1. **SQL Server Persistence:** Connects to LocalDB (`(localdb)\mssqllocaldb`) by default or uses the `WJB_SQL_CONNECTION` environment variable.
2. **Competing Consumers:** Starts two independent worker nodes (`Node-A` and `Node-B`) polling the same SQL Server queue concurrently.
3. **Atomic Delivery:** Enqueues 20 durable `InvoiceJob` items (`JobDeliveryMode.Durable`). SQL Server row-level locking (`UPDLOCK, READPAST`) ensures each job is claimed and executed exactly once across the cluster.

---

## Configuration

By default, the sample uses SQL Server LocalDB:

```text
Server=(localdb)\mssqllocaldb;Database=WJbDemoCluster;Trusted_Connection=True;TrustServerCertificate=True;
```

To target a custom SQL Server instance, set the `WJB_SQL_CONNECTION` environment variable before running:

```powershell
$env:WJB_SQL_CONNECTION = "Server=localhost;Database=WJbDemoCluster;User Id=sa;Password=YourPassword;TrustServerCertificate=True;"
```

---

## Running

```bash
dotnet run --project src/Basic/03.SqlServer.Cluster -c Release
```

---

## Sample Output

```text
=== WJb v2 SQL Server Multi-Node Cluster Demo ===

[Producer] Enqueueing 20 durable jobs across competing nodes...

[Node-A] Processed Invoice #5001 (\$6251.25) [1/20]
[Node-B] Processed Invoice #5005 (\$6256.25) [2/20]
[Node-A] Processed Invoice #5002 (\$6252.50) [3/20]
[Node-B] Processed Invoice #5006 (\$6257.50) [4/20]
...
[Node-A] Processed Invoice #5016 (\$6270.00) [20/20]

=== Cluster Summary ===
  Node-A: 12 jobs
  Node-B: 8 jobs
```

![SQL Server Multi-Node Cluster Demo](../../../assets/basic-03-01.jpg)
