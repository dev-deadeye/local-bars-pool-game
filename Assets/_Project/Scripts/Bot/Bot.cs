using System;
using System.Collections.Generic;
using LocalBarsPool.Physics;
using LocalBarsPool.Rules;

namespace LocalBarsPool.Bots
{
    /// <summary>Что бот решил на своём ходу: решение по правилам или удар (с местом для битка с руки).</summary>
    public sealed class BotMove
    {
        /// <summary>Ответ на ожидающее решение правил (PendingChoice), иначе null.</summary>
        public ChoiceOption? Option;
        /// <summary>Пирамида: какой шар снять штрафным, иначе −1.</summary>
        public int PenaltyBall = -1;
        /// <summary>Куда поставить биток с руки, иначе null.</summary>
        public Vec3? Place;
        public ShotCall Call;
        /// <summary>Задуманный удар, без ошибки исполнения (её добавляет Execute).</summary>
        public ShotParams Shot;
        /// <summary>Оценка хода (для отладки): ±1000 — победа или поражение в партии.</summary>
        public double Value;
        public int Simulations;

        public bool IsShot => Call != null;
    }

    /// <summary>
    /// Бот: перебирает удары (прямые в лузу с разной силой и винтом, отыгрыши, разбой), каждый проверяет настоящей
    /// симуляцией и судит копией партии по правилам. Позицию после удара оценивает быстрой геометрией (Pots):
    /// свой следующий шанс и шанс соперника. Ошибку исполнения учитывает при выборе и добавляет при ударе.
    /// Не потокобезопасен: один бот — один поток.
    /// </summary>
    public sealed class Bot
    {
        private const double Win = 1000, BallValue = 10, TurnBase = 3, EightValue = 300;
        private const double MaxCueElevation = 20 * Math.PI / 180, ElevationMargin = 0.5 * Math.PI / 180;
        private const double MaxOffset = 0.5;

        private readonly TableSpec spec;
        private readonly ShotSimulator simulator;
        private readonly CueSpec cue;
        private readonly double maxSpeed;
        private readonly Random random;
        // Ошибка курса вместе со сносом битка от ошибки винта: снос ≈ k·Δside, k = 2,5 / (1 + m/m_конца + 2,5).
        private readonly double aim;
        private int simulations;

        public Bot(TableSpec spec, PhysicsParams physics, CueSpec cue, double maxSpeed, BotLevel level, int seed)
        {
            this.spec = spec ?? throw new ArgumentNullException(nameof(spec));
            this.cue = cue ?? throw new ArgumentNullException(nameof(cue));
            simulator = new ShotSimulator(spec, physics);
            this.maxSpeed = maxSpeed;
            Level = level;
            Skill = BotSkill.For(level);
            random = new Random(seed);
            double squirt = 2.5 / (1 + spec.BallMass / cue.EndMass + 2.5) * Skill.SpinError;
            aim = Math.Sqrt(Skill.AimError * Skill.AimError + squirt * squirt);
        }

        public BotLevel Level { get; }
        public BotSkill Skill { get; }

        /// <summary>Решает ход за игрока, который сейчас должен действовать. Партию не меняет.</summary>
        public BotMove Think(FrameRules frame)
        {
            if (frame.Over) throw new InvalidOperationException("Партия окончена.");
            simulations = 0;
            frame = frame.Snapshot();
            int me = frame.Choice?.Chooser ?? frame.Shooter;
            BotMove move;
            if (frame.Choice != null) move = Decide(frame, me);
            else if (frame.IsBreak) move = Break(frame, me);
            else if (frame.Placement != CueBallPlacement.None) move = InHand(frame, me);
            else move = BestShot(frame, me, Skill.Candidates);
            move.Simulations = simulations;
            return move;
        }

