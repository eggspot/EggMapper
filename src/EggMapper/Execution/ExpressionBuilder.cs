using System.Collections;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using EggMapper.Internal;

namespace EggMapper.Execution;

internal static class ExpressionBuilder
{
    private static readonly ConcurrentDictionary<PropertyInfo, Func<object, object?>> Getters = new();
    private static readonly ConcurrentDictionary<PropertyInfo, Action<object, object?>> Setters = new();

    private static readonly ConcurrentDictionary<(Type Dest, Type Src), ConstructorInfo?> CollectionWrapperCtors = new();

    internal static ConstructorInfo? FindCollectionWrapperCtor(Type destType, Type sourceType) =>
        CollectionWrapperCtors.GetOrAdd((destType, sourceType), key =>
        {
            var direct = key.Dest.GetConstructor(new[] { key.Src });
            if (direct != null) return direct;

            var ifaces = key.Src.GetInterfaces();
            for (int i = 0; i < ifaces.Length; i++)
            {
                if (!ifaces[i].IsGenericType) continue;
                var ctor = key.Dest.GetConstructor(new[] { ifaces[i] });
                if (ctor != null) return ctor;
            }
            for (int i = 0; i < ifaces.Length; i++)
            {
                if (ifaces[i].IsGenericType) continue;
                var ctor = key.Dest.GetConstructor(new[] { ifaces[i] });
                if (ctor != null) return ctor;
            }
            return null;
        });

    private static readonly MethodInfo EnumParseMethod =
        typeof(Enum).GetMethod("Parse", new[] { typeof(Type), typeof(string), typeof(bool) })!;
    private static readonly MethodInfo ObjectToStringMethod =
        typeof(object).GetMethod("ToString", Type.EmptyTypes)!;
    private static readonly MethodInfo CreateEmptyCollectionMethod =
        typeof(ExpressionBuilder).GetMethod(nameof(CreateEmptyCollection),
            BindingFlags.NonPublic | BindingFlags.Static)!;

    private static Func<object, object?> GetOrBuildGetter(PropertyInfo prop) =>
        Getters.GetOrAdd(prop, BuildGetter);

    private static Func<object, object?> GetCurrentValueReader(PropertyInfo destProp) =>
        destProp.GetGetMethod() != null ? GetOrBuildGetter(destProp) : static _ => null;

    private static Action<object, object?> GetOrBuildSetter(PropertyInfo prop) =>
        Setters.GetOrAdd(prop, BuildSetter);

    private static Func<object, object?> BuildGetter(PropertyInfo prop)
    {
        var param = Expression.Parameter(typeof(object), "obj");
        var declaringType = prop.DeclaringType!;
        var cast = Expression.Convert(param, declaringType);
        var propAccess = Expression.Property(cast, prop);
        var boxed = Expression.Convert(propAccess, typeof(object));
        return Expression.Lambda<Func<object, object?>>(boxed, param).Compile();
    }

    private static Action<object, object?> BuildSetter(PropertyInfo prop)
    {
        var setter = prop.GetSetMethod()
            ?? throw new InvalidOperationException(
                $"Property '{prop.DeclaringType?.Name}.{prop.Name}' has no public setter and cannot be mapped.");
        var objParam = Expression.Parameter(typeof(object), "obj");
        var valParam = Expression.Parameter(typeof(object), "val");
        var declaringType = prop.DeclaringType!;
        Expression instance = declaringType.IsValueType
            ? Expression.Unbox(objParam, declaringType)
            : Expression.Convert(objParam, declaringType);
        var valCast = Expression.Convert(valParam, prop.PropertyType);
        var call = Expression.Call(instance, setter, valCast);
        return Expression.Lambda<Action<object, object?>>(call, objParam, valParam).Compile();
    }

    private static NewExpression NewWithoutArguments(Type type, ConstructorInfo? parameterlessCtor)
        => parameterlessCtor != null ? Expression.New(parameterlessCtor) : Expression.New(type);

    private static Func<object, object> BuildFactory(TypeMap typeMap, TypeConversionRegistry? conversions)
    {
        if (typeMap.CustomConstructor != null)
            return typeMap.CustomConstructor;

        var destType = typeMap.DestinationType;
        var destDetails = TypeDetails.Get(destType);
        var defaultCtor = destDetails.ParameterlessCtor;

        if (destDetails.CanConstructWithoutArguments)
        {
            var srcParam = Expression.Parameter(typeof(object), "_");
            var newExpr = NewWithoutArguments(destType, defaultCtor);
            var boxed = Expression.Convert(newExpr, typeof(object));
            return Expression.Lambda<Func<object, object>>(boxed, srcParam).Compile();
        }

        var srcType = typeMap.SourceType;
        var srcDetails = TypeDetails.Get(srcType);
        var found = FindBestConstructor(destDetails, srcDetails);
        if (found != null)
        {
            var (bestCtor, bestParams) = found.Value;
            var objSrcParam = Expression.Parameter(typeof(object), "src");
            var typedSrcVar = Expression.Variable(srcType, "s");
            var args = BuildCtorArgExpressions(bestParams, typedSrcVar, srcDetails, conversions);
            var newExpr = Expression.New(bestCtor, args);
            var boxed = Expression.Convert(newExpr, typeof(object));
            var body = Expression.Block(new[] { typedSrcVar },
                Expression.Assign(typedSrcVar, Expression.Convert(objSrcParam, srcType)),
                boxed);
            return Expression.Lambda<Func<object, object>>(body, objSrcParam).Compile();
        }

        return _ => Activator.CreateInstance(destType)
            ?? throw new MappingException($"Cannot create instance of {TypeNameHelper.Readable(destType)}");
    }

    public static Func<object, object?, ResolutionContext, object> BuildMappingDelegate(
        TypeMap typeMap,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        CompiledMapStore compiledMaps,
        int defaultMaxDepth = 32,
        TypeConversionRegistry? globalConverters = null)
    {
        if (TryBuildTypedDelegate(typeMap, allTypeMaps, compiledMaps, out var fastDel, globalConverters))
            return fastDel!;

        return BuildFlexibleDelegate(typeMap, allTypeMaps, compiledMaps, defaultMaxDepth, globalConverters);
    }

    public static Delegate? TryBuildCtxFreeDelegate(
        TypeMap typeMap,
        Dictionary<TypePair, TypeMap>? allTypeMaps = null,
        TypeConversionRegistry? globalConverters = null)
    {
        if (typeMap.ConvertUsingFunc != null) return null;
        if (typeMap.ShouldMapProperty != null) return null;
        if (typeMap.BeforeMapAction != null) return null;
        if (typeMap.AfterMapAction  != null) return null;
        if (typeMap.BeforeMapCtxAction != null) return null;
        if (typeMap.AfterMapCtxAction  != null) return null;
        if (typeMap.MaxDepth > 0) return null;
        if (typeMap.BaseMapTypePair.HasValue) return null;
        if (typeMap.ValidationRules?.Count > 0) return null;
        if (typeMap.CustomConstructorWithCtx != null) return null;
        if (ReflectionHelper.IsCollectionType(typeMap.SourceType)) return null;
        if (ReflectionHelper.IsCollectionType(typeMap.DestinationType)) return null;

        globalConverters = globalConverters?.ForMap(typeMap);
        var srcType  = typeMap.SourceType;
        var destType = typeMap.DestinationType;

        var destDetailsCf = TypeDetails.Get(destType);
        var defaultCtor = destDetailsCf.ParameterlessCtor;
        (ConstructorInfo Ctor, ParameterInfo[] Params)? bestCtorCf = null;
        if (!destDetailsCf.CanConstructWithoutArguments && typeMap.CustomConstructor == null)
        {
            var srcDetailsCf = TypeDetails.Get(srcType);
            bestCtorCf = FindBestConstructor(destDetailsCf, srcDetailsCf);
            if (bestCtorCf == null && !destType.IsValueType) return null;
        }

        var srcDetails  = TypeDetails.Get(srcType);
        var destDetails = TypeDetails.Get(destType);

        var srcParam  = Expression.Parameter(srcType,  "src");
        var destParam = Expression.Parameter(destType, "existingDest");
        var dVar      = Expression.Variable(destType, "d");

        var stmts = new List<Expression>(typeMap.PropertyMaps.Count + destDetails.WritableProperties.Length + 2);

        Expression newDestExpr;
        if (typeMap.CustomConstructor != null)
            newDestExpr = Expression.Convert(
                Expression.Invoke(Expression.Constant(typeMap.CustomConstructor),
                    Expression.Convert(srcParam, typeof(object))),
                destType);
        else if (bestCtorCf != null)
            newDestExpr = Expression.New(bestCtorCf.Value.Ctor,
                BuildCtorArgExpressions(bestCtorCf.Value.Params, srcParam, srcDetails, globalConverters));
        else
            newDestExpr = NewWithoutArguments(destType, defaultCtor);

        var constructedMembers = !destType.IsValueType && typeMap.CustomConstructor == null && bestCtorCf == null
            ? ConstructedMemberVariables.For(destDetails)
            : null;

        if (constructedMembers != null)
        {
            stmts.Add(Expression.IfThenElse(
                Expression.ReferenceNotEqual(
                    Expression.Convert(destParam, typeof(object)),
                    Expression.Constant(null, typeof(object))),
                Expression.Block(new[] { (Expression)Expression.Assign(dVar, destParam) }.Concat(constructedMembers.Clear())),
                Expression.Block(new[] { (Expression)Expression.Assign(dVar, newDestExpr) }.Concat(constructedMembers.CaptureFrom(dVar)))));
        }
        else
        {
            Expression initDest = destType.IsValueType
                ? newDestExpr
                : Expression.Condition(
                    Expression.ReferenceNotEqual(
                        Expression.Convert(destParam, typeof(object)),
                        Expression.Constant(null, typeof(object))),
                    destParam,
                    newDestExpr);
            stmts.Add(Expression.Assign(dVar, initDest));
        }

        var processedDestProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var propMap in typeMap.PropertyMaps)
        {
            if (propMap.MapsByConvention) continue;
            processedDestProps.Add(propMap.DestinationProperty.Name);
            if (propMap.Ignored) continue;

            if (propMap.HasConditions || propMap.HasNullSubstitute || propMap.UseDestinationValue || propMap.HasResolver)
                return null;

            if (propMap.HasUseValue)
            {
                try
                {
                    stmts.Add(Expression.Assign(
                        Expression.Property(dVar, propMap.DestinationProperty),
                        Expression.Convert(
                            Expression.Constant(propMap.UseValue),
                            propMap.DestinationProperty.PropertyType)));
                }
                catch { return null; }
                continue;
            }

            if (propMap.SourceMemberName != null)
            {
                srcDetails.ReadableByName.TryGetValue(propMap.SourceMemberName, out var srcProp);
                if (srcProp == null) continue;

                var assignExpr = TryBuildCtxFreeAssign(srcParam, dVar, srcProp, propMap.DestinationProperty, allTypeMaps, globalConverters, constructedMembers);
                if (assignExpr == null) return null;
                stmts.Add(assignExpr);
            }
        }

        var flatGroups = new FlattenedMemberGroups();

        foreach (var destProp in destDetails.WritableProperties)
        {
            if (processedDestProps.Contains(destProp.Name)) continue;
            processedDestProps.Add(destProp.Name);

            srcDetails.ReadableByName.TryGetValue(destProp.Name, out var srcProp);
            if (srcProp == null)
            {
                if (flatGroups.TryAdd(destProp, srcDetails)) continue;
                if (ReflectionHelper.HasFlattenedSource(destProp.Name, srcDetails))
                    return null;
                var emptyInit = BuildEnsureCollectionInitializedExpr(dVar, destProp, globalConverters);
                if (emptyInit != null) stmts.Add(emptyInit);
                continue;
            }

            var assignExpr = TryBuildCtxFreeAssign(srcParam, dVar, srcProp, destProp, allTypeMaps, globalConverters, constructedMembers);
            if (assignExpr == null) return null;
            stmts.Add(assignExpr);
        }

        if (!flatGroups.TryEmit(srcParam, dVar, stmts, globalConverters)) return null;

        stmts.Add(dVar);

