using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Dotless.CodeFixes;

namespace Dotless.Analyzers.Tests;

// TRI002: StringComparison belirtmeden yapılan karşılaştırmalar.
// [| |] uyarının beklendiği yer; hiç yoksa hiç uyarı beklenmez.
public class CultureSensitiveComparisonTests
{
    private static string Wrap(string body) => $$"""
        using System;
        using System.Globalization;
        class C
        {
            void M(string s, string t, bool flag)
            {
                {{body}}
            }
        }
        """;

    private static Task Verify(string body, ReferenceAssemblies? references = null)
    {
        var test = new CSharpAnalyzerTest<CultureSensitiveComparisonAnalyzer, DefaultVerifier> { TestCode = Wrap(body) };
        if (references != null)
            test.ReferenceAssemblies = references;
        return test.RunAsync();
    }

    private static Task Fix(string before, string after, string key, ReferenceAssemblies? references = null)
    {
        var test = new CSharpCodeFixTest<CultureSensitiveComparisonAnalyzer, CultureSensitiveComparisonCodeFix, DefaultVerifier>
        {
            TestCode = Wrap(before),
            FixedCode = Wrap(after), // Düzeltilmiş kodda hiç uyarı kalmaması da burada kontrol edilir.
            CodeActionEquivalenceKey = key,
        };
        if (references != null)
            test.ReferenceAssemblies = references;
        return test.RunAsync();
    }

    // ---- Yakalananlar -------------------------------------------------------

    [Theory]
    [InlineData("var a = [|s.StartsWith(t)|];")]
    [InlineData("var a = [|s.EndsWith(t)|];")]
    [InlineData("var a = [|s.IndexOf(t)|];")]
    [InlineData("var a = [|s.IndexOf(t, 1)|];")]
    [InlineData("var a = [|s.IndexOf(t, 1, 2)|];")]
    [InlineData("var a = [|s.LastIndexOf(t)|];")]
    [InlineData("var a = [|s.LastIndexOf(t, 1, 2)|];")]
    [InlineData("var a = [|string.Compare(s, t)|];")]
    [InlineData("var a = [|string.Compare(s, t, true)|];")]
    [InlineData("var a = [|string.Compare(s, t, flag)|];")]
    [InlineData("var a = [|string.Compare(s, 0, t, 0, 3)|];")]
    [InlineData("var a = [|string.Compare(s, 0, t, 0, 3, true)|];")]
    [InlineData("var a = s?[|.StartsWith(t)|];")]
    public Task Culture_sensitive_comparison_is_reported(string body) => Verify(body);

    // ---- Dokunulmayanlar ----------------------------------------------------

    [Theory]
    [InlineData("var a = s.StartsWith(t, StringComparison.Ordinal);")]
    [InlineData("var a = s.StartsWith(t, StringComparison.CurrentCulture);")]
    [InlineData("var a = s.StartsWith(t, true, CultureInfo.InvariantCulture);")]
    [InlineData("var a = s.IndexOf(t, StringComparison.OrdinalIgnoreCase);")]
    [InlineData("var a = string.Compare(s, t, StringComparison.Ordinal);")]
    [InlineData("var a = string.Compare(s, t, true, CultureInfo.InvariantCulture);")]
    [InlineData("var a = string.Compare(s, t, CultureInfo.CurrentCulture, CompareOptions.None);")]
    [InlineData("var a = string.CompareOrdinal(s, t);")]
    // char sürümleri ve Equals/Contains/Replace/== zaten ordinal: uyarı yok.
    [InlineData("var a = s.IndexOf('x');")]
    [InlineData("var a = s.LastIndexOf('x', 3);")]
    [InlineData("var a = s.Equals(t);")]
    [InlineData("var a = string.Equals(s, t);")]
    [InlineData("var a = s == t;")]
    [InlineData("var a = s.Contains(t);")]
    [InlineData("var a = s.Replace(t, \"\");")]
    [InlineData("var a = s.IndexOfAny(new[] { 'x' });")]
    public Task Explicit_or_ordinal_comparison_is_not_reported(string body) => Verify(body);

