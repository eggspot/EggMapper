using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EggMapper.UnitTests;

public class NullCollectionOptionsTests
{
    public class Item { public int Id { get; set; } }
    public class ItemDto { public int Id { get; set; } }

    public class Source
    {
        public string? Name { get; set; }
        public List<int>? Ids { get; set; }
        public int[]? Numbers { get; set; }
        public IEnumerable<string>? Tags { get; set; }
        public HashSet<string>? Keys { get; set; }
        public List<Item>? Items { get; set; }
        public Dictionary<string, int>? Scores { get; set; }
    }

    public class Dest
    {
        public string? Name { get; set; }
        public List<int>? Ids { get; set; }
        public int[]? Numbers { get; set; }
        public IEnumerable<string>? Tags { get; set; }
        public HashSet<string>? Keys { get; set; }
        public List<ItemDto>? Items { get; set; }
        public Dictionary<string, int>? Scores { get; set; }
        public List<int>? Unmatched { get; set; }
        public string[]? UnmatchedArray { get; set; }
    }

    public class ListSource { public string? Name { get; set; } public List<int>? Ids { get; set; } }
    public class ListDest
    {
        public string? Name { get; set; }
        public List<int>? Ids { get; set; }
        public List<int>? Unmatched { get; set; }
    }

    public class InitializedDest
    {
        public List<int>? Ids { get; set; } = new();
        public List<int>? Unmatched { get; set; } = new() { 7 };
    }

    public class InnerSource { public string? Title { get; set; } }
    public class InnerDest { public string? Title { get; set; } public List<int>? Unmatched { get; set; } }
    public class OuterSource { public InnerSource? Inner { get; set; } public List<InnerSource>? Children { get; set; } }
    public class OuterDest { public InnerDest? Inner { get; set; } public List<InnerDest>? Children { get; set; } }

    public class Box<T> { public List<T>? Values { get; set; } }
    public class BoxDto<T> { public List<T>? Values { get; set; } public List<T>? Unmatched { get; set; } }

    private static IMapper KeepNull(Action<IMapperConfigurationExpression> configure) => new MapperConfiguration(cfg =>
    {
        cfg.AllowNullCollections = true;
        cfg.InitializeUnmatchedCollections = false;
        configure(cfg);
    }).CreateMapper();

    private static void ShouldHaveOnlyNullCollections(Dest dest)
    {
        dest.Name.Should().Be("Alice");
        dest.Ids.Should().BeNull();
        dest.Numbers.Should().BeNull();
        dest.Tags.Should().BeNull();
        dest.Keys.Should().BeNull();
        dest.Items.Should().BeNull();
        dest.Scores.Should().BeNull();
        dest.Unmatched.Should().BeNull();
        dest.UnmatchedArray.Should().BeNull();
    }

