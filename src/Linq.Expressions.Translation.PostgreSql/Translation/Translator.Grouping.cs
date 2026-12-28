using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Shapes;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

internal sealed partial class Translator
{
    private SelectQuery GroupBy(SqlQuery source, MethodCallExpression call)
    {
        SelectQuery query = Open(source, Barrier.Aggregation);
        Shape key = Bind(Lambda(call, 1), query.Shape);
        bool selected =
            call.Arguments.Count > 2 && ParameterCount(call.Arguments[2]) == 1;
        Shape element = selected ? Bind(Lambda(call, 2), query.Shape) : query.Shape;
        query.GroupBy = Partitioned(key);
        GroupedRows rows = Rows(query);
        // A key that reads only a row of a query around this one is the same for all of
        // its rows, and read anywhere in it.
        _keys.UnionWith(
            query.GroupBy.Where(value => value is not SqlColumn && !rows.IsForeign(value))
        );
        List<Ordering> sequence =
            !query.IsOrdered ? []
            : query.Orderings.Count > 0 ? query.Orderings
            : query.Ties;
        query.Orderings = Grouped(query.Orderings, query.GroupBy, rows);
        query.Ties = Grouped(query.Ties, query.GroupBy, rows);
        query.Shape = new GroupingShape(key, element, null, false, null, sequence, rows);
        if (call.Arguments.Count > (selected ? 3 : 2))
        {
            query.Shape = Bind(
                Lambda(call, call.Arguments.Count - 1, 2),
                key,
                query.Shape
            );
        }
        return query;
    }

    private static GroupedRows Rows(SelectQuery query)
    {
        HashSet<string> aliases = [.. query.Aliases];
        return new GroupedRows(
            aliases,
            query
                .Shape.Columns()
                .Select(column => column.Value)
                .Concat(query.GroupBy ?? [])
                .SelectMany(Columns)
                .FirstOrDefault(column => aliases.Contains(column.Alias))
        );
    }

    // A constant key puts every row into one group. A bare literal in GROUP BY is a
    // positional reference or an error, and without a GROUP BY an empty source would
    // still produce a group.
    private static List<SqlExpression> Partitioned(Shape key)
    {
        List<SqlExpression> keys =
        [
            .. key.Columns()
                .Select(column => column.Value)
                .Where(value => value is not SqlConstant),
        ];
        return keys.Count > 0 ? keys : [new SqlCast(Integer(1), "integer", typeof(int))];
    }

    // The groups come in the order of their first elements, as in LINQ to Objects.
    // A key the rows are grouped by orders the groups as it is. The first element of
    // a group has the least value of the first ordering key, or the greatest when it
    // is descending, unless the key may be NULL, which MIN and MAX skip, or is a
    // uuid, which has neither; a boolean has BOOL_AND and BOOL_OR. Any other key is
    // read from the first element in the order of the keys up to it.
    private static List<Ordering> Grouped(
        List<Ordering> order,
        IReadOnlyList<SqlExpression> keys,
        GroupedRows rows
    )
    {
        HashSet<string> grouped = [.. keys.Select(SqlWriter.Text)];
        return
        [
            .. order.Select(
                (ordering, index) =>
                    grouped.Contains(SqlWriter.Text(ordering.Key))
                    || rows.IsForeign(ordering.Key)
                        ? ordering
                        : new Ordering(
                            First(order, index),
                            ordering.Descending,
                            ordering.NullsLast
                        )
            ),
        ];
    }

    private static SqlExpression First(List<Ordering> order, int index)
    {
        Ordering ordering = order[index];
        SqlExpression key = ordering.Key;
        return index == 0 && !key.Nullable && !IsUuid(key.Type)
            ? new SqlAggregate(
                Extreme(
                    ordering.Descending ? nameof(Queryable.Max) : nameof(Queryable.Min),
                    key.Type
                ),
                key,
                false,
                null,
                key.Type
            )
            : new SqlFirst(key, [.. order.Take(index + 1)]);
    }

    private static int ParameterCount(Expression argument)
    {
        Expression lambda = argument
            is UnaryExpression { NodeType: ExpressionType.Quote } quote
            ? quote.Operand
            : argument;
        return ((LambdaExpression)lambda).Parameters.Count;
    }

    // An operator over the elements of a group, whose aggregate is computed for the
    // group: it reads no other, and a column of the group's own rows, also where the
    // value it aggregates is one of a query around it.
    private Shape Grouped(GroupingShape group, MethodCallExpression call)
    {
        Shape result = Operated(group, call);
        List<SqlExpression> aggregates =
        [
            .. result is GroupingShape or ElementsShape
                ? []
                : result.Columns().SelectMany(column => Aggregates(column.Value)),
        ];
        return aggregates.Exists(aggregate =>
                aggregate.Operands.Any(operand => operand.Any(part => part.IsAggregate))
            )
                ? throw new NotSupportedException(
                    $"'{call.Method.Name}' of a group reads an aggregate of the group for each of its elements, which PostgreSQL does not nest in another: compute it in a query of its own."
                )
            : group.Rows is GroupedRows rows && aggregates.Exists(rows.IsForeign)
                ? Operated(Held(group), call)
            : result;
    }

