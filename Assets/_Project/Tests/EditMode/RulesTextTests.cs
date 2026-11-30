using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using LocalBarsPool.Rules;
using NUnit.Framework;

namespace LocalBarsPool.Tests
{
    public class RulesTextTests
    {
        private static readonly Regex Cyrillic = new Regex("[А-Яа-яЁё]");

        private static string Here([CallerFilePath] string path = "") => path;

        // Каждая русская строка сообщений в коде правил (кроме исключений) после перевода — без кириллицы.
        // Интерполированные строки режем по {…}: дыры — числа и уже переведённые подстановки.
        [Test]
        public void EveryRulesMessageHasAnEnglishTranslation()
        {
            string rules = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here()), "..", "..", "Scripts", "Rules"));
            Assert.IsTrue(Directory.Exists(rules), rules);
            int checkedCount = 0;
            foreach (var file in Directory.GetFiles(rules, "*.cs").Where(f => !f.EndsWith("RulesText.cs")))
                foreach (var line in File.ReadAllLines(file))
                {
                    string code = line.Trim();
                    if (code.StartsWith("//") || code.Contains("throw new")) continue;
                    foreach (System.Text.RegularExpressions.Match literal in Regex.Matches(code, "\\$?\"((?:[^\"\\\\]|\\\\.)*)\""))
                        foreach (var fragment in Regex.Split(literal.Groups[1].Value, "\\{[^}]*\\}"))
                        {
                            if (!Cyrillic.IsMatch(fragment)) continue;
                            checkedCount++;
                            string english = RulesText.English(fragment);
                            Assert.IsFalse(Cyrillic.IsMatch(english), $"Нет перевода: «{fragment}» → «{english}» ({Path.GetFileName(file)})");
                        }
                }
            Assert.Greater(checkedCount, 30);
        }

        [Test]
        public void TranslationKeepsNumbersAndNames()
        {
            Assert.AreEqual("Pocketed: 2. Score 5:3.", RulesText.English("Забито: 2. Счёт 5:3."));
            Assert.AreEqual("Foul: wrong ball hit first. The opponent has ball in hand anywhere.",
                RulesText.English("Фол: первым задет чужой шар. Соперник ставит биток куда угодно."));
        }
    }
}
