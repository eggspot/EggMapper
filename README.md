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
> ⏱ **Last updated:** 2026-12-31 03:39 UTC
<!-- PERF_TIMESTAMP_END -->

All benchmarks run on BenchmarkDotNet with .NET 10. Ratio = time vs hand-written manual code (lower is better).

<!-- SUMMARY_TABLE_START -->
| Scenario | Manual | EggMapper | Mapster | AutoMapper | Mapperly* |
|----------|--------|-----------|---------|------------|-----------|
| **Flat (10 props)** | 13.52 ns | **22.39 ns (1.7×)** | 27.18 ns (2.0×) | 55.34 ns (4.1×) | 14.60 ns (1.1×) |
| **Flattening** | 17.46 ns | **28.21 ns (1.6×)** | 38.03 ns (2.2×) | 62.86 ns (3.6×) | 22.42 ns (1.3×) |
| **Deep (2 nested)** | 52.86 ns | **49.27 ns (0.9×)** | 65.47 ns (1.2×) | 97.53 ns (1.9×) | 46.75 ns (0.9×) |
| **Complex (nest+coll)** | 70.25 ns | **88.55 ns (1.3×)** | 87.75 ns (1.2×) | 123.92 ns (1.8×) | 68.81 ns (1.0×) |
| **Collection (100)** | 1.670 μs | **1.631 μs (1.0×)** | 1.614 μs (1.0×) | 2.142 μs (1.3×) | 1.663 μs (1.0×) |
| **Deep Coll (100)** | 4.742 μs | **3.892 μs (0.8×)** | 5.363 μs (1.1×) | 6.184 μs (1.3×) | 4.855 μs (1.0×) |
| **Large Coll (1000)** | 13.92 μs | **13.83 μs (1.0×)** | 14.89 μs (1.1×) | 17.98 μs (1.3×) | 16.44 μs (1.2×) |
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
| Manual               |  13.52 ns | 0.227 ns | 0.212 ns |  13.11 ns |  13.52 ns |  13.87 ns |  1.00 |    0.02 |    1 | 0.0010 |      80 B |        1.00 |
| EggMapper            |  22.39 ns | 0.448 ns | 0.419 ns |  21.73 ns |  22.36 ns |  23.25 ns |  1.66 |    0.04 |    3 | 0.0010 |      80 B |        1.00 |
| EggMapperTyped       |  17.21 ns | 0.427 ns | 0.570 ns |  16.15 ns |  17.22 ns |  18.32 ns |  1.27 |    0.05 |    2 | 0.0010 |      80 B |        1.00 |
| AutoMapper           |  55.34 ns | 0.650 ns | 0.576 ns |  54.17 ns |  55.31 ns |  56.62 ns |  4.10 |    0.07 |    5 | 0.0010 |      80 B |        1.00 |
| Mapster              |  27.18 ns | 0.520 ns | 0.486 ns |  25.85 ns |  27.34 ns |  27.86 ns |  2.01 |    0.05 |    4 | 0.0010 |      80 B |        1.00 |
| MapperlyMap          |  14.60 ns | 0.369 ns | 0.362 ns |  14.01 ns |  14.62 ns |  15.25 ns |  1.08 |    0.03 |    1 | 0.0010 |      80 B |        1.00 |
| AgileMapper          | 295.85 ns | 3.813 ns | 3.380 ns | 289.59 ns | 295.69 ns | 301.24 ns | 21.89 |    0.41 |    6 | 0.0038 |     344 B |        4.30 |
| EggMapperGenerator   |  13.93 ns | 0.358 ns | 0.490 ns |  13.19 ns |  13.92 ns |  15.31 ns |  1.03 |    0.04 |    1 | 0.0010 |      80 B |        1.00 |
| EggMapperClassMapper |  14.37 ns | 0.310 ns | 0.332 ns |  13.86 ns |  14.36 ns |  15.02 ns |  1.06 |    0.03 |    1 | 0.0010 |      80 B |        1.00 |

