using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EggMapper.UnitTests;

public class RepeatedRegistrationTests
{
    private class A { public int X { get; set; } }

    private class B { public int X { get; set; } }

    private class C { public int X { get; set; } }

    private class D { public int X { get; set; } }

    private class FirstProfile : Profile
    {
        public FirstProfile() => CreateMap<A, B>();
    }

    private class SecondProfile : Profile
    {
        public SecondProfile() => CreateMap<C, D>();
    }

    [Fact]
    public void AddEggMapper_CalledTwice_KeepsTheMapsOfBothCalls()
    {
        using var provider = new ServiceCollection()
            .AddEggMapper(cfg => cfg.AddProfile(new FirstProfile()))
            .AddEggMapper(cfg => cfg.AddProfile(new SecondProfile()))
            .BuildServiceProvider();

        var mapper = provider.GetRequiredService<IMapper>();

        mapper.Map<B>(new A { X = 1 }).X.Should().Be(1);
        mapper.Map<D>(new C { X = 2 }).X.Should().Be(2);
    }

    [Fact]
    public void AddEggMapper_CalledTwice_RegistersEachServiceOnce()
    {
        using var provider = new ServiceCollection()
            .AddEggMapper(cfg => cfg.CreateMap<A, B>())
            .AddEggMapper(cfg => cfg.CreateMap<C, D>())
            .BuildServiceProvider();

        provider.GetServices<IMapper>().Should().ContainSingle();
        provider.GetServices<MapperConfiguration>().Should().ContainSingle();
    }

    [Fact]
    public void AddEggMapper_CalledTwice_RunsEachConfigureActionOnce()
    {
        var runs = 0;

        new ServiceCollection()
            .AddEggMapper(_ => runs++)
            .AddEggMapper(cfg => cfg.CreateMap<A, B>());

        runs.Should().Be(1);
    }

    [Fact]
    public void AddEggMapper_SamePairInBothCalls_LastCreateMapWins()
    {
        using var provider = new ServiceCollection()
            .AddEggMapper(cfg => cfg.CreateMap<A, B>().ForMember(d => d.X, o => o.MapFrom(_ => 10)))
            .AddEggMapper(cfg => cfg.CreateMap<A, B>().ForMember(d => d.X, o => o.MapFrom(_ => 20)))
            .BuildServiceProvider();

        provider.GetRequiredService<IMapper>().Map<B>(new A()).X.Should().Be(20);
    }

    [Fact]
    public void AddEggMapper_AfterRemovingTheConfiguration_StartsANewOne()
    {
        var services = new ServiceCollection().AddEggMapper(cfg => cfg.CreateMap<A, B>());
        services.RemoveAll<MapperConfiguration>();
        services.RemoveAll<IMapper>();

        using var provider = services.AddEggMapper(cfg => cfg.CreateMap<C, D>()).BuildServiceProvider();
        var mapper = provider.GetRequiredService<IMapper>();

        mapper.Map<D>(new C { X = 2 }).X.Should().Be(2);
        mapper.Invoking(m => m.Map<B>(new A())).Should().Throw<InvalidOperationException>();
    }
}
