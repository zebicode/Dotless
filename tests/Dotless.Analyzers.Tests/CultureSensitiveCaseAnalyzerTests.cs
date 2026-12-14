using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Dotless.Analyzers;

namespace Dotless.Analyzers.Tests;

// Test kodunda [| |] arasına alınan yer, analizörün uyarı vermesi beklenen yerdir.
// Hiç [| |] yoksa, o kodda hiç uyarı çıkmaması beklenir.
public class CultureSensitiveCaseAnalyzerTests
{
    private static Task Verify(string body, params DiagnosticResult[] expected)
    {
        var test = new CSharpAnalyzerTest<CultureSensitiveCaseAnalyzer, DefaultVerifier>
        {
            TestCode = $$"""
                using System.Globalization;
                class C
                {
                    void M(string s, char c)
                    {
                        {{body}}
                    }
                }
                """,
        };
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync();
    }

    [Fact]
    public Task String_ToLower_without_culture_is_reported() =>
        Verify("var a = [|s.ToLower()|];");

    [Fact]
    public Task String_ToUpper_without_culture_is_reported() =>
        Verify("var a = [|s.ToUpper()|];");

    [Fact]
    public Task Char_ToUpper_without_culture_is_reported() =>
        Verify("var a = [|char.ToUpper(c)|];");

    [Fact]
    public Task Message_names_the_call_and_the_fix() =>
        Verify("var a = {|#0:s.ToUpper()|};",
            new DiagnosticResult(CultureSensitiveCaseAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                .WithLocation(0)
                .WithArguments("string.ToUpper()", "ToUpperInvariant()"));

    [Theory]
    [InlineData("var a = s.ToLowerInvariant();")]
    [InlineData("var a = s.ToUpperInvariant();")]
    [InlineData("var a = s.ToLower(CultureInfo.InvariantCulture);")]
    [InlineData("var a = s.ToUpper(new CultureInfo(\"tr-TR\"));")]
    [InlineData("var a = char.ToLowerInvariant(c);")]
    [InlineData("var a = char.ToUpper(c, CultureInfo.CurrentCulture);")]
    public Task Explicit_culture_is_not_reported(string code) => Verify(code);

    [Fact]
    public Task Own_method_named_ToLower_is_not_reported()
    {
        var test = new CSharpAnalyzerTest<CultureSensitiveCaseAnalyzer, DefaultVerifier>
        {
            TestCode = """
                class Text { public Text ToLower() => this; }
                class C { void M(Text t) { var a = t.ToLower(); } }
                """,
        };
        return test.RunAsync();
    }
}
