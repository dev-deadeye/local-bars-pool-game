using System.Collections.Generic;

namespace LocalBarsPool.Physics
{
    public enum ShotEventType : byte
    {
        CueStrike,
        BallBall,
        Cushion,
        /// <summary>Губка или её закругление.</summary>
        Jaw,
        TableBounce,
        Pocketed,
        OffTable,
    }

    /// <summary>Событие удара: по ним работают правила, звук и повтор.</summary>
    public readonly struct ShotEvent
    {
        public readonly double Time;
        public readonly ShotEventType Type;
        public readonly int Ball;
        /// <summary>BallBall — второй шар, Cushion — номер борта, Jaw и Pocketed — номер лузы, иначе −1.</summary>
        public readonly int Other;
        /// <summary>Скорость удара по нормали, м/с. Для CueStrike — скорость битка после удара.</summary>
        public readonly double Speed;
        /// <summary>Борт 0–5 для Cushion и Jaw (губка относится к борту, на конце которого стоит), иначе −1.</summary>
        public readonly int Rail;

        public ShotEvent(double time, ShotEventType type, int ball, int other, double speed, int rail = -1)
        {
            Time = time;
            Type = type;
            Ball = ball;
            Other = other;
            Speed = speed;
            Rail = rail;
        }

        public override string ToString() => $"{Time:F4} {Type} {Ball} {Other} {Speed:F3}";
    }

    /// <summary>Узел траектории: с этого момента шар движется по формулам своего режима.</summary>
    public readonly struct TrajectoryKnot
    {
        public readonly double Time;
        public readonly BallState State;

        public TrajectoryKnot(double time, BallState state)
        {
            Time = time;
            State = state;
        }
    }

    /// <summary>
    /// Итог симуляции удара: события, траектории (точные, их можно опрашивать в любой момент) и конечная позиция.
    /// </summary>
    public sealed class ShotResult
    {
        private readonly BallModel model;
        private readonly List<TrajectoryKnot>[] trajectories;
        private readonly List<ShotEvent> events = new List<ShotEvent>();
        private BallState[] finalStates;

        internal ShotResult(BallModel model, int balls)
        {
            this.model = model;
            trajectories = new List<TrajectoryKnot>[balls];
            for (int i = 0; i < balls; i++) trajectories[i] = new List<TrajectoryKnot>();
        }

        public int BallCount => trajectories.Length;
        public BallModel Model => model;
        public IReadOnlyList<ShotEvent> Events => events;
        public IReadOnlyList<BallState> FinalStates => finalStates;
        /// <summary>Время последнего события, с.</summary>
        public double Duration { get; private set; }
        /// <summary>Сработал предохранитель по числу событий или времени. В норме не бывает.</summary>
        public bool Truncated { get; internal set; }
        public bool Miscue { get; internal set; }

        public IReadOnlyList<TrajectoryKnot> Trajectory(int ball) => trajectories[ball];

        /// <summary>Состояние шара в момент time.</summary>
        public BallState Sample(int ball, double time)
        {
            var list = trajectories[ball];
            int lo = 0, hi = list.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (list[mid].Time <= time) lo = mid;
                else hi = mid - 1;
            }
            var knot = list[lo];
            return time > knot.Time ? model.Evolve(knot.State, time - knot.Time) : knot.State;
        }

        internal void AddEvent(in ShotEvent e) => events.Add(e);

        internal void AddKnot(int ball, double time, in BallState state)
        {
            var list = trajectories[ball];
            if (list.Count > 0 && list[list.Count - 1].Time == time) list[list.Count - 1] = new TrajectoryKnot(time, state);
            else list.Add(new TrajectoryKnot(time, state));
        }

        internal void Finish(double duration, BallState[] final)
        {
            Duration = duration;
            finalStates = final;
            // Касания внутри группового удара пишутся пачкой; вставками сортируем устойчиво по времени.
            for (int i = 1; i < events.Count; i++)
            {
                var e = events[i];
                int j = i - 1;
                while (j >= 0 && events[j].Time > e.Time)
                {
                    events[j + 1] = events[j];
                    j--;
                }
                events[j + 1] = e;
            }
        }
    }
}
