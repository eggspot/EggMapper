using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class SetInterfaceMappingTests
{
    private class Item { public int Id { get; set; } }

    private class ItemDto { public int Id { get; set; } }

    private class SetSource
    {
        public ISet<string>? Tags { get; set; }
        public ISet<Item>? Items { get; set; }
    }

    private class ListSource
    {
        public List<string>? Tags { get; set; }
        public List<Item>? Items { get; set; }
    }

    private class Dest
    {
        public ISet<string>? Tags { get; set; }
        public ISet<ItemDto>? Items { get; set; }
    }

    private record RecordDest(ISet<string>? Tags);

    private static IMapper CreateMapper(bool flexible) => new MapperConfiguration(cfg =>
    {
        cfg.CreateMap<Item, ItemDto>();
        cfg.CreateMap<SetSource, RecordDest>();
        var fromSet = cfg.CreateMap<SetSource, Dest>();
        var fromList = cfg.CreateMap<ListSource, Dest>();
        if (!flexible) return;
        fromSet.BeforeMap((_, _) => { });
        fromList.BeforeMap((_, _) => { });
    }).CreateMapper();

    private static void ShouldHaveMapped(Dest dest)
    {
        dest.Tags.Should().BeEquivalentTo("a", "b");
        dest.Items.Should().ContainSingle().Which.Id.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_SetMember_ToSetMember(bool flexible)
    {
        var source = new SetSource { Tags = new HashSet<string> { "a", "b" }, Items = new HashSet<Item> { new() { Id = 1 } } };

        var dest = CreateMapper(flexible).Map<Dest>(source);

        ShouldHaveMapped(dest);
        dest.Tags.Should().NotBeSameAs(source.Tags);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_ListMember_ToSetMember_DropsDuplicates(bool flexible)
        => ShouldHaveMapped(CreateMapper(flexible).Map<Dest>(
            new ListSource { Tags = new() { "a", "b", "a" }, Items = new() { new() { Id = 1 } } }));

    [Fact]
    public void Map_SetMember_ToRecordParameter()
        => CreateMapper(false).Map<RecordDest>(new SetSource { Tags = new HashSet<string> { "a" } })
            .Tags.Should().BeEquivalentTo("a");

    [Fact]
    public void MapList_SetMember_ToSetMember()
        => CreateMapper(false).MapList<SetSource, Dest>(new List<SetSource> { new() { Tags = new HashSet<string> { "a" } } })
            .Should().ContainSingle().Which.Tags.Should().BeEquivalentTo("a");

    [Fact]
    public void Map_CollectionItself_ToSetInterface()
        => CreateMapper(false).Map<ISet<ItemDto>>(new List<Item> { new() { Id = 1 } })
            .Should().ContainSingle().Which.Id.Should().Be(1);

    [Fact]
    public void Map_NullSetMember_BecomesEmptySet()
        => CreateMapper(false).Map<Dest>(new SetSource()).Tags.Should().NotBeNull().And.BeEmpty();
}
