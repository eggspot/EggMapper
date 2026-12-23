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
> ⏱ **Last updated:** 2026-12-23 03:45 UTC
<!-- PERF_TIMESTAMP_END -->

All benchmarks run on BenchmarkDotNet with .NET 10. Ratio = time vs hand-written manual code (lower is better).

<!-- SUMMARY_TABLE_START -->
| Scenario | Manual | EggMapper | Mapster | AutoMapper | Mapperly* |
|----------|--------|-----------|---------|------------|-----------|
| **Flat (10 props)** | 16.61 ns | **28.02 ns (1.7×)** | 30.59 ns (1.8×) | 84.59 ns (5.1×) | 17.38 ns (1.1×) |
| **Flattening** | 20.71 ns | **31.06 ns (1.5×)** | 37.84 ns (1.8×) | 98.51 ns (4.8×) | 24.25 ns (1.2×) |
| **Deep (2 nested)** | 56.81 ns | **58.70 ns (1.0×)** | 72.17 ns (1.3×) | 129.81 ns (2.3×) | 53.21 ns (0.9×) |
| **Complex (nest+coll)** | 72.41 ns | **87.71 ns (1.2×)** | 97.21 ns (1.3×) | 161.43 ns (2.2×) | 76.09 ns (1.1×) |
| **Collection (100)** | 1.896 μs | **1.878 μs (1.0×)** | 1.931 μs (1.0×) | 2.562 μs (1.4×) | 2.029 μs (1.1×) |
| **Deep Coll (100)** | 5.959 μs | **4.657 μs (0.8×)** | 6.233 μs (1.1×) | 7.065 μs (1.2×) | 5.567 μs (0.9×) |
| **Large Coll (1000)** | 18.85 μs | **18.79 μs (1.0×)** | 19.71 μs (1.1×) | 23.03 μs (1.2×) | 19.37 μs (1.0×) |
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
| Manual               |  16.61 ns | 0.253 ns | 0.237 ns |  16.02 ns |  16.59 ns |  16.98 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper            |  28.02 ns | 0.256 ns | 0.239 ns |  27.59 ns |  28.05 ns |  28.39 ns |  1.69 |    0.03 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperTyped       |  22.87 ns | 0.312 ns | 0.291 ns |  22.22 ns |  22.87 ns |  23.44 ns |  1.38 |    0.03 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper           |  84.59 ns | 0.331 ns | 0.293 ns |  84.17 ns |  84.66 ns |  84.97 ns |  5.09 |    0.07 |    5 | 0.0048 |      80 B |        1.00 |
| Mapster              |  30.59 ns | 0.279 ns | 0.261 ns |  30.11 ns |  30.55 ns |  31.01 ns |  1.84 |    0.03 |    4 | 0.0048 |      80 B |        1.00 |
| MapperlyMap          |  17.38 ns | 0.210 ns | 0.196 ns |  17.04 ns |  17.45 ns |  17.60 ns |  1.05 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| AgileMapper          | 477.23 ns | 1.028 ns | 0.859 ns | 474.91 ns | 477.20 ns | 478.10 ns | 28.73 |    0.40 |    6 | 0.0200 |     344 B |        4.30 |
| EggMapperGenerator   |  17.18 ns | 0.409 ns | 0.437 ns |  16.53 ns |  17.10 ns |  17.95 ns |  1.03 |    0.03 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapperClassMapper |  17.43 ns | 0.167 ns | 0.157 ns |  17.18 ns |  17.45 ns |  17.67 ns |  1.05 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |

