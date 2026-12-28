# Changelog

All notable changes to `Linq.Expressions.Translation.PostgreSql` are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0-preview.0.12.0] - 2026-12-28

### Added

- `PostgreSqlRegex`, a marker of PostgreSQL's regular expressions, whose dialect is not that of .NET's `Regex`: `RegexpLike(text, pattern)` is `text COLLATE "C" ~ pattern`, `RegexpSubstr(text, pattern[, subexpression])` the first match or one of its groups (`REGEXP_SUBSTR`, PostgreSQL 15 or later), NULL when there is none, and `RegexpReplace(text, pattern, replacement)` every match replaced (`REGEXP_REPLACE(..., 'g')`). The text is matched in the `"C"` collation, so that classes and case are ASCII whatever the locale of the database, and the text read is in the collation of the database again.
- `Min` and `Max` of `Guid` values, over a query, a group, a filter and the rows of a window, `MinBy` and `MaxBy` with a `Guid` key or a tuple key that has one, and `Max` / `Min` of an array of a few `Guid` values. They were refused as if PostgreSQL ordered uuids differently from .NET, which it does not: `Guid.CompareTo` compares the fields as unsigned numbers in the order they are written, and PostgreSQL the bytes in that order. PostgreSQL only has no `min(uuid)` and `max(uuid)` (`42883`), so the extreme is taken of the texts, whose lowercase hexadecimal digits are in the same order in the `"C"` collation: `CAST(MIN(CAST(x AS text) COLLATE "C") AS uuid)`. `MinBy` and `MaxBy` order by the uuid, and an array is `GREATEST` / `LEAST`.
- `Math.Round` of a `decimal` half to even to digits computed for each row (`Math.Round(x.Total, x.Digits)`), scaled by `POWER(CAST(10 AS numeric), digits)`, which is exact. It was refused with a message that named the expression of the digits, `The expression node 'Convert' is not supported`, for example, though no conversion was the reason; away from zero, computed digits were already translated. A `double` is still rounded to constant digits only, and the message says so.
- `PostgreSqlText`, the text functions of PostgreSQL that no .NET member computes. `Upper`, `Lower` and `Casefold` are the default case conversions and the full case folding of Unicode, without a language: `UPPER(text COLLATE "pg_unicode_fast") COLLATE "default"`, `LOWER(...)` and `CASEFOLD(...)`, from PostgreSQL 18 on. `RemoveCharacters(text, ranges)` removes ranges of characters, `REGEXP_REPLACE(text, '[\u0300-\u036f]', '', 'g')`. `Lpad`, `Rpad` and `SplitPart` are `LPAD`, `RPAD` and `SPLIT_PART`, which cut a text longer than the length and read a missing part as the empty text.
- `PadLeft` and `PadRight` are translated, as `LPAD(text, GREATEST(width, LENGTH(text)), fill)` and `RPAD(...)`, and `string.Concat(Enumerable.Repeat(value, count))` and `new string(character, count)` as `REPEAT(...)`. A negative width or count fails on the server, as .NET throws.
- `PostgreSqlTimeZone` marks `AT TIME ZONE` of a zone that a value names, a constant, a captured value or a column: `LocalTime(instant, zone)` is the local time of an instant (`instant AT TIME ZONE zone`), `Instant(local, zone)` the instant of a local time as PostgreSQL reads it (`local AT TIME ZONE zone`: the second of a repeated time, and a skipped one by the offset from before the change), and `FirstInstant(local, zone)` the first instant at which the clocks of the zone show the local time or a later one. The zone is a name of the IANA database; an abbreviation (`MSK`), an offset or a POSIX rule (`UTC+3`, which PostgreSQL puts west of UTC) fails the statement as an unknown name does, and so does a result outside the years 0001 to 9999. A null time or zone is `NULL`.
- `ElementAtOrDefault(position)` of a sorted group is translated, with a position computed from other aggregates of the group: `(ARRAY_AGG(value ORDER BY ...) FILTER (WHERE ...))[position + 1]`. A percentile is written with it, without `PERCENTILE_CONT`, which interpolates in double precision. `Order` and `OrderDescending` of a group are translated as `OrderBy` and `OrderByDescending` are.
- `GroupBy` over the values of a group and over an array column, which counts how often each value occurs: a subquery over `UNNEST(ARRAY_AGG(value) FILTER (WHERE ...))`, which reads no table again.
- `Order`, `OrderDescending`, `OrderBy` and `OrderByDescending` of the rows of a window's frame by the value read of them, with `ElementAtOrDefault(position)`: `(ARRAY_SORT(ARRAY_AGG(value) OVER (...)))[position + 1]`, which needs PostgreSQL 18 or later. `ToArray` of the rows of a frame is `ARRAY_AGG(value) OVER (...)`, and a `Select` after the `Over` that reads such an array reads it from a derived table.
- `PostgreSqlNumeric`: markers for functions of `numeric` that yield the exact value rounded once, half away from zero, to 28 significant digits, all of which a `decimal` holds: `Round`, `Divide`, `Sqrt` (of a value and of an exact quotient), `Exp`, `Ln`, `Log10`, `Log`, `Power`, `Sin`, `Cos`, `Tan`, `Asin`, `Acos`, `Atan` and `Atan2`. Nothing is computed in double precision; the statement fails rather than return a value whose last digit it cannot decide, one of more than 28 digits before its point, or one of an argument the function is not defined for. An operand is computed exactly and written once in the statement. PostgreSQL 13 or later.

### Fixed

