// CryptoProbe — high-throughput crypto market pipeline powered by WJb v2 (.NET 11 / C# 15 / Native AOT)
//
// Modes:
//   burst   — synthetic liquidation cascade: batch ingestion via EnqueueBatchAsync<Tick> (p50..p99.9 latency)
//   scanner — heavy technical analysis: multi-timeframe indicators across hundreds of pairs
//   live    — real-time Binance WebSocket stream (aggTrade) with zero-allocation ArrayPool UTF-8 JSON parsing
//
// Usage:
//   cd src\Basic\05.CryptoProbe.Aot
//   dotnet run -c Release -- --mode burst   --ticks 2000000 --burst 50000 --interval 50
//   dotnet run -c Release -- --mode scanner --symbols 500 --ticks 1000000
//   dotnet run -c Release -- --mode live    --symbols 50 --seconds 60
//
// Native AOT:
//   dotnet publish -c Release -r win-x64 -p:PublishAot=true
//   .\bin\Release\net11.0\win-x64\publish\05.CryptoProbe.Aot.exe --mode burst --ticks 2000000 --burst 50000 --interval 50

using Microsoft.Extensions.Options;
using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics;
using System.Globalization;
using System.Net.WebSockets;
using System.Runtime;
using System.Text.Json;
using WJb;

var opt = Options.Parse(args);
Console.WriteLine($"CryptoProbe (WJb v2) | mode={opt.Mode} symbols={opt.Symbols} " +
                  $"ticks={opt.Ticks:N0} burst={opt.Burst:N0} interval={opt.IntervalMs}ms " +
                  $"| .NET {Environment.Version} | cores={Environment.ProcessorCount} | ServerGC={GCSettings.IsServerGC}");

var symbols = opt.Mode == "live"
    ? Symbols.Live.Take(opt.Symbols).ToArray()
    : Enumerable.Range(0, opt.Symbols).Select(i => $"SYM{i}").ToArray();

Processor.Init(symbols, isScanner: opt.Mode == "scanner", whaleUsd: opt.WhaleUsd);

int channelCapacity = Math.Max(65_536, opt.Burst * 2);

await using var host = WJbHost.Create(b => b
    .Configure(o =>
    {
        o.DefaultDeliveryMode = JobDeliveryMode.InMemory;
        o.DefaultChannelCapacity = channelCapacity;
    })
    .Map<Tick>(static (Tick tick) => Processor.HandleTick(tick)));

using var runCts = new CancellationTokenSource();
var gcBefore = GcSnapshot.Take();
var sw = Stopwatch.StartNew();

await host.StartAsync(runCts.Token);

long produced = 0;
long maxBacklog = 0;

