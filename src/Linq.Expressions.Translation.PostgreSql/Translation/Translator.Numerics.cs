using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Shapes;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The functions of PostgreSqlNumeric (SqlNumeric), which name their operands in a
// subquery.
internal sealed partial class Translator
{
    // Whether an operand of a function of PostgreSqlNumeric is translated: what is
    // computed in it is read exactly, and only the function rounds it.
    private bool _exact;

    // The keys of the groups whose elements what is translated is computed for: a key
    // is computed there for each of them.
    private HashSet<SqlExpression> _elements = [];

    // An aggregate of the rows of the SELECT is one of its own where a subquery reads a
    // column of them in it, so a count of the rows is given one; one of all the rows is
    // a scalar subquery and not a window function, which the subquery would compute
    // over its own row.
    private SqlNumeric Correct(MethodCallExpression call)
    {
        bool exact = _exact;
        _exact = true;
        SqlExpression[] operands =
        [
            .. call.Arguments.Select(argument => Declared(Plain(() => Sql(argument)))),
        ];
        _exact = exact;
        string name = call.Method.Name;
        return Array.TrueForAll(operands, IsReadable)
            ? new SqlNumeric(
                name,
                operands,
                Failure(
                    $"{name}: the value has more than 28 digits before its point.",
                    "numeric",
                    call.Type
                ),
                Failure(
                    $"{name}: 200 decimal places do not decide how the value is rounded.",
                    "numeric",
                    call.Type
                ),
                call.Type
            )
            : throw new NotSupportedException(
                $"'{nameof(PostgreSqlNumeric)}.{name}' of a window function or of an aggregate that reads no column is not supported: project it with a Select first."
            );
    }

    // A value of every row that is never NULL and reads a column, if a row has one.
    private static SqlIsNull? Every(params Shape[] shapes)
    {
        SqlColumn? column = shapes
            .SelectMany(shape => shape.Columns())
            .SelectMany(column => Columns(column.Value))
            .FirstOrDefault();
        return column is null ? null : new SqlIsNull(column, false);
    }

    private static IEnumerable<SqlColumn> Columns(SqlExpression value)
    {
        return value is SqlColumn column ? [column] : value.Operands.SelectMany(Columns);
    }

    // The key of a group, as a subquery reads it: PostgreSQL finds no computed key of
    // GROUP BY there, so it is the least value of the key in the group, where every row
    // has the same. An aggregate reads the key of a row, which is computed.
    private Shape Read(Shape key)
    {
        return _exact
            ? key.Map(
                (value, _) =>
                    !IsKey(value) ? value
                    : IsUuid(value.Type) || value.Type == typeof(byte[])
                        ? new SqlFirst(value, [])
                    : new SqlAggregate(
                        Extreme(nameof(Queryable.Min), value.Type),
                        value,
                        false,
                        null,
                        value.Type
                    ),
                null
            )
            : key;
    }

    private T Elementwise<T>(GroupingShape group, Func<T> grouped)
    {
        return Computed(
            grouped,
            [.. _elements, .. group.Key.Columns().Select(column => column.Value)]
        );
    }

    // A computed key of GROUP BY, read for a group and not for each of its elements.
    private bool IsKey(SqlExpression value)
    {
        return _keys.Contains(value) && !_elements.Contains(value);
    }

    // The position of an element is computed once for the group, not for its elements.
    private T Groupwise<T>(GroupingShape group, Func<T> position)
    {
        return Computed(
            position,
            [.. _elements.Except(group.Key.Columns().Select(column => column.Value))]
        );
    }

    private T Computed<T>(Func<T> computed, HashSet<SqlExpression> keys)
    {
        HashSet<SqlExpression> elements = _elements;
        _elements = keys;
        T result = computed();
        _elements = elements;
        return result;
    }

    // Whether a subquery computes the value as its SELECT does.
    private bool IsReadable(SqlExpression value)
    {
        return !value.IsWindow
            && (
                value.IsAggregate
                    ? value.Any(part => part is SqlColumn)
                    : !IsKey(value) && value.Operands.All(IsReadable)
            );
    }

    // The source of a lambda that calls a function of PostgreSqlNumeric: what the
    // projection of its SELECT computes, a window function or an aggregate, is a column
    // of a derived table there.
    private SelectQuery Readable(SelectQuery query, LambdaExpression lambda)
    {
        if (query.Shape is GroupingShape or RowShape || !Calls.Numeric(lambda))
        {
            return query;
        }
        int inherited = query.Inherited;
        SelectQuery readable = Open(
            query,
            query.Windowed ? Barrier.Window : Barrier.Projection
        );
        readable.Inherited = inherited;
        return readable;
    }

    private sealed class Calls : ExpressionVisitor
    {
        private bool _found;

        public static bool Numeric(LambdaExpression lambda)
        {
            Calls calls = new();
            _ = calls.Visit(lambda.Body);
            return calls._found;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            _found |= node.Method.DeclaringType == typeof(PostgreSqlNumeric);
            return _found ? node : base.VisitMethodCall(node);
        }
    }
}
