using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Shapes;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

[RequiresUnreferencedCode(TableMapping.Trimming)]
internal sealed partial class Translator
{
    private readonly Dictionary<ParameterExpression, Binding> _bindings = [];
    private int _aliases;

    public string Translate(Expression expression)
    {
        SqlQuery query = Query(Evaluator.Evaluate(expression));
        _ = Ungrouped(query.Shape);
        Read(query, query.Kinds());
        SqlWriter writer = new(true);
        query.Render(writer);
        return writer.ToString();
    }

    private static LambdaExpression Lambda(
        MethodCallExpression call,
        int index,
        int parameters = 1
    )
    {
        Expression argument = call.Arguments[index];
        Expression operand = argument
            is UnaryExpression { NodeType: ExpressionType.Quote } quote
            ? quote.Operand
            : argument;
        return operand is LambdaExpression lambda && lambda.Parameters.Count == parameters
            ? lambda
            : throw Unsupported.Method(call.Method);
    }

    private static int Count(Expression expression)
    {
        return expression is ConstantExpression { Value: int count }
            ? count
            : throw Unsupported.Node(expression);
    }

    // A source is a queryable root or a Queryable operator returning IQueryable<T>.
    private static Type ElementType(Expression source)
    {
        return source is ConstantExpression { Value: IQueryable root }
            ? root.ElementType
            : source.Type.GetGenericArguments()[0];
    }

    private static bool IsRejected(ParameterInfo parameter)
    {
        Type type = parameter.ParameterType;
        return type == typeof(Range)
            || type == typeof(Index)
            || (
                type.IsGenericType
                && (
                    type.GetGenericTypeDefinition() == typeof(IEqualityComparer<>)
                    || type.GetGenericTypeDefinition() == typeof(IComparer<>)
                )
            );
    }

    // The conditions of consecutive filters. One that holds an operation left to the
    // database to fail is tested only for the rows the earlier ones keep, as LINQ
    // calls the predicates in turn: AND promises no order, and PostgreSQL tests a
    // conjunct that reads no column before any row. CASE tests in order.
    private static SqlExpression And(SqlExpression? left, SqlExpression right)
    {
        return left is null ? right
            : IsDeferred(right)
                ? new SqlCase(
                    [new SqlWhen(left, right)],
                    new SqlConstant(false, typeof(bool)),
                    typeof(bool)
                )
            : Logical("AND", left, right);
    }

    private static bool IsDeferred(SqlExpression condition)
    {
        return condition.Any(value => value is SqlDeferred);
    }

    private static SqlBinary Logical(
        string symbol,
        SqlExpression left,
        SqlExpression right
    )
    {
        return new SqlBinary(
            symbol,
            SqlBinaryKind.Logical,
            left,
            right,
            typeof(bool),
            left.Nullable || right.Nullable
        );
    }

    // A query of its own is translated with no projection around it: an aggregate
    // in it is a window over its own rows only.
    private SqlQuery Query(Expression source)
    {
        Expression expression = Sequence(source);
        SelectQuery? window = _window;
        _window = null;
        SqlQuery query = expression switch
        {
            ConstantExpression { Value: IQueryable root } => Root(root),
            ConstantExpression { Value: IEnumerable items } constant
                when IsInMemory(constant) => Values(items, ElementOf(constant)),
            ParameterExpression parameter
                when _levels.TryGetValue(parameter, out Level? level) => Leveled(level),
            MethodCallExpression call when IsMarker(call) => Marked(call),
            MethodCallExpression call => Operator(call),
            _ => throw Unsupported.Node(expression),
        };
        _window = window;
        query.Origin = expression;
        return query;
    }

    private SelectQuery Root(IQueryable root)
    {
        if (root is EnumerableQuery)
        {
            return Enumerable.Cast<object?>(root).Take(2).Count() == 1
                ? OneRow(root)
                : Values(root, root.ElementType);
        }
        TableMapping table = new(root.ElementType);
        string alias = NextAlias();
        return new SelectQuery(
            new TableSource(table, alias),
            new EntityShape(
                root.ElementType,
                [
                    .. table.Columns.Select(column => new EntityColumn(
                        column.Member,
                        column.Name,
                        new SqlColumn(alias, column.Name, column.Type, column.Nullable),
                        !column.Nullable
                    )),
                ]
            )
        );
    }

