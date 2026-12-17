using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Shapes;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

internal sealed partial class Translator
{
    private static readonly SqlConstant True = new(true, typeof(bool));

    private SelectQuery Join(SqlQuery source, MethodCallExpression call)
    {
        SelectQuery outer = Opened(source);
        SelectQuery inner = Joinable(Joined(call), false);
        SqlExpression condition = Matching(
            Bind(Lambda(call, 2), outer.Shape),
            Bind(Lambda(call, 3), inner.Shape)
        );
        outer.Joins.Add(new SqlJoin("INNER JOIN", inner.From!, condition));
        Follow(outer, inner);
        Absorb(outer, inner);
        outer.Shape = Bind(Lambda(call, 4, 2), outer.Shape, inner.Shape);
        return outer;
    }

    private SelectQuery GroupJoin(SqlQuery source, MethodCallExpression call)
    {
        SelectQuery outer = Opened(source);
        GroupJoinShape group = new(
            JoinedSource(call),
            Lambda(call, 3),
            Bind(Lambda(call, 2), outer.Shape)
        );
        outer.Shape = Bind(Lambda(call, 4, 2), outer.Shape, group);
        return outer;
    }

    private SelectQuery SelectMany(SqlQuery source, MethodCallExpression call)
    {
        LambdaExpression collection = Lambda(call, 1);
        if (
            call.Arguments[0] is ConstantExpression
            && source.Shape is RowShape
            && IsInMemory(collection.Body)
        )
        {
            return Unrolled((SelectQuery)source, call, collection);
        }
        SelectQuery outer = Opened(Sourced(source));
        Binding binding = new(outer.Shape, collection);
        Expression body = collection.Body;
        MethodCallExpression? padding = body as MethodCallExpression;
        if (padding is not { Method.Name: nameof(Queryable.DefaultIfEmpty) })
        {
            padding = null;
        }
        Expression items = padding?.Arguments[0] ?? body;
        Shape inner = Scoped(
            collection,
            [binding],
            () =>
                items.Type.IsAssignableTo(typeof(IQueryable)) || IsInMemory(items)
                    ? Flattened(outer, items, binding, padding)
                    : Flattened(outer, Shape(items), padding, call)
        );
        outer.Shape =
            call.Arguments.Count > 2
                ? Bind(Lambda(call, 2, 2), outer.Shape, inner)
                : inner;
        return outer;
    }

    // The one row of the root that yields the rows of an in-memory sequence yields
    // those rows: they are the source. A result selector that reads the row makes it
    // a VALUES row, which the rows are joined to.
    private SelectQuery Unrolled(
        SelectQuery source,
        MethodCallExpression call,
        LambdaExpression collection
    )
    {
        SelectQuery inner = (SelectQuery)Query(collection.Body);
        if (call.Arguments.Count == 2)
        {
            return inner;
        }
        Shape shape = Bind(Lambda(call, 2, 2), source.Shape, inner.Shape);
        SelectQuery query = source.From is null ? inner : source;
        if (query == source)
        {
            source.Joins.Add(new SqlJoin("CROSS JOIN", inner.From!, null));
        }
        query.Shape = shape;
        return query;
    }

    // The matches of a GroupJoin are filtered in the join condition: filtered after the
    // join, an outer row whose matches all fail the filter would be dropped.
    private Shape Flattened(
        SelectQuery outer,
        Shape items,
        MethodCallExpression? padding,
        MethodCallExpression call
    )
    {
        if (items is not GroupJoinShape group || group.Operators.Any(IsNotFilter))
        {
            throw Unsupported.Method(call.Method);
        }
        bool left = padding is not null;
        SelectQuery inner = Joinable(Query(group.Inner), left);
        SqlExpression condition = Conjoined(
            Matching(group.OuterKey, Bind(group.InnerKey, inner.Shape)),
            inner.Where
        );
        foreach (MethodCallExpression filter in group.Operators)
        {
            condition = And(condition, Scalar(Bind(Lambda(filter, 1), inner.Shape)));
        }
        return Attached(
            outer,
            left ? "LEFT JOIN" : "INNER JOIN",
            inner,
            condition,
            padding
        );
    }

    private static bool IsNotFilter(MethodCallExpression call)
    {
        return call.Method.Name != nameof(Enumerable.Where);
    }

    private Shape Flattened(
        SelectQuery outer,
        Expression items,
        Binding collection,
        MethodCallExpression? padding
    )
    {
        bool left = padding is not null;
        int uses = collection.Uses;
        SqlQuery query = Sourced(Query(items));
        bool correlated = collection.Uses > uses;
        bool simple = IsJoinable(query, left);
        SelectQuery inner = simple ? (SelectQuery)query : Wrap(query, false);
        if (simple && !correlated && !left)
        {
            Absorb(outer, inner);
            return Attached(outer, "CROSS JOIN", inner, null, padding);
        }
        string join =
            left ? "LEFT JOIN"
            : simple ? "INNER JOIN"
            : "CROSS JOIN";
        // A table is joined on the condition that reads the outer row; a derived
        // table or a recursion reads it inside, which only LATERAL lets it do.
        return Attached(
            outer,
            correlated && inner.From is DerivedSource or RecursiveSource
                ? join + " LATERAL"
                : join,
            inner,
            join == "CROSS JOIN" ? null : inner.Where ?? True,
            padding
        );
    }

