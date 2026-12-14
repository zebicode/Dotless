using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Dotless.Analyzers
{
    /// <summary>
    /// TRI002: StringComparison belirtmeden yapılan string karşılaştırmalarını bulur.
    ///
    /// Neden sorun? StartsWith, EndsWith, IndexOf, LastIndexOf ve string.Compare
    /// varsayılan olarak kullanıcının dil ayarına göre karşılaştırır:
    ///   - Türkçe sistemde string.Compare("FILE", "file", true) eşit çıkmaz (I ≠ ı).
    ///   - Danca sistemde "aab".StartsWith("a") false döner ("aa" tek harf sayılır).
    ///   - .NET 5+ (ICU) üzerinde "abc".IndexOf("\0") 0 döner (Unity/Mono'da -1); ordinal karşılaştırmada -1.
    ///
    /// Not: Equals, Contains, Replace ve == zaten ordinal'dir (kültürden bağımsız),
    /// bu yüzden bu kural onlara dokunmaz.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class CultureSensitiveComparisonAnalyzer : DiagnosticAnalyzer
    {
        public const string DiagnosticId = "TRI002";

        // Kod düzeltmesine analizörün kararını aktaran anahtarlar (Diagnostic.Properties).
        // Düzeltme bunlar yoksa hiçbir şey önermez.
        public const string OrdinalProperty = "Ordinal";             // "Ordinal" ya da "OrdinalIgnoreCase"
        public const string CultureProperty = "Culture";             // "CurrentCulture" ya da "CurrentCultureIgnoreCase"
        public const string IgnoreCaseArgumentProperty = "IgnoreCaseArgument"; // değiştirilecek bool argümanın sırası, yoksa "-1"

        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            id: DiagnosticId,
            title: "String comparison depends on the current culture",
            messageFormat: "'{0}' compares using the current culture: {1} Use {2} for identifiers, or {3} for text shown to users.",
            category: "Globalization",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "StartsWith, EndsWith, IndexOf, LastIndexOf and string.Compare use culture-sensitive rules unless a StringComparison is passed. On a Turkish system 'FILE' and 'file' do not match ignoring case; on a Danish system \"aab\".StartsWith(\"a\") is false. Pass StringComparison.Ordinal for keys, commands and file names.");

        private const string IgnoreCaseReason = "on a Turkish system \"FILE\" and \"file\" are not equal even when ignoring case.";
        private const string DefaultReason = "the result changes with the user's language settings.";

        private static readonly ImmutableHashSet<string> InstanceMethods =
            ImmutableHashSet.Create("StartsWith", "EndsWith", "IndexOf", "LastIndexOf");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterCompilationStartAction(start =>
            {
                // Bu türler derlemede yoksa (çok sıra dışı bir hedef) kuralı hiç çalıştırma.
                var stringComparison = start.Compilation.GetTypeByMetadataName("System.StringComparison");
                var cultureInfo = start.Compilation.GetTypeByMetadataName("System.Globalization.CultureInfo");
                var compareOptions = start.Compilation.GetTypeByMetadataName("System.Globalization.CompareOptions");
                if (stringComparison == null)
                    return;

                start.RegisterOperationAction(
                    ctx => AnalyzeInvocation(ctx, stringComparison, cultureInfo, compareOptions),
                    OperationKind.Invocation);
            });
        }

        private static void AnalyzeInvocation(
            OperationAnalysisContext context,
            INamedTypeSymbol stringComparison,
            INamedTypeSymbol? cultureInfo,
            INamedTypeSymbol? compareOptions)
        {
            var invocation = (IInvocationOperation)context.Operation;
            var method = invocation.TargetMethod;

            if (method.ContainingType.SpecialType != SpecialType.System_String)
                return;

            bool isCandidate = method.IsStatic
                ? method.Name == "Compare"
                : InstanceMethods.Contains(method.Name);
            if (!isCandidate || method.Parameters.Length == 0)
                return;

            // IndexOf('x') gibi char sürümleri zaten ordinal: ilk parametre string olmalı.
            if (method.Parameters[0].Type.SpecialType != SpecialType.System_String)
                return;

            // Karşılaştırma şekli zaten açıkça yazılmışsa (StringComparison, CultureInfo,
            // CompareOptions) geliştirici bilerek seçmiş demektir: dokunma.
            foreach (var parameter in method.Parameters)
            {
                var t = parameter.Type;
                if (SymbolEqualityComparer.Default.Equals(t, stringComparison) ||
                    SymbolEqualityComparer.Default.Equals(t, cultureInfo) ||
                    SymbolEqualityComparer.Default.Equals(t, compareOptions))
                    return;
            }

            // string.Compare(a, b, ignoreCase) — son parametre bool.
            var ignoreCaseParameter = method.Parameters.Last().Type.SpecialType == SpecialType.System_Boolean
                ? method.Parameters.Last()
                : null;

            bool? ignoreCase = false;
            IArgumentOperation? ignoreCaseArgument = null;
            if (ignoreCaseParameter != null)
            {
                ignoreCaseArgument = invocation.Arguments.FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.Parameter, ignoreCaseParameter));
                var constant = ignoreCaseArgument?.Value.ConstantValue;
                ignoreCase = constant is { HasValue: true, Value: bool b } ? b : (bool?)null;
            }

            string called = $"string.{method.Name}()";
            string reason = ignoreCase == false ? DefaultReason : IgnoreCaseReason;

            string ordinal = ignoreCase switch { true => "OrdinalIgnoreCase", false => "Ordinal", null => "Ordinal(IgnoreCase)" };
            string culture = ignoreCase switch { true => "CurrentCultureIgnoreCase", false => "CurrentCulture", null => "CurrentCulture(IgnoreCase)" };

            // Düzeltme ancak: bool sabitse (true/false) VE aynı metodun StringComparison
            // alan bir sürümü bu hedef platformda gerçekten varsa önerilir.
            var properties = ImmutableDictionary<string, string?>.Empty;
            if (ignoreCase != null &&
                HasComparisonOverload(method, ignoreCaseParameter, stringComparison) &&
                TryGetArgumentIndex(invocation, ignoreCaseArgument, out int argumentIndex))
            {
                properties = properties
                    .Add(OrdinalProperty, ordinal)
                    .Add(CultureProperty, culture)
                    .Add(IgnoreCaseArgumentProperty, argumentIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.Syntax.GetLocation(),
                properties,
                called,
                reason,
                "StringComparison." + ordinal,
                "StringComparison." + culture));
        }

        /// <summary>
        /// ignoreCase argümanının kaynak koddaki sırasını bulur (yoksa -1).
        /// Beklenmedik bir sözdizimiyle karşılaşırsa false döner: o zaman düzeltme önerilmez.
        /// </summary>
        private static bool TryGetArgumentIndex(IInvocationOperation invocation, IArgumentOperation? argument, out int index)
        {
            index = -1;
            if (argument == null)
                return true;

            if (argument.Syntax is ArgumentSyntax argumentSyntax &&
                invocation.Syntax is InvocationExpressionSyntax invocationSyntax)
            {
                index = invocationSyntax.ArgumentList.Arguments.IndexOf(argumentSyntax);
            }

            return index >= 0;
        }

        /// <summary>
        /// Aynı adlı, aynı parametreli (ignoreCase bool'u hariç) ve sonunda StringComparison
        /// alan bir string metodu var mı? Örn. IndexOf(string, int) → IndexOf(string, int, StringComparison).
        /// </summary>
        private static bool HasComparisonOverload(IMethodSymbol method, IParameterSymbol? ignoreCaseParameter, INamedTypeSymbol stringComparison)
        {
            var wanted = new List<ITypeSymbol>();
            foreach (var p in method.Parameters)
            {
                if (!SymbolEqualityComparer.Default.Equals(p, ignoreCaseParameter))
                    wanted.Add(p.Type);
            }
            wanted.Add(stringComparison);

            foreach (var candidate in method.ContainingType.GetMembers(method.Name).OfType<IMethodSymbol>())
            {
                if (candidate.IsStatic != method.IsStatic || candidate.Parameters.Length != wanted.Count)
                    continue;

                bool same = true;
                for (int i = 0; i < wanted.Count && same; i++)
                    same = SymbolEqualityComparer.Default.Equals(candidate.Parameters[i].Type, wanted[i]);

                if (same)
                    return true;
            }

            return false;
        }
    }
}
