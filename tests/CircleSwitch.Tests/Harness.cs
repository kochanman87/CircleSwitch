using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CircleSwitch.Tests;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestAttribute : Attribute;

internal static class Check
{
    public static void Equal<T>(T expected, T actual, string? label = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{label} 期待={expected} 実際={actual}");
    }

    public static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual) =>
        Equal(string.Join(",", expected), string.Join(",", actual));

    public static void True(bool value, string? label = null) => Equal(true, value, label);
    public static void False(bool value, string? label = null) => Equal(false, value, label);
}

internal static class Harness
{
    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var tests = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
            .OrderBy(m => m.DeclaringType!.Name).ThenBy(m => m.MetadataToken)
            .ToArray();

        int failed = 0;
        foreach (var test in tests)
        {
            try
            {
                test.Invoke(null, null);
                Console.WriteLine($"PASS  {test.DeclaringType!.Name}.{test.Name}");
            }
            catch (TargetInvocationException e)
            {
                failed++;
                Console.WriteLine($"FAIL  {test.DeclaringType!.Name}.{test.Name}: {e.InnerException?.Message}");
            }
        }

        Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed");
        // 0件を合格にしない
        return failed == 0 && tests.Length > 0 ? 0 : 1;
    }
}
