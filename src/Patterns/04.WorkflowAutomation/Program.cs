using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var inventorySdk = new InventorySdk();
var paymentSdk = new PaymentGatewaySdk();
var warehouseSdk = new WarehouseSdk();

await using var app = WJbApp.Create();

// Step 1: Reserve inventory -> chain payment step
app.Map<ValidateOrderStep>(async (ValidateOrderStep step, CancellationToken ct) =>
{
    Console.WriteLine($"[Order #{step.OrderId}] Step 1: Reserving inventory...");
    var reserved = await inventorySdk.ReserveAsync(step.OrderId, ct);

    if (!reserved)
    {
        Console.WriteLine($"[Order #{step.OrderId}] Out of stock. Workflow stopped.");
        return;
    }

    await app.EnqueueAsync(new ChargePaymentStep(step.OrderId, step.Amount), ct);
});

// Step 2: Capture payment -> chain fulfillment OR compensating inventory release
app.Map<ChargePaymentStep>(async (ChargePaymentStep step, CancellationToken ct) =>
{
    Console.WriteLine($"[Order #{step.OrderId}] Step 2: Charging ${step.Amount:F2}...");
    var paid = await paymentSdk.CaptureAsync(step.OrderId, step.Amount, ct);

    if (!paid)
    {
        Console.WriteLine($"[Order #{step.OrderId}] Payment declined! Triggering compensation...");
        await app.EnqueueAsync(new ReleaseInventoryStep(step.OrderId), ct);
        return;
    }

    await app.EnqueueAsync(new FulfillShipmentStep(step.OrderId), ct);
});

// Step 3a: Dispatch shipment on success
app.Map<FulfillShipmentStep>(async (FulfillShipmentStep step, CancellationToken ct) =>
{
    var trackingCode = await warehouseSdk.DispatchAsync(step.OrderId, ct);
    Console.WriteLine($"[Order #{step.OrderId}] Step 3: Shipped! Tracking: {trackingCode}\n");
});

// Step 3b: Compensating step if payment failed
app.Map<ReleaseInventoryStep>(async (ReleaseInventoryStep step, CancellationToken ct) =>
{
    await inventorySdk.ReleaseAsync(step.OrderId, ct);
    Console.WriteLine($"[Order #{step.OrderId}] Compensation complete: inventory released.\n");
});

Console.WriteLine("=== Pattern 04: Workflow Automation ===\n");

// Order #701 succeeds all 3 steps; Order #702 declines payment and runs compensation
await app.EnqueueAsync(new ValidateOrderStep(OrderId: 701, Amount: 129.00m));
await app.EnqueueAsync(new ValidateOrderStep(OrderId: 702, Amount: 9999.00m));

await app.RunAsync();

Console.WriteLine("=== All workflows completed ===");

// ============================================================================
// Workflow Step Payloads
// ============================================================================
public readonly record struct ValidateOrderStep(int OrderId, decimal Amount);
public readonly record struct ChargePaymentStep(int OrderId, decimal Amount);
public readonly record struct FulfillShipmentStep(int OrderId);
public readonly record struct ReleaseInventoryStep(int OrderId);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class InventorySdk
{
    public async Task<bool> ReserveAsync(int orderId, CancellationToken ct)
    {
        // TODO: Call your Inventory / ERP SDK here
        await Task.Delay(1, ct);
        return true;
    }

    public async Task ReleaseAsync(int orderId, CancellationToken ct)
    {
        // TODO: Release reserved stock in your Inventory / ERP SDK
        await Task.Delay(1, ct);
    }
}

public sealed class PaymentGatewaySdk
{
    public async Task<bool> CaptureAsync(int orderId, decimal amount, CancellationToken ct)
    {
        // TODO: Call your Payment SDK here (e.g., Stripe, Adyen, Braintree)
        await Task.Delay(1, ct);
        return amount < 5000m;
    }
}

public sealed class WarehouseSdk
{
    public async Task<string> DispatchAsync(int orderId, CancellationToken ct)
    {
        // TODO: Call your Shipping / WMS SDK here (e.g., Shippo, EasyPost, DHL)
        await Task.Delay(1, ct);
        return $"TRK-{orderId}-OK";
    }
}
