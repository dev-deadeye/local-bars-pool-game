using System.Collections.Generic;

namespace LocalBarsPool.Rules
{
    /// <summary>
    /// Английский для сообщений судьи. Правила пишут вердикт по-русски (так их проще сверять с текстами МКП и WPA),
    /// а интерфейс на английском переводит его заменой фраз: длинные фразы раньше коротких, числа и знаки остаются.
    /// Тест проверяет, что после перевода ни одной строки правил не остаётся кириллицы.
    /// </summary>
    public static class RulesText
    {
        private static readonly (string ru, string en)[] Phrases =
        {
            ("Восьмёрка на разбое с фолом: соперник выставляет её и ставит биток за линию дома или разбивает заново.",
                "8-ball on a foul break: the opponent spots it and takes ball in hand behind the head string, or re-breaks."),
            ("Восьмёрка с разбоя: выставить её и продолжить или разбить заново.", "8-ball on the break: spot it and continue, or re-break."),
            ("Фол на разбое: соперник принимает позицию или ставит биток за линию дома.",
                "Foul on the break: the opponent accepts the table or takes ball in hand behind the head string."),
            ("Неправильный разбой: меньше четырёх шаров у бортов. Соперник выбирает.",
                "Illegal break: fewer than four balls reached a cushion. The opponent chooses."),
            ("Шар с разбоя, стол открыт, удар продолжается.", "Ball down on the break, table open, keep shooting."),
            ("С разбоя ничего не упало, стол открыт.", "Nothing down on the break, table open."),
            ("Забит свой шар, удар продолжается.", "Own ball down, keep shooting."),
            ("Заказ не выполнен, ход переходит.", "Call missed, turn passes."),
            ("Ничего не забито, удар переходит сопернику.", "Nothing pocketed, turn passes to the opponent."),
            ("Ничего не забито, ход переходит.", "Nothing pocketed, turn passes."),
            (". Соперник ставит биток куда угодно.", ". The opponent has ball in hand anywhere."),
            (". Соперник снимает любой шар себе на полку.", ". The opponent takes any ball to their shelf."),
            ("удар не завершён: после соударения ни шар в лузе, ни нужные касания бортов и центральной линии",
                "incomplete shot: after contact no ball was pocketed and the required cushion and centre-line contacts were not made"),
            ("неправильный разбой: ничего не забито и к бортам мало шаров", "illegal break: nothing pocketed and too few balls reached a cushion"),
            ("после касания ни один шар не дошёл до борта", "no ball reached a cushion after contact"),
            ("биток в лузе при игре восьмёрки (APA)", "cue ball scratched while shooting the 8-ball (APA)"),
            ("восьмёрка с разбоя вместе с битком (APA)", "8-ball on the break with a scratch (APA)"),
            ("восьмёрка с разбоя (APA)", "8-ball on the break (APA)"),
            ("восьмёрка забита раньше своих шаров", "8-ball pocketed before the group was cleared"),
            ("восьмёрка упала не в заказанную лузу", "8-ball went into an uncalled pocket"),
            ("восьмёрка забита с фолом: ", "8-ball pocketed on a foul: "),
            ("восьмёрка вылетела со стола", "8-ball left the table"),
            ("восьмёрка забита", "8-ball pocketed"),
            ("биток не коснулся ни одного шара", "the cue ball hit no ball"),
            ("биток в лузе или за бортом", "cue ball pocketed or off the table"),
            ("первым задет чужой шар", "wrong ball hit first"),
            ("шар вылетел со стола", "a ball left the table"),
            ("шар вылетел за борт", "a ball jumped off the table"),
            ("Партия окончена, ", "Frame over, "),
            (". Победил игрок ", ". Winner: player "),
            ("проигрыш: ", "loss: "),
            ("Группы: ", "Groups: "),
            ("сплошные", "solids"),
            ("полосатые", "stripes"),
            ("Забито: ", "Pocketed: "),
            (". Счёт ", ". Score "),
            ("Партия: ", "Frame: "),
            ("Штраф: ", "Penalty: "),
            ("Фол: ", "Foul: "),
            (" (п. ", " (rule "),
            // Почему хост не принял действие гостя (MatchLog.Validate).
            ("штрафной шар сейчас не снимают", "no penalty ball to take now"),
            ("сюда биток ставить нельзя", "the cue ball cannot be placed there"),
            ("бить можно только битком", "only the cue ball may be struck"),
            ("сначала нужно решение", "a decision is needed first"),
            ("нужно заказать лузу", "a pocket must be called"),
            ("сейчас не твой ход", "it is not your turn"),
            ("неизвестное действие", "unknown action"),
            ("такого варианта нет", "no such option"),
            ("нет такого игрока", "no such player"),
            ("партия ещё идёт", "the frame is still on"),
            ("партия окончена", "the frame is over"),
            ("такого битка нет", "no such cue ball"),
            ("такого шара нет", "no such ball"),
            ("неверный заказ", "invalid call"),
            ("матч окончен", "the match is over"),
            ("неверный удар", "invalid shot"),
            ("решать нечего", "nothing to decide"),
        };

        /// <summary>Сообщение судьи по-английски.</summary>
        public static string English(string russian)
        {
            if (string.IsNullOrEmpty(russian)) return russian;
            string text = russian;
            foreach (var (ru, en) in Phrases) text = text.Replace(ru, en);
            return text;
        }

        /// <summary>Все русские фразы таблицы — для теста полноты.</summary>
        public static IEnumerable<string> Known
        {
            get
            {
                foreach (var (ru, _) in Phrases) yield return ru;
            }
        }
    }
}