- A decimal of more places than a `System.Decimal` holds can be read. A client reads no more digits than that, zeros included, and Npgsql threw `OverflowException` or `IndexOutOfRangeException` while it read the rows, which no refusal warned of: `Math.Round(x, 16)` of `12345678901234.56789012345678`, which `ROUND` pads with zeros to 30 digits, `x.A * x.B` of two `numeric(38, 20)` columns (40 places, `2.50…0` too), `Sum` of such products, `x * 0.1m` on every level of a recursion, `decimal.Parse` of a text of more digits, and `Lag` of a quotient multiplied. Where such a value leaves the statement, its zeros are trimmed (`SELECT TRIM_SCALE(ROUND(x, 2))`) or it is rounded to a `decimal` as a quotient is, which is what .NET computes; what the statement compares, groups, sorts and writes as a text is unchanged. A product by an integer, by a constant of nine places or fewer, and a sum or a difference of columns are written as before.
- A `DateTime` of no kind converted to a `DateTimeOffset` is an instant, `CAST(x AS timestamptz)`: a local time, as in .NET, in the time zone of the session. It was left a timestamp, so `((DateTimeOffset)x.At).UtcDateTime` was the local time itself and its `Hour` was shifted the other way (`5` for `10:30` in New York, whose UTC time is `15:30`), a projected one was no `timestamptz` to read as a `DateTimeOffset`, and two of them were compared and subtracted by their clocks across a change of daylight saving time. A comparison with another instant is still one of the timestamp itself, which an index on it serves.
- `Date` and `TimeOfDay` of a `DateTimeOffset` of no known offset, a column for example, are those the clocks of the session show: `DATE_TRUNC('day', CAST(x AS timestamp))`. The date was the instant of the midnight, `DATE_TRUNC('day', x)`, which a client reads as `05:00` UTC in New York, and the time of day was the time elapsed since it, `07:15:30` instead of `08:15:30` on the day daylight saving time starts.
- An aggregate over a group that reads only a row of a query around it is computed for the group: `MAX(t0."Id") FILTER (WHERE (t1."Id" IS NULL) IS NOT NULL)`, whose filter keeps every row and reads a column of the group's own. PostgreSQL computes an aggregate in the query whose columns it reads, so `g.Max(x => outer.Id)`, `g.Count(x => outer.Id > 1)`, or the values of a group grouped again, `g.Select(x => outer.Id).GroupBy(v => v)`, failed with a server error, or made the outer query a single row where nothing else read its rows. An aggregate that reads the outer row in a subquery only, `g.Max(x => ys.Count(y => y.Id < outer.Id))`, also over a query, is one of them. The occurrences of a constant, `g.Select(x => 1).GroupBy(v => v)`, are counted too, which was rejected.
- An aggregate of a group read for each of its elements, `g.Count(x => x.Value == g.Min(y => y.Value))`, is rejected with `NotSupportedException`: PostgreSQL nests no aggregate in another, and the statement failed on the server.
- `PostgreSqlTimeZone.FirstInstant` of a computed key of a group is translated for the elements of the group too, `g.Max(x => PostgreSqlTimeZone.FirstInstant(g.Key, zone))`, where it was an aggregate in an aggregate, a server error; and a function of `PostgreSqlNumeric` of the computed key of a group in a subquery that the selector of another group holds reads that key as one of its own query.
- `Max`, `Min`, `Sum` and `Average` with a selector over groups are translated, `orders.GroupBy(o => o.Status).Max(g => g.Count())` and the same over the values of a group grouped again, `g.Select(o => o.Status).GroupBy(v => v).Max(v => v.Count())`: they are the statement of `.Select(v => v.Count()).Max()`, and were rejected as reading groups that "have been paged".

## [0.1.0-preview.0.11.4] - 2026-12-21

### Fixed