#### 🟡 Flattening

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  20.71 ns | 0.152 ns | 0.127 ns |  20.54 ns |  20.71 ns |  20.99 ns |  1.00 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |
| EggMap      |  31.06 ns | 0.288 ns | 0.255 ns |  30.60 ns |  31.00 ns |  31.62 ns |  1.50 |    0.01 |    3 | 0.0048 |      80 B |        1.00 |
| AutoMapper  |  98.51 ns | 0.232 ns | 0.194 ns |  98.04 ns |  98.54 ns |  98.74 ns |  4.76 |    0.03 |    5 | 0.0048 |      80 B |        1.00 |
| Mapster     |  37.84 ns | 0.650 ns | 0.608 ns |  36.65 ns |  37.91 ns |  38.98 ns |  1.83 |    0.03 |    4 | 0.0048 |      80 B |        1.00 |
| MapperlyMap |  24.25 ns | 0.411 ns | 0.384 ns |  23.74 ns |  24.13 ns |  24.99 ns |  1.17 |    0.02 |    2 | 0.0062 |     104 B |        1.30 |
| AgileMapper | 525.64 ns | 2.242 ns | 2.097 ns | 522.02 ns | 525.73 ns | 528.53 ns | 25.38 |    0.18 |    6 | 0.0200 |     344 B |        4.30 |

#### 🟣 Deep Mapping (2 nested objects)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  56.81 ns | 0.973 ns | 0.862 ns |  55.71 ns |  56.80 ns |  58.50 ns |  1.00 |    0.02 |    2 | 0.0162 |     272 B |        1.00 |
| EggMapper   |  58.70 ns | 0.942 ns | 0.835 ns |  56.77 ns |  58.67 ns |  59.94 ns |  1.03 |    0.02 |    2 | 0.0095 |     160 B |        0.59 |
| AutoMapper  | 129.81 ns | 1.291 ns | 1.208 ns | 127.01 ns | 129.66 ns | 131.55 ns |  2.29 |    0.04 |    4 | 0.0162 |     272 B |        1.00 |
| Mapster     |  72.17 ns | 1.396 ns | 1.166 ns |  69.56 ns |  72.54 ns |  73.34 ns |  1.27 |    0.03 |    3 | 0.0162 |     272 B |        1.00 |
| MapperlyMap |  53.21 ns | 1.054 ns | 1.762 ns |  49.57 ns |  53.12 ns |  57.15 ns |  0.94 |    0.03 |    1 | 0.0162 |     272 B |        1.00 |
| AgileMapper | 507.31 ns | 2.485 ns | 2.325 ns | 502.77 ns | 507.95 ns | 511.10 ns |  8.93 |    0.14 |    5 | 0.0248 |     424 B |        1.56 |

#### 🟢 Complex Mapping (nested + collection)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  72.41 ns | 0.760 ns | 0.593 ns |  71.44 ns |  72.38 ns |  73.67 ns |  1.00 |    0.01 |    1 | 0.0191 |     320 B |        1.00 |
| EggMapper   |  87.71 ns | 0.730 ns | 0.683 ns |  86.44 ns |  87.77 ns |  88.76 ns |  1.21 |    0.01 |    2 | 0.0153 |     256 B |        0.80 |
| AutoMapper  | 161.43 ns | 2.288 ns | 2.140 ns | 156.31 ns | 161.33 ns | 164.21 ns |  2.23 |    0.03 |    4 | 0.0196 |     328 B |        1.02 |
| Mapster     |  97.21 ns | 1.941 ns | 3.134 ns |  89.97 ns |  98.00 ns | 102.38 ns |  1.34 |    0.04 |    3 | 0.0191 |     320 B |        1.00 |
| MapperlyMap |  76.09 ns | 1.565 ns | 2.390 ns |  71.75 ns |  76.07 ns |  80.59 ns |  1.05 |    0.03 |    1 | 0.0191 |     320 B |        1.00 |
| AgileMapper | 571.44 ns | 4.842 ns | 4.529 ns | 563.08 ns | 570.81 ns | 579.77 ns |  7.89 |    0.09 |    5 | 0.0315 |     528 B |        1.65 |

