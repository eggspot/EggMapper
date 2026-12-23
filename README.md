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
> ⏱ **Last updated:** 2026-12-23 03:57 UTC
<!-- PERF_TIMESTAMP_END -->

All benchmarks run on BenchmarkDotNet with .NET 10. Ratio = time vs hand-written manual code (lower is better).

<!-- SUMMARY_TABLE_START -->
| Scenario | Manual | EggMapper | Mapster | AutoMapper | Mapperly* |
|----------|--------|-----------|---------|------------|-----------|
| **Flat (10 props)** | 9.020 ns | **12.966 ns (1.4×)** | 13.882 ns (1.5×) | 35.485 ns (3.9×) | 9.520 ns (1.1×) |
| **Flattening** | 12.01 ns | **17.47 ns (1.4×)** | 19.68 ns (1.6×) | 37.09 ns (3.1×) | 14.88 ns (1.2×) |
| **Deep (2 nested)** | 34.05 ns | **29.46 ns (0.9×)** | 39.02 ns (1.1×) | 56.66 ns (1.7×) | 30.60 ns (0.9×) |
| **Complex (nest+coll)** | 45.03 ns | **49.10 ns (1.1×)** | 54.20 ns (1.2×) | 75.70 ns (1.7×) | 44.71 ns (1.0×) |
| **Collection (100)** | 1.093 μs | **1.057 μs (1.0×)** | 1.054 μs (1.0×) | 1.424 μs (1.3×) | 1.129 μs (1.0×) |
| **Deep Coll (100)** | 3.280 μs | **2.709 μs (0.8×)** | 3.664 μs (1.1×) | 4.050 μs (1.2×) | 3.309 μs (1.0×) |
| **Large Coll (1000)** | 10.97 μs | **10.57 μs (1.0×)** | 11.24 μs (1.0×) | 13.20 μs (1.2×) | 11.60 μs (1.1×) |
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

| Method               | Mean       | Error     | StdDev    | Min        | Median     | Max        | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|--------------------- |-----------:|----------:|----------:|-----------:|-----------:|-----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual               |   9.020 ns | 0.1564 ns | 0.1463 ns |   8.787 ns |   9.002 ns |   9.341 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper            |  12.966 ns | 0.1657 ns | 0.1550 ns |  12.720 ns |  12.926 ns |  13.197 ns |  1.44 |    0.03 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperTyped       |  10.067 ns | 0.1753 ns | 0.1554 ns |   9.838 ns |  10.063 ns |  10.352 ns |  1.12 |    0.02 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper           |  35.485 ns | 0.4628 ns | 0.4103 ns |  34.944 ns |  35.327 ns |  36.363 ns |  3.93 |    0.08 |    5 | 0.0048 |      80 B |        1.00 |
| Mapster              |  13.882 ns | 0.3173 ns | 0.3527 ns |  13.445 ns |  13.787 ns |  14.630 ns |  1.54 |    0.05 |    4 | 0.0048 |      80 B |        1.00 |
| MapperlyMap          |   9.520 ns | 0.1405 ns | 0.1315 ns |   9.323 ns |   9.504 ns |   9.809 ns |  1.06 |    0.02 |    2 | 0.0048 |      80 B |        1.00 |
| AgileMapper          | 161.938 ns | 1.7877 ns | 1.5847 ns | 158.683 ns | 162.183 ns | 164.938 ns | 17.96 |    0.33 |    6 | 0.0205 |     344 B |        4.30 |
| EggMapperGenerator   |   9.646 ns | 0.2038 ns | 0.1807 ns |   9.399 ns |   9.645 ns |   9.934 ns |  1.07 |    0.03 |    2 | 0.0048 |      80 B |        1.00 |
| EggMapperClassMapper |   9.504 ns | 0.0750 ns | 0.0702 ns |   9.402 ns |   9.488 ns |   9.620 ns |  1.05 |    0.02 |    2 | 0.0048 |      80 B |        1.00 |