    // A one-element in-memory root selects one row without FROM: a row of aggregates
    // over tables. Any other in-memory sequence is a VALUES list, and so is this one
    // once its element is read.
    private SelectQuery OneRow(IQueryable root)
    {
        SelectQuery query = new(null, null!);
        query.Shape = new RowShape(() =>
        {
            SelectQuery values = Values(root, root.ElementType);
            query.From = values.From;
            if (query.Shape is RowShape)
            {
                query.Shape = values.Shape;
            }
            return values.Shape;
        });
        return query;
    }

    // The rows of a one-element root that is read as a sequence of its own, joined,
    // combined or searched, are its VALUES row.
    private static SqlQuery Sourced(SqlQuery query)
    {
        _ = (query.Shape as RowShape)?.Element();
        return query;
    }

    private SqlQuery Operator(MethodCallExpression call)
    {
        return Terminals.Contains(call.Method.Name)
            ? Statement(Terminal(call))
            : Sequence(Operand(call), call);
    }

    // Where, Select and SelectMany may leave the element of a one-row root unread.
    private SqlQuery Sequence(SqlQuery source, MethodCallExpression call)
    {
        if (
            call.Method.Name
            is not (
                nameof(Queryable.Where)
                or nameof(Queryable.Select)
                or nameof(Queryable.SelectMany)
            )
        )
        {
            _ = Sourced(source);
        }
        return call.Method.Name switch
        {
            nameof(Queryable.Where) => Where(source, Lambda(call, 1)),
            nameof(Queryable.Select) => Select(source, Lambda(call, 1)),
            nameof(Queryable.Order) => Order(source, false, Sorted(call)),
            nameof(Queryable.OrderDescending) => Order(source, true, Sorted(call)),
            nameof(Queryable.OrderBy) => Order(
                source,
                Lambda(call, 1),
                false,
                false,
                Sorted(call)
            ),
            nameof(Queryable.OrderByDescending) => Order(
                source,
                Lambda(call, 1),
                true,
                false,
                Sorted(call)
            ),
            nameof(Queryable.ThenBy) => Order(
                source,
                Lambda(call, 1),
                false,
                true,
                Sorted(call)
            ),
            nameof(Queryable.ThenByDescending) => Order(
                source,
                Lambda(call, 1),
                true,
                true,
                Sorted(call)
            ),
            nameof(Queryable.Skip) => Skip(source, Count(call.Arguments[1])),
            nameof(Queryable.Take) => Take(source, Count(call.Arguments[1])),
            nameof(Queryable.TakeLast) => Reverse(
                Take(Reverse(source, call.Method), Count(call.Arguments[1])),
                call.Method
            ),
            nameof(Queryable.SkipLast) => SkipLast(source, call),
            nameof(Queryable.Distinct) => Distinct(source),
            nameof(Queryable.DistinctBy) => DistinctBy(source, call),
            nameof(Queryable.Reverse) => Reverse(source, call.Method),
            nameof(Queryable.Cast) or nameof(Queryable.OfType) => Cast(source, call),
            nameof(Queryable.DefaultIfEmpty) => Defaulted(
                source,
                call.Arguments.Count > 1 ? Sql(call.Arguments[1]) : null,
                call.Method.GetGenericArguments()[0]
            ),
            nameof(Queryable.GroupBy) => GroupBy(source, call),
            nameof(Queryable.Concat)
            or nameof(Queryable.Union)
            or nameof(Queryable.Intersect)
            or nameof(Queryable.Except) => Combined(source, call),
            nameof(Queryable.UnionBy) => UnionBy(source, call),
            nameof(Queryable.IntersectBy) or nameof(Queryable.ExceptBy) => Retained(
                source,
                call
            ),
            nameof(Queryable.Join) => Join(source, call),
            nameof(Queryable.GroupJoin) => GroupJoin(source, call),
            nameof(Queryable.SelectMany) => SelectMany(source, call),
            _ => throw Unsupported.Method(call.Method),
        };
    }

    private SelectQuery Where(
        SqlQuery source,
        LambdaExpression predicate,
        bool ordered = true
    )
    {
        SelectQuery query = Readable(Restricted(source, ordered), predicate);
        Restrict(query, Scalar(Bind(predicate, query.Shape)));
        return query;
    }

