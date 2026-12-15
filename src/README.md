# WJb v2 — Source Examples & Patterns

This directory contains runnable examples, Native AOT workers, SQL Server cluster setups, observability demos, and throughput benchmarks for **WJb v2** on **.NET 11 (C# 15)**.

> **Prerequisite:** Before building or running any project below, extract your licensed `.nupkg` files (`WJb` and `WJb.SqlServer`) from the [WJb.Pro Downloads Portal](https://wjb.pro) to your local feed folder (e.g., `C:\Install\WJbPackages`) and configure `nuget.config` as described in the [root README](../README.md).

## Directory Overview

| Folder | Focus | What's Inside |
| :--- | :--- | :--- |
| **[`Basic/`](Basic)** | Core API & Fundamentals | Minimalist console workflows (`WJbApp`), Native AOT worker publishing (`<PublishAot>true</PublishAot>`), SQL Server clustering, 1M-message benchmarks, real-time crypto pipelines, and `dotnet-counters` observability (`06.Observability.Counters`) |
| **[`Patterns/`](Patterns)** | Production Recipes | Real-world architectural patterns for messaging workflows, bulk data pipelines, and distributed monitoring/outbox integration |

## Package Reference

* **[`WJb` Core Engine & Generators](../docs/WJb.md)**
* **[`WJb.SqlServer` Storage Provider](../docs/WJb.SqlServer.md)**