if (opt.Mode is "burst" or "scanner")
{
    Processor.Expected = opt.Ticks;
    var rnd = new Random(42);
    var prices = Enumerable.Range(0, symbols.Length).Select(_ => 100.0 + rnd.NextDouble() * 900).ToArray();
    var batchBuffer = new Tick[opt.Burst];
    const int chunkSize = 512;

    while (produced < opt.Ticks)
    {
        int count = (int)Math.Min(opt.Burst, opt.Ticks - produced);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long arrivalTs = Stopwatch.GetTimestamp();

        for (int i = 0; i < count; i++)
        {
            int s = rnd.Next(symbols.Length);
            prices[s] *= 1 + (rnd.NextDouble() - 0.52) * 0.002;
            double qty = rnd.NextDouble() < 0.001 ? 50 + rnd.NextDouble() * 500 : rnd.NextDouble() * 2;
            batchBuffer[i] = new Tick(s, prices[s], qty, nowMs, arrivalTs, null, 0);
        }

        for (int offset = 0; offset < count; offset += chunkSize)
        {
            int len = Math.Min(chunkSize, count - offset);
            if (len > 1)
                await host.EnqueueBatchAsync<Tick>(batchBuffer.AsMemory(offset, len), runCts.Token);
            else
                await host.EnqueueAsync(batchBuffer[offset], runCts.Token);
        }

        produced += count;
        maxBacklog = Math.Max(maxBacklog, produced - Volatile.Read(ref Processor.Completed));

        if (opt.IntervalMs > 0)
            await Task.Delay(opt.IntervalMs);
    }

    try
    {
        await Processor.AllDone.Task.WaitAsync(TimeSpan.FromMinutes(5));
    }
    catch (TimeoutException)
    {
        Console.WriteLine("WARNING: Not all jobs completed within 5 minutes.");
    }
}
else if (opt.Mode == "live")
{
    var url = opt.Url ?? "wss://data-stream.binance.vision/stream?streams=" +
              string.Join('/', symbols.Select(s => s.ToLowerInvariant() + "@aggTrade"));

    using var ws = new ClientWebSocket();
    using var liveCts = new CancellationTokenSource(TimeSpan.FromSeconds(opt.Seconds));

    Console.WriteLine($"Connecting to Binance stream ({symbols.Length} symbols)...");
    try
    {
        await ws.ConnectAsync(new Uri(url), CancellationToken.None);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Connection failed: {ex.Message}");
        return;
    }

    Console.WriteLine($"Connected. Streaming for {opt.Seconds}s...");
    const int initialBufferSize = 4096;
    byte[] rented = ArrayPool<byte>.Shared.Rent(initialBufferSize);
    int offset = 0;
    var lastPrint = Stopwatch.StartNew();

    try
    {
        while (!liveCts.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            if (offset == rented.Length)
            {
                byte[] grown = ArrayPool<byte>.Shared.Rent(rented.Length * 2);
                Buffer.BlockCopy(rented, 0, grown, 0, offset);
                ArrayPool<byte>.Shared.Return(rented);
                rented = grown;
            }

            var res = await ws.ReceiveAsync(rented.AsMemory(offset), liveCts.Token);
            if (res.MessageType == WebSocketMessageType.Close)
                break;

            offset += res.Count;
            if (!res.EndOfMessage)
                continue;

            long arrivalTs = Stopwatch.GetTimestamp();
            byte[] payloadBuffer = rented;
            int payloadLength = offset;

            // Rent a fresh buffer for the next WebSocket frame; worker returns payloadBuffer to pool
            rented = ArrayPool<byte>.Shared.Rent(initialBufferSize);
            offset = 0;

            await host.EnqueueAsync(new Tick(-1, 0, 0, 0, arrivalTs, payloadBuffer, payloadLength), runCts.Token);
            produced++;
            maxBacklog = Math.Max(maxBacklog, produced - Volatile.Read(ref Processor.Completed));

            if (lastPrint.Elapsed.TotalSeconds >= 10)
            {
                Console.WriteLine($"  {sw.Elapsed:mm\\:ss} | received={produced:N0} | processed={Volatile.Read(ref Processor.Completed):N0} | whale_alerts={Volatile.Read(ref Processor.Alerts)}");
                lastPrint.Restart();
            }
        }
    }
    catch (OperationCanceledException) { }
    finally
    {
        ArrayPool<byte>.Shared.Return(rented);
    }

    var drain = Stopwatch.StartNew();
    while (Volatile.Read(ref Processor.Completed) < produced && drain.Elapsed.TotalSeconds < 10)
        await Task.Delay(10);
}

sw.Stop();
runCts.Cancel();
try { await host.StopAsync(); } catch (OperationCanceledException) { }

var gcAfter = GcSnapshot.Take();
Report.Print(opt, produced, sw.Elapsed, maxBacklog, gcBefore, gcAfter);

// --- Domain & Processing ---

public readonly record struct Tick(
    int SymbolIndex,
    double Price,
    double Quantity,
    long ExchangeTsMs,
    long ArrivalTimestamp,
    byte[]? PooledBuffer,
    int PayloadLength);

internal static class Processor
{
    private static string[] _symbols = [];
    private static double[] _emaFast = [];
    private static double[] _emaSlow = [];
    private static double[] _rsiAvgGain = [];
    private static double[] _rsiAvgLoss = [];
    private static double[] _lastPrice = [];
    private static bool _isScanner;
    private static double _whaleUsd;

    private static long[] _latenciesTicks = [];
    private static int _latencyIdx = -1;

