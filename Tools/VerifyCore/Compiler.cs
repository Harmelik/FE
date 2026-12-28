using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

static class Compiler
{
    const string Output = "Temp/VerifyCore/";
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    static void Done(string message)
    {
        Console.WriteLine($"{message} ({Clock.Elapsed.TotalSeconds:F3}s)");
        Clock.Restart();
    }

    static SyntaxTree Parse(string path, params string[] symbols) =>
        CSharpSyntaxTree.ParseText(File.ReadAllText(path),
            new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: symbols), path, Encoding.UTF8);

    static IEnumerable<string> Sources(string folder) =>
        Directory.EnumerateFiles("Assets/Scripts/" + folder, "*.cs", SearchOption.AllDirectories);

    static string Build(string name, IEnumerable<SyntaxTree> trees, IEnumerable<string> refs, bool strict = false, bool exe = false)
    {
        var options = new CSharpCompilationOptions(exe ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary,
            generalDiagnosticOption: strict ? ReportDiagnostic.Error : ReportDiagnostic.Default);
        var assembly = CSharpCompilation.Create(Path.GetFileName(name), trees,
            refs.Select(path => MetadataReference.CreateFromFile(path)), options);
        var file = Path.GetFullPath(Output + name + (exe ? ".exe" : ".dll"));
        using var output = File.Create(file);
        var result = assembly.Emit(output, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.Embedded));
        foreach (var d in result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error || (strict && d.Severity == DiagnosticSeverity.Warning)))
            Console.Error.WriteLine(d);
        if (!result.Success) throw new Exception(name + " compilation failed.");
        return file;
    }

    static void CheckConfig(string file)
    {
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
        assembly.GetType("TestRunner").GetMethod("Run").Invoke(null, null);
    }

    static readonly Regex External = new Regex(@"^(UnityEngine|UnityEditor|TMPro|FE\.(Presentation|Battle|Editor))(\.|$)");
    static bool ExternalName(SyntaxNode node) =>
        node is NameSyntax or MemberAccessExpressionSyntax &&
        External.IsMatch(node.WithoutTrivia().ToString().Replace("global::", ""));

    static IEnumerable<SyntaxTree> Tests()
    {
        foreach (var file in Directory.GetFiles("Assets/Tests/EditMode/Tests", "*.cs"))
        {
            var tree = Parse(file);
            var root = tree.GetRoot();
            if (root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(u => u.DescendantNodes().Any(ExternalName)))
                continue;

            // Mixed fixtures can contain individual asset-backed cases. Keep original line numbers.
            var mixed = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Where(m => m.DescendantNodes().Any(ExternalName)).ToArray();
            // Never strip a fixture's setup or helper and run with different semantics.
            if (mixed.Any(m => !m.AttributeLists.SelectMany(a => a.Attributes)
                .Any(a => a.Name.ToString() is "Test" or "TestCase"))) continue;
            foreach (var method in mixed)
            {
                var cases = method.AttributeLists.SelectMany(a => a.Attributes).Count(a => a.Name.ToString() == "TestCase");
                Console.WriteLine($"Excluded {Path.GetFileName(file)} {method.Identifier} ({Math.Max(1, cases)} cases)");
            }
            if (mixed.Length > 0)
            {
                var text = tree.GetText().WithChanges(mixed.Select(m => new Microsoft.CodeAnalysis.Text.TextChange(
                    m.Span, Regex.Replace(m.ToString(), @"[^\r\n]", " "))));
                tree = tree.WithChangedText(text);
            }
            if (!tree.GetRoot().DescendantNodes().Any(ExternalName)) yield return tree;
        }
    }

    static void Presentation(string data, string[] libraries, string standard, string core)
    {
        var managed = Path.Combine(data, "Managed/UnityEngine");
        var packages = libraries.Select(p => Path.Combine(p, "ScriptAssemblies"))
            .FirstOrDefault(p => File.Exists(Path.Combine(p, "Unity.TextMeshPro.dll")))
            ?? throw new Exception("Missing Library/ScriptAssemblies for Unity packages.");
        foreach (var mode in new[] { "Editor", "Dev", "Release" })
        {
            bool editor = mode == "Editor";
            var symbols = new List<string> { "FE_URP_ENABLED", "UNITY_2022_3_OR_NEWER" };
            if (editor) symbols.Add("UNITY_EDITOR");
            if (mode == "Dev") symbols.Add("DEVELOPMENT_BUILD");
            var refs = new List<string> { standard, core };
            refs.AddRange(Shims(data));
            refs.AddRange(Directory.GetFiles(managed, "UnityEngine*.dll"));
            if (editor) refs.AddRange(Directory.GetFiles(managed, "UnityEditor*.dll"));
            var prefix = Output + mode;
            Directory.CreateDirectory(prefix);
            string Compile(string name, IEnumerable<string> files) =>
                Build(mode + "/" + name, files.Select(f => Parse(f, symbols.ToArray())), refs);
            refs.Add(Compile("FE.Battle", Sources("Battle").Where(f => Path.GetFileName(Path.GetDirectoryName(f)) != "Editor")));
            if (editor) Compile("FE.Battle.Editor", Sources("Battle/Editor"));
            refs.Add("Assets/Plugins/Demigiant/DOTween/DOTween.dll");
            foreach (var name in new[] { "UnityEngine.UI", "Unity.TextMeshPro", "DOTween.Modules",
                "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime" })
                refs.Add(Path.Combine(packages, name + ".dll"));
            refs.Add(Compile("FE.Presentation", Sources("Presentation")));
            if (editor)
            {
                refs.Add(Path.Combine(packages, "Unity.RenderPipelines.Universal.Editor.dll"));
                Compile("FE.Editor", Sources("Editor"));
            }
            Done(mode + " 0 errors");
        }
    }

    static string[] Shims(string data) =>
        Directory.GetFiles(Path.Combine(data, "NetStandard/compat/2.1.0/shims/netfx"), "*.dll");

    static int Main(string[] args)
    {
        try
        {
            Clock.Restart();
            var standard = args[0];
            var libraries = args.Skip(5).ToArray();
            var trees = Sources("Core").AsParallel().Select(f => Parse(f)).ToArray();
            foreach (var tree in trees)
                foreach (var u in tree.GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>())
                    if (u.DescendantTokens().Any(t => t.ValueText is "UnityEngine" or "UnityEditor"))
                        throw new Exception($"Forbidden Unity import: {u.GetLocation().GetLineSpan()} {u}");
            var core = Build("FE.Core", trees, new[] { standard }, true);
            Done("FE.Core C# 9 / netstandard2.1: 0 errors, 0 warnings");
            AssemblyLoadContext.Default.LoadFromAssemblyPath(core);
            const string runner = "Tools/VerifyCore/TestRunner.cs";
            CheckConfig(Build("ConfigCheck", new[] { Parse(runner) }, Directory.GetFiles(args[1], "*.dll").Append(core)));
            Done("Luban 12/12 tables and foreign keys OK");
            if (bool.Parse(args[4])) Presentation(args[2], libraries, standard, core);
            if (bool.Parse(args[3])) return 0;

            var nunit = libraries.Select(p => Path.Combine(p, "PackageCache")).Where(Directory.Exists)
                .SelectMany(p => Directory.GetDirectories(p, "com.unity.ext.nunit@*"))
                .SelectMany(p => Directory.GetFiles(p, "nunit.framework.dll", SearchOption.AllDirectories))
                .FirstOrDefault() ?? throw new Exception("Missing com.unity.ext.nunit in Library/PackageCache.");
            File.Copy(nunit, Output + "nunit.framework.dll", true);
            var tests = Build("CoreTests", Tests().Append(Parse(runner, "TESTS")).ToArray(),
                Shims(args[2]).Concat(new[] { standard, core, nunit }), exe: true);
            Done("Compiled Core tests");
            using var process = Process.Start(Path.Combine(args[2], "MonoBleedingEdge/bin/mono.exe"),
                new[] { "--debug", tests });
            process.WaitForExit();
            var status = process.ExitCode;
            Done("NUnit");
            return status;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
