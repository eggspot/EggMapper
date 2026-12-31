using System.Collections.ObjectModel;
using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class NullRootCollectionTests
{
    private class Item { public int Id { get; set; } }

    private class ItemDto { public int Id { get; set; } }

    private static IMapper CreateMapper(bool allowNullCollections = false) => new MapperConfiguration(cfg =>
    {
        cfg.AllowNullCollections = allowNullCollections;
        cfg.CreateMap<Item, ItemDto>();
    }).CreateMapper();

    private static void ShouldBeEmpty<TDestination>(IMapper mapper) where TDestination : class
    {
        var result = mapper.Map<TDestination>(null);

        result.Should().NotBeNull();
        ((System.Collections.IEnumerable)result).GetEnumerator().MoveNext().Should().BeFalse();
    }

    [Fact]
    public void Map_NullSource_ReturnsEmptyCollectionOfDestinationType()
    {
        var mapper = CreateMapper();

        ShouldBeEmpty<List<ItemDto>>(mapper);
        ShouldBeEmpty<IEnumerable<ItemDto>>(mapper);
        ShouldBeEmpty<IReadOnlyList<ItemDto>>(mapper);
        ShouldBeEmpty<ItemDto[]>(mapper);
        ShouldBeEmpty<HashSet<ItemDto>>(mapper);
        ShouldBeEmpty<ISet<ItemDto>>(mapper);
        ShouldBeEmpty<ReadOnlyCollection<ItemDto>>(mapper);
        ShouldBeEmpty<List<int>>(mapper);
        ShouldBeEmpty<Dictionary<string, ItemDto>>(mapper);
        ShouldBeEmpty<IDictionary<string, ItemDto>>(mapper);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_NullSource_EveryOverloadFollowsAllowNullCollections(bool allowNull)
    {
        var mapper = CreateMapper(allowNull);
        List<Item>? source = null;

        var results = new[]
        {
            mapper.Map<List<ItemDto>>(source),
            mapper.Map<List<Item>, List<ItemDto>>(source!),
            mapper.Map<List<ItemDto>>(source, _ => { }),
            mapper.Map<List<Item>, List<ItemDto>>(source!, _ => { }),
            mapper.Map(source!, (List<ItemDto>)null!)
        };

        foreach (var result in results)
        {
            if (allowNull) result.Should().BeNull();
            else result.Should().NotBeNull().And.BeEmpty();
        }
    }

    [Fact]
    public void Map_NullSourceTwice_ReturnsSeparateLists()
    {
        var mapper = CreateMapper();

        mapper.Map<List<ItemDto>>(null).Add(new ItemDto());

        mapper.Map<List<ItemDto>>(null).Should().BeEmpty();
    }

    [Fact]
    public void Map_NullSourceOntoExistingCollection_KeepsIt()
    {
        var existing = new List<ItemDto> { new() { Id = 1 } };

        var result = CreateMapper().Map((List<Item>)null!, existing);

        result.Should().BeSameAs(existing);
        result.Should().ContainSingle();
    }

    [Fact]
    public void Map_NullSourceToNonCollection_StillReturnsDefault()
    {
        var mapper = CreateMapper();

        mapper.Map<ItemDto>(null).Should().BeNull();
        mapper.Map<Item, ItemDto>(null!).Should().BeNull();
        mapper.Map<string>(null).Should().BeNull();
        mapper.Map<int>(null).Should().Be(0);
    }
}
