using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using EggMapper.Internal;

namespace EggMapper;

public sealed class MapperConfiguration
{
    private static int _globalGeneration;
    internal int Generation { get; }

    private readonly Execution.CompiledMapStore _compiledMaps;
    private readonly Dictionary<TypePair, TypeMap> _typeMaps = new();

    private sealed class MapSnapshot(
        Dictionary<TypePair, Func<object, object?, ResolutionContext, object>> boxed,
        Dictionary<TypePair, Delegate> ctxFree)
    {
        public readonly Dictionary<TypePair, Func<object, object?, ResolutionContext, object>> Boxed = boxed;
        public readonly Dictionary<TypePair, Delegate> CtxFree = ctxFree;
    }

    private volatile MapSnapshot _snapshot = new(
        new Dictionary<TypePair, Func<object, object?, ResolutionContext, object>>(),
        new Dictionary<TypePair, Delegate>());

    private readonly object _compileLock = new();
    private readonly HashSet<TypePair> _compiling = new();
    private readonly Dictionary<TypePair, ExceptionDispatchInfo> _compileFailures = new();
    private Dictionary<TypePair, Func<object, object?, ResolutionContext, object>>? _pendingBoxed;
    private Dictionary<TypePair, Delegate>? _pendingCtxFree;

    internal Dictionary<TypePair, Func<object, object?, ResolutionContext, object>> FrozenMaps => _snapshot.Boxed;

    internal Dictionary<TypePair, Delegate> FrozenCtxFreeMaps => _snapshot.CtxFree;

    internal Dictionary<TypePair, Delegate> FrozenCtxFreeListMaps = new(0);

    internal Dictionary<TypePair, Delegate> FrozenPatchMaps = new(0);

    internal Func<System.Reflection.PropertyInfo, bool>? ShouldMapProperty { get; private set; }

    internal int DefaultMaxDepth { get; private set; }

    private readonly Execution.TypeConversionRegistry _globalConverters;

    private readonly Dictionary<(Type, Type), TypeMap> _openGenericRegistrations;

    private sealed class OpenGenericEntry(
        Func<object, object?, ResolutionContext, object> boxed,
        Delegate? ctxFree)
    {
        public readonly Func<object, object?, ResolutionContext, object> Boxed = boxed;
        public readonly Delegate? CtxFree = ctxFree;
    }

    private readonly ConcurrentDictionary<TypePair, OpenGenericEntry> _runtimeOpenGenericEntries = new();

    private readonly ConcurrentDictionary<TypePair, Delegate> _runtimeListMaps  = new();
    private readonly ConcurrentDictionary<TypePair, Delegate> _runtimePatchMaps = new();

    private readonly ConcurrentDictionary<TypePair, OpenGenericEntry> _runtimeSameTypeMaps = new();

    private readonly ConcurrentDictionary<TypePair, OpenGenericEntry?> _runtimeEnumPairMaps = new();

    internal bool TryGetOrCompileEnumPairMap(TypePair key,
        out Func<object, object?, ResolutionContext, object> boxedMap, out Delegate? ctxFreeMap)
    {
        var entry = _runtimeEnumPairMaps.GetOrAdd(key, k =>
            TryBuildEnumPairMap(k.SourceType, k.DestinationType, out var boxed, out var ctxFree)
                ? new OpenGenericEntry(boxed, ctxFree)
                : TryUseRegisteredEnumPairMap(k));
        boxedMap = entry?.Boxed!;
        ctxFreeMap = entry?.CtxFree;
        return entry != null;
    }

    private OpenGenericEntry? TryUseRegisteredEnumPairMap(TypePair key)
    {
        if (!Execution.EnumConversion.RequiresRegisteredMap(key.SourceType, key.DestinationType, _globalConverters))
            return null;
        var sourceEnum = Nullable.GetUnderlyingType(key.SourceType) ?? key.SourceType;
        var destinationEnum = Nullable.GetUnderlyingType(key.DestinationType) ?? key.DestinationType;
        return TryGetOrCompileMap(new TypePair(sourceEnum, destinationEnum), out var registered)
            ? new OpenGenericEntry(registered, null)
            : null;
    }

