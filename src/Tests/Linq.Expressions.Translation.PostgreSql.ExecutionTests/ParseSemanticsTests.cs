using System.Globalization;
using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// The invariant culture reads a short date as month/day/year whatever DateStyle the
// server has; the database runs with a day-first DateStyle (Database).
[Collection(SharedDatabase.Name)]
public sealed class ParseSemanticsTests(Database database)
{
    [Fact]
    public void ParsesInvariantShortDateMonthFirst()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Date = DateOnly.Parse(
                        "0" + o.Quantity + "/02/2024",
                        CultureInfo.InvariantCulture
                    ),
                })
        );
    }

    [Fact]
    public void ParsesInvariantShortDateAndTimeMonthFirst()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Time = DateTime.Parse(
                        "0" + o.Quantity + "/02/2024 10:30:00",
                        CultureInfo.InvariantCulture
                    ),
                })
        );
    }

    [Fact]
    public void ParsesInvariantShortDateWithSingleDigits()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Date = DateOnly.Parse(
                        o.Quantity + "/2/2024",
                        CultureInfo.InvariantCulture
                    ),
                })
        );
    }

    [Fact]
    public void ParsesInvariantShortDateWithoutTimeAsMidnight()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Time = DateTime.Parse(
                        "0" + o.Quantity + "/02/2024",
                        CultureInfo.InvariantCulture
                    ),
                })
        );
    }

    // The session zone is America/New_York (execution.runsettings), where the hour
    // from 02:00 on 2024-03-10 does not exist; the time is still read as written.
    [Fact]
    public void ParsesInvariantTimeInDaylightSavingGapAsWritten()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Time = DateTime.Parse(
                        "03/10/2024 02:3" + o.Quantity + ":00",
                        CultureInfo.InvariantCulture
                    ),
                })
        );
    }

    // Read as UTC, the time is the instant it says, whatever the session zone.
    [Fact]
    public void ParsesUniversalDateTimeAsInstant()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Instant = (DateTimeOffset)
                        DateTime.Parse(
                            "0" + o.Quantity + "/02/2024 10:30:00",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal
                                | DateTimeStyles.AdjustToUniversal
                        ),
                })
        );
    }

    [Fact]
    public void ParsesUniversalDateTimeAsWritten()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Time = DateTime.Parse(
                        "0" + o.Quantity + "/02/2024 10:30:00",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
                    ),
                })
        );
    }

    [Fact]
    public void ParsesFirstAndLastMomentsAsWritten()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Time = DateTime.Parse(
                        o.Quantity > 3 ? "12/31/9999 23:59:59" : "01/01/0001 00:00:00",
                        CultureInfo.InvariantCulture
                    ),
                    Universal = DateTime.Parse(
                        o.Quantity > 3 ? "12/31/9999 23:59:59" : "01/01/0001 00:00:00",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
                    ),
                })
        );
    }

    // The invariant culture also reads a date that starts with its year, as ISO 8601
    // writes it.
    [Fact]
    public void ParsesDatesWrittenInIso8601()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Date = DateOnly.Parse(
                        "2024-02-0" + o.Quantity,
                        CultureInfo.InvariantCulture
                    ),
                    Short = DateOnly.Parse(
                        " 2024/2/" + o.Quantity + " ",
                        CultureInfo.InvariantCulture
                    ),
                    Dotted = DateOnly.Parse(
                        "2024.02.0" + o.Quantity,
                        CultureInfo.InvariantCulture
                    ),
                })
        );
    }

    [Fact]
    public void ParsesDatesAndTimesWrittenInIso8601()
    {
        database.AssertSameSequence(
            Orders
                .Where(o => o.Quantity > 0 && o.Quantity < 10)
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Time = DateTime.Parse(
                        "2024-02-0" + o.Quantity + "T10:30:00",
                        CultureInfo.InvariantCulture
                    ),
                    Spaced = DateTime.Parse(
                        "2024-02-0" + o.Quantity + " 10:30",
                        CultureInfo.InvariantCulture
                    ),
                    Fraction = DateTime.Parse(
                        "2024-02-0" + o.Quantity + "T23:59:59.25",
                        CultureInfo.InvariantCulture
                    ),
                    Day = DateTime.Parse(
                        "2024-02-0" + o.Quantity,
                        CultureInfo.InvariantCulture
                    ),
                    MonthFirst = DateTime.Parse(
                        "02/0" + o.Quantity + "/2024 10:30:00",
                        CultureInfo.InvariantCulture
                    ),
                })
        );
    }

    // What .NET reads of a number and of a Boolean is read as before.
    [Fact]
    public void ParsesTheSpellingsDotNetParses()
    {
        database.AssertSameSequence(
            Orders
                .OrderBy(o => o.Id)
                .Select(o => new
                {
                    o.Id,
                    Whole = long.Parse(
                        " -" + o.Quantity + " ",
                        CultureInfo.InvariantCulture
                    ),
                    Signed = int.Parse("+" + o.Quantity, CultureInfo.InvariantCulture),
                    Decimal = decimal.Parse(
                        "-" + o.Quantity + ".50",
                        CultureInfo.InvariantCulture
                    ),
                    Fraction = decimal.Parse(
                        "." + o.Quantity,
                        CultureInfo.InvariantCulture
                    ),
                    Point = decimal.Parse(o.Quantity + ".", CultureInfo.InvariantCulture),
                    Exponent = double.Parse(
                        o.Quantity + ".5E+2",
                        CultureInfo.InvariantCulture
                    ),
                    Infinite = double.Parse(
                        (o.Quantity > 2 ? "-" : "+") + "Infinity",
                        CultureInfo.InvariantCulture
                    ),
                    NotANumber = double.Parse(
                        o.Quantity > 2 ? "nan" : "NaN",
                        CultureInfo.InvariantCulture
                    ),
                    Flag = bool.Parse(o.Quantity > 2 ? " TRUE " : "false"),
                })
        );
    }

    // PostgreSQL reads more spellings than .NET does: hexadecimal, octal and binary
    // integers, digits grouped by underscores, an exponent in a numeric, inf, and t,
    // yes, on and 1 as TRUE. The cast fails on them as Parse throws.
    public static TheoryData<Func<IQueryable<Order>, IQueryable<object>>> Unread =>
        [
            orders =>
                orders.Select(o =>
                    (object)long.Parse("0x1" + o.Quantity, CultureInfo.InvariantCulture)
                ),
            orders =>
                orders.Select(o =>
                    (object)
                        long.Parse("0b1" + (o.Quantity % 2), CultureInfo.InvariantCulture)
                ),
            orders =>
                orders.Select(o =>
                    (object)long.Parse("0o1" + o.Quantity, CultureInfo.InvariantCulture)
                ),
            orders =>
                orders.Select(o =>
                    (object)long.Parse("1_00" + o.Quantity, CultureInfo.InvariantCulture)
                ),
            orders =>
                orders.Select(o =>
                    (object)decimal.Parse(o.Quantity + "e3", CultureInfo.InvariantCulture)
                ),
            orders =>
                orders.Select(o =>
                    (object)
                        decimal.Parse("0x1" + o.Quantity, CultureInfo.InvariantCulture)
                ),
            orders =>
                orders.Select(o =>
                    (object)
                        decimal.Parse("1_00" + o.Quantity, CultureInfo.InvariantCulture)
                ),
            orders =>
                orders.Select(o =>
                    (object)
                        double.Parse(
                            o.Quantity > 100 ? "1" : "inf",
                            CultureInfo.InvariantCulture
                        )
                ),
            orders =>
                orders.Select(o => (object)bool.Parse(o.Quantity > 100 ? "true" : "t")),
            orders =>
                orders.Select(o => (object)bool.Parse(o.Quantity > 100 ? "true" : "yes")),
            orders =>
                orders.Select(o => (object)bool.Parse(o.Quantity > 100 ? "true" : "on")),
            orders =>
                orders.Select(o => (object)bool.Parse(o.Quantity > 100 ? "true" : "1")),
        ];

    [Theory]
    [MemberData(nameof(Unread))]
    public void RejectsTheSpellingsDotNetDoesNotParse(
        Func<IQueryable<Order>, IQueryable<object>> query
    )
    {
        IQueryable<object> failing = query(Orders);

        _ = Assert.Throws<FormatException>(() =>
            new EnumerableQuery<object>(InMemory.Rewrite(failing.Expression)).ToList()
        );
        XunitException exception = Assert.Throws<XunitException>(() =>
            database.Query(new PostgreSqlQuery(failing.Expression).TextValue)
        );
        Assert.Contains(
            "invalid input syntax",
            exception.Message,
            StringComparison.Ordinal
        );
    }
}
