using System.Reflection;
using EggMapper;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class EggMapperServiceCollectionExtensions
{
    public static IServiceCollection AddEggMapper(this IServiceCollection services, params Assembly[] assemblies)
        => AddMapperServices(services, cfg => cfg.AddProfiles(assemblies));

    public static IServiceCollection AddEggMapper(this IServiceCollection services, Action<IMapperConfigurationExpression> configure)
        => AddMapperServices(services, configure);

    private static IServiceCollection AddMapperServices(
        IServiceCollection services, Action<IMapperConfigurationExpression> configure)
    {
        var registration = FindRegistration(services);
        if (registration == null)
        {
            registration = new Registration();
            services.AddSingleton(registration);
        }

        configure(registration.Expression);
        var configuration = ServiceDescriptor.Singleton(new MapperConfiguration(registration.Expression));
        if (registration.Configuration != null) services.Remove(registration.Configuration);
        services.Add(configuration);
        registration.Configuration = configuration;

        if (registration.Mapper == null || !services.Contains(registration.Mapper))
        {
            registration.Mapper = ServiceDescriptor.Transient<IMapper>(sp =>
            {
                var mapper = (Mapper)sp.GetRequiredService<MapperConfiguration>().CreateMapper();
                mapper.ServiceProvider = sp;
                return mapper;
            });
            services.Add(registration.Mapper);
        }

        services.TryAddTransient(typeof(IMapper<,>), typeof(TypedMapper<,>));
        return services;
    }

    // Removing the MapperConfiguration from the services, as tests do to replace it, starts a new configuration.
    private static Registration? FindRegistration(IServiceCollection services)
    {
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(Registration));
        var registration = (Registration?)descriptor?.ImplementationInstance;
        return registration?.Configuration != null && services.Contains(registration.Configuration)
            ? registration
            : null;
    }

    private sealed class Registration
    {
        public MapperConfigurationExpression Expression { get; } = new();
        public ServiceDescriptor? Configuration { get; set; }
        public ServiceDescriptor? Mapper { get; set; }
    }
}
