using System.Collections.Immutable;
using FluentAssertions;
using Xunit;

namespace EggMapper.UnitTests;

public class NullHandlingParityTests
{
    public class Named { public string? Name { get; set; } }

    public class NamedDto
    {
        public string? Name { get; set; }
        public List<int>? Unmatched { get; set; }
        public int[]? UnmatchedArray { get; set; }
        public ImmutableList<int>? UnmatchedImmutable { get; set; }
        public List<int>? Initialized { get; set; } = new() { 7 };
    }

    public class Scores { public Dictionary<string, int>? Values { get; set; } }
    public class ScoresDto { public Dictionary<string, int>? Values { get; set; } }
    public class ScoresInterfaceDto { public IDictionary<string, int>? Values { get; set; } }
    public class ScoresReadOnlyDto { public IReadOnlyDictionary<string, int>? Values { get; set; } }
    public class ScoresSortedDto { public SortedDictionary<string, int>? Values { get; set; } }

    public class Team { public Scores? Main { get; set; } public List<Scores>? History { get; set; } }
    public class TeamDto { public ScoresDto? Main { get; set; } public List<ScoresDto>? History { get; set; } }

    public enum Level { Low, High }

    public class Address { public string? Code { get; set; } public int Floor { get; set; } }

    public class Customer
    {
        public string? Name { get; set; }
        public int Age { get; set; }
        public int? Points { get; set; }
        public int? Rank { get; set; }
        public DateTime Joined { get; set; }
        public Level Level { get; set; }
        public Address? Address { get; set; }
    }

    public class Order { public Customer? Customer { get; set; } }

    public class OrderDto
    {
        public string? CustomerName { get; set; } = "old";
        public int CustomerAge { get; set; } = 5;
        public int? CustomerPoints { get; set; } = 6;
        public int CustomerRank { get; set; } = 7;
        public DateTime CustomerJoined { get; set; } = new(2020, 1, 1);
        public Level CustomerLevel { get; set; } = Level.High;
    }

    public class OrderAddressDto
    {
        public string? CustomerAddressCode { get; set; } = "old";
        public int CustomerAddressFloor { get; set; } = 9;
    }

    public class Batch { public Order? Main { get; set; } public List<Order>? Orders { get; set; } }
    public class BatchDto { public OrderDto? Main { get; set; } public List<OrderDto>? Orders { get; set; } }

    private static IMapper CreateOrderMapper(bool flexible) => new MapperConfiguration(cfg =>
    {
        var order = cfg.CreateMap<Order, OrderDto>();
        var address = cfg.CreateMap<Order, OrderAddressDto>();
        var batch = cfg.CreateMap<Batch, BatchDto>();
        if (!flexible) return;
        order.AfterMap((_, _) => { });
        address.AfterMap((_, _) => { });
        batch.AfterMap((_, _) => { });
    }).CreateMapper();

    private static void ShouldBeReset(OrderDto dto)
    {
        dto.CustomerName.Should().BeNull();
        dto.CustomerAge.Should().Be(0);
        dto.CustomerPoints.Should().BeNull();
        dto.CustomerRank.Should().Be(0);
        dto.CustomerJoined.Should().Be(default);
        dto.CustomerLevel.Should().Be(Level.Low);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MapList_UnmatchedCollection_MatchesMap(bool initializeUnmatched)
    {
        IMapper CreateMapper() => new MapperConfiguration(cfg =>
        {
            cfg.InitializeUnmatchedCollections = initializeUnmatched;
            cfg.CreateMap<Named, NamedDto>();
        }).CreateMapper();
        var source = new Named { Name = "Alice" };

        var fromList = CreateMapper().MapList<Named, NamedDto>(new List<Named> { source }).Should().ContainSingle().Subject;
        var fromMap = CreateMapper().Map<Named, NamedDto>(source);

        fromList.Should().BeEquivalentTo(fromMap);
        (fromList.Unmatched != null).Should().Be(initializeUnmatched);
        (fromList.UnmatchedArray != null).Should().Be(initializeUnmatched);
        fromList.Initialized.Should().Equal(7);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_UnmatchedCollectionThatCannotBeCreatedEmpty_StaysNull(bool flexible)
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            var map = cfg.CreateMap<Named, NamedDto>();
            if (flexible) map.AfterMap((_, _) => { });
        }).CreateMapper();