        /// <summary>Удар с ошибкой исполнения: так бот промахивается по-человечески.</summary>
        public ShotParams Execute(in ShotParams planned)
        {
            double heading = planned.Heading + Gauss() * Skill.AimError;
            double speed = Math.Min(Math.Max(planned.Speed * (1 + Gauss() * Skill.SpeedError), 0.2), maxSpeed);
            double side = planned.SideOffset + Gauss() * Skill.SpinError;
            double height = planned.HeightOffset + Gauss() * Skill.SpinError;
            // Игрок знает предел кикса (≈0,51 радиуса при трении наклейки 0,6) и за него не бьёт.
            double r = Math.Sqrt(side * side + height * height);
            if (r > MaxOffset)
            {
                side *= MaxOffset / r;
                height *= MaxOffset / r;
            }
            return new ShotParams(heading, planned.Elevation, side, height, speed);
        }

        // ---------- Решения по правилам ----------

        private BotMove Decide(FrameRules frame, int me)
        {
            var move = new BotMove { Value = double.MinValue };
            if (frame.Choice.Kind == ChoiceKind.PenaltyBall)
            {
                for (int b = 0; b < frame.Balls.Length; b++)
                {
                    if (!frame.Balls[b].InPlay) continue;
                    var copy = frame.Snapshot();
                    copy.ChoosePenaltyBall(b);
                    double value = Eval(copy, me);
                    if (value > move.Value)
                    {
                        move.Value = value;
                        move.PenaltyBall = b;
                    }
                }
                return move;
            }
            foreach (var option in frame.Choice.Options)
            {
                var copy = frame.Snapshot();
                copy.Choose(option);
                double value = Eval(copy, me);
                if (value > move.Value)
                {
                    move.Value = value;
                    move.Option = option;
                }
            }
            return move;
        }

        // ---------- Оценка позиции ----------

        // Насколько позиция хороша для me: материал и чей удар с каким шансом. Ожидающие решения разыгрываем.
        private double Eval(FrameRules f, int me, int depth = 0)
        {
            if (f.Over) return f.Winner == me ? Win : -Win;
            double material = Material(f, me) - Material(f, 1 - me);
            if (f.Choice != null)
            {
                int chooser = f.Choice.Chooser;
                if (f.Choice.Kind == ChoiceKind.PenaltyBall)
                {
                    // Приближённо: выбирающий снимает шар себе и бьёт сам или отдаёт удар — что ему выгоднее.
                    double forChooser = BallValue + Math.Max(Turn(f, chooser), -Turn(f, 1 - chooser));
                    return material + (chooser == me ? forChooser : -forChooser);
                }
                if (depth < 2)
                {
                    double best = chooser == me ? double.MinValue : double.MaxValue;
                    foreach (var option in f.Choice.Options)
                    {
                        var copy = f.Snapshot();
                        copy.Choose(option);
                        double value = Eval(copy, me, depth + 1);
                        best = chooser == me ? Math.Max(best, value) : Math.Min(best, value);
                    }
                    return best;
                }
            }
            double turn = Turn(f, f.Shooter);
            return material + (f.Shooter == me ? turn : -turn);
        }

        private static double Material(FrameRules f, int player)
        {
            if (f is FreePyramid pyramid) return BallValue * pyramid.Score(player);
            var eight = (EightBall)f;
            var group = eight.GroupOf(player);
            if (group == Group.None) return 0;
            int down = 0;
            for (int b = 1; b <= 15; b++)
                if (EightBall.GroupOfBall(b) == group && !f.Balls[b].InPlay) down++;
            return BallValue * down;
        }

        // Ценность того, что бьёт player: ожидаемая серия. С шансом p на каждый шар это p / (1 − p) шаров,
        // но не больше, чем осталось забить. Поэтому биток в руку сопернику — почти проигрыш, как и за столом.
        private double Turn(FrameRules f, int player)
        {
            if (f.IsBreak) return TurnBase;
            double chance = Pots.Best(f, player, aim);
            if (f is EightBall eight && eight.ShootingEight(player)) return Skill.Foresight * (TurnBase + chance * EightValue);
            double run = Math.Min(chance / (1.05 - chance), Remaining(f, player));
            return Skill.Foresight * (TurnBase + run * BallValue);
        }

