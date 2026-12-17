namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal abstract class SqlExpression(Type type)
{
    // The expressions the value is computed from in its SELECT; a subquery is a
    // value of its own.
    public virtual IEnumerable<SqlExpression> Operands => [];

    // An aggregate of the rows of its SELECT, and a function over a window of them.
    public virtual bool IsAggregate => false;

    public virtual bool IsWindow => false;

    // Whether a decimal may have every place a System.Decimal holds: it was fitted
    // to them (SqlFitted), or is read through from a value that was. A sum, a
    // difference or a product of it may have more, and is fitted again.
    public virtual bool IsFitted => false;

    // Whether the value is written as a literal of another type than its own, which
    // PostgreSQL takes from a value beside it (SqlConstant), or is chosen among such
    // values only. Where nothing beside it gives it its type, it is computed in the
    // type of the literal: 100000 * 100000 overflows as an integer.
    public virtual bool IsLoose => false;

    // Whether the value is another one every time it is computed: written twice,
    // it would be two values.
    public virtual bool IsVolatile => false;

    // The offset of a DateTimeOffset that is known: that of the constant it is, or
    // is computed from. An instant of a column has none.
    public virtual TimeSpan? Offset => null;

    // Values a value is chosen among, of which one at least is loose and the others
    // are loose or NULL, which takes the type of the others.
    protected static bool IsLooseAmong(IReadOnlyList<SqlExpression> values)
    {
        return values.Any(value => value.IsLoose)
            && values.All(value => value.IsLoose || value is SqlConstant { Value: null });
    }

    // Whether the value, or anything it is computed from, is of a kind.
    public bool Any(Func<SqlExpression, bool> kind)
    {
        return kind(this) || Operands.Any(operand => operand.Any(kind));
    }

    public Type Type { get; } = type;

    public virtual bool Nullable => false;

    // The kind of the DateTime the value is read as.
    public virtual SqlKind TimeKind => SqlKind.Unspecified;

    // The kind of a DateTime that is one of the operands: theirs when they agree. A
    // NULL is of any kind.
    protected SqlKind KindOf(IEnumerable<SqlExpression> operands)
    {
        List<SqlKind> kinds =
        [
            .. operands
                .Where(operand => operand is not SqlConstant { Value: null })
                .Select(operand => operand.TimeKind)
                .Distinct(),
        ];
        return (System.Nullable.GetUnderlyingType(Type) ?? Type) != typeof(DateTime)
            || kinds.Count == 0
                ? SqlKind.Unspecified
            : kinds.Count == 1 ? kinds[0]
            : SqlKind.Mixed;
    }

    public virtual bool IsCompound(SqlMode mode)
    {
        return false;
    }

    public abstract void Render(SqlWriter writer, SqlMode mode);
}
