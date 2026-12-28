namespace Linq.Expressions.Translation.PostgreSql.ExecutionTests;

// Guid.CompareTo compares the fields of a Guid as unsigned numbers in the order they
// are written, and PostgreSQL the bytes of a uuid in that order: the same order, also
// where a field has its top bit set, and not that of SQL Server, which starts from the
// last bytes. MIN and MAX, which PostgreSQL lacks, are taken of the texts.
[Collection(SharedDatabase.Name)]
public sealed class UuidExtremeSemanticsTests(Database database)
{
    // For every byte, the uuids that differ from others in it alone, around the
    // boundary of a signed byte, with all lower and all higher bytes after it.
    private static readonly Guid[] Values =
    [
        Guid.Empty,
        Guid.AllBitsSet,
        .. Enumerable
            .Range(0, 16)
            .SelectMany(position =>
                new byte[] { 0x01, 0x09, 0x0a, 0x7f, 0x80, 0xff }.SelectMany(value =>
                    new byte[] { 0x00, 0xff }.Select(rest => Built(position, value, rest))
                )
            ),
    ];

    // Every value with the next one in their order, in both orders.
    private static readonly (Guid One, Guid Other)[] Pairs =
    [
        .. Values
            .Distinct()
            .Order()
            .Zip(Values.Distinct().Order().Skip(1))
            .SelectMany(pair =>
                new[] { (pair.First, pair.Second), (pair.Second, pair.First) }
            ),
    ];

    private static Guid Built(int position, byte value, byte rest)
    {
        byte[] bytes = new byte[16];
        bytes.AsSpan(position + 1).Fill(rest);
        bytes[position] = value;
        return new Guid(bytes, true);
    }

    [Fact]
    public void SortsAsDotNetDoes()
    {
        database.AssertSameSequence(Values.Distinct().AsQueryable().Order());
    }

    [Fact]
    public void TakesTheExtremesOfEveryPair()
    {
        (int Pair, Guid Value)[] rows =
        [
            .. Pairs.SelectMany(
                (pair, index) => new[] { (index, pair.One), (index, pair.Other) }
            ),
        ];

        database.AssertSameRows(
            rows.AsQueryable()
                .GroupBy(r => r.Pair)
                .Select(g => new
                {
                    g.Key,
                    Least = g.Min(r => r.Value),
                    Greatest = g.Max(r => r.Value),
                })
        );
    }

    [Fact]
    public void TakesTheExtremesOfEveryArray()
    {
        database.AssertSameRows(
            Pairs
                .AsQueryable()
                .Select(p => new
                {
                    p.One,
                    p.Other,
                    Least = new[] { p.One, p.Other }.Min(),
                    Greatest = new[] { p.One, p.Other }.Max(),
                    Known = new[] { (Guid?)p.One, null }.Max(),
                })
        );
    }

    [Fact]
    public void TakesTheExtremesOfAQuery()
    {
        database.AssertSameResult(Orders, q => q.Min(o => o.TrackingId));
        database.AssertSameResult(
            Orders.Where(o => o.IsPaid).Select(o => o.TrackingId),
            q => q.Max()
        );
        database.AssertSameRows(
            Customers.Select(c => new
            {
                c.Id,
                Least = Orders
                    .Where(o => o.CustomerId == c.Id)
                    .Min(o => (Guid?)o.TrackingId),
            })
        );
    }

    [Fact]
    public void TakesTheExtremesOfNoValue()
    {
        IQueryable<Order> none = Orders.Where(o => o.Id < 0);

        database.AssertSameResult(none, q => q.Min(o => o.TrackingId));
        database.AssertSameResult(none, q => q.Max(o => (Guid?)o.TrackingId));
        database.AssertSameResult(
            none.Select(o => o.TrackingId),
            q => q.DefaultIfEmpty().Max()
        );
        database.AssertSameRows(
            new (int Group, Guid? Value)[]
            {
                (1, null),
                (1, Guid.AllBitsSet),
                (1, Guid.Empty),
                (2, null),
                (2, null),
            }
                .AsQueryable()
                .GroupBy(r => r.Group)
                .Select(g => new
                {
                    g.Key,
                    Least = g.Min(r => r.Value),
                    Greatest = g.Max(r => r.Value),
                })
        );
    }

    [Fact]
    public void TakesTheExtremesOfAFilteredGroup()
    {
        database.AssertSameRows(
            Orders
                .GroupBy(o => o.CustomerId)
                .Select(g => new
                {
                    g.Key,
                    Paid = g.Where(o => o.IsPaid).Min(o => (Guid?)o.TrackingId),
                    Last = g.Select(o => o.TrackingId).Distinct().Max(),
                })
                .Where(x => x.Last != Guid.Empty)
        );
    }

    [Fact]
    public void TakesTheExtremesOfAWindow()
    {
        database.AssertSameRows(
            Trees.Over(
                Orders,
                o => o.IsPaid,
                rows => rows.OrderBy(o => o.Id),
                PostgreSqlFrame.Rows(-2, 0),
                (o, w) =>
                    new
                    {
                        o.Id,
                        Least = w.Rows.Min(x => x.TrackingId),
                        Greatest = w.Rows.Max(x => x.TrackingId),
                        Large = w
                            .Rows.Where(x => x.Quantity > 2)
                            .Max(x => (Guid?)x.TrackingId),
                    }
            )
        );
        database.AssertSameRows(
            Orders.Select(o => new { o.Id, Last = Orders.Max(x => x.TrackingId) })
        );
    }

    // PostgreSQL allows no aggregate in the FILTER of a window aggregate, which then
    // chooses its argument with CASE: the collation of the text holds through it.
    [Fact]
    public void TakesTheExtremeOfGroupsAWindowFiltersByAnAggregate()
    {
        database.AssertSameRows(
            Trees.Over(
                Orders
                    .GroupBy(o => o.CustomerId)
                    .Select(g => new
                    {
                        g.Key,
                        Count = g.Count(),
                        Last = g.Max(o => o.TrackingId),
                    }),
                null,
                null,
                null,
                (x, w) =>
                    new
                    {
                        x.Key,
                        Least = w.Rows.Where(y => y.Count > 1).Min(y => (Guid?)y.Last),
                    }
            )
        );
    }

    [Fact]
    public void TakesTheRowOfAnExtreme()
    {
        database.AssertSameResult(
            Orders.Select(o => new { o.Id, Key = o.IsPaid ? (Guid?)o.TrackingId : null }),
            q => q.MinBy(o => o.Key)
        );
        database.AssertSameResult(
            Orders.Select(o => new { o.Id, o.TrackingId }),
            q => q.MaxBy(o => o.TrackingId)
        );
        database.AssertSameResult(
            Orders.Select(o => new
            {
                o.Id,
                o.CustomerId,
                o.TrackingId,
            }),
            q => q.MaxBy(o => new ValueTuple<int, Guid>(o.CustomerId, o.TrackingId))
        );
    }
}
