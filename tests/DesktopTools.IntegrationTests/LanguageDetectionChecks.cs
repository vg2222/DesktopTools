using System;
using System.Threading.Tasks;
using DesktopTools.Native;

internal static class LanguageDetectionChecks
{
    internal static Task RunAsync()
    {
        Check("Hello", null);
        Check("12345678901234567890", null);
        Check("The weather is beautiful today. Сегодня прекрасная погода.", null);
        Check("The weather is beautiful today and the sun is shining brightly.", "en");
        Check("Сегодня прекрасная погода, и мы решили отправиться на прогулку в парк.", "ru");
        Check("Les enfants aiment beaucoup jouer dans le jardin avec leurs amis.", "fr");
        Check("The weather is beautiful today and the sun is shining brightly.\nLes enfants aiment beaucoup jouer dans le jardin avec leurs amis.", null);
        return Task.CompletedTask;
    }

    private static void Check(string text, string? expected)
    {
        var actual = ScreenLanguage.Detect(text);
        if (actual != expected)
            throw new InvalidOperationException($"Expected {expected ?? "manual review"}, got {actual ?? "manual review"}.");
    }
}
