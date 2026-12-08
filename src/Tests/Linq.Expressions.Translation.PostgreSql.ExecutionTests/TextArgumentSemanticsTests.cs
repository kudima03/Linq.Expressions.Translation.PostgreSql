using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// Trim of a null array of characters removes white space and Replace by null removes
// the text, where BTRIM and REPLACE of NULL are NULL; the bytes of a text are
// counted, and the ordinal IndexOf and LastIndexOf are positions of STRPOS.
[Collection(SharedDatabase.Name)]
public sealed class TextArgumentSemanticsTests(Database database)
{
    [Fact]
    public void TrimsWhiteSpaceForANullArrayOfCharacters()
    {
        database.AssertSameSequence(
            Customers
                .OrderBy(c => c.Id)
                .Select(c => new
                {
                    c.Id,
                    Both = c.Name.Trim((char[]?)null),
                    End = c.Name.TrimEnd((char[]?)null),
                    Start = c.Name.TrimStart((char[]?)null),
                })
        );
    }

    [Fact]
    public void RemovesTheTextsReplacedByNull()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Removed = o.Number.Replace("-", null),
                    ByColumn = o.Number.Replace("-", o.Note),
                })
        );
    }

    [Fact]
    public void CountsTheBytesOfATextInUtf8()
    {
        database.AssertSameSequence(
            Customers
                .OrderBy(c => c.Id)
                .Select(c => new { c.Id, Bytes = Encoding.UTF8.GetBytes(c.Name).Length })
        );
        database.AssertSameSequence(
            Customers
                .Where(c => Encoding.UTF8.GetBytes(c.Name).Length > c.Name.Length)
                .OrderBy(c => c.Id)
                .Select(c => c.Id)
        );
    }

    [Fact]
    public void FindsOrdinalPositionsOfATextInAText()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    First = o.Number.IndexOf("0", StringComparison.Ordinal),
                    Last = o.Number.LastIndexOf("0", StringComparison.Ordinal),
                    Missing = o.Number.IndexOf("a", StringComparison.Ordinal),
                    LastMissing = o.Number.LastIndexOf("A-", StringComparison.Ordinal),
                })
        );
    }
}