        mapper.Map<Named, NamedDto>(new Named()).UnmatchedImmutable.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_NullDictionaryThroughMapFrom_FollowsAllowNullCollections(bool allowNull)
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.AllowNullCollections = allowNull;
            cfg.CreateMap<Scores, ScoresDto>().ForMember(d => d.Values, o => o.MapFrom((s, d) => s.Values));
            cfg.CreateMap<Scores, ScoresInterfaceDto>().ForMember(d => d.Values, o => o.MapFrom(s => s.Values));
            cfg.CreateMap<Scores, ScoresReadOnlyDto>().ForMember(d => d.Values, o => o.MapFrom(s => s.Values));
            cfg.CreateMap<Scores, ScoresSortedDto>()
                .ForMember(d => d.Values, o => o.MapFrom((s, d) => (SortedDictionary<string, int>?)null));
        }).CreateMapper();

        (mapper.Map<Scores, ScoresDto>(new Scores()).Values == null).Should().Be(allowNull);
        (mapper.Map<Scores, ScoresInterfaceDto>(new Scores()).Values == null).Should().Be(allowNull);
        (mapper.Map<Scores, ScoresReadOnlyDto>(new Scores()).Values == null).Should().Be(allowNull);
        (mapper.Map<Scores, ScoresSortedDto>(new Scores()).Values == null).Should().Be(allowNull);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_NullDictionaryInNestedMapAndElement_FollowsAllowNullCollections(bool allowNull)
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.AllowNullCollections = allowNull;
            cfg.CreateMap<Scores, ScoresDto>();
            cfg.CreateMap<Team, TeamDto>();
        }).CreateMapper();
        var filled = new Scores { Values = new() { ["a"] = 1 } };

        var dto = mapper.Map<Team, TeamDto>(new Team { Main = new Scores(), History = new() { new Scores(), filled } });

        (dto.Main!.Values == null).Should().Be(allowNull);
        (dto.History![0].Values == null).Should().Be(allowNull);
        dto.History[1].Values.Should().ContainKey("a");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Map_FlattenedMembersWithNullSource_ResetToDefault(bool flexible, bool missingCustomer)
    {
        var mapper = CreateOrderMapper(flexible);
        var order = new Order { Customer = missingCustomer ? null : new Customer() };

        ShouldBeReset(mapper.Map<Order, OrderDto>(order));
        ShouldBeReset(mapper.Map(order, new OrderDto()));
        ShouldBeReset(mapper.MapList<Order, OrderDto>(new List<Order> { order }).Should().ContainSingle().Subject);

        var batch = mapper.Map<Batch, BatchDto>(new Batch { Main = order, Orders = new() { order } });
        ShouldBeReset(batch.Main!);
        ShouldBeReset(batch.Orders.Should().ContainSingle().Subject);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Map_FlattenedMembersTwoLevelsDeepWithNullParent_ResetToDefault(bool flexible, bool missingCustomer)
    {
        var order = new Order { Customer = missingCustomer ? null : new Customer() };

        var dto = CreateOrderMapper(flexible).Map(order, new OrderAddressDto());

        dto.CustomerAddressCode.Should().BeNull();
        dto.CustomerAddressFloor.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Map_FlattenedMembersWithValues_KeepSourceValues(bool flexible)
    {
        var mapper = CreateOrderMapper(flexible);
        var order = new Order
        {
            Customer = new Customer { Name = "Alice", Age = 1, Points = 2, Rank = 3, Address = new Address { Code = "A1", Floor = 4 } }
        };

        var dto = mapper.Map<Order, OrderDto>(order);
        var address = mapper.Map<Order, OrderAddressDto>(order);

        (dto.CustomerName, dto.CustomerAge, dto.CustomerPoints, dto.CustomerRank).Should().Be(("Alice", 1, 2, 3));
        (address.CustomerAddressCode, address.CustomerAddressFloor).Should().Be(("A1", 4));
    }
}
