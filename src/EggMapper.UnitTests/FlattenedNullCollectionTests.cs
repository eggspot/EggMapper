using System.Collections.Immutable;
using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class FlattenedNullCollectionTests
{
    public class Contact
    {
        public string? Name { get; set; }
        public List<int>? Ids { get; set; }
        public int[]? Numbers { get; set; }
        public HashSet<string>? Tags { get; set; }
        public Dictionary<string, int>? Scores { get; set; }
        public SortedDictionary<string, int>? Ranks { get; set; }
        public Dictionary<string, int>? Limits { get; set; }
    }

    public class Order { public Contact? Contact { get; set; } }

    public class OrderDto
    {
        public string? ContactName { get; set; }
        public List<int>? ContactIds { get; set; }
        public int[]? ContactNumbers { get; set; }
        public IEnumerable<string>? ContactTags { get; set; }
        public Dictionary<string, int>? ContactScores { get; set; }
        public SortedDictionary<string, int>? ContactRanks { get; set; }
        public IReadOnlyDictionary<string, int>? ContactLimits { get; set; }
    }

    public class Shipment { public Order? Order { get; set; } }
    public class ShipmentDto { public List<int>? OrderContactIds { get; set; } }

    public class Batch { public Order? Main { get; set; } public List<Order>? Orders { get; set; } }
    public class BatchDto { public OrderDto? Main { get; set; } public List<OrderDto>? Orders { get; set; } }

    public class Route { public Shipment? First { get; set; } public List<Shipment>? Shipments { get; set; } }
    public class RouteDto { public ShipmentDto? First { get; set; } public List<ShipmentDto>? Shipments { get; set; } }

    public class ImmutableContact { public ImmutableList<int>? Ids { get; set; } }
    public class ImmutableOrder { public ImmutableContact? Contact { get; set; } }
    public class ImmutableOrderDto { public ImmutableList<int>? ContactIds { get; set; } }

    public static TheoryData<bool, bool> FlexibleAndMissingContact => new()
    {
        { false, false }, { false, true }, { true, false }, { true, true }
    };

    private static IMapper CreateMapper(bool flexible, bool allowNullCollections = false) => new MapperConfiguration(cfg =>
    {
        cfg.AllowNullCollections = allowNullCollections;
        var order = cfg.CreateMap<Order, OrderDto>();
        var shipment = cfg.CreateMap<Shipment, ShipmentDto>();
        var batch = cfg.CreateMap<Batch, BatchDto>();
        var route = cfg.CreateMap<Route, RouteDto>();
        if (!flexible) return;
        order.AfterMap((_, _) => { });
        shipment.AfterMap((_, _) => { });
        batch.AfterMap((_, _) => { });
        route.AfterMap((_, _) => { });
    }).CreateMapper();

    private static Order OrderWithoutCollections(bool missingContact)
        => new() { Contact = missingContact ? null : new Contact { Name = "Alice" } };

    private static Order FullOrder() => new()
    {
        Contact = new Contact { Name = "Alice", Ids = new() { 1 }, Scores = new() { ["a"] = 2 } }
    };

    private static void ShouldHaveEmptyCollections(OrderDto dto)
    {
        dto.ContactIds.Should().NotBeNull().And.BeEmpty();
        dto.ContactNumbers.Should().NotBeNull().And.BeEmpty();
        dto.ContactTags.Should().NotBeNull().And.BeEmpty();
        dto.ContactScores.Should().NotBeNull().And.BeEmpty();
        dto.ContactRanks.Should().NotBeNull().And.BeEmpty();
        dto.ContactLimits.Should().NotBeNull().And.BeEmpty();
    }

    private static void ShouldHaveNullCollections(OrderDto dto)
    {
        dto.ContactIds.Should().BeNull();
        dto.ContactNumbers.Should().BeNull();
        dto.ContactTags.Should().BeNull();
        dto.ContactScores.Should().BeNull();
        dto.ContactRanks.Should().BeNull();
        dto.ContactLimits.Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(FlexibleAndMissingContact))]
    public void Map_NullFlattenedCollection_MapsToEmpty(bool flexible, bool missingContact)
        => ShouldHaveEmptyCollections(
            CreateMapper(flexible).Map<Order, OrderDto>(OrderWithoutCollections(missingContact)));

    [Theory]
    [MemberData(nameof(FlexibleAndMissingContact))]
    public void Map_NullFlattenedCollectionWithAllowNullCollections_MapsToNull(bool flexible, bool missingContact)
        => ShouldHaveNullCollections(
            CreateMapper(flexible, allowNullCollections: true).Map<Order, OrderDto>(OrderWithoutCollections(missingContact)));

    [Theory]
    [MemberData(nameof(FlexibleAndMissingContact))]
    public void Map_NullFlattenedCollectionIntoExistingDestination_ReplacesValue(bool flexible, bool missingContact)
    {
        var source = OrderWithoutCollections(missingContact);

        CreateMapper(flexible).Map(source, new OrderDto { ContactIds = new() { 9 } })
            .ContactIds.Should().NotBeNull().And.BeEmpty();
        CreateMapper(flexible, allowNullCollections: true).Map(source, new OrderDto { ContactIds = new() { 9 } })
            .ContactIds.Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(FlexibleAndMissingContact))]
    public void MapList_NullFlattenedCollection_MapsToEmpty(bool flexible, bool missingContact)
        => ShouldHaveEmptyCollections(CreateMapper(flexible)
            .MapList<Order, OrderDto>(new List<Order> { OrderWithoutCollections(missingContact) })
            .Should().ContainSingle().Subject);

    [Theory]
    [MemberData(nameof(FlexibleAndMissingContact))]
    public void Map_NullFlattenedCollectionTwoLevelsDeep_MapsToEmpty(bool flexible, bool missingContact)
    {
        var mapper = CreateMapper(flexible);

        mapper.Map<Shipment, ShipmentDto>(new Shipment { Order = OrderWithoutCollections(missingContact) })
            .OrderContactIds.Should().NotBeNull().And.BeEmpty();
        mapper.Map<Shipment, ShipmentDto>(new Shipment()).OrderContactIds.Should().NotBeNull().And.BeEmpty();
        mapper.Map<Shipment, ShipmentDto>(new Shipment { Order = FullOrder() }).OrderContactIds.Should().Equal(1);
    }

    [Theory]
    [MemberData(nameof(FlexibleAndMissingContact))]
    public void Map_NullFlattenedCollectionInNestedMapAndElement_MapsToEmpty(bool flexible, bool missingContact)
    {
        var order = OrderWithoutCollections(missingContact);

        var dto = CreateMapper(flexible).Map<Batch, BatchDto>(new Batch { Main = order, Orders = new() { order } });

        ShouldHaveEmptyCollections(dto.Main!);
        ShouldHaveEmptyCollections(dto.Orders.Should().ContainSingle().Subject);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_FlattenedMembersInNestedMapAndElement_KeepSourceValues(bool flexible)
    {
        var dto = CreateMapper(flexible).Map<Batch, BatchDto>(new Batch { Main = FullOrder(), Orders = new() { FullOrder() } });

        foreach (var order in new[] { dto.Main!, dto.Orders.Should().ContainSingle().Subject })
        {
            order.ContactName.Should().Be("Alice");
            order.ContactIds.Should().Equal(1);
            order.ContactScores.Should().ContainKey("a");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_FlattenedMembersTwoLevelsDeepInNestedMapAndElement_KeepSourceValues(bool flexible)
    {
        var full = new Shipment { Order = FullOrder() };

        var dto = CreateMapper(flexible).Map<Route, RouteDto>(new Route { First = full, Shipments = new() { full, new Shipment() } });

        dto.First!.OrderContactIds.Should().Equal(1);
        dto.Shipments.Should().HaveCount(2);
        dto.Shipments![0].OrderContactIds.Should().Equal(1);
        dto.Shipments[1].OrderContactIds.Should().NotBeNull().And.BeEmpty();
    }

    [Theory]
    [MemberData(nameof(FlexibleAndMissingContact))]
    public void Map_NullFlattenedCollectionThatCannotBeCreatedEmpty_StaysNull(bool flexible, bool missingContact)
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            var map = cfg.CreateMap<ImmutableOrder, ImmutableOrderDto>();
            if (flexible) map.AfterMap((_, _) => { });
        }).CreateMapper();

        mapper.Map<ImmutableOrder, ImmutableOrderDto>(
                new ImmutableOrder { Contact = missingContact ? null : new ImmutableContact() })
            .ContactIds.Should().BeNull();
    }
}
