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

    public bool OnlyAllowsNull =>
        AllowNull && !Ignored && !HasUseValue && !UseDestinationValue && !HasNullSubstitute && SourceMemberName == null
        && CustomResolver == null && ContextResolver == null && ValueResolverFactory == null
        && Condition == null && FullCondition == null && PreCondition == null;
}
