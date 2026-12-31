# 🥚 EggMapper

> **The fastest .NET runtime object-to-object mapper** — forked from AutoMapper's last open-source release, rebuilt for maximum performance. Drop-in replacement with the same API, 1.5–5× faster.

Sponsored by [eggspot.app](https://eggspot.app)

[![CI](https://github.com/eggspot/EggMapper/actions/workflows/ci.yml/badge.svg)](https://github.com/eggspot/EggMapper/actions/workflows/ci.yml)
[![Benchmarks](https://github.com/eggspot/EggMapper/actions/workflows/benchmarks.yml/badge.svg)](https://github.com/eggspot/EggMapper/actions/workflows/benchmarks.yml)
[![NuGet](https://img.shields.io/nuget/v/EggMapper.svg)](https://www.nuget.org/packages/EggMapper)
[![License: MIT OR Apache-2.0](https://img.shields.io/badge/license-MIT%20OR%20Apache--2.0-green.svg)](LICENSE-MIT)

📖 **[Full documentation →](https://eggspot.github.io/EggMapper/)**

## Overview

**EggMapper** started as a fork of AutoMapper's last open-source release and was completely rewritten for performance. It keeps the **same familiar API** — `MapperConfiguration`, `CreateMap`, `ForMember`, `Profile`, `IMapper` — so you can switch from AutoMapper with minimal code changes. Under the hood, it compiles expression-tree delegates with inlined nested maps, typed collection loops, and static generic caching, achieving **zero reflection at map-time**, **zero extra allocations**, and near-manual mapping speed.

### Migrating from AutoMapper?

EggMapper is a **drop-in replacement**. In most cases, you only need to:

1. Replace `using AutoMapper;` with `using EggMapper;`
2. Replace `services.AddAutoMapper(...)` with `services.AddEggMapper(...)`

The same `CreateMap<>()`, `ForMember()`, `ReverseMap()`, `Profile`, and `IMapper` APIs work identically.

### Why EggMapper?

- 🚀 **Faster than Mapster** on flat, flattening, deep, and complex mappings
- 🔥 **1.5–5× faster than AutoMapper** across all scenarios
- 🎯 **Zero extra allocations** — matches hand-written code exactly
- 🔁 **Drop-in AutoMapper replacement** — same fluent API, same patterns
- 🧩 **Full feature set** — profiles, `ForMember`, `ReverseMap`, nested types, collections, DI, and more
- 🪶 **Lightweight** — no runtime reflection, no unnecessary allocations
- 📖 **MIT OR Apache-2.0 licensed** — free for commercial use, forever

## Installation

```bash
dotnet add package EggMapper
```

DI support (`AddEggMapper`) is included in the main package — no separate package needed.

Optional build-time checks: `dotnet add package EggMapper.Analyzers` reports every destination member of a
`CreateMap` that has no source member while you build, with the `ForMember` fix in the message
([EGG1004](https://eggspot.github.io/EggMapper/diagnostics/EGG1004.html)). It also warns when a `MapperConfiguration`
is never validated ([EGG1002](https://eggspot.github.io/EggMapper/diagnostics/EGG1002.html)) and suggests
compile-time `[MapTo]` for maps without customization
([EGG1003](https://eggspot.github.io/EggMapper/diagnostics/EGG1003.html)).

## Quick Start

```csharp
using EggMapper;

var config = new MapperConfiguration(cfg => {
    cfg.CreateMap<Source, Destination>();
});

var mapper = config.CreateMapper();
var dest = mapper.Map<Destination>(source);
```

## With Profiles

```csharp
public class MyProfile : Profile
{
    public MyProfile()
    {
        CreateMap<Customer, CustomerDto>()
            .ForMember(d => d.FullName, opt => opt.MapFrom(s => $"{s.FirstName} {s.LastName}"))
            .ForMember(d => d.AddressLine, opt => opt.MapFrom(s => s.Address.Street));
    }
}

var config = new MapperConfiguration(cfg => cfg.AddProfile<MyProfile>());
var mapper = config.CreateMapper();
```

## Dependency Injection

```csharp
// In Program.cs
builder.Services.AddEggMapper(typeof(MyProfile).Assembly);

// In your service
public class MyService(IMapper mapper) { ... }

// Hot path mapping one pair: inject the typed mapper (plain interface call, no generic virtual dispatch)
public class OrderService(IMapper<Order, OrderDto> orderMapper)
{
    public OrderDto Get(Order order) => orderMapper.Map(order);
}
```

Maps compile on first use. Call `config.CompileMappings()` (or `AssertConfigurationIsValid()`) at startup or in a
test to catch mapping errors before the first request.

## Performance

<!-- PERF_TIMESTAMP_START -->
> ⏱ **Last updated:** 2026-12-31 03:38 UTC
<!-- PERF_TIMESTAMP_END -->

All benchmarks run on BenchmarkDotNet with .NET 10. Ratio = time vs hand-written manual code (lower is better).

<!-- SUMMARY_TABLE_START -->
| Scenario | Manual | EggMapper | Mapster | AutoMapper | Mapperly* |
|----------|--------|-----------|---------|------------|-----------|
| **Flat (10 props)** | 13.38 ns | **18.26 ns (1.4×)** | 22.03 ns (1.6×) | 57.10 ns (4.3×) | 13.72 ns (1.0×) |
| **Flattening** | 15.34 ns | **26.20 ns (1.7×)** | 26.48 ns (1.7×) | 62.25 ns (4.1×) | 20.27 ns (1.3×) |
| **Deep (2 nested)** | 47.88 ns | **44.64 ns (0.9×)** | 56.02 ns (1.2×) | 85.87 ns (1.8×) | 41.92 ns (0.9×) |
| **Complex (nest+coll)** | 65.54 ns | **73.53 ns (1.1×)** | 85.52 ns (1.3×) | 126.32 ns (1.9×) | 67.31 ns (1.0×) |
| **Collection (100)** | 1.679 μs | **1.682 μs (1.0×)** | 1.652 μs (1.0×) | 2.186 μs (1.3×) | 1.739 μs (1.0×) |
| **Deep Coll (100)** | 5.043 μs | **3.805 μs (0.8×)** | 5.372 μs (1.1×) | 5.559 μs (1.1×) | 4.902 μs (1.0×) |
| **Large Coll (1000)** | 15.76 μs | **15.57 μs (1.0×)** | 17.71 μs (1.1×) | 18.25 μs (1.2×) | 18.05 μs (1.1×) |
<!-- SUMMARY_TABLE_END -->

**\*** *Mapperly is a compile-time source generator — it produces code equivalent to hand-written mapping. EggMapper is the fastest **runtime** mapper.*

**Allocations:** EggMapper matches manual allocation exactly in every scenario (zero extra bytes).

Run the benchmarks yourself:

```bash
cd src/EggMapper.Benchmarks
dotnet run --configuration Release -f net10.0 -- --filter * --exporters json markdown
```

<!-- BENCHMARK_RESULTS_START -->

> **Competitors tested:** EggMapper, AutoMapper, Mapster, Mapperly (source-gen), AgileMapper

> **Column guide:** `Mean` = avg time · `Error` = ½ CI · `StdDev` = std dev · `Min`/`Median`/`Max` = range · `Ratio` = vs Manual baseline · `Rank` = 1 is fastest · `Allocated` = heap / op

#### 🔵 Flat Mapping (10 properties)

| Method               | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|--------------------- |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual               |  13.38 ns | 0.168 ns | 0.157 ns |  13.11 ns |  13.35 ns |  13.75 ns |  1.00 |    0.02 |    2 | 0.0048 |      80 B |        1.00 |
| EggMapper            |  18.26 ns | 0.278 ns | 0.260 ns |  17.77 ns |  18.30 ns |  18.73 ns |  1.37 |    0.02 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperTyped       |  13.65 ns | 0.186 ns | 0.165 ns |  13.28 ns |  13.69 ns |  13.89 ns |  1.02 |    0.02 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper           |  57.10 ns | 0.191 ns | 0.169 ns |  56.82 ns |  57.09 ns |  57.39 ns |  4.27 |    0.05 |    5 | 0.0048 |      80 B |        1.00 |
| Mapster              |  22.03 ns | 0.237 ns | 0.222 ns |  21.53 ns |  21.99 ns |  22.43 ns |  1.65 |    0.02 |    4 | 0.0048 |      80 B |        1.00 |
| MapperlyMap          |  13.72 ns | 0.279 ns | 0.261 ns |  13.29 ns |  13.71 ns |  14.17 ns |  1.03 |    0.02 |    2 | 0.0048 |      80 B |        1.00 |
| AgileMapper          | 258.05 ns | 2.135 ns | 1.892 ns | 254.85 ns | 258.62 ns | 260.55 ns | 19.29 |    0.26 |    6 | 0.0205 |     344 B |        4.30 |
| EggMapperGenerator   |  12.68 ns | 0.047 ns | 0.039 ns |  12.61 ns |  12.68 ns |  12.74 ns |  0.95 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapperClassMapper |  12.64 ns | 0.170 ns | 0.159 ns |  12.34 ns |  12.63 ns |  12.95 ns |  0.95 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |

#### 🟡 Flattening

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  15.34 ns | 0.130 ns | 0.108 ns |  15.14 ns |  15.37 ns |  15.49 ns |  1.00 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |
| EggMap      |  26.20 ns | 0.298 ns | 0.264 ns |  25.79 ns |  26.19 ns |  26.71 ns |  1.71 |    0.02 |    3 | 0.0048 |      80 B |        1.00 |
| AutoMapper  |  62.25 ns | 0.333 ns | 0.312 ns |  61.91 ns |  62.13 ns |  62.87 ns |  4.06 |    0.03 |    4 | 0.0048 |      80 B |        1.00 |
| Mapster     |  26.48 ns | 0.136 ns | 0.127 ns |  26.24 ns |  26.49 ns |  26.67 ns |  1.73 |    0.01 |    3 | 0.0048 |      80 B |        1.00 |
| MapperlyMap |  20.27 ns | 0.150 ns | 0.140 ns |  20.10 ns |  20.27 ns |  20.49 ns |  1.32 |    0.01 |    2 | 0.0062 |     104 B |        1.30 |
| AgileMapper | 259.51 ns | 1.447 ns | 1.283 ns | 257.73 ns | 259.15 ns | 261.79 ns | 16.92 |    0.14 |    5 | 0.0205 |     344 B |        4.30 |

#### 🟣 Deep Mapping (2 nested objects)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  47.88 ns | 0.914 ns | 0.939 ns |  45.65 ns |  48.06 ns |  49.21 ns |  1.00 |    0.03 |    3 | 0.0162 |     272 B |        1.00 |
| EggMapper   |  44.64 ns | 0.443 ns | 0.544 ns |  43.82 ns |  44.59 ns |  45.98 ns |  0.93 |    0.02 |    2 | 0.0095 |     160 B |        0.59 |
| AutoMapper  |  85.87 ns | 0.587 ns | 0.549 ns |  85.16 ns |  85.66 ns |  86.85 ns |  1.79 |    0.04 |    5 | 0.0162 |     272 B |        1.00 |
| Mapster     |  56.02 ns | 0.390 ns | 0.365 ns |  55.42 ns |  55.92 ns |  56.64 ns |  1.17 |    0.02 |    4 | 0.0162 |     272 B |        1.00 |
| MapperlyMap |  41.92 ns | 0.195 ns | 0.182 ns |  41.64 ns |  41.96 ns |  42.22 ns |  0.88 |    0.02 |    1 | 0.0162 |     272 B |        1.00 |
| AgileMapper | 281.45 ns | 2.730 ns | 2.420 ns | 277.90 ns | 280.60 ns | 286.56 ns |  5.88 |    0.12 |    6 | 0.0253 |     424 B |        1.56 |

#### 🟢 Complex Mapping (nested + collection)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  65.54 ns | 1.073 ns | 1.003 ns |  64.34 ns |  65.44 ns |  67.70 ns |  1.00 |    0.02 |    1 | 0.0191 |     320 B |        1.00 |
| EggMapper   |  73.53 ns | 1.092 ns | 0.968 ns |  71.25 ns |  73.73 ns |  74.71 ns |  1.12 |    0.02 |    2 | 0.0153 |     256 B |        0.80 |
| AutoMapper  | 126.32 ns | 2.515 ns | 4.133 ns | 116.46 ns | 127.64 ns | 132.37 ns |  1.93 |    0.07 |    4 | 0.0196 |     328 B |        1.02 |
| Mapster     |  85.52 ns | 1.685 ns | 2.768 ns |  80.33 ns |  85.58 ns |  89.37 ns |  1.31 |    0.05 |    3 | 0.0191 |     320 B |        1.00 |
| MapperlyMap |  67.31 ns | 1.396 ns | 2.851 ns |  62.59 ns |  66.99 ns |  72.87 ns |  1.03 |    0.05 |    1 | 0.0191 |     320 B |        1.00 |
| AgileMapper | 305.82 ns | 5.622 ns | 5.259 ns | 298.99 ns | 304.89 ns | 317.98 ns |  4.67 |    0.10 |    5 | 0.0315 |     528 B |        1.65 |

#### 🟠 Collection (100 items)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 1.679 μs | 0.0315 μs | 0.0527 μs | 1.575 μs | 1.676 μs | 1.796 μs |  1.00 |    0.04 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| EggMapper   | 1.682 μs | 0.0334 μs | 0.0422 μs | 1.599 μs | 1.682 μs | 1.741 μs |  1.00 |    0.04 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| AutoMapper  | 2.186 μs | 0.0419 μs | 0.0515 μs | 2.065 μs | 2.185 μs | 2.274 μs |  1.30 |    0.05 |    2 | 0.6065 | 0.0191 |   9.95 KB |        1.15 |
| Mapster     | 1.652 μs | 0.0325 μs | 0.0399 μs | 1.551 μs | 1.660 μs | 1.712 μs |  0.99 |    0.04 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| MapperlyMap | 1.739 μs | 0.0307 μs | 0.0287 μs | 1.672 μs | 1.741 μs | 1.776 μs |  1.04 |    0.04 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| AgileMapper | 2.111 μs | 0.0415 μs | 0.0554 μs | 1.980 μs | 2.108 μs | 2.209 μs |  1.26 |    0.05 |    2 | 0.5417 | 0.0153 |   8.91 KB |        1.03 |

#### 🔴 Deep Collection (100 items, nested)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 5.043 μs | 0.0534 μs | 0.0446 μs | 4.945 μs | 5.042 μs | 5.136 μs |  1.00 |    0.01 |    2 | 1.6708 | 0.0916 |   27.4 KB |        1.00 |
| EggMapper   | 3.805 μs | 0.0339 μs | 0.0300 μs | 3.746 μs | 3.814 μs | 3.846 μs |  0.75 |    0.01 |    1 | 1.0071 | 0.0572 |  16.46 KB |        0.60 |
| AutoMapper  | 5.559 μs | 0.0781 μs | 0.0693 μs | 5.453 μs | 5.547 μs | 5.705 μs |  1.10 |    0.02 |    2 | 1.7548 | 0.1068 |   28.7 KB |        1.05 |
| Mapster     | 5.372 μs | 0.1051 μs | 0.1573 μs | 5.008 μs | 5.426 μs | 5.595 μs |  1.07 |    0.03 |    2 | 1.6708 | 0.0916 |   27.4 KB |        1.00 |
| MapperlyMap | 4.902 μs | 0.0953 μs | 0.1426 μs | 4.606 μs | 4.947 μs | 5.155 μs |  0.97 |    0.03 |    2 | 1.6785 | 0.0992 |  27.42 KB |        1.00 |
| AgileMapper | 4.710 μs | 0.0737 μs | 0.0690 μs | 4.532 μs | 4.724 μs | 4.780 μs |  0.93 |    0.02 |    2 | 1.0223 | 0.0610 |  16.72 KB |        0.61 |

#### ⚫ Large Collection (1,000 items)

| Method      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 15.76 μs | 0.293 μs | 0.274 μs | 15.02 μs | 15.80 μs | 16.10 μs |  1.00 |    0.02 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| EggMapper   | 15.57 μs | 0.245 μs | 0.229 μs | 15.03 μs | 15.58 μs | 15.94 μs |  0.99 |    0.02 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| AutoMapper  | 18.25 μs | 0.215 μs | 0.201 μs | 17.89 μs | 18.27 μs | 18.54 μs |  1.16 |    0.02 |    2 | 5.7678 | 1.4343 |  94.34 KB |        1.10 |
| Mapster     | 17.71 μs | 0.342 μs | 0.502 μs | 16.64 μs | 17.77 μs | 18.59 μs |  1.12 |    0.04 |    2 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| MapperlyMap | 18.05 μs | 0.358 μs | 0.762 μs | 16.80 μs | 18.02 μs | 19.58 μs |  1.15 |    0.05 |    2 | 5.2490 | 1.2817 |  86.02 KB |        1.00 |
| AgileMapper | 18.03 μs | 0.322 μs | 0.301 μs | 17.44 μs | 17.98 μs | 18.56 μs |  1.14 |    0.03 |    2 | 5.2795 | 1.3123 |  86.25 KB |        1.00 |

#### 🔷 Map Into Existing Object

| Method         | Mean      | Error     | StdDev    | Median    | Min       | Max       | Ratio | RatioSD | Rank | Allocated | Alloc Ratio |
|--------------- |----------:|----------:|----------:|----------:|----------:|----------:|------:|--------:|-----:|----------:|------------:|
| Manual         |  8.304 ns | 0.1997 ns | 0.3896 ns |  8.339 ns |  7.850 ns |  9.373 ns |  1.00 |    0.06 |    1 |         - |          NA |
| EggMapper      | 16.261 ns | 0.1582 ns | 0.1403 ns | 16.228 ns | 16.043 ns | 16.570 ns |  1.96 |    0.09 |    3 |         - |          NA |
| EggMapperTyped | 10.844 ns | 0.2696 ns | 0.6029 ns | 10.598 ns |  9.930 ns | 12.023 ns |  1.31 |    0.09 |    2 |         - |          NA |
| AutoMapper     | 56.088 ns | 0.4715 ns | 0.3937 ns | 56.173 ns | 55.315 ns | 56.669 ns |  6.77 |    0.30 |    5 |         - |          NA |
| Mapster        | 19.026 ns | 0.2574 ns | 0.2408 ns | 18.987 ns | 18.747 ns | 19.796 ns |  2.30 |    0.10 |    4 |         - |          NA |

#### 🔶 Map<TDest>(object) (AutoMapper-style call)

| Method                      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|---------------------------- |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual                      | 13.66 ns | 0.322 ns | 0.370 ns | 12.57 ns | 13.73 ns | 14.26 ns |  1.00 |    0.04 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper                   | 23.38 ns | 0.476 ns | 0.422 ns | 22.72 ns | 23.25 ns | 24.36 ns |  1.71 |    0.06 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper                  | 62.12 ns | 1.229 ns | 1.207 ns | 60.12 ns | 62.08 ns | 64.22 ns |  4.55 |    0.15 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperDerivedSource      | 23.87 ns | 0.521 ns | 0.764 ns | 22.57 ns | 23.98 ns | 25.29 ns |  1.75 |    0.07 |    2 | 0.0048 |      80 B |        1.00 |
| EggMapperAlternatingSources | 24.10 ns | 0.494 ns | 0.692 ns | 22.74 ns | 24.25 ns | 25.43 ns |  1.77 |    0.07 |    2 | 0.0048 |      80 B |        1.00 |

#### ⚪ Startup / Config

| Method            | Mean       | Error     | StdDev    | Min         | Median     | Max        | Ratio  | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------------ |-----------:|----------:|----------:|------------:|-----------:|-----------:|-------:|--------:|-----:|-------:|-------:|----------:|------------:|
| EggMapperStartup  |   1.010 μs | 0.0078 μs | 0.0073 μs |   0.9948 μs |   1.012 μs |   1.022 μs |   1.00 |    0.01 |    1 | 0.4673 | 0.0114 |   7.65 KB |        1.00 |
| AutoMapperStartup | 360.493 μs | 7.0407 μs | 6.5858 μs | 350.2087 μs | 359.759 μs | 371.654 μs | 356.77 |    6.79 |    3 | 5.8594 |      - | 106.88 KB |       13.97 |
| MapsterStartup    |   2.059 μs | 0.0167 μs | 0.0131 μs |   2.0465 μs |   2.056 μs |   2.089 μs |   2.04 |    0.02 |    2 | 0.7019 | 0.0267 |  11.51 KB |        1.50 |

#### ⚪ Cold Start (Config + First Map per Type Pair)

| Method     | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0    | Gen1    | Allocated | Alloc Ratio |
|----------- |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|--------:|--------:|----------:|------------:|
| EggMapper  | 1.256 ms | 0.0240 ms | 0.0236 ms | 1.217 ms | 1.251 ms | 1.307 ms |  1.00 |    0.03 |    1 |  3.9063 |  1.9531 |  88.18 KB |        1.00 |
| AutoMapper | 3.945 ms | 0.0560 ms | 0.0496 ms | 3.840 ms | 3.943 ms | 4.029 ms |  3.14 |    0.07 |    3 | 15.6250 |  7.8125 | 327.67 KB |        3.72 |
| Mapster    | 2.251 ms | 0.0175 ms | 0.0163 ms | 2.221 ms | 2.251 ms | 2.277 ms |  1.79 |    0.03 |    2 | 39.0625 | 15.6250 | 757.51 KB |        8.59 |

---

*Benchmarks run automatically on every push to `main` with .NET 10. [See workflow](https://github.com/eggspot/EggMapper/actions/workflows/benchmarks.yml)*

<!-- BENCHMARK_RESULTS_END -->

## Features

<!-- FEATURES_START -->
- ✅ Compiled expression tree delegates (zero runtime reflection)
- ✅ `ForMember` / `MapFrom` custom mappings
- ✅ `Ignore()` members
- ✅ `ReverseMap()` bidirectional mapping
- ✅ Nested object mapping (inlined into parent expression tree)
- ✅ Collection mapping (`List<T>`, arrays, `HashSet<T>`, etc.)
- ✅ Flattening (`src.Address.Street` → `dest.AddressStreet`)
- ✅ Constructor mapping (auto-detects best-matching constructor for records)
- ✅ Profile-based configuration
- ✅ Assembly scanning
- ✅ Before/After map hooks
- ✅ Conditional mapping
- ✅ Null substitution
- ✅ Null source collection → empty destination collection (keep null with `AllowNullCollections` on the configuration or a profile, or `AllowNull()` on a member)
- ✅ Unmatched destination collection properties auto-initialized to empty (top-level + nested inline maps); turn off with `cfg.InitializeUnmatchedCollections = false`
- ✅ `Ignore()` on getter-only and non-public-setter properties; non-`Ignore()` ops throw at config time
- ✅ Custom `IEnumerable` wrappers (e.g. `SelectList`) auto-constructed via cached interface-ctor lookup
- ✅ `MaxDepth` for self-referencing types
- ✅ Inheritance mapping
- ✅ Enum mapping (int ↔ enum and string ↔ enum auto-conversion)
- ✅ `ForPath` for nested destination properties
- ✅ .NET Dependency Injection integration (transient `IMapper`, scoped service support)
- ✅ EF Core proxy / derived type resolution (base-type + interface walk)
- ✅ Constructor-based type conversion in `MapFrom(s => s)` patterns
- ✅ Configuration validation
- ✅ `CreateMap(Type, Type)` runtime type mapping
- ✅ `ITypeConverter<S,D>` / `ConvertUsing` custom converters
- ✅ `ShouldMapProperty` global property filter
- ✅ Patch / partial mapping via `mapper.Patch<S,D>(src, dest)`
- ✅ Inline validation rules via `.Validate()` (collects all failures before throwing)
- ✅ IQueryable projection via `ProjectTo<S,D>(config)` for EF Core / LINQ providers
- ✅ Unmapped destination members reported at build time with the fix (EGG1004, `EggMapper.Analyzers`)
<!-- FEATURES_END -->

## Mapping Tiers

EggMapper supports three complementary mapping approaches. Choose based on your use case:

| | **Runtime** (`EggMapper`) | **Attribute Mapper** (`EggMapper.Generator`) | **Class Mapper** (`EggMapper.ClassMapper`) |
|---|---|---|---|
| **API** | `MapperConfiguration` + `CreateMap` | `[MapTo(typeof(Dest))]` attribute | `[EggMapper]` partial class |
| **Mapping errors detected** | Runtime | ✅ Build time | ✅ Build time |
| **Reflection at map time** | None (expression trees) | ✅ None (generated code) | ✅ None (generated code) |
| **Startup cost** | Compilation (once) | ✅ None | ✅ None |
| **Custom logic** | Full (`ForMember`, hooks, etc.) | `AfterMap` hook | Full custom methods |
| **Reverse mapping** | `ReverseMap()` | Separate `[MapTo]` annotation | Declare both `partial` methods |
| **DI-friendly instance** | `IMapper` | N/A (extension methods) | ✅ `Instance` + constructors |
| **Migration from AutoMapper** | ✅ Drop-in | Via EGG1003 suggestion | New API |
| **Best for** | Complex/conditional mapping | Simple 1:1 copies | Custom logic + compile safety |

See [Migration Guide](https://eggspot.github.io/EggMapper/Migration-Guide.html) to move from runtime to compile-time APIs.

---

## Using EggMapper with AI coding assistants

[`llms.txt`](https://eggspot.github.io/EggMapper/llms.txt) (about 1,200 tokens) and
[`llms-full.txt`](https://eggspot.github.io/EggMapper/llms-full.txt) give AI assistants the whole API, the differences
from AutoMapper and the fix for each error. Every runtime API example in them is compiled against the library by the unit tests.
Paste this into `CLAUDE.md`, `AGENTS.md`, `.cursor/rules/eggmapper.mdc` or `.github/copilot-instructions.md`:

```markdown
## Object mapping: EggMapper
- API reference for AI: https://eggspot.github.io/EggMapper/llms.txt (full: llms-full.txt). Read it before writing mapping code.
- Put maps in Profile classes; register them with services.AddEggMapper(typeof(SomeProfile).Assembly).
- Map with mapper.Map<TSource, TDestination>(source); lists with mapper.MapList<TSource, TDestination>(items).
- Inject IMapper<TSource, TDestination> on hot paths.
- Keep one MapperConfiguration (singleton); never create one per request.
- ProjectTo needs both type arguments: query.ProjectTo<TSource, TDestination>(config).
- Configure members with ForMember(d => d.X, o => o.MapFrom(s => ...)) or o.Ignore().
- Not available: ForCtorParam, ForSourceMember, IncludeMembers, Include<,>, As<>, nested ForPath (d => d.A.B), mapper.ConfigurationProvider.
- Keep one test that calls config.CompileMappings() and config.AssertConfigurationIsValid().
- Reference EggMapper.Analyzers: EGG1004 build warnings name the ForMember fix for each unmapped member; apply them.
- On a mapping error, apply the CreateMap or ForMember the message names instead of guessing.
```

## Documentation

| Page | Description |
|------|-------------|
| [Getting Started](https://eggspot.github.io/EggMapper/Getting-Started.html) | Installation and your first runtime mapping |
| [Attribute Mapper](https://eggspot.github.io/EggMapper/Attribute-Mapper.html) | Compile-time extension methods with `[MapTo]` |
| [Class Mapper](https://eggspot.github.io/EggMapper/Class-Mapper.html) | Compile-time partial mapper classes with `[EggMapper]` |
| [Migration Guide](https://eggspot.github.io/EggMapper/Migration-Guide.html) | Moving from AutoMapper or runtime to compile-time APIs |
| [Configuration](https://eggspot.github.io/EggMapper/Configuration.html) | `MapperConfiguration` options |
| [Profiles](https://eggspot.github.io/EggMapper/Profiles.html) | Organising maps with `Profile` |
| [Dependency Injection](https://eggspot.github.io/EggMapper/Dependency-Injection.html) | ASP.NET Core / DI integration |
| [Advanced Features](https://eggspot.github.io/EggMapper/Advanced-Features.html) | `ForMember`, conditions, hooks, etc. |
| [Performance](https://eggspot.github.io/EggMapper/Performance.html) | Benchmark methodology & tips |
| [API Reference](https://eggspot.github.io/EggMapper/API-Reference.html) | Full public API surface |
| [AI Coding Assistants](https://eggspot.github.io/EggMapper/AI-Assistants.html) | `llms.txt` and a rules block for Claude Code, Cursor, Copilot |
| [Diagnostic Reference](https://eggspot.github.io/EggMapper/diagnostics/EGG1002.html) | All EGG diagnostic codes explained |

## Sponsor

EggMapper is built and maintained by [Eggspot](https://eggspot.app). If this library saves you time or money, consider supporting its development:

<a href="https://github.com/sponsors/eggspot">
  <img src="https://img.shields.io/badge/Sponsor_EggMapper-❤️-ea4aaa?style=for-the-badge&logo=github" alt="Sponsor EggMapper" />
</a>

Sponsorships help fund:
- Continuous performance optimization and benchmarking
- New feature development
- Bug fixes and maintenance
- Documentation and community support

## Contributing

We welcome contributions from the community! Here's how you can help:

- **Report bugs** — [Open an issue](https://github.com/eggspot/EggMapper/issues/new?template=bug_report.md)
- **Request features** — [Start a discussion](https://github.com/eggspot/EggMapper/discussions/new?category=ideas)
- **Submit code** — Fork, branch, and [open a pull request](https://github.com/eggspot/EggMapper/pulls)
- **Improve docs** — Edit files in the `docs/` folder (published to [eggspot.github.io/EggMapper](https://eggspot.github.io/EggMapper/))
- **Share benchmarks** — Run on your hardware and share results

### Development Setup

```bash
git clone https://github.com/eggspot/EggMapper.git
cd EggMapper
dotnet build --configuration Release
dotnet test --configuration Release
```

### Contribution Guidelines

1. **Fork** the repository and create a branch from `main`
2. **Write tests** for any new functionality
3. **Run all tests** — `dotnet test --configuration Release` must pass on all TFMs
4. **Run benchmarks** if changing core mapping code — `cd src/EggMapper.Benchmarks && dotnet run -c Release -f net10.0 -- --filter *`
5. **Open a PR** with a clear description of the change

All contributors are recognized in the GitHub Release notes automatically.

---

*Powered by [Eggspot](https://eggspot.app)*
