# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

All `dotnet` commands must be run from the `./src` directory.

```bash
dotnet restore
dotnet tool restore
dotnet build --no-restore -warnaserror
dotnet format --verify-no-changes          # check code style (CI enforces this)
dotnet csharpier check .                   # check formatting (CI enforces this)
dotnet format                              # auto-fix code style
dotnet csharpier format .                  # auto-fix formatting
dotnet test --no-build --verbosity normal  # run tests
dotnet pack --configuration Release -p:Version=<version> --output .
```

CI additionally passes `-p:AssemblyVersion` (pinned to the major) and `-p:FileVersion`; see `.github/workflows/publish-nuget.yml`.

## Architecture

A **LINQ-to-PostgreSQL translator** with one public type that translates, `PostgreSqlQuery`: it takes the `Expression` of an `IQueryable<T>` and exposes the equivalent PostgreSQL `SELECT` statement as `TextValue`. The only other public types are the **PostgreSQL markers** for what LINQ cannot express: `PostgreSqlWindows` (`Over` and the window functions), `PostgreSqlWindow<TSource>` (the window element, whose `Rows` LINQ aggregates read), `PostgreSqlFrame` (a frame clause as a value, `TextValue`), `PostgreSqlRecursion` (`WithRecursive`), `PostgreSqlRegex` (`RegexpLike`, `RegexpSubstr`, `RegexpReplace`: AREs matched in the `"C"` collation, `Translator.Regex`), `PostgreSqlText` (the full Unicode case mappings, the removal of ranges of characters, `LPAD`, `RPAD`, `SPLIT_PART`), `PostgreSqlTimeZone` (`LocalTime`, `Instant` and `FirstInstant` in a zone that a value names), `PostgreSqlNumeric` (functions of `numeric` correctly rounded to 28 digits) and `PostgreSqlCollation` (`C`, the comparer of the `"C"` collation). Markers are named after PostgreSQL, follow PostgreSQL's semantics, exist only in trees and throw `NotSupportedException` when called (a provider that evaluates closed subtrees keeps a call that throws it); the `Evaluator` never evaluates them. `PostgreSqlCollation.C` is the exception: a comparer of its own, by code points, which the `Evaluator` folds into the constant the translator recognizes. Add a marker only for what PostgreSQL has and LINQ cannot say, and keep the surface small: no options objects, builders or fluent APIs. Everything else in the library is `internal`. The package does not execute queries.

Constants (literals, captured variables, in-memory collections) are rendered as escaped inline literals — the output is a single string without bind parameters.

The repository is not part of the Pure ecosystem: do not reference `Pure.*` packages.