        // Сколько шаров игроку осталось до конца партии.
        private static int Remaining(FrameRules f, int player)
        {
            if (f is FreePyramid pyramid) return FreePyramid.Target - pyramid.Score(player);
            var eight = (EightBall)f;
            if (eight.OpenTable) return 8;
            int left = 1;
            for (int b = 1; b <= 15; b++)
                if (EightBall.GroupOfBall(b) == eight.GroupOf(player) && f.Balls[b].InPlay) left++;
            return left;
        }

        // ---------- Удары ----------

        private sealed class Plan
        {
            public ShotCall Call;
            public ShotParams Shot;
            public double Value;
            /// <summary>Для удара в лузу: шанс забить и допуск курса; для остальных Chance &lt; 0.</summary>
            public double Chance = -1, Tolerance;
        }

        private BotMove BestShot(FrameRules frame, int me, int candidates)
        {
            var plans = new List<Plan>();
            var lines = new List<PotLine>();
            Pots.Find(frame, frame.Balls, me, aim, lines);
            lines.Sort((a, b) => b.Chance.CompareTo(a.Chance));
            for (int i = 0; i < Math.Min(candidates, lines.Count); i++)
                foreach (var stroke in Skill.Strokes)
                {
                    if (simulations >= Skill.MaxSimulations) break;
                    var plan = Pot(frame, me, lines[i], stroke);
                    if (plan != null) plans.Add(plan);
                }
            Safeties(frame, me, lines, plans);
            if (plans.Count == 0) Kicks(frame, me, plans);
            if (plans.Count == 0) plans.Add(Nearest(frame, me));

            // Отбор по задумке: удар в лузу ценим с учётом шанса забить, отыгрыш — как есть.
            plans.Sort((a, b) => Prior(b).CompareTo(Prior(a)));
            // Лучшие перепроверяем с ошибкой исполнения: сила ±√3·σ (не свалится ли биток в лузу на выходе),
            // для удара в лузу — промах чуть мимо допуска, для отыгрыша — курс ±√3·σ.
            Plan best = plans[0];
            double bestValue = double.MinValue, delta = Math.Sqrt(3) * aim, push = Math.Sqrt(3) * Skill.SpeedError;
            for (int i = 0; i < Math.Min(Skill.Robust, plans.Count); i++)
            {
                var plan = plans[i];
                double force = 0.5 * (Outcome(frame, plan.Call, Faster(plan.Shot, 1 + push), me) +
                                      Outcome(frame, plan.Call, Faster(plan.Shot, 1 - push), me));
                double value;
                if (plan.Chance >= 0)
                {
                    // Забил: разброс курса в пределах допуска меняет выход битка.
                    double within = Math.Min(delta, 0.8 * plan.Tolerance);
                    double aside = 0.5 * (Outcome(frame, plan.Call, Turned(plan.Shot, within), me) +
                                          Outcome(frame, plan.Call, Turned(plan.Shot, -within), me));
                    double miss = plan.Tolerance + aim;
                    double missed = 0.5 * (Outcome(frame, plan.Call, Turned(plan.Shot, miss), me) +
                                           Outcome(frame, plan.Call, Turned(plan.Shot, -miss), me));
                    value = plan.Chance * (plan.Value + aside + force) / 3 + (1 - plan.Chance) * missed;
                }
                else
                {
                    double aside = 0.5 * (Outcome(frame, plan.Call, Turned(plan.Shot, delta), me) +
                                          Outcome(frame, plan.Call, Turned(plan.Shot, -delta), me));
                    value = (plan.Value + aside + force) / 3;
                }
                if (value > bestValue)
                {
                    bestValue = value;
                    best = plan;
                }
            }
            return new BotMove { Call = best.Call, Shot = best.Shot, Value = bestValue };
        }

