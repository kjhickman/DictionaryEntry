# DictionaryEntry Benchmarks

Full BenchmarkDotNet results for source revision `9962454` (v0.4.3), measured on December 22, 2026, comparing idiomatic hand-written `Dictionary<TKey, TValue>` code against `DictionaryEntry`.

## Running the Benchmarks

Run the interactive benchmark switcher or execute all benchmarks in `Release` mode:

```bash
dotnet run -c Release --project src/DictionaryEntry.Benchmarks -- --filter "*"
```

Run a specific benchmark class or method filter:

```bash
dotnet run -c Release --project src/DictionaryEntry.Benchmarks -- --filter "*GetOrAdd*"
dotnet run -c Release --project src/DictionaryEntry.Benchmarks -- --filter "*PatternMatching*"
```

## Environment

```text
BenchmarkDotNet v0.15.8, Linux NixOS 27.05 (Axolotl)
Intel Core i9-14900KF 3.19GHz, 1 CPU, 32 logical and 16 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3
  GC     : Concurrent Server

MaxRelativeError=0.01  Toolchain=InProcessNoEmitToolchain  InvocationCount=128000 (384000 for int)
OperationsPerInvoke=256  MaxIterationCount=15  MinIterationCount=8
MaxWarmupIterationCount=8  MinWarmupIterationCount=5  RunStrategy=Throughput
```

All 94 benchmarks across 14 classes completed. Process-priority elevation was denied; several fast cases triggered minimum-iteration-time warnings (61–100 ms versus the recommended 100 ms), and `IncrementByAmount_EntrySwitch_NotExists` and `IncrementCounter_Traditional_Exists` had multimodal distributions. Treat small timing differences cautiously.

The tables show one full run. In a second full run, the median difference per benchmark was 1.8%, but these 11 benchmarks differed by 11–27%:

- `DifferentActions_EntryMatch_Exists`
- `IncrementByAmount_EntryAndModifyState_NotExists`
- `IncrementByAmount_EntrySwitch_NotExists`
- `IntMatch_EntryMatch_NotExists`
- `PatternMatching_EntryMatch_NotExists`
- `SpanMatch_Traditional_NotExists`
- `StatefulActions_EntryMatchState_Exists`
- `Update_Entry_Exists`
- `Update_Traditional_Exists`
- `Upsert_Entry_Exists`
- `Upsert_Traditional_Exists`

## Results

Means are per dictionary operation, measured in batches of 256. Insertion-miss batches include clearing a preallocated dictionary; hit-removal batches include repopulating it. Dictionary resizing is not measured.

`Ratio` is BenchmarkDotNet's mean of the ratio distribution relative to the hand-written baseline within the same category (lower is better). `-` in the Allocated column means no managed allocations. Capturing-lambda variants intentionally demonstrate closure allocations.

### Basic Operations

#### `GetOrAddBenchmarks` (`Dictionary<int, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `GetOrAdd_Traditional_Exists` | `1.205 ns` | `1.00` | `-` |
| `GetOrAdd_Entry_Exists` | `1.128 ns` | `0.94` | `-` |
| | | | |
| `GetOrAdd_Traditional_NotExists` | `3.362 ns` | `1.00` | `-` |
| `GetOrAdd_Entry_NotExists` | `2.009 ns` | `0.60` | `-` |

#### `DefaultValueBenchmarks` (`Dictionary<string, int>` / `Dictionary<string, string?>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `DefaultValue_Traditional_Exists` | `3.041 ns` | `1.00` | `-` |
| `DefaultValue_Entry_Exists` | `2.588 ns` | `0.85` | `-` |
| | | | |
| `DefaultValue_Traditional_NotExists` | `7.805 ns` | `1.00` | `-` |
| `DefaultValue_Entry_NotExists` | `4.487 ns` | `0.58` | `-` |
| | | | |
| `DefaultValue_TraditionalString_NotExists` | `8.099 ns` | `1.00` | `-` |
| `DefaultValue_EntryString_NotExists` | `3.866 ns` | `0.48` | `-` |