#### 🟠 Collection (100 items)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 1.896 μs | 0.0378 μs | 0.0530 μs | 1.785 μs | 1.902 μs | 1.972 μs |  1.00 |    0.04 |    1 | 0.5264 | 0.0153 |   8.65 KB |        1.00 |
| EggMapper   | 1.878 μs | 0.0363 μs | 0.0508 μs | 1.765 μs | 1.885 μs | 1.961 μs |  0.99 |    0.04 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| AutoMapper  | 2.562 μs | 0.0487 μs | 0.0455 μs | 2.480 μs | 2.570 μs | 2.632 μs |  1.35 |    0.04 |    2 | 0.6065 | 0.0191 |   9.95 KB |        1.15 |
| Mapster     | 1.931 μs | 0.0381 μs | 0.0423 μs | 1.870 μs | 1.937 μs | 2.014 μs |  1.02 |    0.04 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| MapperlyMap | 2.029 μs | 0.0272 μs | 0.0254 μs | 1.981 μs | 2.024 μs | 2.067 μs |  1.07 |    0.03 |    1 | 0.5264 | 0.0153 |   8.65 KB |        1.00 |
| AgileMapper | 2.664 μs | 0.0526 μs | 0.0517 μs | 2.545 μs | 2.669 μs | 2.735 μs |  1.41 |    0.05 |    2 | 0.5417 | 0.0153 |   8.91 KB |        1.03 |

#### 🔴 Deep Collection (100 items, nested)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 5.959 μs | 0.1172 μs | 0.1643 μs | 5.650 μs | 5.963 μs | 6.294 μs |  1.00 |    0.04 |    2 | 1.6708 | 0.0916 |   27.4 KB |        1.00 |
| EggMapper   | 4.657 μs | 0.0914 μs | 0.0939 μs | 4.450 μs | 4.666 μs | 4.761 μs |  0.78 |    0.03 |    1 | 1.0071 | 0.0534 |  16.46 KB |        0.60 |
| AutoMapper  | 7.065 μs | 0.1382 μs | 0.1748 μs | 6.724 μs | 7.081 μs | 7.426 μs |  1.19 |    0.04 |    3 | 1.7548 | 0.1068 |   28.7 KB |        1.05 |
| Mapster     | 6.233 μs | 0.1196 μs | 0.1060 μs | 6.000 μs | 6.262 μs | 6.378 μs |  1.05 |    0.03 |    2 | 1.6708 | 0.0916 |   27.4 KB |        1.00 |
| MapperlyMap | 5.567 μs | 0.1042 μs | 0.1115 μs | 5.377 μs | 5.562 μs | 5.800 μs |  0.93 |    0.03 |    2 | 1.6785 | 0.0992 |  27.42 KB |        1.00 |
| AgileMapper | 5.648 μs | 0.0913 μs | 0.0854 μs | 5.492 μs | 5.628 μs | 5.752 μs |  0.95 |    0.03 |    2 | 1.0223 | 0.0610 |  16.72 KB |        0.61 |

#### ⚫ Large Collection (1,000 items)

| Method      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 18.85 μs | 0.312 μs | 0.292 μs | 18.25 μs | 18.94 μs | 19.22 μs |  1.00 |    0.02 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| EggMapper   | 18.79 μs | 0.356 μs | 0.365 μs | 18.23 μs | 18.82 μs | 19.42 μs |  1.00 |    0.02 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| AutoMapper  | 23.03 μs | 0.454 μs | 0.784 μs | 21.08 μs | 23.05 μs | 24.19 μs |  1.22 |    0.05 |    3 | 5.7678 | 1.4343 |  94.34 KB |        1.10 |
| Mapster     | 19.71 μs | 0.384 μs | 0.442 μs | 18.83 μs | 19.64 μs | 20.37 μs |  1.05 |    0.03 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| MapperlyMap | 19.37 μs | 0.376 μs | 0.585 μs | 18.16 μs | 19.43 μs | 20.40 μs |  1.03 |    0.03 |    1 | 5.2490 | 1.2817 |  86.02 KB |        1.00 |
| AgileMapper | 21.04 μs | 0.342 μs | 0.303 μs | 20.43 μs | 21.07 μs | 21.55 μs |  1.12 |    0.02 |    2 | 5.2795 | 1.3123 |  86.25 KB |        1.00 |

#### 🔷 Map Into Existing Object

