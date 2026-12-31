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
> ⏱ **Last updated:** 2026-12-23 04:40 UTC
<!-- PERF_TIMESTAMP_END -->

All benchmarks run on BenchmarkDotNet with .NET 10. Ratio = time vs hand-written manual code (lower is better).

<!-- SUMMARY_TABLE_START -->
| Scenario | Manual | EggMapper | Mapster | AutoMapper | Mapperly* |
|----------|--------|-----------|---------|------------|-----------|
| **Flat (10 props)** | 17.05 ns | **29.48 ns (1.7×)** | 29.20 ns (1.7×) | 77.79 ns (4.6×) | 16.65 ns (1.0×) |
| **Flattening** | 19.81 ns | **31.83 ns (1.6×)** | 35.27 ns (1.8×) | 84.97 ns (4.3×) | 26.38 ns (1.3×) |
| **Deep (2 nested)** | 58.09 ns | **57.40 ns (1.0×)** | 72.73 ns (1.2×) | 114.16 ns (2.0×) | 54.40 ns (0.9×) |
| **Complex (nest+coll)** | 82.44 ns | **96.12 ns (1.2×)** | 105.29 ns (1.3×) | 155.13 ns (1.9×) | 82.21 ns (1.0×) |
| **Collection (100)** | 2.177 μs | **2.186 μs (1.0×)** | 2.116 μs (1.0×) | 2.780 μs (1.3×) | 2.308 μs (1.1×) |
| **Deep Coll (100)** | 6.322 μs | **5.050 μs (0.8×)** | 6.760 μs (1.1×) | 7.558 μs (1.2×) | 6.208 μs (1.0×) |
| **Large Coll (1000)** | 22.86 μs | **22.25 μs (1.0×)** | 22.06 μs (1.0×) | 26.33 μs (1.1×) | 23.13 μs (1.0×) |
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
| Manual               |  17.05 ns | 0.160 ns | 0.125 ns |  16.78 ns |  17.11 ns |  17.18 ns |  1.00 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper            |  29.48 ns | 0.279 ns | 0.261 ns |  29.08 ns |  29.43 ns |  29.98 ns |  1.73 |    0.02 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperTyped       |  22.04 ns | 0.215 ns | 0.190 ns |  21.74 ns |  22.08 ns |  22.38 ns |  1.29 |    0.01 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper           |  77.79 ns | 0.150 ns | 0.126 ns |  77.55 ns |  77.78 ns |  78.01 ns |  4.56 |    0.03 |    4 | 0.0048 |      80 B |        1.00 |
| Mapster              |  29.20 ns | 0.320 ns | 0.284 ns |  28.60 ns |  29.29 ns |  29.63 ns |  1.71 |    0.02 |    3 | 0.0048 |      80 B |        1.00 |
| MapperlyMap          |  16.65 ns | 0.194 ns | 0.181 ns |  16.28 ns |  16.73 ns |  16.90 ns |  0.98 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |
| AgileMapper          | 342.69 ns | 1.607 ns | 1.503 ns | 340.53 ns | 342.27 ns | 346.34 ns | 20.10 |    0.17 |    5 | 0.0205 |     344 B |        4.30 |
| EggMapperGenerator   |  16.66 ns | 0.103 ns | 0.096 ns |  16.42 ns |  16.69 ns |  16.83 ns |  0.98 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapperClassMapper |  16.82 ns | 0.196 ns | 0.184 ns |  16.52 ns |  16.77 ns |  17.19 ns |  0.99 |    0.01 |    1 | 0.0048 |      80 B |        1.00 |

