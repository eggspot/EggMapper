using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EggMapper.UnitTests;

public class TypeBasedRegistrationTests
{
    private class Source { public int X { get; set; } }

    private class Dest { public int X { get; set; } }

    private class SourceProfile : Profile
    {
        public SourceProfile() => CreateMap<Source, Dest>();
    }

    private static void ShouldMap(IMapper mapper) => mapper.Map<Dest>(new Source { X = 1 }).X.Should().Be(1);

    [Fact]
    public void AddProfile_ByType_RegistersItsMaps()
        => ShouldMap(new MapperConfiguration(cfg => cfg.AddProfile(typeof(SourceProfile))).CreateMapper());

    [Fact]
    public void AddProfile_TypeThatIsNotAProfile_Throws()
    {
        var act = () => new MapperConfiguration(cfg => cfg.AddProfile(typeof(Source)));

        act.Should().Throw<ArgumentException>().WithMessage("*Source is not a Profile.*");
    }

    [Fact]
    public void MapperConfiguration_WithLoggerFactory_MapsAsWithoutIt()
        => ShouldMap(new MapperConfiguration(cfg => cfg.CreateMap<Source, Dest>(), NullLoggerFactory.Instance).CreateMapper());

    [Fact]
    public void AddEggMapper_ByMarkerType_ScansItsAssembly()
    {
        using var provider = new ServiceCollection()
            .AddEggMapper(typeof(TypeBasedRegistrationTests))
            .BuildServiceProvider();

        ShouldMap(provider.GetRequiredService<IMapper>());
    }

    [Fact]
    public void AddEggMapper_ConfigureAndMarkerType_UsesBoth()
    {
        using var provider = new ServiceCollection()
            .AddEggMapper(cfg => cfg.CreateMap<Dest, Source>(), typeof(TypeBasedRegistrationTests))
            .BuildServiceProvider();
        var mapper = provider.GetRequiredService<IMapper>();

        ShouldMap(mapper);
        mapper.Map<Source>(new Dest { X = 2 }).X.Should().Be(2);
    }
}
