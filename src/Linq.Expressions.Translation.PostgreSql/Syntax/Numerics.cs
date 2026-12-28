namespace Linq.Expressions.Translation.PostgreSql.Syntax;

// The SQL of the functions of PostgreSqlNumeric, over the operands v.x and v.y: the
// exact value rounded once, half away from zero, to 28 digits and at most 28 places.
//
// What it relies on. The sum, the difference and the product of numeric are exact, and
// ROUND rounds a numeric half away from zero at the place it is given. DIV is the
// exact quotient truncated toward zero. The other operations have an error, stated
// here in units of the last of the p places a value is computed to:
// - x / y, where x has p places, has at least p and is off by one unit at most;
// - SQRT, LN and EXP of a value of p places (a 0 of p places is added to it) have at
//   least p and are off by one unit at most. numeric.c computes SQRT digit by digit,
//   and the other two with 8 digits more than the result, those its reductions of the
//   argument lose aside, by a series whose terms add less than 10^-3 of a unit to the
//   half of one that the last rounding is off by (PostgreSQL 13 to 18, for p up to 200
//   and any argument here).
//
// How a value is rounded.
// - A quotient or a square root is decided exactly. Rounding half away from zero at a
//   place reads no digit past the next one, so a value cut off, not rounded, at 29
//   places rounds as the value itself does, also where it is exactly half-way.
// - Any other function gives an approximation a and a bound e of its error. Rounding
//   never decreases as a value grows, so where a - e and a + e round to the same
//   decimal, the exact value does too; otherwise the rounding is not decided. It is
//   tried with 50 places, which decide all but about one in 10^16 values, and then,
//   for the rows left only, with 200. A value not decided then fails the statement: it
//   is never guessed. An exact value that is a decimal of 28 digits is inside its range
//   and decided; one that is exactly half-way between two never is. None of these
//   functions has such a value for a decimal argument (e^x, ln x and the trigonometric
//   functions are irrational but at 0 and 1, by Lindemann and Weierstrass, and a
//   logarithm that is rational is a ratio of integers below 96), except a power, whose
//   half-way values are found exactly (Tie).
// - The bounds are generous: e is 10^5 units, where the errors add up to less than 10^3.
internal sealed class Numerics(int operands, string overflow, string undecided)
{
    // 10^28 less a half: what rounds to 29 digits.
    private const string Limit = "9999999999999999999999999999.5";

    private static readonly int[] Precisions = [50, 200];

    // pi / 2 and 2 / pi, cut off. An angle below 10^30 is less than 10^30 quarter
    // turns, which take 30 places of pi / 2 more than the angle within its turn has.
    private const string Quarter =
        "1.5707963267948966192313216916397514420985846996875529104874722961539082031431"
        + "044993140174126710585339910740432566411533235469223047752911158626797040642405"
        + "587251420513509692605527798223114744774651909822144054878329667230642378241168"
        + "933";

    private const string Quarters = "0.63661977236758134307553505349005744";

