using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Shapes;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The values of a group or of a window's frame as an array, which one aggregate of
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
                    call,
                    group
                )
            : ElementAt(Collected(value, order, group.Filter), value, call, group);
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
        MethodCallExpression call,
        GroupingShape? group = null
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
        SqlExpression position = group is null
            ? Sql(call.Arguments[1])
            : Groupwise(group, () => Sql(call.Arguments[1]));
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

    // The rows of a frame sorted by the value read of them. PostgreSQL has no ORDER BY
    // in a window aggregate, and ARRAY_SORT sorts an array by its elements.
    private FrameShape Sorted(FrameShape frame, MethodCallExpression call)
    {
        string name = call.Method.Name;
        bool itself =
            name is nameof(Enumerable.Order) or nameof(Enumerable.OrderDescending);
        TextOrder text = Sorted(call);
        if (call.Arguments.Count > (itself ? 1 : 2) && text == TextOrder.Collated)
        {
            throw Unsupported.Method(call.Method);
        }
        SqlExpression value = Scalar(frame.Element);
        bool sorted =
            itself
            || SqlWriter.Text(Scalar(Bind(Lambda(call, 1), frame.Element)))
                == SqlWriter.Text(value);
        return !sorted
                ? throw new NotSupportedException(
                    $"'{name}' of the rows of a window sorts them by the value read of them only: select the value before {name}."
                )
            : MayBeNaN(value)
                ? throw new NotSupportedException(
                    $"'{name}' of the rows of a window is not supported for floating-point numbers: ARRAY_SORT puts NaN last, where .NET puts it first."
                )
            : new FrameShape(
                frame.Window,
                frame.Element,
                frame.Filter,
                (name.EndsWith("Descending", StringComparison.Ordinal), text)
            );
    }

    // ARRAY_SORT(array[, descending[, nulls first]]) puts nulls first when it is
    // descending, where .NET puts them last.
    private SqlExpression ElementAt(FrameShape frame, MethodCallExpression call)
    {
        if (frame.Order is not (bool descending, TextOrder text))
        {
            throw Unordered(call);
        }
        SqlExpression value = Whole(Argument(Scalar(frame.Element)));
        List<SqlExpression> arguments =
        [
            new SqlAggregate(
                "ARRAY_AGG",
                Keyed(value, text),
                false,
                frame.Filter,
                typeof(Array),
                false,
                frame.Window.Window
            ),
        ];
        if (descending || value.Nullable)
        {
            arguments.Add(new SqlConstant(descending, typeof(bool)));
        }
        if (value.Nullable)
        {
            arguments.Add(new SqlConstant(!descending, typeof(bool)));
        }
        return Restored(
            ElementAt(
                new SqlFunction("ARRAY_SORT", arguments, typeof(Array)),
                value,
                call
            ),
            true,
            text
        );
    }

    // The rows of a frame as an array, empty over no row, where ARRAY_AGG is NULL. An
    // array has no kind of its own for the DateTime values in it.
    private SqlExpression Listed(FrameShape frame, Type type)
    {
        SqlExpression value = Legible(Whole(Argument(Scalar(frame.Element))));
        if (frame.Order is not null || value.TimeKind != SqlKind.Unspecified)
        {
            throw new NotSupportedException(
                "'ToArray' of the rows of a window is translated in the order of the window only, and for DateTime values of the kind Unspecified (DateTime.SpecifyKind)."
            );
        }
        SqlAggregate array = new(
            "ARRAY_AGG",
            value,
            false,
            frame.Filter,
            type,
            false,
            frame.Window.Window
        );
        return array.Nullable
            ? new SqlFunction(
                "COALESCE",
                [array, new SqlFragment("'{}'", type)],
                type,
                false
            )
            : array;
    }

    // The values of a group as rows. An aggregate that reads no column of the group
    // would be one of the rows of UNNEST, where PostgreSQL allows none, or of a query
    // around that of the group.
    private static ElementsShape Elements(
        GroupingShape group,
        Shape element,
        MethodCallExpression call
    )
    {
        SqlExpression value = Whole(Selected(element, call));
        SqlOrderedAggregate array = Collected(value, group.Sequence, group.Filter);
        if (group.Rows?.Own(array) == false)
        {
            array = Collected(value, group.Sequence, Held(group).Filter);
        }
        return group.Distinct
            ? throw new NotSupportedException(
                $"'{call.Method.Name}' of the distinct values of a group is not supported."
            )
            : new ElementsShape(
                array,
                alias => new SqlColumn(
                    alias,
                    UnnestSource.Value,
                    value.Type,
                    value.Nullable,
                    value.TimeKind,
                    value.Places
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
                places: array.Places
            ),
            true
        );
    }

    // UNNEST stands in FROM, where PostgreSQL allows an aggregate of the query around
    // it but no window function: an array of a frame is read from a derived table.
    private SqlQuery Correlated(ElementsShape elements)
    {
        if (elements.Array.Any(part => part.IsWindow))
        {
            throw new NotSupportedException(
                "The rows of a window read as an array are grouped outside the selector of its Over: select the array there, and group it in a Select after it."
            );
        }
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

    // A projection that holds the rows of a frame as an array is a derived table for
    // the projection that reads it.
    private static bool IsListed(SqlQuery source)
    {
        return source is SelectQuery { Windowed: true }
            && source
                .Shape.Columns()
                .Any(column =>
                    column.Value.Type.IsArray && column.Value.Any(part => part.IsWindow)
                );
    }
}