    private Shape Attached(
        SelectQuery outer,
        string kind,
        SelectQuery inner,
        SqlExpression? condition,
        MethodCallExpression? padding
    )
    {
        outer.Joins.Add(new SqlJoin(kind, inner.From!, condition));
        Follow(outer, inner);
        return padding is null ? inner.Shape : Absent(inner.Shape, padding);
    }

    private SqlQuery Correlated(GroupJoinShape group)
    {
        SelectQuery inner = Simple(Sourced(Query(group.Inner)), true);
        inner.Where = Conjoined(
            Matching(Bind(group.InnerKey, inner.Shape), group.OuterKey),
            inner.Where
        );
        return group.Operators.Aggregate<MethodCallExpression, SqlQuery>(inner, Sequence);
    }

    // The rows of a join come in the order of the outer rows and, for each of them,
    // of the inner ones: the positions of a joined in-memory sequence follow the
    // order of the outer rows, or break the ties of a later one.
    private static void Follow(SelectQuery outer, SelectQuery inner)
    {
        if (outer.Orderings.Count > 0 && outer.IsOrdered)
        {
            outer.Orderings.AddRange(inner.Ties);
        }
        else
        {
            outer.Ties.AddRange(inner.Ties);
        }
    }

    private static void Absorb(SelectQuery outer, SelectQuery inner)
    {
        if (inner.Where is not null)
        {
            outer.Where = And(outer.Where, inner.Where);
        }
    }

    // A join extends a source that reads a table, or a derived table of its rows.
    private SelectQuery Opened(SqlQuery source)
    {
        return Open(source, Barrier.Aggregation | Barrier.OneRow);
    }

    private SqlQuery Joined(MethodCallExpression call)
    {
        return Sourced(Query(JoinedSource(call)));
    }

    private static Expression JoinedSource(MethodCallExpression call)
    {
        return
            call.Arguments[1] is ConstantExpression { Value: not IQueryable }
            && !IsInMemory(call.Arguments[1])
            ? throw Unsupported.Method(call.Method)
            : call.Arguments[1];
    }

    private SelectQuery Simple(SqlQuery query, bool ordered)
    {
        return IsSimple(query) ? (SelectQuery)query : Wrap(query, ordered);
    }

    private static bool IsSimple(SqlQuery query)
    {
        return query is SelectQuery select
            && select.Joins.Count == 0
            && !select.KeepsOrder
            && !select.Distinct
            && !select.Windowed
            && select.GroupBy is null;
    }

    // The one row of aggregates without FROM has no table to join: it is joined as a
    // derived table. LEFT JOIN fills an unmatched row with NULLs only for the columns
    // of the joined source: a computed value, a constant or an outer column projected
    // by the source would be evaluated on them instead of being NULL, as the default
    // element is in LINQ to Objects, so such a source is joined as a derived table too.
    private SelectQuery Joinable(SqlQuery query, bool left)
    {
        return IsJoinable(Sourced(query), left) ? (SelectQuery)query : Wrap(query, false);
    }

    private static bool IsJoinable(SqlQuery query, bool left)
    {
        return IsSimple(query)
            && ((SelectQuery)query).From is not null
            && (!left || ProjectsOwnColumns((SelectQuery)query));
    }

    // A value a left join may leave NULL is nullable again, required or not.
    private static SqlExpression Own(SqlExpression value)
    {
        return value is SqlRequired required ? required.Operand : value;
    }

    private static bool ProjectsOwnColumns(SelectQuery query)
    {
        return query
            .Shape.Columns()
            .All(column =>
                Own(column.Value) is SqlColumn own && own.Alias == query.From!.Alias
            );
    }

    // An outer row without a match reads the element DefaultIfEmpty yields there: the
    // explicit default, else the default of a value type, or null for a reference, which
    // its columns of presence tell from a match. Every value of a left-joined shape is a
    // column, of the joined table or of the derived table that a projection of anything
    // else is wrapped into.
    private Shape Absent(Shape shape, MethodCallExpression padding)
    {
        return Absent(
            shape,
            padding.Arguments.Count > 1 ? Sql(padding.Arguments[1]) : null,
            padding.Method.GetGenericArguments()[0],
            null
        );
    }

    // The same with the default and the type of the element at hand, and a column
    // that is TRUE in every row the source yields, when it exposes one.
    private static Shape Absent(
        Shape shape,
        SqlExpression? fallback,
        Type type,
        SqlExpression? present
    )
    {
        Shape nullified = shape.Map(
            (value, name) => ((SqlColumn)Own(value)).AsNullable(),
            null
        );
        if (fallback is not null and not SqlConstant { Value: null })
        {
            return Padded(shape, nullified, fallback, present);
        }
        Shape defaulted = Defaulted(nullified, type);
        return defaulted is ObjectShape composite
            ? composite.Present(Presence(shape))
            : defaulted;
    }

