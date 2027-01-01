# Building Native AOT Durable AI Agents with .NET 11 and WJb v2

Modern AI features rarely fit inside a single synchronous HTTP request. Reasoning models can take tens of seconds to respond, multi-step agents need to call external tools, and high-risk actions—like issuing a customer refund—require human approval before execution.

If you run these loops inside standard `Task.Delay` blocks in memory, a single deployment, container restart, or transient network blip wipes out your agent's progress. On the other hand, adopting heavy distributed workflow engines often brings massive runtime overhead, reflection dependencies, and slow cold starts.

By combining **Microsoft.Extensions.AI** (`.NET 10` / `.NET 11`) with **WJb v2**, you can build **durable, resumable AI agents** that compile to **Native AOT** with zero reflection.

---

## The Architecture: Agents as Atomic Continuations

Instead of keeping an active thread alive for the entire lifespan of an AI conversation, we decompose the agent into three independent, state-persisted background jobs:

1. **Classify & Route (`SupportTicketPayload`):** Evaluates the incoming request and decides whether to enter the refund pipeline.
2. **Background Model Polling (`PollTicketSessionJob`):** Sends a request with `AllowBackgroundResponses = true`, stores the `ResponseContinuationToken`, and reschedules itself via `EnqueueAsync` until the model finishes reasoning.
3. **Human-in-the-Loop Resumption (`ToolApprovalSignal`):** Pauses the workflow when `ToolApprovalRequestContent` is emitted and resumes only when an operator approves or rejects the action.

```text
[Incoming Ticket]
       │
       ▼
  (Step 1: Classify) ──► Low Probability ──► [Standard Reply]
       │
       ▼ High Refund Probability
  (Step 2: Poll Model) ◄───┐
       │                   │ ContinuationToken (Non-blocking re-enqueue)
       ├── Still Working ──┘
       │
       ▼ ToolApprovalRequestContent
  [PAUSED: Awaiting Human Approval]
       │
       ▼ External Signal (ToolApprovalSignal)
  (Step 3: Resume & Execute) ──► [Completed / Rejected]
```

---

## 1. Non-Blocking Background Responses (`ContinuationToken`)

In `.NET 11`, `ChatOptions.AllowBackgroundResponses` lets providers execute long-running reasoning tasks asynchronously. Rather than blocking a worker thread in a `while` loop, a WJb job checks the status once, persists the token, and exits:

```csharp
wjb.Map<PollTicketSessionJob>(async (
    PollTicketSessionJob job,
    IChatClient chatClient,
    AgentSessionStore store,
    IWJbClient client,
    CancellationToken ct) =>
{
    AgentSessionState session = store.GetRequired(job.TicketId);

    var options = new ChatOptions
    {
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
            PollAttempt = session.PollAttempt + 1
        });

        // Free the worker immediately and schedule the next check
        await client.EnqueueAsync(new PollTicketSessionJob(job.TicketId), ct);
        return;
    }

    // Handle tool approval request...
}, JobDeliveryMode.InMemory);
```

When backed by persistent storage (`WJb.SqlServer`), every polling step is crash-safe. If the worker process restarts between attempt #1 and attempt #2, the next available node picks up `PollTicketSessionJob` with the exact `ContinuationToken` intact.

---

## 2. Human-in-the-Loop (HITL) with `ToolApprovalRequestContent`

Autonomous agents should not execute financial mutations unchecked. When the model attempts to invoke `RefundOrder`, `Microsoft.Extensions.AI` surfaces a `ToolApprovalRequestContent` instead of running the function immediately.

The WJb handler transitions the session to `AwaitingHumanApproval` and simply returns—consuming **zero CPU and zero memory** while waiting hours or days for a human decision:

```csharp
ToolApprovalRequestContent? approvalReq = response.Messages
    .SelectMany(m => m.Contents)
    .OfType<ToolApprovalRequestContent>()
    .FirstOrDefault();

if (approvalReq is not null)
{
    store.Save(session with
    {
        Status = AgentWorkflowStatus.AwaitingHumanApproval,
        ContinuationToken = null,
        PendingToolCallId = approvalReq.RequestId,
        PendingToolName = approvalReq.ToolCall is FunctionCallContent fn ? fn.Name : approvalReq.ToolCall.CallId
    });
}
```

Once an operator approves the request via an API endpoint or dashboard UI, enqueuing a `ToolApprovalSignal` feeds `ToolApprovalResponseContent` back into the `IChatClient` to complete the workflow:

```csharp
wjb.Map<ToolApprovalSignal>(async (
    ToolApprovalSignal signal,
    IChatClient chatClient,
    AgentSessionStore store,
    CancellationToken ct) =>
{
    AgentSessionState session = store.GetRequired(signal.TicketId);

    var toolCall = new FunctionCallContent(signal.ToolCallId, session.PendingToolName ?? "RefundOrder");
    var approvalReply = new ToolApprovalResponseContent(signal.ToolCallId, signal.IsApproved, toolCall);

    ChatResponse finalResponse = await chatClient.GetResponseAsync(
        [new ChatMessage(ChatRole.User, [approvalReply])],
        cancellationToken: ct);

    store.Save(session with
    {
        Status = signal.IsApproved ? AgentWorkflowStatus.Completed : AgentWorkflowStatus.Rejected,
        PendingToolCallId = null,
        FinalResponse = finalResponse.Text
    });
}, JobDeliveryMode.InMemory);
```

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
- Out-of-the-box persistence for `ChatMessage` histories and `ToolApprovalRequestContent` pauses in `WJb.SqlServer`
- AOT-safe `AIFunction` parameter binding helpers

Check out the full source code in [`src/AI/01.DurableAgent.Console`](./) and share what patterns you need most for production AI agents in .NET!
