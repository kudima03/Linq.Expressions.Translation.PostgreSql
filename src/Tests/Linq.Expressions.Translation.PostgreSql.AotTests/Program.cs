using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Xunit.Sdk;

namespace Linq.Expressions.Translation.PostgreSql.AotTests;

// Runs the tests of the test project in a Native AOT executable, where no code is
// generated at run time and what nothing references is trimmed. It keeps what the
// README tells an application to keep: the properties of the queried types (the
// assembly is rooted in the project file), the operators of decimal and the type of
// an array that only a lambda creates.
internal static class Program
{
    // The compiler passes no method for an operator of decimal, which the expression
    // factory then looks up by name.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]
    private static int Main()
    {
        // The interpreter that evaluates an array of (long, string) written inside a
        // lambda creates it, of a type the executable has only when compiled code
        // uses it.
        GC.KeepAlive(Array.Empty<(long, string)>());
        int passed = 0;
        List<string> failures = [];
        foreach (MethodInfo test in Tests())
        {
            // A theory stops at its first row that fails, or at data that does.
            try
            {
                foreach (object?[] arguments in Arguments(test))
                {
                    _ = test.Invoke(
                        Activator.CreateInstance(test.DeclaringType!),
                        arguments
                    );
                    passed++;
                }
            }
            catch (TargetInvocationException failure)
            {
                failures.Add(
                    $"{test.DeclaringType!.FullName}.{test.Name}: {failure.InnerException}"
                );
            }
        }
        foreach (string failure in failures)
        {
            Console.WriteLine(failure);
        }
        Console.WriteLine($"Passed: {passed}, failed: {failures.Count}");
        return passed > 0 && failures.Count == 0 ? 0 : 1;
    }

    private static IEnumerable<MethodInfo> Tests()
    {
        return typeof(Program)
            .Assembly.GetTypes()
            .SelectMany(type => type.GetMethods())
            .Where(method =>
                method.GetCustomAttribute<FactAttribute>() is { Skip: null }
            );
    }

    // A fact runs once, a theory once for every row of its data.
    private static IEnumerable<object?[]> Arguments(MethodInfo test)
    {
        return test.GetCustomAttribute<TheoryAttribute>() is null
            ?
            [
                [],
            ]
            : test.GetCustomAttributes<DataAttribute>()
                .SelectMany(data => data.GetData(test));
    }
}