#### 🟡 Flattening

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  19.81 ns | 0.075 ns | 0.070 ns |  19.72 ns |  19.81 ns |  19.96 ns |  1.00 |    0.00 |    1 | 0.0048 |      80 B |        1.00 |
| EggMap      |  31.83 ns | 0.448 ns | 0.397 ns |  31.08 ns |  31.78 ns |  32.42 ns |  1.61 |    0.02 |    3 | 0.0048 |      80 B |        1.00 |
| AutoMapper  |  84.97 ns | 0.361 ns | 0.338 ns |  84.65 ns |  84.85 ns |  85.67 ns |  4.29 |    0.02 |    5 | 0.0048 |      80 B |        1.00 |
| Mapster     |  35.27 ns | 0.224 ns | 0.210 ns |  34.99 ns |  35.20 ns |  35.65 ns |  1.78 |    0.01 |    4 | 0.0048 |      80 B |        1.00 |
| MapperlyMap |  26.38 ns | 0.265 ns | 0.248 ns |  26.02 ns |  26.36 ns |  26.92 ns |  1.33 |    0.01 |    2 | 0.0062 |     104 B |        1.30 |
| AgileMapper | 328.35 ns | 2.153 ns | 1.909 ns | 323.93 ns | 328.07 ns | 331.73 ns | 16.58 |    0.11 |    6 | 0.0205 |     344 B |        4.30 |

#### 🟣 Deep Mapping (2 nested objects)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  58.09 ns | 0.264 ns | 0.234 ns |  57.70 ns |  58.07 ns |  58.47 ns |  1.00 |    0.01 |    2 | 0.0162 |     272 B |        1.00 |
| EggMapper   |  57.40 ns | 0.402 ns | 0.376 ns |  56.69 ns |  57.35 ns |  58.04 ns |  0.99 |    0.01 |    2 | 0.0095 |     160 B |        0.59 |
| AutoMapper  | 114.16 ns | 0.486 ns | 0.455 ns | 113.46 ns | 114.03 ns | 115.06 ns |  1.97 |    0.01 |    4 | 0.0162 |     272 B |        1.00 |
| Mapster     |  72.73 ns | 0.409 ns | 0.382 ns |  71.91 ns |  72.71 ns |  73.41 ns |  1.25 |    0.01 |    3 | 0.0162 |     272 B |        1.00 |
| MapperlyMap |  54.40 ns | 0.292 ns | 0.273 ns |  54.02 ns |  54.45 ns |  54.80 ns |  0.94 |    0.01 |    1 | 0.0162 |     272 B |        1.00 |
| AgileMapper | 361.74 ns | 1.703 ns | 1.593 ns | 358.30 ns | 361.72 ns | 364.33 ns |  6.23 |    0.04 |    5 | 0.0253 |     424 B |        1.56 |

#### 🟢 Complex Mapping (nested + collection)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  82.44 ns | 0.716 ns | 0.670 ns |  80.49 ns |  82.61 ns |  83.21 ns |  1.00 |    0.01 |    1 | 0.0191 |     320 B |        1.00 |
| EggMapper   |  96.12 ns | 0.516 ns | 0.458 ns |  95.54 ns |  96.03 ns |  97.12 ns |  1.17 |    0.01 |    2 | 0.0153 |     256 B |        0.80 |
| AutoMapper  | 155.13 ns | 1.196 ns | 0.999 ns | 152.72 ns | 155.31 ns | 156.27 ns |  1.88 |    0.02 |    4 | 0.0196 |     328 B |        1.02 |
| Mapster     | 105.29 ns | 0.867 ns | 0.811 ns | 103.86 ns | 105.10 ns | 106.65 ns |  1.28 |    0.01 |    3 | 0.0191 |     320 B |        1.00 |
| MapperlyMap |  82.21 ns | 0.856 ns | 0.801 ns |  80.45 ns |  82.14 ns |  83.24 ns |  1.00 |    0.01 |    1 | 0.0191 |     320 B |        1.00 |
| AgileMapper | 404.42 ns | 1.790 ns | 1.586 ns | 400.54 ns | 405.01 ns | 406.40 ns |  4.91 |    0.04 |    5 | 0.0315 |     528 B |        1.65 |

