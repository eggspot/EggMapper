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
> ⏱ **Last updated:** 2026-12-31 03:33 UTC
<!-- PERF_TIMESTAMP_END -->

All benchmarks run on BenchmarkDotNet with .NET 10. Ratio = time vs hand-written manual code (lower is better).

<!-- SUMMARY_TABLE_START -->
| Scenario | Manual | EggMapper | Mapster | AutoMapper | Mapperly* |
|----------|--------|-----------|---------|------------|-----------|
| **Flat (10 props)** | 9.552 ns | **14.100 ns (1.5×)** | 14.179 ns (1.5×) | 35.278 ns (3.7×) | 9.917 ns (1.0×) |
| **Flattening** | 12.44 ns | **18.15 ns (1.5×)** | 20.39 ns (1.6×) | 37.05 ns (3.0×) | 15.58 ns (1.2×) |
| **Deep (2 nested)** | 35.35 ns | **32.45 ns (0.9×)** | 40.10 ns (1.1×) | 60.14 ns (1.7×) | 32.64 ns (0.9×) |
| **Complex (nest+coll)** | 46.14 ns | **49.68 ns (1.1×)** | 56.56 ns (1.2×) | 80.11 ns (1.7×) | 46.16 ns (1.0×) |
| **Collection (100)** | 1.159 μs | **1.111 μs (1.0×)** | 1.138 μs (1.0×) | 1.488 μs (1.3×) | 1.194 μs (1.0×) |
| **Deep Coll (100)** | 3.388 μs | **2.773 μs (0.8×)** | 3.751 μs (1.1×) | 4.199 μs (1.2×) | 3.380 μs (1.0×) |
| **Large Coll (1000)** | 11.05 μs | **10.90 μs (1.0×)** | 11.04 μs (1.0×) | 13.52 μs (1.2×) | 12.18 μs (1.1×) |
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
| Manual               |   9.552 ns | 0.1311 ns | 0.1162 ns |   9.387 ns |   9.565 ns |   9.728 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper            |  14.100 ns | 0.2567 ns | 0.2401 ns |  13.785 ns |  14.021 ns |  14.517 ns |  1.48 |    0.03 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperTyped       |  10.636 ns | 0.2521 ns | 0.2234 ns |  10.372 ns |  10.610 ns |  11.020 ns |  1.11 |    0.03 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper           |  35.278 ns | 0.2474 ns | 0.2066 ns |  34.806 ns |  35.277 ns |  35.653 ns |  3.69 |    0.05 |    4 | 0.0048 |      80 B |        1.00 |
| Mapster              |  14.179 ns | 0.2361 ns | 0.2093 ns |  13.813 ns |  14.199 ns |  14.522 ns |  1.48 |    0.03 |    3 | 0.0048 |      80 B |        1.00 |
| MapperlyMap          |   9.917 ns | 0.2297 ns | 0.2148 ns |   9.566 ns |   9.851 ns |  10.290 ns |  1.04 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| AgileMapper          | 165.503 ns | 0.9605 ns | 0.8985 ns | 164.253 ns | 165.164 ns | 167.404 ns | 17.33 |    0.22 |    5 | 0.0205 |     344 B |        4.30 |
| EggMapperGenerator   |  10.005 ns | 0.1219 ns | 0.1140 ns |   9.849 ns |  10.007 ns |  10.184 ns |  1.05 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapperClassMapper |   9.863 ns | 0.2040 ns | 0.1908 ns |   9.389 ns |   9.860 ns |  10.191 ns |  1.03 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |

#### 🟡 Flattening

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  12.44 ns | 0.197 ns | 0.165 ns |  12.17 ns |  12.44 ns |  12.77 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMap      |  18.15 ns | 0.133 ns | 0.118 ns |  17.98 ns |  18.12 ns |  18.38 ns |  1.46 |    0.02 |    3 | 0.0048 |      80 B |        1.00 |
| AutoMapper  |  37.05 ns | 0.159 ns | 0.148 ns |  36.77 ns |  37.04 ns |  37.34 ns |  2.98 |    0.04 |    5 | 0.0048 |      80 B |        1.00 |
| Mapster     |  20.39 ns | 0.234 ns | 0.195 ns |  20.21 ns |  20.31 ns |  20.91 ns |  1.64 |    0.03 |    4 | 0.0048 |      80 B |        1.00 |
| MapperlyMap |  15.58 ns | 0.180 ns | 0.168 ns |  15.31 ns |  15.57 ns |  15.87 ns |  1.25 |    0.02 |    2 | 0.0062 |     104 B |        1.30 |
| AgileMapper | 166.79 ns | 1.034 ns | 0.864 ns | 165.53 ns | 166.50 ns | 168.83 ns | 13.42 |    0.18 |    6 | 0.0205 |     344 B |        4.30 |