    public static long Expected;
    public static long Completed;
    public static long Alerts;
    public static readonly TaskCompletionSource AllDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static void Init(string[] symbols, bool isScanner, double whaleUsd)
    {
        _symbols = symbols;
        _isScanner = isScanner;
        _whaleUsd = whaleUsd;
        int n = symbols.Length;
        _emaFast = new double[n];
        _emaSlow = new double[n];
        _rsiAvgGain = new double[n];
        _rsiAvgLoss = new double[n];
        _lastPrice = new double[n];
        _latenciesTicks = new long[1_048_576];
    }

    // Synchronous void signature eliminates ValueTask state-machine overhead on the hot path
    public static void HandleTick(Tick tick)
    {
        int symIdx = tick.SymbolIndex;
        double price = tick.Price;
        double qty = tick.Quantity;

        if (tick.PooledBuffer is { } buffer)
        {
            try
            {
                if (tick.PayloadLength > 0)
                    ParseBinanceAggTrade(buffer.AsSpan(0, tick.PayloadLength), out symIdx, out price, out qty);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        if ((uint)symIdx < (uint)_symbols.Length)
        {
            if (price * qty >= _whaleUsd)
                Interlocked.Increment(ref Alerts);

            if (_isScanner)
                ComputeMultiTimeframeIndicators(symIdx, price);
        }

        long elapsed = Stopwatch.GetTimestamp() - tick.ArrivalTimestamp;
        int slot = Interlocked.Increment(ref _latencyIdx);
        _latenciesTicks[slot & (_latenciesTicks.Length - 1)] = elapsed;

        long done = Interlocked.Increment(ref Completed);
        if (Expected > 0 && done >= Expected)
            AllDone.TrySetResult();
    }

    private static void ComputeMultiTimeframeIndicators(int idx, double price)
    {
        double prev = _lastPrice[idx];
        _lastPrice[idx] = price;
        if (prev <= 0)
        {
            _emaFast[idx] = price;
            _emaSlow[idx] = price;
            return;
        }

        double diff = price - prev;
        double gain = diff > 0 ? diff : 0;
        double loss = diff < 0 ? -diff : 0;

        // Simulate 5 timeframes (1m, 5m, 15m, 1h, 4h)
        for (int tf = 1; tf <= 5; tf++)
        {
            double alphaFast = 2.0 / (12 * tf + 1);
            double alphaSlow = 2.0 / (26 * tf + 1);
            _emaFast[idx] += alphaFast * (price - _emaFast[idx]);
            _emaSlow[idx] += alphaSlow * (price - _emaSlow[idx]);
            _rsiAvgGain[idx] = (_rsiAvgGain[idx] * 13 + gain) / 14.0;
            _rsiAvgLoss[idx] = (_rsiAvgLoss[idx] * 13 + loss) / 14.0;
        }
    }

    private static void ParseBinanceAggTrade(ReadOnlySpan<byte> raw, out int symIdx, out double price, out double qty)
    {
        symIdx = 0;
        price = 0;
        qty = 0;

        var reader = new Utf8JsonReader(raw);
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;

            if (reader.ValueTextEquals("p"u8) && reader.Read())
            {
                if (reader.TokenType == JsonTokenType.String)
                    _ = Utf8Parser.TryParse(reader.ValueSpan, out price, out _);
            }
            else if (reader.ValueTextEquals("q"u8) && reader.Read())
            {
                if (reader.TokenType == JsonTokenType.String)
                    _ = Utf8Parser.TryParse(reader.ValueSpan, out qty, out _);
            }
        }
    }

    public static double[] GetLatencyPercentilesMs()
    {
        int count = Math.Min(_latencyIdx + 1, _latenciesTicks.Length);
        if (count <= 0) return new double[4];

        var copy = new long[count];
        Array.Copy(_latenciesTicks, copy, count);
        Array.Sort(copy);

        double toMs = 1000.0 / Stopwatch.Frequency;
        return new double[]
        {
            copy[(int)(count * 0.50)] * toMs,
            copy[(int)(count * 0.95)] * toMs,
            copy[(int)(count * 0.99)] * toMs,
            copy[Math.Min(count - 1, (int)(count * 0.999))] * toMs
        };
    }
}

internal readonly record struct Options(
    string Mode,
    int Symbols,
    long Ticks,
    int Burst,
    int IntervalMs,
    int Seconds,
    double WhaleUsd,
    string? Url)
{
    public static Options Parse(string[] args)
    {
        string mode = "burst";
        int symbols = 100;
        long ticks = 2_000_000;
        int burst = 50_000;
        int interval = 50;
        int seconds = 30;
        double whaleUsd = 50_000;
        string? url = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--mode" when i + 1 < args.Length: mode = args[++i]; break;
                case "--symbols" when i + 1 < args.Length: symbols = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--ticks" when i + 1 < args.Length: ticks = long.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--burst" when i + 1 < args.Length: burst = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--interval" when i + 1 < args.Length: interval = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--seconds" when i + 1 < args.Length: seconds = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--whale" when i + 1 < args.Length: whaleUsd = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--url" when i + 1 < args.Length: url = args[++i]; break;
            }
        }

