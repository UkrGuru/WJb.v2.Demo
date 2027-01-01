using DurableAgent.Console.Contracts;
using System.Text.Json;
using Xunit;

namespace DurableAgent.Tests;

public sealed class SerializationAotTests
{
    [Fact]
    public void AgentSessionState_RoundTrip_UsesSourceGeneratedContextWithoutReflection()
    {
        // Arrange
        var state = new AgentSessionState(
            TicketId: "TCK-9001",
            OrderId: "ORD-42",
            Amount: 149.99m,
            Status: AgentWorkflowStatus.AwaitingHumanApproval,
            ContinuationToken: "tok_bg_778899",
            PollAttempt: 2,
            PendingToolCallId: "call_refund_01",
            PendingToolName: "RefundOrder",
            FinalResponse: null);

        // Act
        string json = JsonSerializer.Serialize(state, SupportAgentJsonContext.Default.AgentSessionState);
        AgentSessionState? restored = JsonSerializer.Deserialize(json, SupportAgentJsonContext.Default.AgentSessionState);

        // Assert
        Assert.NotNull(restored);
        Assert.Equal(state, restored);
        Assert.Contains("\"status\":\"AwaitingHumanApproval\"", json);
    }

    [Fact]
    public void RefundOrderArgs_Deserialization_PreservesDecimalPrecision()
    {
        // Arrange
        const string rawJson = """{"orderId":"ORD-100","amount":99.95,"reason":"Duplicate charge"}""";

        // Act
        RefundOrderArgs? args = JsonSerializer.Deserialize(rawJson, SupportAgentJsonContext.Default.RefundOrderArgs);

        // Assert
        Assert.NotNull(args);
        Assert.Equal("ORD-100", args.OrderId);
        Assert.Equal(99.95m, args.Amount);
        Assert.Equal("Duplicate charge", args.Reason);
    }
}