    public string Body(string function)
    {
        return function switch
        {
            nameof(PostgreSqlNumeric.Round) => Fitted("v.x"),
            nameof(PostgreSqlNumeric.Divide) =>
                $"(SELECT {Fitted("q.r")} FROM (SELECT DIV(v.x * 1e29, v.y) * 1e-29 AS r OFFSET 0) AS q)",
            nameof(PostgreSqlNumeric.Sqrt) => Root(
                // The root cut off at 29 places reads no more than 58 of the quotient.
                operands == 1
                    ? "v.x"
                    : "DIV(v.x * 1e58, v.y) * 1e-58"
            ),
            nameof(PostgreSqlNumeric.Exp) => Decided(
                p => $"SELECT EXP(v.x + 0e-{p}) AS a, {Bound(p)} AS e",
                // e^66 is above 10^28, and e^-67 rounds to 0.
                $"WHEN v.x > 66 THEN {overflow} WHEN v.x < -67 THEN 0 "
            ),
            nameof(PostgreSqlNumeric.Ln) => Decided(p =>
                $"SELECT {Logarithm("v.x", p)} AS a, {Bound(p)} AS e"
            ),
            nameof(PostgreSqlNumeric.Log10) => Decided(p =>
                Ratio(Logarithm("v.x", p), Logarithm("10", p), p)
            ),
            nameof(PostgreSqlNumeric.Log) => Decided(p =>
                Ratio(Logarithm("v.x", p), Logarithm("v.y", p), p)
            ),
            nameof(PostgreSqlNumeric.Power) => Power(),
            nameof(PostgreSqlNumeric.Sin) => Angular(p =>
                $"SELECT SIGN(v.x) * {Sine(0, p)} AS a, {Bound(p)} AS e"
            ),
            nameof(PostgreSqlNumeric.Cos) => Angular(p =>
                $"SELECT {Sine(1, p)} AS a, {Bound(p)} AS e"
            ),
            // The tangent is finite for every decimal, as pi / 2 is not one; a cosine
            // of 0 at 50 places is one of a tangent far above 10^28.
            nameof(PostgreSqlNumeric.Tan) => Angular(p =>
                Ratio($"SIGN(v.x) * {Sine(0, p)}", Sine(1, p), p)
            ),
            // The arc sine and the arc cosine are the angles of the points
            // (sqrt(1 - x^2), x) and (x, sqrt(1 - x^2)) of the unit circle, where an
            // error of the root moves the angle by no more than itself. SQRT fails for
            // an argument outside -1 to 1.
            nameof(PostgreSqlNumeric.Asin) => Angular(p => Angle("v.x", Leg(p), p)),
            nameof(PostgreSqlNumeric.Acos) => Angular(p => Angle(Leg(p), "v.x", p)),
            nameof(PostgreSqlNumeric.Atan) => Angular(p => Angle("v.x", "1", p)),
            // The angle of a point left of (0, 0) is pi, where SIGN(0) is no sign.
            _ => Angular(
                p => Angle("v.x", "v.y", p),
                "WHEN ABS(v.y) >= 1e30 THEN "
                    + undecided
                    + " WHEN v.x = 0 AND v.y < 0 THEN 3.141592653589793238462643383 "
            ),
        };
    }

    // The place a value is rounded at: 28, less one for each digit before its point.
    private static string Places(string value)
    {
        return $"29 - LENGTH(CAST(TRUNC(ABS({value})) * 10 AS text))";
    }

    private static string Rounded(string value)
    {
        return $"ROUND({value}, {Places(value)})";
    }

    private string Fitted(string value)
    {
        return $"CASE WHEN ABS({value}) >= {Limit} THEN {overflow} "
            + $"ELSE TRIM_SCALE({Rounded(value)}) END";
    }

    // The root r of x at 29 places is off by less than a unit, so that the root cut
    // off is r, or r less a unit where the square of r is above x.
    private string Root(string radicand)
    {
        return $"(SELECT {Fitted("q.r")} FROM ("
            + "SELECT r.r - CASE WHEN r.r * r.r > r.x THEN 1e-29 ELSE 0 END AS r FROM ("
            + "SELECT q.x, ROUND(SQRT(q.x + 0e-32), 29) AS r FROM ("
            + $"SELECT {radicand} AS x OFFSET 0) AS q OFFSET 0) AS r OFFSET 0) AS q)";
    }

    // The rounding of the first approximation that decides it. An approximation is a
    // SELECT of a value a and of the bound e of its error, at the places it is given.
    private string Decided(
        Func<int, string> approximation,
        string special = "",
        string sign = "",
        string tie = ""
    )
    {
        string[] steps =
        [
            .. Precisions.Select(p =>
                $"(SELECT CASE WHEN {Rounded("w.a - w.e")} = {Rounded("w.a + w.e")} "
                + $"THEN {Fitted("w.a")} END FROM ({approximation(p)} OFFSET 0) AS w)"
            ),
        ];
        string missing = operands == 1 ? "v.x IS NULL" : "v.x IS NULL OR v.y IS NULL";
        return $"CASE WHEN {missing} THEN NULL {special}"
            + $"ELSE {sign}COALESCE({steps[0]}, {tie}{steps[1]}, {undecided}) END";
    }

    private static string Bound(int p)
    {
        return $"1e-{p - 5}";
    }

    private static string Logarithm(string value, int p)
    {
        return $"LN({value} + 0e-{p})";
    }

