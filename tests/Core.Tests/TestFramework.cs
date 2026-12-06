using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace DynamicTrackAcoustics.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class FactAttribute : Attribute { }

    public sealed class AssertException : Exception
    {
        public AssertException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void True(bool condition, string message = "expected true")
        {
            if (!condition) throw new AssertException(message);
        }

        public static void False(bool condition, string message = "expected false") => True(!condition, message);

        public static void Equal<T>(T expected, T actual, string message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new AssertException((message != null ? message + ": " : "") + "expected <" + expected + "> but was <" + actual + ">");
        }

        public static void Near(float expected, float actual, float tolerance, string message = null)
        {
            if (float.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
                throw new AssertException((message != null ? message + ": " : "") + "expected " + expected + " ± " + tolerance + " but was " + actual);
        }

        public static void InRange(float actual, float lo, float hi, string message = null)
        {
            if (float.IsNaN(actual) || actual < lo || actual > hi)
                throw new AssertException((message != null ? message + ": " : "") + actual + " not in [" + lo + ", " + hi + "]");
        }

        public static void Throws<TException>(Action action) where TException : Exception
        {
            try { action(); }
            catch (TException) { return; }
            catch (Exception e) { throw new AssertException("expected " + typeof(TException).Name + " but got " + e.GetType().Name); }
            throw new AssertException("expected " + typeof(TException).Name + " but nothing was thrown");
        }
    }

    /// <summary>Runs every public static [Fact] method; returns the number of failures.</summary>
    public static class TestRunner
    {
        public static int RunAll()
        {
            var tests = typeof(TestRunner).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.GetCustomAttribute<FactAttribute>() != null)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.Name)
                .ToList();

            int failed = 0;
            foreach (var m in tests)
            {
                string name = m.DeclaringType.Name + "." + m.Name;
                try
                {
                    m.Invoke(null, null);
                    Console.WriteLine("  PASS  " + name);
                }
                catch (TargetInvocationException e)
                {
                    failed++;
                    Console.WriteLine("  FAIL  " + name + "\n        " + e.InnerException.Message);
                }
            }
            Console.WriteLine();
            Console.WriteLine((tests.Count - failed) + "/" + tests.Count + " passed" + (failed > 0 ? ", " + failed + " FAILED" : ""));
            return failed;
        }
    }
}
