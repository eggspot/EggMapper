using EggMapper;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EggMapper.UnitTests;

#region Value resolver pattern
file class FakeAsset { public string Path { get; set; } = ""; }
file class FakeAssetService { public string? GetUrl(FakeAsset? a) => a == null ? null : "/cdn/" + a.Path; }

file class AssetUrlResolver : IMemberValueResolver<object, object, FakeAsset?, string?>
{
    private readonly FakeAssetService _svc;
    public AssetUrlResolver(FakeAssetService svc) { _svc = svc; }
    public string? Resolve(object source, object destination, FakeAsset? sourceMember, string? destMember, ResolutionContext context)
        => _svc.GetUrl(sourceMember);
}

file class AssetSrc { public FakeAsset? Image { get; set; } }
file class AssetDest { public string? ImageUrl { get; set; } }
#endregion

#region Two-param MapFrom
file class TpSrc { public string First { get; set; } = ""; public string Last { get; set; } = ""; }
file class TpDest { public string FullName { get; set; } = ""; }
#endregion

#region PreCondition
file class PreCondSrc { public string? Optional { get; set; } public int Other { get; set; } }
file class PreCondDest { public string Optional { get; set; } = "default"; public int Other { get; set; } }
#endregion

#region AfterMap with context.Mapper
file class AmInner { public int Id { get; set; } }
file class AmInnerVm { public int Id { get; set; } }
file class AmSrc { public List<AmInner> Items { get; set; } = new(); }
file class AmDest { public List<AmInnerVm> Items { get; set; } = new(); }
#endregion

#region Null collection source
file class NcSrc { public List<int>? SelectedIds { get; set; } }
file class NcDest { public List<int>? SelectedIds { get; set; } }
#endregion

#region Single-type-arg Map to collection destination
file class CgmSrc { public int Id { get; set; } public string Name { get; set; } = ""; }
file class CgmDest { public int Id { get; set; } public string Name { get; set; } = ""; }
#endregion

#region Null-conditional MapFrom to non-nullable value type
file class NullableNestedSrc { public InnerWithBool? Inner { get; set; } }
file class InnerWithBool { public bool IsEnabled { get; set; } }
file class BoolDest { public bool IsEnabled { get; set; } public int Count { get; set; } public DateTime When { get; set; } }

file enum Color { Red, Green, Blue }
file struct Coord { public int X; public int Y; }
file class ValueTypeDest
{
    public Guid Id { get; set; }
    public decimal Amount { get; set; }
    public Color Color { get; set; }
    public Coord Position { get; set; }
}
#endregion

#region Unmatched collection property
file class UmSrc { public string Name { get; set; } = ""; }
file class UmDest { public string Name { get; set; } = ""; public List<int>? UnmatchedIds { get; set; } }

// Forces flexible-delegate path via Condition
file class FlexUmSrc { public string Name { get; set; } = ""; }
file class FlexUmDest { public string Name { get; set; } = ""; public List<int>? UnmatchedIds { get; set; } }

// Constructor-default preservation
file class CtorDefDest { public List<int> Items { get; set; } = new() { 1, 2, 3 }; }

// Incompatible same-name: source is int, dest is List<int>
file class IncompatSrc { public int Items { get; set; } }
file class IncompatDest { public List<int>? Items { get; set; } }

// Nested type with unmatched collection on the inner type
file class NestedInnerSrc { public string Title { get; set; } = ""; }
file class NestedInnerDest { public string Title { get; set; } = ""; public List<int>? UnmatchedIds { get; set; } }
file class NestedOuterSrc { public NestedInnerSrc? Rule { get; set; } }
file class NestedOuterDest { public NestedInnerDest? Rule { get; set; } }

// Reproduces PAM scenario: MapFrom returns IEnumerable<TPrim> for IList<TPrim> dest
file class ChildEntity { public int Id { get; set; } }
file class IenumSrc { public List<ChildEntity>? Children { get; set; } }
file class IenumDest { public IList<int>? SelectedIds { get; set; } }
#endregion

#region Null exclusion sibling types (string, dictionary)
file class NullStringSrc { public string? Name { get; set; } }
file class NullStringDest { public string? Name { get; set; } }

file class NullDictSrc { public Dictionary<string, int>? Map { get; set; } }
file class NullDictDest { public Dictionary<string, int>? Map { get; set; } }
#endregion