        // Прямой удар в лузу: курс доводится секущими по симуляции, чтобы прицельный шар после касания
        // (с throw от винта и сноса) ушёл точно в лузу.
        private Plan Pot(FrameRules frame, int me, in PotLine line, in Stroke stroke)
        {
            var balls = frame.Balls;
            double elevation = Elevation(balls, line.Cue, line.Heading, stroke.Side, stroke.Height);
            if (double.IsNaN(elevation)) return null;
            var ball = balls[line.Ball].Position;
            double desired = Math.Atan2(line.Target.Y - ball.Y, line.Target.X - ball.X);
            // Начальный наклон: сдвиг курса на ε поворачивает прицельный шар на −ε·d1 / (2R·cos резки).
            double slope = -line.Distance / (2 * spec.BallRadius * Math.Max(Math.Cos(line.Cut), 0.17));
            double heading = line.Heading, lastHeading = 0, lastError = 0;
            ShotParams shot = default;
            ShotResult result = null;
            for (int iter = 0; ; iter++)
            {
                shot = new ShotParams(heading, elevation, stroke.Side, stroke.Height, Math.Min(stroke.Speed, maxSpeed));
                result = Simulate(balls, line.Cue, shot);
                double error = ObjectError(result, line.Cue, line.Ball, desired);
                if (double.IsNaN(error)) return null;
                if (Math.Abs(error) < 2e-4 || iter == 2 || simulations >= Skill.MaxSimulations) break;
                if (iter > 0 && Math.Abs(heading - lastHeading) > 1e-12)
                {
                    double measured = (error - lastError) / (heading - lastHeading);
                    if (Math.Abs(measured) > 1e-6) slope = measured;
                }
                lastHeading = heading;
                lastError = error;
                heading -= error / slope;
            }
            var call = new ShotCall(line.Cue) { Ball = line.Ball, Pocket = line.Pocket };
            return new Plan { Call = call, Shot = shot, Value = Judge(frame, call, result, me), Chance = line.Chance, Tolerance = line.Tolerance };
        }

        // Отыгрыш: тонко, в полшара или в лоб по своему шару, тихо и средне. Ценность — что останется сопернику.
        private void Safeties(FrameRules frame, int me, List<PotLine> lines, List<Plan> plans)
        {
            if (Skill.Safeties <= 0) return;
            var cues = new List<int> { frame.DefaultCueBall };
            foreach (var line in lines)
                if (cues.Count < 3 && !cues.Contains(line.Cue)) cues.Add(line.Cue);
            double R = spec.BallRadius;
            int tried = 0;
            foreach (int c in cues)
            {
                if (!frame.Balls[c].InPlay) continue;
                var from = frame.Balls[c].Position;
                var targets = new List<int>();
                for (int o = 0; o < frame.Balls.Length; o++)
                    if (o != c && frame.Balls[o].InPlay && Pots.Legal(frame, me, o) &&
                        Pots.Clear(frame.Balls, from, frame.Balls[o].Position, c, o, R)) targets.Add(o);
                targets.Sort((a, b) => (frame.Balls[a].Position - from).Length.CompareTo((frame.Balls[b].Position - from).Length));
                foreach (int o in targets)
                {
                    var to = Pots.Flat(frame.Balls[o].Position - from);
                    double distance = to.Length, toward = Math.Atan2(to.Y, to.X);
                    foreach (double offset in new[] { 0.0, 0.6, -0.6 })
                        foreach (double speed in new[] { 1.0, 2.0 })
                        {
                            if (tried >= Skill.Safeties || simulations >= Skill.MaxSimulations) return;
                            double heading = toward + Math.Asin(Math.Max(Math.Min(offset * 2 * R / distance, 1), -1));
                            double elevation = Elevation(frame.Balls, c, heading, 0, 0);
                            if (double.IsNaN(elevation)) continue;
                            tried++;
                            var shot = new ShotParams(heading, elevation, 0, 0, speed);
                            var call = new ShotCall(c) { Safety = true };
                            plans.Add(new Plan { Call = call, Shot = shot, Value = Judge(frame, call, Simulate(frame.Balls, c, shot), me) });
                        }
                }
            }
        }