- `Parse` with a copy of `CultureInfo.InvariantCulture` was translated as the invariant parse, because the provider was compared with `Equals`, which compares the name of a culture: `double.Parse("0.1", comma)` with a decimal separator of `,` is `1` in memory and was `0.1` translated, `int.Parse("-1", tilde)` with another negative sign throws there and returned a value, and `DateOnly.Parse("02/29/2024", dayFirst)` with another short date pattern throws there and returned the date. Only the invariant culture itself is read as the invariant one, and any other provider, a copy of it and `new CultureInfo("")` included, is rejected as the current-culture overloads are (#175).

## [0.1.0-preview.0.11.3] - 2026-12-17

### Added

- `DateTime.SpecifyKind(value, kind)` with a constant kind is translated: the value is the timestamp it is, of the kind given. A column given the kind `Utc` stays the column, so a comparison of it is `t0."TakenAt" = TIMESTAMP '...'`, which an index on the column serves, and it is read at the UTC offset (`t0."TakenAt" AT TIME ZONE 'UTC'`), with the kind `Utc`; given the kind `Unspecified`, a `Utc` value is read as its timestamp. The kind `Local` and a kind that is not a constant are rejected.

### Changed

- A nullable value equal to a constant that is not null is `=` where it filters rows (`WHERE t0."Priority" = 1`, also in `ON`, `HAVING`, `FILTER` and the test of a `CASE`), and `IS NOT DISTINCT FROM` only where it is read as a value: no index serves `IS NOT DISTINCT FROM`, and NULL is false there as in C#.
- A conditional that is null where a value is null and that value otherwise (`x == null ? null : x.Value`, also given a kind with `DateTime.SpecifyKind`) is the value: it was `CASE WHEN x IS NULL THEN NULL ELSE x END`, through which no index on `x` serves a comparison or a range.

### Fixed

- A conditional whose else branch is a group key that is itself a conditional was flattened into one `CASE`, so that the select list no longer held the key `GROUP BY` holds and PostgreSQL rejected the statement (`42803`). A key such as `o.PaidAt.Value.UtcDateTime`, read as an instant, was reduced to its column for the same reason. A computed key of `GROUP BY` is now never taken apart where it is read (#178).
- Groups of ordered rows come in the order of their first elements, read with `MIN` or `MAX` of the first key whatever its type, and PostgreSQL has neither for `boolean` or `uuid` (`42883`). A boolean key is now read with `BOOL_AND` / `BOOL_OR` and a Guid key from the array of the keys in their order (#179).
- `SELECT DISTINCT ON (...) FROM t` is not accepted by PostgreSQL (`42601`), so a query without columns that is `DISTINCT`, `DISTINCT ON` or a side of a set operation selects the constant `1`. This also fixes `Select(o => new { }).Distinct().Count()` and set operations in which only one side was distinct (#180).
- A lambda nested in another may declare the same `ParameterExpression`. Its binding replaced the outer one and was never taken back, so the outer row read afterwards took the alias of the subquery (`42P01`); the binding of the outer lambda is now restored, in the nested lambda, the collection of `SelectMany`, the level of a recursion and the check whether a lambda reads only its own rows. The last one gave wrong values without an error: `Sum` over a parameter that a nested lambda declares again became a window aggregate over every row (#181).
- An ordinal comparison (`string.CompareOrdinal`, `StringComparer.Ordinal`, `PostgreSqlCollation.C.Compare`) with an ordinal `Min`, `Max` or the extreme of an array (`LEAST`, `GREATEST`) on its right, or with `Encoding.UTF8.GetString`, failed with `42P21: collation mismatch between explicit collations "C" and "default"`: the right side kept the explicit collation of the database it is read back in, beside the explicit `"C"` of the left side. It is collated too, `'B' COLLATE "C" < MIN(t0."Number" COLLATE "C") COLLATE "default" COLLATE "C"`, and so is such a separator of `string.Join` beside the distinct values joined in an ordinal order (#182).
- An operation on constants that fails in the body of a lambda, `Select(o => 1m / 0m)` or `checked(long.MaxValue * 2L)` built into a tree, or `one / zero` of captured values, threw while the statement was written, though LINQ evaluates the body only for an element that reaches it: `Where(o => o.Id == 99).Select(o => one / zero).FirstOrDefault()` is the default when no order has that id. It is left to the database as in a branch, `(SELECT 1) / 0`, to fail when a row reaches it; an operation on constants that does not fail is still computed while the statement is written, and one on a captured object or sequence (`filter.Id` of a null `filter`) still throws its exception. A filter that holds such an operation is tested only for the rows the filters before it keep, `CASE WHEN t0."Id" = 99 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END`, also in a group, a join and a window, as `AND` promises no order and PostgreSQL tests a condition that reads no column before any row (#183).
- A `long` or `uint` constant within 32 bits, and a `ulong` one within 64, is written as an integer literal, which PostgreSQL takes for an `integer` (a `bigint`): where nothing beside it gave it its type, it was computed in 32 bits, so that `Orders.GroupBy(o => 100000L).Select(g => g.Key * g.Key)` failed with `integer out of range` (`100000 * 100000`), as did a constant column of a paged or distinct query, a constant read by `First`, `Min`, `Max` or a window function, a conditional of such constants, and `g.Key << 20` shifted 32 bits. A `double` constant is a `numeric` literal, exact where a double rounds, so that `x.K * 3.0 == 0.3` was true for `K = 0.1`. Such a constant is cast to its type there, `CAST(100000 AS bigint) * 100000`, `CAST(0.1 AS double precision) * 3`; beside a column that types it, as in `t0."Points" * 100000` or `t0."Points" > 100000`, it is written as before. `short`, `byte`, `decimal` and `float` constants are written as values of their types, or of wider ones, and are not changed (#184).
- A null constant read by another query was a `NULL` of no type, which PostgreSQL took for a text: read through an ordered `First` (`operator does not exist: text + bigint`), as a group key of an operation on null keys only (`operator is not unique: unknown - unknown`), as a column of a paged, distinct or lateral query, of a joined group, of a side of `Concat` or `EXCEPT` (`EXCEPT types text and integer cannot be matched`), or of a subquery an `IN` reads (`operator does not exist: integer = text`). It is written with the type of its expression there, `CAST(NULL AS integer)`, as are a null or text constant that is the first or last value of a group, a value of `string.Join` of distinct values or of a window function, which `ARRAY_AGG` and `LEAD` take their type from (`function array_agg(unknown) is not unique`, `could not determine polymorphic type`): `CAST('a' AS text)` (#177).

## [0.1.0-preview.0.11.2] - 2026-12-08

### Added

- `IndexOf(string, StringComparison.Ordinal)` and `LastIndexOf(string, StringComparison.Ordinal)` are translated: the ordinal search is exactly what `STRPOS` computes. Any other comparison is rejected as before.

### Changed

- The README says what the translation takes for granted: `IndexOf(string)`, `LastIndexOf(string)`, `StartsWith(string)` and `EndsWith(string)` compare code points, where .NET searches by the current culture without a `StringComparison`; `DateTime.Now` and `Today` are the time in the session's time zone, which stands for the local time zone of the client, read back with the kind `Unspecified`; and a `DateTime` compares with a `DateTimeOffset` through that zone.
- `Parse` of a number or a Boolean writes `CAST(REGEXP_REPLACE(text, '^(?!\s*[+-]?[0-9]+\s*$)', '?') AS bigint)` instead of `CAST(text AS bigint)`, `DateOnly.Parse` and `DateTime.Parse` choose their pattern with a `CASE`, the totals of a `TimeSpan` are `CAST(EXTRACT(EPOCH FROM d) * 10000000 AS double precision) / <ticks of the unit>`, and `TimeSpan.FromTicks` and `AddTicks` of a computed count are whole hours plus microseconds; see the fixes below.

### Fixed

- The arithmetic of `uint` and `ulong` wraps around as C# does. A `uint` is a `bigint` and a `ulong` a `numeric(20)`, and `u - 1`, `u + 1`, `u * 2`, `~u` and `u << 1` were written on the column as it is: `-1` for `0u - 1` (which no client reads as a `uint`, and `Where(x => x.Unsigned - 1 > 5)` missed the row), `4294967296` for `uint.MaxValue + 1`, a negative `~u`, a 33rd bit. They are taken back into the bits of the type (`(u - 1) & 4294967295`, `4294967295 - u`, `MOD(h + 1, 18446744073709551616)`), and in a `checked` context fail on the server where C# throws `OverflowException`.
- `x.Huge / 2` of a `ulong` is `DIV(h, 2)`: it was `numeric / 2`, which kept the fraction (`3.5` for `7`, read as `4`).
- `&`, `|`, `^`, `~`, `>>` and `<<` of a `ulong` are computed, on the `bigint` of the same bits or with `DIV`: they were written for the `numeric` column, which has none of them (`operator does not exist: numeric & integer`). The count of a `ulong` shift is masked with 63, not with 31.
- `Math.Min` of floating-point numbers is NaN when one of them is (`-GREATEST(-a, -b)`; `LEAST` ignored the NaN), and `Math.Max` and `Math.Min` take `0` for greater than `-0` (`GREATEST` and `LEAST` returned the first of the two).
- `Math.Clamp` between inverted bounds fails on the server, as .NET throws `ArgumentException`: `LEAST(GREATEST(value, min), max)` returned `max`. A floating-point `Clamp` keeps a NaN and is not confined by a NaN bound.
- `Equals` of values of two types (`x.Big.Equals((object)x.Number)`, `object.Equals(x.Big, x.Number)`, `object.Equals(x.Number, x.Flag)`) is false, and true for two nulls: it was `=`, true for equal numbers of two types, or failed (`operator does not exist: integer = boolean`).
- A `Guid.NewGuid()` of a projection read by a later operator is created once: the projection becomes a derived table. It was copied into its readers, so that `x.Item2 == x.Item2` was `GEN_RANDOM_UUID() = GEN_RANDOM_UUID()`, false for every row.
- `(decimal)x` of a `double` or a `float` under .NET 11 is the decimal nearest to the exact value, as the runtime converts it (`0.1000000000000000055511151231` for `0.1`); it was `CAST(x AS numeric)`, the 15 significant digits earlier runtimes give. NaN and the infinities fail the statement there, as they throw.
- `Trim`, `TrimStart` and `TrimEnd` of a null array of characters remove white space, and `Replace` by null (a constant or a nullable value) removes the text: they were `BTRIM(text, NULL)` and `REPLACE(text, 'a', NULL)`, NULL.
- `Encoding.UTF8.GetBytes(text).Length`, and the `Length` of any `byte[]`, is `OCTET_LENGTH(...)`: it was `CARDINALITY(...)`, which takes no `bytea`.
- A malformed format of `string.Format` (`"{0}}"`, `"}{0}"`, `"{1}"` with one argument, `"{0"`) throws the `FormatException` .NET throws: the first two were translated, the others threw `ArgumentOutOfRangeException`.
- `Parse` of a number or a Boolean fails on the spellings only PostgreSQL reads (`0x1A`, `0b11`, `0o17`, `1_000`, `1e3` as a `decimal`, `inf`, `t`, `yes`, `on`, `1`), as .NET throws `FormatException`, and `DateOnly.Parse` and `DateTime.Parse` read a date that starts with its year, as ISO 8601 writes it (`2024-02-29`, `2024-02-29T10:30:00`), which failed.
- A `TimeSpan` divided by a `TimeSpan` is the quotient of their ticks: it was `interval / interval`, an operator PostgreSQL does not have.
- `TotalDays`, `TotalHours`, `TotalMinutes`, `TotalSeconds` and `TotalMilliseconds` divide the ticks as double precision numbers, as .NET does: divided in `numeric` and converted once, `TotalMinutes` differed in the last digit.
- `TimeSpan.FromTicks` and `AddTicks` of a computed count are exact for any count: `(ticks / 10) * INTERVAL '1 microsecond'` is a product with a double precision, inexact above 2^53 microseconds, and the durations of `long.MaxValue` and `long.MinValue` ticks came back with the opposite sign.
- The parts of a `DateTimeOffset` computed from a constant or from `DateTimeOffset.UtcNow` (`shifted.AddHours(x.Small).Hour`) are read at the offset of the constant, `... AT TIME ZONE INTERVAL '+05:00'`: they were read in the session's time zone.

## [0.1.0-preview.0.11.1] - 2026-12-08

### Fixed

- An aggregate over the rows a projection reads is a window aggregate only in the projection itself. Written in a lambda of a subquery, of an aggregate of a group, of the group of a `GroupJoin` or of another aggregate of the same rows, or in a separator of `string.Join`, it was a window function where PostgreSQL allows none, and the statement failed (`window functions are not allowed in WHERE`, `aggregate function calls cannot contain window function calls`), or one over the rows of the subquery, a wrong value without an error: `orders.Select(o => customers.Select(c => c.Id).MinBy(id => Math.Abs(id - orders.Count())))` counted the customers. It is now a scalar subquery there: `orders.Select(o => customers.Count(c => c.Id > orders.Count()))`, `orders.Select(o => orders.Count(x => x.Id > orders.Count() / 2))` (`COUNT(*) FILTER (WHERE t0."Id" > ((SELECT CAST(COUNT(*) AS integer) FROM "Order" AS t1) / 2)) OVER ()`), `g.Sum(x => orders.GroupBy(o => o.CustomerId).Count())`, also in the selector of `PostgreSqlWindows.Over`.
- The right operand of `&&` or `||` that failed to evaluate (0.1.0-preview.0.6.2) is not computed for a row that does not reach it wherever the condition stands. It was written as an operand of `AND` or `OR`, for which PostgreSQL promises no order: it reads the conjuncts of a `WHERE`, a `HAVING` and a join apart, those of `NOT (a OR b)` too, and one that reads no column of its query before any row, so `orders.Where(o => o.Id < 0 && one / zero > 0)` with `zero == 0` failed with `division by zero` though no order has a negative id, also in the predicate of `Count`, `Any`, `All` and `First` and in a correlated subquery. The operand is now the branch of a `CASE`, which is evaluated in order: `WHERE CASE WHEN t0."Id" < 0 THEN ((SELECT 1) / 0) > 0 ELSE FALSE END`, and `CASE WHEN ... THEN TRUE ELSE ... END` for `||`. A connective whose right operand evaluated is written as before.
- A constant array of arrays of different lengths, or with a null one, is rejected with `NotSupportedException`: it was written as `ARRAY[ARRAY[1, 2], ARRAY[3]]`, which PostgreSQL refuses (`multidimensional arrays must have array expressions with matching dimensions`), as the rows of its arrays are of one length. An array of two or more dimensions (`int[,]`) is written row by row, `ARRAY[ARRAY[1, 2, 3], ARRAY[4, 5, 6]]`, where its elements were written in one row, an array of other dimensions; and an array with no element in one of its dimensions (`new int[2][]` of empty arrays, `new int[2, 0]`) is the empty array, `'{}'`, where `ARRAY[ARRAY[], ARRAY[]]` had no type.

## [0.1.0-preview.0.11.0] - 2026-11-29

### Added

- `PostgreSqlCollation.C`, a marker for PostgreSQL's `"C"` collation, the order of code points, which no .NET comparer names since `StringComparer.Ordinal` is the order of UTF-16 code units (0.1.0-preview.0.10.1): a character above U+FFFF comes after U+E000..U+FFFF there and before them in UTF-16. It is an `IComparer<string?>`, accepted wherever `StringComparer.Ordinal` is (`OrderBy`, `ThenBy` and their descending forms, `Order`, `Min`, `Max`, `MinBy`, `MaxBy`, the order of a window, of the elements of a group and of `string.Join`, `Max` and `Min` of an array) and written as the collation alone, without the key of the ordinal order and its `REGEXP_REPLACE`: `ORDER BY t0."Name" COLLATE "C"`, `MAX(t0."Number" COLLATE "C") COLLATE "default"`. `PostgreSqlCollation.C.Compare(a, b)` compared with `0` is the comparison in that collation, a null below every string, as `string.CompareOrdinal(a, b)` is in its order: `(t0."Email" IS NULL) OR (t0."Email" COLLATE "C" < 'C')`. Unlike the other markers it is a comparer of its own, which orders by code points when called, so a tree that holds it runs in memory too.
- The tests of the repository run as a Native AOT executable on every pull request (`Tests/Linq.Expressions.Translation.PostgreSql.AotTests`, the `Native AOT` workflow), so that what the package claims with `IsAotCompatible` is what a Native AOT application gets.

### Changed

- The README documents what a trimmed or Native AOT application has to keep, with the failure each one causes and how to keep it: the public properties of the queried types (a property no expression tree reads loses its column silently, `SELECT  FROM "Invoice" AS t0` when none is read), the operators of `decimal` (a lambda with `o.Total > 100m` fails while it is built, `The binary operator GreaterThan is not defined for the types 'System.Decimal' and 'System.Decimal'`) and the type of an array of a tuple or another generic struct written inside a lambda (`... is missing native code or metadata`). It also lists the warnings that need nothing: anonymous types and object initializers in a lambda, `AsQueryable()` and marker calls built by hand.

### Fixed

- A `decimal` quotient is written with its operands once. Its rounding to the places of a `System.Decimal` reads it twice, and it was written twice, so a quotient of a quotient doubled the statement at every level: 257 characters for one division, 155,601 for ten, and `OutOfMemoryException` for thirty. A quotient of the values of a row is now named in a one-row subquery, `(SELECT TRIM_SCALE(ROUND(v.q, 29 - LENGTH(CAST(TRUNC(ABS(v.q) / 0.79228162514264337593543950335) AS text)))) FROM (SELECT ROUND(a, 30) / b AS q OFFSET 0) AS v)`, and a level adds 167 characters. The subquery is closed with `OFFSET 0`: PostgreSQL pulls a subquery without `FROM` up into the one around it and puts its expression in the place of both `v.q`, so without it a quotient of a quotient was written once and planned twice at every level, 2^n − 1 plans for n divisions, 1.6 s of planning for sixteen and the backend killed for want of memory at eighteen, which restarts the server under every other session. With it thirty levels are planned in 2 ms. A subquery cannot name an aggregate, a window function or a computed key of `GROUP BY`, so `Average` and a quotient that holds one of those are written twice, as before.
- A sum, a difference or a product of a `decimal` quotient or average, and `Sum` of such values, can be read again. A quotient has the places of a `System.Decimal` since 0.1.0-preview.0.10.1, so the exact `numeric` computed from one had more places or digits than a `decimal` holds, and Npgsql failed to read it with `OverflowException`: `a / b * 1.5m` (`0.49999999999999999999999999995` for 1 / 3), `a / b + 100m`, `g.Sum(x => x.A / x.B * 100m)`, `g.Max(x => x.A / x.B) + 10m`. They are now rounded to a `decimal` as the quotient is, which is what .NET computes (`0.5`, `100.33333333333333333333333333`), also when the quotient is read through a negation, a remainder, a conditional, `??`, `Math.Abs`, `Math.Max`, `Math.Min`, `Min`, `Max`, the first value of a group, a derived table, a set operation or a subquery. A tie is rounded away from zero, where .NET rounds it to even. A quotient that was rounded, truncated or converted, and arithmetic on other decimals, are exact as before: a product of more than 28 places that no quotient is part of (`x * x` over `0.111111111111111`) still cannot be read.

## [0.1.0-preview.0.10.2] - 2026-11-28

### Fixed

- A null constant where nothing beside it types the `NULL` is written with the type of its expression (`CAST(NULL AS bigint)`): the argument of `Sum`, `Average`, `Min` and `Max` (also of a group, a subquery and a window), the value of `FirstValue`, `LastValue`, `Lag` and `Lead`, the operand of a negation, a conditional whose branches are all null and the `Value` of a null captured nullable read in a branch that may not be reached. PostgreSQL took the untyped `NULL` for a text or found no function for it (`function sum(unknown) is not unique`, `operator does not exist: text >= integer`). A `NULL` beside a value that types it is written as before.
- A `RANGE` frame whose offset is past a `bigint` over a `bigint` key orders the key as a `numeric` (`ORDER BY CAST(key AS numeric)`), which takes the offset as it is, instead of cutting the offset to the largest `bigint`: PostgreSQL adds the offset to the key of each row, and two `bigint` keys are up to 2^64 - 1 apart, so the frames of the keys it overflowed missed rows. Over a `ulong` key, a `numeric`, the offset is no longer cut either; over a narrower integer the largest `bigint` still reaches every key.
- `PostgreSqlFrame.RangeMonths` with 3587870 months or more, which no timestamp can be moved by (`int.MinValue` and `int.MaxValue` among them), is `INTERVAL 'infinity'` over a `DateTime`, `DateTimeOffset` or `DateOnly` key, which reaches every key on its side and no row whose key is NULL, where the statement failed with `timestamp out of range` over any row. It needs PostgreSQL 17 or later. `TextValue` and the frames over a `TimeOnly` or `TimeSpan` key are unchanged.

## [0.1.0-preview.0.10.0] - 2026-11-25

### Added

- PostgreSQL markers for what LINQ cannot express, in the style of `EF.Functions`: named after PostgreSQL, with PostgreSQL's semantics, existing only in expression trees and throwing `NotSupportedException` when called; the evaluator never evaluates one.
- `PostgreSqlWindows.Over(source, partitionBy, orderBy, frame, (row, window) => ...)`: one result per row of the source, in its order, with every window function of the selector `OVER (PARTITION BY ... ORDER BY ... frame)`. The window functions are `RowNumber`, `Rank`, `DenseRank`, `PercentRank`, `CumeDist`, `Ntile(buckets)`, `Lag` / `Lead(value, offset, default)` (a `null` default is PostgreSQL's own, `LAG(value, offset)`), `FirstValue` and `LastValue`; LINQ's `Count`, `LongCount`, `Sum`, `Average`, `Min`, `Max`, `Any` and `All` over `PostgreSqlWindow<TSource>.Rows`, the rows of the frame (after `Where`, as `FILTER (WHERE ...)`, and `Select`), are window aggregates with .NET's semantics. A paged, distinct or windowed source is wrapped into a derived table, and so is the result for a filter, a grouping, a join or an aggregate; a window may also be over the groups of the same `SELECT`.
- `PostgreSqlFrame`, a frame clause as a value (`TextValue`): `Rows(start, end)`, `Range(decimal? start, decimal? end)`, `Range(TimeSpan? start, TimeSpan? end)` (in seconds) and `RangeMonths(start, end)`, each bound an offset from the current row (negative `PRECEDING`, positive `FOLLOWING`, `0` `CURRENT ROW`, `null` `UNBOUNDED`).
- `PostgreSqlRecursion.WithRecursive(seed, level => step[, maxDepth])`: `WITH RECURSIVE r AS (seed UNION ALL step) SELECT ... FROM r` as a derived table, the step's columns matched to the seed's by name and its constants typed; PostgreSQL's rules for the recursive term are checked when translating. With `maxDepth`, a row deeper than it fails the statement (`invalid input syntax for type bigint: "WITH RECURSIVE: a row deeper than the maximum depth of n"`) whatever the query around it reads, instead of being cut off.
- In-memory sequences of scalars and of tuples of scalars (`ValueTuple` or `Tuple`) are `VALUES` lists wherever a source is read: a root of two or more elements, the inner sequence of `Join`, `GroupJoin` and `SelectMany`, the second sequence of `Concat`, `Union`, `Intersect` and `Except`, and a subquery. `SelectMany` from the one-element root to such a sequence is that sequence. The first row writes the type of each column, so a `long`, a whole `decimal` and a column of `NULL`s keep their .NET types.
- Dates and times built from their parts: `new DateOnly(...)`, `new TimeOnly(...)` and `new DateTime(...)` are `MAKE_DATE`, `MAKE_TIME` and `MAKE_TIMESTAMP`; `new TimeOnly(ticks)`, `new DateTime(date, time[, kind])`, `DateOnly.ToDateTime` and `DateOnly.FromDayNumber` are translated too. Each fails on the server wherever .NET throws (a year outside 1..9999, an hour of 24, a second of 60, a fraction above 999, ticks of a day or more, a day number past 9999-12-31).
- `string.Join` of strings over an array, an array column, a group, a subquery or a `GroupJoin` group (`STRING_AGG` in the sequence's order, a null separator or value joined as the empty string, as in .NET).
- `First`, `FirstOrDefault`, `Last` and `LastOrDefault` of a value of a group sorted with `OrderBy` / `ThenBy` (also with `StringComparer.Ordinal`).
- `Min` and `Max` of strings with `StringComparer.Ordinal` (`COLLATE "C"`), and `Max` / `Min` of an array of a few values (`Enumerable` or `MemoryExtensions`) as `GREATEST` / `LEAST` for the types PostgreSQL orders as .NET does. Arrays of `double`, `float`, `Guid` and `char`, and strings without `StringComparer.Ordinal`, stay refused.
- `string.Normalize(NormalizationForm)` is `NORMALIZE(..., NFC|NFD|NFKC|NFKD)`. PostgreSQL 18 follows Unicode 16.0 and .NET the host's ICU, so the two can differ only on characters added in Unicode 16.0.

## [0.1.0-preview.0.9.0] - 2026-11-11

### Added

- Support for `net11.0`: the package now targets `net8.0`, `net9.0`, `net10.0` and `net11.0`.

## [0.1.0-preview.0.8.0] - 2026-11-09

### Added

- A `byte[]` property maps to a `bytea` column and a `byte[]` constant is a hexadecimal `BYTEA` literal; `Encoding.UTF8.GetString(bytes)` is `CONVERT_FROM(bytes, 'UTF8')` and `Encoding.UTF8.GetBytes(text)` is `CONVERT_TO(text, 'UTF8')`, so the text operations compose over the text a `bytea` holds. That text is read with the collation of the database, as a text column is. Other encodings and the partial overloads are rejected with `NotSupportedException`.

### Fixed

- The order of the rows is the order LINQ to Objects yields. A later `OrderBy` sorts stably: the keys of an earlier ordering follow every key of the later one, its `ThenBy` included, where they used to come between them. `Distinct` yields the first occurrence of each value in the order of the source (`DISTINCT ON` where a hidden key orders the values), `GroupBy` yields the groups in the order of their first elements, and `Concat` yields the first sequence in its order and then the second in its. `Union`, `Intersect` and `Except` still drop the order.
- `Parse` with a `NumberStyles` a decimal cast cannot honour (a hexadecimal or binary style, or one lacking the sign or the white space of `NumberStyles.Integer`) is rejected with `NotSupportedException` instead of being rendered as the decimal cast, which read another number or accepted a text the style rejects.
- `DateTime.Parse` honours `DateTimeStyles`: with `AssumeUniversal` and `AdjustToUniversal` the text is the instant it says in UTC, read with the kind `Utc`; `AssumeUniversal` alone and `AssumeLocal`, which need the client's time zone, are rejected; without either the text is read as before.

## [0.1.0-preview.0.7.1] - 2026-11-02

### Fixed

- A one-row root of aggregates (a constant one-element sequence projected onto aggregates over tables) joined on either side of `SelectMany`, `Join` or `GroupJoin` is a derived table, which puts the totals next to every row, instead of a statement that joins a `SELECT` without `FROM`: `customers.SelectMany(c => totals, (c, t) => new { c.Name, t.Orders })` is `FROM "Customer" AS t0 CROSS JOIN (SELECT (...) AS "Orders") AS t2`.
- A paged inner source of `SelectMany` that does not read the outer element is joined as a plain derived table; `JOIN LATERAL` is kept for one that does.

## [0.1.0-preview.0.7.0] - 2026-10-28

### Added

- An aggregate (`Count`, `LongCount`, `Sum`, `Average`, `Min`, `Max`, `Any`, `All`) in the projection of a query over the rows that projection reads — the same query, in any order, below any `Where` and `Select` of the aggregate's own — is a window aggregate over all of them, `COUNT(*) OVER ()`, `COALESCE(SUM(...) FILTER (WHERE ...) OVER (), 0)`, ..., computed in the pass that reads the rows, instead of a scalar subquery that reads the sources (and runs their joins) again: `orders.Select(o => new { o.Id, Share = o.Total / orders.Sum(x => x.Total) })` is `SELECT t0."Id", t0."Total" / COALESCE(SUM(t0."Total") OVER (), 0) AS "Share" FROM "Order" AS t0`. The rows have to be the rows the projection reads (not once they are paged or made distinct) and the aggregate's lambdas must read nothing but their own element; anything else stays a scalar subquery. A projection holding a window is extended only by a projection, an order, paging or `Distinct`, which SQL allows beside one; a filter, grouping, join or aggregate over it wraps it into a derived table.

### Changed

- A nullable value read as its value, `Nullable<T>.Value` or a cast `(T)nullable`, is never NULL where the C# evaluates (it would throw), so it is non-nullable to the translation: it compares and joins with `=` instead of `IS NOT DISTINCT FROM`, also as a member of a composite key, which lets PostgreSQL hash the join, and a left join of such a value reads NULL for an unmatched row as before.

## [0.1.0-preview.0.6.3] - 2026-10-28

### Changed

- `DateOnly.Parse` and `DateTime.Parse` with the invariant culture are `TO_DATE(..., 'MM/DD/YYYY')` and `TO_TIMESTAMP('+00 ' || ..., 'TZH MM/DD/YYYY HH24:MI:SS') AT TIME ZONE 'UTC'` instead of a cast of the text rewritten by `REGEXP_REPLACE`, which ran the regular expression for every value read (about twenty times the cost of the cast, so that a date range join over a few thousand rows a side took minutes instead of seconds). They still read the invariant short date month first whatever the server's `DateStyle`: a month and a day of one or two digits, a four-digit year, any single separator, leading spaces and a 24-hour time that may be missing or lack its seconds. ISO 8601 and a month name, which were left to the server's `DateStyle`, now fail on the server, and a two-digit year is the year itself. The text is read at a fixed `+00` offset and taken back as UTC, which keeps a `DateTime` as written even in a daylight-saving gap of the session's time zone.

## [0.1.0-preview.0.6.2] - 2026-10-28

### Fixed

- An operand that throws when it is evaluated (a division by a captured zero, ...) in a branch of a conditional or on the right of `??`, `&&` or `||` no longer fails the translation, as LINQ to Objects evaluates it only for a row that reaches it: the failing operation is deferred with a scalar subquery, so that PostgreSQL neither folds it while planning the statement nor computes it for a row that does not reach it. Elsewhere the exception still propagates.
- `DateOnly.Parse` and `DateTime.Parse` with the invariant culture read a numeric date month first (`'01/02/2024'` is the second of January), as the invariant culture does, whatever the server's `DateStyle`: the date is rewritten as ISO 8601 before the cast, instead of being read day first on a DMY server.

## [0.1.0-preview.0.6.1] - 2026-10-28

### Fixed

- A left-joined source (`GroupJoin` or a correlated `SelectMany` with `DefaultIfEmpty()`) that projects anything other than its own columns (a `COALESCE`, a constant, a column of the outer element, ...) is joined as a derived table, so that an unmatched row reads `NULL` for it, as the default element is in LINQ to Objects, instead of evaluating it on the `NULL`s of the missing row or failing the statement.
- A constant column of `Concat`/`Union`/`Intersect`/`Except` is nullable when the column of the other side is, so that a comparison with it uses `IS DISTINCT FROM` and keeps the rows C# keeps.
- A left-joined element of a value type (`Select(o => o.Quantity).DefaultIfEmpty()`, a value tuple) is its default for an outer row without a match (`COALESCE(..., 0)`, member by member down to a reference or nullable member, which stays `NULL`), as `DefaultIfEmpty()` yields it, instead of `NULL`.
- A left-joined projection compared with `null` tests a column that is never `NULL` in a match, or every column when there is none, instead of being rejected; a projection that is not left-joined compares as never null.
- The explicit default of `DefaultIfEmpty(value)` under `SelectMany` is `COALESCE(..., value)` for a single value that is never `NULL` in a matching row, instead of being ignored; a nullable value or a projection is rejected, as `NULL` cannot be told from the absence of a row.

## [0.1.0-preview.0.6.0] - 2026-10-28

### Added

- Translation of `MinBy` and `MaxBy` as the first row in the order of the key (`NULLS LAST`, so that elements with a null key are skipped unless every key is null) and then of the source, so that ties resolve as in .NET; `StringComparer.Ordinal` is accepted as `COLLATE "C"`, and a `Guid` key is rejected like `Min`/`Max` of `Guid`.
- Translation of `IntersectBy` and `ExceptBy` as a filter on the membership of the key in the second sequence, a subquery or an in-memory collection of keys, with the null semantics of `Contains`, keeping one element per key with `DISTINCT ON` as `DistinctBy` does.
- Translation of `UnionBy` as `DISTINCT ON (keys)` over both sides combined with `UNION ALL`, each marked with its side, so that the element of the first sequence is the one kept; the result has no order, like `Union`.

## [0.1.0-preview.0.5.1] - 2026-10-27

### Fixed

- `Join` and `GroupJoin` keys compare with `=`, so null keys never match, as in LINQ to Objects; the members of a composite key (an anonymous type or a tuple) still match with `IS NOT DISTINCT FROM` when both are nullable.
- `Contains` on an array column (`= ANY (...)`) of a non-null item is `COALESCE(..., FALSE)` as a value or under `NOT`, as an array may hold `NULL` elements.
- A `Utc` `DateTime` constant renders as a `TIMESTAMP` instead of a `TIMESTAMPTZ`, as C# compares `DateTime` values by their ticks whatever their kind; it becomes a `TIMESTAMPTZ` only once converted to a `DateTimeOffset`.

### Changed

- String lengths and positions are documented to count code points, as PostgreSQL does, not UTF-16 code units.

## [0.1.0-preview.0.5.0] - 2026-10-27

### Added

- Translation of `Parse` of `bool` and `Guid`, and of numbers, `DateOnly`, `TimeOnly` and `DateTime` with `CultureInfo.InvariantCulture` (plus constant `NumberStyles`/`DateTimeStyles`), as a `CAST` from text. The text has to be in PostgreSQL's input syntax; the current-culture overloads are still rejected.
- Ordinal string comparison: `string.CompareOrdinal(a, b)` compared with `0` is translated as a comparison under `COLLATE "C"`, ranking a null string below every other as .NET does, and the ordering operators accept `StringComparer.Ordinal` (`ORDER BY ... COLLATE "C"`).
- Translation of `DistinctBy` as `SELECT DISTINCT ON (keys)`, keeping a source order that does not start with the keys (for example the latest order per user).
- Tick-based date and time arithmetic: `DateTime.Ticks`, `TimeOnly.Ticks`, `TimeSpan.FromTicks`, `AddTicks` and `new DateTime(ticks[, kind])` of a computed count, in microseconds, the finest unit PostgreSQL keeps.
- A `Where` on the matches of a `GroupJoin` before `DefaultIfEmpty()`, possibly chained, becomes part of the `LEFT JOIN` condition, so unmatched rows are kept.
- Constant tuples (`default(ValueTuple<int?, string?>)` or a captured one) are projected member by member as literals.
- One row of aggregates over tables: a constant one-element sequence as the root (`new[] { 0 }.AsQueryable().Select(_ => new { Orders = orders.Count(), ... })`) is translated as a `SELECT` of scalar subqueries without `FROM`.

## [0.1.0-preview.0.4.0] - 2026-10-26

### Added

- Translation of `Math.Round` (and `decimal.Round`/`double.Round`) half to even, .NET's default, of decimals and doubles, with or without digits, and of `Math.Round` of doubles away from zero. The half-way case is decided explicitly, as PostgreSQL rounds a numeric half away from zero and a double by the platform's rule.

## [0.1.0-preview.0.3.0] - 2026-10-25

### Added

- Translation of `Order()`/`OrderDescending()`, which sort the elements themselves, and of `Any()` on an array column (`CARDINALITY(...) > 0`).
- Translation of the fields and totals of a `TimeSpan` (`Days`, `Hours`, `Minutes`, `Seconds`, `Milliseconds`, `Total...` and `Ticks`).
- Conversion of a `DateTime` to a `DateTimeOffset`, so comparisons such as `o.PaidAt > o.CreatedAt` or `DateTimeOffset.UtcNow > o.CreatedAt` are translated instead of rejected.
- Translation of `DateTime.Today` as the start of the local day, like `DateTime.Now.Date`.
- A left-joined entity can be compared with `null` (`x.o == null`, `g.Count(x => x.o != null)`); it is null only where the left join found no row.

### Changed

- Only properties with a public getter and no index parameters are mapped to columns; indexers and write-only properties are no longer selected.
- A reference property without nullable annotations (`#nullable disable`) is treated as nullable, so comparisons, ordering and concatenation keep its `NULL` rows as C# does.

### Fixed

- Nullability is derived from conditional branches, scalar subqueries and `MIN`/`MAX` of reference types, both sides of `Concat`/`Union`/`Intersect`/`Except` and computed columns of a left-joined source, instead of from the CLR type alone.
- A negated comparison with a nullable correlated operand (`m.Id != e.ManagerId`) uses `IS DISTINCT FROM` and keeps the rows C# keeps.
- `Contains` matches a null item with a null element of a subquery or array column, and `Join`/`GroupJoin` match two null keys, as in C#.
- `All` and `OfType` on a grouped query restrict it in `HAVING` instead of putting aggregates into `WHERE`; `OfType` drops nulls from a nullable sequence and checks the entity's table type, and `Cast` to an entity type the table is not assignable to is rejected.
- `Min`/`Max` of booleans use `BOOL_AND`/`BOOL_OR` instead of `MIN`/`MAX`, which PostgreSQL lacks; `Min`/`Max` of `Guid` are rejected, as uuids order differently in .NET.
- `Distinct().Count()` of a nullable value on a group counts `NULL` as one of the distinct values.
- `Select` after `Distinct` over group elements is rejected instead of applying `DISTINCT` to the projected value.
- `ElementAtOrDefault` with a negative index yields no row instead of the first one.
- A paged query wrapped into a derived table keeps ordering by keys that are not selected, so `First`, `Last`, `Reverse` and `TakeLast` after it respect the original order.
- A grouping that is paged, made distinct or combined keeps its key selectable and its result rejected, instead of silently selecting the keys or failing on `g.Key`.
- A constructed object of constants in a projection (`new CustomerSummary(1, "a")`) is projected member by member instead of being rejected.
- A lifted exclusive-or of booleans (`o.IsGift ^ o.IsPaid`) stays `NULL` when an operand is, instead of being coalesced to `FALSE`.
- `Trim`, `TrimStart` and `TrimEnd` remove every white-space character, not only spaces, and invisible characters in string literals are written as `\u` escapes instead of invalid byte escapes.

## [0.1.0-preview.0.2.1] - 2026-10-22

### Changed

- Captured closure fields are read by reflection instead of compiling a delegate for each one.

### Fixed

- `Distinct()` before `Sum` or `Average` on a group is `SUM(DISTINCT ...)`/`AVG(DISTINCT ...)` instead of being ignored; `Sum`/`Average` with a selector over distinct group elements is rejected.
- A comparison nested in another comparison keeps its `COALESCE(..., FALSE)`, and a lifted comparison is not treated as a nullable ordering key or equality operand, matching its `bool` type in C#.
- A non-terminal query (`Where`, `Select`, ...) used as a value is rejected instead of being translated as `First()`; a subquery selecting an entity or a projection is rejected instead of rendering a multi-column scalar subquery.
- `float.NaN` and infinities render as `CAST('...' AS real)`, and an empty array constant renders as `'{}'` instead of the untyped `ARRAY[]`.
- `as` casts are rejected instead of rendering as negation, conversions to non-numeric types, `[NotMapped]` members, entities or projections in scalar positions and expressions that are not queries throw `NotSupportedException` instead of `InvalidCastException`, `KeyNotFoundException` or `NullReferenceException`, and a `null` expression throws `ArgumentNullException`.

## [0.1.0-preview.0.2.0] - 2026-10-16

### Added

- Translation of `TakeLast` (a reversed `LIMIT` in a derived table) and `SkipLast` (`LIMIT` by a row-count subquery).
- Translation of `DefaultIfEmpty()` before `Count`/`LongCount`, `Sum`, `Average`, `Min`, `Max` and `Any`, substituting the default for an empty sequence.
- Translation of `Abs`, `Min`, `Max` and `Clamp` on `int`, `long`, `decimal` and `double`, `Math.Clamp`, `Math.BigMul`, `double.IsNaN`/`IsInfinity`/`IsFinite`, and checked subtraction and multiplication.
- Translation of `string.IndexOf` with a start index and count, `LastIndexOf`, `IndexOfAny`, `Remove`, trimming of several characters, and `Contains`/`StartsWith`/`EndsWith` with `StringComparison.Ordinal`.
- Translation of `Millisecond`/`Microsecond`, `AddMilliseconds`, `AddTicks` (whole microseconds), `Add(TimeSpan)`, `DateTime.TimeOfDay`, `DateTimeOffset.Date`/`UtcDateTime`/`Now`, `DateOnly.DayNumber` and `TimeOnly.FromDateTime`.
- `Any()` without a predicate on a group.
- Translation of `string.Format` and interpolated strings, `string.Concat` of an array, `Any(x => x == value)` on collections and array columns, and `Count()`/`LongCount()` of an array column.
- `Where`, `Select`, ordering, `Distinct` and paging on a `GroupJoin` group before an aggregate.

### Changed

- The package is marked `IsAotCompatible`. `TextValue` is annotated `[RequiresUnreferencedCode]`, as columns are read from the public properties of the queried element types, which trimming removes unless they are preserved.
- `ToString()` describes the expression instead of translating it.
- Package validation compares the public API with the `0.1.0-preview.0.1.0` package.

### Fixed

- Columns are ordered without `MetadataToken`, which Native AOT does not provide; inherited properties still come before declared ones.
- `FirstOrDefault`, `SingleOrDefault`, `LastOrDefault` and `ElementAtOrDefault` of a non-nullable value inside a lambda substitute the type's default instead of `NULL` when no row matches.
- `Any`/`All` on a filtered group are `FALSE`/`TRUE` instead of `NULL` when no row matches the filter.
- Chained `Where` calls on a group combine their predicates instead of keeping only the last one.
- `Cast` to another numeric type converts the values, and `OfType` of an incompatible type returns no rows instead of every row.
- `DateOnly.AddMonths`/`AddYears` return a `date`, and shift counts are masked to the operand width as in C#.
- Struct initializers such as `new ValueTuple<int, string> { Item1 = ..., Item2 = ... }` are translated instead of throwing `NullReferenceException`. Members of constructor projections (`new ValueTuple<,>(...)`, `new Tuple<,>(...)`) resolve to the argument whose name matches ignoring case, an initializer replaces the constructor argument it sets, and an unmatched member throws `NotSupportedException` instead of `KeyNotFoundException`.
- Nested prefix operators (`-(-x)`, `~~x`) are parenthesized instead of rendering `--`, which PostgreSQL reads as a comment; `~x` is parenthesized before `+`, `-`, `*`, `/` and `%`, and `NOT x` inside comparisons, `IS NULL` and `IN`.
- `IN`, `IN (SELECT ...)` and `= ANY` of a nullable value are `FALSE` instead of `NULL` when used as a value or under `NOT`, and equality of two nullable correlated columns matches nulls as in C#.
- `Second` and `Millisecond` truncate the fraction instead of rounding it.
- Concatenating a nullable number casts it to `text`, and concatenating a `bool`, an enum or a date or time value is rejected instead of using PostgreSQL's formatting.
- `Distinct` after ordering by a value that is not selected drops the ordering from that key on, which PostgreSQL otherwise rejects.
- An unnamed computed column is aliased `"Value"` when wrapped into a derived table instead of throwing `NullReferenceException`.

## [0.1.0-preview.0.1.0] - 2026-10-15

### Added

- `PostgreSqlQuery` — accepts the `Expression` of an `IQueryable<T>` and exposes the PostgreSQL `SELECT` statement for it as `TextValue`.
- Translation of filtering, projection, ordering and paging: `Where`, `Select`, `OrderBy`/`ThenBy` (and their descending forms), `Skip`, `Take`, `Distinct`, `Reverse`, `Cast` and `OfType`, with derived tables when an operator cannot extend the current `SELECT`.
- Translation of comparison, logical, arithmetic, bitwise and conditional operators, `??`, numeric and enum conversions, string concatenation and `Nullable<T>` members, preserving C# null semantics.
- Translation of `string` members, `Math` functions, date and time parts and arithmetic, `DateTime.Now`/`UtcNow`, `Guid.NewGuid`, `Enum.HasFlag` and `ToString` of numbers and `Guid`.
- Translation of `Contains` on in-memory collections into `IN (...)` (with a separate `IS NULL` check for null elements) and on array columns into `= ANY (...)`.
- Translation of terminal operators — `Count`, `LongCount`, `Sum`, `Average`, `Min`, `Max`, `Any`, `All`, `Contains`, `First`, `Single`, `Last`, `ElementAt` and their `OrDefault` forms — into a single statement, and of the same operators inside lambdas into `EXISTS`, `IN (SELECT ...)` and scalar subqueries.
- Translation of `Join`, `GroupJoin` and `SelectMany` into inner, left, cross and lateral joins, and of aggregates over a `GroupJoin` group into correlated subqueries.
- Translation of `GroupBy` into `GROUP BY` and `HAVING`, with aggregates over groups (`FILTER (WHERE ...)`, `COUNT(DISTINCT ...)`, `BOOL_OR`/`BOOL_AND`); returning `IGrouping` results is rejected.
- Translation of `Concat`, `Union`, `Intersect` and `Except` into `UNION ALL`, `UNION`, `INTERSECT` and `EXCEPT`.
- Inline literals for numbers, strings, booleans, enums, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan` and arrays; captured variables and parameter-free subtrees are evaluated in memory.
- Table and column mapping by type and property names, overridable with `[Table]`, `[Column]` and `[NotMapped]`.
- `NotSupportedException` naming the offending member, method or node for constructs that cannot be translated.
