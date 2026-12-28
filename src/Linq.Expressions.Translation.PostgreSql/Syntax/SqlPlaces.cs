namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// The decimal places a decimal may have in the statement, where a System.Decimal
// holds 28 of them. A value of a column is taken for one of up to 19: it can then be
// multiplied by a constant of nine, as many as a price or a rate is written with, and
// still be read, while a product of two such values, which has the places of both,
// cannot.
// Fitted: whether it may have every place a System.Decimal holds, as it was fitted to
// them (SqlFitted), or is read through from a value that was. A sum, a difference or a
// product of it may have more, and is fitted again.
// Padded: whether it was rounded to a number of digits, which PostgreSQL pads it with
// zeros to.
internal readonly record struct SqlPlaces(
    int Count,
    bool Fitted = false,
    bool Padded = false
)
{
    // The places of a System.Decimal.
    public const int Most = 28;

    public static readonly SqlPlaces Column = new(19);

    public static readonly SqlPlaces Whole = new(0);

    public static readonly SqlPlaces Full = new(Most, true);

    // More places than any value of a column has.
    public static readonly SqlPlaces Unbounded = new(1000);

    // Those of a value that is one of the values, or is computed at their places.
    public static SqlPlaces Of(IEnumerable<SqlExpression> values)
    {
        return values
            .Select(value => value.Places)
            .Aggregate(Whole, (first, second) => first.Or(second));
    }

    public SqlPlaces Or(SqlPlaces other)
    {
        return new SqlPlaces(
            Math.Max(Count, other.Count),
            Fitted || other.Fitted,
            Padded || other.Padded
        );
    }

    // Those of a product.
    public SqlPlaces Times(SqlPlaces other)
    {
        return Or(other) with { Count = Math.Min(Count + other.Count, Unbounded.Count) };
    }
}
