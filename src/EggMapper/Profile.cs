namespace EggMapper;

public abstract class Profile
{
    private readonly MapperConfigurationExpression _cfg = new();

    public string ProfileName => GetType().Name;

    /// <summary>
    /// <see cref="IMapperConfigurationExpression.AllowNullCollections"/> for the maps of this profile only.
    /// Null (the default) uses the value of the configuration the profile is added to.
    /// </summary>
    public bool? AllowNullCollections { get; set; }

    protected IMappingExpression<TSource, TDestination> CreateMap<TSource, TDestination>()
        => _cfg.CreateMap<TSource, TDestination>();

    protected IMappingExpression CreateMap(Type sourceType, Type destinationType)
        => _cfg.CreateMap(sourceType, destinationType);

    internal IEnumerable<TypeMap> GetTypeMaps() => _cfg.GetTypeMaps();

    internal Dictionary<(Type, Type), TypeMap> GetOpenGenericTypeMaps() => _cfg.GetOpenGenericTypeMaps();
}
