# 05.CryptoProbe.Aot

A high-throughput, real-time crypto market processing pipeline built on **WJb v2** (**.NET 11 / C# 15 / Native AOT**). It demonstrates in-memory batch ingestion (`EnqueueBatchAsync<T>`), multi-timeframe indicator calculation, zero-allocation UTF-8 JSON parsing, and end-to-end latency tracking (`p50` through `p99.9`).

> **Prerequisite:** Configure your local `./packages` feed via `nuget.config` (see the [root README](../../../README.md)) before building or running this sample.

---

## Workload Modes

| Mode | Description |
| :--- | :--- |
| **`burst`** | Simulates a synthetic liquidation cascade, pushing bursts of market ticks via `EnqueueBatchAsync<Tick>` and measuring end-to-end queue + processing latency. |
| **`scanner`** | Simulates heavy technical analysis across hundreds of trading pairs, computing fast/slow EMAs and RSI across 5 timeframes (`1m`, `5m`, `15m`, `1h`, `4h`) on every tick. |
| **`live`** | Connects to the real-time Binance WebSocket stream (`@aggTrade`) for up to 50 pairs and parses raw UTF-8 JSON payloads inside background jobs using `Utf8JsonReader` and `Utf8Parser`. |

---

## Running (JIT)

```bash
cd src/Basic/05.CryptoProbe.Aot

# 1. Burst mode (2,000,000 ticks in 50,000-tick bursts every 50 ms)
dotnet run -c Release -- --mode burst --ticks 2000000 --burst 50000 --interval 50

# 2. Scanner mode (1,000,000 ticks across 500 symbols with 5-timeframe EMA/RSI)
dotnet run -c Release -- --mode scanner --symbols 500 --ticks 1000000

# 3. Live Binance stream (50 symbols for 60 seconds)
dotnet run -c Release -- --mode live --symbols 50 --seconds 60
```

## Building & Running (Native AOT)

```bash
cd src/Basic/05.CryptoProbe.Aot

dotnet publish -c Release -r win-x64 -p:PublishAot=true
.\bin\Release\net11.0\win-x64\publish\05.CryptoProbe.Aot.exe --mode burst --ticks 2000000 --burst 50000 --interval 50
```

---

## CLI Options

| Flag | Default | Description |
| :--- | :--- | :--- |
| `--mode` | `burst` | Workload mode: `burst`, `scanner`, or `live`. |
| `--symbols` | `100` | Number of trading pairs (`1`–`50` in `live` mode). |
| `--ticks` | `2000000` | Total number of ticks to generate in `burst` and `scanner` modes. |
| `--burst` | `50000` | Number of ticks per burst wave. |
| `--interval` | `50` | Delay in milliseconds between bursts (`0` for back-to-back). |
| `--seconds` | `30` | Stream duration in seconds for `live` mode. |
| `--whale` | `50000` | USD notional threshold (`price * quantity`) for triggering whale alerts. |
| `--url` | *(Binance)* | Optional custom WebSocket endpoint URL for `live` mode. |

---

## Sample Results

### 1. Burst Mode (JIT)
![CryptoProbe Burst Mode (JIT)](../../../assets/basic-05-01.jpg)

### 2. Scanner Mode (JIT)
![CryptoProbe Scanner Mode (JIT)](../../../assets/basic-05-02.jpg)

### 3. Live Binance Stream (JIT)
![CryptoProbe Live Mode (JIT)](../../../assets/basic-05-03.jpg)

### 4. Burst Mode (Native AOT)
![CryptoProbe Burst Mode (Native AOT)](../../../assets/basic-05-04.jpg)
