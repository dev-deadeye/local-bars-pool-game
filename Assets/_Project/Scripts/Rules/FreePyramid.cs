using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;

namespace LocalBarsPool.Rules
{
    /// <summary>
    /// Свободная пирамида по официальным правилам МКП (редакция 2025, fbsrf.ru): «Общие правила пирамиды»
    /// и раздел «Свободная пирамида». Шар 0 — цветной (биток на разбое), 1–15 — белые.
    /// </summary>
    public sealed class FreePyramid : FrameRules
    {
        public const int Target = 8;

        private int[] score = new int[2];
        private int offender = -1;
        private bool breakFoul;

        public FreePyramid(TableSpec spec, int breaker, uint seed) : base(spec, breaker, seed)
        {
            Balls = Racks.Triangle(spec, seed);
            Placement = CueBallPlacement.House;
        }

        public int Score(int player) => score[player];

        protected override void CopyState() => score = (int[])score.Clone();
        public override bool AnyCueBall => !IsBreak;

        public override Verdict Judge(ShotResult result, ShotCall call)
        {
            RequireNoChoice();
            if (IsBreak && call.CueBall != 0) throw new ArgumentException("Разбой — только цветным шаром (п. 12.2).");
            var facts = new ShotFacts(result, call.CueBall, Geometry);
            var verdict = new Verdict();
            TakeFinalPosition(result);

            string foul = null;
            if (facts.FirstContact < 0) foul = "биток не коснулся ни одного шара (п. 6.2)";
            else if (facts.OffTable.Count > 0) foul = "шар вылетел за борт (п. 23.3)";
            else if (IsBreak && !LegalBreak(facts)) foul = "неправильный разбой: ничего не забито и к бортам мало шаров (п. 13.1)";
            else if (!IsBreak && !Completed(facts)) foul = "удар не завершён: после соударения ни шар в лузе, ни нужные касания бортов и центральной линии (п. 20)";

            if (foul != null)
            {
                // Все упавшие и вылетевшие шары — неправильные, выставляются; затем соперник снимает штрафной.
                var spot = new List<int>();
                foreach (var p in facts.Pocketed) spot.Add(p.ball);
                spot.AddRange(facts.OffTable);
                Spotting.Spot(Spec, Balls, spot);
                verdict.Foul = true;
                verdict.Message = "Штраф: " + foul + ". Соперник снимает любой шар себе на полку.";
                offender = Shooter;
                breakFoul = IsBreak;
                Choice = new PendingChoice(ChoiceKind.PenaltyBall, Opponent(Shooter));
                IsBreak = false;
                Placement = CueBallPlacement.None;
                return LastVerdict = verdict;
            }

            foreach (var p in facts.Pocketed) verdict.Scored.Add(p.ball);
            score[Shooter] += verdict.Scored.Count;
            IsBreak = false;
            Placement = CueBallPlacement.None;
            if (score[Shooter] >= Target) Finish(verdict, Shooter);
            else if (verdict.Scored.Count == 0) Shooter = Opponent(Shooter);
            verdict.Message = verdict.Scored.Count > 0
                ? $"Забито: {verdict.Scored.Count}. Счёт {score[0]}:{score[1]}."
                : "Ничего не забито, удар переходит сопернику.";
            return LastVerdict = verdict;
        }

        public override void ChoosePenaltyBall(int ball)
        {
            if (Choice == null || Choice.Kind != ChoiceKind.PenaltyBall) throw new InvalidOperationException("Штрафной шар сейчас не снимают.");
            if ((uint)ball >= (uint)Balls.Length || !Balls[ball].InPlay) throw new ArgumentException("Такого шара на столе нет.", nameof(ball));
            int taker = Choice.Chooser;
            Balls[ball].Motion = BallMotion.Pocketed;
            score[taker]++;
            if (score[taker] >= Target)
            {
                Choice = null;
                Finish(LastVerdict ?? new Verdict(), taker);
                return;
            }
            Choice = breakFoul
                ? new PendingChoice(ChoiceKind.PyramidBreakFoul, taker, ChoiceOption.AcceptAndShoot, ChoiceOption.AcceptAndPass,
                    ChoiceOption.RerackAndBreak, ChoiceOption.RerackAndPassBreak)
                : new PendingChoice(ChoiceKind.WhoShoots, taker, ChoiceOption.Shoot, ChoiceOption.Pass);
        }

        public override void Choose(ChoiceOption option)
        {
            if (Choice == null) throw new InvalidOperationException("Решение сейчас не нужно.");
            RequireChoice(Choice.Kind, option);
            int chooser = Choice.Chooser;
            Choice = null;
            switch (option)
            {
                case ChoiceOption.Shoot:
                case ChoiceOption.AcceptAndShoot:
                    Shooter = chooser;
                    break;
                case ChoiceOption.Pass:
                case ChoiceOption.AcceptAndPass:
                    Shooter = offender;
                    break;
                case ChoiceOption.RerackAndBreak:
                case ChoiceOption.RerackAndPassBreak:
                    Rerack();
                    Shooter = option == ChoiceOption.RerackAndBreak ? chooser : offender;
                    break;
            }
        }

