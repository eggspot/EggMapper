using System.Linq.Expressions;
using System.Reflection;
using EggMapper.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace EggMapper;

internal sealed class MapperConfigurationExpression : IMapperConfigurationExpression
{
    private readonly Dictionary<TypePair, TypeMap> _typeMaps = new();
    private readonly Dictionary<TypePair, Delegate> _globalConverters = new();
    private readonly Dictionary<(Type, Type), TypeMap> _openGenericTypeMaps = new();

    public IMappingExpression<TSource, TDestination> CreateMap<TSource, TDestination>()
    {
        var typeMap = new TypeMap
        {
            SourceType = typeof(TSource),
            DestinationType = typeof(TDestination)
        };
        ReplaceWithRootMap(typeMap);
        return new MappingExpression<TSource, TDestination>(typeMap, RegisterTypeMap);
    }

    private void ReplaceWithRootMap(TypeMap typeMap)
    {
        var key = new TypePair(typeMap.SourceType, typeMap.DestinationType);
        if (_typeMaps.TryGetValue(key, out var existing)
            && !existing.ReverseMapOrigin.HasValue
            && existing.DefinedInProfile != null)
        {
            RecordDuplicateDefinition(typeMap, existing);
        }
        _typeMaps[key] = typeMap;
    }

    private void RegisterTypeMap(TypeMap typeMap)
    {
        var key = new TypePair(typeMap.SourceType, typeMap.DestinationType);
        if (!_typeMaps.TryGetValue(key, out var existing))
        {
            _typeMaps[key] = typeMap;
            return;
        }

        if (typeMap.ReverseMapOrigin.HasValue) return;

        if (existing.ReverseMapOrigin.HasValue)
        {
            _typeMaps[key] = typeMap;
            return;
        }

        RecordDuplicateDefinition(existing, typeMap);
    }

    private static void RecordDuplicateDefinition(TypeMap kept, TypeMap dropped)
    {
        if (kept.DefinedInProfile == dropped.DefinedInProfile) return;
        var definer = DefinerName(dropped.DefinedInProfile);
        kept.AlsoDefinedIn ??= new List<string>();
        if (!kept.AlsoDefinedIn.Contains(definer))
            kept.AlsoDefinedIn.Add(definer);
    }

    internal static string DefinerName(Type? profileType) => profileType?.Name ?? "the root configuration";

    public void AddProfile<TProfile>() where TProfile : Profile, new()
        => AddProfile(new TProfile());

    public void AddProfile(Type profileType)
    {
        if (!typeof(Profile).IsAssignableFrom(profileType))
            throw new ArgumentException($"{TypeNameHelper.Readable(profileType)} is not a Profile.", nameof(profileType));
        AddProfile((Profile)Activator.CreateInstance(profileType)!);
    }

    public void AddProfile(Profile profile)
    {
        foreach (var typeMap in profile.GetTypeMaps())
        {
            typeMap.DefinedInProfile = profile.GetType();
            typeMap.AllowNullCollections = profile.AllowNullCollections;
            RegisterTypeMap(typeMap);
        }

        foreach (var openGenericMap in profile.GetOpenGenericTypeMaps())
        {
            var typeMap = openGenericMap.Value;
            typeMap.DefinedInProfile = profile.GetType();
            typeMap.AllowNullCollections = profile.AllowNullCollections;
            if (!_openGenericTypeMaps.ContainsKey(openGenericMap.Key))
                _openGenericTypeMaps[openGenericMap.Key] = typeMap;
        }
    }

    public void AddProfiles(IEnumerable<Assembly> assemblies)
    {
        foreach (var assembly in assemblies)
        {
            var profileTypes = assembly.GetTypes()
                .Where(t => !t.IsAbstract && typeof(Profile).IsAssignableFrom(t) && t != typeof(Profile));
            foreach (var profileType in profileTypes)
            {
                if (Activator.CreateInstance(profileType) is Profile profile)
                    AddProfile(profile);
            }
        }
    }

    public IMappingExpression CreateMap(Type sourceType, Type destinationType)
    {
        var typeMap = new TypeMap
        {
            SourceType = sourceType,
            DestinationType = destinationType
        };

        if (sourceType.IsGenericTypeDefinition || destinationType.IsGenericTypeDefinition)
        {
            _openGenericTypeMaps[(sourceType, destinationType)] = typeMap;
        }
        else
        {
            ReplaceWithRootMap(typeMap);
        }

        return new NonGenericMappingExpression(typeMap, RegisterTypeMap);
    }

