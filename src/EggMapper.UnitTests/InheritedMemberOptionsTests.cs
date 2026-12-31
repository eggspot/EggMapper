using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class InheritedMemberOptionsTests
{
    public class Source { public string? Name { get; set; } public string? Other { get; set; } public List<int>? Ids { get; set; } public List<int>? OtherIds { get; set; } }
    public class DerivedSource : Source { }
    public class MostDerivedSource : DerivedSource { }

    public class Dest { public string? Name { get; set; } = "initial"; public List<int>? Ids { get; set; } }
    public class DerivedDest : Dest { }
    public class MostDerivedDest : DerivedDest { }

    private static DerivedDest Map(
        Action<IMappingExpression<Source, Dest>> configureBase,
        Action<IMappingExpression<DerivedSource, DerivedDest>> configureDerived,
        DerivedSource source,
        bool includeAllDerived = false)
        => new MapperConfiguration(cfg =>
        {
            var baseMap = cfg.CreateMap<Source, Dest>();
            configureBase(baseMap);
            var derivedMap = cfg.CreateMap<DerivedSource, DerivedDest>();
            if (includeAllDerived) baseMap.IncludeAllDerived();
            else derivedMap.IncludeBase<Source, Dest>();
            configureDerived(derivedMap);
        }).CreateMapper().Map<DerivedSource, DerivedDest>(source);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DerivedCondition_KeepsInheritedMapFrom(bool includeAllDerived)
        => Map(
            map => map.ForMember(d => d.Name, o => o.MapFrom(s => s.Other)),
            map => map.ForMember(d => d.Name, o => o.Condition(_ => true)),
            new DerivedSource { Name = "name", Other = "other" },
            includeAllDerived).Name.Should().Be("other");

    [Fact]
    public void DerivedNullSubstitute_KeepsInheritedMapFrom()
    {
        DerivedDest MapWith(string? other) => Map(
            map => map.ForMember(d => d.Name, o => o.MapFrom(s => s.Other)),
            map => map.ForMember(d => d.Name, o => o.NullSubstitute("substitute")),
            new DerivedSource { Name = "name", Other = other });

        MapWith("other").Name.Should().Be("other");
        MapWith(null).Name.Should().Be("substitute");
    }

    [Fact]
    public void DerivedAllowNull_KeepsInheritedMapFrom()
    {
        DerivedDest MapWith(List<int>? otherIds) => Map(
            map => map.ForMember(d => d.Ids, o => o.MapFrom(s => s.OtherIds)),
            map => map.ForMember(d => d.Ids, o => o.AllowNull()),
            new DerivedSource { Ids = new() { 1 }, OtherIds = otherIds });

        MapWith(new() { 2 }).Ids.Should().Equal(2);
        MapWith(null).Ids.Should().BeNull();
    }

    [Fact]
    public void DerivedMapFrom_KeepsInheritedAllowNull()
        => Map(
            map => map.ForMember(d => d.Ids, o => o.AllowNull()),
            map => map.ForMember(d => d.Ids, o => o.MapFrom(s => s.OtherIds)),
            new DerivedSource { Ids = new() { 1 } }).Ids.Should().BeNull();

    [Fact]
    public void DerivedOption_KeepsInheritedIgnore()
        => Map(
            map => map.ForMember(d => d.Name, o => o.Ignore()),
            map => map.ForMember(d => d.Name, o => o.NullSubstitute("substitute")),
            new DerivedSource { Name = "name" }).Name.Should().Be("initial");

    [Fact]
    public void DerivedMapFrom_OverridesInheritedIgnore()
        => Map(
            map => map.ForMember(d => d.Name, o => o.Ignore()),
            map => map.ForMember(d => d.Name, o => o.MapFrom(s => s.Other)),
            new DerivedSource { Name = "name", Other = "other" }).Name.Should().Be("other");

    [Fact]
    public void DerivedIgnore_OverridesInheritedMapFrom()
        => Map(
            map => map.ForMember(d => d.Name, o => o.MapFrom(s => s.Other)),
            map => map.ForMember(d => d.Name, o => o.Ignore()),
            new DerivedSource { Other = "other" }).Name.Should().Be("initial");

    [Fact]
    public void DerivedMapFrom_KeepsInheritedCondition()
        => Map(
            map => map.ForMember(d => d.Name, o => o.Condition(_ => false)),
            map => map.ForMember(d => d.Name, o => o.MapFrom(s => s.Other)),
            new DerivedSource { Other = "other" }).Name.Should().Be("initial");

    [Fact]
    public void DerivedCondition_ReplacesInheritedCondition()
        => Map(
            map => map.ForMember(d => d.Name, o => o.Condition(_ => false)),
            map => map.ForMember(d => d.Name, o => o.Condition((_, _, value) => value == "name")),
            new DerivedSource { Name = "name" }).Name.Should().Be("name");

    [Fact]
    public void Options_MergeAcrossThreeLevelsWithoutChangingTheBaseMap()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<Source, Dest>().ForMember(d => d.Name, o => o.MapFrom(s => s.Other));
            cfg.CreateMap<DerivedSource, DerivedDest>().IncludeBase<Source, Dest>()
                .ForMember(d => d.Name, o => o.NullSubstitute("substitute"));
            cfg.CreateMap<MostDerivedSource, MostDerivedDest>().IncludeBase<DerivedSource, DerivedDest>()
                .ForMember(d => d.Name, o => o.Condition(s => s.Name != "skip"));
        }).CreateMapper();

        mapper.Map<MostDerivedSource, MostDerivedDest>(new MostDerivedSource { Other = "other" }).Name.Should().Be("other");
        mapper.Map<MostDerivedSource, MostDerivedDest>(new MostDerivedSource()).Name.Should().Be("substitute");
        mapper.Map<MostDerivedSource, MostDerivedDest>(new MostDerivedSource { Name = "skip" }).Name.Should().Be("initial");
        mapper.Map<DerivedSource, DerivedDest>(new DerivedSource { Name = "skip" }).Name.Should().Be("substitute");
        mapper.Map<Source, Dest>(new Source()).Name.Should().BeNull();
    }
}