#### 🟡 Flattening

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  12.01 ns | 0.133 ns | 0.111 ns |  11.81 ns |  12.01 ns |  12.21 ns |  1.00 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |
| EggMap      |  17.47 ns | 0.341 ns | 0.302 ns |  17.15 ns |  17.42 ns |  18.27 ns |  1.45 |    0.03 |    3 | 0.0048 |      80 B |        1.00 |
| AutoMapper  |  37.09 ns | 0.426 ns | 0.356 ns |  36.52 ns |  36.98 ns |  37.87 ns |  3.09 |    0.04 |    5 | 0.0048 |      80 B |        1.00 |
| Mapster     |  19.68 ns | 0.136 ns | 0.113 ns |  19.43 ns |  19.66 ns |  19.84 ns |  1.64 |    0.02 |    4 | 0.0048 |      80 B |        1.00 |
| MapperlyMap |  14.88 ns | 0.141 ns | 0.132 ns |  14.69 ns |  14.89 ns |  15.08 ns |  1.24 |    0.02 |    2 | 0.0062 |     104 B |        1.30 |
| AgileMapper | 181.19 ns | 2.338 ns | 2.072 ns | 178.23 ns | 180.87 ns | 185.80 ns | 15.09 |    0.21 |    6 | 0.0205 |     344 B |        4.30 |

#### 🟣 Deep Mapping (2 nested objects)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  34.05 ns | 0.186 ns | 0.156 ns |  33.74 ns |  34.07 ns |  34.22 ns |  1.00 |    0.01 |    2 | 0.0162 |     272 B |        1.00 |
| EggMapper   |  29.46 ns | 0.367 ns | 0.343 ns |  28.98 ns |  29.46 ns |  30.23 ns |  0.87 |    0.01 |    1 | 0.0095 |     160 B |        0.59 |
| AutoMapper  |  56.66 ns | 0.592 ns | 0.525 ns |  55.78 ns |  56.62 ns |  57.76 ns |  1.66 |    0.02 |    4 | 0.0162 |     272 B |        1.00 |
| Mapster     |  39.02 ns | 0.390 ns | 0.346 ns |  38.48 ns |  38.97 ns |  39.56 ns |  1.15 |    0.01 |    3 | 0.0162 |     272 B |        1.00 |
| MapperlyMap |  30.60 ns | 0.325 ns | 0.304 ns |  30.16 ns |  30.54 ns |  31.16 ns |  0.90 |    0.01 |    1 | 0.0162 |     272 B |        1.00 |
| AgileMapper | 172.54 ns | 1.526 ns | 1.353 ns | 171.20 ns | 171.91 ns | 175.57 ns |  5.07 |    0.04 |    5 | 0.0253 |     424 B |        1.56 |

#### 🟢 Complex Mapping (nested + collection)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  45.03 ns | 0.948 ns | 1.198 ns |  43.32 ns |  44.97 ns |  47.79 ns |  1.00 |    0.04 |    1 | 0.0191 |     320 B |        1.00 |
| EggMapper   |  49.10 ns | 0.701 ns | 0.585 ns |  48.18 ns |  49.10 ns |  50.11 ns |  1.09 |    0.03 |    2 | 0.0153 |     256 B |        0.80 |
| AutoMapper  |  75.70 ns | 0.592 ns | 0.462 ns |  74.83 ns |  75.75 ns |  76.32 ns |  1.68 |    0.04 |    4 | 0.0196 |     328 B |        1.02 |
| Mapster     |  54.20 ns | 0.499 ns | 0.467 ns |  53.50 ns |  54.20 ns |  54.87 ns |  1.20 |    0.03 |    3 | 0.0191 |     320 B |        1.00 |
| MapperlyMap |  44.71 ns | 0.514 ns | 0.456 ns |  44.00 ns |  44.61 ns |  45.48 ns |  0.99 |    0.03 |    1 | 0.0191 |     320 B |        1.00 |
| AgileMapper | 195.47 ns | 1.750 ns | 1.461 ns | 193.48 ns | 195.03 ns | 197.77 ns |  4.34 |    0.12 |    5 | 0.0315 |     528 B |        1.65 |