        // П. 13.1: после соударения забит шар, или 3 разных прицельных шара у бортов,
        // или 2 у бортов и хоть один прицельный пересёк центральную линию.
        private static bool LegalBreak(ShotFacts f)
        {
            if (f.Pocketed.Count > 0) return true;
            int toRail = f.BallsToRail(f.CueBall);
            if (toRail >= 3) return true;
            if (toRail < 2) return false;
            foreach (var fact in f.AfterContact)
                if (fact.Kind == FactKind.CenterLine && fact.Ball != f.CueBall) return true;
            return false;
        }

        /// <summary>
        /// П. 20 «Правильно завершённый удар»: после соударения какой-то шар (1) забит; или (2) отразился от борта и затем
        /// коснулся другого борта / шара вплотную к другому борту / довёл шар до другого борта / до шара вплотную к другому
        /// борту; или (3) пересёк центральную линию и затем то же с любым бортом; или (4) отразился от борта и затем
        /// пересёк линию / перекатил через неё шар / коснулся шара по другую сторону линии / довёл шар до такого шара.
        /// </summary>
        public static bool Completed(ShotFacts f)
        {
            if (f.Pocketed.Count > 0) return true;
            var facts = f.AfterContact;
            for (int i = 0; i < facts.Count; i++)
            {
                var first = facts[i];
                if (first.Kind == FactKind.Ball) continue;
                bool fromRail = first.Kind == FactKind.Rail;
                int rail = fromRail ? first.Other : -1;
                if (Follows(f, facts, i, first.Ball, fromRail, rail, true)) return true;
            }
            return false;
        }

        // События шара ball после индекса i: подходят ли они под продолжение цепочки. driving — можно ли ещё «довести» другой шар.
        private static bool Follows(ShotFacts f, IReadOnlyList<BallFact> facts, int i, int ball, bool fromRail, int rail, bool driving)
        {
            for (int j = i + 1; j < facts.Count; j++)
            {
                var e = facts[j];
                if (e.Ball != ball) continue;
                switch (e.Kind)
                {
                    case FactKind.Rail:
                        if (!fromRail || e.Other != rail) return true;
                        break;
                    case FactKind.CenterLine:
                        if (fromRail) return true;
                        break;
                    case FactKind.Ball:
                        int frozen = f.FrozenRail(e.Other, e.Time);
                        if (frozen >= 0 && (!fromRail || frozen != rail)) return true;
                        if (fromRail && OtherSide(f.PositionAt(e.Other, e.Time).X, rail)) return true;
                        if (driving && Follows(f, facts, j, e.Other, fromRail, rail, false)) return true;
                        break;
                }
            }
            return false;
        }

        // Центр шара по другую сторону центральной линии от борта, от которого отразились, или на самой линии.
        private static bool OtherSide(double x, int rail)
        {
            if (Math.Abs(x) < 1e-6) return true;
            bool railRight = rail == 1 || rail == 2 || rail == 3;
            return railRight ? x < 0 : x > 0;
        }

        // Новая неполная пирамида из оставшихся шаров (п. 9.3): с вершины к основанию, нижний ряд симметрично.
        private void Rerack()
        {
            var slots = Racks.Triangle(Spec, seed + 1);
            var whites = new List<int>();
            int cue = Balls[0].InPlay ? 0 : -1;
            for (int i = 0; i < Balls.Length; i++)
            {
                if (!Balls[i].InPlay) continue;
                if (cue < 0) cue = i;
                else if (i != cue) whites.Add(i);
            }
            int n = 0, row = 0;
            while (n < whites.Count)
            {
                int inRow = Math.Min(row + 1, whites.Count - n);
                foreach (int k in SymmetricSlots(row + 1, inRow))
                    Balls[whites[n++]] = slots[1 + row * (row + 1) / 2 + k];
                row++;
            }
            var spot = Racks.CueSpot(Spec);
            Balls[cue] = BallState.AtRest(spot.X, spot.Y, Spec.BallRadius);
            IsBreak = true;
            Placement = CueBallPlacement.House;
        }

        // Места в ряду от середины к краям; в нечётном ряду при чётном числе шаров середину пропускаем — так ряд симметричен.
        private static IEnumerable<int> SymmetricSlots(int slots, int count)
        {
            var order = new List<int>();
            for (int k = 0; k < slots; k++) order.Add(k);
            double middle = (slots - 1) / 2.0;
            order.Sort((a, b) => Math.Abs(a - middle) != Math.Abs(b - middle) ? Math.Abs(a - middle).CompareTo(Math.Abs(b - middle)) : a.CompareTo(b));
            if (slots % 2 == 1 && count % 2 == 0) order.RemoveAt(0);
            return order.GetRange(0, count);
        }

        private void Finish(Verdict verdict, int winner)
        {
            Over = true;
            Winner = winner;
            verdict.FrameOver = true;
            verdict.Winner = winner;
            verdict.Message += $" Партия: {score[0]}:{score[1]}.";
        }
    }
}