    [Fact]
    public Task Message_explains_the_turkish_case_for_ignore_case()
    {
        var test = new CSharpAnalyzerTest<CultureSensitiveComparisonAnalyzer, DefaultVerifier>
        {
            TestCode = Wrap("var a = {|#0:string.Compare(s, t, true)|};"),
            ExpectedDiagnostics =
            {
                new DiagnosticResult(CultureSensitiveComparisonAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                    .WithLocation(0)
                    .WithArguments(
                        "string.Compare()",
                        "on a Turkish system \"FILE\" and \"file\" are not equal even when ignoring case.",
                        "StringComparison.OrdinalIgnoreCase",
                        "StringComparison.CurrentCultureIgnoreCase"),
            },
        };
        return test.RunAsync();
    }

    [Fact]
    public Task Message_is_general_without_ignore_case()
    {
        var test = new CSharpAnalyzerTest<CultureSensitiveComparisonAnalyzer, DefaultVerifier>
        {
            TestCode = Wrap("var a = {|#0:s.StartsWith(t)|};"),
            ExpectedDiagnostics =
            {
                new DiagnosticResult(CultureSensitiveComparisonAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                    .WithLocation(0)
                    .WithArguments(
                        "string.StartsWith()",
                        "the result changes with the user's language settings.",
                        "StringComparison.Ordinal",
                        "StringComparison.CurrentCulture"),
            },
        };
        return test.RunAsync();
    }

    // ---- Düzeltmeler --------------------------------------------------------

    [Theory]
    [InlineData("var a = [|s.StartsWith(t)|];", "var a = s.StartsWith(t, StringComparison.Ordinal);")]
    [InlineData("var a = [|s.IndexOf(t, 1, 2)|];", "var a = s.IndexOf(t, 1, 2, StringComparison.Ordinal);")]
    [InlineData("var a = [|string.Compare(s, t)|];", "var a = string.Compare(s, t, StringComparison.Ordinal);")]
    [InlineData("var a = [|string.Compare(s, t, true)|];", "var a = string.Compare(s, t, StringComparison.OrdinalIgnoreCase);")]
    [InlineData("var a = [|string.Compare(s, t, false)|];", "var a = string.Compare(s, t, StringComparison.Ordinal);")]
    [InlineData("var a = [|string.Compare(s, 0, t, 0, 3, true)|];", "var a = string.Compare(s, 0, t, 0, 3, StringComparison.OrdinalIgnoreCase);")]
    [InlineData("var a = [|string.Compare(s, t, ignoreCase: true)|];", "var a = string.Compare(s, t, comparisonType: StringComparison.OrdinalIgnoreCase);")]
    [InlineData("var a = [|s.IndexOf(value: t, startIndex: 1)|];", "var a = s.IndexOf(value: t, startIndex: 1, comparisonType: StringComparison.Ordinal);")]
    [InlineData("var a = s?[|.EndsWith(t)|];", "var a = s?.EndsWith(t, StringComparison.Ordinal);")]
    public Task Ordinal_fix(string before, string after) =>
        Fix(before, after, CultureSensitiveComparisonCodeFix.OrdinalKey);

    [Theory]
    [InlineData("var a = [|s.EndsWith(t)|];", "var a = s.EndsWith(t, StringComparison.CurrentCulture);")]
    [InlineData("var a = [|string.Compare(s, t, true)|];", "var a = string.Compare(s, t, StringComparison.CurrentCultureIgnoreCase);")]
    public Task Current_culture_fix(string before, string after) =>
        Fix(before, after, CultureSensitiveComparisonCodeFix.CurrentCultureKey);

    [Fact]
    public Task No_fix_when_ignore_case_is_not_a_constant() =>
        // Değişkene göre Ordinal mı OrdinalIgnoreCase mi olacağını bilemeyiz: uyarı var, düzeltme yok.
        Fix("var a = [|string.Compare(s, t, flag)|];", "var a = [|string.Compare(s, t, flag)|];", CultureSensitiveComparisonCodeFix.OrdinalKey);

    [Fact]
    public Task Fix_without_using_system_writes_full_name()
    {
        var test = new CSharpCodeFixTest<CultureSensitiveComparisonAnalyzer, CultureSensitiveComparisonCodeFix, DefaultVerifier>
        {
            TestCode = "class C { bool M(string s) => [|s.StartsWith(\"a\")|]; }",
            FixedCode = "class C { bool M(string s) => s.StartsWith(\"a\", System.StringComparison.Ordinal); }",
            CodeActionEquivalenceKey = CultureSensitiveComparisonCodeFix.OrdinalKey,
        };
        return test.RunAsync();
    }

    [Fact]
    public Task Fix_all_in_document_fixes_every_call()
    {
        var test = new CSharpCodeFixTest<CultureSensitiveComparisonAnalyzer, CultureSensitiveComparisonCodeFix, DefaultVerifier>
        {
            TestCode = Wrap("var a = [|s.StartsWith(t)|] && [|s.EndsWith(t)|] && [|string.Compare(s, t, true)|] == 0;"),
            FixedCode = Wrap("var a = s.StartsWith(t, StringComparison.Ordinal) && s.EndsWith(t, StringComparison.Ordinal) && string.Compare(s, t, StringComparison.OrdinalIgnoreCase) == 0;"),
            CodeActionEquivalenceKey = CultureSensitiveComparisonCodeFix.OrdinalKey,
        };
        return test.RunAsync();
    }

    // ---- Unity'nin API profilleri -------------------------------------------
    // Unity ".NET Standard 2.1" ya da ".NET Framework" profiliyle derler; düzeltmenin
    // önerdiği overload'lar orada da var olmalı.

    public static TheoryData<string> UnityProfiles => new() { "netstandard2.0", "netstandard2.1", "net472" };

    private static ReferenceAssemblies Profile(string name) => name switch
    {
        "netstandard2.0" => ReferenceAssemblies.NetStandard.NetStandard20,
        "netstandard2.1" => ReferenceAssemblies.NetStandard.NetStandard21,
        _ => ReferenceAssemblies.NetFramework.Net472.Default,
    };

    [Theory]
    [MemberData(nameof(UnityProfiles))]
    public Task Fixes_compile_on_unity_profiles(string profile) =>
        Fix("var a = [|s.IndexOf(t, 1, 2)|] + [|string.Compare(s, 0, t, 0, 3, true)|] + ([|s.StartsWith(t)|] ? 1 : 0);",
            "var a = s.IndexOf(t, 1, 2, StringComparison.Ordinal) + string.Compare(s, 0, t, 0, 3, StringComparison.OrdinalIgnoreCase) + (s.StartsWith(t, StringComparison.Ordinal) ? 1 : 0);",
            CultureSensitiveComparisonCodeFix.OrdinalKey,
            Profile(profile));
}