#### 🟣 Deep Mapping (2 nested objects)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  35.35 ns | 0.729 ns | 0.749 ns |  34.33 ns |  35.20 ns |  36.85 ns |  1.00 |    0.03 |    2 | 0.0162 |     272 B |        1.00 |
| EggMapper   |  32.45 ns | 0.627 ns | 0.586 ns |  31.73 ns |  32.36 ns |  33.68 ns |  0.92 |    0.02 |    1 | 0.0095 |     160 B |        0.59 |
| AutoMapper  |  60.14 ns | 1.177 ns | 1.209 ns |  58.77 ns |  59.68 ns |  62.94 ns |  1.70 |    0.05 |    4 | 0.0162 |     272 B |        1.00 |
| Mapster     |  40.10 ns | 0.241 ns | 0.225 ns |  39.65 ns |  40.07 ns |  40.49 ns |  1.13 |    0.02 |    3 | 0.0162 |     272 B |        1.00 |
| MapperlyMap |  32.64 ns | 0.355 ns | 0.315 ns |  32.05 ns |  32.70 ns |  33.03 ns |  0.92 |    0.02 |    1 | 0.0162 |     272 B |        1.00 |
| AgileMapper | 180.64 ns | 3.224 ns | 3.016 ns | 177.96 ns | 179.22 ns | 187.54 ns |  5.11 |    0.13 |    5 | 0.0253 |     424 B |        1.56 |

#### 🟢 Complex Mapping (nested + collection)

| Method      | Mean      | Error    | StdDev   | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|------------ |----------:|---------:|---------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual      |  46.14 ns | 0.716 ns | 0.635 ns |  45.30 ns |  46.05 ns |  47.46 ns |  1.00 |    0.02 |    1 | 0.0191 |     320 B |        1.00 |
| EggMapper   |  49.68 ns | 0.653 ns | 0.545 ns |  48.67 ns |  49.65 ns |  50.68 ns |  1.08 |    0.02 |    2 | 0.0153 |     256 B |        0.80 |
| AutoMapper  |  80.11 ns | 0.712 ns | 0.666 ns |  79.06 ns |  80.28 ns |  81.09 ns |  1.74 |    0.03 |    4 | 0.0196 |     328 B |        1.02 |
| Mapster     |  56.56 ns | 0.856 ns | 0.800 ns |  55.69 ns |  56.34 ns |  58.54 ns |  1.23 |    0.02 |    3 | 0.0191 |     320 B |        1.00 |
| MapperlyMap |  46.16 ns | 0.536 ns | 0.501 ns |  45.35 ns |  46.10 ns |  47.08 ns |  1.00 |    0.02 |    1 | 0.0191 |     320 B |        1.00 |
| AgileMapper | 210.15 ns | 3.429 ns | 3.207 ns | 205.48 ns | 209.71 ns | 216.93 ns |  4.56 |    0.09 |    5 | 0.0315 |     528 B |        1.65 |

#### 🟠 Collection (100 items)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 1.159 μs | 0.0218 μs | 0.0193 μs | 1.134 μs | 1.154 μs | 1.192 μs |  1.00 |    0.02 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| EggMapper   | 1.111 μs | 0.0095 μs | 0.0084 μs | 1.094 μs | 1.110 μs | 1.127 μs |  0.96 |    0.02 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| AutoMapper  | 1.488 μs | 0.0201 μs | 0.0178 μs | 1.463 μs | 1.482 μs | 1.534 μs |  1.28 |    0.03 |    2 | 0.6084 | 0.0191 |   9.95 KB |        1.15 |
| Mapster     | 1.138 μs | 0.0177 μs | 0.0157 μs | 1.115 μs | 1.139 μs | 1.166 μs |  0.98 |    0.02 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| MapperlyMap | 1.194 μs | 0.0174 μs | 0.0163 μs | 1.168 μs | 1.188 μs | 1.226 μs |  1.03 |    0.02 |    1 | 0.5283 | 0.0172 |   8.65 KB |        1.00 |
| AgileMapper | 1.481 μs | 0.0275 μs | 0.0271 μs | 1.425 μs | 1.481 μs | 1.525 μs |  1.28 |    0.03 |    2 | 0.5436 | 0.0172 |   8.91 KB |        1.03 |