    private static IEnumerable<SqlExpression> Aggregates(SqlExpression value)
    {
        return value.IsAggregate ? [value] : value.Operands.SelectMany(Aggregates);
    }

    private static GroupingShape Held(GroupingShape group)
    {
        return group.Rows?.Every is SqlExpression every
            ? new GroupingShape(
                group.Key,
                group.Element,
                group.Filter is null ? every : Conjoined(group.Filter, every),
                group.Distinct,
                group.Order,
                group.Source,
                group.Rows
            )
            : throw new NotSupportedException(
                "An aggregate of a group that reads only columns of a query around it is not supported where the rows it groups have no column of their own."
            );
    }

    private Shape Operated(GroupingShape group, MethodCallExpression call)
    {
        string name = call.Method.Name;
        bool selected = call.Arguments.Count > 1;
        Shape element =
            group.Element
            ?? throw new NotSupportedException(
                "The elements of a group are not available once the groups have been paged, made distinct or combined; aggregate them before that."
            );
        return name switch
        {
            nameof(Enumerable.Where) => new GroupingShape(
                group.Key,
                Kept(Lambda(call, 1), element),
                Conjoined(Scalar(Bind(Lambda(call, 1), element)), group.Filter),
                group.Distinct,
                group.Order,
                group.Source,
                group.Rows
            ),
            // A projection of the distinct elements is not the distinct projection,
            // which is what the aggregate of a DISTINCT group would compute.
            nameof(Enumerable.Select) when group.Distinct =>
                throw new NotSupportedException(
                    "'Select' after 'Distinct' over group elements is not supported; select the value before Distinct."
                ),
            nameof(Enumerable.Select) => new GroupingShape(
                group.Key,
                Bind(Lambda(call, 1), element),
                group.Filter,
                group.Distinct,
                group.Order,
                group.Source,
                group.Rows
            ),
            nameof(Enumerable.Distinct) => new GroupingShape(
                group.Key,
                element,
                group.Filter,
                true,
                group.Order,
                group.Source,
                group.Rows
            ),
            nameof(Enumerable.Count) or nameof(Enumerable.LongCount) => new ScalarShape(
                Counting(
                    name,
                    group.Distinct ? Scalar(element) : null,
                    selected
                        ? Conjoined(Scalar(Bind(Lambda(call, 1), element)), group.Filter)
                        : group.Filter,
                    every: _exact ? Every(group.Key, element) : null
                )
            ),
            nameof(Enumerable.Any) or nameof(Enumerable.All) => new ScalarShape(
                Quantified(group, element, call)
            ),
            // Distinct entities summed by a selector are not the distinct values of the
            // selector, which is what SUM(DISTINCT ...) adds up.
            nameof(Enumerable.Sum)
            or nameof(Enumerable.Average) when group.Distinct && selected =>
                throw new NotSupportedException(
                    $"'{name}' with a selector over distinct group elements is not supported; select the value before Distinct."
                ),
            nameof(Enumerable.Min) or nameof(Enumerable.Max) when IsCompared(call) =>
                new ScalarShape(Extreme(group, element, call)),
            nameof(Enumerable.Sum)
            or nameof(Enumerable.Average)
            or nameof(Enumerable.Min)
            or nameof(Enumerable.Max) => new ScalarShape(
                Aggregate(
                    name,
                    Scalar(selected ? Bind(Lambda(call, 1), element) : element),
                    call.Type,
                    group.Distinct
                        && name is not (nameof(Enumerable.Min) or nameof(Enumerable.Max)),
                    group.Filter
                )
            ),
            _ => Sequenced(group, element, call),
        };
    }

    private SqlExpression Quantified(
        GroupingShape group,
        Shape element,
        MethodCallExpression call
    )
    {
        bool any = call.Method.Name == nameof(Enumerable.Any);
        SqlExpression aggregate = new SqlAggregate(
            any ? "BOOL_OR" : "BOOL_AND",
            call.Arguments.Count > 1 ? Scalar(Bind(Lambda(call, 1), element)) : True,
            false,
            group.Filter,
            typeof(bool)
        );
        return group.Filter is null
            ? aggregate
            : new SqlFunction(
                "COALESCE",
                [aggregate, new SqlConstant(!any, typeof(bool))],
                typeof(bool)
            );
    }
}