        // Свои шары закрыты: выход от борта — прицел в зеркальное отражение шара относительно борта, с разбросом курса.
        private void Kicks(FrameRules frame, int me, List<Plan> plans)
        {
            double R = spec.BallRadius, above = spec.NoseHeight - R, inset = Math.Sqrt(R * R - above * above);
            double hx = spec.PlayLength / 2 - inset, hy = spec.PlayWidth / 2 - inset;
            int c = -1;
            foreach (int candidate in Pots.CueBalls(frame))
                if (frame.Balls[candidate].InPlay && (c < 0 || candidate == frame.DefaultCueBall)) c = candidate;
            if (c < 0) return;
            var from = frame.Balls[c].Position;
            for (int o = 0; o < frame.Balls.Length; o++)
            {
                if (o == c || !frame.Balls[o].InPlay || !Pots.Legal(frame, me, o)) continue;
                var t = frame.Balls[o].Position;
                var mirrors = new[]
                {
                    new Vec3(2 * hx - t.X, t.Y, 0), new Vec3(-2 * hx - t.X, t.Y, 0),
                    new Vec3(t.X, 2 * hy - t.Y, 0), new Vec3(t.X, -2 * hy - t.Y, 0),
                };
                foreach (var mirror in mirrors)
                    foreach (double spread in new[] { 0.0, 0.5 * Math.PI / 180, -0.5 * Math.PI / 180 })
                    {
                        if (simulations >= Skill.MaxSimulations) return;
                        double heading = Math.Atan2(mirror.Y - from.Y, mirror.X - from.X) + spread;
                        double elevation = Elevation(frame.Balls, c, heading, 0, 0);
                        if (double.IsNaN(elevation)) continue;
                        var shot = new ShotParams(heading, elevation, 0, 0, 3.0);
                        var call = new ShotCall(c) { Safety = true };
                        plans.Add(new Plan { Call = call, Shot = shot, Value = Judge(frame, call, Simulate(frame.Balls, c, shot), me) });
                    }
            }
        }

        // Ничего не нашлось: бьём в лоб по ближайшему своему шару.
        private Plan Nearest(FrameRules frame, int me)
        {
            // В пирамиде шар 0 может быть уже забит: ищем ближайшую пару среди всех шаров, которыми можно бить.
            int c = -1, target = -1;
            double best = double.MaxValue;
            foreach (int candidate in Pots.CueBalls(frame))
            {
                if (!frame.Balls[candidate].InPlay) continue;
                if (c < 0) c = candidate;
                for (int o = 0; o < frame.Balls.Length; o++)
                {
                    if (o == candidate || !frame.Balls[o].InPlay || !Pots.Legal(frame, me, o)) continue;
                    double d = (frame.Balls[o].Position - frame.Balls[candidate].Position).Length;
                    if (d < best)
                    {
                        best = d;
                        c = candidate;
                        target = o;
                    }
                }
            }
            var from = frame.Balls[c].Position;
            var to = target >= 0 ? frame.Balls[target].Position - from : new Vec3(-from.X, -from.Y, 0);
            double heading = Math.Atan2(to.Y, to.X);
            double elevation = Elevation(frame.Balls, c, heading, 0, 0);
            if (double.IsNaN(elevation)) elevation = MaxCueElevation;
            var shot = new ShotParams(heading, elevation, 0, 0, 2.5);
            var call = new ShotCall(c) { Safety = true };
            return new Plan { Call = call, Shot = shot, Value = Judge(frame, call, Simulate(frame.Balls, c, shot), me) };
        }

