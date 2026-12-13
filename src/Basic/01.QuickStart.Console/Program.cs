using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var smtp = new SmtpSettings { Host = "smtp.local" };
await using var app = WJbApp.Create();

app.Map<EmailPayload>(async (EmailPayload email, CancellationToken ct) =>
{
    Console.WriteLine($"[Action] SendEmail -> {email.To} via {smtp.Host}");
    await app.EnqueueAsync(new LogPayload($"Email sent to {email.To}"), ct);
});

app.Map<LogPayload>((LogPayload log) =>
{
    Console.WriteLine($"[Action] Log -> {log.Message}");
});

Console.WriteLine("=== WJb v2 Quick Start ===\n");

await app.EnqueueAsync(new EmailPayload("user@test.com"));
await app.RunAsync();

Console.WriteLine("\n=== Completed ===");

public sealed record EmailPayload(string To);
public sealed record LogPayload(string Message);
public sealed class SmtpSettings { public string Host { get; init; } = string.Empty; }
