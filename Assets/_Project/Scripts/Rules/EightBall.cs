using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Rules
{
    public enum Group : byte { None, Solids, Stripes }

    /// <summary>
    /// 8-ball по WPA Rules of Play (2026-10), раздел 4, и два варианта на выбор:
    /// заказ только восьмёрки и правила лиги APA. Номер шара = индекс, 0 — биток.
    /// </summary>
    public sealed class EightBall : FrameRules
    {
        private readonly GameKind kind;
        private Group[] groups = new Group[2];

        public EightBall(TableSpec spec, GameKind kind, int breaker, uint seed) : base(spec, breaker, seed)
        {
            if (kind == GameKind.FreePyramid) throw new ArgumentException("Это не 8-ball.", nameof(kind));
            this.kind = kind;
            Balls = Racks.EightBall(spec, seed);
            Placement = CueBallPlacement.BehindHeadString;
        }

        public GameKind Kind => kind;

        protected override void CopyState() => groups = (Group[])groups.Clone();

        /// <summary>Назначить группы (тренировка и тесты).</summary>
        public void AssignGroups(int player, Group group)
        {
            groups[player] = group;
            groups[1 - player] = group == Group.Solids ? Group.Stripes : group == Group.Stripes ? Group.Solids : Group.None;
        }
        public Group GroupOf(int player) => groups[player];
        public bool OpenTable => groups[0] == Group.None;

        /// <summary>
        /// WPA: заказ на каждом ударе кроме разбоя; «заказ восьмёрки» — только на восьмёрку; барный вариант (APA) —
        /// без заказа совсем: восьмёрка засчитывается в любую лузу.
        /// </summary>
        public override bool MustCallPocket => !IsBreak && (kind == GameKind.EightBallWpa || (kind == GameKind.EightBallCallEight && ShootingEight(Shooter)));

        public static Group GroupOfBall(int ball) => ball >= 1 && ball <= 7 ? Group.Solids : ball >= 9 && ball <= 15 ? Group.Stripes : Group.None;

        /// <summary>
        /// Можно ли заказать шар: свой шар группы, на открытом столе — любой кроме восьмёрки,
        /// после своей группы — только восьмёрку. Биток не заказывают.
        /// </summary>
        public bool Callable(int player, int ball)
        {
            if (ball <= 0 || ball >= Balls.Length || !Balls[ball].InPlay) return false;
            if (ShootingEight(player)) return ball == 8;
            if (OpenTable) return ball != 8;
            return GroupOfBall(ball) == groups[player];
        }

        /// <summary>Свою группу игрок уже забил целиком, и теперь его шар — восьмёрка.</summary>
        public bool ShootingEight(int player)
        {
            if (groups[player] == Group.None) return false;
            for (int b = 1; b <= 15; b++)
                if (GroupOfBall(b) == groups[player] && Balls[b].InPlay) return false;
            return true;
        }

        public override Verdict Judge(ShotResult result, ShotCall call)
        {
            RequireNoChoice();
            if (call.CueBall != 0) throw new ArgumentException("В 8-ball бьют только битком.");
            bool shootingEight = ShootingEight(Shooter);
            var facts = new ShotFacts(result, 0, Geometry);
            var verdict = new Verdict();
            TakeFinalPosition(result);

            bool scratch = facts.WasPocketed(0) || facts.WentOff(0);
            bool eightIn = facts.WasPocketed(8), eightOff = facts.WentOff(8);
            var objects = new List<int>();
            foreach (var p in facts.Pocketed)
                if (p.ball != 0) objects.Add(p.ball);
            bool objectOff = false;
            foreach (int b in facts.OffTable)
                if (b != 0) objectOff = true;

            if (IsBreak) return LastVerdict = JudgeBreak(facts, verdict, scratch, eightIn, eightOff, objects, objectOff);

            string foul = null;
            if (scratch) foul = "биток в лузе или за бортом";
            else if (facts.FirstContact < 0) foul = "биток не коснулся ни одного шара";
            else if (!LegalFirst(facts.FirstContact, shootingEight)) foul = "первым задет чужой шар";
            else if (kind != GameKind.EightBallApa && objects.Count == 0 && !facts.AnyRailAfterContact())
                foul = "после касания ни один шар не дошёл до борта";
            else if (objectOff) foul = "шар вылетел со стола";

            // Проигрыш партии (WPA 4.8, APA — ещё биток в лузу при игре восьмёрки).
            if (eightOff) return LastVerdict = Lose(verdict, "восьмёрка вылетела со стола");
            if (eightIn)
            {
                if (!shootingEight) return LastVerdict = Lose(verdict, "восьмёрка забита раньше своих шаров");
                if (foul != null) return LastVerdict = Lose(verdict, "восьмёрка забита с фолом: " + foul);
                int pocket = PocketOf(facts, 8);
                if (call.Pocket >= 0 && pocket != call.Pocket) return LastVerdict = Lose(verdict, "восьмёрка упала не в заказанную лузу");
                verdict.Scored.AddRange(objects);
                return LastVerdict = Win(verdict, Shooter, "восьмёрка забита");
            }
            if (kind == GameKind.EightBallApa && shootingEight && scratch)
                return LastVerdict = Lose(verdict, "биток в лузе при игре восьмёрки (APA)");

            if (foul != null)
            {
                verdict.Foul = true;
                verdict.Message = "Фол: " + foul + ". Соперник ставит биток куда угодно.";
                if (!Balls[0].InPlay) Balls[0] = Hand();
                Shooter = Opponent(Shooter);
                Placement = CueBallPlacement.Anywhere;
                return LastVerdict = verdict;
            }

            Placement = CueBallPlacement.None;
            if (OpenTable) Assign(facts, call);
            bool made = MadeShot(facts, call, objects);
            verdict.Scored.AddRange(objects);
            if (!made || call.Safety) Shooter = Opponent(Shooter);
            verdict.Message = made && !call.Safety
                ? "Забит свой шар, удар продолжается."
                : objects.Count > 0 ? "Заказ не выполнен, ход переходит." : "Ничего не забито, ход переходит.";
            if (!OpenTable) verdict.Message += $" Группы: {Name(groups[0])} / {Name(groups[1])}.";
            return LastVerdict = verdict;
        }

        private Verdict JudgeBreak(ShotFacts facts, Verdict verdict, bool scratch, bool eightIn, bool eightOff,
            List<int> objects, bool objectOff)
        {
            bool foul = scratch || objectOff || eightOff || facts.FirstContact < 0;
            IsBreak = false;
            verdict.Scored.AddRange(objects);

            if (kind == GameKind.EightBallApa && eightIn)
                return scratch ? Lose(verdict, "восьмёрка с разбоя вместе с битком (APA)") : Win(verdict, Shooter, "восьмёрка с разбоя (APA)");

            int opponent = Opponent(Shooter);
            if (eightIn || eightOff)
            {
                verdict.Foul = foul;
                if (!foul)
                {
                    verdict.Message = "Восьмёрка с разбоя: выставить её и продолжить или разбить заново.";
                    Choice = new PendingChoice(ChoiceKind.EightOnBreak, Shooter, ChoiceOption.SpotEightAndShoot, ChoiceOption.Rebreak);
                }
                else
                {
                    verdict.Message = "Восьмёрка на разбое с фолом: соперник выставляет её и ставит биток за линию дома или разбивает заново.";
                    Choice = new PendingChoice(ChoiceKind.EightOnBreakFoul, opponent, ChoiceOption.SpotEightAndShoot, ChoiceOption.Rebreak);
                }
                return verdict;
            }
            if (foul)
            {
                verdict.Foul = true;
                verdict.Message = "Фол на разбое: соперник принимает позицию или ставит биток за линию дома.";
                if (!Balls[0].InPlay) Balls[0] = Hand();
                Choice = new PendingChoice(ChoiceKind.BreakFoul, opponent, ChoiceOption.AcceptAndShoot, ChoiceOption.BallInHandBehindHeadString);
                return verdict;
            }
            if (objects.Count == 0 && facts.BallsToRail(0) < 4)
            {
                verdict.Foul = true;
                verdict.Message = "Неправильный разбой: меньше четырёх шаров у бортов. Соперник выбирает.";
                Choice = new PendingChoice(ChoiceKind.IllegalBreak, opponent, ChoiceOption.AcceptAndShoot,
                    ChoiceOption.RerackAndBreak, ChoiceOption.RerackAndPassBreak);
                return verdict;
            }
            Placement = CueBallPlacement.None;
            if (objects.Count == 0) Shooter = opponent;
            verdict.Message = objects.Count > 0 ? "Шар с разбоя, стол открыт, удар продолжается." : "С разбоя ничего не упало, стол открыт.";
            return verdict;
        }

        public override void Choose(ChoiceOption option)
        {
            if (Choice == null) throw new InvalidOperationException("Решение сейчас не нужно.");
            RequireChoice(Choice.Kind, option);
            var kindOfChoice = Choice.Kind;
            int chooser = Choice.Chooser;
            Choice = null;
            switch (option)
            {
                case ChoiceOption.AcceptAndShoot:
                    Shooter = chooser;
                    Placement = Balls[0].InPlay ? CueBallPlacement.None : CueBallPlacement.BehindHeadString;
                    break;
                case ChoiceOption.BallInHandBehindHeadString:
                    Shooter = chooser;
                    Balls[0] = Hand();
                    Placement = CueBallPlacement.BehindHeadString;
                    break;
                case ChoiceOption.SpotEightAndShoot:
                    Spotting.Spot(Spec, Balls, new[] { 8 });
                    Shooter = chooser;
                    if (kindOfChoice == ChoiceKind.EightOnBreakFoul)
                    {
                        Balls[0] = Hand();
                        Placement = CueBallPlacement.BehindHeadString;
                    }
                    else Placement = Balls[0].InPlay ? CueBallPlacement.None : CueBallPlacement.BehindHeadString;
                    break;
                case ChoiceOption.Rebreak:
                case ChoiceOption.RerackAndBreak:
                case ChoiceOption.RerackAndPassBreak:
                    Balls = Racks.EightBall(Spec, seed + 7);
                    IsBreak = true;
                    Placement = CueBallPlacement.BehindHeadString;
                    Breaker = Shooter = option == ChoiceOption.RerackAndPassBreak ? Opponent(chooser) : chooser;
                    break;
            }
        }

        private bool LegalFirst(int first, bool shootingEight)
        {
            if (shootingEight) return first == 8;
            if (OpenTable) return first != 8;
            return GroupOfBall(first) == groups[Shooter];
        }

        // Группа выбирается первым правильно забитым шаром: по WPA — заказанным, в других вариантах — первым упавшим.
        private void Assign(ShotFacts facts, ShotCall call)
        {
            int ball = -1;
            if (kind == GameKind.EightBallWpa)
            {
                if (call.Ball >= 0 && GroupOfBall(call.Ball) != Group.None && PocketOf(facts, call.Ball) == call.Pocket) ball = call.Ball;
            }
            else
            {
                foreach (var p in facts.Pocketed)
                    if (GroupOfBall(p.ball) != Group.None) { ball = p.ball; break; }
            }
            if (ball < 0) return;
            groups[Shooter] = GroupOfBall(ball);
            groups[Opponent(Shooter)] = groups[Shooter] == Group.Solids ? Group.Stripes : Group.Solids;
        }

        private bool MadeShot(ShotFacts facts, ShotCall call, List<int> objects)
        {
            if (kind == GameKind.EightBallWpa)
                return call.Ball >= 0 && call.Pocket >= 0 && PocketOf(facts, call.Ball) == call.Pocket &&
                       (OpenTable || GroupOfBall(call.Ball) == groups[Shooter]);
            foreach (int b in objects)
                if (OpenTable ? GroupOfBall(b) != Group.None : GroupOfBall(b) == groups[Shooter]) return true;
            return false;
        }

        private static int PocketOf(ShotFacts facts, int ball)
        {
            foreach (var p in facts.Pocketed)
                if (p.ball == ball) return p.pocket;
            return -1;
        }

        // Биток в руке: временно за линией дома на головной отметке, игрок переставит его.
        private BallState Hand()
        {
            var spot = Racks.CueSpot(Spec);
            return BallState.AtRest(spot.X - 0.1, spot.Y, Spec.BallRadius);
        }

        private Verdict Lose(Verdict verdict, string reason) => Win(verdict, Opponent(Shooter), "проигрыш: " + reason);

        private Verdict Win(Verdict verdict, int winner, string reason)
        {
            Over = true;
            Winner = winner;
            verdict.FrameOver = true;
            verdict.Winner = winner;
            verdict.Message = $"Партия окончена, {reason}. Победил игрок {winner + 1}.";
            return verdict;
        }

        private static string Name(Group g) => g == Group.Solids ? "сплошные" : g == Group.Stripes ? "полосатые" : "—";
    }
}
