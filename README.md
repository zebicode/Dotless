# Dotless

[![CI](https://github.com/zebicode/Dotless/actions/workflows/ci.yml/badge.svg)](https://github.com/zebicode/Dotless/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/zebicode/Dotless)](https://github.com/zebicode/Dotless/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**A Roslyn analyzer that catches the Turkish-I bug in C# — in Unity, Rider and Visual Studio.**

> 🇹🇷 [Türkçe özet aşağıda.](#türkçe)

## The bug: your sword disappears in Turkey

```csharp
var items = new Dictionary<string, int> { { "item_sword", 10 } };

bool HasItem(string code) => items.ContainsKey(code.ToLower());

HasItem("ITEM_SWORD");
```

| Device language | `"ITEM_SWORD".ToLower()` | `HasItem("ITEM_SWORD")` |
|---|---|---|
| English | `item_sword` | `true` |
| **Turkish** | **`ıtem_sword`** (dotless ı) | **`false`** |

Turkish has four letters where English has two: `i İ` and `ı I`. When you call
`ToLower()` or `ToUpper()` without a culture, .NET uses the **device's** language,
so the same code gives different results on a Turkish phone. Item lookups, save
keys, file names, commands and enum parsing break silently, and only for players
whose phone is set to Turkish (or Azerbaijani).

The output above is real: it comes from running this code inside Unity
with the culture set to `tr-TR`.

## What Dotless does

It warns you at compile time, wherever the bug can happen:

```
Envanter.cs(14,65): warning TRI001: 'string.ToLower()' uses the current culture;
on a Turkish system 'i' and 'I' convert differently. Use 'ToLowerInvariant()' for
identifiers, or pass a CultureInfo for user-facing text.
```

…and, in Rider and Visual Studio, fixes it for you with one click:

| Fix | Before | After | Use it for |
|---|---|---|---|
| **Use ToLowerInvariant()** | `s.ToLower()` | `s.ToLowerInvariant()` | Keys, IDs, file names, commands: text for the machine |
| **Pass CultureInfo.CurrentCulture** | `s.ToLower()` | `s.ToLower(CultureInfo.CurrentCulture)` | Text shown to the player; your intent is now explicit |

Both fixes work on `string` and `char`, and support **Fix all in document / project**.

## Rules

| ID | Flags | Severity |
|---|---|---|
| `TRI001` | `string.ToLower()`, `string.ToUpper()`, `char.ToLower(c)`, `char.ToUpper(c)` without a culture | Warning |
| `TRI002` *(coming in 0.2.0)* | `StartsWith`, `EndsWith`, `IndexOf`, `LastIndexOf` and `string.Compare` without a `StringComparison` | Warning |

Not flagged, because the culture is already a conscious choice:
`ToLowerInvariant()`, `ToUpperInvariant()`, `ToLower(CultureInfo)`, `ToUpper(CultureInfo)`,
and your own methods that happen to be called `ToLower`.

### TRI002: comparisons that depend on the player's language

These `string` methods compare using the current culture unless you pass a
`StringComparison`. Measured in Unity 6 (Mono):

| Code | English | Turkish | Danish |
|---|---|---|---|
| `string.Compare("FILE", "file", true)` | `0` (equal) | `-1` (**not equal**) | `0` |
| `"aab".StartsWith("a")` | `true` | `true` | **`false`** |

One click fixes it:

| Fix | Before | After | Use it for |
|---|---|---|---|
| **Use StringComparison.Ordinal** | `s.StartsWith("/give")` | `s.StartsWith("/give", StringComparison.Ordinal)` | Keys, commands, file names |
| | `string.Compare(a, b, true)` | `string.Compare(a, b, StringComparison.OrdinalIgnoreCase)` | |
| **Use StringComparison.CurrentCulture** | `string.Compare(a, b)` | `string.Compare(a, b, StringComparison.CurrentCulture)` | Sorting names shown to the player; same behavior, intent now explicit |

Not flagged, because they are already ordinal (culture-independent):
`Equals`, `==`, `Contains`, `Replace`, and the `char` overloads such as `IndexOf('x')`.
When `ignoreCase` is a variable rather than `true`/`false`, the warning has no automatic fix:
Dotless can't tell which of `Ordinal` and `OrdinalIgnoreCase` you meant.

## Install

Download the latest version from the [**Releases page**](https://github.com/zebicode/Dotless/releases/latest).

### Unity (2020.2 or newer)

**Easiest:** download `Dotless-<version>.unitypackage` and double-click it, or use
*Assets → Import Package → Custom Package…*, then press **Import**. That's it: the
analyzer arrives already configured, and warnings appear in the Console the next
time your scripts compile.

<details>
<summary>Manual setup (if you only have the DLL)</summary>

1. Copy `Dotless.Analyzers.dll` into your project's `Assets` folder (for example `Assets/Plugins/Dotless/`).
2. Select it in the Project window, and in the Inspector **untick every platform** under *Select platforms for plugin*. It is a compiler plugin, not part of your game.
3. At the bottom of the Inspector, open the **Asset Labels** menu and add the label `RoslynAnalyzer`.

</details>

An analyzer placed outside any `.asmdef` folder checks every script in the
project; placed inside one, it checks that assembly only.

Unity's own compiler does not run code fixes. Open your scripts in Rider or Visual
Studio to get the one-click fixes.

### .NET projects

Download `Dotless-<version>.zip`, extract it, and reference both DLLs as analyzers
in your `.csproj`:

```xml
<ItemGroup>
  <Analyzer Include="path/to/Dotless.Analyzers.dll" />
  <Analyzer Include="path/to/Dotless.CodeFixes.dll" />
</ItemGroup>
```

## Build from source

Requires the .NET 8 SDK.

```bash
git clone https://github.com/zebicode/Dotless.git
cd Dotless
dotnet build -c Release
dotnet test
```

The tests run every rule and every fix against real C# code. The DLLs end up in
`src/Dotless.Analyzers/bin/Release/netstandard2.0/` and
`src/Dotless.CodeFixes/bin/Release/netstandard2.0/`.

The analyzer is deliberately built against **Microsoft.CodeAnalysis 3.8**, the
version Unity loads, so the same DLL works in Unity, Rider, Visual Studio and
`dotnet build`.

## How it is built

| Project | What it is |
|---|---|
| `src/Dotless.Analyzers` | Finds the problems. Uses Roslyn's operation API, so it knows which method a call really resolves to. |
| `src/Dotless.CodeFixes` | Fixes them. Kept separate because it needs Roslyn's Workspaces layer, which Unity and the command-line compiler do not have. |
| `tests/Dotless.Analyzers.Tests` | xUnit tests using `Microsoft.CodeAnalysis.Testing`: each test states the code, where the warning must appear, and what the fixed code must look like. |

## Contributing

Issues and pull requests are welcome, especially real-world cases of the Turkish-I
bug that Dotless misses. Every new rule or fix should come with tests for what it
flags and what it must leave alone.

## License

[MIT](LICENSE) © 2026 zebicode

---

## Türkçe

**Dotless**, C# kodundaki "Türkçe İ" hatasını derleme sırasında yakalayan bir Roslyn analizörüdür.

`"ITEM_SWORD".ToLower()` İngilizce bir cihazda `item_sword`, Türkçe bir cihazda
`ıtem_sword` verir. Kültür belirtilmeyen büyük/küçük harf dönüşümleri bu yüzden
sözlük aramalarını, kayıt anahtarlarını, dosya adlarını ve komutları yalnızca
Türkçe cihazlarda, sessizce bozar.

Dotless bu çağrıları uyarı olarak gösterir (`TRI001`). Rider ve Visual Studio'da tek
tıkla düzeltir: makine metinleri için `ToLowerInvariant()`, oyuncuya gösterilen
metinler için `ToLower(CultureInfo.CurrentCulture)`.

0.2.0 ile gelecek `TRI002` kuralı, `StringComparison` belirtilmeden yapılan
`StartsWith`, `EndsWith`, `IndexOf`, `LastIndexOf` ve `string.Compare` çağrılarını
yakalar. Örneğin Türkçe cihazda `string.Compare("FILE", "file", true)` eşit çıkmaz.
Düzeltme olarak `StringComparison.Ordinal` (ya da `OrdinalIgnoreCase`) önerir.

Unity'de kullanmak için `Dotless.Analyzers.dll` dosyasını `Assets` altına koyun,
Inspector'da tüm platformların işaretini kaldırın ve dosyaya `RoslynAnalyzer`
etiketini ekleyin. En kolayı: [Releases](https://github.com/zebicode/Dotless/releases/latest) sayfasından `.unitypackage` dosyasını indirip Unity'ye içe aktarmak; ayar gerekmez.
