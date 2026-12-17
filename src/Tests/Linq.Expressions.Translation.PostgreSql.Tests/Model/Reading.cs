namespace Linq.Expressions.Translation.PostgreSql.Tests.Model;

// Timestamps stored without a zone that the application takes for UTC, one of them
// optional: a DateTime column read with DateTime.SpecifyKind.
public sealed record Reading
{
    public int Id { get; init; }

    public DateTime TakenAt { get; init; }

    public DateTime? CheckedAt { get; init; }
}
