#pragma warning disable IDE0004 // the casts of null are the subject

using System.Text;

namespace Linq.Expressions.Translation.PostgreSql.Tests.Expressions;

// Arguments of string members that PostgreSQL reads otherwise: Trim of a null array
// removes white space and Replace by null removes the text, where BTRIM and REPLACE
// of NULL are NULL. The bytes of a text are counted with OCTET_LENGTH, as a bytea is
// no array, and the ordinal IndexOf and LastIndexOf are what STRPOS computes.
public sealed record TextArgumentTests
{
    [Fact]
    public void TrimsWhiteSpaceForNullCharacters()
    {
        Expression query = Customers.Select(c => c.Name.Trim((char[]?)null)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT BTRIM(t0."Name", E'\t\n\x0b\f\r \u0085\u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000')
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TrimsEndWhiteSpaceForNullCharacters()
    {
        Expression query = Customers
            .Select(c => c.Name.TrimEnd((char[]?)null))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT RTRIM(t0."Name", E'\t\n\x0b\f\r \u0085\u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000')
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void TrimsStartWhiteSpaceForNullCharacters()
    {
        Expression query = Customers
            .Select(c => c.Name.TrimStart((char[]?)null))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT LTRIM(t0."Name", E'\t\n\x0b\f\r \u0085\u00a0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200a\u2028\u2029\u202f\u205f\u3000')
                FROM "Customer" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RemovesTextReplacedByNull()
    {
        Expression query = Orders.Select(o => o.Number.Replace("-", null)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT REPLACE(t0."Number", '-', '')
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void RemovesTextReplacedByNullableColumn()
    {
        Expression query = Orders.Select(o => o.Number.Replace("-", o.Note)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT REPLACE(t0."Number", '-', COALESCE(t0."Note", ''))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void ReplacesTextByRequiredColumn()
    {
        Expression query = Orders.Select(o => o.Note!.Replace("-", o.Number)).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT REPLACE(t0."Note", '-', t0."Number")
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CountsBytesOfTextInUtf8()
    {
        Expression query = Orders
            .Select(o => Encoding.UTF8.GetBytes(o.Number).Length)
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT OCTET_LENGTH(CONVERT_TO(t0."Number", 'UTF8'))
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void CountsBytesOfByteArrayColumn()
    {
        Expression query = Attachments.Select(a => a.Content.Length).Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT OCTET_LENGTH(t0."Content")
                FROM "Attachment" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FindsOrdinalIndexOfText()
    {
        Expression query = Orders
            .Select(o => o.Number.IndexOf("-", StringComparison.Ordinal))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT STRPOS(t0."Number", '-') - 1
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }

    [Fact]
    public void FindsOrdinalLastIndexOfText()
    {
        Expression query = Orders
            .Select(o => o.Number.LastIndexOf("-", StringComparison.Ordinal))
            .Expression;

        Assert.Equal(
            Sql.Valid(
                """
                SELECT CASE WHEN STRPOS(t0."Number", '-') = 0 THEN -1 ELSE ((LENGTH(t0."Number") - LENGTH('-')) + 1) - STRPOS(REVERSE(t0."Number"), '-') END
                FROM "Order" AS t0
                """
            ),
            new PostgreSqlQuery(query).TextValue
        );
    }
}