#### 🔴 Deep Collection (100 items, nested)

| Method      | Mean     | Error     | StdDev    | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|----------:|----------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 3.388 μs | 0.0298 μs | 0.0264 μs | 3.352 μs | 3.386 μs | 3.442 μs |  1.00 |    0.01 |    3 | 1.6747 | 0.0992 |   27.4 KB |        1.00 |
| EggMapper   | 2.773 μs | 0.0245 μs | 0.0229 μs | 2.739 μs | 2.766 μs | 2.808 μs |  0.82 |    0.01 |    1 | 1.0071 | 0.0572 |  16.46 KB |        0.60 |
| AutoMapper  | 4.199 μs | 0.0726 μs | 0.0644 μs | 4.121 μs | 4.186 μs | 4.304 μs |  1.24 |    0.02 |    5 | 1.7548 | 0.1068 |   28.7 KB |        1.05 |
| Mapster     | 3.751 μs | 0.0489 μs | 0.0457 μs | 3.691 μs | 3.736 μs | 3.843 μs |  1.11 |    0.02 |    4 | 1.6747 | 0.0992 |   27.4 KB |        1.00 |
| MapperlyMap | 3.380 μs | 0.0306 μs | 0.0272 μs | 3.341 μs | 3.374 μs | 3.443 μs |  1.00 |    0.01 |    3 | 1.6785 | 0.0992 |  27.42 KB |        1.00 |
| AgileMapper | 3.223 μs | 0.0503 μs | 0.0446 μs | 3.140 μs | 3.219 μs | 3.311 μs |  0.95 |    0.01 |    2 | 1.0223 | 0.0610 |  16.72 KB |        0.61 |

#### ⚫ Large Collection (1,000 items)

| Method      | Mean     | Error    | StdDev   | Min      | Median   | Max      | Ratio | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------ |---------:|---------:|---------:|---------:|---------:|---------:|------:|--------:|-----:|-------:|-------:|----------:|------------:|
| Manual      | 11.05 μs | 0.215 μs | 0.221 μs | 10.65 μs | 11.12 μs | 11.46 μs |  1.00 |    0.03 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| EggMapper   | 10.90 μs | 0.212 μs | 0.188 μs | 10.51 μs | 10.93 μs | 11.16 μs |  0.99 |    0.03 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| AutoMapper  | 13.52 μs | 0.190 μs | 0.169 μs | 13.27 μs | 13.53 μs | 13.82 μs |  1.22 |    0.03 |    3 | 5.7678 | 1.4343 |  94.34 KB |        1.10 |
| Mapster     | 11.04 μs | 0.193 μs | 0.215 μs | 10.70 μs | 11.02 μs | 11.48 μs |  1.00 |    0.03 |    1 | 5.2490 | 1.3123 |  85.99 KB |        1.00 |
| MapperlyMap | 12.18 μs | 0.243 μs | 0.379 μs | 11.40 μs | 12.09 μs | 13.18 μs |  1.10 |    0.04 |    2 | 5.2643 | 1.3123 |  86.02 KB |        1.00 |
| AgileMapper | 12.17 μs | 0.228 μs | 0.213 μs | 11.76 μs | 12.22 μs | 12.56 μs |  1.10 |    0.03 |    2 | 5.2795 | 1.3123 |  86.25 KB |        1.00 |

#### 🔷 Map Into Existing Object

| Method         | Mean      | Error     | StdDev    | Min       | Median    | Max       | Ratio | RatioSD | Rank | Allocated | Alloc Ratio |
|--------------- |----------:|----------:|----------:|----------:|----------:|----------:|------:|--------:|-----:|----------:|------------:|
| Manual         |  6.781 ns | 0.1730 ns | 0.2536 ns |  6.387 ns |  6.729 ns |  7.330 ns |  1.00 |    0.05 |    1 |         - |          NA |
| EggMapper      |  9.905 ns | 0.2288 ns | 0.2724 ns |  9.531 ns |  9.841 ns | 10.471 ns |  1.46 |    0.07 |    3 |         - |          NA |
| EggMapperTyped |  7.337 ns | 0.1852 ns | 0.3433 ns |  6.673 ns |  7.299 ns |  8.107 ns |  1.08 |    0.06 |    2 |         - |          NA |
| AutoMapper     | 31.335 ns | 0.4084 ns | 0.3821 ns | 30.890 ns | 31.216 ns | 32.071 ns |  4.63 |    0.18 |    5 |         - |          NA |
| Mapster        | 10.949 ns | 0.2534 ns | 0.2816 ns | 10.528 ns | 10.884 ns | 11.604 ns |  1.62 |    0.07 |    4 |         - |          NA |