        // Биток с руки: за призраком лёгких ударов (прямо и под углом для выхода), лучшие места проверяем перебором.
        private BotMove InHand(FrameRules frame, int me)
        {
            int c = frame.DefaultCueBall;
            double R = spec.BallRadius;
            var spots = new List<(Vec3 spot, double chance)>();
            for (int o = 0; o < frame.Balls.Length; o++)
            {
                if (o == c || !frame.Balls[o].InPlay || !Pots.Legal(frame, me, o)) continue;
                var ball = frame.Balls[o].Position;
                for (int p = 0; p < 6; p++)
                {
                    var target = Pots.Target(frame, p);
                    var dir = Pots.Flat(target - ball);
                    double d2 = dir.Length;
                    dir /= d2;
                    double margin = Pots.Margin(frame, p, dir);
                    if (margin <= 0 || !Pots.Clear(frame.Balls, ball, target, o, c, R)) continue;
                    var ghost = ball - dir * (2 * R);
                    foreach (double angle in new[] { 0.0, 0.45, -0.45 })
                    {
                        var back = Rotate(dir, angle);
                        var wanted = ghost - back * Pots.HandDistance;
                        var spot = frame.NearestPlace(c, wanted.X, wanted.Y, true);
                        if (double.IsNaN(spot.X) || !Pots.Clear(frame.Balls, spot, ghost, c, o, R)) continue;
                        var path = Pots.Flat(ghost - spot);
                        double cut = Pots.Angle(path, dir);
                        if (cut > Pots.MaxCut) continue;
                        spots.Add((spot, Pots.Chance(Pots.Tolerance(margin, R, cut, path.Length, d2), aim)));
                    }
                }
            }
            spots.Sort((a, b) => b.chance.CompareTo(a.chance));
            var chosen = new List<Vec3>();
            foreach (var (spot, _) in spots)
            {
                if (chosen.Count >= Skill.Placements) break;
                bool near = false;
                foreach (var other in chosen) near |= (other - spot).Length < 0.1;
                if (!near) chosen.Add(spot);
            }
            if (chosen.Count == 0)
            {
                var spot = frame.NearestPlace(c, frame.Balls[c].Position.X, frame.Balls[c].Position.Y, true);
                if (double.IsNaN(spot.X)) spot = frame.NearestPlace(c, -spec.PlayLength / 4 - 0.1, 0, true);
                chosen.Add(spot);
            }

            BotMove best = null;
            int candidates = Math.Max(2, Skill.Candidates / 2);
            foreach (var spot in chosen)
            {
                var copy = frame.Snapshot();
                copy.PlaceCueBall(c, spot.X, spot.Y);
                var move = BestShot(copy, me, candidates);
                move.Place = spot;
                if (best == null || move.Value > best.Value) best = move;
            }
            return best;
        }

        // Разбой: биток на линии дома, удар по вершине пирамиды с разных мест, в разную часть шара и разной силой.
        private BotMove Break(FrameRules frame, int me)
        {
            int c = frame.DefaultCueBall;
            double R = spec.BallRadius;
            int apex = -1;
            double nearest = double.MaxValue;
            var foot = new Vec3(spec.PlayLength / 4, 0, R);
            for (int o = 0; o < frame.Balls.Length; o++)
            {
                if (o == c || !frame.Balls[o].InPlay) continue;
                double d = (frame.Balls[o].Position - foot).Length;
                if (d < nearest)
                {
                    nearest = d;
                    apex = o;
                }
            }
            BotMove best = null;
            foreach (double across in Skill.BreakSpots)
            {
                var copy = frame.Snapshot();
                Vec3? place = null;
                if (copy.Placement != CueBallPlacement.None)
                {
                    var spot = copy.NearestPlace(c, -spec.PlayLength / 4 - 2 * R, across * spec.PlayWidth / 2, true);
                    if (double.IsNaN(spot.X)) continue;
                    copy.PlaceCueBall(c, spot.X, spot.Y);
                    place = spot;
                }
                var from = copy.Balls[c].Position;
                var to = Pots.Flat(copy.Balls[apex].Position - from);
                foreach (double offset in Skill.BreakOffsets)
                    foreach (double power in Skill.BreakPowers)
                    {
                        double heading = Math.Atan2(to.Y, to.X) + Math.Asin(offset * 2 * R / to.Length);
                        double elevation = Elevation(copy.Balls, c, heading, 0, 0);
                        if (double.IsNaN(elevation)) continue;
                        var shot = new ShotParams(heading, elevation, 0, 0, power * maxSpeed);
                        var call = new ShotCall(c);
                        double value = Judge(copy, call, Simulate(copy.Balls, c, shot), me);
                        if (best == null || value > best.Value)
                            best = new BotMove { Call = call, Shot = shot, Value = value, Place = place };
                    }
            }
            return best ?? new BotMove { Call = new ShotCall(c), Shot = new ShotParams(0, 0.05, 0, 0, maxSpeed) };
        }