#### 🟡 Flattening

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  17.46 ns | 0.404 ns | 0.358 ns |  16.86 ns |  17.45 ns |  18.08 ns |  1.00 |    0.03 |    1 | 0.0010 |      80 B |        1.00 |
| EggMap      |  28.21 ns | 0.554 ns | 0.592 ns |  27.09 ns |  28.25 ns |  29.10 ns |  1.62 |    0.05 |    3 | 0.0010 |      80 B |        1.00 |
| AutoMapper  |  62.86 ns | 1.226 ns | 1.147 ns |  61.07 ns |  62.96 ns |  64.48 ns |  3.60 |    0.10 |    5 | 0.0010 |      80 B |        1.00 |
| Mapster     |  38.03 ns | 0.501 ns | 0.468 ns |  37.37 ns |  38.10 ns |  39.05 ns |  2.18 |    0.05 |    4 | 0.0010 |      80 B |        1.00 |
| MapperlyMap |  22.42 ns | 0.304 ns | 0.269 ns |  21.82 ns |  22.38 ns |  22.95 ns |  1.28 |    0.03 |    2 | 0.0012 |     104 B |        1.30 |
| AgileMapper | 275.15 ns | 3.024 ns | 2.525 ns | 271.33 ns | 274.56 ns | 280.78 ns | 15.76 |    0.34 |    6 | 0.0038 |     344 B |        4.30 |

#### 🟣 Deep Mapping (2 nested objects)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  52.86 ns | 1.120 ns | 0.993 ns |  51.47 ns |  52.66 ns |  55.29 ns |  1.00 |    0.03 |    3 | 0.0032 |     272 B |        1.00 |
| EggMapper   |  49.27 ns | 0.955 ns | 0.938 ns |  47.65 ns |  49.05 ns |  50.72 ns |  0.93 |    0.02 |    2 | 0.0019 |     160 B |        0.59 |
| AutoMapper  |  97.53 ns | 1.896 ns | 2.183 ns |  94.97 ns |  97.00 ns | 102.94 ns |  1.85 |    0.05 |    5 | 0.0032 |     272 B |        1.00 |
| Mapster     |  65.47 ns | 0.758 ns | 0.709 ns |  64.61 ns |  65.27 ns |  66.88 ns |  1.24 |    0.03 |    4 | 0.0032 |     272 B |        1.00 |
| MapperlyMap |  46.75 ns | 0.771 ns | 0.683 ns |  45.79 ns |  46.74 ns |  47.90 ns |  0.88 |    0.02 |    1 | 0.0032 |     272 B |        1.00 |
| AgileMapper | 306.05 ns | 5.828 ns | 5.724 ns | 294.92 ns | 306.71 ns | 316.03 ns |  5.79 |    0.15 |    6 | 0.0048 |     424 B |        1.56 |

#### 🟢 Complex Mapping (nested + collection)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  70.25 ns | 1.486 ns | 1.879 ns |  66.92 ns |  69.62 ns |  73.50 ns |  1.00 |    0.04 |    1 | 0.0038 |     320 B |        1.00 |
| EggMapper   |  88.55 ns | 1.700 ns | 2.087 ns |  85.00 ns |  88.63 ns |  92.15 ns |  1.26 |    0.04 |    2 | 0.0030 |     256 B |        0.80 |
| AutoMapper  | 123.92 ns | 2.050 ns | 1.918 ns | 120.87 ns | 124.18 ns | 128.25 ns |  1.77 |    0.05 |    3 | 0.0038 |     328 B |        1.02 |
| Mapster     |  87.75 ns | 1.677 ns | 1.569 ns |  85.72 ns |  87.32 ns |  90.66 ns |  1.25 |    0.04 |    2 | 0.0038 |     320 B |        1.00 |
| MapperlyMap |  68.81 ns | 0.940 ns | 0.879 ns |  66.73 ns |  69.07 ns |  69.98 ns |  0.98 |    0.03 |    1 | 0.0038 |     320 B |        1.00 |
| AgileMapper | 340.15 ns | 6.411 ns | 6.584 ns | 327.87 ns | 339.06 ns | 352.74 ns |  4.85 |    0.16 |    4 | 0.0062 |     528 B |        1.65 |

