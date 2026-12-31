using EggMapper.Internal;

namespace EggMapper.Execution;

internal sealed class EnumPairMapping
{
    public EnumPairMapping(EnumMappingMode mode, IReadOnlyDictionary<object, object> values)
    {
        Mode = mode;
        Values = values;
    }

    public EnumMappingMode Mode { get; }
    public IReadOnlyDictionary<object, object> Values { get; }

    public static EnumPairMapping For(EnumMappingMode mode)
        => mode == EnumMappingMode.ByName ? ByNameDefault : ByValueDefault;

    private static readonly EnumPairMapping ByValueDefault = new(EnumMappingMode.ByValue, new Dictionary<object, object>());
    private static readonly EnumPairMapping ByNameDefault = new(EnumMappingMode.ByName, new Dictionary<object, object>());
}

internal sealed class TypeConversionRegistry
{
    private readonly Dictionary<TypePair, Delegate> _converters;
    private readonly Dictionary<TypePair, EnumPairMapping> _enumPairs;
    private readonly HashSet<TypePair> _enumPairsWithConvertUsing;
    private readonly bool _allowNullCollectionsByDefault;
    private readonly HashSet<string>? _allowNullMembers;

    public TypeConversionRegistry(
        Dictionary<TypePair, Delegate> converters,
        EnumMappingMode defaultEnumMapping,
        bool allowNullCollections,
        bool initializeUnmatchedCollections,
        IEnumerable<TypeMap> typeMaps)
    {
        DefaultEnumMapping = defaultEnumMapping;
        AllowNullCollections = allowNullCollections;
        _allowNullCollectionsByDefault = allowNullCollections;
        InitializeUnmatchedCollections = initializeUnmatchedCollections;
        _converters = new Dictionary<TypePair, Delegate>(converters);
        _enumPairs = new Dictionary<TypePair, EnumPairMapping>();
        _enumPairsWithConvertUsing = new HashSet<TypePair>();
        foreach (var typeMap in typeMaps)
        {
            if (!typeMap.SourceType.IsEnum || !typeMap.DestinationType.IsEnum) continue;
            var pair = new TypePair(typeMap.SourceType, typeMap.DestinationType);
            if (typeMap.ConvertUsingFunc != null)
            {
                _enumPairsWithConvertUsing.Add(pair);
                _converters.Remove(pair);
            }
            else if (typeMap.EnumMapping != null)
            {
                _enumPairs[pair] = typeMap.EnumMapping;
                _converters.Remove(pair);
            }
        }
    }

    private TypeConversionRegistry(TypeConversionRegistry root, bool allowNullCollections, HashSet<string>? allowNullMembers)
    {
        DefaultEnumMapping = root.DefaultEnumMapping;
        InitializeUnmatchedCollections = root.InitializeUnmatchedCollections;
        _allowNullCollectionsByDefault = root._allowNullCollectionsByDefault;
        _converters = root._converters;
        _enumPairs = root._enumPairs;
        _enumPairsWithConvertUsing = root._enumPairsWithConvertUsing;
        AllowNullCollections = allowNullCollections;
        _allowNullMembers = allowNullMembers;
    }

    public TypeConversionRegistry ForMap(TypeMap typeMap)
    {
        var allowNullCollections = typeMap.AllowNullCollections ?? _allowNullCollectionsByDefault;
        HashSet<string>? allowNullMembers = null;
        foreach (var propMap in typeMap.EffectivePropertyMaps ?? typeMap.PropertyMaps)
        {
            if (!propMap.AllowNull) continue;
            allowNullMembers ??= new HashSet<string>(StringComparer.Ordinal);
            allowNullMembers.Add(propMap.DestinationProperty.Name);
        }
        return allowNullMembers == null && _allowNullMembers == null && allowNullCollections == AllowNullCollections
            ? this
            : new TypeConversionRegistry(this, allowNullCollections, allowNullMembers);
    }

    public TypeConversionRegistry ForMember(string destinationMember)
        => !AllowNullCollections && _allowNullMembers != null && _allowNullMembers.Contains(destinationMember)
            ? new TypeConversionRegistry(this, true, null)
            : this;

    public EnumMappingMode DefaultEnumMapping { get; }

    public bool AllowNullCollections { get; }

    public bool InitializeUnmatchedCollections { get; }

    public bool TryGetValue(TypePair pair, out Delegate converter) => _converters.TryGetValue(pair, out converter!);

    public bool HasConvertUsing(TypePair enumPair) => _enumPairsWithConvertUsing.Contains(enumPair);

    public EnumPairMapping GetEnumPairMapping(TypePair enumPair)
        => _enumPairs.TryGetValue(enumPair, out var mapping) ? mapping : EnumPairMapping.For(DefaultEnumMapping);
}