#### 🟠 Collection (100 items)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 2.177 μs | 0.0341 μs | 0.0319 μs | 2.101 μs | 2.187 μs | 2.216 μs |  1.00 |    0.02 |    1 | 0.5264 | 0.0153 |   8.65 KB |        1.00 |
| EggMapper   | 2.186 μs | 0.0366 μs | 0.0342 μs | 2.096 μs | 2.198 μs | 2.217 μs |  1.00 |    0.02 |    1 | 0.5264 | 0.0153 |   8.65 KB |        1.00 |
| AutoMapper  | 2.780 μs | 0.0442 μs | 0.0414 μs | 2.693 μs | 2.790 μs | 2.836 μs |  1.28 |    0.03 |    3 | 0.6065 | 0.0191 |   9.95 KB |        1.15 |
| Mapster     | 2.116 μs | 0.0404 μs | 0.0432 μs | 2.044 μs | 2.110 μs | 2.182 μs |  0.97 |    0.02 |    1 | 0.5264 | 0.0153 |   8.65 KB |        1.00 |
| MapperlyMap | 2.308 μs | 0.0271 μs | 0.0253 μs | 2.251 μs | 2.312 μs | 2.339 μs |  1.06 |    0.02 |    2 | 0.5264 | 0.0153 |   8.65 KB |        1.00 |
| AgileMapper | 2.818 μs | 0.0506 μs | 0.0497 μs | 2.716 μs | 2.816 μs | 2.888 μs |  1.29 |    0.03 |    3 | 0.5417 | 0.0153 |   8.91 KB |        1.03 |

#### 🔴 Deep Collection (100 items, nested)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 6.322 μs | 0.0751 μs | 0.0702 μs | 6.199 μs | 6.353 μs | 6.401 μs |  1.00 |    0.02 |    3 | 1.6708 | 0.0916 |   27.4 KB |        1.00 |
| EggMapper   | 5.050 μs | 0.0306 μs | 0.0286 μs | 4.978 μs | 5.062 μs | 5.074 μs |  0.80 |    0.01 |    1 | 1.0071 | 0.0534 |  16.46 KB |        0.60 |
| AutoMapper  | 7.558 μs | 0.1242 μs | 0.1101 μs | 7.307 μs | 7.570 μs | 7.687 μs |  1.20 |    0.02 |    5 | 1.7548 | 0.1068 |   28.7 KB |        1.05 |
| Mapster     | 6.760 μs | 0.1163 μs | 0.1088 μs | 6.541 μs | 6.768 μs | 6.909 μs |  1.07 |    0.02 |    4 | 1.6708 | 0.0916 |   27.4 KB |        1.00 |
| MapperlyMap | 6.208 μs | 0.0528 μs | 0.0441 μs | 6.114 μs | 6.215 μs | 6.258 μs |  0.98 |    0.01 |    3 | 1.6785 | 0.0992 |  27.42 KB |        1.00 |
| AgileMapper | 5.892 μs | 0.0657 μs | 0.0614 μs | 5.770 μs | 5.884 μs | 6.020 μs |  0.93 |    0.01 |    2 | 1.0223 | 0.0610 |  16.72 KB |        0.61 |

#### ⚫ Large Collection (1,000 items)

| Method      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 22.86 μs | 0.226 μs | 0.201 μs | 22.46 μs | 22.92 μs | 23.15 μs |  1.00 |    0.01 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| EggMapper   | 22.25 μs | 0.380 μs | 0.337 μs | 21.64 μs | 22.31 μs | 22.75 μs |  0.97 |    0.02 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| AutoMapper  | 26.33 μs | 0.503 μs | 0.599 μs | 25.13 μs | 26.30 μs | 27.07 μs |  1.15 |    0.03 |    3 | 5.7678 | 1.4343 |  94.34 KB |        1.10 |
| Mapster     | 22.06 μs | 0.256 μs | 0.239 μs | 21.60 μs | 22.08 μs | 22.54 μs |  0.97 |    0.01 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| MapperlyMap | 23.13 μs | 0.433 μs | 0.405 μs | 22.30 μs | 23.28 μs | 23.58 μs |  1.01 |    0.02 |    1 | 5.2490 | 1.2817 |  86.02 KB |        1.00 |
| AgileMapper | 24.80 μs | 0.489 μs | 0.457 μs | 24.00 μs | 24.66 μs | 25.61 μs |  1.09 |    0.02 |    2 | 5.2795 | 1.3123 |  86.25 KB |        1.00 |

#### 🔷 Map Into Existing Object