#### 🟠 Collection (100 items)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 1.093 μs | 0.0132 μs | 0.0110 μs | 1.072 μs | 1.094 μs | 1.115 μs |  1.00 |    0.01 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| EggMapper   | 1.057 μs | 0.0063 μs | 0.0059 μs | 1.048 μs | 1.055 μs | 1.069 μs |  0.97 |    0.01 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| AutoMapper  | 1.424 μs | 0.0141 μs | 0.0132 μs | 1.396 μs | 1.423 μs | 1.446 μs |  1.30 |    0.02 |    2 | 0.6084 | 0.0191 |   9.95 KB |        1.15 |
| Mapster     | 1.054 μs | 0.0124 μs | 0.0097 μs | 1.040 μs | 1.055 μs | 1.066 μs |  0.96 |    0.01 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| MapperlyMap | 1.129 μs | 0.0137 μs | 0.0121 μs | 1.111 μs | 1.131 μs | 1.146 μs |  1.03 |    0.01 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| AgileMapper | 1.403 μs | 0.0278 μs | 0.0320 μs | 1.362 μs | 1.395 μs | 1.468 μs |  1.28 |    0.03 |    2 | 0.5436 | 0.0172 |   8.91 KB |        1.03 |

#### 🔴 Deep Collection (100 items, nested)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 3.280 μs | 0.0219 μs | 0.0205 μs | 3.238 μs | 3.282 μs | 3.308 μs |  1.00 |    0.01 |    2 | 1.6747 | 0.0992 |   27.4 KB |        1.00 |
| EggMapper   | 2.709 μs | 0.0196 μs | 0.0174 μs | 2.676 μs | 2.706 μs | 2.748 μs |  0.83 |    0.01 |    1 | 1.0071 | 0.0572 |  16.46 KB |        0.60 |
| AutoMapper  | 4.050 μs | 0.0760 μs | 0.0711 μs | 3.948 μs | 4.046 μs | 4.189 μs |  1.23 |    0.02 |    4 | 1.7548 | 0.1068 |   28.7 KB |        1.05 |
| Mapster     | 3.664 μs | 0.0363 μs | 0.0322 μs | 3.597 μs | 3.667 μs | 3.711 μs |  1.12 |    0.01 |    3 | 1.6747 | 0.0992 |   27.4 KB |        1.00 |
| MapperlyMap | 3.309 μs | 0.0619 μs | 0.0548 μs | 3.250 μs | 3.296 μs | 3.422 μs |  1.01 |    0.02 |    2 | 1.6785 | 0.0992 |  27.42 KB |        1.00 |
| AgileMapper | 3.174 μs | 0.0619 μs | 0.0761 μs | 2.975 μs | 3.171 μs | 3.303 μs |  0.97 |    0.02 |    2 | 1.0223 | 0.0610 |  16.72 KB |        0.61 |

#### ⚫ Large Collection (1,000 items)

| Method      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 10.97 μs | 0.212 μs | 0.310 μs | 10.54 μs | 10.91 μs | 11.74 μs |  1.00 |    0.04 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| EggMapper   | 10.57 μs | 0.203 μs | 0.242 μs | 10.25 μs | 10.51 μs | 11.02 μs |  0.96 |    0.03 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| AutoMapper  | 13.20 μs | 0.254 μs | 0.312 μs | 12.70 μs | 13.25 μs | 13.65 μs |  1.20 |    0.04 |    2 | 5.7678 | 1.4343 |  94.34 KB |        1.10 |
| Mapster     | 11.24 μs | 0.223 μs | 0.327 μs | 10.66 μs | 11.17 μs | 11.89 μs |  1.03 |    0.04 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| MapperlyMap | 11.60 μs | 0.201 μs | 0.188 μs | 11.36 μs | 11.58 μs | 12.05 μs |  1.06 |    0.03 |    1 | 5.2643 | 1.3123 |  86.02 KB |        1.00 |
| AgileMapper | 12.21 μs | 0.233 μs | 0.334 μs | 11.62 μs | 12.23 μs | 12.97 μs |  1.11 |    0.04 |    1 | 5.2795 | 1.3123 |  86.25 KB |        1.00 |

#### 🔷 Map Into Existing Object

