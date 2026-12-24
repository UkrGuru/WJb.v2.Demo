# High-Throughput Crypto Market Pipeline in .NET 11 Native AOT (`05.CryptoProbe.Aot`)

Real-time market data ingestion, multi-timeframe technical indicator calculation, and live Binance WebSocket streaming built on **WJb v2**, **.NET 11 (C# 15)**, and **Native AOT**.

Traditional background job engines rely on runtime reflection, heap-allocated job wrappers, and heavy serialization pipelines that stall under bursty market loads. **CryptoProbe** demonstrates how **WJb v2** processes **2,000,000 market ticks** in batches, computes **5-timeframe EMA/RSI indicators** across **500 trading pairs**, and parses live **Binance `@aggTrade` WebSocket** frames with **zero GC collections** (`Gen0=0, Gen1=0, Gen2=0`).

---

## Architecture & Zero-Allocation Design

CryptoProbe eliminates runtime overhead across every stage of the pipeline:

1. **Synchronous Compile-Time Fast Path (`Action<Tick>`):**
   * `.Map<Tick>(static (Tick tick) => Processor.HandleTick(tick))` is intercepted at compile time by `WJb.Generators` (C# 15 Interceptors) with a synchronous `void` signature—bypassing `ValueTask` state-machine checks on the 2,000,000-tick hot path.
2. **Pre-Sized Lock-Free Channels & Batch Ingestion:**
   * `DefaultChannelCapacity` is sized dynamically (`Math.Max(65_536, opt.Burst * 2)`) and fed via `EnqueueBatchAsync<Tick>` in 512-tick chunks to prevent producer backpressure spikes.
3. **Zero-Allocation `ArrayPool<byte>` WebSocket Streaming:**
   * In `live` mode, raw WebSocket frames are read directly into pooled buffers (`ArrayPool<byte>.Shared.Rent`), parsed in-place via `Utf8JsonReader` + `Utf8Parser` (`"p"u8`, `"q"u8`), and returned to the pool immediately upon completion.

---

## Key Code Highlights (`Program.cs`)

### 1. Host Setup & Synchronous Interceptor Wiring

    int channelCapacity = Math.Max(65_536, opt.Burst * 2);

    await using var host = WJbHost.Create(b => b
        .Configure(o =>
        {
            o.DefaultDeliveryMode = JobDeliveryMode.InMemory;
            o.DefaultChannelCapacity = channelCapacity;
        })
        .Map<Tick>(static (Tick tick) => Processor.HandleTick(tick)));

### 2. Zero-Allocation `Utf8JsonReader` Parser & Synchronous Handler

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
    }

---

## Measured Benchmarks & Proof of Execution

Tested on **.NET 11.0.1** (20 logical cores, `ServerGC=True`):

### 1. Native AOT Build & Burst Cascade (`--mode burst`)

Simulates **40 liquidation bursts** of **50,000 ticks** each (**2,000,000 ticks total**) spaced by `50 ms` intervals (`40 × 50 ms = 2.00 s` of simulated inter-burst idle time):

* **Native AOT Publish (`win-x64`, `PublishAot=true`):** Compiled in **7.7 s** with **0 trimming/AOT warnings**.
* **Total Wall Time:** **2.53 s** (including `2.00 s` of artificial `--interval 50` delays; **~0.53 s** active processing time, or **~3.77M ticks/sec** effective engine speed).
* **End-to-End Batch Latency:** `p50 = 8.103 ms` | `p95 = 12.387 ms` | `p99 = 13.061 ms` | `p99.9 = 14.093 ms` (measured across 50,000-tick bursts).

![CryptoProbe Native AOT Publish and Burst Output](../../../assets/basic-05-01.jpg)

*(JIT Release comparison on the same 2,000,000-tick burst workload — `2.68 s`, `747,299 ticks/sec`:)*

![CryptoProbe JIT Burst Output](../../../assets/basic-05-02.jpg)

### 2. Multi-Timeframe Technical Scanner (`--mode scanner`)

Processes **1,000,000 ticks** across **500 trading pairs**, updating EMA-12, EMA-26, and RSI-14 across **5 timeframes** (`1m`, `5m`, `15m`, `1h`, `4h`) per tick (**5,000,000 indicator updates**):

* **Elapsed Time:** **1.36 s** (`737,657 ticks/sec` including `1.00 s` of inter-burst sleep; **~0.36 s** active compute).
* **Memory & GC:** Only **12.61 MB** allocated (`Gen0=1, Gen1=1, Gen2=1`).

![CryptoProbe Scanner Mode Output](../../../assets/basic-05-03.jpg)

### 3. Live Binance WebSocket Stream (`--mode live`)

Connects directly to `wss://data-stream.binance.vision` for **50 live `@aggTrade` streams** over **60 seconds**, parsing raw UTF-8 JSON payloads inside background jobs:

* **Latency:** `p50 = 0.046 ms` | `p95 = 0.087 ms` | `p99 = 0.227 ms` | `p99.9 = 0.561 ms`.
* **Zero GC Collections:** **`Gen0=0, Gen1=0, Gen2=0`** and only **0.94 MB** allocated over the entire 60-second live session.

![CryptoProbe Live Binance Stream Output](../../../assets/basic-05-04.jpg)

---

## Running the Sample

### Run in JIT (Release)

    # 1. Burst cascade (2M ticks in 50K bursts)
    dotnet run --project src/Basic/05.CryptoProbe.Aot -c Release -- --mode burst --ticks 2000000 --burst 50000 --interval 50

    # 2. Heavy multi-timeframe scanner (500 symbols, 1M ticks)
    dotnet run --project src/Basic/05.CryptoProbe.Aot -c Release -- --mode scanner --symbols 500 --ticks 1000000

    # 3. Live Binance WebSocket stream (50 pairs, 60 seconds)
    dotnet run --project src/Basic/05.CryptoProbe.Aot -c Release -- --mode live --symbols 50 --seconds 60

### Publish & Run as Native AOT

    dotnet publish src/Basic/05.CryptoProbe.Aot -c Release -r win-x64 -p:PublishAot=true -o ./publish/cryptoprobe
    ./publish/cryptoprobe/05.CryptoProbe.Aot.exe --mode burst --ticks 2000000 --burst 50000 --interval 50
