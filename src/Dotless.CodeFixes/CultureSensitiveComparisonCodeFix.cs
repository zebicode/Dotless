using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;
using Dotless.Analyzers;

namespace Dotless.CodeFixes
{
    /// <summary>
    /// TRI002 için iki düzeltme sunar:
    ///   1) s.StartsWith("a")          → s.StartsWith("a", StringComparison.Ordinal)
    ///      string.Compare(a, b, true) → string.Compare(a, b, StringComparison.OrdinalIgnoreCase)
    ///      — anahtar, komut, dosya adı gibi "makine" metinleri için.
    ///   2) Aynısı StringComparison.CurrentCulture(IgnoreCase) ile — kullanıcıya gösterilen
    ///      metni sıralarken/ararken; davranış aynı kalır ama niyet açıkça yazılmış olur.
    ///
    /// Hangi değerin yazılacağına analizör karar verir (Diagnostic.Properties); burada sadece uygulanır.
    /// </summary>
    [ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CultureSensitiveComparisonCodeFix)), Shared]
    public sealed class CultureSensitiveComparisonCodeFix : CodeFixProvider
    {
        public const string OrdinalKey = "TRI002.Ordinal";
        public const string CurrentCultureKey = "TRI002.CurrentCulture";

        public override ImmutableArray<string> FixableDiagnosticIds =>
            ImmutableArray.Create(CultureSensitiveComparisonAnalyzer.DiagnosticId);

        public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

        public override async Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            var diagnostic = context.Diagnostics[0];
            var props = diagnostic.Properties;

            // Analizör düzeltilebilir bulmadıysa (ör. ignoreCase bir değişken) bu anahtarlar yok.
            if (!props.TryGetValue(CultureSensitiveComparisonAnalyzer.OrdinalProperty, out var ordinal) || ordinal == null ||
                !props.TryGetValue(CultureSensitiveComparisonAnalyzer.CultureProperty, out var culture) || culture == null ||
                !props.TryGetValue(CultureSensitiveComparisonAnalyzer.IgnoreCaseArgumentProperty, out var indexText) ||
                !int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ignoreCaseIndex))
                return;

            var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
            if (!(root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is InvocationExpressionSyntax invocation))
                return;

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Use StringComparison.{ordinal}",
                    createChangedDocument: _ => Task.FromResult(Apply(context.Document, root, invocation, ordinal, ignoreCaseIndex)),
                    equivalenceKey: OrdinalKey),
                diagnostic);

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Use StringComparison.{culture} (keep current behavior)",
                    createChangedDocument: _ => Task.FromResult(Apply(context.Document, root, invocation, culture, ignoreCaseIndex)),
                    equivalenceKey: CurrentCultureKey),
                diagnostic);
        }

        private static Document Apply(Document document, SyntaxNode root, InvocationExpressionSyntax invocation, string member, int ignoreCaseIndex)
        {
            // Tam adla yazıp sadeleştirme işareti koyuyoruz: "using System;" varsa StringComparison.X'e kısalır.
            var comparison = SyntaxFactory
                .ParseExpression("global::System.StringComparison." + member)
                .WithAdditionalAnnotations(Simplifier.Annotation);

            var arguments = invocation.ArgumentList.Arguments;
            SeparatedSyntaxList<ArgumentSyntax> newArguments;

            if (ignoreCaseIndex >= 0)
            {
                // string.Compare(a, b, true) → bool'un yerine StringComparison koy.
                // "ignoreCase: true" diye yazılmışsa parametre adını da düzelt.
                var old = arguments[ignoreCaseIndex];
                var replacement = old.WithExpression(comparison.WithTriviaFrom(old.Expression));
                if (old.NameColon != null)
                    replacement = replacement.WithNameColon(old.NameColon.WithName(SyntaxFactory.IdentifierName("comparisonType")));

                newArguments = arguments.Replace(old, replacement);
            }
            else
            {
                // s.StartsWith("a") → sona ekle. Önceki argümanlar adlıysa bunu da adlı yaz.
                var argument = SyntaxFactory.Argument(comparison);
                if (arguments.Any(a => a.NameColon != null))
                    argument = argument.WithNameColon(SyntaxFactory.NameColon("comparisonType"));

                newArguments = arguments.Add(argument);
            }

            var newRoot = root.ReplaceNode(invocation.ArgumentList, invocation.ArgumentList.WithArguments(newArguments));
            return document.WithSyntaxRoot(newRoot);
        }
    }
}
