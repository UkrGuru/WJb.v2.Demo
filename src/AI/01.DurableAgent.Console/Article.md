# Building Native AOT Durable AI Agents with .NET 11 and WJb v2

Modern AI features rarely fit inside a single synchronous HTTP request. Reasoning models can take tens of seconds to respond, multi-step agents need to call external tools, and high-risk actions—like issuing a customer refund—require human approval before execution.

If you run these loops inside standard `Task.Delay` blocks in memory, a single deployment, container restart, or transient network blip wipes out your agent's progress. On the other hand, adopting heavy distributed workflow engines often brings massive runtime overhead, reflection dependencies, and slow cold starts.

By combining **Microsoft.Extensions.AI** (`.NET 10` / `.NET 11`) with **WJb v2**, you can build **resumable, crash-recoverable AI agents** that compile to **Native AOT** with zero reflection.

---

## The Architecture: Agents as State-Persisted Continuations

Instead of keeping an active thread alive for the entire lifespan of an AI conversation, we decompose the agent into three independent, state-persisted background jobs chained via **WJb return-value continuations**:

1. **Classify & Route (`SupportTicketPayload`):** Evaluates the incoming request. Low-probability tickets complete immediately; high-probability refund tickets return a `PollTicketSessionJob` to dispatch the next step.
2. **Background Model Polling (`PollTicketSessionJob`):** Sends a request with `AllowBackgroundResponses = true`, persists the `ResponseContinuationToken` to disk, and returns the next `PollTicketSessionJob?` until the model finishes reasoning—never blocking a worker thread with `Task.Delay`.
3. **Human-in-the-Loop Resumption (`ToolApprovalSignal`):** Pauses the workflow when `ToolApprovalRequestContent` is emitted and resumes idempotently via an atomic compare-and-swap transition with an expiring lease (`AwaitingHumanApproval` → `ProcessingApproval` → `Completed`/`Rejected`).

```text
[Incoming Ticket]
       │
       ▼
  (Step 1: Classify) ──► Low Probability (< 75%) ──► [Completed: Standard Queue]
       │
       ▼ High Refund Probability (>= 75%)
  (Step 2: Poll Model) ◄───┐
       │                   │ Return PollTicketSessionJob (Continuation)
       ├── Still Working ──┘
       │
       ▼ ToolApprovalRequestContent
  [PAUSED: AwaitingHumanApproval (Persisted to Disk)]
       │
       ▼ Host Shutdown & Restart -> External Signal (ToolApprovalSignal)
  [CAS Claim: ProcessingApproval + Lease] ──► (Step 3: Execute) ──► [Completed / Rejected]
```

---

## 1. Non-Blocking Background Responses (`ContinuationToken`)

In `.NET 11`, `ChatOptions.AllowBackgroundResponses` lets providers execute long-running reasoning tasks asynchronously. Rather than holding a worker thread inside a `while` loop, a WJb handler checks the status once, persists the token via `FileAgentSessionStore`, and returns the next `PollTicketSessionJob?` payload:

```csharp
wjb.Map<PollTicketSessionJob>(async (
    PollTicketSessionJob job,
    IChatClient chatClient,
    FileAgentSessionStore store,
    CancellationToken ct) =>
{
    AgentSessionState session = store.GetRequired(job.TicketId);
    if (session.Status != AgentWorkflowStatus.PollingBackgroundModel)
    {
        return null;
    }

    int attempt = session.PollAttempt + 1;
    var options = new ChatOptions
    {
        ConversationId = session.TicketId,
        AllowBackgroundResponses = true,
        ContinuationToken = session.ContinuationToken is not null
            ? ResponseContinuationToken.FromBytes(Encoding.UTF8.GetBytes(session.ContinuationToken))
            : null
    };

    ChatResponse response = await chatClient.GetResponseAsync(
        [new ChatMessage(ChatRole.User, \$"Process refund for order {session.OrderId}")],
        options,
        ct);

    if (response.ContinuationToken is { } nextToken)
    {
        store.Save(session with
        {
            ContinuationToken = Encoding.UTF8.GetString(nextToken.ToBytes().Span),
            PollAttempt = attempt
        });

        // Returning the next payload dispatches a continuation without blocking the worker
        return new PollTicketSessionJob(job.TicketId);
    }

    // Handle ToolApprovalRequestContent and return null to pause the chain...
    return null;
});
```

### Crash Recovery: Single-Node Disk vs. Multi-Node `WJb.SqlServer`