public class AutoMapperCompatibilityTests
{
    [Fact]
    public void ValueResolver_with_DI_resolves_via_service()
    {
        var services = new ServiceCollection();
        services.AddSingleton<FakeAssetService>();
        services.AddEggMapper(cfg =>
        {
            cfg.CreateMap<AssetSrc, AssetDest>()
               .ForMember(d => d.ImageUrl, o => o.MapFrom<AssetUrlResolver, FakeAsset?>(s => s.Image));
        });
        var sp = services.BuildServiceProvider();
        var mapper = sp.GetRequiredService<IMapper>();

        var dest = mapper.Map<AssetSrc, AssetDest>(new AssetSrc { Image = new FakeAsset { Path = "logo.png" } });

        dest.ImageUrl.Should().Be("/cdn/logo.png");
    }

    [Fact]
    public void ValueResolver_null_source_member_returns_null()
    {
        var services = new ServiceCollection();
        services.AddSingleton<FakeAssetService>();
        services.AddEggMapper(cfg =>
        {
            cfg.CreateMap<AssetSrc, AssetDest>()
               .ForMember(d => d.ImageUrl, o => o.MapFrom<AssetUrlResolver, FakeAsset?>(s => s.Image));
        });
        var sp = services.BuildServiceProvider();
        var mapper = sp.GetRequiredService<IMapper>();

        var dest = mapper.Map<AssetSrc, AssetDest>(new AssetSrc { Image = null });

        dest.ImageUrl.Should().BeNull();
    }