#### 🟠 Collection (100 items)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 1.670 μs | 0.0236 μs | 0.0197 μs | 1.643 μs | 1.667 μs | 1.716 μs |  1.00 |    0.02 |    1 | 0.1049 | 0.0019 |   8.65 KB |        1.00 |
| EggMapper   | 1.631 μs | 0.0149 μs | 0.0133 μs | 1.612 μs | 1.629 μs | 1.654 μs |  0.98 |    0.01 |    1 | 0.1049 | 0.0019 |   8.65 KB |        1.00 |
| AutoMapper  | 2.142 μs | 0.0364 μs | 0.0341 μs | 2.075 μs | 2.141 μs | 2.217 μs |  1.28 |    0.02 |    2 | 0.1183 | 0.0038 |   9.95 KB |        1.15 |
| Mapster     | 1.614 μs | 0.0264 μs | 0.0247 μs | 1.563 μs | 1.617 μs | 1.651 μs |  0.97 |    0.02 |    1 | 0.1049 | 0.0019 |   8.65 KB |        1.00 |
| MapperlyMap | 1.663 μs | 0.0333 μs | 0.0396 μs | 1.597 μs | 1.662 μs | 1.735 μs |  1.00 |    0.03 |    1 | 0.1049 | 0.0019 |   8.65 KB |        1.00 |
| AgileMapper | 2.106 μs | 0.0417 μs | 0.0496 μs | 2.022 μs | 2.094 μs | 2.201 μs |  1.26 |    0.03 |    2 | 0.1068 |      - |   8.91 KB |        1.03 |

#### 🔴 Deep Collection (100 items, nested)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 4.742 μs | 0.0515 μs | 0.0481 μs | 4.639 μs | 4.748 μs | 4.808 μs |  1.00 |    0.01 |    2 | 0.3281 | 0.0153 |   27.4 KB |        1.00 |
| EggMapper   | 3.892 μs | 0.0761 μs | 0.0990 μs | 3.727 μs | 3.872 μs | 4.097 μs |  0.82 |    0.02 |    1 | 0.1984 | 0.0076 |  16.46 KB |        0.60 |
| AutoMapper  | 6.184 μs | 0.0975 μs | 0.0912 μs | 6.029 μs | 6.171 μs | 6.328 μs |  1.30 |    0.02 |    4 | 0.3510 | 0.0153 |   28.7 KB |        1.05 |
| Mapster     | 5.363 μs | 0.0806 μs | 0.0754 μs | 5.244 μs | 5.353 μs | 5.470 μs |  1.13 |    0.02 |    3 | 0.3281 | 0.0153 |   27.4 KB |        1.00 |
| MapperlyMap | 4.855 μs | 0.0936 μs | 0.0876 μs | 4.740 μs | 4.819 μs | 5.056 μs |  1.02 |    0.02 |    2 | 0.3357 | 0.0153 |  27.42 KB |        1.00 |
| AgileMapper | 4.627 μs | 0.0764 μs | 0.0751 μs | 4.508 μs | 4.623 μs | 4.740 μs |  0.98 |    0.02 |    2 | 0.1984 | 0.0076 |  16.72 KB |        0.61 |

#### ⚫ Large Collection (1,000 items)

| Method      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 13.92 μs | 0.165 μs | 0.155 μs | 13.68 μs | 13.90 μs | 14.28 μs |  1.00 |    0.02 |    1 | 1.0376 | 0.2594 |  85.99 KB |        1.00 |
| EggMapper   | 13.83 μs | 0.158 μs | 0.148 μs | 13.61 μs | 13.82 μs | 14.09 μs |  0.99 |    0.01 |    1 | 1.0376 | 0.2594 |  85.99 KB |        1.00 |
| AutoMapper  | 17.98 μs | 0.220 μs | 0.206 μs | 17.61 μs | 18.05 μs | 18.30 μs |  1.29 |    0.02 |    4 | 1.1292 | 0.2747 |  94.34 KB |        1.10 |
| Mapster     | 14.89 μs | 0.205 μs | 0.192 μs | 14.68 μs | 14.84 μs | 15.31 μs |  1.07 |    0.02 |    2 | 1.0376 | 0.2594 |  85.99 KB |        1.00 |
| MapperlyMap | 16.44 μs | 0.324 μs | 0.360 μs | 16.01 μs | 16.36 μs | 17.34 μs |  1.18 |    0.03 |    3 | 1.0376 | 0.2441 |  86.02 KB |        1.00 |
| AgileMapper | 16.74 μs | 0.282 μs | 0.264 μs | 16.43 μs | 16.64 μs | 17.25 μs |  1.20 |    0.02 |    3 | 1.0376 | 0.2441 |  86.25 KB |        1.00 |

