# 01. Durable AI Agent (Support & Refund Workflow)

A Native AOT-compatible durable AI agent prototype built with **WJb v2** and **Microsoft.Extensions.AI** (`.NET 10` / `.NET 11`).

Instead of holding worker threads open during slow LLM reasoning or losing state when a container restarts, this sample models an AI agent as a sequence of atomic, resumable background jobs with **zero reflection**.

## What It Demonstrates

1. **Dynamic Decision Routing:** Evaluates incoming support tickets and branches the workflow at runtime based on refund probability.
2. **Non-Blocking Background Polling (`AllowBackgroundResponses`):** Saves `ResponseContinuationToken` between polling iterations and reschedules via `EnqueueAsync`, freeing worker threads while the model thinks.
3. **Human-in-the-Loop (HITL) Pause & Resume (`ToolApprovalRequestContent`):** Suspends execution when the model requests a sensitive tool call (`RefundOrder`) and resumes only after receiving an external operator approval signal.
4. **100% Native AOT Ready:** Uses `System.Text.Json` source generation (`SupportAgentJsonContext`) and compile-time `WJb.Generators` interceptors—zero runtime reflection or trimming warnings.

## Project Structure

```text
01.DurableAgent.Console/
├── Program.cs                        # WJbHost pipeline & workflow orchestration
├── Contracts/
│   ├── SupportAgentContracts.cs      # Immutable records & workflow states
│   └── SupportAgentJsonContext.cs    # Compile-time JsonSerializerContext
└── Clients/
    └── SimulatedAgentClients.cs      # Deterministic offline IChatClient & classifier
```

## How to Run

The sample uses deterministic offline simulations by default, so **no API keys are required**.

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
[Step 1] Classifying ticket TCK-9001...
[Step 1] Category: BillingRefund (Refund prob: 92%)
[Step 2] Polling background model for TCK-9001 (Attempt #1)...
[Step 2] Model still working. Saved token 'bg_token_step_1' and re-enqueued.
[Step 2] Polling background model for TCK-9001 (Attempt #2)...
[Step 2] Model still working. Saved token 'bg_token_step_2' and re-enqueued.
[Step 2] Polling background model for TCK-9001 (Attempt #3)...
[Step 2] PAUSED: Tool 'RefundOrder' requires human approval (RequestId: req_refund_01).

>>> Operator action required for RefundOrder (\$149.99). Approving... <<<

[Step 3] Resuming TCK-9001 with decision Approved=True...
[Step 3] DONE: Refund approved for call 'req_refund_01'. Funds have been returned.
```

## Exploring `WJb.AI`

This prototype serves as an architectural blueprint for a dedicated **`WJb.AI`** add-on package—bringing lightweight, Native AOT durable orchestration to `Microsoft.Extensions.AI` without heavy workflow servers. Feedback and ideas are welcome in the repository discussions.