    // An explicit default replaces a value that is NULL only without a match; a value
    // that may be NULL in a match cannot tell the two apart, unless a column of the
    // source that is TRUE in every row does.
    private static Shape Padded(
        Shape shape,
        Shape nullified,
        SqlExpression fallback,
        SqlExpression? present
    )
    {
        return shape is ScalarShape { Value.Nullable: false }
                ? new ScalarShape(
                    new SqlFunction(
                        "COALESCE",
                        [((ScalarShape)nullified).Value, fallback],
                        fallback.Type,
                        fallback.Nullable
                    )
                )
            : shape is ScalarShape && present is not null
                ? new ScalarShape(
                    new SqlCase(
                        [new SqlWhen(present, ((ScalarShape)nullified).Value)],
                        fallback,
                        fallback.Type
                    )
                )
            : throw new NotSupportedException(
                "A default of DefaultIfEmpty is only translated for a single value that is never NULL in a matching row, as NULL cannot be told from the absence of a row."
            );
    }

    // The rows of a sequence that yields at least one of them stand in a column that
    // is TRUE in every one; a member never starts with $.
    private const string Present = "$present";

    // DefaultIfEmpty as a sequence operator: the rows of the source, or one row of
    // the default element where it has none, which is one row left joined to them.
    private SelectQuery Defaulted(
        SqlQuery source,
        SqlExpression? fallback,
        Type type,
        bool ordered = true
    )
    {
        SelectQuery rows = Sourced(source) as SelectQuery ?? Wrap(source);
        bool marked =
            fallback is not null and not SqlConstant { Value: null }
            && rows.Shape is ScalarShape { Value.Nullable: true };
        if (marked)
        {
            rows.Hidden.Add(new ProjectionColumn(Present, True));
        }
        SelectQuery read = Wrap(rows, ordered);
        SqlSource joined = read.From!;
        SelectQuery padded = new(
            new DerivedSource(
                new SelectQuery(null, new ScalarShape(Integer(1))),
                NextAlias()
            ),
            Absent(
                read.Shape,
                fallback,
                type,
                marked ? new SqlColumn(joined.Alias, Present, typeof(bool), true) : null
            )
        )
        {
            Orderings = read.Orderings,
        };
        padded.Joins.Add(new SqlJoin("LEFT JOIN", joined, True));
        return padded;
    }

    // A value type is its default member by member, down to a member of a reference or
    // nullable type, which is null.
    private static Shape Defaulted(Shape shape, Type type)
    {
        return shape switch
        {
            ScalarShape scalar => new ScalarShape(
                Substituted(scalar.Value, type),
                (scalar.Value as SqlColumn)?.Name
            ),
            ObjectShape composite
                when type.IsValueType && Nullable.GetUnderlyingType(type) is null =>
                new ObjectShape([
                    .. composite.Members.Select(member => new ObjectMember(
                        member.Name,
                        Defaulted(member.Shape, member.Type),
                        member.Type
                    )),
                ]),
            _ => shape,
        };
    }

    // A column that is never NULL in a match tells a match from an outer row without
    // one; without such a column, every column has to be NULL.
    private static IReadOnlyList<string> Presence(Shape shape)
    {
        List<ProjectionColumn> columns = shape.Columns();
        ProjectionColumn? required = columns.FirstOrDefault(column =>
            !column.Value.Nullable
        );
        return required is null
            ? [.. columns.Select(column => column.Name!)]
            : [required.Name!];
    }

    // Join never matches a null key, as = does not; a composite key is an object that
    // is never null itself and compares its members with the default comparer, where
    // null equals null.
    private static SqlExpression Matching(Shape left, Shape right)
    {
        return left is ObjectShape composite
            ? Members(composite, (ObjectShape)right)
            : Compare("=", Scalar(left), Scalar(right));
    }

    private static SqlExpression Members(ObjectShape left, ObjectShape right)
    {
        return left
            .Members.Zip(
                right.Members,
                (first, second) => Keyed(first.Shape, second.Shape)
            )
            .Aggregate((first, second) => Logical("AND", first, second));
    }

    private static SqlExpression Keyed(Shape left, Shape right)
    {
        if (left is ObjectShape composite)
        {
            return Members(composite, (ObjectShape)right);
        }
        SqlExpression first = Scalar(left);
        SqlExpression second = Scalar(right);
        return first.Nullable && second.Nullable
            ? Distinct(first, second, false)
            : Compare("=", first, second);
    }

    // A condition and the filter that comes before it in LINQ, which is tested first
    // where the condition holds an operation left to the database to fail.
    private static SqlExpression Conjoined(SqlExpression first, SqlExpression? second)
    {
        return second is null ? first
            : IsDeferred(first) ? And(second, first)
            : Logical("AND", first, second);
    }
}
