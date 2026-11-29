namespace Linq.Expressions.Translation.PostgreSql.Translation;

// The order a comparer gives strings: without one, that of the collation of the
// database; UTF-16 code units for StringComparer.Ordinal; code points, the "C"
// collation, for PostgreSqlCollation.C.
internal enum TextOrder
{
    Collated,
    CodeUnits,
    CodePoints,
}
