using System.Collections.Immutable;
using System.Composition;
using System.Threading;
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
    /// TRI001 için iki düzeltme sunar (editördeki ampul menüsü):
    ///   1) s.ToLower()      → s.ToLowerInvariant()                    — anahtar, dosya adı, komut gibi "makine" metinleri için
    ///   2) s.ToLower()      → s.ToLower(CultureInfo.CurrentCulture)   — kullanıcıya gösterilen metin için; niyeti açıkça yazar
    /// </summary>
    [ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CultureSensitiveCaseCodeFix)), Shared]
    public sealed class CultureSensitiveCaseCodeFix : CodeFixProvider
    {
        public const string InvariantKey = "TRI001.Invariant";
        public const string CurrentCultureKey = "TRI001.CurrentCulture";

        public override ImmutableArray<string> FixableDiagnosticIds =>
            ImmutableArray.Create(CultureSensitiveCaseAnalyzer.DiagnosticId);

        // "Tüm belgede / projede düzelt" seçeneğini Roslyn'in hazır mekanizmasıyla açıyoruz.
        public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

        public override async Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
            if (root == null)
                return;

            var diagnostic = context.Diagnostics[0];

            // Analizör uyarıyı çağrının tamamına (s.ToLower()) koymuştu; o düğümü geri buluyoruz.
            if (!(root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is InvocationExpressionSyntax invocation))
                return;

            var name = GetMethodName(invocation);
            if (name == null)
                return;

            string method = name.Identifier.ValueText; // "ToLower" ya da "ToUpper"

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Use {method}Invariant()",
                    createChangedDocument: ct => UseInvariantAsync(context.Document, root, name, ct),
                    equivalenceKey: InvariantKey),
                diagnostic);

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Pass CultureInfo.CurrentCulture to {method}()",
                    createChangedDocument: ct => PassCurrentCultureAsync(context.Document, root, invocation, ct),
                    equivalenceKey: CurrentCultureKey),
                diagnostic);
        }

        // s.ToLower()  → "ToLower" adını taşıyan düğüm.
        // ToUpper(c)   → (using static System.Char ile) doğrudan isim.
        private static SimpleNameSyntax? GetMethodName(InvocationExpressionSyntax invocation) =>
            invocation.Expression switch
            {
                MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
                SimpleNameSyntax simpleName => simpleName,
                _ => null,
            };

        private static Task<Document> UseInvariantAsync(Document document, SyntaxNode root, SimpleNameSyntax name, CancellationToken ct)
        {
            // Sadece isim token'ını değiştiriyoruz: boşluklar ve yorumlar (trivia) aynen korunur.
            var oldToken = name.Identifier;
            var newToken = SyntaxFactory.Identifier(oldToken.LeadingTrivia, oldToken.ValueText + "Invariant", oldToken.TrailingTrivia);

            var newRoot = root.ReplaceToken(oldToken, newToken);
            return Task.FromResult(document.WithSyntaxRoot(newRoot));
        }

        private static Task<Document> PassCurrentCultureAsync(Document document, SyntaxNode root, InvocationExpressionSyntax invocation, CancellationToken ct)
        {
            // Tam adla yazıp "sadeleştir" işareti koyuyoruz: dosyada zaten
            // using System.Globalization varsa Roslyn bunu CultureInfo.CurrentCulture'a kısaltır.
            var cultureExpression = SyntaxFactory
                .ParseExpression("global::System.Globalization.CultureInfo.CurrentCulture")
                .WithAdditionalAnnotations(Simplifier.Annotation);

            var newArguments = invocation.ArgumentList.AddArguments(SyntaxFactory.Argument(cultureExpression));
            var newRoot = root.ReplaceNode(invocation.ArgumentList, newArguments);
            return Task.FromResult(document.WithSyntaxRoot(newRoot));
        }
    }
}