    [Fact]
    public void TwoParam_MapFrom_with_source_and_destination()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<TpSrc, TpDest>()
               .ForMember(d => d.FullName, o => o.MapFrom((s, d) => s.First + " " + s.Last));
        }).CreateMapper();

        var dest = mapper.Map<TpSrc, TpDest>(new TpSrc { First = "Hai", Last = "Vo" });

        dest.FullName.Should().Be("Hai Vo");
    }

    [Fact]
    public void PreCondition_skips_member_when_false()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<PreCondSrc, PreCondDest>()
               .ForMember(d => d.Optional, o =>
               {
                   o.PreCondition(s => s.Optional != null);
                   o.MapFrom(s => s.Optional!);
               });
        }).CreateMapper();

        var dest = mapper.Map<PreCondSrc, PreCondDest>(new PreCondSrc { Optional = null, Other = 7 });

        dest.Optional.Should().Be("default");
        dest.Other.Should().Be(7);
    }

    [Fact]
    public void PreCondition_runs_member_when_true()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<PreCondSrc, PreCondDest>()
               .ForMember(d => d.Optional, o =>
               {
                   o.PreCondition(s => s.Optional != null);
                   o.MapFrom(s => s.Optional!);
               });
        }).CreateMapper();

        var dest = mapper.Map<PreCondSrc, PreCondDest>(new PreCondSrc { Optional = "set", Other = 7 });

        dest.Optional.Should().Be("set");
    }

    [Fact]
    public void Null_source_collection_maps_to_empty_collection_via_MapFrom()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NcSrc, NcDest>()
               .ForMember(d => d.SelectedIds, o => o.MapFrom(s => s.SelectedIds));
        }).CreateMapper();

        var dest = mapper.Map<NcSrc, NcDest>(new NcSrc { SelectedIds = null });

        dest.SelectedIds.Should().NotBeNull();
        dest.SelectedIds.Should().BeEmpty();
    }

    [Fact]
    public void Null_source_collection_maps_to_empty_collection_by_convention()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NcSrc, NcDest>();
        }).CreateMapper();

        var dest = mapper.Map<NcSrc, NcDest>(new NcSrc { SelectedIds = null });

        dest.SelectedIds.Should().NotBeNull();
        dest.SelectedIds.Should().BeEmpty();
    }

    [Fact]
    public void Map_with_single_type_arg_to_List_destination_maps_each_element()
    {
        // Mirrors PAM pattern: _mapper.Map<List<RowViewModel>>(entities) with only the element
        // map registered. AutoMapper supports this implicitly; EggMapper routes through
        // Map<TDestination>(object) -> MapInternal which iterates via the registered element map.
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<CgmSrc, CgmDest>();
        }).CreateMapper();

        var source = new List<CgmSrc>
        {
            new() { Id = 1, Name = "Alice" },
            new() { Id = 2, Name = "Bob" },
        };

        var rows = mapper.Map<List<CgmDest>>(source);

        rows.Should().NotBeNull();
        rows.Should().HaveCount(2);
        rows[0].Id.Should().Be(1);
        rows[0].Name.Should().Be("Alice");
        rows[1].Id.Should().Be(2);
        rows[1].Name.Should().Be("Bob");
    }

    [Fact]
    public void Map_with_single_type_arg_to_array_destination_maps_each_element()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<CgmSrc, CgmDest>();
        }).CreateMapper();

        var source = new List<CgmSrc> { new() { Id = 1 }, new() { Id = 2 } };

        var rows = mapper.Map<CgmDest[]>(source);

        rows.Should().NotBeNull();
        rows.Should().HaveCount(2);
        rows[0].Id.Should().Be(1);
        rows[1].Id.Should().Be(2);
    }

    [Fact]
    public void Map_with_single_type_arg_to_IEnumerable_destination_maps_each_element()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<CgmSrc, CgmDest>();
        }).CreateMapper();

        var source = new List<CgmSrc> { new() { Id = 1 }, new() { Id = 2 } };

        var rows = mapper.Map<IEnumerable<CgmDest>>(source);

        rows.Should().NotBeNull();
        rows.Should().HaveCount(2);
    }

    [Fact]
    public void MapFrom_null_conditional_to_non_nullable_bool_returns_default()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NullableNestedSrc, BoolDest>()
               .ForMember(d => d.IsEnabled, o => o.MapFrom((s, d) => s.Inner != null ? s.Inner.IsEnabled : (bool?)null));
        }).CreateMapper();

        var dest = mapper.Map<NullableNestedSrc, BoolDest>(new NullableNestedSrc { Inner = null });

        dest.IsEnabled.Should().BeFalse(); // default(bool) = false, no NRE
    }

    [Fact]
    public void MapFrom_null_returns_default_for_Guid_decimal_enum_and_custom_struct()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NullableNestedSrc, ValueTypeDest>()
               .ForMember(d => d.Id,       o => o.MapFrom((s, d) => (Guid?)null))
               .ForMember(d => d.Amount,   o => o.MapFrom((s, d) => (decimal?)null))
               .ForMember(d => d.Color,    o => o.MapFrom((s, d) => (Color?)null))
               .ForMember(d => d.Position, o => o.MapFrom((s, d) => (Coord?)null));
        }).CreateMapper();

        var dest = mapper.Map<NullableNestedSrc, ValueTypeDest>(new NullableNestedSrc());

        dest.Id.Should().Be(Guid.Empty);
        dest.Amount.Should().Be(0m);
        dest.Color.Should().Be(Color.Red); // first enum member = default
        dest.Position.Should().Be(default(Coord));
    }

    [Fact]
    public void MapFrom_null_returns_default_for_int_and_DateTime()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NullableNestedSrc, BoolDest>()
               .ForMember(d => d.Count, o => o.MapFrom((s, d) => (int?)null))
               .ForMember(d => d.When,  o => o.MapFrom((s, d) => (DateTime?)null));
        }).CreateMapper();

        var dest = mapper.Map<NullableNestedSrc, BoolDest>(new NullableNestedSrc());

        dest.Count.Should().Be(0);
        dest.When.Should().Be(default);
    }

    [Fact]
    public void Unmatched_collection_dest_property_is_initialized_to_empty()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<UmSrc, UmDest>();
        }).CreateMapper();

        var dest = mapper.Map<UmSrc, UmDest>(new UmSrc { Name = "Alice" });

        dest.Name.Should().Be("Alice");
        dest.UnmatchedIds.Should().NotBeNull();
        dest.UnmatchedIds.Should().BeEmpty();
    }

    [Fact]
    public void Unmatched_collection_dest_property_is_initialized_to_empty_in_flexible_path()
    {
        // ForMember with Condition forces the flexible delegate path
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<FlexUmSrc, FlexUmDest>()
               .ForMember(d => d.Name, o => o.Condition(s => true));
        }).CreateMapper();

        var dest = mapper.Map<FlexUmSrc, FlexUmDest>(new FlexUmSrc { Name = "Alice" });

        dest.UnmatchedIds.Should().NotBeNull();
        dest.UnmatchedIds.Should().BeEmpty();
    }

    [Fact]
    public void Constructor_default_collection_value_is_preserved()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<UmSrc, CtorDefDest>();
        }).CreateMapper();

        var dest = mapper.Map<UmSrc, CtorDefDest>(new UmSrc { Name = "Alice" });

        dest.Items.Should().BeEquivalentTo(new[] { 1, 2, 3 });
    }

    [Fact]
    public void MapFrom_lambda_returning_IEnumerable_of_primitive_to_IList_of_primitive_dest()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<IenumSrc, IenumDest>()
               .ForMember(d => d.SelectedIds, o => o.MapFrom(s =>
                   s.Children != null ? s.Children.Select(c => c.Id) : new List<int>()));
        }).CreateMapper();

        var dest = mapper.Map<IenumSrc, IenumDest>(new IenumSrc
        {
            Children = new() { new ChildEntity { Id = 1 }, new ChildEntity { Id = 2 } }
        });

        dest.SelectedIds.Should().NotBeNull();
        dest.SelectedIds.Should().BeEquivalentTo(new[] { 1, 2 });
    }

    [Fact]
    public void MapFrom_lambda_returning_IEnumerable_of_primitive_with_null_source()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<IenumSrc, IenumDest>()
               .ForMember(d => d.SelectedIds, o => o.MapFrom(s =>
                   s.Children != null ? s.Children.Select(c => c.Id) : new List<int>()));
        }).CreateMapper();

        var dest = mapper.Map<IenumSrc, IenumDest>(new IenumSrc { Children = null });

        dest.SelectedIds.Should().NotBeNull();
        dest.SelectedIds.Should().BeEmpty();
    }

    [Fact]
    public void Nested_type_unmatched_collection_property_is_initialized_to_empty()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NestedInnerSrc, NestedInnerDest>();
            cfg.CreateMap<NestedOuterSrc, NestedOuterDest>();
        }).CreateMapper();

        var dest = mapper.Map<NestedOuterSrc, NestedOuterDest>(new NestedOuterSrc
        {
            Rule = new NestedInnerSrc { Title = "Rule A" }
        });

        dest.Rule.Should().NotBeNull();
        dest.Rule!.Title.Should().Be("Rule A");
        dest.Rule.UnmatchedIds.Should().NotBeNull();
        dest.Rule.UnmatchedIds.Should().BeEmpty();
    }

    [Fact]
    public void Explicitly_ignored_collection_property_keeps_constructor_default()
    {
        // .Ignore() means "user takes responsibility" — the dest property keeps whatever the
        // constructor set it to (null in this case), no auto-init kicks in.
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<IncompatSrc, IncompatDest>()
               .ForMember(d => d.Items, o => o.Ignore());
        }).CreateMapper();

        var dest = mapper.Map<IncompatSrc, IncompatDest>(new IncompatSrc { Items = 42 });

        dest.Items.Should().BeNull();
    }

    [Fact]
    public void Null_source_string_stays_null()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NullStringSrc, NullStringDest>()
               .ForMember(d => d.Name, o => o.MapFrom(s => s.Name));
        }).CreateMapper();

        var dest = mapper.Map<NullStringSrc, NullStringDest>(new NullStringSrc { Name = null });

        dest.Name.Should().BeNull();
    }

    [Fact]
    public void Null_source_dictionary_maps_to_empty()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<NullDictSrc, NullDictDest>()
               .ForMember(d => d.Map, o => o.MapFrom(s => s.Map));
        }).CreateMapper();

        var dest = mapper.Map<NullDictSrc, NullDictDest>(new NullDictSrc { Map = null });

        dest.Map.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void AfterMap_with_context_mapper_invokes_nested_map()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<AmInner, AmInnerVm>();
            cfg.CreateMap<AmSrc, AmDest>()
               .ForMember(d => d.Items, o => o.Ignore())
               .AfterMap((s, t, c) => t.Items = s.Items?.Select(c.Mapper.Map<AmInner, AmInnerVm>).ToList() ?? new());
        }).CreateMapper();

        var dest = mapper.Map<AmSrc, AmDest>(new AmSrc
        {
            Items = new() { new AmInner { Id = 1 }, new AmInner { Id = 2 } }
        });

        dest.Items.Should().HaveCount(2);
        dest.Items[0].Id.Should().Be(1);
        dest.Items[1].Id.Should().Be(2);
    }
}
