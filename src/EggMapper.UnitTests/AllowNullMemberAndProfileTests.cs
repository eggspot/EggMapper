using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class AllowNullMemberAndProfileTests
{
    public class ListSource { public string? Name { get; set; } public List<int>? Ids { get; set; } public List<int>? Others { get; set; } }
    public class ListDest { public string? Name { get; set; } public List<int>? Ids { get; set; } public List<int>? Others { get; set; } }

    public class SetSource { public HashSet<int>? Ids { get; set; } public Dictionary<string, int>? Scores { get; set; } public Dictionary<string, int>? Others { get; set; } }
    public class SetDest { public HashSet<int>? Ids { get; set; } public Dictionary<string, int>? Scores { get; set; } public Dictionary<string, int>? Others { get; set; } }

    public class ScoreSource { public Dictionary<string, int>? Scores { get; set; } }
    public class ScoreDest { public Dictionary<string, int>? Scores { get; set; } }

    public class ParentSource
    {
        public List<int>? Ids { get; set; }
        public Dictionary<string, int>? Scores { get; set; }
        public ScoreSource? Child { get; set; }
        public ListSource? ListChild { get; set; }
        public List<ScoreSource>? Children { get; set; }
    }

    public class ParentDest
    {
        public List<int>? Ids { get; set; }
        public Dictionary<string, int>? Scores { get; set; }
        public ScoreDest? Child { get; set; }
        public ListDest? ListChild { get; set; }
        public List<ScoreDest>? Children { get; set; }
    }

    public class FlatSource { public ListSource? Inner { get; set; } }
    public class FlatDest { public List<int>? InnerIds { get; set; } public List<int>? InnerOthers { get; set; } }

    public class DerivedSource : ListSource { }
    public class DerivedDest : ListDest { }

    public class ExtraDest { public List<int>? Missing { get; set; } }

    private static IMapper Create(Action<IMapperConfigurationExpression> configure)
        => new MapperConfiguration(configure).CreateMapper();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllowNull_KeepsOnlyThatMemberNull(bool flexible)
    {
        var mapper = Create(cfg =>
        {
            var map = cfg.CreateMap<ListSource, ListDest>().ForMember(d => d.Ids, o => o.AllowNull());
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<ListSource, ListDest>(new ListSource { Name = "Alice" });

        dest.Name.Should().Be("Alice");
        dest.Ids.Should().BeNull();
        dest.Others.Should().NotBeNull().And.BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllowNull_NonNullSource_StillMapsByConvention(bool flexible)
    {
        var mapper = Create(cfg =>
        {
            var map = cfg.CreateMap<ListSource, ListDest>();
            map.ForAllMembers(o => o.AllowNull());
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<ListSource, ListDest>(new ListSource { Name = "Alice", Ids = new() { 1 } });

        dest.Name.Should().Be("Alice");
        dest.Ids.Should().Equal(1);
        dest.Others.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllowNull_SetsAndDictionaries_KeepNull(bool flexible)
    {
        var mapper = Create(cfg =>
        {
            var map = cfg.CreateMap<SetSource, SetDest>()
                .ForMember(d => d.Ids, o => o.AllowNull())
                .ForMember(d => d.Scores, o => o.AllowNull());
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<SetSource, SetDest>(new SetSource());

        dest.Ids.Should().BeNull();
        dest.Scores.Should().BeNull();
        dest.Others.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void AllowNull_WithMapFrom_KeepsNull()
    {
        var mapper = Create(cfg => cfg.CreateMap<ListSource, ListDest>()
            .ForMember(d => d.Ids, o => { o.MapFrom(s => s.Others); o.AllowNull(); })
            .ForMember(d => d.Others, o => { o.AllowNull(); o.MapFrom("Ids"); }));

        var empty = mapper.Map<ListSource, ListDest>(new ListSource());
        var filled = mapper.Map<ListSource, ListDest>(new ListSource { Ids = new() { 1 }, Others = new() { 2 } });

        empty.Ids.Should().BeNull();
        empty.Others.Should().BeNull();
        filled.Ids.Should().Equal(2);
        filled.Others.Should().Equal(1);
    }

    [Fact]
    public void AllowNull_NullSubstitute_Wins()
    {
        var mapper = Create(cfg => cfg.CreateMap<ListSource, ListDest>()
            .ForMember(d => d.Ids, o => { o.AllowNull(); o.NullSubstitute(new List<int> { 9 }); }));

        mapper.Map<ListSource, ListDest>(new ListSource()).Ids.Should().Equal(9);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllowNull_FlattenedMember_KeepsNullAndStillMaps(bool flexible)
    {
        var mapper = Create(cfg =>
        {
            var map = cfg.CreateMap<FlatSource, FlatDest>().ForMember(d => d.InnerIds, o => o.AllowNull());
            if (flexible) map.AfterMap((_, _) => { });
        });

        var nullParent = mapper.Map<FlatSource, FlatDest>(new FlatSource());
        var nullLeaf = mapper.Map<FlatSource, FlatDest>(new FlatSource { Inner = new ListSource() });
        var filled = mapper.Map<FlatSource, FlatDest>(new FlatSource { Inner = new ListSource { Ids = new() { 1 } } });

        nullParent.InnerIds.Should().BeNull();
        nullParent.InnerOthers.Should().NotBeNull().And.BeEmpty();
        nullLeaf.InnerIds.Should().BeNull();
        nullLeaf.InnerOthers.Should().NotBeNull().And.BeEmpty();
        filled.InnerIds.Should().Equal(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllowNull_OnParent_DoesNotReachNestedMaps(bool flexible)
    {
        var mapper = Create(cfg =>
        {
            cfg.CreateMap<ScoreSource, ScoreDest>();
            cfg.CreateMap<ListSource, ListDest>();
            var map = cfg.CreateMap<ParentSource, ParentDest>();
            map.ForAllMembers(o => o.AllowNull());
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<ParentSource, ParentDest>(new ParentSource
        {
            Child = new(), ListChild = new(), Children = new() { new() }
        });

        dest.Ids.Should().BeNull();
        dest.Scores.Should().BeNull();
        dest.Child!.Scores.Should().NotBeNull().And.BeEmpty();
        dest.ListChild!.Ids.Should().NotBeNull().And.BeEmpty();
        dest.Children.Should().ContainSingle().Which.Scores.Should().NotBeNull().And.BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AllowNull_OnNestedMap_DoesNotReachParent(bool flexible)
    {
        var mapper = Create(cfg =>
        {
            cfg.CreateMap<ScoreSource, ScoreDest>().ForMember(d => d.Scores, o => o.AllowNull());
            cfg.CreateMap<ListSource, ListDest>().ForMember(d => d.Ids, o => o.AllowNull());
            var map = cfg.CreateMap<ParentSource, ParentDest>();
            if (flexible) map.AfterMap((_, _) => { });
        });

        var dest = mapper.Map<ParentSource, ParentDest>(new ParentSource
        {
            Child = new(), ListChild = new(), Children = new() { new(), new() { Scores = new() { ["a"] = 1 } } }
        });

        dest.Ids.Should().NotBeNull().And.BeEmpty();
        dest.Scores.Should().NotBeNull().And.BeEmpty();
        dest.Child!.Scores.Should().BeNull();
        dest.ListChild!.Ids.Should().BeNull();
        dest.ListChild.Others.Should().NotBeNull().And.BeEmpty();
        dest.Children![0].Scores.Should().BeNull();
        dest.Children[1].Scores.Should().ContainKey("a");
    }

    [Fact]
    public void AllowNull_MapList_KeepsNull()
    {
        var mapper = Create(cfg => cfg.CreateMap<ListSource, ListDest>().ForMember(d => d.Ids, o => o.AllowNull()));

        var result = mapper.MapList<ListSource, ListDest>(new List<ListSource> { new(), new() { Ids = new() { 1 } } });

        result[0].Ids.Should().BeNull();
        result[0].Others.Should().NotBeNull().And.BeEmpty();
        result[1].Ids.Should().Equal(1);
    }

    [Fact]
    public void AllowNull_IncludeBase_IsInherited()
    {
        var mapper = Create(cfg =>
        {
            cfg.CreateMap<ListSource, ListDest>().ForMember(d => d.Ids, o => o.AllowNull());
            cfg.CreateMap<DerivedSource, DerivedDest>().IncludeBase<ListSource, ListDest>();
        });

        var dest = mapper.Map<DerivedSource, DerivedDest>(new DerivedSource { Others = new() { 1 } });

        dest.Ids.Should().BeNull();
        dest.Others.Should().Equal(1);
    }

    [Fact]
    public void AllowNull_Patch_StillMapsMember()
    {
        var mapper = Create(cfg => cfg.CreateMap<ListSource, ListDest>().ForMember(d => d.Name, o => o.AllowNull()));

        mapper.Patch(new ListSource { Name = "new" }, new ListDest { Name = "old" }).Name.Should().Be("new");
    }

    [Fact]
    public void AllowNull_MemberWithoutSource_IsStillReportedAsUnmapped()
    {
        var config = new MapperConfiguration(cfg =>
            cfg.CreateMap<ListSource, ExtraDest>().ForMember(d => d.Missing, o => o.AllowNull()));

        config.Invoking(c => c.AssertConfigurationIsValid())
            .Should().Throw<InvalidOperationException>().WithMessage("*Missing*");
    }

    private sealed class NullListProfile : Profile
    {
        public NullListProfile()
        {
            CreateMap<ListSource, ListDest>().ReverseMap();
            CreateMap<ScoreSource, ScoreDest>();
            AllowNullCollections = true;
        }
    }

    private sealed class EmptyListProfile : Profile
    {
        public EmptyListProfile()
        {
            AllowNullCollections = false;
            CreateMap<ListSource, ListDest>().ForMember(d => d.Others, o => o.AllowNull());
        }
    }

    private sealed class ParentProfile : Profile
    {
        public ParentProfile() => CreateMap<ParentSource, ParentDest>();
    }

    private sealed class FlexibleParentProfile : Profile
    {
        public FlexibleParentProfile() => CreateMap<ParentSource, ParentDest>().AfterMap((_, _) => { });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ProfileAllowNullCollections_AppliesOnlyToItsOwnMaps(bool flexible)
    {
        var mapper = Create(cfg =>
        {
            cfg.AddProfile<NullListProfile>();
            if (flexible) cfg.AddProfile<FlexibleParentProfile>();
            else cfg.AddProfile<ParentProfile>();
        });

        var dest = mapper.Map<ParentSource, ParentDest>(new ParentSource
        {
            Child = new(), ListChild = new(), Children = new() { new() }
        });

        dest.Ids.Should().NotBeNull().And.BeEmpty();
        dest.Scores.Should().NotBeNull().And.BeEmpty();
        dest.Child!.Scores.Should().BeNull();
        dest.ListChild!.Ids.Should().BeNull();
        dest.Children.Should().ContainSingle().Which.Scores.Should().BeNull();
        mapper.Map<ListDest, ListSource>(new ListDest()).Ids.Should().BeNull();
    }

    [Fact]
    public void ProfileAllowNullCollections_False_OverridesConfigurationButNotTheMember()
    {
        var mapper = Create(cfg =>
        {
            cfg.AllowNullCollections = true;
            cfg.AddProfile<EmptyListProfile>();
            cfg.CreateMap<ScoreSource, ScoreDest>();
        });

        var dest = mapper.Map<ListSource, ListDest>(new ListSource());

        dest.Ids.Should().NotBeNull().And.BeEmpty();
        dest.Others.Should().BeNull();
        mapper.Map<ScoreSource, ScoreDest>(new ScoreSource()).Scores.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ProfileAllowNullCollections_NotSet_UsesConfigurationWhenSetAfterAddProfile(bool allowNull)
    {
        var mapper = Create(cfg =>
        {
            cfg.AddProfile<ParentProfile>();
            cfg.AllowNullCollections = allowNull;
        });

        (mapper.Map<ParentSource, ParentDest>(new ParentSource()).Ids == null).Should().Be(allowNull);
    }
}
