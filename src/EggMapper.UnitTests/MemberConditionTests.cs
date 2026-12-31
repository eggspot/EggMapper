using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EggMapper.UnitTests;

public class MemberConditionTests
{
    public class Address { public string? City { get; set; } public int Floor { get; set; } }
    public class AddressDto { public string? City { get; set; } public int Floor { get; set; } }

    public class Update
    {
        public string? Name { get; set; }
        public int? Age { get; set; }
        public List<Address>? Addresses { get; set; }
        public Dictionary<string, int>? Scores { get; set; }
        public Address? Home { get; set; }
    }

    public class Account
    {
        public string? Name { get; set; } = "old";
        public int Age { get; set; } = 7;
        public List<AddressDto>? Addresses { get; set; } = new() { new AddressDto { City = "old" } };
        public Dictionary<string, int>? Scores { get; set; } = new() { ["old"] = 1 };
        public AddressDto? Home { get; set; } = new() { City = "old" };
        public string? HomeCity { get; set; } = "old";
        public List<int>? Unmatched { get; set; } = new() { 9 };
    }

    public class LabelResolver : IMemberValueResolver<object, object, string?, string?>
    {
        public string? Resolve(object source, object destination, string? sourceMember, string? destMember, ResolutionContext context)
            => sourceMember;
    }

    private static IMapper CreateMapper(
        Action<IMappingExpression<Update, Account>> configure, bool allowNullCollections = false)
        => new MapperConfiguration(cfg =>
        {
            cfg.AllowNullCollections = allowNullCollections;
            cfg.CreateMap<Address, AddressDto>();
            configure(cfg.CreateMap<Update, Account>());
        }).CreateMapper();

    private static Update FullUpdate() => new()
    {
        Name = "new",
        Age = 1,
        Addresses = new() { new Address { City = "new" } },
        Scores = new() { ["new"] = 2 },
        Home = new Address { City = "new" }
    };

    [Fact]
    public void ForAllMembersCondition_NullSource_KeepsDestinationValues()
    {
        var mapper = CreateMapper(map => map.ForAllMembers(o => o.Condition((_, _, value) => value != null)));

        var account = mapper.Map(new Update(), new Account());

        account.Should().BeEquivalentTo(new Account());
    }

    [Fact]
    public void ForAllMembersCondition_NonNullSource_MapsEveryMember()
    {
        var mapper = CreateMapper(map => map.ForAllMembers(o => o.Condition((_, _, value) => value != null)));

        var account = mapper.Map(FullUpdate(), new Account());

        account.Name.Should().Be("new");
        account.Age.Should().Be(1);
        account.Addresses.Should().ContainSingle().Which.City.Should().Be("new");
        account.Scores.Should().ContainKey("new").And.HaveCount(1);
        account.Home!.City.Should().Be("new");
        account.HomeCity.Should().Be("new");
        account.Unmatched.Should().Equal(9);
    }