    // Grouped rows are restricted after grouping, where aggregates are allowed.
    private static void Restrict(SelectQuery query, SqlExpression condition)
    {
        if (query.GroupBy is null)
        {
            query.Where = And(query.Where, condition);
        }
        else
        {
            query.Having = And(query.Having, condition);
        }
    }

    // The single value of a scalar query may be NULL, on either side of a set operation.
    private static bool IsNullable(SqlQuery query)
    {
        return query.Shape is ScalarShape && query.Nullability()[0];
    }

    private SelectQuery Restricted(SqlQuery source, bool ordered = true)
    {
        return Open(source, Barrier.Paging | Barrier.Distinct | Barrier.Window, ordered);
    }

    private SelectQuery Select(SqlQuery source, LambdaExpression selector)
    {
        SelectQuery query = Readable(
            IsListed(source)
                ? Wrap(source)
                : Open(source, Barrier.Distinct | Barrier.Projection | Naming(selector)),
            selector
        );
        SelectQuery? window = _window;
        _window = query;
        query.Shape = Bind(selector, query.Shape);
        _window = window;
        return query;
    }

    private SelectQuery Order(
        SqlQuery source,
        LambdaExpression selector,
        bool descending,
        bool then,
        TextOrder order
    )
    {
        SelectQuery query = Readable(
            Open(source, Barrier.Paging | Barrier.Distinct | Naming(selector)),
            selector
        );
        return Ordered(query, Bind(selector, query.Shape), descending, then, order);
    }

    // Order() sorts the elements themselves.
    private SelectQuery Order(SqlQuery source, bool descending, TextOrder order)
    {
        SelectQuery query = Open(source, Barrier.Paging | Barrier.Distinct);
        return Ordered(query, query.Shape, descending, false, order);
    }

    private static SelectQuery Ordered(
        SelectQuery query,
        Shape key,
        bool descending,
        bool then,
        TextOrder order,
        bool nullsLast = false
    )
    {
        // A constant key orders nothing; as a bare literal in ORDER BY it would be a
        // positional reference or an error.
        List<Ordering> keys =
        [
            .. key.Columns()
                .Where(column => column.Value is not SqlConstant)
                .SelectMany(column =>
                    Keys(Keyed(column.Value, order), descending, descending || nullsLast)
                ),
        ];
        // A later OrderBy sorts the elements the earlier one ordered, which keep their
        // order where its keys tie, as a stable sort does: the keys of the earlier
        // ordering follow every key of the later one, those of its ThenBy included.
        if (!then)
        {
            Sequenced(query);
            query.Inherited = query.Orderings.Count;
        }
        int own = query.Orderings.Count - query.Inherited;
        query.Orderings =
        [
            .. query.Orderings.Take(own),
            .. keys,
            .. query.Orderings.Skip(own),
        ];
        return query;
    }

    // The rows of an in-memory sequence come in its order, which no ORDER BY states
    // while they are read as they are. A sort is given their positions to break its
    // ties with, and so are the distinct values and the groups of the sequence when
    // the first of them are taken, which are those that occur first.
    private static void Sequenced(SelectQuery query)
    {
        if (query.Orderings.Count == 0)
        {
            query.Orderings = [.. query.Ties];
        }
    }

    private SqlQuery Positioned(SqlQuery source)
    {
        if (source is not SelectQuery { Ties.Count: > 0, Orderings.Count: 0 } query)
        {
            return source;
        }
        if (query.Distinct)
        {
            query.Distinct = false;
            Sequenced(query);
            return Distinguished(query, query.Shape);
        }
        if (query.GroupBy is not null)
        {
            Sequenced(query);
        }
        return query;
    }

    private SqlQuery Skip(SqlQuery source, int count)
    {
        if (count <= 0)
        {
            return source;
        }
        SelectQuery query = Open(Positioned(source), Barrier.Bound);
        query.Offset = (query.Offset ?? 0) + count;
        if (query.Limit is long limit)
        {
            query.Limit = Math.Max(limit - count, 0);
        }
        return query;
    }

    private SelectQuery Take(SqlQuery source, int count)
    {
        SelectQuery query = Open(Positioned(source), Barrier.Bound);
        query.Limit = Math.Min(query.Limit ?? long.MaxValue, Math.Max(count, 0));
        return query;
    }