    private bool TryBuildEnumPairMap(Type sourceType, Type destinationType,
        out Func<object, object?, ResolutionContext, object> boxedMap, out Delegate ctxFreeMap)
    {
        boxedMap = null!;
        ctxFreeMap = null!;
        if (!Execution.EnumConversion.IsEnumPair(sourceType, destinationType)) return false;
        var source = System.Linq.Expressions.Expression.Parameter(sourceType, "source");
        var existing = System.Linq.Expressions.Expression.Parameter(destinationType, "existing");
        var body = Execution.EnumConversion.TryBuild(source, destinationType, _globalConverters);
        if (body == null) return false;
        var funcType = typeof(Func<,,>).MakeGenericType(sourceType, destinationType, destinationType);
        ctxFreeMap = System.Linq.Expressions.Expression.Lambda(funcType, body, source, existing).Compile();
        boxedMap = Execution.ExpressionBuilder.CreateBoxedWrapper(sourceType, destinationType, ctxFreeMap);
        return true;
    }

    public MapperConfiguration(Action<IMapperConfigurationExpression> configure)
    {
        Generation = System.Threading.Interlocked.Increment(ref _globalGeneration);
        _compiledMaps = new Execution.CompiledMapStore(this);
        var expr = new MapperConfigurationExpression();
        configure(expr);
        ShouldMapProperty = expr.GetShouldMapProperty();
        DefaultMaxDepth = expr.GetDefaultMaxDepth();
        _openGenericRegistrations = expr.GetOpenGenericTypeMaps();

        foreach (var typeMap in expr.GetTypeMaps())
        {
            typeMap.ShouldMapProperty = ShouldMapProperty;
            var key = new TypePair(typeMap.SourceType, typeMap.DestinationType);
            _typeMaps[key] = typeMap;
        }

        _globalConverters = new Execution.TypeConversionRegistry(
            expr.GetGlobalConverters(), expr.GetEnumMapping(),
            expr.AllowNullCollections, expr.InitializeUnmatchedCollections, _typeMaps.Values);

        foreach (var typeMap in _typeMaps.Values)
            InvertMapFromMembers(typeMap);

        ResolveIncludeAllDerived();

        ResolveIncludeBaseChains();
    }

