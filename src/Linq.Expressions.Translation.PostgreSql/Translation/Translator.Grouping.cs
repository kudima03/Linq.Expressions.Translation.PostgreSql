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
        _keys.UnionWith(query.GroupBy.Where(value => value is not SqlColumn));
        List<Ordering> sequence =
            !query.IsOrdered ? []
            : query.Orderings.Count > 0 ? query.Orderings
            : query.Ties;
        query.Orderings = Grouped(query.Orderings, query.GroupBy);
        query.Ties = Grouped(query.Ties, query.GroupBy);
        query.Shape = new GroupingShape(key, element, null, false, null, sequence);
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
        IReadOnlyList<SqlExpression> keys
    )
    {
        HashSet<string> grouped = [.. keys.Select(SqlWriter.Text)];
        return
        [
            .. order.Select(
                (ordering, index) =>
                    grouped.Contains(SqlWriter.Text(ordering.Key))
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

    private Shape Grouped(GroupingShape group, MethodCallExpression call)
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
                group.Source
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
                group.Source
            ),
            nameof(Enumerable.Distinct) => new GroupingShape(
                group.Key,
                element,
                group.Filter,
                true,
                group.Order,
                group.Source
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
