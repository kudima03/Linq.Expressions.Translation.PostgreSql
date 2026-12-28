using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Shapes;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The values of a group as an array, which one aggregate of
// the SELECT computes: an element of it by a position the statement computes, from
// other aggregates of the same rows for example, and its elements grouped again, to
// count how often each occurs.
internal sealed partial class Translator
{
    // The element of a sorted group at a position. The distinct values of a group come
    // by their first occurrences in its order.
    private SqlExpression ElementAt(
        GroupingShape group,
        Shape element,
        MethodCallExpression call
    )
    {
        SqlExpression value = Whole(Selected(element, call));
        IReadOnlyList<Ordering> order = group.Sequence;
        return order.Count == 0 ? throw Unordered(call)
            : group.Distinct
                ? ElementAt(
                    new SqlOccurrences(value, order, group.Filter, false, typeof(Array)),
                    value,
                    call
                )
            : ElementAt(Collected(value, order, group.Filter), value, call);
    }

    private static NotSupportedException Unordered(MethodCallExpression call)
    {
        return new NotSupportedException(
            $"'{call.Method.Name}' of a group or of a frame is translated only once its elements are sorted with OrderBy or Order, or come from an ordered source: they have no order in SQL."
        );
    }

    private static SqlExpression Selected(Shape element, MethodCallExpression call)
    {
        return element is ScalarShape scalar
            ? Argument(scalar.Value)
            : throw new NotSupportedException(
                $"'{call.Method.Name}' of a group is translated for a single value only: select the value before {call.Method.Name}."
            );
    }

    // Arrays aggregate into one array of more dimensions, which has no element at one
    // subscript and is unnested into the elements of them all.
    private static SqlExpression Whole(SqlExpression value)
    {
        return value.Type.IsArray && value.Type != typeof(byte[])
            ? throw new NotSupportedException(
                "The values of a group or of a frame that are arrays are not read by position, grouped or collected: PostgreSQL has no array of arrays."
            )
            : value;
    }

    private static SqlOrderedAggregate Collected(
        SqlExpression value,
        IReadOnlyList<Ordering> order,
        SqlExpression? filter
    )
    {
        return new SqlOrderedAggregate(
            "ARRAY_AGG",
            [value],
            false,
            order,
            filter,
            typeof(Array)
        );
    }

    // ElementAtOrDefault counts from 0 and a subscript from 1; a position before the
    // first element or past the last one is NULL, read as the default. No array has an
    // element at the largest position, whose subscript no integer holds.
    private SqlExpression ElementAt(
        SqlExpression array,
        SqlExpression value,
        MethodCallExpression call
    )
    {
        if (call.Method.Name == nameof(Enumerable.ElementAt))
        {
            throw new NotSupportedException(
                "'ElementAt' of a group or of a frame is not supported: where it has no element there, .NET throws; use ElementAtOrDefault."
            );
        }
        if (call.Arguments[1].Type != typeof(int))
        {
            throw Unsupported.Method(call.Method);
        }
        SqlExpression position = Sql(call.Arguments[1]);
        return Substituted(
            new SqlElement(
                array,
                position is SqlConstant { Value: int constant }
                    ? Integer(Math.Min(constant, int.MaxValue - 1) + 1)
                    : Calculate("+", position, Integer(1)),
                value
            ),
            call.Type
        );
    }

    // The values of a group as rows. An aggregate that reads no column of its rows
    // would be one of the rows of UNNEST, where PostgreSQL allows none.
    private static ElementsShape Elements(
        GroupingShape group,
        Shape element,
        MethodCallExpression call
    )
    {
        SqlExpression value = Whole(Selected(element, call));
        SqlOrderedAggregate array = Collected(value, group.Sequence, group.Filter);
        return group.Distinct || !array.Any(part => part is SqlColumn)
            ? throw new NotSupportedException(
                $"'{call.Method.Name}' of the distinct values of a group, or of a value that reads no column, is not supported."
            )
            : new ElementsShape(
                array,
                alias => new SqlColumn(
                    alias,
                    UnnestSource.Value,
                    value.Type,
                    value.Nullable,
                    value.TimeKind,
                    value.IsFitted
                ),
                group.Sequence.Count > 0
            );
    }

    private static ElementsShape Elements(SqlExpression array)
    {
        Type element = array.Type.GetElementType()!;
        return new ElementsShape(
            array,
            alias => new SqlColumn(
                alias,
                UnnestSource.Value,
                element,
                !element.IsValueType || Nullable.GetUnderlyingType(element) is not null,
                fitted: array.IsFitted
            ),
            true
        );
    }

    private SqlQuery Correlated(ElementsShape elements)
    {
        string alias = NextAlias();
        SelectQuery rows = new(
            new UnnestSource(elements.Array, elements.Ordered, alias),
            new ScalarShape(elements.Element(alias))
        );
        if (elements.Ordered)
        {
            rows.Ties =
            [
                new Ordering(
                    new SqlColumn(alias, ValuesSource.Position, typeof(long), false),
                    false
                ),
            ];
        }
        return elements.Operators.Aggregate<MethodCallExpression, SqlQuery>(
            rows,
            Sequence
        );
    }
}