#### 🔶 Map<TDest>(object) (AutoMapper-style call)

| Method                      | Mean      | Error     | StdDev    | Min       | Median    | Max       | Ratio | RatioSD | Rank | Gen0   | Allocated | Alloc Ratio |
|---------------------------- |----------:|----------:|----------:|----------:|----------:|----------:|------:|--------:|-----:|-------:|----------:|------------:|
| Manual                      |  9.365 ns | 0.1612 ns | 0.1346 ns |  9.084 ns |  9.383 ns |  9.630 ns |  1.00 |    0.02 |    1 | 0.0048 |      80 B |        1.00 |
| EggMapper                   | 14.856 ns | 0.3210 ns | 0.3568 ns | 14.348 ns | 14.744 ns | 15.646 ns |  1.59 |    0.04 |    2 | 0.0048 |      80 B |        1.00 |
| AutoMapper                  | 34.946 ns | 0.6274 ns | 0.5869 ns | 34.200 ns | 34.830 ns | 36.297 ns |  3.73 |    0.08 |    4 | 0.0048 |      80 B |        1.00 |
| EggMapperDerivedSource      | 16.115 ns | 0.3438 ns | 0.3376 ns | 15.414 ns | 16.121 ns | 16.840 ns |  1.72 |    0.04 |    3 | 0.0048 |      80 B |        1.00 |
| EggMapperAlternatingSources | 15.813 ns | 0.2733 ns | 0.2282 ns | 15.558 ns | 15.792 ns | 16.391 ns |  1.69 |    0.03 |    3 | 0.0048 |      80 B |        1.00 |

#### ⚪ Startup / Config

| Method            | Mean         | Error       | StdDev      | Min          | Median       | Max          | Ratio  | RatioSD | Rank | Gen0   | Gen1   | Allocated | Alloc Ratio |
|------------------ |-------------:|------------:|------------:|-------------:|-------------:|-------------:|-------:|--------:|-----:|-------:|-------:|----------:|------------:|
| EggMapperStartup  |     675.4 ns |     7.88 ns |     7.38 ns |     664.0 ns |     674.9 ns |     689.3 ns |   1.00 |    0.01 |    1 | 0.4673 | 0.0114 |   7.65 KB |        1.00 |
| AutoMapperStartup | 198,344.0 ns | 3,221.00 ns | 3,012.93 ns | 194,369.5 ns | 197,684.5 ns | 204,938.2 ns | 293.71 |    5.32 |    3 | 6.8359 | 0.9766 | 106.08 KB |       13.87 |
| MapsterStartup    |   1,395.5 ns |    18.90 ns |    15.78 ns |   1,369.6 ns |   1,397.5 ns |   1,421.5 ns |   2.07 |    0.03 |    2 | 0.7038 | 0.0286 |  11.51 KB |        1.50 |

#### ⚪ Cold Start (Config + First Map per Type Pair)

| Method     | Mean       | Error    | StdDev   | Min        | Median     | Max        | Ratio | RatioSD | Rank | Gen0    | Gen1    | Allocated | Alloc Ratio |
|----------- |-----------:|---------:|---------:|-----------:|-----------:|-----------:|------:|--------:|-----:|--------:|--------:|----------:|------------:|
| EggMapper  |   978.6 μs | 11.84 μs | 10.50 μs |   961.0 μs |   979.6 μs |   999.3 μs |  1.00 |    0.01 |    1 |  3.9063 |  1.9531 |  87.53 KB |        1.00 |
| AutoMapper | 3,258.1 μs | 38.07 μs | 31.79 μs | 3,191.9 μs | 3,265.1 μs | 3,294.5 μs |  3.33 |    0.05 |    3 | 15.6250 |  7.8125 |  327.6 KB |        3.74 |
| Mapster    | 1,758.8 μs | 33.93 μs | 41.67 μs | 1,697.3 μs | 1,775.3 μs | 1,837.8 μs |  1.80 |    0.05 |    2 | 42.9688 | 19.5313 |  759.2 KB |        8.67 |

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