    // The quotient a of n and d, each off by less than 10^2 units u: it is off by less
    // than 200 u (1 + |a|) / |d| and a unit of its own where |d| is above 200 u, and
    // the bound is above 1 + |a| where it is not, which decides nothing.
    private static string Ratio(string dividend, string divisor, int p)
    {
        return $"SELECT q.n / q.d AS a, {Bound(p)} * (1 + (1 + ABS(q.n / q.d)) / ABS(q.d)) "
            + $"AS e FROM (SELECT {dividend} AS n, {divisor} AS d OFFSET 0) AS q";
    }

    // x^y. A whole exponent up to 29 is computed exactly: POWER has the places of its
    // base, which is given those of the exact power, the places of x times y, and
    // computes them with 8 digits more (PostgreSQL 15 and earlier give no place for
    // those of the exponent). A greater one gives no half-way value, as a power of a
    // fraction has as many places at least. Any other power is e^(y ln |x|): the
    // exponent is off by |y| units, so its power by about as many times itself, far
    // less than the bound for an exponent below 10^(p - 10). The exponent is held
    // between -68 and 67, whose powers are 0 and above 10^28 as those beyond are. LN
    // fails for 0, and for a negative x under an exponent that is not whole.
    private string Power()
    {
        const string whole = "v.y = TRUNC(v.y)";
        const string power =
            "POWER(ROUND(v.x, SCALE(TRIM_SCALE(v.x)) * CAST(ABS(v.y) AS integer)), ABS(v.y))";
        return Decided(
            p =>
                $"SELECT q.a, CASE WHEN ABS(v.y) < 1e{p - 10} "
                + $"THEN {Bound(p)} * (1 + q.a * ABS(v.y)) END AS e "
                + "FROM (SELECT EXP(GREATEST(LEAST(v.y * "
                + Logarithm($"CASE WHEN {whole} THEN ABS(v.x) ELSE v.x END", p)
                + ", 67), -68)) AS a OFFSET 0) AS q",
            $"WHEN {whole} AND ABS(v.y) <= 29 "
                + "AND SCALE(TRIM_SCALE(v.x)) <= 28 "
                + $"THEN (SELECT {Fitted("q.r")} FROM (SELECT CASE WHEN v.y < 0 "
                + $"THEN DIV(1e29, {power}) * 1e-29 ELSE {power} END AS r OFFSET 0) AS q) "
                + "WHEN v.x = 0 AND v.y > 0 THEN 0 ",
            "CASE WHEN v.x < 0 AND MOD(v.y, 2) <> 0 THEN -1 ELSE 1 END * ",
            Tie(whole) + ", "
        );
    }

    // The power that is exactly half-way between two decimals, for an exponent n / d
    // in lowest terms that is not whole: the decimal m of 29 digits next to the
    // approximation, if x^n = m^d. x is then the power d of a decimal c, so that d is
    // below 96, as x is below 2^96 times a power of ten, and m is the power n of c or of
    // 1 / c, which has a decimal place or more, so that n is at most 29. Both sides are
    // compared as integers, which POWER computes exactly: x x 10^28 and m x 10^29.
    private static string Tie(string whole)
    {
        return $"CASE WHEN NOT ({whole}) AND SCALE(TRIM_SCALE(v.x)) <= 28 THEN ("
            + "SELECT CASE WHEN CASE WHEN v.y > 0 "
            + "THEN POWER(v.x * 1e28, r.n) * POWER(1e29, r.d) "
            + "= POWER(r.m * 1e29, r.d) * POWER(1e28, r.n) "
            + "ELSE POWER(v.x * 1e28, r.n) * POWER(r.m * 1e29, r.d) "
            + "= POWER(1e28, r.n) * POWER(1e29, r.d) END "
            + $"THEN TRIM_SCALE({Rounded("r.m")}) END FROM ("
            + "SELECT ABS(v.y) * 1e28 / q.g AS n, 1e28 / q.g AS d, "
            + $"ROUND(q.a, 1 + {Places("q.a")}) AS m FROM ("
            + "SELECT GCD(ABS(v.y) * 1e28, 1e28) AS g, "
            + $"EXP(v.y * {Logarithm("v.x", Precisions[0])}) AS a OFFSET 0) AS q OFFSET 0) "
            + "AS r WHERE r.n <= 29 AND r.d <= 95) END";
    }