| Method         | Mean      | Error     | StdDev    | Min       | Median    | Max       | Ratio | RatioSD | Rank | Allocated | Alloc Ratio |
|--------------- |----------:|----------:|----------:|----------:|----------:|----------:|------:|--------:|-----:|----------:|------------:|
| Manual         |  6.779 ns | 0.1731 ns | 0.3535 ns |  6.240 ns |  6.764 ns |  7.607 ns |  1.00 |    0.07 |    1 |         - |          NA |
| EggMapper      |  9.878 ns | 0.2275 ns | 0.2235 ns |  9.498 ns |  9.897 ns | 10.286 ns |  1.46 |    0.08 |    2 |         - |          NA |
| EggMapperTyped |  7.140 ns | 0.1376 ns | 0.1074 ns |  6.924 ns |  7.165 ns |  7.251 ns |  1.06 |    0.06 |    1 |         - |          NA |
| AutoMapper     | 31.403 ns | 0.0742 ns | 0.0620 ns | 31.329 ns | 31.382 ns | 31.532 ns |  4.64 |    0.24 |    3 |         - |          NA |
| Mapster        | 10.070 ns | 0.1592 ns | 0.1411 ns |  9.771 ns | 10.099 ns | 10.284 ns |  1.49 |    0.08 |    2 |         - |          NA |

#### 🔶 Map<TDest>(object) (AutoMapper-style call)

| Method                      | Mean      | Error     | StdDev    | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|---------------------------- |----------:|----------:|----------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual                      |  9.273 ns | 0.1616 ns | 0.1432 ns |  9.053 ns |  9.272 ns |  9.581 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper                   | 15.662 ns | 0.2818 ns | 0.2636 ns | 14.876 ns | 15.728 ns | 16.034 ns |  1.69 |    0.04 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper                  | 35.511 ns | 0.1707 ns | 0.1513 ns | 35.228 ns | 35.538 ns | 35.785 ns |  3.83 |    0.06 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperDerivedSource      | 15.764 ns | 0.1884 ns | 0.1762 ns | 15.508 ns | 15.750 ns | 16.070 ns |  1.70 |    0.03 |    2 | 0.0048 |      80 B |        1.00 |
| EggMapperAlternatingSources | 16.221 ns | 0.2229 ns | 0.2085 ns | 15.898 ns | 16.216 ns | 16.624 ns |  1.75 |    0.03 |    2 | 0.0048 |      80 B |        1.00 |

#### ⚪ Startup / Config

| Method            | Mean         | Error       | StdDev      | Min          | Median       | Max          | Ratio  | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------------ |-------------:|------------:|------------:|-------------:|-------------:|-------------:|-------:|--------:|-----:|-------:|-------:|----------:|------------:|
| EggMapperStartup  |     751.1 ns |    10.63 ns |     9.95 ns |     724.7 ns |     754.2 ns |     760.7 ns |   1.00 |    0.02 |    1 | 0.4644 | 0.0114 |    7.6 KB |        1.00 |
| AutoMapperStartup | 208,266.0 ns | 4,077.98 ns | 4,005.12 ns | 202,445.9 ns | 207,616.1 ns | 215,739.0 ns | 277.34 |    6.31 |    3 | 6.8359 | 0.9766 | 105.84 KB |       13.92 |
| MapsterStartup    |   1,507.6 ns |    30.13 ns |    63.55 ns |   1,381.7 ns |   1,503.0 ns |   1,646.0 ns |   2.01 |    0.09 |    2 | 0.7038 | 0.0286 |  11.51 KB |        1.51 |

#### ⚪ Cold Start (Config + First Map per Type Pair)

| Method     | Mean       | Error    | StdDev   | Min        | Median     | Max        | Ratio | RatioSD | Rank | Gen0    | Gen1    | Allocated | Alloc Ratio |
|----------- |-----------:|---------:|---------:|-----------:|-----------:|-----------:|------:|--------:|-----:|--------:|--------:|----------:|------------:|
| EggMapper  |   942.7 μs |  7.61 μs |  7.12 μs |   922.1 μs |   942.9 μs |   951.1 μs |  1.00 |    0.01 |    1 |  3.9063 |  1.9531 |  87.57 KB |        1.00 |
| AutoMapper | 3,044.0 μs | 45.91 μs | 40.70 μs | 2,985.4 μs | 3,030.5 μs | 3,125.7 μs |  3.23 |    0.05 |    3 | 15.6250 |  7.8125 | 327.25 KB |        3.74 |
| Mapster    | 1,620.1 μs | 15.72 μs | 14.71 μs | 1,604.4 μs | 1,612.9 μs | 1,648.0 μs |  1.72 |    0.02 |    2 | 46.8750 | 19.5313 | 768.39 KB |        8.77 |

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