Out of the box, this sample requires zero external infrastructure by pairing `wjb.UseFileStateStorage(...)` with `FileAgentSessionStore` (which writes source-generated JSON snapshots via unique temporary files and `File.Move(..., overwrite: true)`). In `Program.cs` and `DurableAgentWorkflowTests`, we verify full host lifecycle recovery: **Host #1** runs until `AwaitingHumanApproval` and is completely stopped and disposed, after which a brand new **Host #2** boots, recovers the paused session from disk, and completes the workflow.

Note the architectural boundary: on local disk, `store.Save()` and WJb's queue acknowledgment are separate filesystem writes. For **multi-node production deployments** requiring strict **transactional outbox guarantees** (committing queue acknowledgments, continuation payloads, and agent session state in a single atomic database transaction), pair **`WJb.SqlServer`** (`wjb.UseSqlServer(connectionString)`) with a SQL Server session store sharing the same database.

---

## 2. Concurrency-Safe Human-in-the-Loop (HITL) & Expiring Approval Leases

Autonomous agents should not execute financial mutations unchecked. When the model attempts to invoke `RefundOrder`, `Microsoft.Extensions.AI` surfaces a `ToolApprovalRequestContent` instead of running the function immediately.

To prevent race conditions when duplicate webhooks or concurrent approval signals arrive simultaneously, `FileAgentSessionStore` performs an atomic **Compare-and-Swap (CAS)** transition (`AwaitingHumanApproval` → `ProcessingApproval`) protected by an expiring lease (`ApprovalLeaseExpiresAtUtc`):

```csharp
wjb.Map<ToolApprovalSignal>(async (
    ToolApprovalSignal signal,
    IChatClient chatClient,
    FileAgentSessionStore store,
    CancellationToken ct) =>
{
    if (!store.TryTransitionToProcessingApproval(signal.TicketId, signal.ToolCallId, out AgentSessionState? session))
    {
        // Strictly one concurrent caller wins while the lease is active; duplicates exit safely
        return;
    }

    var toolCall = new FunctionCallContent(signal.ToolCallId, session.PendingToolName ?? "RefundOrder");
    var approvalReply = new ToolApprovalResponseContent(signal.ToolCallId, signal.IsApproved, toolCall);

    ChatResponse finalResponse = await chatClient.GetResponseAsync(
        [new ChatMessage(ChatRole.User, [approvalReply])],
        new ChatOptions { ConversationId = session.TicketId },
        ct);

    store.Save(session with
    {
        Status = signal.IsApproved ? AgentWorkflowStatus.Completed : AgentWorkflowStatus.Rejected,
        PendingToolCallId = null,
        ApprovalLeaseExpiresAtUtc = null,
        FinalResponse = finalResponse.Text
    });
});
```

If a worker crashes mid-execution while holding `ProcessingApproval`, the session will not remain stuck forever: once `ApprovalLeaseExpiresAtUtc` passes, a restarted worker or retried signal safely reclaims the expired lease and completes the workflow.

---

## 3. Zero-Reflection Native AOT Compatibility

Traditional background job libraries rely heavily on runtime reflection (`Type.GetType`, dynamic expression compilation, and reflection-based JSON serializers), which breaks under `PublishAot=true` or requires fragile `rd.xml` roots.

This architecture eliminates runtime reflection across the entire stack:

- **Compile-Time Job Dispatch:** `WJb.Generators` uses C# interceptors to bind `wjb.Map<T>()` directly to strongly typed handlers at compile time.
- **Source-Generated Serialization:** Every workflow payload and session snapshot is registered in a `JsonSerializerContext`:

```csharp
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(SupportTicketPayload))]
[JsonSerializable(typeof(PollTicketSessionJob))]
[JsonSerializable(typeof(TicketDecisionResult))]
[JsonSerializable(typeof(AgentSessionState))]
[JsonSerializable(typeof(RefundOrderArgs))]
[JsonSerializable(typeof(ToolApprovalSignal))]
public partial class SupportAgentJsonContext : JsonSerializerContext;
```

The result is a single self-contained native executable with sub-millisecond cold start and predictable memory usage—ideal for serverless containers and edge workers.

---

## What's Next: Exploring `WJb.AI`

This sample is a working prototype exploring what a dedicated **`WJb.AI`** package could offer on top of `WJb` and `Microsoft.Extensions.AI`:

- Built-in durable polling middleware for `AllowBackgroundResponses`
- Transactional persistence for `ChatMessage` histories and `ToolApprovalRequestContent` pauses in `WJb.SqlServer`
- AOT-safe `AIFunction` parameter binding helpers

Check out the full source code in [`src/AI/01.DurableAgent.Console`](./) and share what patterns you need most for production AI agents in .NET!