    // A function of an angle, or one that gives an angle. No System.Decimal reaches
    // 10^30, past which the turns of an angle would take more digits of pi.
    private string Angular(Func<int, string> approximation, string special = "")
    {
        return Decided(
            approximation,
            $"WHEN ABS(v.x) >= 1e30 THEN {undecided} {special}"
        );
    }

    // The sine of |x| and some quarter turns: k of them in |x| leave an angle r between
    // -pi / 4 and pi / 4, off by less than a unit, whose sine or cosine the Taylor series
    // gives, by the quadrant. A term is off by less than a unit, and the terms shrink
    // until one is 0 at p places: 60 of them at 200 places.
    private static string Sine(int quarters, int p)
    {
        string turns = quarters == 0 ? "r.k" : $"r.k + {quarters}";
        return "(SELECT CASE WHEN MOD(q.k, 4) < 2 THEN 1 ELSE -1 END * ("
            + "WITH RECURSIVE s (n, t) AS ("
            + "SELECT 1 - CAST(MOD(q.k, 2) AS integer), "
            + "CASE WHEN MOD(q.k, 2) = 0 THEN q.r ELSE 1 END UNION ALL "
            + $"SELECT s.n + 2, ROUND(-s.t * q.z / ((s.n + 1) * (s.n + 2)), {p}) "
            + "FROM s WHERE s.t <> 0) SELECT SUM(s.t) FROM s) FROM ("
            + $"SELECT {turns} AS k, r.r, ROUND(r.r * r.r, {p}) AS z FROM ("
            + $"SELECT q.k, ROUND(ABS(v.x) - q.k * {Cut(Quarter, p + 35)}, {p}) AS r FROM ("
            + $"SELECT ROUND(ABS(v.x) * {Quarters}, 0) AS k OFFSET 0) AS q OFFSET 0) AS r "
            + "OFFSET 0) AS q)";
    }

    // The other leg of the right triangle of hypotenuse 1.
    private static string Leg(int p)
    {
        return $"SQRT(1 - v.x * v.x + 0e-{p})";
    }

    // The angle of the point (x, y), above -pi up to pi. The lesser of |x| and |y| over
    // the greater is the tangent t of an angle up to pi / 4, halved three times, by
    // t / (1 + sqrt(1 + t^2)), to one below 0.1, whose arc the series gives; it is added
    // to the axis next to the point, or taken from it. A halving is off by less than two
    // units and halves the error before it, and the series, of 100 terms at 200 places,
    // by less than 110; eight times that is less than 10^3 units.
    private static string Angle(string y, string x, int p)
    {
        string tangent =
            $"SELECT q.x, q.y, (LEAST(q.y, ABS(q.x)) + 0e-{p}) / GREATEST(q.y, ABS(q.x)) AS t "
            + $"FROM (SELECT {x} AS x, ABS({y}) AS y OFFSET 0) AS q OFFSET 0";
        for (int halving = 0; halving < 3; halving++)
        {
            tangent =
                $"SELECT q.x, q.y, ROUND(q.t / (1 + SQRT(1 + ROUND(q.t * q.t, {p}))), {p}) "
                + $"AS t FROM ({tangent}) AS q OFFSET 0";
        }
        string sign = y == "v.x" ? "SIGN(v.x) * " : string.Empty;
        return $"SELECT {sign}(CASE WHEN q.y > ABS(q.x) THEN 1 WHEN q.x < 0 THEN 2 ELSE 0 END "
            + $"* {Cut(Quarter, p)} "
            + "+ CASE WHEN (q.y > ABS(q.x)) = (q.x < 0) THEN 8 ELSE -8 END * ("
            + "WITH RECURSIVE s (n, t) AS (SELECT 1, q.t UNION ALL "
            + $"SELECT s.n + 2, ROUND(-s.t * q.t * q.t, {p}) FROM s WHERE s.t <> 0) "
            + $"SELECT SUM(s.t / s.n) FROM s)) AS a, {Bound(p)} AS e FROM ({tangent}) AS q";
    }

    private static string Cut(string number, int places)
    {
        return number[..(places + 2)];
    }
}