**Library layout** (all `internal`):
- `Translation/Evaluator` folds captured variables and parameter-free subtrees into constants (never `Queryable` calls, `DateTime.Now`/`UtcNow`/`Today` or `Guid.NewGuid`).
- `Translation/Translator` (partial, one file per feature) walks the operator chain into a `SelectQuery`/`SetOperationQuery`; an operator that cannot extend the current `SELECT` wraps it into a derived table (`Open`/`Wrap`, see `Barrier`). Every query records the expression whose rows it yields (`SqlQuery.Origin`); while a `Select` binds its selector (`_window`), an aggregate over the same rows (`TreeEquality`, ignoring order, through the aggregate's own `Where`/`Select` layers, see `Translator.Windows`) is a window aggregate (`SqlAggregate` with `OVER ()`) instead of a scalar subquery, and the query is `Windowed`, which `Barrier.Window` keeps a filter, grouping, join or aggregate from extending. A computed key of `GROUP BY` (`_keys`) is never taken apart where it is read (a `CASE` in the else branch of another, the instant of a Utc key): PostgreSQL finds no key in its parts. `Nullable<T>.Value` and `(T)nullable` are `SqlRequired`, non-nullable to the comparisons, and a conditional that is NULL where a value is NULL and that value otherwise (`x == null ? null : x.Value`) is the value (`Translator.Indexed`), so that an index serves a comparison of it.
- `Translation/Translator.Over` (windows: `SqlWindow`, `SqlWindowFunction`, `WindowShape` for the window parameter, `FrameShape` for its `Rows`) and `Translator.Recursion` (`RecursiveSource`, `LevelSource`, the step's parameter resolved by `Query`) translate the markers; `Translator.Zones` those of `PostgreSqlTimeZone` (`SqlFirstInstant` names its operands in a subquery, so `Select` and an ordering that hold one read windowed rows from a derived table, `Naming`, and a computed key of `GROUP BY` is read in it as `MIN` of the key); `SqlAggregate` takes an optional `SqlWindow`.
- `Translation/Translator.Text` translates `PostgreSqlText`, and the .NET members written with `LPAD`, `RPAD` and `REPEAT`, whose negative count fails (`Counted`). A function given an explicit collation is collated `"default"` again (`Cased`), as an explicit collation passes through a function to what reads it. The `Evaluator` leaves a `PostgreSqlText` call in the tree and defers one of constants alone that may fail (`Fallible`).
- `Translation/Translator.Numerics` translates `PostgreSqlNumeric` into `SqlNumeric`, whose text `Syntax/Numerics` writes: the operands are named once in a one-row subquery (`v.x`, `v.y`), and the value is approximated with a bound of its error at 50 and then 200 places and rounded only where the whole interval rounds alike, else the statement fails. **A statement never returns a digit that may be wrong**: the argument for every bound is in the comments of `Numerics`, so change neither a margin nor a number of places without redoing it. While operands are translated (`_exact`), decimal arithmetic is not fitted, `COUNT(*)` of a group reads a column (`Every`) and a computed key of `GROUP BY` is an aggregate of it (`Read`), as PostgreSQL otherwise computes the first over the row of the subquery and rejects the second; a lambda that calls a function is bound to a derived table where its source projects a window function or groups (`Readable`).
- `Translation/Translator.Decimals`, `Translator.Floating`, `Translator.Unsigned`, `Translator.Kinds`, `Translator.Collation` and `Translator.Enumerables` hold the semantics .NET and PostgreSQL disagree on: a decimal quotient and `Average` fitted to the places of `System.Decimal` (`SqlFitted`: a value of the row is named in a one-row subquery and written once, an aggregate, a window function or a computed key of `GROUP BY`, `_keys`, twice; `SqlExpression.IsFitted` flows through what a fitted value is read, so a sum, a difference or a product of one and `SUM` of them are fitted again, while those of other decimals stay exact numeric), `(decimal)double` as the runtime converts it (`SqlExact`, the exact value from the bits of the number, only where `(decimal)0.1 != 0.1m`), NaN ordered and compared as .NET does (also by `Math.Max`/`Min`, which tell the zeros apart), the arithmetic of `uint` (a `bigint`) and `ulong` (a `numeric`) taken back into their bits, a failure of the statement where .NET throws (`Failure`: a cast of a message read through a scalar subquery), the kind of a `DateTime` (a timestamp in the statement, `SqlUtc`/`SqlKind`, converted to the UTC offset only where it is read; `DateTime.SpecifyKind` gives a value the kind as it is, `SqlUtc` or `SqlUnkinded`), the order a comparer asks for (`TextOrder`: the ordinal order as the `"C"` order of a UTF-16 key, `PostgreSqlCollation.C` as the `"C"` collation alone), and `Enumerable` operators over a query or an in-memory sequence read as their `Queryable` forms.
- An in-memory sequence is a `VALUES` list (`ValuesSource`); its positions are a column written only when the statement reads it (`SqlPosition`, `SelectQuery.Ties`), and a one-element root stays a `SELECT` without `FROM` until its element is read (`RowShape`). `SqlExpression.Operands`, `IsAggregate` and `IsWindow` let the translator read through a value: an aggregate that reads only the outer row, a window function nested in another. `SqlExpression.IsVolatile` (`GEN_RANDOM_UUID()`) makes the projection that creates a value a derived table for its readers (`Barrier.Distinct`), and `SqlExpression.Offset` is the offset of a `DateTimeOffset` computed from a constant (`SqlOffset` for `UtcNow`), at which its parts are read. `SqlExpression.IsLoose` is a value written as a literal of another type than its own (an integer for a `long`, a numeric for a `double`) or of none (a `NULL`), or chosen among such values only, which PostgreSQL types from a value beside it; `Declared` casts it to its type where nothing does: an operation on loose values only, a column of a query another one reads (`Declare`, in `Wrap` and a scalar subquery), the argument of an aggregate, a window function or the first value of a group, and a subquery an `IN` reads; `Argument` casts a text constant too, the argument of a function that takes its type from it (`ARRAY_AGG`, a window function).
- `Translation/Translator.Elements` reads the values of a group or of a frame as an array: `SqlElement` is an element by a computed subscript (of `ARRAY_AGG` with the group's order, or of `ARRAY_SORT` of a window `ARRAY_AGG`), and `ElementsShape` the values grouped again, whose operators are collected, as those of a `GroupJoinShape` are, until a terminal makes them a query over `UnnestSource`. `UNNEST` stands in `FROM`, where PostgreSQL allows an aggregate of the query around it, if it reads a column of it, but no window function: a projection holding the array of a frame is wrapped for the `Select` after it (`IsListed`).
- `Shapes/` map a LINQ element onto SQL values (`ScalarShape`, `EntityShape`, `ObjectShape`, `GroupingShape`, `GroupJoinShape`, `ElementsShape`); lambda parameters are bound to shapes (`Bind`, `Scoped`); a lambda nested in another may declare one of its parameters, and hides it until it ends, after which the outer binding is restored, while a binding of no other lambda is kept, as the group of a `GroupJoin` reads the parameters of its result selector when it is aggregated later.
- `Syntax/` is the SQL tree and renderer; `SqlMode` distinguishes predicate from value positions (a nullable comparison used as a value renders as `COALESCE(..., FALSE)`, and a nullable value equal to a constant that is not NULL is `=` as a predicate, which an index serves, and `IS NOT DISTINCT FROM` as a value, `SqlMatch`), and operands are parenthesized when compound.
- `Mapping/` derives table and column names (`[Table]`, `[Column]`, `[NotMapped]`) and nullability.
- The library is `IsAotCompatible` and must build without trimming/AOT warnings and without suppressions. Reflection over element types is confined to `TableMapping`, annotated `[RequiresUnreferencedCode]` and surfaced on `Translator` and `PostgreSqlQuery.TextValue`; everything else must stay analyzer-clean (no `Activator.CreateInstance`, `GetInterface`, `MetadataToken` or other reflection that needs `DynamicallyAccessedMembers` or fails under Native AOT).
- CI enforces 98% line coverage; the Stryker mutation step (98% score) is disabled in CI but still runs locally with `dotnet stryker`. Avoid code paths no test exercises.

**Test project:** `Linq.Expressions.Translation.PostgreSql.Tests` targets `net11.0` and uses xunit.
- Every test is the same three steps: build a LINQ query, translate it with `new PostgreSqlQuery(expression).TextValue`, `Assert.Equal` it with the expected SQL. The expected SQL is the specification of the translation.
- `Infrastructure/CapturingQueryable<T>` is the test-only root (`Tables.Customers`, …): its provider only builds trees. For terminal operators (`Count`, `First`, …) `query.Executed(q => q.Count())` returns the expression the provider was asked to execute; nothing is executed.
- `Infrastructure/Trees` builds the calls of the query markers (`Over`, `WithRecursive`) into a tree, as `Expression.Call` does, since they throw when called; inside a lambda the compiler builds them.
- Expected SQL is a raw string literal with one clause per line, wrapped in `Sql.Valid(...)`, which joins the lines with single spaces (a subquery may be indented between a line ending in `(` and a line starting with `)`) and asserts the statement parses as one PostgreSQL `SELECT` (`pgsqlparser`, libpg_query).
- `Model/` holds the tables (`Customer`, `Order`, `OrderLine`, `Product`, `Employee`, `Counter` for unsigned integers, `Reading` for timestamps taken for UTC); a table is named after its type, columns after properties, aliases are `t0`, `t1`, … in the order sources are introduced.
- Unsupported constructs are asserted with `Assert.Throws<NotSupportedException>`.
- `xUnit1044` is suppressed in the test project for expression-valued theory data, as are the culture/`StringComparison` analyzers `CA1304`, `CA1307`, `CA1309`, `CA1310`, `CA1311`, `CA1847`, `CA1862`, `CA1865`, `CA1866` and `CA2249`, as the tests exercise exactly those overloads. Combinations use `[Theory]` with `InlineData`/`MemberData`.

**Performance test project:** `Linq.Expressions.Translation.PostgreSql.PerformanceTests` references the test project for its tables and model.
- `Samples` lists 15 queries from simple to complex; `TranslationTimeTests` asserts that each translates cold (no warm-up) under 100 ms and that the output parses.
- The `Translation time` workflow (`.github/workflows/translation-time.yml`) runs it in `Release` on PRs to `main`: `dotnet test Tests/Linq.Expressions.Translation.PostgreSql.PerformanceTests --configuration Release`.
- `stryker-config.json` filters these tests out of mutation testing (Stryker runs in solution mode, which ignores `test-projects`), since timing must not decide whether a mutant is killed.

**Execution test project:** `Linq.Expressions.Translation.PostgreSql.ExecutionTests` references the test project for its tables and model and runs translated SQL against PostgreSQL (Testcontainers, `postgres:18`; Docker is required, as on `ubuntu-latest`).
- It covers only semantics that SQL text cannot show (null semantics, rounding, trimming, `LIKE` escaping, string positions, `DateTime`/`DateTimeOffset` comparison, left joins, aggregates over empty or all-NULL input, integer division, literal escaping), not every operator again.
- Each test is differential: `database.AssertSameRows(query)` (any order), `AssertSameSequence(query)` (totally ordered queries) or `AssertSameResult(source, q => q.Count())` runs the query with LINQ to Objects over `Infrastructure/Seed` (`InMemory` swaps the capturing tables for the seed rows) and as SQL over the same rows, materializes the SQL columns into the element type by their member paths (`Materializer`) and compares both as text (`Canonical`).
- `Database` is one container per run (collection `SharedDatabase`), with tables created from the model the way the translator maps it (`TableDefinition`) and the builtin `C.UTF-8` locale (code point order). `execution.runsettings` sets `TZ=America/New_York`, and the session time zone follows the local one.
- The markers have no LINQ to Objects implementation: `InMemory` replaces them with `Infrastructure/Reference` (`Over` computed by `MemoryWindow` from PostgreSQL's definitions of partitions, peers and frames, `WithRecursive` level by level with its depth limit, `PostgreSqlRegex` by .NET's `Regex`, only for patterns both dialects read alike, `PostgreSqlText` by `MemoryText`, but for its case mappings, whose results for every code point are compared with a digest of the Unicode Character Database, `PostgreSqlTimeZone` by `MemoryTimeZone`, the clocks of `TimeZoneInfo`, whole minutes only, `Round`, `Divide` and `Sqrt` of `PostgreSqlNumeric` by `NumericReference` in integers; its other functions are compared with `NumericVectors`, generated values: do not edit them by hand). A window function that depends on the order of peers is tested only over a total order. `Model/Edge` is a graph with a cycle for recursive walks.
- A disagreement with LINQ to Objects is kept as `[Fact(Skip = "#<issue>: ...")]` (`xUnit1004` is suppressed for that).
- `stryker-config.json` filters these tests out of mutation testing, like the performance tests.

**Native AOT test project:** `Linq.Expressions.Translation.PostgreSql.AotTests` is an executable, not a test project (`dotnet test` skips it): it compiles the sources of the test project (all but `Markers/MarkerTests.cs`, which calls the markers through `MakeGenericMethod`) and runs every fact and theory row through a reflection runner (`Program`).
- The `Native AOT` workflow (`.github/workflows/native-aot.yml`) publishes it with `PublishAot` and runs the executable on PRs to `main`: `dotnet publish Tests/Linq.Expressions.Translation.PostgreSql.AotTests --configuration Release --output bin/aot && ./bin/aot/Linq.Expressions.Translation.PostgreSql.AotTests`. Run under the JIT (`dotnet run`), it proves nothing about Native AOT.
- It keeps exactly what the README tells an application to keep (the assembly is rooted for the properties of the queried types, `decimal` operators, the type of a tuple array written in a lambda). A test that fails only there is a Native AOT problem: fix it in the library, or document it in the README section "Native AOT and trimming" and keep it in `Program` the way an application would.
- The test classes are records, which the Native AOT flavour of xunit (`xunit.v3.aot`) does not discover; hence the runner.

**Multi-targeting:** net8.0, net9.0, net10.0, net11.0.

**Publishing:** triggered by pushing a semver tag (pattern `*.*.*`). The tag becomes the `PackageVersion`. The workflow publishes to both GitHub Packages and NuGet.org. `dotnet pack` validates the public API against `PackageValidationBaselineVersion` (the latest released tag, from `git describe --tags --abbrev=0`); move it to the new tag after a release.

## Code Style

Enforced via `.editorconfig`, `dotnet format --verify-no-changes` and `dotnet csharpier check .` in CI:

- No `var` — always use explicit types
- No expression-bodied methods or constructors — use block bodies
- Expression-bodied properties and accessors are required
- File-scoped namespace declarations (`namespace Foo.Bar;`)
- Private fields prefixed with `_` in camelCase (e.g., `_expression`)
- Braces always required, even for single-statement blocks
- Max line length: 90 characters
- Allman brace style — opening brace on its own line for all blocks
- `System.*` using directives sorted first, no blank line between using groups
- Parentheses required in arithmetic and relational binary operators for clarity

## Commit Messages

Do not mention Claude or AI assistance in commit messages.
