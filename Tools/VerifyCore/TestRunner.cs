using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using FE.Core.Config;
#if TESTS
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
#endif

public static class TestRunner
{
#if TESTS
    sealed class NameFilter : TestFilter
    {
        readonly Regex regex = new Regex(Environment.GetEnvironmentVariable("FE_VERIFY_FILTER") ?? "");
        public override bool Match(ITest test) => !test.IsSuite &&
            (regex.IsMatch(test.TypeInfo.Name) || regex.IsMatch(test.MethodName) || regex.IsMatch(test.FullName));
        public override TNode AddToXml(TNode parent, bool recursive) => parent.AddElement("filter");
    }

    static void Report(ITestResult result)
    {
        if (result.ResultState.Status == TestStatus.Failed &&
            (!result.Test.IsSuite || !string.IsNullOrEmpty(result.StackTrace)))
            Console.Error.WriteLine($"FAIL {result.FullName}\n{result.Message}\n{result.StackTrace}");
        foreach (var child in result.Children) Report(child);
    }

    public static int Main()
    {
        var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
        runner.Load(Assembly.GetExecutingAssembly(), new Dictionary<string, object> { ["NumberOfTestWorkers"] = 0 });
        var filter = new NameFilter();
        if (runner.CountTestCases(filter) == 0)
        {
            Console.Error.WriteLine("No matching Core tests.");
            return 1;
        }
        var result = runner.Run(TestListener.NULL, filter);
        Report(result);
        Console.WriteLine($"Passed {result.PassCount}, failed {result.FailCount}, skipped {result.SkipCount}, inconclusive {result.InconclusiveCount}");
        return result.ResultState.Status == TestStatus.Passed && result.PassCount > 0 ? 0 : 1;
    }
#else
    // Luban resolves missing IDs to null. Follow owned beans, never the references themselves.
    static void Check(object value, string path)
    {
        if (value is IList rows)
        {
            for (int i = 0; i < rows.Count; i++) Check(rows[i], $"{path}[{i}]");
        }
        if (!(value is Luban.BeanBase)) return;
        var type = value.GetType();
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            var resolved = field.GetValue(value);
            if (!field.Name.EndsWith("_Ref"))
            {
                Check(resolved, path + "." + field.Name);
                continue;
            }
            var key = field.Name.Substring(0, field.Name.Length - 4);
            var id = type.GetField(key).GetValue(value);
            if (id == null) continue;
            if (id is IList ids)
            {
                var targets = (IList)resolved;
                for (int i = 0; i < ids.Count; i++)
                    if (targets?[i] == null) throw new InvalidDataException($"{path}.{key}[{i}] unresolved ID {ids[i]}");
            }
            else if (resolved == null) throw new InvalidDataException($"{path}.{key} unresolved ID {id}");
        }
    }

    public static void Run()
    {
        var names = new HashSet<string>();
        Config.LoadAll(name => {
            names.Add(name);
            var json = File.ReadAllText($"Assets/Resources/ConfigData/{name}.json");
            try
            {
                using var data = System.Text.Json.JsonDocument.Parse(json);
                if (data.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array)
                    throw new InvalidDataException($"{name}.json must contain an array");
            }
            catch (System.Text.Json.JsonException e) { throw new InvalidDataException(name + ".json", e); }
            return json;
        });
        if (names.Count != 12) throw new InvalidDataException($"Loaded {names.Count}/12 tables");
        foreach (var property in typeof(Tables).GetProperties())
        {
            var table = property.GetValue(Config.Tables);
            var data = table.GetType().GetProperty("DataList") ?? table.GetType().GetProperty("Data");
            Check(data.GetValue(table), property.Name);
        }
        Config.Clear();
    }
#endif
}