| Method         | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Allocated | Alloc Ratio |
|--------------- |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|----------:|------------:|
| Manual         | 10.83 ns | 0.009 ns | 0.007 ns | 10.82 ns | 10.83 ns | 10.85 ns |  1.00 |    0.00 |    1 |         - |          NA |
| EggMapper      | 23.12 ns | 0.102 ns | 0.090 ns | 22.91 ns | 23.15 ns | 23.22 ns |  2.14 |    0.01 |    4 |         - |          NA |
| EggMapperTyped | 16.70 ns | 0.182 ns | 0.170 ns | 16.27 ns | 16.76 ns | 16.86 ns |  1.54 |    0.02 |    2 |         - |          NA |
| AutoMapper     | 77.11 ns | 0.154 ns | 0.136 ns | 76.90 ns | 77.07 ns | 77.34 ns |  7.12 |    0.01 |    5 |         - |          NA |
| Mapster        | 21.20 ns | 0.041 ns | 0.036 ns | 21.17 ns | 21.19 ns | 21.28 ns |  1.96 |    0.00 |    3 |         - |          NA |

#### 🔶 Map<TDest>(object) (AutoMapper-style call)

| Method                      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|---------------------------- |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual                      | 16.32 ns | 0.268 ns | 0.250 ns | 15.73 ns | 16.34 ns | 16.74 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper                   | 35.97 ns | 0.322 ns | 0.285 ns | 35.57 ns | 35.95 ns | 36.51 ns |  2.20 |    0.04 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper                  | 84.23 ns | 0.152 ns | 0.135 ns | 84.02 ns | 84.23 ns | 84.47 ns |  5.16 |    0.08 |    4 | 0.0048 |      80 B |        1.00 |
| EggMapperDerivedSource      | 36.34 ns | 0.462 ns | 0.432 ns | 35.28 ns | 36.40 ns | 36.89 ns |  2.23 |    0.04 |    2 | 0.0048 |      80 B |        1.00 |
| EggMapperAlternatingSources | 42.17 ns | 0.830 ns | 0.888 ns | 40.51 ns | 42.28 ns | 43.69 ns |  2.58 |    0.07 |    3 | 0.0048 |      80 B |        1.00 |

#### ⚪ Startup / Config

| Method            | Mean       | Error     | StdDev    | Min        | Median     | Max        | Ratio  | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------------ |-----------:|----------:|----------:|-----------:|-----------:|-----------:|-------:|--------:|-----:|-------:|-------:|----------:|------------:|
| EggMapperStartup  |   1.408 μs | 0.0270 μs | 0.0311 μs |   1.342 μs |   1.404 μs |   1.470 μs |   1.00 |    0.03 |    1 | 0.4635 | 0.0114 |    7.6 KB |        1.00 |
| AutoMapperStartup | 447.306 μs | 2.8484 μs | 2.5250 μs | 441.347 μs | 448.018 μs | 451.318 μs | 317.76 |    7.07 |    3 | 5.8594 |      - | 106.37 KB |       13.99 |
| MapsterStartup    |   2.606 μs | 0.0514 μs | 0.0830 μs |   2.482 μs |   2.594 μs |   2.802 μs |   1.85 |    0.07 |    2 | 0.7019 | 0.0267 |  11.51 KB |        1.51 |

#### ⚪ Cold Start (Config + First Map per Type Pair)

| Method     | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0    | Gen1    | Allocated | Alloc Ratio |
|----------- |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|--------:|--------:|----------:|------------:|
| EggMapper  | 1.438 ms | 0.0121 ms | 0.0107 ms | 1.427 ms | 1.434 ms | 1.463 ms |  1.00 |    0.01 |    1 |  3.9063 |       - |  87.14 KB |        1.00 |
| AutoMapper | 4.642 ms | 0.0752 ms | 0.0805 ms | 4.520 ms | 4.645 ms | 4.797 ms |  3.23 |    0.06 |    3 | 15.6250 |  7.8125 | 327.25 KB |        3.76 |
| Mapster    | 2.535 ms | 0.0239 ms | 0.0212 ms | 2.508 ms | 2.536 ms | 2.570 ms |  1.76 |    0.02 |    2 | 46.8750 | 15.6250 | 766.38 KB |        8.79 |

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
- ✅ Null source collection → empty destination collection (set `cfg.AllowNullCollections = true` to keep null)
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