#### 🔷 Map Into Existing Object

| Method         | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Allocated | Alloc Ratio |
|--------------- |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|----------:|------------:|
| Manual         | 11.14 ns | 0.169 ns | 0.158 ns | 10.87 ns | 11.14 ns | 11.43 ns |  1.00 |    0.02 |    1 |         - |          NA |
| EggMapper      | 19.66 ns | 0.476 ns | 0.467 ns | 19.03 ns | 19.59 ns | 20.60 ns |  1.76 |    0.05 |    3 |         - |          NA |
| EggMapperTyped | 14.54 ns | 0.337 ns | 0.315 ns | 14.02 ns | 14.58 ns | 15.16 ns |  1.31 |    0.03 |    2 |         - |          NA |
| AutoMapper     | 46.58 ns | 0.578 ns | 0.513 ns | 45.61 ns | 46.62 ns | 47.52 ns |  4.18 |    0.07 |    5 |         - |          NA |
| Mapster        | 23.65 ns | 0.462 ns | 0.432 ns | 22.87 ns | 23.68 ns | 24.42 ns |  2.12 |    0.05 |    4 |         - |          NA |

#### 🔶 Map<TDest>(object) (AutoMapper-style call)

| Method                      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|---------------------------- |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual                      | 16.11 ns | 0.400 ns | 0.700 ns | 15.05 ns | 16.05 ns | 17.65 ns |  1.00 |    0.06 |    1 | 0.0010 |      80 B |        1.00 |
| EggMapper                   | 24.99 ns | 0.566 ns | 0.812 ns | 23.67 ns | 25.06 ns | 27.03 ns |  1.55 |    0.08 |    2 | 0.0010 |      80 B |        1.00 |
| AutoMapper                  | 53.33 ns | 0.679 ns | 0.602 ns | 52.14 ns | 53.34 ns | 54.40 ns |  3.32 |    0.14 |    3 | 0.0010 |      80 B |        1.00 |
| EggMapperDerivedSource      | 23.73 ns | 0.554 ns | 0.616 ns | 22.76 ns | 23.59 ns | 25.25 ns |  1.48 |    0.07 |    2 | 0.0010 |      80 B |        1.00 |
| EggMapperAlternatingSources | 26.24 ns | 0.578 ns | 0.594 ns | 25.29 ns | 26.51 ns | 27.46 ns |  1.63 |    0.08 |    2 | 0.0010 |      80 B |        1.00 |

#### ⚪ Startup / Config

| Method            | Mean       | Error     | StdDev    | Min        | Median     | Max        | Ratio  | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------------ |-----------:|----------:|----------:|-----------:|-----------:|-----------:|-------:|--------:|-----:|-------:|-------:|----------:|------------:|
| EggMapperStartup  |   1.229 μs | 0.0238 μs | 0.0265 μs |   1.191 μs |   1.221 μs |   1.295 μs |   1.00 |    0.03 |    1 | 0.0935 | 0.0019 |   7.65 KB |        1.00 |
| AutoMapperStartup | 333.659 μs | 6.5258 μs | 6.4092 μs | 320.854 μs | 334.428 μs | 345.704 μs | 271.65 |    7.57 |    3 |      - |      - | 106.04 KB |       13.86 |
| MapsterStartup    |   2.377 μs | 0.0413 μs | 0.0386 μs |   2.288 μs |   2.381 μs |   2.452 μs |   1.94 |    0.05 |    2 | 0.1373 | 0.0038 |  11.51 KB |        1.50 |

#### ⚪ Cold Start (Config + First Map per Type Pair)

| Method     | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|----------- |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|----------:|------------:|
| EggMapper  | 1.434 ms | 0.0205 ms | 0.0160 ms | 1.394 ms | 1.435 ms | 1.454 ms |  1.00 |    0.02 |    1 |      - |  87.21 KB |        1.00 |
| AutoMapper | 4.547 ms | 0.0640 ms | 0.0598 ms | 4.444 ms | 4.566 ms | 4.657 ms |  3.17 |    0.05 |    3 |      - | 327.25 KB |        3.75 |
| Mapster    | 2.470 ms | 0.0413 ms | 0.0386 ms | 2.414 ms | 2.469 ms | 2.547 ms |  1.72 |    0.03 |    2 | 7.8125 | 763.46 KB |        8.75 |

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