#### `IncrementCounterBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `IncrementCounter_Traditional_Exists` | `6.492 ns` | `1.01` | `-` |
| `IncrementCounter_EntryAndModify_Exists` | `3.298 ns` | `0.51` | `-` |
| | | | |
| `IncrementCounter_Traditional_NotExists` | `7.399 ns` | `1.00` | `-` |
| `IncrementCounter_EntryAndModify_NotExists` | `4.334 ns` | `0.59` | `-` |
| | | | |
| `IncrementByAmount_Traditional_Exists` | `5.919 ns` | `1.00` | `-` |
| `IncrementByAmount_EntryAndModify_Exists` | `19.310 ns` | `3.26` | `80 B` |
| `IncrementByAmount_EntryAndModifyState_Exists` | `2.962 ns` | `0.50` | `-` |
| `IncrementByAmount_EntrySwitch_Exists` | `3.024 ns` | `0.51` | `-` |
| | | | |
| `IncrementByAmount_Traditional_NotExists` | `7.507 ns` | `1.00` | `-` |
| `IncrementByAmount_EntryAndModify_NotExists` | `24.051 ns` | `3.20` | `80 B` |
| `IncrementByAmount_EntryAndModifyState_NotExists` | `5.231 ns` | `0.70` | `-` |
| `IncrementByAmount_EntrySwitch_NotExists` | `4.794 ns` | `0.64` | `-` |

#### `DictionaryContainsBenchmarks` (`Dictionary<int, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `TryGetValue_Found` | `1.1653 ns` | `1.00` | `-` |
| `Entry_IsOccupied_Found` | `1.0311 ns` | `0.88` | `-` |
| | | | |
| `TryGetValue_NotFound` | `0.8292 ns` | `1.00` | `-` |
| `Entry_IsOccupied_NotFound` | `0.7138 ns` | `0.86` | `-` |

#### `TryGetEntryBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `TryLookup_Traditional_Exists` | `2.989 ns` | `1.00` | `-` |
| `TryLookup_TryGetOccupied_Exists` | `2.558 ns` | `0.86` | `-` |
| `TryLookup_IsPattern_Exists` | `2.669 ns` | `0.89` | `-` |
| | | | |
| `TryLookup_Traditional_NotExists` | `2.184 ns` | `1.00` | `-` |
| `TryLookup_TryGetOccupied_NotExists` | `1.901 ns` | `0.87` | `-` |
| `TryLookup_IsPattern_NotExists` | `1.889 ns` | `0.86` | `-` |

#### `InitializeAbsentBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `InitializeAbsent_Traditional_Exists` | `2.760 ns` | `1.00` | `-` |
| `InitializeAbsent_Entry_Exists` | `2.528 ns` | `0.92` | `-` |
| | | | |
| `InitializeAbsent_Traditional_NotExists` | `4.980 ns` | `1.00` | `-` |
| `InitializeAbsent_Entry_NotExists` | `4.452 ns` | `0.89` | `-` |

#### `RetrieveAndRemoveBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `GetAndRemove_Traditional_Exists` | `8.060 ns` | `1.00` | `-` |
| `GetAndRemove_Entry_Exists` | `7.802 ns` | `0.97` | `-` |
| | | | |
| `GetAndRemove_Traditional_NotExists` | `2.368 ns` | `1.00` | `-` |
| `GetAndRemove_Entry_NotExists` | `2.019 ns` | `0.85` | `-` |

### Conditional Operations

#### `UpdateExistingBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `Update_Traditional_Exists` | `5.385 ns` | `1.00` | `-` |
| `Update_Entry_Exists` | `4.177 ns` | `0.78` | `-` |
| `Update_EntryValueRef_Exists` | `2.845 ns` | `0.53` | `-` |
| | | | |
| `Update_Traditional_NotExists` | `2.204 ns` | `1.00` | `-` |
| `Update_Entry_NotExists` | `1.947 ns` | `0.88` | `-` |
| `Update_EntryValueRef_NotExists` | `1.897 ns` | `0.86` | `-` |

#### `UpsertBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `Upsert_Traditional_Exists` | `3.801 ns` | `1.00` | `-` |
| `Upsert_Entry_Exists` | `2.607 ns` | `0.69` | `-` |
| | | | |
| `Upsert_Traditional_NotExists` | `4.624 ns` | `1.00` | `-` |
| `Upsert_Entry_NotExists` | `4.209 ns` | `0.91` | `-` |

### Factory Operations

