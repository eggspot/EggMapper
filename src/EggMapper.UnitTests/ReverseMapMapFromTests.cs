using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class ReverseMapMapFromTests
{
    private class Child { public int X { get; set; } }

    private class ChildDto { public int X { get; set; } }

    private class Entity
    {
        public string? Id { get; set; }
        public string? RefId { get; set; }
        public string? Name { get; set; }
        public string? Text { get; set; }
        public string ReadOnly => "read-only";
        public Child? Child { get; set; }
        public List<Child>? Children { get; set; }
    }

    private class Dto
    {
        public string? Id { get; set; }
        public string? Key { get; set; }
        public string? Code { get; set; }
        public string? Name { get; set; }
        public int Number { get; set; }
        public ChildDto? Nested { get; set; }
        public List<ChildDto>? NestedList { get; set; }
    }

    private static Entity Reverse(Action<IMappingExpression<Entity, Dto>> configure, Dto dto, bool reverseFirst = false)
        => new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<Child, ChildDto>().ReverseMap();
            var map = cfg.CreateMap<Entity, Dto>();
            if (reverseFirst) map.ReverseMap();
            configure(map);
            if (!reverseFirst) map.ReverseMap();
        }).CreateMapper().Map<Entity>(dto);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReverseMap_InvertsMapFromOfOneProperty(bool reverseFirst)
    {
        var entity = Reverse(m => m.ForMember(d => d.Key, o => o.MapFrom(s => s.RefId)),
            new Dto { Id = "id", Key = "key" }, reverseFirst);

        entity.RefId.Should().Be("key");
        entity.Id.Should().Be("id");
    }

    [Fact]
    public void ReverseMap_InvertsMapFromByName()
        => Reverse(m => m.ForMember(d => d.Key, o => o.MapFrom("RefId")), new Dto { Key = "key" }).RefId.Should().Be("key");

    [Fact]
    public void ReverseMap_InvertedMember_WinsOverTheSameName()
        => Reverse(m => m.ForMember(d => d.Key, o => o.MapFrom(s => s.Id)), new Dto { Id = "id", Key = "key" })
            .Id.Should().Be("key");

    [Fact]
    public void ReverseMap_TwoMembersFromTheSameProperty_LastWins()
        => Reverse(m => m.ForMember(d => d.Key, o => o.MapFrom(s => s.RefId)).ForMember(d => d.Code, o => o.MapFrom(s => s.RefId)),
            new Dto { Key = "key", Code = "code" }).RefId.Should().Be("code");

    [Fact]
    public void ReverseMap_InvertedMember_ConvertsItsType()
        => Reverse(m => m.ForMember(d => d.Number, o => o.MapFrom(s => s.Text)), new Dto { Number = 5 }).Text.Should().Be("5");

    [Fact]
    public void ReverseMap_InvertedNestedMembers_UseTheirOwnMaps()
    {
        var entity = Reverse(
            m => m.ForMember(d => d.Nested, o => o.MapFrom(s => s.Child)).ForMember(d => d.NestedList, o => o.MapFrom(s => s.Children)),
            new Dto { Nested = new() { X = 1 }, NestedList = new() { new() { X = 2 } } });

        entity.Child!.X.Should().Be(1);
        entity.Children.Should().ContainSingle().Which.X.Should().Be(2);
    }

    [Fact]
    public void ReverseMap_ComputedReadOnlyAndIgnoredMembers_AreNotInverted()
    {
        var entity = Reverse(m => m
                .ForMember(d => d.Key, o => o.MapFrom(s => s.RefId + "!"))
                .ForMember(d => d.Code, o => o.MapFrom(s => s.ReadOnly))
                .ForMember(d => d.Name, o => o.Ignore()),
            new Dto { Key = "key", Code = "code", Name = "name" });

        entity.RefId.Should().BeNull();
        entity.Name.Should().Be("name");
    }

    [Fact]
    public void ReverseMap_ExplicitReverseCreateMap_StillWins()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<Entity, Dto>().ForMember(d => d.Key, o => o.MapFrom(s => s.RefId)).ReverseMap();
            cfg.CreateMap<Dto, Entity>();
        }).CreateMapper();

        mapper.Map<Entity>(new Dto { Key = "key" }).RefId.Should().BeNull();
    }
}