    [Fact]
    public void ForAllMembersCondition_ReceivesSourceValues()
    {
        var seen = new List<object?>();
        var update = FullUpdate();

        CreateMapper(map => map.ForAllMembers(o => o.Condition((_, _, value) => { seen.Add(value); return true; })))
            .Map<Update, Account>(update);

        seen.Should().ContainSingle(value => ReferenceEquals(value, update.Addresses));
        seen.Should().ContainSingle(value => ReferenceEquals(value, update.Home));
        seen.Should().ContainSingle(value => Equals(value, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForMemberCondition_ReceivesValueMappedToMemberType(bool allowNullCollections)
    {
        int? seenAge = null;
        List<AddressDto>? seenAddresses = new();
        AddressDto? seenHome = null;
        var mapper = CreateMapper(map => map
            .ForMember(d => d.Age, o => o.Condition((_, _, value) => { seenAge = value; return true; }))
            .ForMember(d => d.Addresses, o => o.Condition((_, _, value) => { seenAddresses = value; return true; }))
            .ForMember(d => d.Home, o => o.Condition((_, _, value) => { seenHome = value; return true; })),
            allowNullCollections);

        var account = mapper.Map(new Update { Home = new Address { City = "new" } }, new Account());

        seenAge.Should().Be(0);
        (seenAddresses == null).Should().Be(allowNullCollections);
        seenHome.Should().BeSameAs(account.Home);
        account.Home!.City.Should().Be("new");
        account.Age.Should().Be(0);
        (account.Addresses == null).Should().Be(allowNullCollections);
    }

    [Fact]
    public void ForMemberCondition_False_KeepsDestinationValue()
    {
        var mapper = CreateMapper(map => map
            .ForMember(d => d.Age, o => o.Condition((source, account, value) => source.Name == null && account.Age < value)));

        mapper.Map(new Update { Age = 5 }, new Account()).Age.Should().Be(7);
        mapper.Map(new Update { Age = 8 }, new Account()).Age.Should().Be(8);
    }

    [Fact]
    public void MemberCondition_NullSubstitute_IsAppliedFirst()
    {
        string? seen = null;
        var mapper = CreateMapper(map => map.ForMember(d => d.Name, o =>
        {
            o.NullSubstitute("substitute");
            o.Condition((_, _, value) => { seen = value; return true; });
        }));

        mapper.Map(new Update(), new Account()).Name.Should().Be("substitute");
        seen.Should().Be("substitute");
    }

    [Fact]
    public void MemberCondition_MapFrom_RunsOnceAndAfterPreCondition()
    {
        var calls = 0;
        var mapper = CreateMapper(map => map.ForMember(d => d.Name, o =>
        {
            o.PreCondition(source => source.Age != null);
            o.MapFrom((source, _) => { calls++; return source.Age; });
            o.Condition((_, _, value) => value == "1");
        }));

        mapper.Map(new Update(), new Account()).Name.Should().Be("old");
        calls.Should().Be(0);
        mapper.Map(new Update { Age = 1 }, new Account()).Name.Should().Be("1");
        calls.Should().Be(1);
        mapper.Map(new Update { Age = 2 }, new Account()).Name.Should().Be("old");
    }

    [Fact]
    public void MemberCondition_NestedMapAndMapList_IsHonored()
    {
        var mapper = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<Address, AddressDto>().ForMember(d => d.City, o => o.Condition((_, _, value) => value != "skip"));
            cfg.CreateMap<Update, Account>();
        }).CreateMapper();
        var skipped = new Address { City = "skip", Floor = 2 };

        var account = mapper.Map<Update, Account>(new Update { Home = skipped, Addresses = new() { skipped } });
        var list = mapper.MapList<Address, AddressDto>(new List<Address> { skipped });

        foreach (var address in new[] { account.Home!, account.Addresses!.Single(), list.Single() })
        {
            address.City.Should().BeNull();
            address.Floor.Should().Be(2);
        }
    }

    [Fact]
    public void MemberCondition_MemberWithoutSource_IsStillReportedAsUnmapped()
    {
        var configuration = new MapperConfiguration(cfg =>
        {
            cfg.CreateMap<Address, AddressDto>();
            cfg.CreateMap<Update, Account>().ForMember(d => d.Unmatched, o => o.Condition((_, _, value) => value != null));
        });

        configuration.Invoking(c => c.AssertConfigurationIsValid()).Should().Throw<InvalidOperationException>()
            .WithMessage("*Unmatched*");
    }

    [Fact]
    public void FlattenedMember_ConditionAndNullSubstitute_AreHonored()
    {
        var conditional = CreateMapper(map => map.ForMember(d => d.HomeCity, o => o.Condition(source => source.Name != null)));
        var substituted = CreateMapper(map => map.ForMember(d => d.HomeCity, o => o.NullSubstitute("none")));

        conditional.Map(FullUpdate(), new Account()).HomeCity.Should().Be("new");
        conditional.Map(new Update { Home = new Address { City = "new" } }, new Account()).HomeCity.Should().Be("old");
        substituted.Map(FullUpdate(), new Account()).HomeCity.Should().Be("new");
        substituted.Map(new Update(), new Account()).HomeCity.Should().Be("none");
    }

    [Fact]
    public void ContextMapFrom_NullSubstitute_IsApplied()
    {
        var mapper = CreateMapper(map => map.ForMember(d => d.Name, o =>
        {
            o.MapFrom((source, _, _, _) => source.Name);
            o.NullSubstitute("substitute");
        }));

        mapper.Map(new Update(), new Account()).Name.Should().Be("substitute");
    }

    [Fact]
    public void ValueResolver_ConditionsAndNullSubstitute_AreApplied()
    {
        using var provider = new ServiceCollection().AddEggMapper(cfg =>
        {
            cfg.CreateMap<Address, AddressDto>();
            cfg.CreateMap<Update, Account>()
                .ForMember(d => d.Name, o =>
                {
                    o.MapFrom<LabelResolver, string?>(source => source.Name);
                    o.Condition(source => source.Age != 1);
                    o.NullSubstitute("substitute");
                });
        }).BuildServiceProvider();
        var mapper = provider.GetRequiredService<IMapper>();

        mapper.Map(new Update { Name = "new", Age = 1 }, new Account()).Name.Should().Be("old");
        mapper.Map(new Update { Name = "new", Age = 2 }, new Account()).Name.Should().Be("new");
        mapper.Map(new Update { Age = 2 }, new Account()).Name.Should().Be("substitute");
    }

    [Fact]
    public void MemberCondition_ConfiguredAgain_LastOneWins()
    {
        var memberLast = CreateMapper(map => map
            .ForAllMembers(o => o.Condition((_, _, value) => value != null))
            .ForMember(d => d.Name, o => o.Condition(source => source.Age == null)));
        var allMembersLast = CreateMapper(map => map
            .ForMember(d => d.Name, o => o.Condition(_ => false))
            .ForAllMembers(o => o.Condition((_, _, value) => value != null)));

        memberLast.Map(new Update(), new Account()).Name.Should().BeNull();
        allMembersLast.Map(new Update { Name = "new" }, new Account()).Name.Should().Be("new");
    }

    [Fact]
    public void MapFrom_CalledAgain_LastOneWins()
    {
        var mapper = CreateMapper(map => map
            .ForMember(d => d.Name, o => o.MapFrom((_, _, _, _) => "context"))
            .ForMember(d => d.Name, o => o.MapFrom(source => source.Age))
            .ForMember(d => d.HomeCity, o => o.MapFrom(source => source.Age))
            .ForMember(d => d.HomeCity, o => o.MapFrom(nameof(Update.Name))));

        var account = mapper.Map<Update, Account>(new Update { Name = "name", Age = 3 });

        account.Name.Should().Be("3");
        account.HomeCity.Should().Be("name");
    }

    [Fact]
    public void ForAllMembers_WithoutAnyOption_StillMapsByConvention()
    {
        var mapper = CreateMapper(map => map.ForAllMembers(_ => { }));

        var account = mapper.Map<Update, Account>(FullUpdate());

        account.Name.Should().Be("new");
        account.HomeCity.Should().Be("new");
        account.Addresses.Should().ContainSingle();
    }
}