        // ---------- Общее ----------

        private ShotResult Simulate(IReadOnlyList<BallState> balls, int cueBall, in ShotParams shot)
        {
            simulations++;
            return simulator.Simulate(balls, cueBall, shot, cue);
        }

        private double Outcome(FrameRules frame, ShotCall call, in ShotParams shot, int me) =>
            Judge(frame, call, Simulate(frame.Balls, call.CueBall, shot), me);

        // Судим удар на копии партии и оцениваем то, что получилось.
        private double Judge(FrameRules frame, ShotCall call, ShotResult result, int me)
        {
            var copy = frame.Snapshot();
            copy.Judge(result, call);
            return Eval(copy, me);
        }

        // Самый низкий наклон, при котором кий не задевает борт и шары (с запасом); NaN — только массе.
        private double Elevation(IReadOnlyList<BallState> balls, int cueBall, double heading, double side, double height)
        {
            double min = CueClearance.MinElevation(spec, balls, cueBall, heading, side, height);
            return min > MaxCueElevation ? double.NaN : min + ElevationMargin;
        }

        // Насколько прицельный шар после касания ушёл мимо нужного направления, рад. NaN — биток первым задел другое.
        private static double ObjectError(ShotResult result, int cueBall, int ball, double desired)
        {
            foreach (var e in result.Events)
            {
                if (e.Type != ShotEventType.BallBall || (e.Ball != cueBall && e.Other != cueBall)) continue;
                if ((e.Ball == cueBall ? e.Other : e.Ball) != ball) return double.NaN;
                var v = result.Sample(ball, e.Time).Velocity;
                if (v.X * v.X + v.Y * v.Y < 1e-12) return double.NaN;
                return Wrap(Math.Atan2(v.Y, v.X) - desired);
            }
            return double.NaN;
        }

        private static double Prior(Plan plan) => plan.Chance >= 0 ? plan.Chance * plan.Value : plan.Value;

        private ShotParams Faster(in ShotParams shot, double factor) =>
            new ShotParams(shot.Heading, shot.Elevation, shot.SideOffset, shot.HeightOffset, Math.Min(shot.Speed * factor, maxSpeed));

        private static ShotParams Turned(in ShotParams shot, double delta) =>
            new ShotParams(shot.Heading + delta, shot.Elevation, shot.SideOffset, shot.HeightOffset, shot.Speed);

        private static Vec3 Rotate(Vec3 v, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return new Vec3(v.X * c - v.Y * s, v.X * s + v.Y * c, 0);
        }

        private static double Wrap(double angle)
        {
            while (angle > Math.PI) angle -= 2 * Math.PI;
            while (angle < -Math.PI) angle += 2 * Math.PI;
            return angle;
        }

        // Нормальное распределение (Бокс — Мюллер).
        private double Gauss() =>
            Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
    }
}