    private SelectQuery SkipLast(SqlQuery source, MethodCallExpression call)
    {
        SelectQuery query = Open(source, Barrier.Paging);
        SelectQuery counted = Unordered(
            Open(
                Query(call.Arguments[0]),
                Barrier.Paging | Barrier.Distinct | Barrier.Grouping | Barrier.Window,
                false
            )
        );
        counted.Shape = new ScalarShape(
            new SqlFunction(
                "GREATEST",
                [
                    Calculate(
                        "-",
                        new SqlAggregate("COUNT", null, false, null, typeof(long)),
                        Integer(Count(call.Arguments[1]))
                    ),
                    Integer(0),
                ],
                typeof(long)
            )
        );
        query.Bound = new SqlScalarSubquery(counted, typeof(long));
        return query;
    }

    // Distinct yields the first occurrence of each value in the order of the source.
    // SELECT DISTINCT can be ordered by the selected values only, which is that order
    // up to the first hidden key when no two distinct values are equal in the keys
    // before it; otherwise DISTINCT ON the values keeps the first row of each in the
    // order of the source, which is restored outside from the keys it exposes.
    private SelectQuery Distinct(SqlQuery source)
    {
        bool leading = source is not SelectQuery select || IsLeading(select);
        SelectQuery query = Open(source, Barrier.Paging, !leading);
        if (!leading)
        {
            return Distinguished(query, query.Shape);
        }
        query.Orderings = Leading(query);
        query.Distinct = true;
        return query;
    }

    private static List<Ordering> Leading(SelectQuery query)
    {
        HashSet<string> selected = [.. Selected(query)];
        return
        [
            .. query.Orderings.TakeWhile(ordering =>
                selected.Contains(SqlWriter.Text(ordering.Key))
            ),
        ];
    }

    private static IEnumerable<string> Selected(SelectQuery query)
    {
        return query
            .Shape.Columns()
            .Where(column => column.Value is not SqlConstant)
            .Select(column => SqlWriter.Text(column.Value));
    }

    // Whether the order of the source up to its first hidden key is the order of the
    // first occurrences of the distinct values: every key is selected, or every
    // selected value is one of the leading keys, so that no two values tie in them.
    private static bool IsLeading(SelectQuery query)
    {
        List<Ordering> leading = Leading(query);
        HashSet<string> keys =
        [
            .. leading.Select(ordering => SqlWriter.Text(ordering.Key)),
        ];
        return !query.IsOrdered
            || leading.Count == query.Orderings.Count
            || Selected(query).All(keys.Contains);
    }

    private SelectQuery DistinctBy(SqlQuery source, MethodCallExpression call)
    {
        SelectQuery query = Open(
            source,
            Barrier.Paging | Barrier.Distinct | Barrier.Window
        );
        return Distinguished(query, Bind(Lambda(call, 1), query.Shape));
    }

    // DISTINCT ON keeps the first row of each key in ORDER BY order, which has to start
    // with the keys. An order of the source that does not is restored outside.
    private SelectQuery Distinguished(SelectQuery query, Shape key)
    {
        List<SqlExpression> keys = Partitioned(key);
        query.DistinctOn = keys;
        HashSet<string> leading =
        [
            .. query
                .Orderings.Take(keys.Count)
                .Select(ordering => SqlWriter.Text(ordering.Key)),
        ];
        if (
            query.Orderings.Count == 0
            || keys.All(key => leading.Contains(SqlWriter.Text(key)))
        )
        {
            return query;
        }
        List<Ordering> order = query.Orderings;
        SelectQuery outer = Wrap(query);
        query.Orderings = [.. keys.Select(key => new Ordering(key, false)), .. order];
        return outer;
    }

    private SelectQuery Reverse(SqlQuery source, MethodInfo method)
    {
        SelectQuery query = Open(source, Barrier.Paging);
        if (!query.Distinct && query.GroupBy is null)
        {
            Sequenced(query);
        }
        if (query.Orderings.Count == 0)
        {
            throw Unsupported.Method(method);
        }
        query.Orderings = [.. query.Orderings.Select(ordering => ordering.Inverted())];
        return query;
    }