    [Fact]
    public void Options_Default_KeepCurrentBehavior()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.AllowNullCollections.Should().BeFalse();
            cfg.InitializeUnmatchedCollections.Should().BeTrue();
            cfg.CreateMap<Item, ItemDto>();
            cfg.CreateMap<Source, Dest>();
        }).CreateMapper();

        var dest = mapper.Map<Source, Dest>(new Source());

        dest.Ids.Should().NotBeNull().And.BeEmpty();
        dest.Numbers.Should().NotBeNull().And.BeEmpty();
        dest.Tags.Should().NotBeNull().And.BeEmpty();
        dest.Keys.Should().NotBeNull().And.BeEmpty();
        dest.Items.Should().NotBeNull().And.BeEmpty();
        dest.Scores.Should().NotBeNull().And.BeEmpty();
        dest.Unmatched.Should().NotBeNull().And.BeEmpty();
        dest.UnmatchedArray.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void Options_ContextFreePath_KeepNull()
    {
        var mapper = KeepNull(cfg => cfg.CreateMap<ListSource, ListDest>());

        var dest = mapper.Map<ListSource, ListDest>(new ListSource { Name = "Alice" });

        dest.Name.Should().Be("Alice");
        dest.Ids.Should().BeNull();
        dest.Unmatched.Should().BeNull();
    }

    [Fact]
    public void Options_TypedPath_KeepNull()
    {
        var mapper = KeepNull(cfg =>
        {
            cfg.CreateMap<Item, ItemDto>();
            cfg.CreateMap<Source, Dest>();
        });

        ShouldHaveOnlyNullCollections(mapper.Map<Source, Dest>(new Source { Name = "Alice" }));
    }

    [Fact]
    public void Options_FlexiblePath_KeepNull()
    {
        var mapper = KeepNull(cfg =>
        {
            cfg.CreateMap<Item, ItemDto>();
            cfg.CreateMap<Source, Dest>().AfterMap((_, _) => { });
        });

        ShouldHaveOnlyNullCollections(mapper.Map<Source, Dest>(new Source { Name = "Alice" }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllowNullCollections_NonNullSource_StillMapsElements(bool flexible)
    {
        var mapper = KeepNull(cfg =>
        {
            cfg.CreateMap<Item, ItemDto>();
            var map = cfg.CreateMap<Source, Dest>();
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<Source, Dest>(new Source
        {
            Ids = new() { 1 },
            Numbers = Array.Empty<int>(),
            Keys = new() { "k" },
            Items = new() { new Item { Id = 5 } },
            Scores = new() { ["a"] = 1 }
        });

        dest.Ids.Should().Equal(1);
        dest.Numbers.Should().NotBeNull().And.BeEmpty();
        dest.Keys.Should().BeEquivalentTo("k");
        dest.Items.Should().ContainSingle().Which.Id.Should().Be(5);
        dest.Scores.Should().ContainKey("a");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Options_AreIndependent(bool allowNull)
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.AllowNullCollections = allowNull;
            cfg.InitializeUnmatchedCollections = allowNull;
            cfg.CreateMap<ListSource, ListDest>();
        }).CreateMapper();

        var dest = mapper.Map<ListSource, ListDest>(new ListSource());

        (dest.Ids == null).Should().Be(allowNull);
        (dest.Unmatched == null).Should().Be(!allowNull);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Options_InitializedDestination_NullsMatchedAndKeepsUnmatched(bool flexible)
    {
        var mapper = KeepNull(cfg =>
        {
            var map = cfg.CreateMap<ListSource, InitializedDest>();
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<ListSource, InitializedDest>(new ListSource());

        dest.Ids.Should().BeNull();
        dest.Unmatched.Should().Equal(7);
    }

    [Fact]
    public void AllowNullCollections_ExistingDestination_IsSetToNull()
    {
        var mapper = KeepNull(cfg => cfg.CreateMap<ListSource, ListDest>());
        var existing = new ListDest { Ids = new() { 1 }, Unmatched = new() { 2 } };

        mapper.Map(new ListSource(), existing);

        existing.Ids.Should().BeNull();
        existing.Unmatched.Should().Equal(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InitializeUnmatchedCollections_False_AppliesToNestedMapsAndElements(bool flexible)
    {
        var mapper = KeepNull(cfg =>
        {
            cfg.CreateMap<InnerSource, InnerDest>();
            var map = cfg.CreateMap<OuterSource, OuterDest>();
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<OuterSource, OuterDest>(new OuterSource
        {
            Inner = new InnerSource { Title = "a" },
            Children = new() { new InnerSource { Title = "b" } }
        });

        dest.Inner!.Title.Should().Be("a");
        dest.Inner.Unmatched.Should().BeNull();
        dest.Children.Should().ContainSingle().Which.Unmatched.Should().BeNull();
    }

    [Fact]
    public void AllowNullCollections_MapList_KeepsNull()
    {
        var mapper = KeepNull(cfg => cfg.CreateMap<ListSource, ListDest>());

        var result = mapper.MapList<ListSource, ListDest>(new List<ListSource> { new() { Name = "Alice" } });

        result.Should().ContainSingle().Which.Ids.Should().BeNull();
    }

    [Fact]
    public void AllowNullCollections_MapFromReturningNull_KeepsNull()
    {
        var mapper = KeepNull(cfg => cfg.CreateMap<ListSource, ListDest>()
            .ForMember(d => d.Ids, o => o.MapFrom(s => s.Ids))
            .ForMember(d => d.Unmatched, o => o.MapFrom((s, d, m, ctx) => (List<int>?)null)));

        var dest = mapper.Map<ListSource, ListDest>(new ListSource());

        dest.Ids.Should().BeNull();
        dest.Unmatched.Should().BeNull();
    }

    [Fact]
    public void AllowNullCollections_NullSubstitute_Wins()
    {
        var mapper = KeepNull(cfg => cfg.CreateMap<ListSource, ListDest>()
            .ForMember(d => d.Ids, o => o.NullSubstitute(new List<int> { 9 })));

        mapper.Map<ListSource, ListDest>(new ListSource()).Ids.Should().Equal(9);
    }

    [Fact]
    public void Options_OpenGenericMap_KeepNull()
    {
        var mapper = KeepNull(cfg => cfg.CreateMap(typeof(Box<>), typeof(BoxDto<>)));

        var dest = mapper.Map<Box<int>, BoxDto<int>>(new Box<int>());

        dest.Values.Should().BeNull();
        dest.Unmatched.Should().BeNull();
    }

    private sealed class ListProfile : Profile
    {
        public ListProfile() => CreateMap<ListSource, ListDest>();
    }

    [Fact]
    public void Options_ProfileThroughDependencyInjection_KeepNull()
    {
        using var provider = new ServiceCollection()
            .AddEggMapper(cfg =>
            {
                cfg.AllowNullCollections = true;
                cfg.InitializeUnmatchedCollections = false;
                cfg.AddProfile<ListProfile>();
            })
            .BuildServiceProvider();

        var dest = provider.GetRequiredService<IMapper>().Map<ListSource, ListDest>(new ListSource());

        dest.Ids.Should().BeNull();
        dest.Unmatched.Should().BeNull();
    }
}
