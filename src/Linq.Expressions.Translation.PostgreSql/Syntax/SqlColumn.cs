namespace Linq.Expressions.Translation.PostgreSql.Syntax;

internal sealed class SqlColumn(
    string alias,
    string name,
    Type type,
    bool nullable,
    SqlKind kind = SqlKind.Unspecified,
    SqlPlaces? places = null,
    TimeSpan? offset = null
) : SqlExpression(type)
{
    public override bool Nullable => nullable;

    public override SqlKind TimeKind => kind;

    public override SqlPlaces Places => places ?? SqlPlaces.Column;

    public override TimeSpan? Offset => offset;

    public string Alias { get; } = alias;

    public string Name { get; } = name;

    public SqlColumn AsNullable()
    {
        return new SqlColumn(Alias, Name, Type, true, kind, places, offset);
    }

    public override void Render(SqlWriter writer, SqlMode mode)
    {
        writer.Read(Alias);
        _ = writer.Append(Alias + ".").Identifier(Name);
    }
}
