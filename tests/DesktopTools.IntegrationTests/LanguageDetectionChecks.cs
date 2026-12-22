using System;
using System.Threading.Tasks;
using DesktopTools.Native;

internal static class LanguageDetectionChecks
{
    internal static Task RunAsync()
    {
        Check("Hello", "en");
        Check("OK", null);
        Check("Open the window!", "en");
        Check("Настройки", "ru");
        Check("Открыть файл", "ru");
        Check("Привіт!", "uk");
        Check("Bonjour", "fr");
        Check("Hola mundo", "es");
        Check("Einstellungen", "de");
        Check("你好", "zh");
        Check("ユーザーを追加", "ja");
        Check("새로고침", "ko");
        Check("Україна", "uk");
        Check("123\0Hello", null);
        Check("Настройки https://example.com/help?id=123", "ru");
        Check("user@example.com 123456", null);
        Check("Hola hello", null);
        Check("Сегодня прекрасная погода, и мы решили отправиться на прогулку в парк. Ctrl", "ru");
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
