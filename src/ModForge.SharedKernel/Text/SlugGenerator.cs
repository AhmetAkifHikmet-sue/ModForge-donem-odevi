using System.Text;
using System.Text.RegularExpressions;

namespace ModForge.SharedKernel.Text;

public static partial class SlugGenerator
{
    private static readonly Dictionary<char, char> CharMap = new()
    {
        ['ç'] = 'c', ['Ç'] = 'c',
        ['ğ'] = 'g', ['Ğ'] = 'g',
        ['ı'] = 'i', ['İ'] = 'i',
        ['ö'] = 'o', ['Ö'] = 'o',
        ['ş'] = 's', ['Ş'] = 's',
        ['ü'] = 'u', ['Ü'] = 'u'
    };

    public static string Generate(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return "item";
        }

        var builder = new StringBuilder(input.Length);
        foreach (var ch in input.Trim())
        {
            builder.Append(CharMap.TryGetValue(ch, out var mapped) ? mapped : char.ToLowerInvariant(ch));
        }

        var normalized = InvalidCharsRegex().Replace(builder.ToString(), "-");
        normalized = MultipleDashRegex().Replace(normalized, "-").Trim('-');
        return string.IsNullOrWhiteSpace(normalized) ? "item" : normalized;
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex InvalidCharsRegex();

    [GeneratedRegex("-{2,}")]
    private static partial Regex MultipleDashRegex();
}
