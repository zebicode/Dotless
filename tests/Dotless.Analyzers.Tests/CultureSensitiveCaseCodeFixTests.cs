using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Dotless.CodeFixes;

namespace Dotless.Analyzers.Tests;

// Her test: önce kodu (uyarının yeri [| |] ile işaretli), sonra düzeltme uygulanınca
// beklenen kodu verir. Test çerçevesi düzeltmeyi gerçekten uygular ve sonucu karşılaştırır.
public class CultureSensitiveCaseCodeFixTests
{
    private static Task Fix(string before, string after, string equivalenceKey)
    {
        var test = new CSharpCodeFixTest<CultureSensitiveCaseAnalyzer, CultureSensitiveCaseCodeFix, DefaultVerifier>
        {
            TestCode = Wrap(before),
            FixedCode = Wrap(after),
            CodeActionEquivalenceKey = equivalenceKey,
        };
        return test.RunAsync();
    }

    private static string Wrap(string body) => $$"""
        using System.Globalization;
        class C
        {
            void M(string s, char c)
            {
                {{body}}
            }
        }
        """;

    [Theory]
    [InlineData("var a = [|s.ToLower()|];", "var a = s.ToLowerInvariant();")]
    [InlineData("var a = [|s.ToUpper()|];", "var a = s.ToUpperInvariant();")]
    [InlineData("var a = [|char.ToUpper(c)|];", "var a = char.ToUpperInvariant(c);")]
    public Task Invariant_fix(string before, string after) =>
        Fix(before, after, CultureSensitiveCaseCodeFix.InvariantKey);

    [Theory]
    [InlineData("var a = [|s.ToLower()|];", "var a = s.ToLower(CultureInfo.CurrentCulture);")]
    [InlineData("var a = [|char.ToUpper(c)|];", "var a = char.ToUpper(c, CultureInfo.CurrentCulture);")]
    public Task Current_culture_fix(string before, string after) =>
        Fix(before, after, CultureSensitiveCaseCodeFix.CurrentCultureKey);

    [Fact]
    public Task Invariant_fix_keeps_chained_calls_and_comments() =>
        Fix("var a = [|s.Trim().ToLower()|] /* anahtar */;",
            "var a = s.Trim().ToLowerInvariant() /* anahtar */;",
            CultureSensitiveCaseCodeFix.InvariantKey);

    [Fact]
    public Task Current_culture_fix_without_using_writes_full_name()
    {
        // Dosyada "using System.Globalization" yoksa kısaltılamaz; tam ad kalmalı.
        var test = new CSharpCodeFixTest<CultureSensitiveCaseAnalyzer, CultureSensitiveCaseCodeFix, DefaultVerifier>
        {
            TestCode = "class C { string M(string s) => [|s.ToLower()|]; }",
            FixedCode = "class C { string M(string s) => s.ToLower(System.Globalization.CultureInfo.CurrentCulture); }",
            CodeActionEquivalenceKey = CultureSensitiveCaseCodeFix.CurrentCultureKey,
        };
        return test.RunAsync();
    }

    [Fact]
    public Task Fix_all_in_document_fixes_every_call()
    {
        var test = new CSharpCodeFixTest<CultureSensitiveCaseAnalyzer, CultureSensitiveCaseCodeFix, DefaultVerifier>
        {
            TestCode = Wrap("var a = [|s.ToLower()|] + [|s.ToUpper()|];"),
            FixedCode = Wrap("var a = s.ToLowerInvariant() + s.ToUpperInvariant();"),
            CodeActionEquivalenceKey = CultureSensitiveCaseCodeFix.InvariantKey,
        };
        return test.RunAsync();
    }
}