    public void AddMaps(params Assembly[] assemblies) => AddProfiles(assemblies);
    public void AddMaps(IEnumerable<Assembly> assemblies) => AddProfiles(assemblies);
    public void AddMaps(params Type[] markerTypes) =>
        AddProfiles(markerTypes.Select(t => t.Assembly).Distinct());

    public Func<PropertyInfo, bool>? ShouldMapProperty { get; set; }

    public EnumMappingMode EnumMapping { get; set; } = EnumMappingMode.ByName;
    public int DefaultMaxDepth { get; set; } = 32;
    public bool AllowNullCollections { get; set; }
    public bool InitializeUnmatchedCollections { get; set; } = true;

    public void AddTypeConverter<TSource, TDest>(Func<TSource, TDest> converter)
    {
        var key = new TypePair(typeof(TSource), typeof(TDest));
        _globalConverters[key] = converter;
    }

    internal IEnumerable<TypeMap> GetTypeMaps() => _typeMaps.Values;
    internal Func<PropertyInfo, bool>? GetShouldMapProperty() => ShouldMapProperty;

    internal EnumMappingMode GetEnumMapping() => EnumMapping;
    internal int GetDefaultMaxDepth() => DefaultMaxDepth;
    internal Dictionary<TypePair, Delegate> GetGlobalConverters() => _globalConverters;
    internal Dictionary<(Type, Type), TypeMap> GetOpenGenericTypeMaps() => _openGenericTypeMaps;
}

internal sealed class MappingExpression<TSource, TDestination> : IMappingExpression<TSource, TDestination>
{
    private readonly TypeMap _typeMap;
    private readonly Action<TypeMap> _registerTypeMap;

    internal MappingExpression(TypeMap typeMap, Action<TypeMap> registerTypeMap)
    {
        _typeMap = typeMap;
        _registerTypeMap = registerTypeMap;
    }

    private PropertyMap GetOrCreatePropertyMap(PropertyInfo destProp)
    {
        var existing = _typeMap.PropertyMaps.FirstOrDefault(p => p.DestinationProperty.Name == destProp.Name);
        if (existing != null) return existing;
        var propMap = new PropertyMap { DestinationProperty = destProp };
        _typeMap.PropertyMaps.Add(propMap);
        return propMap;
    }

    private static string GetMemberName<T, TMember>(Expression<Func<T, TMember>> expression)
    {
        if (expression.Body is MemberExpression member)
            return member.Member.Name;
        if (expression.Body is UnaryExpression { Operand: MemberExpression unaryMember })
            return unaryMember.Member.Name;
        throw new ArgumentException($"Expression is not a member access: {expression}");
    }

    public IMappingExpression<TSource, TDestination> ForMember<TMember>(
        Expression<Func<TDestination, TMember>> destinationMember,
        Action<IMemberConfigurationExpression<TSource, TDestination, TMember>> memberOptions)
    {
        var memberName = GetMemberName(destinationMember);
        var destDetails = TypeDetails.Get(typeof(TDestination));
        var destProp = destDetails.WritableProperties.FirstOrDefault(p => p.Name == memberName)
            ?? destDetails.ReadableProperties.FirstOrDefault(p => p.Name == memberName)
            ?? throw new InvalidOperationException(
                $"Property '{memberName}' not found on '{TypeNameHelper.Readable(typeof(TDestination))}'");
        var propMap = GetOrCreatePropertyMap(destProp);
        if (destProp.GetSetMethod() == null)
            propMap.Ignored = true;
        var expr = new MemberConfigurationExpression<TSource, TDestination, TMember>(propMap);
        memberOptions(expr);
        return this;
    }

    public IMappingExpression<TSource, TDestination> ForPath<TMember>(
        Expression<Func<TDestination, TMember>> destinationMember,
        Action<IPathConfigurationExpression<TSource, TDestination, TMember>> pathOptions)
    {
        var memberName = GetMemberName(destinationMember);
        var destDetails = TypeDetails.Get(typeof(TDestination));
        var destProp = destDetails.WritableProperties.FirstOrDefault(p => p.Name == memberName)
            ?? throw new InvalidOperationException(
                $"Property '{memberName}' not found or not writable on '{TypeNameHelper.Readable(typeof(TDestination))}'");
        var propMap = GetOrCreatePropertyMap(destProp);
        var expr = new PathConfigurationExpression<TSource, TDestination, TMember>(propMap);
        pathOptions(expr);
        return this;
    }

