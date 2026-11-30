using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

// Запускает [Test]-методы из EditMode-тестов без Unity: тесты физики и правил не зависят от движка.
public static class Runner
{
    public static int Main(string[] args)
    {
        if (args.Length > 1 && args[0] == "render")
        {
            Diagrams.Render(args[1]);
            return 0;
        }
        if (args.Length > 4 && args[0] == "bots")
        {
            BotMatch.Run(args);
            return 0;
        }
        string filter = args.Length > 0 ? args[0] : null;
        int passed = 0, failed = 0;
        var clock = Stopwatch.StartNew();
        foreach (var type in typeof(Runner).Assembly.GetTypes().OrderBy(t => t.FullName))
        {
            var tests = type.GetMethods().Where(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0);
            foreach (var test in tests.OrderBy(m => m.Name))
            {
                string name = type.Name + "." + test.Name;
                if (filter != null && !name.Contains(filter)) continue;
                try
                {
                    test.Invoke(Activator.CreateInstance(type), null);
                    passed++;
                }
                catch (TargetInvocationException e)
                {
                    failed++;
                    Console.WriteLine($"FAIL {name}: {e.InnerException?.Message.Trim()}");
                }
            }
        }
        Console.WriteLine($"{passed} passed, {failed} failed, {clock.ElapsedMilliseconds} ms");
        return failed == 0 ? 0 : 1;
    }
}
