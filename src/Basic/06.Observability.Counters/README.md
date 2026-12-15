# 06. Observability & Opt-In Progress Reporting

Demonstrates **WJb v2** built-in `System.Diagnostics.Metrics` (`Meter: "WJb"`) and compile-time intercepted `Map<TPayload, TProgress>` with zero overhead when progress is omitted.

![WJb v2 Observability & Progress Demo](../../../assets/06-observability-counters.png)

## Run the Demo

1. Start the application (works in both JIT and Native AOT):
   ```bash
   dotnet run -c Release
   ```

2. Copy the printed `dotnet-counters` command and run it in a second terminal during the 5-second startup window:
   ```bash
   dotnet-counters monitor -p <PID> --counters WJb
   ```

## Sample `dotnet-counters` Output

```text
Press p to pause, r to resume, q to quit.
    Status: Running

[WJb]
    wjb.jobs.active ({job})                            0
    wjb.jobs.completed ({job})                     1,501
    wjb.jobs.duration (ms)
        Percentile=50                                  5.42
        Percentile=95                                  6.18
        Percentile=99                                 12.04
    wjb.jobs.enqueued ({job})                      1,501
    wjb.jobs.failed ({job})                            0
```

## Sample Console Output

![WJb v2 Observability & Progress Demo](../../../assets/basic-06-01.jpg)
