using System.Linq.Expressions;
using Linq.Expressions.Translation.PostgreSql.Mapping;
using Linq.Expressions.Translation.PostgreSql.Syntax;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The kind of a DateTime. C# compares DateTime values, computes with them and reads
// their members by their ticks, whatever their kind, so a DateTime is a timestamp
// in the statement; one of the kind Utc (SqlUtc, or a column of them) is converted
// to the UTC offset, a timestamptz, only where it leaves the statement as a result
// or becomes a DateTimeOffset, so that it is read with the kind Utc. One of no kind
// becomes a DateTimeOffset as a local time does in .NET, in the time zone of the
// session, which stands for the local one.
internal sealed partial class Translator
{
    // A timestamp at the UTC offset, or an instant as the timestamp of its UTC time.
    private static SqlBinary Zoned(SqlExpression value, Type type)
    {
        return new SqlBinary(
            "AT TIME ZONE",
            SqlBinaryKind.Arithmetic,
            value,
            Text("UTC"),
            type,
            value.Nullable
        );
    }

    // The instant a Utc timestamp stands for; one that was taken from an instant is
    // that instant, unless it is a key of GROUP BY, which has no instant but itself.
    private SqlExpression Instant(SqlExpression value, Type type)
    {
        return
            value is SqlUtc { Operand: SqlBinary { Symbol: "AT TIME ZONE" } zoned }
            && !_keys.Contains(value)
            ? zoned.Left
            : Zoned(value, type);
    }

    // The local time an instant was converted from: the timestamp cast to a timestamptz,
    // unless that is a key of GROUP BY, whose parts PostgreSQL does not find there.
    private SqlExpression? LocalTime(SqlExpression instant)
    {
        return
            !_keys.Contains(instant)
            && instant is SqlCast { Operand: SqlExpression moment }
            && ScalarTypes.Underlying(instant.Type) == typeof(DateTimeOffset)
            && ScalarTypes.Underlying(moment.Type) == typeof(DateTime)
            ? moment
            : null;
    }

    // A local time is compared with an instant as it is: PostgreSQL compares a
    // timestamp with a timestamptz through the session time zone, and an index on the
    // timestamp serves the comparison. Two local times are compared as instants: one
    // the clocks skip is the instant of a later one.
    private (SqlExpression Left, SqlExpression Right) Compared(
        SqlExpression left,
        SqlExpression right
    )
    {
        return LocalTime(left) is not null && LocalTime(right) is not null
            ? (left, right)
            : (LocalTime(left) ?? left, LocalTime(right) ?? right);
    }

    // DateTime.SpecifyKind keeps the ticks: the value is the timestamp it is, of the
    // kind given, so that a column given the kind Utc is still the column, which an
    // index on it serves, and is read at the UTC offset.
    private SqlExpression Specified(MethodCallExpression call)
    {
        SqlExpression moment = Sql(call.Arguments[0]);
        return call.Arguments[1] is not ConstantExpression { Value: DateTimeKind kind }
                ? throw new NotSupportedException(
                    "DateTime.SpecifyKind is translated with a constant kind: the kind of a value is not known to PostgreSQL, whose timestamp has none."
                )
            : kind == DateTimeKind.Local
                ? throw new NotSupportedException(
                    "DateTime.SpecifyKind with DateTimeKind.Local is not supported: the local time zone of the client is not known to PostgreSQL. Give the kind Utc or Unspecified."
                )
            : kind == DateTimeKind.Utc
                ? moment.TimeKind == SqlKind.Utc ? moment
                    : new SqlUtc(moment)
            : moment.TimeKind == SqlKind.Unspecified ? moment
            : new SqlUnkinded(moment);
    }

    private static NotSupportedException Unkinded()
    {
        return new NotSupportedException(
            "A DateTime that is of the kind Utc on some rows and Unspecified on others cannot be read: a PostgreSQL column is a timestamp or a timestamptz. Give both the same kind."
        );
    }

    // The columns of the result are read by the client: a Utc DateTime as an instant,
    // and a decimal as a System.Decimal holds it (Legible). The sides of a set
    // operation yield one column, so their kinds have to agree.
    private void Read(SqlQuery query, IReadOnlyList<SqlKind> kinds)
    {
        if (kinds.Contains(SqlKind.Mixed))
        {
            throw Unkinded();
        }
        if (query is SetOperationQuery operation)
        {
            Read(operation.Left, kinds);
            Read(operation.Right, kinds);
            return;
        }
        SelectQuery select = (SelectQuery)query;
        if (
            !kinds.Contains(SqlKind.Utc)
            && select.Shape.Columns().All(column => IsLegible(column.Value))
        )
        {
            return;
        }
        // SELECT DISTINCT is ordered by what it selects, the values read.
        Dictionary<string, SqlExpression> read = [];
        int index = 0;
        select.Shape = select.Shape.Map(
            (value, _) =>
            {
                SqlExpression result =
                    kinds[index++] == SqlKind.Utc
                        ? Instant(value, value.Type)
                        : Legible(value);
                if (result != value)
                {
                    read[SqlWriter.Text(value)] = result;
                }
                return result;
            },
            null
        );
        if (select.Distinct && read.Count > 0)
        {
            select.Orderings =
            [
                .. select.Orderings.Select(ordering =>
                    read.TryGetValue(
                        SqlWriter.Text(ordering.Key),
                        out SqlExpression? result
                    )
                        ? new Ordering(result, ordering.Descending, ordering.NullsLast)
                        : ordering
                ),
            ];
        }
    }
}