| Method         | Mean     | Error    | StdDev   | Median   | Min      | Max      | Ratio | RatioSD | Rank | Allocated | Alloc Ratio |
|--------------- |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|----------:|------------:|
| Manual         | 11.06 ns | 0.287 ns | 0.809 ns | 10.56 ns | 10.52 ns | 12.67 ns |  1.00 |    0.10 |    1 |         - |          NA |
| EggMapper      | 21.50 ns | 0.098 ns | 0.158 ns | 21.47 ns | 21.31 ns | 22.08 ns |  1.95 |    0.13 |    4 |         - |          NA |
| EggMapperTyped | 18.17 ns | 0.361 ns | 0.850 ns | 18.52 ns | 16.23 ns | 18.91 ns |  1.65 |    0.14 |    2 |         - |          NA |
| AutoMapper     | 70.87 ns | 0.078 ns | 0.073 ns | 70.87 ns | 70.78 ns | 71.01 ns |  6.44 |    0.44 |    5 |         - |          NA |
| Mapster        | 20.43 ns | 0.044 ns | 0.049 ns | 20.42 ns | 20.40 ns | 20.57 ns |  1.86 |    0.13 |    3 |         - |          NA |

#### 🔶 Map<TDest>(object) (AutoMapper-style call)

| Method                      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|---------------------------- |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual                      | 16.70 ns | 0.270 ns | 0.253 ns | 16.23 ns | 16.74 ns | 17.08 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper                   | 31.36 ns | 0.254 ns | 0.238 ns | 30.95 ns | 31.29 ns | 31.78 ns |  1.88 |    0.03 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper                  | 77.61 ns | 0.166 ns | 0.139 ns | 77.46 ns | 77.58 ns | 77.97 ns |  4.65 |    0.07 |    5 | 0.0048 |      80 B |        1.00 |
| EggMapperDerivedSource      | 37.82 ns | 0.382 ns | 0.358 ns | 37.08 ns | 37.87 ns | 38.46 ns |  2.26 |    0.04 |    4 | 0.0048 |      80 B |        1.00 |
| EggMapperAlternatingSources | 32.99 ns | 0.184 ns | 0.172 ns | 32.73 ns | 33.04 ns | 33.22 ns |  1.98 |    0.03 |    3 | 0.0048 |      80 B |        1.00 |

#### ⚪ Startup / Config

| Method            | Mean       | Error     | StdDev    | Min        | Median     | Max        | Ratio  | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------------ |-----------:|----------:|----------:|-----------:|-----------:|-----------:|-------:|--------:|-----:|-------:|-------:|----------:|------------:|
| EggMapperStartup  |   1.341 μs | 0.0160 μs | 0.0150 μs |   1.305 μs |   1.342 μs |   1.365 μs |   1.00 |    0.02 |    1 | 0.4635 | 0.0114 |    7.6 KB |        1.00 |
| AutoMapperStartup | 419.254 μs | 3.6875 μs | 3.2689 μs | 416.062 μs | 418.060 μs | 425.643 μs | 312.66 |    4.14 |    3 | 5.8594 |      - | 106.39 KB |       14.00 |
| MapsterStartup    |   2.654 μs | 0.0233 μs | 0.0218 μs |   2.611 μs |   2.651 μs |   2.685 μs |   1.98 |    0.03 |    2 | 0.7019 | 0.0267 |  11.51 KB |        1.51 |

#### ⚪ Cold Start (Config + First Map per Type Pair)

| Method     | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0    | Gen1    | Allocated | Alloc Ratio |
|----------- |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|--------:|--------:|----------:|------------:|
| EggMapper  | 1.494 ms | 0.0100 ms | 0.0093 ms | 1.483 ms | 1.490 ms | 1.510 ms |  1.00 |    0.01 |    1 |  3.9063 |       - |  87.97 KB |        1.00 |
| AutoMapper | 4.741 ms | 0.0382 ms | 0.0338 ms | 4.687 ms | 4.754 ms | 4.788 ms |  3.17 |    0.03 |    3 | 15.6250 |  7.8125 | 327.52 KB |        3.72 |
| Mapster    | 2.558 ms | 0.0140 ms | 0.0131 ms | 2.541 ms | 2.555 ms | 2.581 ms |  1.71 |    0.01 |    2 | 39.0625 | 15.6250 | 759.62 KB |        8.63 |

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
