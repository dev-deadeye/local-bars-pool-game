using System;
using System.Collections.Generic;
using LocalBarsPool.Rules;
using UnityEngine;

namespace LocalBarsPool.Game
{
    public enum Language { Russian, English }

    /// <summary>
    /// Язык интерфейса. Тексты пишутся парой прямо в коде — L("рус", "eng"): строка и перевод видны вместе и не теряются.
    /// Сообщения судьи переводит RulesText, названия скинов и залов — таблица Title. Смена языка пересобирает экраны.
    /// </summary>
    public static class Loc
    {
        public static Language Current { get; private set; } = Language.Russian;

        public static event Action Changed;

        /// <summary>Язык системы: русский для русской, украинской и белорусской Windows, иначе английский.</summary>
        public static Language System =>
            Application.systemLanguage == SystemLanguage.Russian || Application.systemLanguage == SystemLanguage.Ukrainian ||
            Application.systemLanguage == SystemLanguage.Belarusian ? Language.Russian : Language.English;

        public static void Set(Language language)
        {
            if (Current == language) return;
            Current = language;
            Changed?.Invoke();
        }

        public static bool English => Current == Language.English;

        public static string L(string russian, string english) => English ? english : russian;

        /// <summary>Сообщение судьи (правила пишут по-русски).</summary>
        public static string Rules(string message) => (English ? RulesText.English(message) : message).Replace(" (APA)", "");

        private static readonly Dictionary<string, string> Titles = new Dictionary<string, string>
        {
            ["Синее"] = "Blue", ["Зелёное"] = "Green", ["Бежевое"] = "Beige", ["Бирюзовое"] = "Turquoise",
            ["Орех"] = "Walnut", ["Сапелли"] = "Sapele", ["Чёрный лак"] = "Black lacquer", ["Светлый дуб"] = "Light oak", ["Рустик"] = "Rustic",
            ["Классика"] = "Classic", ["Жёлтый биток"] = "Yellow cue ball", ["Винтаж"] = "Vintage",
            ["Чёрный премиум"] = "Black premium", ["Русский"] = "Russian", ["Бордо"] = "Bordeaux", ["Ночной синий"] = "Midnight blue",
            ["Тёмный бар"] = "Dark bar", ["Турнирная арена"] = "Tournament arena", ["Лофт"] = "Loft",
        };

        /// <summary>Название скина или зала (в каталоге — по-русски).</summary>
        public static string Title(string russian) => English && Titles.TryGetValue(russian, out var english) ? english : russian;
    }
}