    private SqlQuery Cast(SqlQuery source, MethodCallExpression call)
    {
        Type target = call.Method.GetGenericArguments()[0];
        Type element = ElementType(call.Arguments[0]);
        if (call.Method.Name == nameof(Queryable.OfType))
        {
            return OfType(source, element, target);
        }
        if (!ScalarTypes.IsNumber(element) || !ScalarTypes.IsNumber(target))
        {
            // Cast throws for an entity of another type; translated, it would yield it.
            return
                source.Shape is EntityShape entity
                && !target.IsAssignableFrom(entity.Type)
                ? throw new NotSupportedException(
                    $"Casting '{entity.Type.Name}' entities to '{target.Name}' is not supported."
                )
                : source;
        }
        SelectQuery query = Open(source, Barrier.Distinct | Barrier.Projection);
        query.Shape = new ScalarShape(Convert(Scalar(query.Shape), element, target));
        return query;
    }

    // Entities are of the type of their table, whatever the sequence was cast to; a
    // null is of no type, so OfType drops it from a nullable sequence.
    private SqlQuery OfType(SqlQuery source, Type element, Type target)
    {
        Type actual = source.Shape is EntityShape entity ? entity.Type : element;
        Type value = Nullable.GetUnderlyingType(actual) ?? actual;
        bool compatible = target.IsAssignableFrom(value);
        if (compatible && value == actual && !IsNullable(source))
        {
            return source;
        }
        SelectQuery query = Restricted(source);
        Restrict(
            query,
            compatible
                ? new SqlIsNull(Scalar(query.Shape), true)
                : new SqlConstant(false, typeof(bool))
        );
        return query;
    }

    // A caller that discards the order of the rows (an aggregate, a set operation, a
    // join) does not need the derived table to expose hidden ordering keys.
    private SelectQuery Open(SqlQuery source, Barrier barriers, bool ordered = true)
    {
        return source is SelectQuery query && !IsBlocked(query, barriers)
            ? query
            : Wrap(source, ordered);
    }

    private static bool IsBlocked(SelectQuery query, Barrier barriers)
    {
        return ((barriers & Barrier.Paging) != 0 && query.IsPaged)
            || (
                (barriers & Barrier.Distinct) != 0
                && (query.Distinct || Creates(query.Shape))
            )
            || ((barriers & Barrier.Grouping) != 0 && query.GroupBy is not null)
            || ((barriers & Barrier.Bound) != 0 && query.Bound is not null)
            || ((barriers & Barrier.Window) != 0 && query.Windowed)
            || ((barriers & Barrier.OneRow) != 0 && query.From is null)
            || (
                (barriers & Barrier.Projection) != 0
                && query.GroupBy is not null
                && query.Shape is not GroupingShape
            )
            // DISTINCT ON keeps its rows last, after WHERE, GROUP BY and joins, so only
            // a projection, paging or a plain use of the rows extends its SELECT.
            || (
                query.DistinctOn is not null
                && barriers != Barrier.None
                && (barriers & (Barrier.Projection | Barrier.Bound)) == 0
            );
    }

    // The columns of a query another one reads take their types in it, where a loose
    // value has the type of its literal: it is given its own. The columns of a set
    // operation take theirs from all of its sides, and only one loose on every side
    // is given its type, on the first. A shape mapped is named again, as Named does.
    private static void Declare(SqlQuery query)
    {
        IReadOnlyList<bool> loose = Loose(query);
        if (loose.Contains(true))
        {
            Declare(query, loose);
        }
    }

    private static void Declare(SqlQuery query, IReadOnlyList<bool> loose)
    {
        if (query is SetOperationQuery operation)
        {
            Declare(operation.Left, loose);
            return;
        }
        int index = 0;
        query.Shape = query.Shape.Map(
            (value, _) => loose[index++] ? Declared(value) : value,
            null
        );
    }

    // Whether each column of a query is loose, on every side of a set operation.
    private static IReadOnlyList<bool> Loose(SqlQuery query)
    {
        return query is SetOperationQuery operation
            ?
            [
                .. Loose(operation.Left)
                    .Zip(Loose(operation.Right), (first, second) => first && second),
            ]
            : [.. query.Shape.Columns().Select(column => column.Value.IsLoose)];
    }

    // Whether the projection creates a value for every row, a Guid.NewGuid(): an
    // operator that reads the values of the rows, which are those a DISTINCT keeps
    // it from as well, reads them from a derived table, as the function written
    // again where the value is read would create another one. PostgreSQL does not
    // pull up a derived table that selects a volatile function.
    private static bool Creates(Shape shape)
    {
        return shape switch
        {
            ScalarShape scalar => scalar.Value.Any(value => value.IsVolatile),
            ObjectShape composite => composite.Members.Any(member =>
                Creates(member.Shape)
            ),
            _ => false,
        };
    }