        return new Options(mode, symbols, ticks, burst, interval, seconds, whaleUsd, url);
    }
}

internal readonly record struct GcSnapshot(int Gen0, int Gen1, int Gen2, long AllocatedBytes)
{
    public static GcSnapshot Take() => new(
        GC.CollectionCount(0),
        GC.CollectionCount(1),
        GC.CollectionCount(2),
        GC.GetTotalAllocatedBytes(precise: false));
}

internal static class Report
{
    public static void Print(Options opt, long produced, TimeSpan elapsed, long maxBacklog, GcSnapshot gc0, GcSnapshot gc1)
    {
        long completed = Volatile.Read(ref Processor.Completed);
        double throughput = completed / Math.Max(0.001, elapsed.TotalSeconds);
        var p = Processor.GetLatencyPercentilesMs();
        double allocMb = (gc1.AllocatedBytes - gc0.AllocatedBytes) / (1024.0 * 1024.0);

        Console.WriteLine();
        Console.WriteLine("=== WJb v2 CryptoProbe Summary ===");
        Console.WriteLine($"  Mode:         {opt.Mode}");
        Console.WriteLine($"  Processed:    {completed:N0} / {produced:N0} ticks");
        Console.WriteLine($"  Elapsed:      {elapsed.TotalSeconds:F2} s");
        Console.WriteLine($"  Throughput:   {throughput:N0} ticks/sec");
        Console.WriteLine($"  Latency:      p50={p[0]:F3}ms | p95={p[1]:F3}ms | p99={p[2]:F3}ms | p99.9={p[3]:F3}ms");
        Console.WriteLine($"  Max Backlog:  {maxBacklog:N0}");
        Console.WriteLine($"  Whale Alerts: {Volatile.Read(ref Processor.Alerts):N0}");
        Console.WriteLine($"  GC / Alloc:   Gen0={gc1.Gen0 - gc0.Gen0}, Gen1={gc1.Gen1 - gc0.Gen1}, Gen2={gc1.Gen2 - gc0.Gen2} | {allocMb:F2} MB");
    }
}

internal static class Symbols
{
    public static readonly string[] Live =
    [
        "BTCUSDT", "ETHUSDT", "SOLUSDT", "BNBUSDT", "XRPUSDT",
        "DOGEUSDT", "ADAUSDT", "AVAXUSDT", "TRXUSDT", "LINKUSDT",
        "DOTUSDT", "MATICUSDT", "TONUSDT", "SHIBUSDT", "LTCUSDT",
        "BCHUSDT", "NEARUSDT", "UNIUSDT", "APTUSDT", "ICPUSDT",
        "ETCUSDT", "FILUSDT", "ATOMUSDT", "XLMUSDT", "INJUSDT",
        "OPUSDT", "ARBUSDT", "SUIUSDT", "TIAUSDT", "SEIUSDT",
        "RENDERUSDT", "FETUSDT", "PEPEUSDT", "WIFUSDT", "BONKUSDT",
        "AAVEUSDT", "MKRUSDT", "GRTUSDT", "ALGOUSDT", "FTMUSDT",
        "THETAUSDT", "RUNEUSDT", "LDOUSDT", "EGLDUSDT", "SANDUSDT",
        "MANAUSDT", "AXSUSDT", "SNXUSDT", "CRVUSDT", "COMPUSDT"
    ];
}
