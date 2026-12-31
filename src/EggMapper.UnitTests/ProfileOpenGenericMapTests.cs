using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EggMapper.UnitTests;

public class ProfileOpenGenericMapTests
{
    public class Page<T> { public T? Value { get; set; } public string? Title { get; set; } public List<T>? Items { get; set; } }
    public class PageDto<T> { public T? Value { get; set; } public string? Title { get; set; } public List<T>? Items { get; set; } }

    private sealed class PageProfile : Profile
    {
        public PageProfile() => CreateMap(typeof(Page<>), typeof(PageDto<>));
    }

    private sealed class PageWithoutTitleProfile : Profile
    {
        public PageWithoutTitleProfile()
        {
            AllowNullCollections = true;
            CreateMap(typeof(Page<>), typeof(PageDto<>)).ForMember(nameof(PageDto<int>.Title), o => o.Ignore());
        }
    }

    private static PageDto<int> Map(Action<IMapperConfigurationExpression> configure)
        => new MapperConfiguration(configure).CreateMapper()
            .Map<Page<int>, PageDto<int>>(new Page<int> { Value = 3, Title = "title" });

    [Fact]
    public void OpenGenericMap_InProfile_IsRegistered()
    {
        var page = Map(cfg => cfg.AddProfile<PageProfile>());

        page.Value.Should().Be(3);
        page.Title.Should().Be("title");
        page.Items.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public void OpenGenericMap_InProfileThroughDependencyInjection_IsRegistered()
    {
        using var provider = new ServiceCollection().AddEggMapper(cfg => cfg.AddProfile<PageProfile>()).BuildServiceProvider();

        provider.GetRequiredService<IMapper>().Map<Page<string>, PageDto<string>>(new Page<string> { Value = "a" })
            .Value.Should().Be("a");
    }

    [Fact]
    public void OpenGenericMap_InProfile_UsesProfileSettingsAndMembers()
    {
        var page = Map(cfg => cfg.AddProfile<PageWithoutTitleProfile>());

        page.Value.Should().Be(3);
        page.Title.Should().BeNull();
        page.Items.Should().BeNull();
    }

    [Fact]
    public void OpenGenericMap_InTwoProfiles_FirstWins()
        => Map(cfg => { cfg.AddProfile<PageProfile>(); cfg.AddProfile<PageWithoutTitleProfile>(); }).Title.Should().Be("title");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpenGenericMap_OnConfiguration_WinsOverProfile(bool profileFirst)
        => Map(cfg =>
        {
            if (profileFirst) cfg.AddProfile<PageWithoutTitleProfile>();
            cfg.CreateMap(typeof(Page<>), typeof(PageDto<>));
            if (!profileFirst) cfg.AddProfile<PageWithoutTitleProfile>();
        }).Title.Should().Be("title");
}