    public IMappingExpression<TSource, TDestination> ReverseMap()
    {
        _typeMap.HasReverseMap = true;
        var reverseTypeMap = new TypeMap
        {
            SourceType = typeof(TDestination),
            DestinationType = typeof(TSource),
            ReverseMapOrigin = new TypePair(typeof(TSource), typeof(TDestination))
        };
        _registerTypeMap(reverseTypeMap);
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, TDestination> ctor)
    {
        _typeMap.CustomConstructor = src => ctor((TSource)src)!;
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, ResolutionContext, TDestination> ctor)
    {
        _typeMap.CustomConstructorWithCtx = (src, ctx) => ctor((TSource)src, ctx)!;
        return this;
    }

    public IMappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination> beforeFunction)
    {
        _typeMap.BeforeMapAction = (src, dest) => beforeFunction((TSource)src, (TDestination)dest);
        return this;
    }

    public IMappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination, ResolutionContext> beforeFunction)
    {
        _typeMap.BeforeMapCtxAction = (src, dest, ctx) =>
            beforeFunction((TSource)src, (TDestination)dest, ctx);
        return this;
    }

    public IMappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination> afterFunction)
    {
        _typeMap.AfterMapAction = (src, dest) => afterFunction((TSource)src, (TDestination)dest);
        return this;
    }

    public IMappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination, ResolutionContext> afterFunction)
    {
        _typeMap.AfterMapCtxAction = (src, dest, ctx) =>
            afterFunction((TSource)src, (TDestination)dest, ctx);
        return this;
    }

    public IMappingExpression<TSource, TDestination> IncludeBase<TSourceBase, TDestinationBase>()
    {
        _typeMap.BaseMapTypePair = new TypePair(typeof(TSourceBase), typeof(TDestinationBase));
        return this;
    }

    public IMappingExpression<TSource, TDestination> IncludeAllDerived()
    {
        _typeMap.IncludeAllDerivedFlag = true;
        return this;
    }

    public IMappingExpression<TSource, TDestination> MaxDepth(int depth)
    {
        _typeMap.MaxDepth = depth;
        return this;
    }

    internal void SetEnumMapping(Execution.EnumPairMapping mapping) => _typeMap.EnumMapping = mapping;

    public IMappingExpression<TSource, TDestination> ConvertUsing(Func<TSource, TDestination> converter)
    {
        _typeMap.ConvertUsingFunc = (src, dest, ctx) => converter((TSource)src)!;
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConvertUsing(Func<TSource, TDestination?, TDestination> converter)
    {
        _typeMap.ConvertUsingFunc = (src, dest, ctx) =>
            converter((TSource)src, dest is TDestination td ? td : default)!;
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConvertUsing(Func<TSource, TDestination?, ResolutionContext, TDestination> converter)
    {
        _typeMap.ConvertUsingFunc = (src, dest, ctx) =>
            converter((TSource)src, dest is TDestination td ? td : default, ctx)!;
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConvertUsing(ITypeConverter<TSource, TDestination> converter)
    {
        _typeMap.ConvertUsingFunc = (src, dest, ctx) =>
            converter.Convert((TSource)src, dest is TDestination td ? td : default, ctx)!;
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConvertUsing<TConverter>()
        where TConverter : ITypeConverter<TSource, TDestination>, new()
    {
        var converter = new TConverter();
        _typeMap.ConvertUsingFunc = (src, dest, ctx) =>
            converter.Convert((TSource)src, dest is TDestination td ? td : default, ctx)!;
        return this;
    }

    public IMappingExpression<TSource, TDestination> ConvertUsing(Type converterType)
    {
        _typeMap.ConvertUsingFunc = (src, dest, ctx) =>
        {
            var converter = Activator.CreateInstance(converterType)!;
            var method = converterType.GetMethod("Convert")
                ?? throw new InvalidOperationException($"Type {TypeNameHelper.Readable(converterType)} does not have a Convert method.");
            return method.Invoke(converter, new[] { src, dest, ctx })!;
        };
        return this;
    }

    public IMappingExpression<TSource, TDestination> ForAllMembers(
        Action<IMemberConfigurationExpression<TSource, TDestination, object>> memberOptions)
    {
        var destDetails = TypeDetails.Get(typeof(TDestination));
        foreach (var destProp in destDetails.WritableProperties)
        {
            var propMap = GetOrCreatePropertyMap(destProp);
            var expr = new MemberConfigurationExpression<TSource, TDestination, object>(propMap);
            memberOptions(expr);
        }
        return this;
    }

    public IMappingExpression<TSource, TDestination> ForAllOtherMembers(
        Action<IMemberConfigurationExpression<TSource, TDestination, object>> memberOptions)
    {
        var destDetails = TypeDetails.Get(typeof(TDestination));
        foreach (var destProp in destDetails.WritableProperties)
        {
            if (_typeMap.PropertyMaps.Any(p => p.DestinationProperty.Name == destProp.Name))
                continue;
            var propMap = GetOrCreatePropertyMap(destProp);
            var expr = new MemberConfigurationExpression<TSource, TDestination, object>(propMap);
            memberOptions(expr);
        }
        return this;
    }

    public IMappingExpression<TSource, TDestination> Validate<TMember>(
        Expression<Func<TDestination, TMember>> destinationMember,
        Func<TMember, bool> predicate,
        string errorMessage)
    {
        var compiled = destinationMember.Compile();
        _typeMap.ValidationRules ??= new();
        _typeMap.ValidationRules.Add((
            obj => predicate(compiled((TDestination)obj)),
            errorMessage));
        return this;
    }
}

internal sealed class MemberConfigurationExpression<TSource, TDestination, TMember>
    : IMemberConfigurationExpression<TSource, TDestination, TMember>
{
    private readonly PropertyMap _propMap;

    internal MemberConfigurationExpression(PropertyMap propMap)
    {
        _propMap = propMap;
    }

    private void ThrowIfReadOnly()
    {
        if (_propMap.DestinationProperty.GetSetMethod() == null)
            throw new InvalidOperationException(
                $"Property '{_propMap.DestinationProperty.Name}' must have a public setter in order to be mapped.");
    }

    public void MapFrom<TSourceMember>(Expression<Func<TSource, TSourceMember>> mapExpression)
    {
        ThrowIfReadOnly();
        _propMap.ClearResolver();
        _propMap.MapFromExpression = mapExpression;
        var compiled = mapExpression.Compile();
        _propMap.CustomResolver = (src, dest) => compiled((TSource)src);
    }

    public void MapFrom<TSourceMember>(Func<TSource, TDestination, TSourceMember> mapFunction)
    {
        ThrowIfReadOnly();
        _propMap.ClearResolver();
        _propMap.CustomResolver = (src, dest) =>
            mapFunction((TSource)src, dest is TDestination td ? td : default!);
    }

    public void MapFrom<TSourceMember>(Func<TSource, TDestination, TMember, TSourceMember> mapFunction)
        => MapFrom((source, destination, currentMemberValue, _) => mapFunction(source, destination, currentMemberValue));

    public void MapFrom<TSourceMember>(Func<TSource, TDestination, TMember, ResolutionContext, TSourceMember> mapFunction)
    {
        ThrowIfReadOnly();
        _propMap.ClearResolver();
        _propMap.ContextResolver = (src, dest, destMember, ctx) =>
            mapFunction((TSource)src, dest is TDestination td ? td : default!,
                destMember is TMember tm ? tm : default!, ctx);
    }

    public void MapFrom<TValueResolver, TSourceMember>(Expression<Func<TSource, TSourceMember>> sourceMember)
        where TValueResolver : IMemberValueResolver<object, object, TSourceMember, TMember>
    {
        ThrowIfReadOnly();
        var compiled = sourceMember.Compile();
        _propMap.ClearResolver();
        _propMap.ValueResolverFactory = sp =>
        {
            var resolver = (TValueResolver)ActivatorUtilities.CreateInstance(sp, typeof(TValueResolver));
            return (src, dest, destMember, ctx) =>
            {
                var srcMember = compiled((TSource)src);
                return resolver.Resolve(src, dest!, srcMember, destMember is TMember dm ? dm : default!, ctx);
            };
        };
    }

    public void MapFrom(string sourceMemberName)
    {
        ThrowIfReadOnly();
        _propMap.ClearResolver();
        _propMap.SourceMemberName = sourceMemberName;
    }

    public void Ignore() => _propMap.Ignored = true;

    public void Condition(Func<TSource, bool> condition)
    {
        ThrowIfReadOnly();
        _propMap.MemberCondition = null;
        _propMap.Condition = src => condition((TSource)src);
    }

    public void Condition(Func<TSource, TDestination, bool> condition)
    {
        ThrowIfReadOnly();
        _propMap.MemberCondition = null;
        _propMap.FullCondition = (src, dest) =>
            condition((TSource)src, dest is TDestination td ? td : default!);
    }

    public void Condition(Func<TSource, TDestination, TMember, bool> condition)
    {
        ThrowIfReadOnly();
        _propMap.Condition = null;
        _propMap.FullCondition = null;
        _propMap.MemberConditionSeesMappedValue = typeof(TMember) != typeof(object);
        _propMap.MemberCondition = (src, dest, value) =>
            condition((TSource)src, dest is TDestination td ? td : default!, value is TMember member ? member : default!);
    }

    public void PreCondition(Func<TSource, bool> condition)
    {
        ThrowIfReadOnly();
        _propMap.PreCondition = src => condition((TSource)src);
    }

    public void NullSubstitute(TMember nullSubstitute)
    {
        ThrowIfReadOnly();
        _propMap.NullSubstitute = nullSubstitute;
        _propMap.HasNullSubstitute = true;
    }

    public void UseValue(TMember value)
    {
        ThrowIfReadOnly();
        _propMap.UseValue = value;
        _propMap.HasUseValue = true;
    }

    public void UseDestinationValue()
    {
        ThrowIfReadOnly();
        _propMap.UseDestinationValue = true;
    }

    public void AllowNull()
    {
        ThrowIfReadOnly();
        _propMap.AllowNull = true;
    }
}

internal sealed class PathConfigurationExpression<TSource, TDestination, TMember>
    : IPathConfigurationExpression<TSource, TDestination, TMember>
{
    private readonly PropertyMap _propMap;

    internal PathConfigurationExpression(PropertyMap propMap)
    {
        _propMap = propMap;
    }

    public void MapFrom<TSourceMember>(Expression<Func<TSource, TSourceMember>> mapExpression)
    {
        _propMap.ClearResolver();
        _propMap.MapFromExpression = mapExpression;
        var compiled = mapExpression.Compile();
        _propMap.CustomResolver = (src, dest) => compiled((TSource)src);
    }

    public void Ignore() => _propMap.Ignored = true;
}

internal sealed class NonGenericMappingExpression : IMappingExpression
{
    private readonly TypeMap _typeMap;
    private readonly Action<TypeMap> _registerTypeMap;

    internal NonGenericMappingExpression(TypeMap typeMap, Action<TypeMap> registerTypeMap)
    {
        _typeMap = typeMap;
        _registerTypeMap = registerTypeMap;
    }

    public IMappingExpression ForMember(string destinationMember, Action<IMemberConfigurationExpression> memberOptions)
    {
        var destDetails = TypeDetails.Get(_typeMap.DestinationType);
        var destProp = destDetails.WritableProperties.FirstOrDefault(p =>
            string.Equals(p.Name, destinationMember, StringComparison.OrdinalIgnoreCase));
        if (destProp != null)
        {
            var existing = _typeMap.PropertyMaps.FirstOrDefault(p => p.DestinationProperty.Name == destProp.Name);
            if (existing == null)
            {
                existing = new PropertyMap { DestinationProperty = destProp };
                _typeMap.PropertyMaps.Add(existing);
            }
            var expr = new NonGenericMemberConfigurationExpression(existing);
            memberOptions(expr);
        }
        return this;
    }

    public IMappingExpression IncludeAllDerived()
    {
        _typeMap.IncludeAllDerivedFlag = true;
        return this;
    }

    public IMappingExpression ConvertUsing(Type converterType)
    {
        if (converterType.IsGenericTypeDefinition)
        {
            _typeMap.OpenGenericConverterType = converterType;
        }
        else
        {
            _typeMap.ConvertUsingFunc = (src, dest, ctx) =>
            {
                var converter = Activator.CreateInstance(converterType)!;
                var method = converterType.GetMethod("Convert")
                    ?? throw new InvalidOperationException($"Type {TypeNameHelper.Readable(converterType)} does not have a Convert method.");
                return method.Invoke(converter, new[] { src, dest, ctx })!;
            };
        }
        return this;
    }
}

internal sealed class NonGenericMemberConfigurationExpression : IMemberConfigurationExpression
{
    private readonly PropertyMap _propMap;

    internal NonGenericMemberConfigurationExpression(PropertyMap propMap) => _propMap = propMap;

    public void MapFrom(string sourceMemberName) => _propMap.SourceMemberName = sourceMemberName;
    public void Ignore() => _propMap.Ignored = true;
}
