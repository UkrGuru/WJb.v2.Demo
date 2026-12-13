using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var emailSdk = new EmailGatewaySdk();
var smsSdk = new SmsGatewaySdk();

await using var app = WJbApp.Create();

// Step 1: Domain event initiates the notification chain
app.Map<UserRegisteredEvent>(async (UserRegisteredEvent evt, CancellationToken ct) =>
{
    Console.WriteLine($"[Event] UserRegistered -> {evt.UserName} ({evt.Email}, {evt.Phone})");

    await app.EnqueueAsync(new SendWelcomeEmailJob(evt.Email, evt.UserName, evt.Phone, Attempt: 1), ct);
});

// Step 2: Send Welcome Email (with transient failure retry) -> chain SMS delivery
app.Map<SendWelcomeEmailJob>(async (SendWelcomeEmailJob job, CancellationToken ct) =>
{
    var delivered = await emailSdk.TrySendWelcomeAsync(job.Email, job.UserName, job.Attempt, ct);

    if (!delivered)
    {
        Console.WriteLine($"[Email] Attempt #{job.Attempt} failed (SMTP gateway timeout). Re-queuing retry...");

        if (job.Attempt < 3)
        {
            await app.EnqueueAsync(job with { Attempt = job.Attempt + 1 }, ct);
        }

        return;
    }

    Console.WriteLine($"[Email] Delivered welcome email to {job.Email} on attempt #{job.Attempt}");

    // Chain next notification step: SMS
    await app.EnqueueAsync(new SendWelcomeSmsJob(job.UserName, job.Phone), ct);
});

// Step 3: Send Welcome SMS -> complete pipeline
app.Map<SendWelcomeSmsJob>(async (SendWelcomeSmsJob job, CancellationToken ct) =>
{
    await smsSdk.SendSmsAsync(job.Phone, $"Welcome aboard, {job.UserName}!", ct);
    Console.WriteLine($"[SMS] Delivered welcome SMS to {job.Phone}");
});

Console.WriteLine("=== Pattern 03: Notifications & Retries ===\n");

await app.EnqueueAsync(new UserRegisteredEvent("Alex", "alex@example.com", "+1-555-0199"));

// RunAsync waits for all chained jobs and retries before exiting
await app.RunAsync();

Console.WriteLine("\n=== Notification pipeline completed ===");

// ============================================================================
// Notification Payloads
// ============================================================================
public readonly record struct UserRegisteredEvent(string UserName, string Email, string Phone);
public readonly record struct SendWelcomeEmailJob(string Email, string UserName, string Phone, int Attempt);
public readonly record struct SendWelcomeSmsJob(string UserName, string Phone);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class EmailGatewaySdk
{
    public async Task<bool> TrySendWelcomeAsync(string email, string userName, int attempt, CancellationToken ct)
    {
        // TODO: Call your Email SDK here (e.g., SendGrid, Postmark, Amazon SES)
        await Task.Delay(1, ct);

        // Simulate a transient SMTP timeout on the first attempt
        return attempt > 1;
    }
}

public sealed class SmsGatewaySdk
{
    public async Task SendSmsAsync(string phone, string text, CancellationToken ct)
    {
        // TODO: Call your SMS SDK here (e.g., Twilio, Vonage, MessageBird)
        await Task.Delay(1, ct);
    }
}
