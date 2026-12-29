using BlazorDashboard;
using BlazorDashboard.Components;
using WJb;
using WJb.UI;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var tracker = new JobTracker();
builder.Services.AddSingleton(tracker);

builder.Services.AddWJb(wjb =>
{
    // Step 1: Import Customers -> declaratively returns ReportInput
    wjb.Map<ImportCustomersInput>(async (ImportCustomersInput input, CancellationToken ct) =>
    {
        for (var i = 0; i <= 100; i += 25)
        {
            ct.ThrowIfCancellationRequested();
            if (input.SimulateFailure && i == 50)
            {
                tracker.MarkFailed(input.CorrelationId, $"CRM timeout while importing from {input.Source}");
                throw new InvalidOperationException($"CRM timeout while importing from {input.Source}");
            }

            tracker.UpdateProgress(input.CorrelationId, i, $"Importing customers {i}%");
            await Task.Delay(350, ct);
        }

        var reportRunId = tracker.TrackStarted("generate-report");
        return new ReportInput(ImportedCustomers: 1250, CorrelationId: reportRunId);
    });

    // Step 2: Generate Report -> declaratively returns EmailInput
    wjb.Map<ReportInput>(async (ReportInput input, CancellationToken ct) =>
    {
        tracker.UpdateProgress(input.CorrelationId, 25, "Preparing report");
        await Task.Delay(400, ct);

        tracker.UpdateProgress(input.CorrelationId, 75, "Finalizing report");
        await Task.Delay(400, ct);

        tracker.UpdateProgress(input.CorrelationId, 100, "Report generated");

        var emailRunId = tracker.TrackStarted("send-email");
        return new EmailInput("admin@demo.local", $"Imported {input.ImportedCustomers} customers", emailRunId);
    });

    // Step 3: Send Email (Final step)
    wjb.Map<EmailInput>(async (EmailInput input, CancellationToken ct) =>
    {
        tracker.UpdateProgress(input.CorrelationId, 50, $"Sending to {input.To}...");
        await Task.Delay(300, ct);
        tracker.UpdateProgress(input.CorrelationId, 100, "Email sent");
    });

    wjb.Schedule(() => Console.WriteLine("[Heartbeat] Blazor worker alive"))
       .EverySeconds(15);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAntiforgery();

app.MapWJbDashboard("/wjb");

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
