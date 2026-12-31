using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EggMapper.UnitTests;

public class MapFromCurrentValueTests
{
    public class Source { public string? Name { get; set; } public int? Count { get; set; } public List<int>? Ids { get; set; } }

    public class Dest
    {
        public string? Name { get; set; } = "initial";
        public int Count { get; set; }
        public List<int>? Ids { get; set; }
    }

    public struct StructDest { public string? Name { get; set; } }

    public class WriteOnlyDest
    {
        private string? _name = "initial";
        public string? Name { set => _name = value; }
        public string? Read() => _name;
    }

    public class DerivedSource : Source { }
    public class DerivedDest : Dest { }

    public class KeepCurrentResolver : IMemberValueResolver<object, object, string?, string?>
    {
        public string? Resolve(object source, object destination, string? sourceMember, string? destMember, ResolutionContext context)
            => sourceMember ?? destMember;
    }

    private static IMapper Create(Action<IMapperConfigurationExpression> configure)
        => new MapperConfiguration(configure).CreateMapper();

    private static IMapper CreateKeepCurrent(bool withContext) => Create(cfg =>
    {
        var map = cfg.CreateMap<Source, Dest>();
        if (withContext)
            map.ForMember(d => d.Name, o => o.MapFrom((s, d, current, ctx) => s.Name ?? current))
                .ForMember(d => d.Count, o => o.MapFrom((s, d, current, ctx) => s.Count ?? current))
                .ForMember(d => d.Ids, o => o.MapFrom((s, d, current, ctx) => s.Ids ?? current));
        else
            map.ForMember(d => d.Name, o => o.MapFrom((s, d, current) => s.Name ?? current))
                .ForMember(d => d.Count, o => o.MapFrom((s, d, current) => s.Count ?? current))
                .ForMember(d => d.Ids, o => o.MapFrom((s, d, current) => s.Ids ?? current));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MapFrom_ExistingDestination_ReceivesCurrentValue(bool withContext)
    {
        var existing = new Dest { Name = "old", Count = 5, Ids = new() { 1 } };

        CreateKeepCurrent(withContext).Map(new Source(), existing);

        existing.Name.Should().Be("old");
        existing.Count.Should().Be(5);
        existing.Ids.Should().Equal(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MapFrom_ExistingDestination_SourceValueStillWins(bool withContext)
    {
        var existing = new Dest { Name = "old", Count = 5, Ids = new() { 1 } };

        CreateKeepCurrent(withContext).Map(new Source { Name = "new", Count = 0, Ids = new() { 2 } }, existing);

        existing.Name.Should().Be("new");
        existing.Count.Should().Be(0);
        existing.Ids.Should().Equal(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MapFrom_NewDestination_ReceivesInitializerValue(bool withContext)
    {
        var dest = CreateKeepCurrent(withContext).Map<Source, Dest>(new Source());

        dest.Name.Should().Be("initial");
        dest.Count.Should().Be(0);
    }

    [Fact]
    public void MapFrom_NullSubstitute_StillAppliesToNullResult()
    {
        var mapper = Create(cfg => cfg.CreateMap<Source, Dest>()
            .ForMember(d => d.Name, o => { o.MapFrom((s, d, current) => s.Name ?? current); o.NullSubstitute("none"); }));

        mapper.Map(new Source(), new Dest { Name = null }).Name.Should().Be("none");
        mapper.Map(new Source(), new Dest { Name = "old" }).Name.Should().Be("old");
    }

    [Fact]
    public void MapFrom_StructDestination_ReceivesCurrentValue()
    {
        var mapper = Create(cfg => cfg.CreateMap<Source, StructDest>()
            .ForMember(d => d.Name, o => o.MapFrom((s, d, current) => s.Name ?? current)));

        mapper.Map(new Source(), new StructDest { Name = "old" }).Name.Should().Be("old");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MapFrom_WriteOnlyMember_ReceivesDefault(bool withContext)
    {
        var mapper = Create(cfg => cfg.CreateMap<Source, WriteOnlyDest>().ForAllMembers(o =>
        {
            if (withContext) o.MapFrom((s, d, current, ctx) => current ?? "default");
            else o.MapFrom((s, d, current) => current ?? "default");
        }));

        mapper.Map<Source, WriteOnlyDest>(new Source()).Read().Should().Be("default");
    }

    public class LazyDest
    {
        private string? _name;
        public string? Name { get => _name!.Trim(); set => _name = value; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MapFrom_DestinationGetterThrows_IsReportedInsteadOfLosingTheValue(bool withContext)
    {
        var mapper = Create(cfg => cfg.CreateMap<Source, LazyDest>().ForMember(d => d.Name, o =>
        {
            if (withContext) o.MapFrom((s, d, current, ctx) => s.Name);
            else o.MapFrom((s, d, current) => s.Name);
        }));

        mapper.Invoking(m => m.Map<Source, LazyDest>(new Source { Name = "new" })).Should().Throw<MappingException>();
    }

    [Fact]
    public void MapFrom_IncludeBase_ReceivesCurrentValue()
    {
        var mapper = Create(cfg =>
        {
            cfg.CreateMap<Source, Dest>().ForMember(d => d.Name, o => o.MapFrom((s, d, current) => s.Name ?? current));
            cfg.CreateMap<DerivedSource, DerivedDest>().IncludeBase<Source, Dest>();
        });

        mapper.Map(new DerivedSource(), new DerivedDest { Name = "old" }).Name.Should().Be("old");
    }

    [Fact]
    public void MemberValueResolver_ExistingDestination_ReceivesCurrentValue()
    {
        using var provider = new ServiceCollection()
            .AddEggMapper(cfg => cfg.CreateMap<Source, Dest>()
                .ForMember(d => d.Name, o => o.MapFrom<KeepCurrentResolver, string?>(s => s.Name)))
            .BuildServiceProvider();
        var mapper = provider.GetRequiredService<IMapper>();

        mapper.Map(new Source(), new Dest { Name = "old" }).Name.Should().Be("old");
        mapper.Map(new Source { Name = "new" }, new Dest { Name = "old" }).Name.Should().Be("new");
    }
}
