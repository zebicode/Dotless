using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Dotless.Analyzers
{
    /// <summary>
    /// TRI001: Kültür belirtmeden yapılan büyük/küçük harf dönüşümlerini bulur.
    ///
    /// Neden sorun? "FILE".ToLower() İngilizce bir bilgisayarda "file" verir,
    /// Türkçe bir bilgisayarda ise "fıle" (noktasız ı). Kod aynı, sonuç
    /// kullanıcının dil ayarına göre değişiyor: anahtar, dosya adı, komut
    /// karşılaştırmalarında bu sessizce hata çıkarır.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class CultureSensitiveCaseAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "TRI001";

        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            id: DiagnosticId,
            title: "Case conversion depends on the current culture",
            messageFormat: "'{0}' uses the current culture; on a Turkish system 'i' and 'I' convert differently. Use '{1}' for identifiers, or pass a CultureInfo for user-facing text.",
            category: "Globalization",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "On tr-TR and az-AZ cultures, ToUpper('i') is 'İ' and ToLower('I') is 'ı'. Culture-less case conversions silently break comparisons, keys and file names.");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            // Üretilmiş kodu (ör. *.g.cs) atla, analizi paralel çalıştır.
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            // Sözdizimi ağacı yerine "operation" katmanını kullanıyoruz: burada her
            // çağrının hangi metoda gittiği derleyici tarafından zaten çözülmüş olur.
            context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var invocation = (IInvocationOperation)context.Operation;
            var method = invocation.TargetMethod;

            if (method.Name != "ToLower" && method.Name != "ToUpper")
                return;

            var type = method.ContainingType.SpecialType;
            bool isProblematic =
                // "abc".ToLower()  — string'in parametresiz hali
                (type == SpecialType.System_String && method.Parameters.Length == 0) ||
                // char.ToLower(c)  — char'ın tek parametreli statik hali
                (type == SpecialType.System_Char && method.IsStatic && method.Parameters.Length == 1);

            if (!isProblematic)
                return;

            string typeName = type == SpecialType.System_String ? "string" : "char";
            string called = $"{typeName}.{method.Name}()";
            string suggestion = $"{method.Name}Invariant()";

            context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.Syntax.GetLocation(), called, suggestion));
        }
    }
}