    private SelectQuery Wrap(SqlQuery inner, bool ordered = true)
    {
        Declare(inner);
        Named(inner);
        string alias = NextAlias();
        Dictionary<string, string> names = [];
        foreach (ProjectionColumn column in inner.Shape.Columns())
        {
            _ = names.TryAdd(SqlWriter.Text(column.Value), column.Name!);
        }
        IReadOnlyList<bool> nullability = inner.Nullability();
        IReadOnlyList<SqlKind> kinds = inner.Kinds();
        IReadOnlyList<SqlPlaces> places = inner.Places();
        int index = 0;
        SelectQuery outer = new(
            new DerivedSource(inner, alias),
            inner.Shape.Map(
                (value, name) =>
                    new SqlColumn(
                        alias,
                        name!,
                        value.Type,
                        nullability[index],
                        kinds[index],
                        places[index++],
                        inner is SelectQuery ? value.Offset : null
                    ),
                null
            )
        )
        {
            Origin = inner.Origin,
        };
        if (inner is SelectQuery query)
        {
            outer.Orderings =
            [
                .. query
                    .Orderings.Where(ordering =>
                        query.IsOrdered
                        && (ordered || names.ContainsKey(SqlWriter.Text(ordering.Key)))
                    )
                    .Select(ordering => new Ordering(
                        new SqlColumn(
                            alias,
                            Exposed(query, ordering.Key, names),
                            ordering.Key.Type,
                            ordering.Key.Nullable
                        ),
                        ordering.Descending,
                        ordering.NullsLast
                    )),
            ];
            if (!query.KeepsOrder)
            {
                query.Orderings = [];
            }
        }
        return outer;
    }

    // An ordering key the projection hides is exposed as an extra column; its name
    // cannot clash with a member, which never starts with $.
    private static string Exposed(
        SelectQuery query,
        SqlExpression key,
        Dictionary<string, string> names
    )
    {
        string text = SqlWriter.Text(key);
        if (!names.TryGetValue(text, out string? name))
        {
            name = "$" + query.Hidden.Count;
            query.Hidden.Add(new ProjectionColumn(name, key));
            names[text] = name;
        }
        return name;
    }

    private static void Named(SqlQuery query)
    {
        if (query is SetOperationQuery operation)
        {
            Named(operation.Left);
        }
        if (query.Shape is ScalarShape scalar)
        {
            query.Shape = scalar.Named();
        }
        if (query.Shape is GroupingShape { Key: ScalarShape key } grouping)
        {
            query.Shape = new GroupingShape(
                key.Named(),
                grouping.Element,
                grouping.Filter,
                grouping.Distinct
            );
        }
    }

    private string NextAlias()
    {
        return "t" + _aliases++;
    }

    private Shape Bind(LambdaExpression lambda, params Shape[] shapes)
    {
        return Scoped(
            lambda,
            [.. shapes.Select(shape => new Binding(shape, lambda))],
            () => Shape(lambda.Body)
        );
    }

    // A tree may declare one parameter in a lambda and in a lambda nested in it,
    // which hides the outer one until it ends: the binding of the outer lambda is
    // restored after the body of the nested one. Any other binding is kept once the
    // body is translated, as what it yields may read its parameters later: the
    // group of a GroupJoin is filtered by its Where when it is aggregated.
    private T Scoped<T>(LambdaExpression lambda, Binding[] bindings, Func<T> body)
    {
        Binding?[] hidden = new Binding?[bindings.Length];
        for (int index = 0; index < bindings.Length; index++)
        {
            ParameterExpression parameter = lambda.Parameters[index];
            if (
                _bindings.TryGetValue(parameter, out Binding? outer)
                && outer.Scope != lambda
            )
            {
                hidden[index] = outer;
            }
            _bindings[parameter] = bindings[index];
        }
        T result = body();
        for (int index = 0; index < bindings.Length; index++)
        {
            if (hidden[index] is Binding outer)
            {
                _bindings[lambda.Parameters[index]] = outer;
            }
        }
        return result;
    }
}
