# 01. Durable AI Agent (Support & Refund Workflow)

A Native AOT-compatible, crash-recoverable AI agent prototype built with **WJb v2** and **Microsoft.Extensions.AI** (`.NET 10` / `.NET 11`).

Instead of holding worker threads open during slow LLM reasoning or losing progress when a host process restarts, this sample models an AI agent as a sequence of resumable background jobs with **zero reflection**.

## What It Demonstrates

1. **Dynamic Decision Routing:** Evaluates incoming support tickets—routing standard inquiries straight to completion while sending high-probability refund requests (`>= 75%`) into the background polling pipeline.
2. **Non-Blocking Background Polling (`AllowBackgroundResponses`):** Persists `ResponseContinuationToken` to disk and chains iterations via WJb return-value continuations (`PollTicketSessionJob?`)—never blocking worker threads with `Task.Delay`.
3. **Full Host Restart & Crash Recovery:** Persists session snapshots to disk via source-generated JSON (`FileAgentSessionStore` + `SupportAgentJsonContext`). The demo completely stops and disposes **Host #1** at the HITL pause, boots a fresh **Host #2**, recovers the paused session from disk, and finishes execution. *(For multi-node transactional outbox guarantees across queue and session state, pair with `WJb.SqlServer`.)*
4. **Concurrency-Safe HITL & Expiring Approval Leases:** Uses an atomic Compare-and-Swap transition (`AwaitingHumanApproval` → `ProcessingApproval` → `Completed`/`Rejected`) with an expiring lease (`ApprovalLeaseExpiresAtUtc`). Duplicate signals are rejected while active, and stale leases left behind by a mid-approval worker crash can be reclaimed after expiration.
5. **100% Native AOT Ready:** Uses `System.Text.Json` source generation and compile-time `WJb.Generators` interceptors—zero runtime reflection or trimming warnings.

## Project Structure

```text
01.DurableAgent.Console/
├── Program.cs                        # Two-phase WJbHost lifecycle & workflow orchestration
├── Contracts/
│   ├── SupportAgentContracts.cs      # Immutable records, lease fields & workflow states
│   └── SupportAgentJsonContext.cs    # Compile-time JsonSerializerContext
└── Clients/
    └── SimulatedAgentClients.cs      # FileAgentSessionStore (CAS + Lease) & offline IChatClient
```

## How to Run

The sample uses deterministic offline simulations and local file persistence by default, so **no API keys or SQL Server setup are required**.

### Run with JIT (.NET 10 / .NET 11)

```bash
dotnet run --project src/AI/01.DurableAgent.Console/01.DurableAgent.Console.csproj -f net11.0
```

### Publish & Run as Native AOT Binary

```bash
dotnet publish src/AI/01.DurableAgent.Console/01.DurableAgent.Console.csproj -c Release -f net11.0
./src/AI/01.DurableAgent.Console/bin/Release/net11.0/publish/01.DurableAgent.Console
```

### Run xUnit v3 Tests

```bash
dotnet test tests/AI/01.DurableAgent.Tests/01.DurableAgent.Tests.csproj
```

## Sample Output

```text
=== PHASE 1: Starting Host #1 ===
[Step 1] Classifying ticket TCK-9000...
[Step 1] Category: GeneralInquiry (Refund prob: 8%)
[Step 1] Completed without refund workflow.
[Step 1] Classifying ticket TCK-9001...
[Step 1] Category: BillingRefund (Refund prob: 92%)
[Step 2] Polling background model for TCK-9001 (Attempt #1)...
[Step 2] Model still working. Persisted token 'bg_token_step_1' -> continuation.
[Step 2] Polling background model for TCK-9001 (Attempt #2)...
[Step 2] Model still working. Persisted token 'bg_token_step_2' -> continuation.
[Step 2] Polling background model for TCK-9001 (Attempt #3)...
[Step 2] PAUSED: Tool 'RefundOrder' requires human approval (RequestId: req_refund_01).

=== Host #1 completely stopped & disposed (simulating process restart) ===

=== PHASE 2: Starting Host #2 & Recovering Session ===
>>> Recovered session TCK-9001 in state 'AwaitingHumanApproval' for RefundOrder (\$149.99). Approving... <<<

[Step 3] Claimed lock & resuming TCK-9001 with decision Approved=True...
[Step 3] Ignored duplicate or concurrent approval signal for TCK-9001.
[Step 3] DONE: Refund approved for call 'req_refund_01'. Funds have been returned.
```

## Exploring `WJb.AI`

This prototype serves as an architectural blueprint for a dedicated **`WJb.AI`** add-on package—bringing lightweight, Native AOT durable orchestration to `Microsoft.Extensions.AI` without heavy workflow servers. Feedback and ideas are welcome in the repository discussions.