    /// <summary>
    /// Compiles every registered type map now instead of on its first use. Type maps compile lazily by default;
    /// call this at startup or in a test to surface mapping errors before the first <c>Map</c> call.
    /// </summary>
    /// <exception cref="AggregateException">More than one type map failed to compile.</exception>
    public void CompileMappings()
    {
        var pending = new List<TypeMap>();
        foreach (var typeMap in TopologicalOrder(_typeMaps))
        {
            if (!_snapshot.Boxed.ContainsKey(new TypePair(typeMap.SourceType, typeMap.DestinationType)))
                pending.Add(typeMap);
        }

        var ctxFreeBuilds = new ConcurrentDictionary<TypePair, Delegate>();
        Parallel.ForEach(pending, typeMap =>
        {
            if (typeMap.ConvertUsingFunc != null) return;
            if (Execution.EnumConversion.IsEnumPair(typeMap.SourceType, typeMap.DestinationType)) return;
            try
            {
                var ctxFree = Execution.ExpressionBuilder.TryBuildCtxFreeDelegate(typeMap, _typeMaps, _globalConverters);
                if (ctxFree != null)
                    ctxFreeBuilds[new TypePair(typeMap.SourceType, typeMap.DestinationType)] = ctxFree;
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
            }
        });

        lock (_compileLock)
        {
            var outermost = BeginCompileBatch();
            try
            {
                foreach (var built in ctxFreeBuilds)
                {
                    if (IsCompiledOrPending(built.Key)) continue;
                    var boxed = Execution.ExpressionBuilder.CreateBoxedWrapper(
                        built.Key.SourceType, built.Key.DestinationType, built.Value);
                    AddCompiled(built.Key, boxed, built.Value);
                }
            }
            finally
            {
                if (outermost) PublishCompileBatch();
            }
        }

        var failures = new List<Exception>();
        foreach (var typeMap in pending)
        {
            try
            {
                TryGetOrCompile(new TypePair(typeMap.SourceType, typeMap.DestinationType));
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                failures.Add(ex);
            }
        }

        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1)
            throw new AggregateException(failures);
    }

    internal bool TryGetOrCompileMap(TypePair key, out Func<object, object?, ResolutionContext, object> map)
    {
        if (_snapshot.Boxed.TryGetValue(key, out map!))
            return true;
        if (!TryGetOrCompile(key))
            return false;
        return _snapshot.Boxed.TryGetValue(key, out map!) || _compiledMaps.TryGetCompiled(key, out map);
    }

    internal bool TryGetOrCompileCtxFreeMap(TypePair key, out Delegate ctxFree)
    {
        var snapshot = _snapshot;
        if (snapshot.CtxFree.TryGetValue(key, out ctxFree!))
            return true;
        if (snapshot.Boxed.ContainsKey(key) || !TryGetOrCompile(key))
            return false;
        return _snapshot.CtxFree.TryGetValue(key, out ctxFree!);
    }

    internal bool TryGetOrCompile(TypePair key)
    {
        if (_snapshot.Boxed.ContainsKey(key))
            return true;
        if (!_typeMaps.TryGetValue(key, out var typeMap))
            return false;

        lock (_compileLock)
        {
            if (IsCompiledOrPending(key))
                return true;
            if (_compileFailures.TryGetValue(key, out var failure))
                failure.Throw();
            if (!_compiling.Add(key))
                return false;

            var outermost = BeginCompileBatch();
            try
            {
                CompileTypeMap(key, typeMap);
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                _compileFailures[key] = ExceptionDispatchInfo.Capture(ex);
                throw;
            }
            finally
            {
                _compiling.Remove(key);
                if (outermost) PublishCompileBatch();
            }
            return true;
        }
    }

    private bool IsCompiledOrPending(TypePair key) =>
        _snapshot.Boxed.ContainsKey(key) || (_pendingBoxed != null && _pendingBoxed.ContainsKey(key));

    private bool BeginCompileBatch()
    {
        if (_pendingBoxed != null) return false;
        _pendingBoxed = new Dictionary<TypePair, Func<object, object?, ResolutionContext, object>>();
        _pendingCtxFree = new Dictionary<TypePair, Delegate>();
        return true;
    }

    private void PublishCompileBatch()
    {
        var pendingBoxed = _pendingBoxed!;
        var pendingCtxFree = _pendingCtxFree!;
        _pendingBoxed = null;
        _pendingCtxFree = null;
        if (pendingBoxed.Count == 0) return;

        var current = _snapshot;
        var boxed = new Dictionary<TypePair, Func<object, object?, ResolutionContext, object>>(current.Boxed);
        foreach (var entry in pendingBoxed) boxed[entry.Key] = entry.Value;
        var ctxFree = new Dictionary<TypePair, Delegate>(current.CtxFree);
        foreach (var entry in pendingCtxFree) ctxFree[entry.Key] = entry.Value;
        _snapshot = new MapSnapshot(boxed, ctxFree);
    }

    private void CompileTypeMap(TypePair key, TypeMap typeMap)
    {
        if (typeMap.ConvertUsingFunc != null)
        {
            AddCompiled(key, typeMap.ConvertUsingFunc, null);
            return;
        }

        if (TryBuildEnumPairMap(typeMap.SourceType, typeMap.DestinationType, out var enumBoxed, out var enumCtxFree))
        {
            AddCompiled(key, enumBoxed, enumCtxFree);
            return;
        }

        var ctxFree = Execution.ExpressionBuilder.TryBuildCtxFreeDelegate(typeMap, _typeMaps, _globalConverters);
        if (ctxFree != null)
        {
            var boxed = Execution.ExpressionBuilder.CreateBoxedWrapper(typeMap.SourceType, typeMap.DestinationType, ctxFree);
            AddCompiled(key, boxed, ctxFree);
            return;
        }

        var compiled = Execution.ExpressionBuilder.BuildMappingDelegate(
            typeMap, _typeMaps, _compiledMaps, DefaultMaxDepth, _globalConverters);
        AddCompiled(key, compiled, null);
    }

    private void AddCompiled(TypePair key, Func<object, object?, ResolutionContext, object> boxed, Delegate? ctxFree)
    {
        _compiledMaps.Add(key, boxed);
        _pendingBoxed![key] = boxed;
        if (ctxFree != null) _pendingCtxFree![key] = ctxFree;
    }

    private static IEnumerable<TypeMap> TopologicalOrder(Dictionary<TypePair, TypeMap> typeMaps)
    {
        var visited = new HashSet<TypePair>();
        var result  = new List<TypeMap>(typeMaps.Count);

        void Visit(TypeMap map)
        {
            var key = new TypePair(map.SourceType, map.DestinationType);
            if (!visited.Add(key)) return;

            var srcDetails  = TypeDetails.Get(map.SourceType);
            var destDetails = TypeDetails.Get(map.DestinationType);

            foreach (var destProp in destDetails.WritableProperties)
            {
                if (!srcDetails.ReadableByName.TryGetValue(destProp.Name, out var srcProp)) continue;

                var nestedPair = new TypePair(srcProp.PropertyType, destProp.PropertyType);
                if (typeMaps.TryGetValue(nestedPair, out var nestedMap))
                    Visit(nestedMap);
            }

            result.Add(map);
        }

        foreach (var kvp in typeMaps) Visit(kvp.Value);
        return result;
    }

    private static void InvertMapFromMembers(TypeMap reverseMap)
    {
        if (reverseMap.ReversedMap == null) return;

        var destDetails = TypeDetails.Get(reverseMap.DestinationType);
        foreach (var forward in reverseMap.ReversedMap.PropertyMaps)
        {
            if (forward.Ignored || forward.DestinationProperty.GetGetMethod() == null) continue;
            if (forward.DirectSourceMemberName is not { } name) continue;
            var destProp = destDetails.WritableProperties.FirstOrDefault(p => p.Name == name);
            if (destProp?.GetSetMethod() == null) continue;

            reverseMap.PropertyMaps.RemoveAll(p => p.DestinationProperty.Name == name);
            reverseMap.PropertyMaps.Add(new PropertyMap
            {
                DestinationProperty = destProp,
                SourceMemberName = forward.DestinationProperty.Name
            });
        }
    }

    private void ResolveIncludeAllDerived()
    {
        var baseMaps = _typeMaps.Values
            .Where(m => m.IncludeAllDerivedFlag)
            .ToList();

        foreach (var baseMap in baseMaps)
        {
            var basePair = new TypePair(baseMap.SourceType, baseMap.DestinationType);

            foreach (var kvp in _typeMaps)
            {
                var derivedMap = kvp.Value;
                if (derivedMap == baseMap) continue;
                if (derivedMap.BaseMapTypePair.HasValue) continue;

                if (baseMap.SourceType.IsAssignableFrom(derivedMap.SourceType) &&
                    baseMap.DestinationType.IsAssignableFrom(derivedMap.DestinationType))
                {
                    derivedMap.BaseMapTypePair = basePair;
                }
            }
        }
    }

    private void ResolveIncludeBaseChains()
    {
        foreach (var typeMap in _typeMaps.Values)
        {
            if (typeMap.BaseMapTypePair.HasValue)
                typeMap.EffectivePropertyMaps = BuildEffectivePropertyMaps(typeMap);
        }
    }

    private List<PropertyMap> BuildEffectivePropertyMaps(TypeMap typeMap)
    {
        var chain = new List<TypeMap> { typeMap };
        var visited = new HashSet<TypePair> { new TypePair(typeMap.SourceType, typeMap.DestinationType) };
        var current = typeMap;
        while (current.BaseMapTypePair.HasValue)
        {
            var basePair = current.BaseMapTypePair.Value;
            if (!visited.Add(basePair))
                throw new InvalidOperationException(
                    $"Circular IncludeBase() reference detected involving map " +
                    $"{typeMap.SourceType.Name} -> {typeMap.DestinationType.Name}.");
            if (!_typeMaps.TryGetValue(basePair, out var baseTypeMap)) break;
            chain.Add(baseTypeMap);
            current = baseTypeMap;
        }

        var mostDerived = new Dictionary<string, PropertyMap>(StringComparer.OrdinalIgnoreCase);
        var merged = new Dictionary<string, PropertyMap>(StringComparer.OrdinalIgnoreCase);
        foreach (var levelMap in chain)
        {
            foreach (var propMap in levelMap.PropertyMaps)
            {
                var name = propMap.DestinationProperty.Name;
                if (merged.TryGetValue(name, out var derived))
                {
                    merged[name] = derived.WithInherited(propMap);
                    continue;
                }
                mostDerived[name] = propMap;
                merged[name] = propMap;
            }
        }

        var ordered = new List<PropertyMap>();
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            foreach (var propMap in chain[i].PropertyMaps)
            {
                var name = propMap.DestinationProperty.Name;
                if (ReferenceEquals(mostDerived[name], propMap)) ordered.Add(merged[name]);
            }
        }

        return ordered;
    }

    public IMapper CreateMapper() => new Mapper(this);

    /// <summary>
    /// Creates a mapper for one source/destination pair. Its calls are ordinary interface calls rather than generic
    /// virtual calls, which makes it the fastest way to call a single map repeatedly.
    /// </summary>
    public IMapper<TSource, TDestination> CreateMapper<TSource, TDestination>()
        => new TypedMapper<TSource, TDestination>(CreateMapper());

    internal Delegate? GetOrCompileListDelegate(TypePair key)
    {
        if (_runtimeListMaps.TryGetValue(key, out var cached)) return cached;
        if (!_typeMaps.TryGetValue(key, out var typeMap)) return null;
        var del = Execution.ExpressionBuilder.TryBuildCtxFreeListDelegate(typeMap, _typeMaps, _globalConverters);
        if (del == null) return null;
        return _runtimeListMaps.GetOrAdd(key, del);
    }

    internal Delegate? GetOrCompilePatchDelegate(TypePair key)
    {
        if (_runtimePatchMaps.TryGetValue(key, out var cached)) return cached;
        if (!_typeMaps.TryGetValue(key, out var typeMap)) return null;
        var del = Execution.ExpressionBuilder.TryBuildPatchDelegate(typeMap, _globalConverters);
        if (del == null) return null;
        return _runtimePatchMaps.GetOrAdd(key, del);
    }

    internal bool TryGetOrCompileSameTypeMap(TypePair key,
        out Func<object, object?, ResolutionContext, object>? boxedDel,
        out Delegate? ctxFreeDel)
    {
        if (_runtimeSameTypeMaps.TryGetValue(key, out var cached))
        {
            boxedDel   = cached.Boxed;
            ctxFreeDel = cached.CtxFree;
            return true;
        }

        boxedDel   = null;
        ctxFreeDel = null;

        var type = key.SourceType;
        if (type != key.DestinationType) return false;
        if (type.IsPrimitive || type == typeof(string) || type.IsEnum) return false;
        if (type.IsValueType) return false;
        if (type.IsAbstract || type.IsInterface) return false;
        if (type.GetConstructor(Type.EmptyTypes) == null) return false;
        if (Internal.ReflectionHelper.IsCollectionType(type)) return false;
        if (Internal.ReflectionHelper.IsDictionaryType(type)) return false;

        var entry = _runtimeSameTypeMaps.GetOrAdd(key, k =>
        {
            var syntheticMap = new TypeMap
            {
                SourceType = type,
                DestinationType = type,
                ShouldMapProperty = ShouldMapProperty
            };

            var ctxFree = Execution.ExpressionBuilder.TryBuildCtxFreeDelegate(
                syntheticMap, _typeMaps, _globalConverters);
            if (ctxFree != null)
            {
                var boxed = Execution.ExpressionBuilder.CreateBoxedWrapper(type, type, ctxFree);
                return new OpenGenericEntry(boxed, ctxFree);
            }

            var compiled = Execution.ExpressionBuilder.BuildMappingDelegate(
                syntheticMap, _typeMaps, _compiledMaps, DefaultMaxDepth, _globalConverters);
            return new OpenGenericEntry(compiled, null);
        });

        boxedDel   = entry.Boxed;
        ctxFreeDel = entry.CtxFree;
        return true;
    }

    internal bool TryGetOrCompileOpenGenericMap(TypePair key,
        out Func<object, object?, ResolutionContext, object>? boxedDel,
        out Delegate? ctxFreeDel)
    {
        if (_runtimeOpenGenericEntries.TryGetValue(key, out var cached))
        {
            boxedDel   = cached.Boxed;
            ctxFreeDel = cached.CtxFree;
            return true;
        }

        boxedDel   = null;
        ctxFreeDel = null;

        var template = FindOpenGenericTemplate(key.SourceType, key.DestinationType);
        if (template == null)
            return false;

        var entry = _runtimeOpenGenericEntries.GetOrAdd(key,
            k => CompileOpenGenericEntry(template, k.SourceType, k.DestinationType));
        boxedDel   = entry.Boxed;
        ctxFreeDel = entry.CtxFree;
        return true;
    }

    private OpenGenericEntry CompileOpenGenericEntry(TypeMap template, Type srcType, Type destType)
    {
        var closedTypeMap = CloseGenericTypeMap(template, srcType, destType);
        closedTypeMap.ShouldMapProperty = ShouldMapProperty;

        if (closedTypeMap.ConvertUsingFunc != null)
            return new OpenGenericEntry(closedTypeMap.ConvertUsingFunc, null);

        var ctxFreeResult = Execution.ExpressionBuilder.TryBuildCtxFreeDelegate(
            closedTypeMap, _typeMaps, _globalConverters);
        if (ctxFreeResult != null)
        {
            var boxed = Execution.ExpressionBuilder.CreateBoxedWrapper(srcType, destType, ctxFreeResult);
            return new OpenGenericEntry(boxed, ctxFreeResult);
        }

        var compiled = Execution.ExpressionBuilder.BuildMappingDelegate(
            closedTypeMap, _typeMaps, _compiledMaps, DefaultMaxDepth, _globalConverters);
        return new OpenGenericEntry(compiled, null);
    }

    private TypeMap? FindOpenGenericTemplate(Type srcType, Type destType)
    {
        if (srcType.IsGenericType && destType.IsGenericType)
        {
            var srcDef  = srcType.GetGenericTypeDefinition();
            var destDef = destType.GetGenericTypeDefinition();
            if (_openGenericRegistrations.TryGetValue((srcDef, destDef), out var t1))
                return t1;
        }

        if (destType.IsGenericType)
        {
            var destDef = destType.GetGenericTypeDefinition();
            if (_openGenericRegistrations.TryGetValue((srcType, destDef), out var t2))
                return t2;
            foreach (var iface in srcType.GetInterfaces())
            {
                if (_openGenericRegistrations.TryGetValue((iface, destDef), out var ti))
                    return ti;
            }
            for (var bt = srcType.BaseType; bt != null && bt != typeof(object); bt = bt.BaseType)
            {
                if (_openGenericRegistrations.TryGetValue((bt, destDef), out var tb))
                    return tb;
                if (bt.IsGenericType && _openGenericRegistrations.TryGetValue((bt.GetGenericTypeDefinition(), destDef), out var tbg))
                    return tbg;
            }
        }

        if (srcType.IsGenericType)
        {
            var srcDef = srcType.GetGenericTypeDefinition();
            if (_openGenericRegistrations.TryGetValue((srcDef, destType), out var t3))
                return t3;
        }

        return null;
    }

    private static TypeMap CloseGenericTypeMap(TypeMap template, Type srcType, Type destType)
    {
        Func<object, object?, ResolutionContext, object>? convertFunc = template.ConvertUsingFunc;
        if (convertFunc == null && template.OpenGenericConverterType != null)
        {
            var genArgs = destType.IsGenericType ? destType.GetGenericArguments()
                        : srcType.IsGenericType ? srcType.GetGenericArguments()
                        : Array.Empty<Type>();
            if (genArgs.Length > 0)
            {
                try
                {
                    var closedConverterType = template.OpenGenericConverterType.MakeGenericType(genArgs);
                    var converter = Activator.CreateInstance(closedConverterType)!;
                    var method = closedConverterType.GetMethod("Convert")
                        ?? throw new InvalidOperationException(
                            $"Type {TypeNameHelper.Readable(closedConverterType)} does not have a Convert method.");
                    convertFunc = (src, dest, ctx) => method.Invoke(converter, new[] { src, dest, ctx })!;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        $"Failed to close generic converter {TypeNameHelper.Readable(template.OpenGenericConverterType)} " +
                        $"for {TypeNameHelper.Pair(srcType, destType)}", ex);
                }
            }
        }

        var closedMap = new TypeMap
        {
            SourceType                = srcType,
            DestinationType           = destType,
            ConvertUsingFunc          = convertFunc,
            CustomConstructor         = template.CustomConstructor,
            CustomConstructorWithCtx  = template.CustomConstructorWithCtx,
            BeforeMapAction           = template.BeforeMapAction,
            AfterMapAction            = template.AfterMapAction,
            BeforeMapCtxAction        = template.BeforeMapCtxAction,
            AfterMapCtxAction         = template.AfterMapCtxAction,
            MaxDepth                  = template.MaxDepth,
            IncludeAllDerivedFlag     = template.IncludeAllDerivedFlag,
            BaseMapTypePair           = template.BaseMapTypePair,
            ValidationRules           = template.ValidationRules,
            AllowNullCollections      = template.AllowNullCollections,
        };

        if (template.PropertyMaps.Count > 0)
        {
            var closedDestDetails = Internal.TypeDetails.Get(destType);
            foreach (var pm in template.PropertyMaps)
            {
                var closedDestProp = closedDestDetails.WritableProperties
                    .FirstOrDefault(p => p.Name == pm.DestinationProperty.Name);
                if (closedDestProp == null) continue;

                closedMap.PropertyMaps.Add(pm.WithDestination(closedDestProp));
            }
        }

        return closedMap;
    }

    internal Dictionary<TypePair, TypeMap> TypeMaps => _typeMaps;

    /// <summary>
    /// Builds an <see cref="System.Linq.Expressions.Expression{TDelegate}"/> that projects
    /// <typeparamref name="TSource"/> to <typeparamref name="TDestination"/> using the
    /// registered type map. The expression is suitable for use with LINQ providers (e.g.
    /// EF Core) and is never compiled by EggMapper — pass it directly to
    /// <c>IQueryable.Select()</c> or use the <c>ProjectTo</c> extension method.
    /// </summary>
    public System.Linq.Expressions.Expression<Func<TSource, TDestination>>
        BuildProjection<TSource, TDestination>()
        => Execution.ProjectionBuilder.Build<TSource, TDestination>(this);

    /// <summary>
    /// Returns a human-readable string representation of the compiled expression tree
    /// for the <typeparamref name="TSource"/> → <typeparamref name="TDestination"/> map.
    /// Returns null when no expression tree is available (e.g. flexible delegate path or
    /// ConvertUsing maps).
    /// </summary>
    public string? GetMappingExpressionText<TSource, TDestination>()
    {
        var key = new TypePair(typeof(TSource), typeof(TDestination));
        if (!_typeMaps.TryGetValue(key, out var typeMap))
            return null;
        TryGetOrCompile(key);
        return typeMap.MappingExpression?.ToString();
    }

    public void AssertConfigurationIsValid()
    {
        var invalidMaps = new List<InvalidMap>();
        foreach (var kvp in _typeMaps)
        {
            var typeMap = kvp.Value;
            var destDetails = TypeDetails.Get(typeMap.DestinationType);
            var srcDetails = TypeDetails.Get(typeMap.SourceType);
            var unmappedMembers = new List<System.Reflection.PropertyInfo>();
            var converterBuildsDestination = typeMap.ConvertUsingFunc != null || typeMap.OpenGenericConverterType != null;
            var membersToCheck = converterBuildsDestination
                ? Array.Empty<System.Reflection.PropertyInfo>()
                : destDetails.WritableProperties;

            foreach (var destProp in membersToCheck)
            {
                if (ShouldMapProperty != null && !ShouldMapProperty(destProp)) continue;

                var propMaps = typeMap.EffectivePropertyMaps ?? typeMap.PropertyMaps;
                var propMap = propMaps.FirstOrDefault(p => p.DestinationProperty.Name == destProp.Name);

                if (propMap?.Ignored == true) continue;
                if (propMap?.HasUseValue == true) continue;
                if (propMap?.UseDestinationValue == true) continue;
                if (propMap?.HasResolver == true) continue;

                var sourceMemberName = propMap?.SourceMemberName ?? destProp.Name;
                srcDetails.ReadableByName.TryGetValue(sourceMemberName, out var srcProp);

                if (srcProp == null && !ReflectionHelper.HasFlattenedSource(destProp.Name, srcDetails))
                    unmappedMembers.Add(destProp);
            }

            if (unmappedMembers.Count > 0 || typeMap.AlsoDefinedIn?.Count > 0)
                invalidMaps.Add(new InvalidMap(typeMap, unmappedMembers));
        }

        if (invalidMaps.Count > 0)
            throw new InvalidOperationException(ConfigurationValidationMessage.Build(invalidMaps));
    }

    internal string DescribeMissingMap(Type sourceType, Type destinationType)
    {
        var message =
            $"No mapping configured for {TypeNameHelper.Pair(sourceType, destinationType)}. " +
            $"Call CreateMap<{TypeNameHelper.Readable(sourceType)}, {TypeNameHelper.Readable(destinationType)}>() in your mapper configuration";
        return _typeMaps.ContainsKey(new TypePair(destinationType, sourceType))
            ? message + $", or add .ReverseMap() to the existing CreateMap<{TypeNameHelper.Readable(destinationType)}, {TypeNameHelper.Readable(sourceType)}>()."
            : message + ".";
    }
}
