using System.Linq.Expressions;
using System.Reflection;

namespace EggMapper;

internal sealed class PropertyMap
{
    public PropertyInfo DestinationProperty { get; set; } = null!;
    public bool Ignored { get; set; }
    public Func<object, object?, object?>? CustomResolver { get; set; }
    // Context-aware resolver: (src, dest, destMember, ctx) => value
    public Func<object, object?, object?, ResolutionContext, object?>? ContextResolver { get; set; }
    public Func<object, bool>? Condition { get; set; }
    public Func<object, object?, bool>? FullCondition { get; set; }
    public Func<object, bool>? PreCondition { get; set; }
    public Func<object, object?, object?, bool>? MemberCondition { get; set; }
    public bool MemberConditionSeesMappedValue { get; set; }
    public object? NullSubstitute { get; set; }
    public bool HasNullSubstitute { get; set; }
    public object? UseValue { get; set; }
    public bool HasUseValue { get; set; }
    public bool UseDestinationValue { get; set; }
    public bool AllowNull { get; set; }
    public string? SourceMemberName { get; set; }
    // DI-based value resolver factory: (IServiceProvider) => resolver func
    public Func<IServiceProvider, Func<object, object?, object?, ResolutionContext, object?>>? ValueResolverFactory { get; set; }
    /// <summary>Original uncompiled lambda — used by ProjectionBuilder to build LINQ-translatable expressions.</summary>
    public LambdaExpression? MapFromExpression { get; set; }

    public bool HasConditions =>
        Condition != null || FullCondition != null || PreCondition != null || MemberCondition != null;

    public bool HasResolver => CustomResolver != null || ContextResolver != null || ValueResolverFactory != null;

    public bool MapsByConvention =>
        !Ignored && !ChoosesValue && !HasNullSubstitute && !HasConditions;

    private bool ChoosesValue => HasResolver || SourceMemberName != null || HasUseValue || UseDestinationValue;

    public void ClearResolver()
    {
        CustomResolver = null;
        ContextResolver = null;
        ValueResolverFactory = null;
        SourceMemberName = null;
        MapFromExpression = null;
    }

    public PropertyMap WithDestination(PropertyInfo destinationProperty)
    {
        var copy = (PropertyMap)MemberwiseClone();
        copy.DestinationProperty = destinationProperty;
        return copy;
    }

    public PropertyMap WithInherited(PropertyMap inherited)
    {
        if (Ignored) return this;

        var merged = WithDestination(DestinationProperty);
        merged.AllowNull |= inherited.AllowNull;
        merged.PreCondition ??= inherited.PreCondition;

        if (!ChoosesValue)
        {
            merged.Ignored = inherited.Ignored;
            merged.CustomResolver = inherited.CustomResolver;
            merged.ContextResolver = inherited.ContextResolver;
            merged.ValueResolverFactory = inherited.ValueResolverFactory;
            merged.SourceMemberName = inherited.SourceMemberName;
            merged.MapFromExpression = inherited.MapFromExpression;
            merged.UseValue = inherited.UseValue;
            merged.HasUseValue = inherited.HasUseValue;
            merged.UseDestinationValue = inherited.UseDestinationValue;
        }

        if (Condition == null && FullCondition == null && MemberCondition == null)
        {
            merged.Condition = inherited.Condition;
            merged.FullCondition = inherited.FullCondition;
            merged.MemberCondition = inherited.MemberCondition;
            merged.MemberConditionSeesMappedValue = inherited.MemberConditionSeesMappedValue;
        }

        if (!HasNullSubstitute)
        {
            merged.NullSubstitute = inherited.NullSubstitute;
            merged.HasNullSubstitute = inherited.HasNullSubstitute;
        }

        return merged;
    }
}