        var bodyVariables = constructedMembers == null
            ? new[] { dVar }
            : new[] { dVar }.Concat(constructedMembers.Variables).ToArray();
        var body     = Expression.Block(bodyVariables, stmts);
        var funcType = typeof(Func<,,>).MakeGenericType(srcType, destType, destType);
        var lambda = Expression.Lambda(funcType, body, srcParam, destParam);
        typeMap.MappingExpression = lambda;
        constructedMembers?.RecordOn(typeMap);
        return lambda.Compile();
    }

    public static Delegate? TryBuildCtxFreeListDelegate(
        TypeMap elemTypeMap,
        Dictionary<TypePair, TypeMap>? allTypeMaps = null,
        TypeConversionRegistry? globalConverters = null)
    {
        var srcElem = elemTypeMap.SourceType;
        var destElem = elemTypeMap.DestinationType;

        if (!CanInlineChildMap(elemTypeMap)) return null;
        if (ReflectionHelper.IsCollectionType(srcElem) || ReflectionHelper.IsCollectionType(destElem)) return null;
        if (EnumConversion.IsEnumPair(srcElem, destElem)) return null;

        globalConverters = globalConverters?.ForMap(elemTypeMap);
        var destElemDetails = TypeDetails.Get(destElem);
        var destCtor = destElemDetails.ParameterlessCtor;
        (ConstructorInfo Ctor, ParameterInfo[] Params)? bestCtorList = null;
        if (!destElemDetails.CanConstructWithoutArguments && elemTypeMap.CustomConstructor == null)
        {
            var srcElemDetails = TypeDetails.Get(srcElem);
            bestCtorList = FindBestConstructor(destElemDetails, srcElemDetails);
            if (bestCtorList == null && !destElem.IsValueType) return null;
        }

        var srcDetails = TypeDetails.Get(srcElem);
        var destDetails = TypeDetails.Get(destElem);

        var elemSrcParam = Expression.Parameter(srcElem, "es");
        var elemDestVar = Expression.Variable(destElem, "ed");
        var elemStmts = new List<Expression>(elemTypeMap.PropertyMaps.Count + destDetails.WritableProperties.Length + 2);

        Expression newDestExpr;
        if (elemTypeMap.CustomConstructor != null)
            newDestExpr = Expression.Convert(
                Expression.Invoke(Expression.Constant(elemTypeMap.CustomConstructor),
                    Expression.Convert(elemSrcParam, typeof(object))),
                destElem);
        else if (bestCtorList != null)
            newDestExpr = Expression.New(bestCtorList.Value.Ctor,
                BuildCtorArgExpressions(bestCtorList.Value.Params, elemSrcParam, srcDetails, globalConverters));
        else
            newDestExpr = NewWithoutArguments(destElem, destCtor);
        elemStmts.Add(Expression.Assign(elemDestVar, newDestExpr));

        var elemConstructedMembers = !destElem.IsValueType && elemTypeMap.CustomConstructor == null && bestCtorList == null
            ? ConstructedMemberVariables.For(destDetails)
            : null;
        if (elemConstructedMembers != null)
            elemStmts.AddRange(elemConstructedMembers.CaptureFrom(elemDestVar));

        var processedProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var propMap in elemTypeMap.PropertyMaps)
        {
            if (propMap.MapsByConvention) continue;
            processedProps.Add(propMap.DestinationProperty.Name);
            if (propMap.Ignored) continue;
            if (propMap.HasConditions || propMap.HasNullSubstitute || propMap.HasResolver)
                return null;

            if (propMap.HasUseValue)
            {
                try
                {
                    elemStmts.Add(Expression.Assign(
                        Expression.Property(elemDestVar, propMap.DestinationProperty),
                        Expression.Convert(Expression.Constant(propMap.UseValue), propMap.DestinationProperty.PropertyType)));
                }
                catch { return null; }
                continue;
            }

            if (propMap.SourceMemberName != null)
            {
                srcDetails.ReadableByName.TryGetValue(propMap.SourceMemberName, out var sp);
                if (sp == null) continue;
                var a = TryBuildCtxFreeAssign(elemSrcParam, elemDestVar, sp, propMap.DestinationProperty, allTypeMaps, globalConverters, elemConstructedMembers);
                if (a == null) return null;
                elemStmts.Add(a);
            }
        }

        var elemFlatGroups = new FlattenedMemberGroups();

        foreach (var destProp in destDetails.WritableProperties)
        {
            if (processedProps.Contains(destProp.Name)) continue;
            processedProps.Add(destProp.Name);

            srcDetails.ReadableByName.TryGetValue(destProp.Name, out var srcProp);
            if (srcProp == null)
            {
                if (elemFlatGroups.TryAdd(destProp, srcDetails)) continue;
                if (ReflectionHelper.HasFlattenedSource(destProp.Name, srcDetails)) return null;
                var emptyInit = BuildEnsureCollectionInitializedExpr(elemDestVar, destProp, globalConverters);
                if (emptyInit != null) elemStmts.Add(emptyInit);
                continue;
            }

            var assign = TryBuildCtxFreeAssign(elemSrcParam, elemDestVar, srcProp, destProp, allTypeMaps, globalConverters, elemConstructedMembers);
            if (assign == null) return null;
            elemStmts.Add(assign);
        }

        if (!elemFlatGroups.TryEmit(elemSrcParam, elemDestVar, elemStmts, globalConverters)) return null;

        elemStmts.Add(elemDestVar);

        var listSrcType = typeof(List<>).MakeGenericType(srcElem);
        var listDestType = typeof(List<>).MakeGenericType(destElem);
        var srcListParam = Expression.Parameter(listSrcType, "source");

        var listVar = Expression.Variable(listDestType, "result");
        var iVar = Expression.Variable(typeof(int), "i");
        var countVar = Expression.Variable(typeof(int), "count");
        var breakLabel = Expression.Label("brk");

        var countProp = listSrcType.GetProperty("Count")!;
        var itemProp = listSrcType.GetProperty("Item")!;
        var listCtor = listDestType.GetConstructor(new[] { typeof(int) })!;
        var addMethod = listDestType.GetMethod("Add")!;

        var indexAccess = Expression.MakeIndex(srcListParam, itemProp, new[] { (Expression)iVar });

        var loopBodyStmts = new List<Expression>();
        loopBodyStmts.Add(Expression.Assign(elemSrcParam, indexAccess));

        var continueLabel = Expression.Label("cont");
        if (!srcElem.IsValueType)
        {
            var nullAddDefault = Expression.Block(
                Expression.Call(listVar, addMethod, Expression.Default(destElem)),
                Expression.PostIncrementAssign(iVar),
                Expression.Goto(continueLabel));
            loopBodyStmts.Add(Expression.IfThen(
                Expression.ReferenceEqual(
                    Expression.Convert(elemSrcParam, typeof(object)),
                    Expression.Constant(null, typeof(object))),
                nullAddDefault));
        }

        for (int idx = 0; idx < elemStmts.Count - 1; idx++)
            loopBodyStmts.Add(elemStmts[idx]);
        loopBodyStmts.Add(Expression.Call(listVar, addMethod, elemDestVar));
        loopBodyStmts.Add(Expression.PostIncrementAssign(iVar));
        loopBodyStmts.Add(Expression.Label(continueLabel));

        var fullBody = Expression.Block(
            new[] { listVar, iVar, countVar, elemSrcParam, elemDestVar }.Concat(elemConstructedMembers?.Variables ?? Enumerable.Empty<ParameterExpression>()),
            Expression.Assign(countVar, Expression.Property(srcListParam, countProp)),
            Expression.Assign(listVar, Expression.New(listCtor, countVar)),
            Expression.Assign(iVar, Expression.Constant(0)),
            Expression.Loop(
                Expression.IfThenElse(
                    Expression.LessThan(iVar, countVar),
                    Expression.Block(loopBodyStmts),
                    Expression.Break(breakLabel)),
                breakLabel),
            listVar);

        var funcType = typeof(Func<,>).MakeGenericType(listSrcType, listDestType);
        elemConstructedMembers?.RecordOn(elemTypeMap);
        return Expression.Lambda(funcType, fullBody, srcListParam).Compile();
    }

    private sealed class ConstructedMemberVariables
    {
        private readonly Dictionary<PropertyInfo, ParameterExpression> _variables;
        private readonly HashSet<string> _reused = new(StringComparer.Ordinal);

        private ConstructedMemberVariables(Dictionary<PropertyInfo, ParameterExpression> variables)
        {
            _variables = variables;
        }

        public IEnumerable<ParameterExpression> Variables => _variables.Values;

        public static ConstructedMemberVariables? For(TypeDetails destinationDetails)
        {
            var initialized = destinationDetails.PropertiesInitializedWithNewInstance;
            if (initialized.Count == 0) return null;
            var variables = new Dictionary<PropertyInfo, ParameterExpression>(initialized.Count);
            foreach (var entry in initialized)
                variables[entry.Key] = Expression.Variable(entry.Value, "constructed_" + entry.Key.Name);
            return new ConstructedMemberVariables(variables);
        }

        public IEnumerable<Expression> CaptureFrom(ParameterExpression destination)
        {
            foreach (var entry in _variables)
                yield return Expression.Assign(entry.Value,
                    Expression.Convert(Expression.Property(destination, entry.Key), entry.Value.Type));
        }

        public IEnumerable<Expression> Clear()
        {
            foreach (var variable in _variables.Values)
                yield return Expression.Assign(variable, Expression.Constant(null, variable.Type));
        }

        public bool TryUse(PropertyInfo property, Type requiredType, out ParameterExpression variable)
        {
            if (_variables.TryGetValue(property, out variable!) && variable.Type == requiredType)
            {
                _reused.Add(property.Name);
                return true;
            }
            variable = null!;
            return false;
        }

        public void RecordOn(TypeMap typeMap)
        {
            if (_reused.Count == 0) return;
            lock (typeMap)
            {
                var merged = new HashSet<string>(typeMap.ReusedConstructorMembers ?? Array.Empty<string>(), StringComparer.Ordinal);
                merged.UnionWith(_reused);
                typeMap.ReusedConstructorMembers = merged.ToArray();
            }
        }
    }

    private static Expression? TryBuildCtxFreeAssign(
        ParameterExpression srcParam,
        ParameterExpression dVar,
        PropertyInfo srcProp,
        PropertyInfo destProp,
        Dictionary<TypePair, TypeMap>? allTypeMaps = null,
        TypeConversionRegistry? globalConverters = null,
        ConstructedMemberVariables? constructedMembers = null)
    {
        globalConverters = globalConverters?.ForMember(destProp.Name);
        var srcType    = srcProp.PropertyType;
        var destType   = destProp.PropertyType;
        var srcAccess  = Expression.Property(srcParam, srcProp);
        var destAccess = Expression.Property(dVar, destProp);

        if (ReflectionHelper.IsCollectionType(srcType) && ReflectionHelper.IsCollectionType(destType))
        {
            if (allTypeMaps == null) return null;
            return TryBuildCtxFreeCollectionAssign(srcParam, dVar, srcProp, destProp, allTypeMaps, globalConverters, constructedMembers);
        }
        if (ReflectionHelper.IsCollectionType(srcType) || ReflectionHelper.IsCollectionType(destType))
            return null;

        if (ReflectionHelper.IsDictionaryType(srcType) || ReflectionHelper.IsDictionaryType(destType))
        {
            if (!ReflectionHelper.IsDictionaryType(srcType) || !ReflectionHelper.IsDictionaryType(destType))
                return null;
            return TryBuildCtxFreeDictionaryAssign(srcParam, dVar, srcProp, destProp, globalConverters);
        }

        if (srcType == destType)
            return Expression.Assign(destAccess, srcAccess);

        if (globalConverters != null)
        {
            var converterPair = new TypePair(srcType, destType);
            if (globalConverters.TryGetValue(converterPair, out var converterDel))
            {
                var funcType = typeof(Func<,>).MakeGenericType(srcType, destType);
                return Expression.Assign(destAccess,
                    Expression.Invoke(Expression.Constant(converterDel, funcType), srcAccess));
            }
        }

        if (EnumConversion.IsEnumPair(srcType, destType))
        {
            var enumConversion = EnumConversion.TryBuild(srcAccess, destType, globalConverters);
            return enumConversion == null ? null : Expression.Assign(destAccess, enumConversion);
        }

        if (destType.IsAssignableFrom(srcType))
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));

        var srcUnderlying  = Nullable.GetUnderlyingType(srcType);
        var destUnderlying = Nullable.GetUnderlyingType(destType);

        if (srcUnderlying != null
            && (destType == srcUnderlying || destType.IsAssignableFrom(srcUnderlying)))
        {
            return Expression.Assign(destAccess,
                Expression.Condition(
                    Expression.Property(srcAccess, "HasValue"),
                    Expression.Convert(Expression.Property(srcAccess, "Value"), destType),
                    Expression.Default(destType)));
        }

        if (destUnderlying != null
            && (srcType == destUnderlying || destUnderlying.IsAssignableFrom(srcType)))
        {
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));
        }

        {
            var srcCore  = srcUnderlying  ?? srcType;
            var destCore = destUnderlying ?? destType;
            if (srcCore.IsEnum && destType == typeof(string))
                return BuildEnumToStringAssign(srcAccess, destAccess, srcUnderlying);
            if (srcType == typeof(string) && destCore.IsEnum)
                return BuildStringToEnumAssign(srcAccess, destAccess, destType, destCore);
        }

        if (!srcType.IsValueType && allTypeMaps != null)
        {
            var nested = TryBuildCtxFreeNestedAssign(srcParam, dVar, srcProp, destProp, allTypeMaps, globalConverters, constructedMembers);
            if (nested != null) return nested;
        }

        if (!srcType.IsValueType)
            return null;

        if (destType.IsValueType)
        {
            try   { return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType)); }
            catch { return null; }
        }

        return null;
    }

    private static Expression BuildEnumToStringAssign(
        Expression srcAccess, Expression destAccess, Type? srcNullableUnderlying)
    {
        Expression nameExpr;
        if (srcNullableUnderlying != null)
        {
            nameExpr = Expression.Condition(
                Expression.Property(srcAccess, "HasValue"),
                Expression.Call(
                    Expression.Convert(Expression.Property(srcAccess, "Value"), typeof(object)),
                    ObjectToStringMethod),
                Expression.Constant(null, typeof(string)));
        }
        else
        {
            nameExpr = Expression.Call(
                Expression.Convert(srcAccess, typeof(object)),
                ObjectToStringMethod);
        }
        return Expression.Assign(destAccess, nameExpr);
    }

    private static Expression BuildStringToEnumAssign(
        Expression srcAccess, Expression destAccess, Type destType, Type destEnumCore)
    {
        Expression parseExpr = Expression.Convert(
            Expression.Call(EnumParseMethod,
                Expression.Constant(destEnumCore),
                srcAccess,
                Expression.Constant(true)),
            destEnumCore);

        if (destType != destEnumCore)
            parseExpr = Expression.Convert(parseExpr, destType);

        var nullOrEmpty = Expression.OrElse(
            Expression.ReferenceEqual(srcAccess, Expression.Constant(null, typeof(string))),
            Expression.Equal(
                Expression.Property(srcAccess, nameof(string.Length)),
                Expression.Constant(0)));

        return Expression.Assign(destAccess,
            Expression.Condition(nullOrEmpty, Expression.Default(destType), parseExpr));
    }

    private static bool CanInlineChildMap(TypeMap child)
    {
        if (child.ConvertUsingFunc != null) return false;
        if (child.BeforeMapAction != null || child.BeforeMapCtxAction != null) return false;
        if (child.AfterMapAction != null || child.AfterMapCtxAction != null) return false;
        if (child.MaxDepth > 0 || child.BaseMapTypePair.HasValue) return false;
        if (child.ValidationRules?.Count > 0) return false;
        if (child.CustomConstructorWithCtx != null) return false;
        if (child.ShouldMapProperty != null) return false;
        for (int i = 0; i < child.PropertyMaps.Count; i++)
        {
            var pm = child.PropertyMaps[i];
            if (pm.HasConditions || pm.HasNullSubstitute || pm.UseDestinationValue || pm.HasResolver)
                return false;
        }
        return true;
    }

    private static Expression? TryBuildCtxFreeNestedAssign(
        ParameterExpression srcParam,
        ParameterExpression dVar,
        PropertyInfo srcProp,
        PropertyInfo destProp,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        TypeConversionRegistry? globalConverters = null,
        ConstructedMemberVariables? constructedMembers = null)
    {
        var srcType = srcProp.PropertyType;
        var destType = destProp.PropertyType;
        var typePair = new TypePair(srcType, destType);

        if (!allTypeMaps.TryGetValue(typePair, out var childTypeMap))
            return null;

        if (!CanInlineChildMap(childTypeMap)) return null;

        if (srcType == destType) return null;

        globalConverters = globalConverters?.ForMap(childTypeMap);
        var childDestDetailsCfn = TypeDetails.Get(destType);
        var childDestCtor = childDestDetailsCfn.ParameterlessCtor;
        (ConstructorInfo Ctor, ParameterInfo[] Params)? bestCtorCfn = null;
        if (!childDestDetailsCfn.CanConstructWithoutArguments && childTypeMap.CustomConstructor == null)
        {
            var childSrcDetailsCfn = TypeDetails.Get(srcType);
            bestCtorCfn = FindBestConstructor(childDestDetailsCfn, childSrcDetailsCfn);
            if (bestCtorCfn == null && !destType.IsValueType) return null;
        }

        var childSrcDetails = TypeDetails.Get(srcType);
        var childDestDetails = TypeDetails.Get(destType);

        var srcAccess = Expression.Property(srcParam, srcProp);
        var childSrcVar = Expression.Variable(srcType, "ns_" + srcProp.Name);
        var childDestVar = Expression.Variable(destType, "nd_" + destProp.Name);
        var innerStmts = new List<Expression>();

        Expression newExpr;
        if (childTypeMap.CustomConstructor != null)
            newExpr = Expression.Convert(
                Expression.Invoke(Expression.Constant(childTypeMap.CustomConstructor),
                    Expression.Convert(childSrcVar, typeof(object))),
                destType);
        else if (bestCtorCfn != null)
            newExpr = Expression.New(bestCtorCfn.Value.Ctor,
                BuildCtorArgExpressions(bestCtorCfn.Value.Params, childSrcVar, childSrcDetails, globalConverters));
        else
        {
            newExpr = NewWithoutArguments(destType, childDestCtor);
            if (constructedMembers != null && constructedMembers.TryUse(destProp, destType, out var constructedChild))
                newExpr = Expression.Coalesce(constructedChild, newExpr);
        }
        innerStmts.Add(Expression.Assign(childDestVar, newExpr));

        var processedProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pm in childTypeMap.PropertyMaps)
        {
            if (pm.MapsByConvention) continue;
            processedProps.Add(pm.DestinationProperty.Name);
            if (pm.Ignored) continue;
            if (pm.HasUseValue)
            {
                try
                {
                    innerStmts.Add(Expression.Assign(
                        Expression.Property(childDestVar, pm.DestinationProperty),
                        Expression.Convert(Expression.Constant(pm.UseValue), pm.DestinationProperty.PropertyType)));
                }
                catch { return null; }
                continue;
            }
            if (pm.SourceMemberName != null)
            {
                childSrcDetails.ReadableByName.TryGetValue(pm.SourceMemberName, out var cSrcProp);
                if (cSrcProp == null) continue;
                var assign = TryBuildSimpleInlineAssign(childSrcVar, childDestVar, cSrcProp, pm.DestinationProperty, globalConverters);
                if (assign == null) return null;
                innerStmts.Add(assign);
            }
        }

        var childFlatGroups = new FlattenedMemberGroups();

        foreach (var cDestProp in childDestDetails.WritableProperties)
        {
            if (processedProps.Contains(cDestProp.Name)) continue;
            processedProps.Add(cDestProp.Name);

            childSrcDetails.ReadableByName.TryGetValue(cDestProp.Name, out var cSrcProp);
            if (cSrcProp == null)
            {
                if (childFlatGroups.TryAdd(cDestProp, childSrcDetails)) continue;
                if (ReflectionHelper.HasFlattenedSource(cDestProp.Name, childSrcDetails)) return null;
                var emptyInit = BuildEnsureCollectionInitializedExpr(childDestVar, cDestProp, globalConverters);
                if (emptyInit != null) innerStmts.Add(emptyInit);
                continue;
            }

            var assign = TryBuildSimpleInlineAssign(childSrcVar, childDestVar, cSrcProp, cDestProp, globalConverters);
            if (assign == null) return null;
            innerStmts.Add(assign);
        }

        if (!childFlatGroups.TryEmit(childSrcVar, childDestVar, innerStmts, globalConverters)) return null;

        innerStmts.Add(Expression.Assign(Expression.Property(dVar, destProp), childDestVar));

        return Expression.Block(
            new[] { childSrcVar },
            Expression.Assign(childSrcVar, srcAccess),
            Expression.IfThen(
                Expression.ReferenceNotEqual(
                    Expression.Convert(childSrcVar, typeof(object)),
                    Expression.Constant(null, typeof(object))),
                Expression.Block(new[] { childDestVar }, innerStmts)));
    }

    private static Expression? TryBuildCtxFreeCollectionAssign(
        ParameterExpression srcParam,
        ParameterExpression dVar,
        PropertyInfo srcProp,
        PropertyInfo destProp,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        TypeConversionRegistry? globalConverters = null,
        ConstructedMemberVariables? constructedMembers = null)
    {
        var srcType = srcProp.PropertyType;
        var destType = destProp.PropertyType;
        var srcElem = ReflectionHelper.GetCollectionElementType(srcType);
        var destElem = ReflectionHelper.GetCollectionElementType(destType);
        if (srcElem == null || destElem == null) return null;

        var ilistSrcType = typeof(IList<>).MakeGenericType(srcElem);
        var listDestType = typeof(List<>).MakeGenericType(destElem);
        if (!ilistSrcType.IsAssignableFrom(srcType) || !destType.IsAssignableFrom(listDestType))
            return null;

        var elemTypePair = new TypePair(srcElem, destElem);
        Expression? elemMapExpr = null;

        if (srcElem == destElem)
        {
        }
        else if (EnumConversion.IsEnumPair(srcElem, destElem))
        {
            var enumElemParam = Expression.Parameter(srcElem, "es");
            var enumElemBody = EnumConversion.TryBuild(enumElemParam, destElem, globalConverters);
            if (enumElemBody == null) return null;
            elemMapExpr = Expression.Lambda(typeof(Func<,>).MakeGenericType(srcElem, destElem), enumElemBody, enumElemParam);
        }
        else if (allTypeMaps.TryGetValue(elemTypePair, out var elemTypeMap))
        {
            var elemCtor = TypeDetails.Get(destElem).ParameterlessCtor;
            if (!CanInlineChildMap(elemTypeMap)) return null;
            var elemConverters = globalConverters?.ForMap(elemTypeMap);

            var elemSrcParam = Expression.Parameter(srcElem, "es");
            var elemDestVar = Expression.Variable(destElem, "ed");
            var elemStmts = new List<Expression>();
            Expression newElemExpr;
            if (TypeDetails.Get(destElem).CanConstructWithoutArguments)
                newElemExpr = NewWithoutArguments(destElem, elemCtor);
            else
            {
                var srcElemDetails2 = TypeDetails.Get(srcElem);
                var destElemDetails2 = TypeDetails.Get(destElem);
                var bestCtorCol = FindBestConstructor(destElemDetails2, srcElemDetails2);
                if (bestCtorCol == null && !destElem.IsValueType) return null;
                newElemExpr = bestCtorCol == null
                    ? Expression.New(destElem)
                    : Expression.New(bestCtorCol.Value.Ctor,
                        BuildCtorArgExpressions(bestCtorCol.Value.Params, elemSrcParam, srcElemDetails2, elemConverters));
            }
            elemStmts.Add(Expression.Assign(elemDestVar, newElemExpr));

            var elemSrcDetails = TypeDetails.Get(srcElem);
            var elemDestDetails = TypeDetails.Get(destElem);
            var processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var pm in elemTypeMap.PropertyMaps)
            {
                if (pm.MapsByConvention) continue;
                processed.Add(pm.DestinationProperty.Name);
                if (pm.Ignored) continue;
                if (pm.SourceMemberName != null)
                {
                    elemSrcDetails.ReadableByName.TryGetValue(pm.SourceMemberName, out var sp);
                    if (sp == null) continue;
                    var a = TryBuildSimpleInlineAssign(elemSrcParam, elemDestVar, sp, pm.DestinationProperty, elemConverters);
                    if (a == null) return null;
                    elemStmts.Add(a);
                }
            }

            var elemFlatGroups = new FlattenedMemberGroups();

            foreach (var dp in elemDestDetails.WritableProperties)
            {
                if (processed.Contains(dp.Name)) continue;
                processed.Add(dp.Name);
                elemSrcDetails.ReadableByName.TryGetValue(dp.Name, out var sp);
                if (sp == null)
                {
                    if (elemFlatGroups.TryAdd(dp, elemSrcDetails)) continue;
                    if (ReflectionHelper.HasFlattenedSource(dp.Name, elemSrcDetails)) return null;
                    var emptyInit = BuildEnsureCollectionInitializedExpr(elemDestVar, dp, elemConverters);
                    if (emptyInit != null) elemStmts.Add(emptyInit);
                    continue;
                }
                var a = TryBuildSimpleInlineAssign(elemSrcParam, elemDestVar, sp, dp, elemConverters);
                if (a == null) return null;
                elemStmts.Add(a);
            }

            if (!elemFlatGroups.TryEmit(elemSrcParam, elemDestVar, elemStmts, elemConverters)) return null;

            elemStmts.Add(elemDestVar);
            var elemBody = Expression.Block(new[] { elemDestVar }, elemStmts);
            var elemFuncType = typeof(Func<,>).MakeGenericType(srcElem, destElem);
            elemMapExpr = Expression.Lambda(elemFuncType, elemBody, elemSrcParam);
        }
        else
        {
            return null;
        }

        var srcAccess = Expression.Property(srcParam, srcProp);
        var collVar = Expression.Variable(ilistSrcType, "col_" + srcProp.Name);
        var listVar = Expression.Variable(listDestType, "lst_" + destProp.Name);
        var iVar = Expression.Variable(typeof(int), "i_" + srcProp.Name);
        var countVar = Expression.Variable(typeof(int), "cnt_" + srcProp.Name);
        var breakLabel = Expression.Label("brk_" + srcProp.Name);

        var icolType = typeof(ICollection<>).MakeGenericType(srcElem);
        var countProp = icolType.GetProperty("Count")!;
        var itemProp = _ilistIndexerCache.GetOrAdd(ilistSrcType, t =>
        {
            var props = t.GetProperties();
            for (int pi = 0; pi < props.Length; pi++)
            {
                var idxParams = props[pi].GetIndexParameters();
                if (idxParams.Length == 1 && idxParams[0].ParameterType == typeof(int))
                    return props[pi];
            }
            return null;
        });
        if (itemProp == null) return null;
        var listCtor = listDestType.GetConstructor(new[] { typeof(int) })!;
        var addMethod = listDestType.GetMethod("Add")!;

        var elemAccess = Expression.MakeIndex(collVar, itemProp, new[] { (Expression)iVar });

        Expression addExpr;
        if (elemMapExpr != null)
        {
            var compiledElemMap = Expression.Invoke(elemMapExpr, elemAccess);
            addExpr = Expression.Call(listVar, addMethod, compiledElemMap);
        }
        else
        {
            addExpr = Expression.Call(listVar, addMethod, elemAccess);
        }

        Expression newListExpr = Expression.New(listCtor, countVar);
        Expression nullSourceExpr = BuildNullSourceCollectionExpr(destType, destElem, globalConverters);
        if (constructedMembers != null && constructedMembers.TryUse(destProp, listDestType, out var constructedList))
        {
            var hasConstructedList = Expression.ReferenceNotEqual(constructedList, Expression.Constant(null, listDestType));
            newListExpr = Expression.Condition(hasConstructedList,
                Expression.Block(
                    Expression.Assign(Expression.Property(constructedList, "Capacity"), countVar),
                    constructedList),
                newListExpr);
            if (!KeepsNullCollection(destType, globalConverters))
                nullSourceExpr = Expression.Condition(hasConstructedList,
                    Expression.Convert(constructedList, destType),
                    nullSourceExpr);
        }

        var loop = Expression.Block(
            new[] { collVar, listVar, iVar, countVar },
            Expression.Assign(collVar, Expression.Convert(srcAccess, ilistSrcType)),
            Expression.Assign(countVar, Expression.Property(Expression.Convert(collVar, icolType), countProp)),
            Expression.Assign(listVar, newListExpr),
            Expression.Assign(iVar, Expression.Constant(0)),
            Expression.Loop(
                Expression.IfThenElse(
                    Expression.LessThan(iVar, countVar),
                    Expression.Block(
                        addExpr,
                        Expression.PostIncrementAssign(iVar)),
                    Expression.Break(breakLabel)),
                breakLabel),
            Expression.Assign(Expression.Property(dVar, destProp), Expression.Convert(listVar, destType)));

        return Expression.IfThenElse(
            Expression.ReferenceNotEqual(
                Expression.Convert(srcAccess, typeof(object)),
                Expression.Constant(null, typeof(object))),
            loop,
            Expression.Assign(Expression.Property(dVar, destProp), nullSourceExpr));
    }

    private static bool TryBuildTypedDelegate(
        TypeMap typeMap,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        CompiledMapStore compiledMaps,
        out Func<object, object?, ResolutionContext, object>? result,
        TypeConversionRegistry? globalConverters = null)
    {
        result = null;

        if (typeMap.BeforeMapAction != null || typeMap.BeforeMapCtxAction != null) return false;
        if (typeMap.AfterMapAction != null || typeMap.AfterMapCtxAction != null) return false;
        if (typeMap.MaxDepth > 0) return false;
        if (typeMap.BaseMapTypePair.HasValue) return false;
        if (typeMap.ConvertUsingFunc != null) return false;
        if (typeMap.ShouldMapProperty != null) return false;
        if (typeMap.ValidationRules?.Count > 0) return false;
        if (typeMap.CustomConstructorWithCtx != null) return false;
        if (ReflectionHelper.IsCollectionType(typeMap.SourceType)) return false;
        if (ReflectionHelper.IsCollectionType(typeMap.DestinationType)) return false;

        globalConverters = globalConverters?.ForMap(typeMap);
        var srcType  = typeMap.SourceType;
        var destType = typeMap.DestinationType;

        var destDetailsT = TypeDetails.Get(destType);
        var defaultCtor = destDetailsT.ParameterlessCtor;
        (ConstructorInfo Ctor, ParameterInfo[] Params)? bestCtorT = null;
        if (!destDetailsT.CanConstructWithoutArguments && typeMap.CustomConstructor == null)
        {
            var srcDetailsT = TypeDetails.Get(srcType);
            bestCtorT = FindBestConstructor(destDetailsT, srcDetailsT);
            if (bestCtorT == null && !destType.IsValueType) return false;
        }

        var srcDetails  = TypeDetails.Get(srcType);
        var destDetails = TypeDetails.Get(destType);

        var srcParam  = Expression.Parameter(typeof(object), "src");
        var destParam = Expression.Parameter(typeof(object), "dest");
        var ctxParam  = Expression.Parameter(typeof(ResolutionContext), "ctx");

        var sVar = Expression.Variable(srcType,  "s");
        var dVar = Expression.Variable(destType, "d");

        var stmts = new List<Expression>(typeMap.PropertyMaps.Count + destDetails.WritableProperties.Length + 3);

        stmts.Add(Expression.Assign(sVar, Expression.Convert(srcParam, srcType)));

        Expression newDestExpr;
        if (typeMap.CustomConstructor != null)
            newDestExpr = Expression.Convert(
                Expression.Invoke(Expression.Constant(typeMap.CustomConstructor), srcParam),
                destType);
        else if (bestCtorT != null)
            newDestExpr = Expression.New(bestCtorT.Value.Ctor,
                BuildCtorArgExpressions(bestCtorT.Value.Params, sVar, srcDetails, globalConverters));
        else
            newDestExpr = NewWithoutArguments(destType, defaultCtor);

        stmts.Add(Expression.Assign(dVar,
            Expression.Condition(
                Expression.ReferenceNotEqual(destParam, Expression.Constant(null, typeof(object))),
                Expression.Convert(destParam, destType),
                newDestExpr)));

        var processedDestProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var propMap in typeMap.PropertyMaps)
        {
            if (propMap.MapsByConvention) continue;
            processedDestProps.Add(propMap.DestinationProperty.Name);
            if (propMap.Ignored) continue;

            if (propMap.HasConditions || propMap.HasNullSubstitute || propMap.UseDestinationValue || propMap.HasResolver)
                return false;

            if (propMap.HasUseValue)
            {
                try
                {
                    stmts.Add(Expression.Assign(
                        Expression.Property(dVar, propMap.DestinationProperty),
                        Expression.Convert(
                            Expression.Constant(propMap.UseValue),
                            propMap.DestinationProperty.PropertyType)));
                }
                catch { return false; }
                continue;
            }

            if (propMap.SourceMemberName != null)
            {
                srcDetails.ReadableByName.TryGetValue(propMap.SourceMemberName, out var srcProp);
                if (srcProp == null) continue;

                var assignExpr = TryBuildTypedAssign(
                    sVar, dVar, srcProp, propMap.DestinationProperty,
                    allTypeMaps, compiledMaps, ctxParam, globalConverters);
                if (assignExpr == null) return false;
                stmts.Add(assignExpr);
            }
        }

        foreach (var destProp in destDetails.WritableProperties)
        {
            if (processedDestProps.Contains(destProp.Name)) continue;
            processedDestProps.Add(destProp.Name);

            srcDetails.ReadableByName.TryGetValue(destProp.Name, out var srcProp);
            if (srcProp == null)
            {
                var flatExpr = TryBuildTypedFlattenedAssign(sVar, dVar, destProp, srcDetails, globalConverters);
                if (flatExpr != null)
                {
                    stmts.Add(flatExpr);
                    continue;
                }

                if (ReflectionHelper.HasFlattenedSource(destProp.Name, srcDetails))
                    return false;
                var emptyInit = BuildEnsureCollectionInitializedExpr(dVar, destProp, globalConverters);
                if (emptyInit != null) stmts.Add(emptyInit);
                continue;
            }

            var assignExpr = TryBuildTypedAssign(
                sVar, dVar, srcProp, destProp, allTypeMaps, compiledMaps, ctxParam, globalConverters);
            if (assignExpr == null) return false;
            stmts.Add(assignExpr);
        }

        stmts.Add(Expression.Convert(dVar, typeof(object)));

        var body   = Expression.Block(new[] { sVar, dVar }, stmts);
        var lambda = Expression.Lambda<Func<object, object?, ResolutionContext, object>>(
            body, srcParam, destParam, ctxParam);
        typeMap.MappingExpression = lambda;

        result = lambda.Compile();
        return true;
    }

    private static Expression? TryBuildTypedAssign(
        ParameterExpression sVar,
        ParameterExpression dVar,
        PropertyInfo srcProp,
        PropertyInfo destProp,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        CompiledMapStore compiledMaps,
        ParameterExpression ctxParam,
        TypeConversionRegistry? globalConverters = null)
    {
        globalConverters = globalConverters?.ForMember(destProp.Name);
        var srcType    = srcProp.PropertyType;
        var destType   = destProp.PropertyType;
        var srcAccess  = Expression.Property(sVar, srcProp);
        var destAccess = Expression.Property(dVar, destProp);

        if (ReflectionHelper.IsDictionaryType(srcType) || ReflectionHelper.IsDictionaryType(destType))
        {
            if (!ReflectionHelper.IsDictionaryType(srcType) || !ReflectionHelper.IsDictionaryType(destType))
                return null;
            return TryBuildCtxFreeDictionaryAssign(sVar, dVar, srcProp, destProp, globalConverters);
        }

        if (ReflectionHelper.IsCollectionType(srcType) && ReflectionHelper.IsCollectionType(destType))
        {
            var srcElem  = ReflectionHelper.GetCollectionElementType(srcType);
            var destElem = ReflectionHelper.GetCollectionElementType(destType);
            if (srcElem == null || destElem == null) return null;

            var elemPair = new TypePair(srcElem, destElem);

            var ilistSrcType = typeof(IList<>).MakeGenericType(srcElem);
            var listDestType = typeof(List<>).MakeGenericType(destElem);
            if (ilistSrcType.IsAssignableFrom(srcType)
                && destType.IsAssignableFrom(listDestType)
                && compiledMaps.TryGetOrCompileForBuild(elemPair, out var elemDel))
            {
                var typedMethod = _mapListTypedMethod.MakeGenericMethod(srcElem, destElem);
                var callExpr = Expression.Call(
                    typedMethod,
                    Expression.Convert(srcAccess, ilistSrcType),
                    Expression.Constant(elemDel),
                    ctxParam);

                return Expression.IfThenElse(
                    Expression.ReferenceNotEqual(
                        Expression.Convert(srcAccess, typeof(object)),
                        Expression.Constant(null, typeof(object))),
                    Expression.Assign(destAccess, Expression.Convert(callExpr, destType)),
                    Expression.Assign(destAccess, BuildNullSourceCollectionExpr(destType, destElem, globalConverters)));
            }

            var mapsConst   = Expression.Constant(compiledMaps);
            var pairConst   = Expression.Constant(elemPair);
            var destTConst  = Expression.Constant(destType);
            var srcEConst   = Expression.Constant(srcElem);
            var destEConst  = Expression.Constant(destElem);

            var fallbackCallExpr = Expression.Call(
                _mapCollectionPropHelperMethod,
                Expression.Convert(srcAccess, typeof(object)),
                mapsConst, pairConst, destTConst, srcEConst, destEConst,
                ctxParam);

            return Expression.IfThenElse(
                Expression.ReferenceNotEqual(
                    Expression.Convert(srcAccess, typeof(object)),
                    Expression.Constant(null, typeof(object))),
                Expression.Assign(destAccess, Expression.Convert(fallbackCallExpr, destType)),
                Expression.Assign(destAccess, BuildNullSourceCollectionExpr(destType, destElem, globalConverters)));
        }

        if (srcType == destType)
            return Expression.Assign(destAccess, srcAccess);

        if (globalConverters != null)
        {
            var converterPair = new TypePair(srcType, destType);
            if (globalConverters.TryGetValue(converterPair, out var converterDel))
            {
                var funcType = typeof(Func<,>).MakeGenericType(srcType, destType);
                return Expression.Assign(destAccess,
                    Expression.Invoke(Expression.Constant(converterDel, funcType), srcAccess));
            }
        }

        if (EnumConversion.IsEnumPair(srcType, destType))
        {
            var enumConversion = EnumConversion.TryBuild(srcAccess, destType, globalConverters);
            return enumConversion == null ? null : Expression.Assign(destAccess, enumConversion);
        }

        if (destType.IsAssignableFrom(srcType))
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));

        var srcUnderlying  = Nullable.GetUnderlyingType(srcType);
        var destUnderlying = Nullable.GetUnderlyingType(destType);

        if (srcUnderlying != null
            && (destType == srcUnderlying || destType.IsAssignableFrom(srcUnderlying)))
        {
            return Expression.Assign(destAccess,
                Expression.Condition(
                    Expression.Property(srcAccess, "HasValue"),
                    Expression.Convert(Expression.Property(srcAccess, "Value"), destType),
                    Expression.Default(destType)));
        }

        if (destUnderlying != null
            && (srcType == destUnderlying || destUnderlying.IsAssignableFrom(srcType)))
        {
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));
        }

        var typePair = new TypePair(srcType, destType);
        if (allTypeMaps.ContainsKey(typePair) && !srcType.IsValueType)
        {
            var inlinedExpr = TryBuildInlinedNestedAssign(
                sVar, dVar, srcProp, destProp, allTypeMaps, compiledMaps, ctxParam, globalConverters);
            if (inlinedExpr != null)
                return inlinedExpr;

            Expression callExpr;

            if (compiledMaps.TryGetOrCompileForBuild(typePair, out var childDel))
            {
                callExpr = Expression.Invoke(
                    Expression.Constant(childDel),
                    Expression.Convert(srcAccess, typeof(object)),
                    Expression.Constant(null, typeof(object)),
                    ctxParam);
            }
            else
            {
                callExpr = Expression.Call(
                    _mapNestedHelperMethod,
                    Expression.Convert(srcAccess, typeof(object)),
                    Expression.Constant(compiledMaps),
                    Expression.Constant(typePair),
                    ctxParam);
            }

            return Expression.IfThen(
                Expression.ReferenceNotEqual(
                    Expression.Convert(srcAccess, typeof(object)),
                    Expression.Constant(null, typeof(object))),
                Expression.Assign(destAccess, Expression.Convert(callExpr, destType)));
        }

        if (srcType.IsValueType && destType.IsValueType)
        {
            try   { return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType)); }
            catch { return null; }
        }

        return null;
    }

    private static Expression? TryBuildInlinedNestedAssign(
        ParameterExpression sVar,
        ParameterExpression dVar,
        PropertyInfo srcProp,
        PropertyInfo destProp,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        CompiledMapStore compiledMaps,
        ParameterExpression ctxParam,
        TypeConversionRegistry? globalConverters = null)
    {
        var srcType = srcProp.PropertyType;
        var destType = destProp.PropertyType;
        var typePair = new TypePair(srcType, destType);

        if (!allTypeMaps.TryGetValue(typePair, out var childTypeMap))
            return null;

        if (!CanInlineChildMap(childTypeMap)) return null;

        globalConverters = globalConverters?.ForMap(childTypeMap);
        var childDestDetailsTn = TypeDetails.Get(destType);
        var childDestCtor = childDestDetailsTn.ParameterlessCtor;
        (ConstructorInfo Ctor, ParameterInfo[] Params)? bestCtorTn = null;
        if (!childDestDetailsTn.CanConstructWithoutArguments && childTypeMap.CustomConstructor == null)
        {
            var childSrcDetailsTn = TypeDetails.Get(srcType);
            bestCtorTn = FindBestConstructor(childDestDetailsTn, childSrcDetailsTn);
            if (bestCtorTn == null && !destType.IsValueType) return null;
        }

        var childSrcDetails = TypeDetails.Get(srcType);
        var childDestDetails = TypeDetails.Get(destType);

        var srcAccess = Expression.Property(sVar, srcProp);
        var childSrcVar = Expression.Variable(srcType, "cs_" + srcProp.Name);
        var childDestVar = Expression.Variable(destType, "cd_" + destProp.Name);

        var innerStmts = new List<Expression>();

        Expression newChildExpr;
        if (childTypeMap.CustomConstructor != null)
            newChildExpr = Expression.Convert(
                Expression.Invoke(Expression.Constant(childTypeMap.CustomConstructor),
                    Expression.Convert(childSrcVar, typeof(object))),
                destType);
        else if (bestCtorTn != null)
            newChildExpr = Expression.New(bestCtorTn.Value.Ctor,
                BuildCtorArgExpressions(bestCtorTn.Value.Params, childSrcVar, childSrcDetails, globalConverters));
        else
            newChildExpr = NewWithoutArguments(destType, childDestCtor);
        innerStmts.Add(Expression.Assign(childDestVar, newChildExpr));

        var processedProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pm in childTypeMap.PropertyMaps)
        {
            if (pm.MapsByConvention) continue;
            processedProps.Add(pm.DestinationProperty.Name);
            if (pm.Ignored) continue;

            if (pm.HasUseValue)
            {
                try
                {
                    innerStmts.Add(Expression.Assign(
                        Expression.Property(childDestVar, pm.DestinationProperty),
                        Expression.Convert(Expression.Constant(pm.UseValue), pm.DestinationProperty.PropertyType)));
                }
                catch { return null; }
                continue;
            }

            if (pm.SourceMemberName != null)
            {
                childSrcDetails.ReadableByName.TryGetValue(pm.SourceMemberName, out var cSrcProp);
                if (cSrcProp == null) continue;

                var assign = TryBuildSimpleInlineAssign(childSrcVar, childDestVar, cSrcProp, pm.DestinationProperty, globalConverters);
                if (assign == null) return null;
                innerStmts.Add(assign);
            }
        }

        var childFlatGroups = new FlattenedMemberGroups();

        foreach (var cDestProp in childDestDetails.WritableProperties)
        {
            if (processedProps.Contains(cDestProp.Name)) continue;
            processedProps.Add(cDestProp.Name);

            childSrcDetails.ReadableByName.TryGetValue(cDestProp.Name, out var cSrcProp);
            if (cSrcProp == null)
            {
                if (childFlatGroups.TryAdd(cDestProp, childSrcDetails)) continue;
                if (ReflectionHelper.HasFlattenedSource(cDestProp.Name, childSrcDetails)) return null;
                var emptyInit = BuildEnsureCollectionInitializedExpr(childDestVar, cDestProp, globalConverters);
                if (emptyInit != null) innerStmts.Add(emptyInit);
                continue;
            }

            var assign = TryBuildSimpleInlineAssign(childSrcVar, childDestVar, cSrcProp, cDestProp, globalConverters);
            if (assign == null) return null;
            innerStmts.Add(assign);
        }

        if (!childFlatGroups.TryEmit(childSrcVar, childDestVar, innerStmts, globalConverters)) return null;

        innerStmts.Add(Expression.Assign(Expression.Property(dVar, destProp), childDestVar));

        return Expression.Block(
            new[] { childSrcVar },
            Expression.Assign(childSrcVar, srcAccess),
            Expression.IfThen(
                Expression.ReferenceNotEqual(
                    Expression.Convert(childSrcVar, typeof(object)),
                    Expression.Constant(null, typeof(object))),
                Expression.Block(new[] { childDestVar }, innerStmts)));
    }

    private static Expression? TryBuildSimpleInlineAssign(
        ParameterExpression srcVar, ParameterExpression destVar,
        PropertyInfo srcProp, PropertyInfo destProp,
        TypeConversionRegistry? globalConverters = null)
    {
        globalConverters = globalConverters?.ForMember(destProp.Name);
        var srcType = srcProp.PropertyType;
        var destType = destProp.PropertyType;
        var srcAccess = Expression.Property(srcVar, srcProp);
        var destAccess = Expression.Property(destVar, destProp);

        if (ReflectionHelper.IsCollectionType(srcType) || ReflectionHelper.IsCollectionType(destType))
            return null;

        var emptyDictionaryType = destType.IsAssignableFrom(srcType)
            ? FindEmptyCollectionTypeForNullSource(destType, globalConverters)
            : null;
        if (emptyDictionaryType != null)
            return Expression.Assign(destAccess,
                Expression.Coalesce(Expression.Convert(srcAccess, destType), BuildEmptyCollectionAsExpr(emptyDictionaryType, destType)));

        if (srcType == destType)
            return Expression.Assign(destAccess, srcAccess);

        if (globalConverters != null)
        {
            var converterPair = new TypePair(srcType, destType);
            if (globalConverters.TryGetValue(converterPair, out var converterDel))
            {
                var funcType = typeof(Func<,>).MakeGenericType(srcType, destType);
                return Expression.Assign(destAccess,
                    Expression.Invoke(Expression.Constant(converterDel, funcType), srcAccess));
            }
        }

        if (EnumConversion.IsEnumPair(srcType, destType))
        {
            var enumConversion = EnumConversion.TryBuild(srcAccess, destType, globalConverters);
            return enumConversion == null ? null : Expression.Assign(destAccess, enumConversion);
        }

        if (destType.IsAssignableFrom(srcType))
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));

        var srcUnderlying = Nullable.GetUnderlyingType(srcType);
        if (srcUnderlying != null && (destType == srcUnderlying || destType.IsAssignableFrom(srcUnderlying)))
            return Expression.Assign(destAccess,
                Expression.Condition(
                    Expression.Property(srcAccess, "HasValue"),
                    Expression.Convert(Expression.Property(srcAccess, "Value"), destType),
                    Expression.Default(destType)));

        var destUnderlying = Nullable.GetUnderlyingType(destType);
        if (destUnderlying != null && (srcType == destUnderlying || destUnderlying.IsAssignableFrom(srcType)))
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));

        {
            var srcCore  = srcUnderlying  ?? srcType;
            var destCore = destUnderlying ?? destType;
            if (srcCore.IsEnum && destType == typeof(string))
                return BuildEnumToStringAssign(srcAccess, destAccess, srcUnderlying);
            if (srcType == typeof(string) && destCore.IsEnum)
                return BuildStringToEnumAssign(srcAccess, destAccess, destType, destCore);
        }

        if (srcType.IsValueType && destType.IsValueType)
        {
            try { return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType)); }
            catch { return null; }
        }

        return null;
    }

    private static List<PropertyInfo>? TryGetFlattenedPropertyChain(
        string destName,
        Type destType,
        TypeDetails srcDetails)
    {
        foreach (var srcProp in srcDetails.ReadableProperties)
        {
            if (!destName.StartsWith(srcProp.Name, StringComparison.OrdinalIgnoreCase)) continue;
            var remainder = destName.Substring(srcProp.Name.Length);
            if (string.IsNullOrEmpty(remainder)) continue;

            var nestedDetails = TypeDetails.Get(srcProp.PropertyType);

            if (nestedDetails.ReadableByName.TryGetValue(remainder, out var nestedProp))
            {
                var nestedType = nestedProp.PropertyType;
                if (destType.IsAssignableFrom(nestedType) || (nestedType.IsValueType && destType.IsValueType))
                    return new List<PropertyInfo> { srcProp, nestedProp };
            }

            var deepChain = TryGetFlattenedPropertyChain(remainder, destType, nestedDetails);
            if (deepChain != null)
            {
                deepChain.Insert(0, srcProp);
                return deepChain;
            }
        }
        return null;
    }

    private static (PropertyInfo NavProp, PropertyInfo NestedProp)? TryGetFlattenedPropInfo(
        PropertyInfo destProp,
        TypeDetails srcDetails)
    {
        var chain = TryGetFlattenedPropertyChain(destProp.Name, destProp.PropertyType, srcDetails);
        if (chain == null || chain.Count < 2) return null;
        if (chain.Count == 2) return (chain[0], chain[1]);
        return null;
    }

    private sealed class FlattenedMemberGroups
    {
        private Dictionary<string, (PropertyInfo NavProp, List<(PropertyInfo NestedProp, PropertyInfo DestProp)> Items)>? _groups;

        public bool TryAdd(PropertyInfo destProp, TypeDetails srcDetails)
        {
            var flatInfo = TryGetFlattenedPropInfo(destProp, srcDetails);
            if (flatInfo == null) return false;

            var (navProp, nestedProp) = flatInfo.Value;
            _groups ??= new Dictionary<string, (PropertyInfo NavProp, List<(PropertyInfo NestedProp, PropertyInfo DestProp)> Items)>(StringComparer.OrdinalIgnoreCase);
            if (!_groups.TryGetValue(navProp.Name, out var group))
                _groups[navProp.Name] = group = (navProp, new List<(PropertyInfo, PropertyInfo)>());
            group.Items.Add((nestedProp, destProp));
            return true;
        }

        public bool TryEmit(
            ParameterExpression srcVar, ParameterExpression destVar, List<Expression> stmts, TypeConversionRegistry? conversions)
        {
            if (_groups == null) return true;

            foreach (var group in _groups.Values)
                foreach (var item in group.Items)
                    if (EnumConversion.RequiresRegisteredMap(item.NestedProp.PropertyType, item.DestProp.PropertyType, conversions))
                        return false;

            foreach (var group in _groups.Values)
                EmitGroupedFlattenedAssigns(srcVar, destVar, group.NavProp, group.Items, stmts, conversions);
            return true;
        }
    }

    private static void EmitGroupedFlattenedAssigns(
        ParameterExpression srcParam,
        ParameterExpression dVar,
        PropertyInfo navProp,
        List<(PropertyInfo NestedProp, PropertyInfo DestProp)> items,
        List<Expression> stmts,
        TypeConversionRegistry? conversions = null)
    {
        var navAccess = Expression.Property(srcParam, navProp);
        var navType = navProp.PropertyType;

        if (navType.IsValueType)
        {
            foreach (var (nestedProp, destProp) in items)
            {
                var nestedAccess = Expression.Property(navAccess, nestedProp);
                var destAccess = Expression.Property(dVar, destProp);
                var memberConversions = conversions?.ForMember(destProp.Name);
                var assign = TryBuildFlattenedAssignExpr(nestedAccess, destAccess, nestedProp.PropertyType, destProp.PropertyType, memberConversions);
                if (assign != null) stmts.Add(assign);
            }
            return;
        }

        var navVar = Expression.Variable(navType, navProp.Name.ToLowerInvariant() + "_nav");
        var innerStmts = new List<Expression>(items.Count);
        var nullNavStmts = new List<Expression>();

        foreach (var (nestedProp, destProp) in items)
        {
            var nestedAccess = Expression.Property(navVar, nestedProp);
            var destAccess = Expression.Property(dVar, destProp);
            var memberConversions = conversions?.ForMember(destProp.Name);
            var assign = TryBuildFlattenedAssignExpr(nestedAccess, destAccess, nestedProp.PropertyType, destProp.PropertyType, memberConversions);
            if (assign == null) continue;
            innerStmts.Add(assign);
            nullNavStmts.Add(Expression.Assign(destAccess, BuildNullFlattenedValueExpr(destProp.PropertyType, memberConversions)));
        }

        if (innerStmts.Count == 0) return;

        var navIsNotNull = Expression.ReferenceNotEqual(
            Expression.Convert(navVar, typeof(object)),
            Expression.Constant(null, typeof(object)));
        stmts.Add(Expression.Block(
            new[] { navVar },
            Expression.Assign(navVar, navAccess),
            Expression.IfThenElse(navIsNotNull, Expression.Block(innerStmts), Expression.Block(nullNavStmts))));
    }

    private static Expression? TryBuildFlattenedAssignExpr(
        Expression srcExpr, Expression destAccess, Type srcType, Type destType,
        TypeConversionRegistry? conversions = null)
    {
        var emptyType = FindEmptyCollectionTypeForNullSource(destType, conversions);
        if (emptyType != null)
            return Expression.Assign(destAccess,
                Expression.Coalesce(Expression.Convert(srcExpr, destType), BuildEmptyCollectionAsExpr(emptyType, destType)));
        if (srcType == destType)
            return Expression.Assign(destAccess, srcExpr);
        if (EnumConversion.IsEnumPair(srcType, destType))
        {
            var enumConversion = EnumConversion.TryBuild(srcExpr, destType, conversions);
            return enumConversion == null ? null : Expression.Assign(destAccess, enumConversion);
        }
        if (ReflectionHelper.IsNullableType(srcType) && destType.IsValueType && !ReflectionHelper.IsNullableType(destType))
            srcExpr = Expression.Call(srcExpr, nameof(Nullable<int>.GetValueOrDefault), Type.EmptyTypes);
        try { return Expression.Assign(destAccess, Expression.Convert(srcExpr, destType)); }
        catch (InvalidOperationException) { return null; }
    }

    private static Type? FindEmptyCollectionTypeForNullSource(Type destType, TypeConversionRegistry? conversions)
        => KeepsNullCollection(destType, conversions) ? null : FindEmptyCollectionType(destType);

    private static readonly ConcurrentDictionary<Type, Type?> EmptyCollectionTypes = new();

    private static Type? FindEmptyCollectionType(Type destType)
        => EmptyCollectionTypes.GetOrAdd(destType, ComputeEmptyCollectionType);

    private static Type? ComputeEmptyCollectionType(Type destType)
    {
        if (destType.IsValueType) return null;
        if (!ReflectionHelper.IsCollectionType(destType) && !ReflectionHelper.IsDictionaryType(destType)) return null;
        if (destType.IsArray) return destType.GetArrayRank() == 1 ? destType : null;

        var elemType = ReflectionHelper.GetCollectionElementType(destType);
        if (elemType == null) return null;

        var listType = typeof(List<>).MakeGenericType(elemType);
        if (destType.IsAssignableFrom(listType)) return listType;
        var hashSetType = typeof(HashSet<>).MakeGenericType(elemType);
        if (destType.IsAssignableFrom(hashSetType)) return hashSetType;
        if (elemType.IsGenericType && elemType.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
        {
            var dictionaryType = typeof(Dictionary<,>).MakeGenericType(elemType.GetGenericArguments());
            if (destType.IsAssignableFrom(dictionaryType)) return dictionaryType;
        }

        if (destType.IsAbstract) return null;
        return destType.GetConstructor(Type.EmptyTypes) != null || FindCollectionWrapperCtor(destType, listType) != null
            ? destType
            : null;
    }

    private static Expression BuildEmptyCollectionAsExpr(Type emptyType, Type destType)
        => Expression.Convert(
            BuildEmptyCollectionExpr(emptyType, ReflectionHelper.GetCollectionElementType(emptyType)!), destType);

    private static Expression BuildNullFlattenedValueExpr(Type destType, TypeConversionRegistry? conversions)
    {
        var emptyType = FindEmptyCollectionTypeForNullSource(destType, conversions);
        return emptyType == null ? Expression.Default(destType) : BuildEmptyCollectionAsExpr(emptyType, destType);
    }

    private static Expression? TryBuildTypedFlattenedAssign(
        ParameterExpression sVar,
        ParameterExpression dVar,
        PropertyInfo destProp,
        TypeDetails srcDetails,
        TypeConversionRegistry? conversions = null)
    {
        conversions = conversions?.ForMember(destProp.Name);
        var chain = TryGetFlattenedPropertyChain(destProp.Name, destProp.PropertyType, srcDetails);
        if (chain == null || chain.Count < 2) return null;

        var destType = destProp.PropertyType;
        var leafType = chain[chain.Count - 1].PropertyType;

        if (!destType.IsAssignableFrom(leafType) && !(leafType.IsValueType && destType.IsValueType))
            return null;

        Expression current = sVar;
        var accessExprs = new List<Expression>(chain.Count);
        for (int i = 0; i < chain.Count; i++)
        {
            current = Expression.Property(current, chain[i]);
            accessExprs.Add(current);
        }

        var destAccess = Expression.Property(dVar, destProp);
        var assignExpr = TryBuildFlattenedAssignExpr(current, destAccess, leafType, destType, conversions);
        if (assignExpr == null) return null;

        for (int i = chain.Count - 2; i >= 0; i--)
        {
            if (chain[i].PropertyType.IsValueType) continue;
            var isNotNull = Expression.ReferenceNotEqual(
                Expression.Convert(accessExprs[i], typeof(object)),
                Expression.Constant(null, typeof(object)));
            assignExpr = Expression.IfThenElse(isNotNull, assignExpr,
                Expression.Assign(destAccess, BuildNullFlattenedValueExpr(destType, conversions)));
        }

        return assignExpr;
    }

    private static readonly MethodInfo _mapNestedHelperMethod =
        typeof(ExpressionBuilder).GetMethod(nameof(MapNestedHelper),
            BindingFlags.NonPublic | BindingFlags.Static)!;

    private static readonly MethodInfo _mapCollectionPropHelperMethod =
        typeof(ExpressionBuilder).GetMethod(nameof(MapCollectionPropHelper),
            BindingFlags.NonPublic | BindingFlags.Static)!;

    private static Expression? BuildEnsureCollectionInitializedExpr(
        Expression destExpr, PropertyInfo destProp, TypeConversionRegistry? conversions)
    {
        if (conversions is { InitializeUnmatchedCollections: false }) return null;
        var propType = destProp.PropertyType;
        if (propType.IsValueType) return null;
        if (!ReflectionHelper.IsCollectionType(propType)) return null;
        var elemType = ReflectionHelper.GetCollectionElementType(propType);
        if (elemType == null || FindEmptyCollectionType(propType) == null) return null;

        var propAccess = Expression.Property(destExpr, destProp);
        var emptyExpr = BuildEmptyCollectionExpr(propType, elemType);
        var assignEmpty = Expression.Assign(propAccess, emptyExpr);
        var nullCheck = Expression.Equal(propAccess, Expression.Constant(null, propType));
        return Expression.IfThen(nullCheck, assignEmpty);
    }

    private static object CreateEmptyCollection(Type destType)
    {
        var elemType = ReflectionHelper.GetCollectionElementType(destType);
        if (elemType != null)
        {
            if (destType.IsArray) return Array.CreateInstance(elemType, 0);
            var listType = typeof(List<>).MakeGenericType(elemType);
            var emptyType = FindEmptyCollectionType(destType);
            if (emptyType != null && emptyType != destType)
                return Activator.CreateInstance(emptyType)!;

            if (destType.GetConstructor(Type.EmptyTypes) == null)
            {
                var emptyList = Activator.CreateInstance(listType)!;
                var ctor = FindCollectionWrapperCtor(destType, listType);
                if (ctor != null)
                {
                    try { return ctor.Invoke(new[] { emptyList }); }
                    catch (TargetInvocationException tie) when (tie.InnerException != null)
                    {
                        throw tie.InnerException;
                    }
                }
                throw new InvalidOperationException(
                    $"Cannot construct empty collection of type '{TypeNameHelper.Readable(destType)}': " +
                    $"no parameterless constructor and no single-argument constructor accepting " +
                    $"List<{TypeNameHelper.Readable(elemType)}> or any of its interfaces.");
            }
        }
        return Activator.CreateInstance(destType)!;
    }

    private static bool KeepsNullCollection(Type destType, TypeConversionRegistry? conversions)
        => conversions is { AllowNullCollections: true } && !destType.IsValueType;

    private static object? CreateNullSourceCollection(Type destType, TypeConversionRegistry? conversions)
        => KeepsNullCollection(destType, conversions) ? null : CreateEmptyCollection(destType);

    private static Expression BuildNullSourceCollectionExpr(
        Type destType, Type destElem, TypeConversionRegistry? conversions)
        => KeepsNullCollection(destType, conversions)
            ? Expression.Constant(null, destType)
            : BuildEmptyCollectionExpr(destType, destElem);

    private static Expression BuildEmptyCollectionExpr(Type destType, Type destElem)
    {
        if (destType.IsArray)
            return Expression.NewArrayBounds(destElem, Expression.Constant(0));

        var listType = typeof(List<>).MakeGenericType(destElem);
        if (destType.IsAssignableFrom(listType))
        {
            var ctor = listType.GetConstructor(Type.EmptyTypes)!;
            return Expression.Convert(Expression.New(ctor), destType);
        }

        var hashSetType = typeof(HashSet<>).MakeGenericType(destElem);
        if (destType.IsAssignableFrom(hashSetType))
        {
            var ctor = hashSetType.GetConstructor(Type.EmptyTypes)!;
            return Expression.Convert(Expression.New(ctor), destType);
        }

        var directCtor = destType.GetConstructor(Type.EmptyTypes);
        if (directCtor != null)
            return Expression.New(directCtor);

        return Expression.Convert(
            Expression.Call(CreateEmptyCollectionMethod, Expression.Constant(destType)),
            destType);
    }

    private static object MapNestedHelper(
        object srcVal,
        CompiledMapStore maps,
        TypePair pair,
        ResolutionContext ctx)
    {
        if (maps.TryGetOrCompile(pair, out var del))
            return del(srcVal, null, ctx);
        return MapOrConvert(srcVal, pair.DestinationType, ctx)!;
    }

    private static object? MapCollectionPropHelper(
        object? srcColl,
        CompiledMapStore maps,
        TypePair elemPair,
        Type destCollType,
        Type srcElemType,
        Type destElemType,
        ResolutionContext ctx)
    {
        if (srcColl == null) return null;
        return MapCollectionInternal(
            (IEnumerable)srcColl, destCollType, srcElemType, destElemType, elemPair, maps, ctx);
    }

    internal static List<TDest> MapListTyped<TSrc, TDest>(
        IList<TSrc> source,
        Func<object, object?, ResolutionContext, object> elemMapper,
        ResolutionContext ctx)
    {
        var count = source.Count;
        var result = new List<TDest>(count);
        for (int i = 0; i < count; i++)
        {
            var item = source[i];
            if (item == null) { result.Add(default!); continue; }
            result.Add((TDest)elemMapper(item, null, ctx));
        }
        return result;
    }

    private static readonly MethodInfo _mapListTypedMethod =
        typeof(ExpressionBuilder).GetMethod(nameof(MapListTyped),
            BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public)!;

    private static readonly ConcurrentDictionary<Type, PropertyInfo?> _ilistIndexerCache = new();

    private static readonly MethodInfo _wrapCtxFreeAsBoxedMethod =
        typeof(ExpressionBuilder).GetMethod(nameof(WrapCtxFreeAsBoxed),
            BindingFlags.NonPublic | BindingFlags.Static)!;

    internal static Func<object, object?, ResolutionContext, object> CreateBoxedWrapper(
        Type srcType, Type destType, Delegate ctxFreeWithDest)
        => (Func<object, object?, ResolutionContext, object>)
            _wrapCtxFreeAsBoxedMethod
                .MakeGenericMethod(srcType, destType)
                .Invoke(null, new object[] { ctxFreeWithDest })!;

    private static Func<object, object?, ResolutionContext, object> WrapCtxFreeAsBoxed<TSrc, TDest>(
        Func<TSrc, TDest, TDest> ctxFree)
        => (src, dest, ctx) => ctxFree((TSrc)src, dest != null ? (TDest)dest : default!)!;

    private static Func<object, object?, ResolutionContext, object> BuildFlexibleDelegate(
        TypeMap typeMap,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        CompiledMapStore compiledMaps,
        int defaultMaxDepth = 32,
        TypeConversionRegistry? conversions = null)
    {
        conversions = conversions?.ForMap(typeMap);
        var factory = BuildFactory(typeMap, conversions);
        var ctxCtor = typeMap.CustomConstructorWithCtx;
        var srcDetails = TypeDetails.Get(typeMap.SourceType);
        var destDetails = TypeDetails.Get(typeMap.DestinationType);

        var mappingActions = new List<Action<object, object, ResolutionContext>>();
        var mappingActionNames = new List<string>();
        var processedDestProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var propMap in typeMap.EffectivePropertyMaps ?? typeMap.PropertyMaps)
        {
            if (propMap.MapsByConvention) continue;
            var propName = propMap.DestinationProperty.Name;
            processedDestProps.Add(propName);
            if (propMap.Ignored) continue;
            var action = BuildPropertyAction(propMap, srcDetails, compiledMaps, conversions);
            if (action != null)
            {
                mappingActions.Add(action);
                mappingActionNames.Add(propName);
            }
        }

        var shouldMapProperty = typeMap.ShouldMapProperty;
        foreach (var destProp in destDetails.WritableProperties)
        {
            if (processedDestProps.Contains(destProp.Name)) continue;
            if (shouldMapProperty != null && !shouldMapProperty(destProp)) continue;
            processedDestProps.Add(destProp.Name);
            var action = BuildConventionAction(destProp, srcDetails, allTypeMaps, compiledMaps, conversions);
            if (action != null)
            {
                mappingActions.Add(action);
                mappingActionNames.Add(destProp.Name);
            }
        }

        var actionsArray = mappingActions.ToArray();
        var actionNamesArray = mappingActionNames.ToArray();
        var beforeMap = typeMap.BeforeMapAction;
        var afterMap = typeMap.AfterMapAction;
        var beforeMapCtx = typeMap.BeforeMapCtxAction;
        var afterMapCtx = typeMap.AfterMapCtxAction;
        var maxDepth = typeMap.MaxDepth > 0 ? typeMap.MaxDepth : defaultMaxDepth;
        var validationRules = typeMap.ValidationRules;

        return (object src, object? dest, ResolutionContext ctx) =>
        {
            if (maxDepth > 0 && ctx.Depth >= maxDepth)
                return dest!;

            var typedDest = dest ?? (ctxCtor != null ? ctxCtor(src, ctx) : factory(src));
            int actionIndex = -1;

            try
            {
                beforeMap?.Invoke(src, typedDest);
                beforeMapCtx?.Invoke(src, typedDest, ctx);

                ctx.Depth++;
                try
                {
                    for (int i = 0; i < actionsArray.Length; i++)
                    {
                        actionIndex = i;
                        actionsArray[i](src, typedDest, ctx);
                    }
                }
                finally
                {
                    ctx.Depth--;
                }

                afterMap?.Invoke(src, typedDest);
                afterMapCtx?.Invoke(src, typedDest, ctx);

                if (validationRules != null && validationRules.Count > 0)
                {
                    List<string>? violations = null;
                    for (int i = 0; i < validationRules.Count; i++)
                    {
                        var (predicate, message) = validationRules[i];
                        if (!predicate(typedDest))
                        {
                            violations ??= new List<string>();
                            violations.Add(message);
                        }
                    }
                    if (violations != null)
                        throw new MappingValidationException(violations);
                }
            }
            catch (MappingValidationException)
            {
                throw;
            }
            catch (MappingException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var memberName = actionIndex >= 0 && actionIndex < actionNamesArray.Length
                    ? actionNamesArray[actionIndex]
                    : null;
                if (memberName != null)
                    throw new MappingException(src.GetType(), typedDest.GetType(), memberName, ex);
                throw new MappingException(src.GetType(), typedDest.GetType(), ex);
            }

            return typedDest;
        };
    }

    private static Action<object, object, ResolutionContext>? BuildPropertyAction(
        PropertyMap propMap,
        TypeDetails srcDetails,
        CompiledMapStore compiledMaps,
        TypeConversionRegistry? conversions)
    {
        if (propMap.Ignored) return null;
        if (propMap.UseDestinationValue) return null;

        var destProp = propMap.DestinationProperty;
        conversions = conversions?.ForMember(destProp.Name);
        var setter = GetOrBuildSetter(destProp);

        if (propMap.HasUseValue)
        {
            var useVal = propMap.UseValue;
            return (src, dest, ctx) => setter(dest, useVal);
        }

        if (propMap.MemberCondition != null)
            return BuildMemberConditionAction(propMap, propMap.MemberCondition, srcDetails, compiledMaps, conversions);

        if (propMap.CustomResolver != null)
        {
            var resolver = propMap.CustomResolver;
            var condition = propMap.Condition;
            var fullCondition = propMap.FullCondition;
            var preCondition = propMap.PreCondition;
            var nullSub = propMap.NullSubstitute;
            var hasNullSub = propMap.HasNullSubstitute;
            var destType = destProp.PropertyType;

            return (src, dest, ctx) =>
            {
                if (preCondition != null && !preCondition(src)) return;
                if (condition != null && !condition(src)) return;
                if (fullCondition != null && !fullCondition(src, dest)) return;

                object? val;
                try { val = resolver(src, dest); }
                catch (NullReferenceException) { val = null; }
                if (hasNullSub && val == null) val = nullSub;
                setter(dest, MapResolvedValue(val, destType, ctx, conversions));
            };
        }

        var readResolved = BuildResolverReader(propMap);
        if (readResolved != null)
        {
            var destType = destProp.PropertyType;
            return (src, dest, ctx) =>
            {
                if (!ConditionsHold(propMap, src, dest)) return;
                var value = readResolved(src, dest, ctx);
                if (value == null && propMap.HasNullSubstitute) value = propMap.NullSubstitute;
                setter(dest, MapResolvedValue(value, destType, ctx, conversions));
            };
        }

        srcDetails.ReadableByName.TryGetValue(propMap.SourceMemberName ?? destProp.Name, out var srcProp);
        if (srcProp != null)
            return BuildDirectPropAction(srcProp, destProp, propMap, compiledMaps, conversions);

        return propMap.SourceMemberName == null
            ? TryBuildFlattenedAction(destProp, srcDetails, compiledMaps, conversions, propMap)
            : null;
    }

    private static bool ConditionsHold(PropertyMap propMap, object src, object dest)
        => (propMap.PreCondition == null || propMap.PreCondition(src))
            && (propMap.Condition == null || propMap.Condition(src))
            && (propMap.FullCondition == null || propMap.FullCondition(src, dest));

    private static Func<object, object, ResolutionContext, object?>? BuildResolverReader(PropertyMap propMap)
    {
        if (propMap.CustomResolver != null)
        {
            var resolver = propMap.CustomResolver;
            return (src, dest, _) =>
            {
                try { return resolver(src, dest); }
                catch (NullReferenceException) { return null; }
            };
        }

        if (propMap.ContextResolver == null && propMap.ValueResolverFactory == null) return null;

        var contextResolver = propMap.ContextResolver;
        var resolverFactory = propMap.ValueResolverFactory;
        var readCurrent = GetCurrentValueReader(propMap.DestinationProperty);
        return (src, dest, ctx) =>
        {
            var resolver = contextResolver ?? CreateValueResolver(resolverFactory!, ctx);
            var currentValue = readCurrent(dest);
            try { return resolver(src, dest, currentValue, ctx); }
            catch (NullReferenceException) { return null; }
        };
    }

    private static Func<object, object?, object?, ResolutionContext, object?> CreateValueResolver(
        Func<IServiceProvider, Func<object, object?, object?, ResolutionContext, object?>> resolverFactory,
        ResolutionContext ctx)
    {
        if (ctx.ServiceProvider == null)
            throw new InvalidOperationException(
                "IMemberValueResolver requires DI. Use services.AddEggMapper() for dependency injection.");
        return resolverFactory(ctx.ServiceProvider);
    }

    private static Action<object, object, ResolutionContext>? BuildMemberConditionAction(
        PropertyMap propMap,
        Func<object, object?, object?, bool> memberCondition,
        TypeDetails srcDetails,
        CompiledMapStore compiledMaps,
        TypeConversionRegistry? conversions)
    {
        var destProp = propMap.DestinationProperty;
        var destType = destProp.PropertyType;
        var setter = GetOrBuildSetter(destProp);

        Func<object?, ResolutionContext, object?>? mapValue = null;
        var readValue = BuildResolverReader(propMap);
        if (readValue == null)
        {
            var sourceMember = FindSourceMember(propMap, srcDetails);
            if (sourceMember == null) return null;
            var (readMember, sourceType) = sourceMember.Value;
            mapValue = BuildValueMapper(sourceType, destType, compiledMaps, conversions);
            if (mapValue == null) return null;
            readValue = (src, _, _) => readMember(src);
        }

        return (src, dest, ctx) =>
        {
            if (!ConditionsHold(propMap, src, dest)) return;

            var value = readValue(src, dest, ctx);
            var substituted = value == null && propMap.HasNullSubstitute;
            if (substituted) value = propMap.NullSubstitute;
            if (!propMap.MemberConditionSeesMappedValue && !memberCondition(src, dest, value)) return;

            var mapped = value == null || substituted || mapValue == null
                ? MapResolvedValue(value, destType, ctx, conversions)
                : mapValue(value, ctx);
            if (propMap.MemberConditionSeesMappedValue && !memberCondition(src, dest, mapped)) return;

            setter(dest, mapped);
        };
    }

    private static (Func<object, object?> Read, Type Type)? FindSourceMember(PropertyMap propMap, TypeDetails srcDetails)
    {
        var destProp = propMap.DestinationProperty;
        if (srcDetails.ReadableByName.TryGetValue(propMap.SourceMemberName ?? destProp.Name, out var srcProp))
            return (GetOrBuildGetter(srcProp), srcProp.PropertyType);
        if (propMap.SourceMemberName != null) return null;

        var chain = TryGetFlattenedPropertyChain(destProp.Name, destProp.PropertyType, srcDetails);
        if (chain == null || chain.Count < 2) return null;

        var getters = BuildGetters(chain);
        var leafType = chain[chain.Count - 1].PropertyType;
        var valueWithoutParent = leafType.IsValueType ? Activator.CreateInstance(leafType) : null;
        return (src => ReadChain(getters, src) ?? valueWithoutParent, leafType);
    }

    private sealed class MappedValue
    {
        public object? Source;
        public object? Result;
    }

    private static Func<object?, ResolutionContext, object?>? BuildValueMapper(
        Type sourceType, Type destType, CompiledMapStore compiledMaps, TypeConversionRegistry? conversions)
    {
        var mapInto = BuildDirectAction(
            holder => ((MappedValue)holder).Source,
            (holder, result) => ((MappedValue)holder).Result = result,
            sourceType, destType, null, compiledMaps, conversions);
        if (mapInto == null) return null;

        return (value, ctx) =>
        {
            var holder = new MappedValue { Source = value };
            mapInto(holder, holder, ctx);
            return holder.Result;
        };
    }

    private static Action<object, object, ResolutionContext>? BuildConventionAction(
        PropertyInfo destProp,
        TypeDetails srcDetails,
        Dictionary<TypePair, TypeMap> allTypeMaps,
        CompiledMapStore compiledMaps,
        TypeConversionRegistry? conversions)
    {
        conversions = conversions?.ForMember(destProp.Name);
        srcDetails.ReadableByName.TryGetValue(destProp.Name, out var srcProp);

        if (srcProp != null)
        {
            var direct = BuildDirectPropAction(srcProp, destProp, null, compiledMaps, conversions);
            if (direct != null) return direct;
        }
        else
        {
            var flattened = TryBuildFlattenedAction(destProp, srcDetails, compiledMaps, conversions);
            if (flattened != null) return flattened;
        }

        var destPropType = destProp.PropertyType;
        if (conversions is not { InitializeUnmatchedCollections: false }
            && ReflectionHelper.IsCollectionType(destPropType) && FindEmptyCollectionType(destPropType) != null)
        {
            var setter = GetOrBuildSetter(destProp);
            var getter = GetOrBuildGetter(destProp);
            return (src, dest, ctx) =>
            {
                if (getter(dest) == null)
                    setter(dest, CreateEmptyCollection(destPropType));
            };
        }

        return null;
    }

    private static Action<object, object, ResolutionContext>? BuildDirectPropAction(
        PropertyInfo srcProp,
        PropertyInfo destProp,
        PropertyMap? propMap,
        CompiledMapStore compiledMaps,
        TypeConversionRegistry? conversions)
        => BuildDirectAction(
            GetOrBuildGetter(srcProp), GetOrBuildSetter(destProp), srcProp.PropertyType, destProp.PropertyType,
            propMap, compiledMaps, conversions);

    private static Action<object, object, ResolutionContext>? BuildDirectAction(
        Func<object, object?> getter,
        Action<object, object?> setter,
        Type srcType,
        Type destType,
        PropertyMap? propMap,
        CompiledMapStore compiledMaps,
        TypeConversionRegistry? conversions)
    {
        var condition = propMap?.Condition;
        var fullCondition = propMap?.FullCondition;
        var preCondition = propMap?.PreCondition;
        var nullSub = propMap?.NullSubstitute;
        var hasNullSub = propMap?.HasNullSubstitute ?? false;

        bool noGuards = condition == null && fullCondition == null && preCondition == null && !hasNullSub;

        if (ReflectionHelper.IsDictionaryType(srcType) || ReflectionHelper.IsDictionaryType(destType))
        {
            if (!ReflectionHelper.IsDictionaryType(srcType) || !ReflectionHelper.IsDictionaryType(destType))
                return null;
            return BuildDictionaryAction(getter, setter, srcType, destType, noGuards, compiledMaps,
                condition, fullCondition, preCondition, hasNullSub, nullSub, conversions);
        }

        if (ReflectionHelper.IsCollectionType(srcType) && ReflectionHelper.IsCollectionType(destType))
        {
            var srcElemType = ReflectionHelper.GetCollectionElementType(srcType);
            var destElemType = ReflectionHelper.GetCollectionElementType(destType);

            if (srcElemType != null && destElemType != null)
            {
                var capturedMaps = compiledMaps;
                var elemPair = new TypePair(srcElemType, destElemType);
                var capturedDestType = destType;

                if (noGuards)
                {
                    return (src, dest, ctx) =>
                    {
                        var srcVal = getter(src);
                        if (srcVal == null) { setter(dest, CreateNullSourceCollection(capturedDestType, conversions)); return; }
                        setter(dest, MapCollectionInternal(
                            (IEnumerable)srcVal, capturedDestType, srcElemType, destElemType, elemPair, capturedMaps, ctx));
                    };
                }

                return (src, dest, ctx) =>
                {
                    if (preCondition != null && !preCondition(src)) return;
                    if (condition != null && !condition(src)) return;
                    if (fullCondition != null && !fullCondition(src, dest)) return;

                    var srcVal = getter(src);
                    if (srcVal == null)
                    {
                        setter(dest, hasNullSub ? nullSub : CreateNullSourceCollection(capturedDestType, conversions));
                        return;
                    }
                    var mapped = MapCollectionInternal(
                        (IEnumerable)srcVal, capturedDestType, srcElemType, destElemType, elemPair, capturedMaps, ctx);
                    setter(dest, mapped);
                };
            }
        }

        if (destType.IsAssignableFrom(srcType))
        {
            if (!srcType.IsValueType && srcType == destType
                && srcType != typeof(string) && srcType != typeof(object))
            {
                var capturedMaps = compiledMaps;
                var typePair = new TypePair(srcType, destType);

                if (noGuards)
                {
                    return (src, dest, ctx) =>
                    {
                        var srcVal = getter(src);
                        if (srcVal == null) return;

                        if (capturedMaps.TryGetOrCompile(typePair, out var nestedDel))
                        {
                            setter(dest, nestedDel(srcVal, null, ctx));
                            return;
                        }

                        setter(dest, srcVal);
                    };
                }

                return (src, dest, ctx) =>
                {
                    if (preCondition != null && !preCondition(src)) return;
                    if (condition != null && !condition(src)) return;
                    if (fullCondition != null && !fullCondition(src, dest)) return;

                    var srcVal = getter(src);
                    if (srcVal == null) { if (hasNullSub) setter(dest, nullSub); return; }

                    if (capturedMaps.TryGetOrCompile(typePair, out var nestedDel))
                    {
                        setter(dest, nestedDel(srcVal, null, ctx));
                        return;
                    }

                    setter(dest, srcVal);
                };
            }

            if (noGuards)
                return (src, dest, ctx) => setter(dest, getter(src));

            return (src, dest, ctx) =>
            {
                if (preCondition != null && !preCondition(src)) return;
                if (condition != null && !condition(src)) return;
                if (fullCondition != null && !fullCondition(src, dest)) return;

                var val = getter(src);
                if (hasNullSub && val == null) val = nullSub;
                setter(dest, val);
            };
        }

        if (!srcType.IsValueType || ReflectionHelper.IsNullableType(srcType))
        {
            var capturedMaps = compiledMaps;
            var typePair = new TypePair(srcType, destType);

            if (noGuards)
            {
                return (src, dest, ctx) =>
                {
                    var srcVal = getter(src);
                    if (srcVal == null) return;

                    if (capturedMaps.TryGetOrCompile(typePair, out var nestedDel))
                    {
                        setter(dest, nestedDel(srcVal, null, ctx));
                        return;
                    }

                    setter(dest, MapOrConvert(srcVal, destType, ctx));
                };
            }

            return (src, dest, ctx) =>
            {
                if (preCondition != null && !preCondition(src)) return;
                if (condition != null && !condition(src)) return;
                if (fullCondition != null && !fullCondition(src, dest)) return;

                var srcVal = getter(src);
                if (srcVal == null)
                {
                    if (hasNullSub) setter(dest, nullSub);
                    return;
                }

                if (capturedMaps.TryGetOrCompile(typePair, out var nestedDel))
                {
                    setter(dest, nestedDel(srcVal, null, ctx));
                    return;
                }

                setter(dest, MapOrConvert(srcVal, destType, ctx));
            };
        }

        {
            var capturedDestType = destType;

            if (noGuards)
                return (src, dest, ctx) => setter(dest, MapOrConvert(getter(src), capturedDestType, ctx));

            return (src, dest, ctx) =>
            {
                if (preCondition != null && !preCondition(src)) return;
                if (condition != null && !condition(src)) return;
                if (fullCondition != null && !fullCondition(src, dest)) return;

                var srcVal = getter(src);
                if (hasNullSub && srcVal == null) { setter(dest, nullSub); return; }
                setter(dest, MapOrConvert(srcVal, capturedDestType, ctx));
            };
        }
    }

    private static Func<object, object?>[] BuildGetters(List<PropertyInfo> chain)
    {
        var getters = new Func<object, object?>[chain.Count];
        for (int i = 0; i < chain.Count; i++)
            getters[i] = GetOrBuildGetter(chain[i]);
        return getters;
    }

    private static object? ReadChain(Func<object, object?>[] getters, object src)
    {
        object? current = src;
        for (int i = 0; i < getters.Length && current != null; i++)
            current = getters[i](current);
        return current;
    }

    private static Action<object, object, ResolutionContext>? TryBuildFlattenedAction(
        PropertyInfo destProp,
        TypeDetails srcDetails,
        CompiledMapStore compiledMaps,
        TypeConversionRegistry? conversions,
        PropertyMap? propMap = null)
    {
        var chain = TryGetFlattenedPropertyChain(destProp.Name, destProp.PropertyType, srcDetails);
        if (chain == null || chain.Count < 2) return null;

        var getters = BuildGetters(chain);
        var setter = GetOrBuildSetter(destProp);
        var destType = destProp.PropertyType;
        var leafType = chain[chain.Count - 1].PropertyType;
        var capturedMaps = compiledMaps;
        var emptyType = FindEmptyCollectionTypeForNullSource(destType, conversions);
        var defaultValue = destType.IsValueType ? Activator.CreateInstance(destType) : null;

        return (src, dest, ctx) =>
        {
            if (propMap != null && !ConditionsHold(propMap, src, dest)) return;

            var current = ReadChain(getters, src);
            if (current == null)
            {
                setter(dest, propMap is { HasNullSubstitute: true } ? propMap.NullSubstitute
                    : emptyType == null ? defaultValue
                    : CreateEmptyCollection(emptyType));
                return;
            }

            if (destType.IsAssignableFrom(leafType))
            {
                setter(dest, current);
            }
            else if (capturedMaps.TryGetOrCompile(new TypePair(leafType, destType), out var nestedDel))
            {
                setter(dest, nestedDel(current!, null, ctx));
            }
            else
            {
                setter(dest, MapOrConvert(current, destType, ctx));
            }
        };
    }

    private static Expression? TryBuildCtxFreeDictionaryAssign(
        ParameterExpression srcParam,
        ParameterExpression dVar,
        PropertyInfo srcProp,
        PropertyInfo destProp,
        TypeConversionRegistry? globalConverters)
    {
        var srcType = srcProp.PropertyType;
        var destType = destProp.PropertyType;
        var (srcKeyType, srcValType) = ReflectionHelper.GetDictionaryKeyValueTypes(srcType);
        var (destKeyType, destValType) = ReflectionHelper.GetDictionaryKeyValueTypes(destType);

        if (srcKeyType != destKeyType || srcValType != destValType) return null;

        var dictConcreteType = typeof(Dictionary<,>).MakeGenericType(destKeyType, destValType);
        var srcDictIfaceType = typeof(IDictionary<,>).MakeGenericType(srcKeyType, srcValType);
        var copyCtor = dictConcreteType.GetConstructor(new[] { srcDictIfaceType });
        if (copyCtor == null) return null;

        var srcAccess = Expression.Property(srcParam, srcProp);
        var destAccess = Expression.Property(dVar, destProp);

        var srcCast = srcDictIfaceType.IsAssignableFrom(srcType)
            ? (Expression)Expression.Convert(srcAccess, srcDictIfaceType)
            : srcAccess;

        Expression nullSourceExpr = KeepsNullCollection(destType, globalConverters)
            ? Expression.Constant(null, destType)
            : Expression.Convert(Expression.New(dictConcreteType.GetConstructor(Type.EmptyTypes)!), destType);
        return Expression.IfThenElse(
            Expression.ReferenceNotEqual(
                Expression.Convert(srcAccess, typeof(object)),
                Expression.Constant(null, typeof(object))),
            Expression.Assign(destAccess,
                Expression.Convert(Expression.New(copyCtor, srcCast), destType)),
            Expression.Assign(destAccess, nullSourceExpr));
    }

    private static Action<object, object, ResolutionContext>? BuildDictionaryAction(
        Func<object, object?> getter,
        Action<object, object?> setter,
        Type srcType,
        Type destType,
        bool noGuards,
        CompiledMapStore compiledMaps,
        Func<object, bool>? condition,
        Func<object, object, bool>? fullCondition,
        Func<object, bool>? preCondition,
        bool hasNullSub,
        object? nullSub,
        TypeConversionRegistry? conversions)
    {
        var (srcKeyType, srcValType) = ReflectionHelper.GetDictionaryKeyValueTypes(srcType);
        var (destKeyType, destValType) = ReflectionHelper.GetDictionaryKeyValueTypes(destType);

        if (srcKeyType != destKeyType) return null;

        var destDictType = typeof(Dictionary<,>).MakeGenericType(destKeyType, destValType);
        var valPair = new TypePair(srcValType, destValType);
        var capturedMaps = compiledMaps;
        var keepsNull = KeepsNullCollection(destType, conversions);

        if (noGuards)
        {
            return (src, dest, ctx) =>
            {
                var srcVal = getter(src);
                if (srcVal == null) { setter(dest, keepsNull ? null : Activator.CreateInstance(destDictType)!); return; }
                setter(dest, MapDictionaryInternal(srcVal, srcValType, destValType, destDictType, valPair, capturedMaps, ctx));
            };
        }

        return (src, dest, ctx) =>
        {
            if (preCondition != null && !preCondition(src)) return;
            if (condition != null && !condition(src)) return;
            if (fullCondition != null && !fullCondition(src, dest)) return;

            var srcVal = getter(src);
            if (srcVal == null)
            {
                setter(dest, hasNullSub ? nullSub : keepsNull ? null : Activator.CreateInstance(destDictType)!);
                return;
            }
            setter(dest, MapDictionaryInternal(srcVal, srcValType, destValType, destDictType, valPair, capturedMaps, ctx));
        };
    }

    private static object MapDictionaryInternal(
        object srcDict,
        Type srcValType,
        Type destValType,
        Type destDictType,
        TypePair valPair,
        CompiledMapStore compiledMaps,
        ResolutionContext ctx)
    {
        compiledMaps.TryGetOrCompile(valPair, out var valMapper);
        var dest = (IDictionary)Activator.CreateInstance(destDictType)!;
        foreach (DictionaryEntry entry in (IDictionary)srcDict)
        {
            var val = entry.Value;
            object? mappedVal;
            if (valMapper != null && val != null)
                mappedVal = valMapper(val, null, ctx);
            else if (destValType.IsAssignableFrom(srcValType))
                mappedVal = val;
            else
                mappedVal = val != null ? MapOrConvert(val, destValType, ctx) : null;
            dest[entry.Key] = mappedVal;
        }
        return dest;
    }

    private static object? MapCollectionInternal(
        IEnumerable source,
        Type destCollectionType,
        Type srcElemType,
        Type destElemType,
        TypePair elementTypePair,
        CompiledMapStore compiledMaps,
        ResolutionContext ctx)
    {
        compiledMaps.TryGetOrCompile(elementTypePair, out var elemMapper);

        int count = source is ICollection col ? col.Count : -1;

        object? MapElement(object? elem)
        {
            if (elem == null) return null;
            if (elemMapper != null) return elemMapper(elem, null, ctx);
            if (destElemType.IsAssignableFrom(srcElemType)) return elem;
            return MapOrConvert(elem, destElemType, ctx);
        }

        if (destCollectionType.IsArray)
        {
            if (source is IList srcList)
            {
                var arr = Array.CreateInstance(destElemType, srcList.Count);
                for (int i = 0; i < srcList.Count; i++)
                    arr.SetValue(MapElement(srcList[i]), i);
                return arr;
            }

            var items = count >= 0 ? new List<object?>(count) : new List<object?>();
            foreach (var item in source)
                items.Add(MapElement(item));
            var arr2 = Array.CreateInstance(destElemType, items.Count);
            for (int i = 0; i < items.Count; i++)
                arr2.SetValue(items[i], i);
            return arr2;
        }

        var listType = typeof(List<>).MakeGenericType(destElemType);
        if (destCollectionType.IsAssignableFrom(listType))
        {
            var list = count >= 0
                ? (IList)Activator.CreateInstance(listType, count)!
                : (IList)Activator.CreateInstance(listType)!;

            if (source is IList srcList)
            {
                for (int i = 0; i < srcList.Count; i++)
                    list.Add(MapElement(srcList[i]));
                return list;
            }

            foreach (var item in source)
                list.Add(MapElement(item));
            return list;
        }

        if (destCollectionType.IsGenericType)
        {
            var ctor = destCollectionType.GetConstructor(Type.EmptyTypes);
            if (ctor != null)
            {
                var addMethod = destCollectionType.GetMethod("Add");
                if (addMethod != null)
                {
                    var coll = ctor.Invoke(Array.Empty<object>());
                    foreach (var item in source)
                        addMethod.Invoke(coll, new[] { MapElement(item) });
                    return coll;
                }
            }
        }

        {
            var list = count >= 0
                ? (IList)Activator.CreateInstance(listType, count)!
                : (IList)Activator.CreateInstance(listType)!;
            foreach (var item in source)
                list.Add(MapElement(item));

            if (TryCreateSet(destCollectionType, destElemType, list) is { } set) return set;

            var ctor = FindCollectionWrapperCtor(destCollectionType, list.GetType());
            if (ctor != null)
            {
                try { return ctor.Invoke(new[] { (object)list }); }
                catch (TargetInvocationException tie) when (tie.InnerException != null)
                {
                    throw tie.InnerException;
                }
            }

            return list;
        }
    }

    internal static object? TryCreateSet(Type destCollectionType, Type destElemType, IList items)
    {
        var setType = typeof(HashSet<>).MakeGenericType(destElemType);
        return destCollectionType.IsAssignableFrom(setType) ? Activator.CreateInstance(setType, items) : null;
    }

    public static Delegate? TryBuildPatchDelegate(TypeMap typeMap, TypeConversionRegistry? conversions = null)
    {
        if (typeMap.ConvertUsingFunc != null) return null;
        if (typeMap.BaseMapTypePair.HasValue) return null;
        if (ReflectionHelper.IsCollectionType(typeMap.SourceType)) return null;
        if (ReflectionHelper.IsCollectionType(typeMap.DestinationType)) return null;

        var srcType = typeMap.SourceType;
        var destType = typeMap.DestinationType;
        var srcDetails = TypeDetails.Get(srcType);
        var destDetails = TypeDetails.Get(destType);

        var srcParam  = Expression.Parameter(srcType,  "src");
        var destParam = Expression.Parameter(destType, "dest");
        var stmts = new List<Expression>();

        var processedProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var propMap in typeMap.PropertyMaps)
        {
            if (propMap.MapsByConvention) continue;
            processedProps.Add(propMap.DestinationProperty.Name);
            if (propMap.Ignored) continue;

            if (propMap.HasResolver) continue;

            if (propMap.HasUseValue)
            {
                try
                {
                    stmts.Add(Expression.Assign(
                        Expression.Property(destParam, propMap.DestinationProperty),
                        Expression.Convert(Expression.Constant(propMap.UseValue),
                            propMap.DestinationProperty.PropertyType)));
                }
                catch { }
                continue;
            }

            if (propMap.SourceMemberName != null)
            {
                srcDetails.ReadableByName.TryGetValue(propMap.SourceMemberName, out var srcProp);
                if (srcProp == null) continue;
                var expr = TryBuildPatchAssign(srcParam, destParam, srcProp, propMap.DestinationProperty, conversions);
                if (expr != null) stmts.Add(expr);
            }
        }

        foreach (var destProp in destDetails.WritableProperties)
        {
            if (processedProps.Contains(destProp.Name)) continue;
            processedProps.Add(destProp.Name);

            srcDetails.ReadableByName.TryGetValue(destProp.Name, out var srcProp);
            if (srcProp == null) continue;

            var expr = TryBuildPatchAssign(srcParam, destParam, srcProp, destProp, conversions);
            if (expr != null) stmts.Add(expr);
        }

        stmts.Add(destParam);
        var body = stmts.Count == 1
            ? (Expression)destParam
            : Expression.Block(stmts);
        var funcType = typeof(Func<,,>).MakeGenericType(srcType, destType, destType);
        return Expression.Lambda(funcType, body, srcParam, destParam).Compile();
    }

    private static Expression? TryBuildPatchAssign(
        ParameterExpression srcParam, ParameterExpression destParam,
        PropertyInfo srcProp, PropertyInfo destProp,
        TypeConversionRegistry? conversions = null)
    {
        var srcType   = srcProp.PropertyType;
        var destType  = destProp.PropertyType;
        var srcAccess = Expression.Property(srcParam,  srcProp);
        var destAccess = Expression.Property(destParam, destProp);

        var innerAssign = BuildPatchInnerAssign(srcAccess, destAccess, srcType, destType, conversions);
        if (innerAssign == null) return null;

        if (!srcType.IsValueType)
        {
            return Expression.IfThen(
                Expression.ReferenceNotEqual(
                    Expression.Convert(srcAccess, typeof(object)),
                    Expression.Constant(null, typeof(object))),
                innerAssign);
        }

        if (Nullable.GetUnderlyingType(srcType) != null)
        {
            return Expression.IfThen(
                Expression.Property(srcAccess, "HasValue"),
                innerAssign);
        }

        return innerAssign;
    }

    private static Expression? BuildPatchInnerAssign(
        Expression srcAccess, Expression destAccess, Type srcType, Type destType,
        TypeConversionRegistry? conversions = null)
    {
        if (ReflectionHelper.IsCollectionType(srcType) || ReflectionHelper.IsCollectionType(destType))
            return null;

        if (EnumConversion.IsEnumPair(srcType, destType))
        {
            var enumConversion = EnumConversion.TryBuild(srcAccess, destType, conversions);
            return enumConversion == null ? null : Expression.Assign(destAccess, enumConversion);
        }

        var srcUnderlying  = Nullable.GetUnderlyingType(srcType);
        var destUnderlying = Nullable.GetUnderlyingType(destType);

        if (srcType == destType)
            return Expression.Assign(destAccess, srcAccess);

        if (destType.IsAssignableFrom(srcType))
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));

        if (srcUnderlying != null
            && (destType == srcUnderlying || destType.IsAssignableFrom(srcUnderlying)))
            return Expression.Assign(destAccess,
                Expression.Convert(Expression.Property(srcAccess, "Value"), destType));

        if (destUnderlying != null
            && (srcType == destUnderlying || destUnderlying.IsAssignableFrom(srcType)))
            return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType));

        {
            var srcCore  = srcUnderlying  ?? srcType;
            var destCore = destUnderlying ?? destType;
            if (srcCore.IsEnum && destType == typeof(string))
                return BuildEnumToStringAssign(srcAccess, destAccess, srcUnderlying);
            if (srcType == typeof(string) && destCore.IsEnum)
                return BuildStringToEnumAssign(srcAccess, destAccess, destType, destCore);
        }

        if (srcType.IsValueType && destType.IsValueType)
        {
            try { return Expression.Assign(destAccess, Expression.Convert(srcAccess, destType)); }
            catch { return null; }
        }

        return null;
    }

    private static (ConstructorInfo Ctor, ParameterInfo[] Params)? FindBestConstructor(
        TypeDetails destDetails, TypeDetails srcDetails)
    {
        ConstructorInfo? best = null;
        ParameterInfo[]? bestParams = null;
        int bestScore = 0;

        foreach (var ctor in destDetails.Constructors)
        {
            var parameters = ctor.GetParameters();
            if (parameters.Length == 0) continue;
            int score = 0;
            foreach (var p in parameters)
            {
                if (p.Name != null && srcDetails.ReadableByName.ContainsKey(p.Name))
                    score++;
            }
            if (score > bestScore)
            {
                bestScore = score;
                best = ctor;
                bestParams = parameters;
            }
        }

        return best == null ? null : (best, bestParams!);
    }

    private static Expression[] BuildCtorArgExpressions(
        ParameterInfo[] ctorParams, Expression typedSrc, TypeDetails srcDetails,
        TypeConversionRegistry? conversions = null)
    {
        var args = new Expression[ctorParams.Length];
        for (int i = 0; i < ctorParams.Length; i++)
        {
            var p = ctorParams[i];
            if (p.Name != null && srcDetails.ReadableByName.TryGetValue(p.Name, out var srcProp))
            {
                var srcAccess = Expression.Property(typedSrc, srcProp);
                if (srcProp.PropertyType == p.ParameterType)
                    args[i] = srcAccess;
                else if (p.ParameterType.IsAssignableFrom(srcProp.PropertyType))
                    args[i] = Expression.Convert(srcAccess, p.ParameterType);
                else if (EnumConversion.IsEnumPair(srcProp.PropertyType, p.ParameterType))
                    args[i] = EnumConversion.TryBuild(srcAccess, p.ParameterType, conversions)
                        ?? EnumConversion.TryBuild(srcAccess, p.ParameterType, null)!;
                else
                    args[i] = Expression.Default(p.ParameterType);
            }
            else
            {
                args[i] = Expression.Default(p.ParameterType);
            }
        }
        return args;
    }

    private static object? MapResolvedValue(
        object? value, Type targetType, ResolutionContext ctx, TypeConversionRegistry? conversions)
        => value == null && KeepsNullCollection(targetType, conversions)
            ? null
            : MapOrConvert(value, targetType, ctx);

    private static object? MapOrConvert(object? value, Type targetType, ResolutionContext ctx)
    {
        if (value == null)
        {
            if (ReflectionHelper.IsCollectionType(targetType))
                return CreateEmptyCollection(targetType);
            if (ReflectionHelper.IsDictionaryType(targetType) && FindEmptyCollectionType(targetType) != null)
                return CreateEmptyCollection(targetType);
            if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null)
                return Activator.CreateInstance(targetType);
            return null;
        }
        var valueType = value.GetType();
        if (targetType.IsAssignableFrom(valueType)) return value;

        if (ctx.Mapper != null)
        {
            try
            {
                var mapped = ctx.Mapper.Map(value, valueType, targetType);
                if (mapped == null || targetType.IsAssignableFrom(mapped.GetType()))
                    return mapped;
            }
            catch (InvalidOperationException) { }
        }

        return ConvertValue(value, targetType);
    }

    private static object? TryInvokeConversionOperator(object value, Type valueType, Type targetType)
    {
        const System.Reflection.BindingFlags staticPublic =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;

        foreach (var searchType in new[] { valueType, targetType })
        {
            foreach (var opName in new[] { "op_Implicit", "op_Explicit" })
            {
                var methods = searchType.GetMethods(staticPublic);
                for (int i = 0; i < methods.Length; i++)
                {
                    var m = methods[i];
                    if (m.Name != opName) continue;
                    if (!targetType.IsAssignableFrom(m.ReturnType)) continue;

                    var ps = m.GetParameters();
                    if (ps.Length != 1) continue;

                    var paramType = ps[0].ParameterType;
                    if (paramType.IsAssignableFrom(valueType))
                    {
                        try { return m.Invoke(null, new[] { value }); }
                        catch { }
                    }
                }
            }
        }
        return null;
    }

    private static object? ConvertValue(object? value, Type targetType)
    {
        if (value == null) return null;
        var valueType = value.GetType();
        if (targetType.IsAssignableFrom(valueType)) return value;

        var underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (underlying.IsEnum && value is string strVal)
            return string.IsNullOrEmpty(strVal) ? Enum.ToObject(underlying, 0) : Enum.Parse(underlying, strVal, ignoreCase: true);
        if (valueType.IsEnum && (underlying == typeof(string) || targetType == typeof(string)))
            return value.ToString();

        var result = TryInvokeConversionOperator(value, valueType, underlying);
        if (result != null) return result;

        Exception? changeTypeFailure = null;
        try
        {
            return Convert.ChangeType(value, underlying);
        }
        catch (Exception e) { changeTypeFailure = e; }

        var ctor = underlying.GetConstructor(new[] { valueType });
        if (ctor != null)
        {
            try { return ctor.Invoke(new[] { value }); }
            catch { }
        }

        for (var bt = valueType.BaseType; bt != null && bt != typeof(object); bt = bt.BaseType)
        {
            ctor = underlying.GetConstructor(new[] { bt });
            if (ctor != null)
            {
                try { return ctor.Invoke(new[] { value }); }
                catch { }
            }
        }

        foreach (var iface in valueType.GetInterfaces())
        {
            ctor = underlying.GetConstructor(new[] { iface });
            if (ctor != null)
            {
                try { return ctor.Invoke(new[] { value }); }
                catch { }
            }
        }

        if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null)
            throw UnconvertibleValue(value, valueType, targetType, changeTypeFailure);
        return null;
    }

    private const int MaxValueLengthInMessage = 50;

    private static InvalidCastException UnconvertibleValue(object value, Type valueType, Type targetType, Exception? cause)
    {
        var text = value.ToString() ?? "";
        if (text.Length > MaxValueLengthInMessage) text = text.Substring(0, MaxValueLengthInMessage) + "...";
        var source = TypeNameHelper.Readable(valueType);
        var target = TypeNameHelper.Readable(targetType);
        return new InvalidCastException(
            $"Cannot convert {source} value '{text}' to {target}. Map the member with " +
            $".ForMember(d => d.X, o => o.MapFrom(s => ...)) or register cfg.AddTypeConverter<{source}, {target}>(...).",
            cause);
    }
}
