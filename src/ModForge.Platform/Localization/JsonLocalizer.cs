using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ModForge.SharedKernel.Constants;

namespace ModForge.Platform.Localization;

public interface ILocalizer
{
    string CurrentLanguage { get; }
    string Get(string key, string? language = null);
}

public sealed class JsonLocalizer(IHttpContextAccessor httpContextAccessor) : ILocalizer
{
    private static readonly Dictionary<string, Dictionary<string, string>> Resources = LoadResources();

    public string CurrentLanguage
    {
        get
        {
            var header = httpContextAccessor.HttpContext?.Request.Headers.AcceptLanguage.ToString();
            if (!string.IsNullOrWhiteSpace(header) && header.StartsWith("en", StringComparison.OrdinalIgnoreCase))
            {
                return SupportedLanguages.English;
            }

            return SupportedLanguages.Turkish;
        }
    }

    public string Get(string key, string? language = null)
    {
        var lang = string.IsNullOrWhiteSpace(language) ? CurrentLanguage : language.ToLowerInvariant();
        if (Resources.TryGetValue(lang, out var dictionary) && dictionary.TryGetValue(key, out var value))
        {
            return value;
        }

        if (Resources.TryGetValue(SupportedLanguages.English, out var fallback) && fallback.TryGetValue(key, out var fbValue))
        {
            return fbValue;
        }

        return key;
    }

    private static Dictionary<string, Dictionary<string, string>> LoadResources()
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var assembly = Assembly.GetExecutingAssembly();

        foreach (var lang in SupportedLanguages.All)
        {
            var resourceName = $"ModForge.Platform.Localization.Resources.Messages.{lang}.json";
            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                continue;
            }

            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            if (data is not null)
            {
                result[lang] = data;
            }
        }

        return result;
    }
}
