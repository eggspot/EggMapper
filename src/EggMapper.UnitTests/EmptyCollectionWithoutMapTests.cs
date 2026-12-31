using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class EmptyCollectionWithoutMapTests
{
    private class Item { public int Id { get; set; } }

    private class ItemDto { public int Id { get; set; } }

    private static readonly IMapper Mapper = new MapperConfiguration(_ => { }).CreateMapper();

    private static IEnumerable<Item> Lazy(params Item[] items)
    {
        foreach (var item in items) yield return item;
    }

    [Fact]
    public void Map_EmptySourceWithoutElementMap_ReturnsEmptyCollection()
    {
        var source = new List<Item>();

        Mapper.Map<IEnumerable<ItemDto>>(source).Should().NotBeNull().And.BeEmpty();
        Mapper.Map<ItemDto[]>(source).Should().NotBeNull().And.BeEmpty();
        Mapper.Map<HashSet<ItemDto>>(source).Should().NotBeNull().And.BeEmpty();
        Mapper.Map<List<Item>, List<ItemDto>>(source).Should().NotBeNull().And.BeEmpty();
        Mapper.Map<IEnumerable<Item>, List<ItemDto>>(Lazy()).Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void Map_NonEmptySourceWithoutElementMap_StillThrows()
    {
        var list = () => Mapper.Map<List<ItemDto>>(new List<Item> { new() });
        var lazy = () => Mapper.Map<IEnumerable<Item>, List<ItemDto>>(Lazy(new Item()));

        list.Should().Throw<InvalidOperationException>().WithMessage("*CreateMap<Item, ItemDto>()*");
        lazy.Should().Throw<MappingException>().WithInnerException<InvalidOperationException>();
    }
}