#### `FactoryMethodBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `FactoryMethod_Traditional_Exists` | `3.115 ns` | `1.00` | `-` |
| `FactoryMethod_Entry_Exists` | `2.947 ns` | `0.95` | `-` |
| | | | |
| `FactoryMethod_Traditional_NotExists` | `42.643 ns` | `1.00` | `-` |
| `FactoryMethod_Entry_NotExists` | `38.480 ns` | `0.90` | `-` |
| | | | |
| `KeyBasedFactory_Traditional_Exists` | `3.040 ns` | `1.00` | `-` |
| `KeyBasedFactory_Entry_Exists` | `2.938 ns` | `0.97` | `-` |
| | | | |
| `KeyBasedFactory_Traditional_NotExists` | `7.736 ns` | `1.00` | `-` |
| `KeyBasedFactory_Entry_NotExists` | `6.333 ns` | `0.82` | `-` |
| | | | |
| `StatefulFactory_Traditional_Exists` | `3.138 ns` | `1.00` | `-` |
| `StatefulFactory_EntryCapturing_Exists` | `19.680 ns` | `6.27` | `80 B` |
| `StatefulFactory_EntryState_Exists` | `3.006 ns` | `0.96` | `-` |
| | | | |
| `StatefulFactory_Traditional_NotExists` | `7.924 ns` | `1.00` | `-` |
| `StatefulFactory_EntryCapturing_NotExists` | `25.421 ns` | `3.21` | `80 B` |
| `StatefulFactory_EntryState_NotExists` | `5.887 ns` | `0.74` | `-` |

### Advanced Operations

#### `PatternMatchingBenchmarks` (`Dictionary<string, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `PatternMatching_Traditional_Exists` | `3.097 ns` | `1.00` | `-` |
| `PatternMatching_EntryMatch_Exists` | `3.167 ns` | `1.02` | `-` |
| `PatternMatching_EntrySwitch_Exists` | `2.758 ns` | `0.89` | `-` |
| | | | |
| `PatternMatching_Traditional_NotExists` | `2.195 ns` | `1.00` | `-` |
| `PatternMatching_EntryMatch_NotExists` | `3.093 ns` | `1.41` | `-` |
| `PatternMatching_EntrySwitch_NotExists` | `1.867 ns` | `0.85` | `-` |
| | | | |
| `DifferentActions_Traditional_Exists` | `6.346 ns` | `1.00` | `-` |
| `DifferentActions_EntryMatch_Exists` | `3.648 ns` | `0.57` | `-` |
| `DifferentActions_EntrySwitch_Exists` | `2.969 ns` | `0.47` | `-` |
| `StatefulActions_EntryMatchCapturing_Exists` | `35.877 ns` | `5.65` | `136 B` |
| `StatefulActions_EntryMatchState_Exists` | `3.217 ns` | `0.51` | `-` |
| | | | |
| `DifferentActions_Traditional_NotExists` | `7.388 ns` | `1.00` | `-` |
| `DifferentActions_EntryMatch_NotExists` | `6.119 ns` | `0.83` | `-` |
| `DifferentActions_EntrySwitch_NotExists` | `4.379 ns` | `0.59` | `-` |
| `StatefulActions_EntryMatchCapturing_NotExists` | `36.382 ns` | `4.92` | `136 B` |
| `StatefulActions_EntryMatchState_NotExists` | `6.502 ns` | `0.88` | `-` |

#### `IntMatchBenchmarks` (`Dictionary<int, int>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `IntMatch_Traditional_Exists` | `1.2138 ns` | `1.00` | `-` |
| `IntMatch_EntryMatch_Exists` | `1.4749 ns` | `1.22` | `-` |
| | | | |
| `IntMatch_Traditional_NotExists` | `0.9227 ns` | `1.00` | `-` |
| `IntMatch_EntryMatch_NotExists` | `2.3796 ns` | `2.58` | `-` |

#### `SpanMatchBenchmarks` (`Dictionary<string, int>` / `ReadOnlySpan<char>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `SpanMatch_Traditional_Exists` | `5.657 ns` | `1.00` | `-` |
| `SpanMatch_EntryMatch_Exists` | `4.030 ns` | `0.71` | `-` |
| | | | |
| `SpanMatch_Traditional_NotExists` | `4.588 ns` | `1.00` | `-` |
| `SpanMatch_EntryMatch_NotExists` | `5.896 ns` | `1.29` | `-` |

#### `SpanLookupBenchmarks` (`Dictionary<string, int>` / `ReadOnlySpan<char>`)

| Method | Mean | Ratio | Allocated |
|---|---:|---:|---:|
| `SpanLookup_TraditionalToString_Exists` | `22.207 ns` | `1.00` | `53 B` |
| `SpanLookup_DirectEntry_Exists` | `5.427 ns` | `0.24` | `-` |
| `SpanLookup_AlternateLookupEntry_Exists` | `5.462 ns` | `0.25` | `-` |
| | | | |
| `SpanLookup_TraditionalToString_NotExists` | `23.747 ns` | `1.00` | `53 B` |
| `SpanLookup_DirectEntry_NotExists` | `21.643 ns` | `0.91` | `53 B` |
| `SpanLookup_AlternateLookupEntry_NotExists` | `21.203 ns` | `0.89` | `53 B` |
