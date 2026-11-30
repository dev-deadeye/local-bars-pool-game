using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace LocalBarsPool.Physics
{
    /// <summary>
    /// Удар целиком в байтах — события, траектории и конечная позиция, сжатые gzip. По сети ходит итог хоста:
    /// у обоих игроков один и тот же удар и для показа, и для судьи, даже если физика на разных ПК чуть расходится.
    /// </summary>
    public static class ShotRecord
    {
        private const byte Version = 1;

        public static byte[] Write(ShotResult result)
        {
            using var memory = new MemoryStream();
            using (var zip = new GZipStream(memory, CompressionLevel.Optimal, true))
            using (var w = new BinaryWriter(zip))
            {
                w.Write(Version);
                w.Write(result.BallCount);
                w.Write(result.Duration);
                w.Write(result.Miscue);
                w.Write(result.Truncated);
                w.Write(result.Events.Count);
                foreach (var e in result.Events)
                {
                    w.Write(e.Time);
                    w.Write((byte)e.Type);
                    w.Write(e.Ball);
                    w.Write(e.Other);
                    w.Write(e.Speed);
                    w.Write(e.Rail);
                }
                for (int ball = 0; ball < result.BallCount; ball++)
                {
                    var knots = result.Trajectory(ball);
                    w.Write(knots.Count);
                    foreach (var k in knots)
                    {
                        w.Write(k.Time);
                        Write(w, k.State);
                    }
                }
                for (int ball = 0; ball < result.BallCount; ball++) Write(w, result.FinalStates[ball]);
            }
            return memory.ToArray();
        }

        /// <summary>Удар из байтов Write; model — модель шара того же стола и физики, что у хоста.</summary>
        public static ShotResult Read(byte[] data, BallModel model)
        {
            using var memory = new MemoryStream(data);
            using var zip = new GZipStream(memory, CompressionMode.Decompress);
            using var r = new BinaryReader(zip);
            if (r.ReadByte() != Version) throw new InvalidDataException("Удар записан другой версией игры.");
            int balls = r.ReadInt32();
            if (balls <= 0 || balls > 64) throw new InvalidDataException("Неверное число шаров в записи удара.");
            double duration = r.ReadDouble();
            bool miscue = r.ReadBoolean(), truncated = r.ReadBoolean();
            var result = new ShotResult(model, balls) { Miscue = miscue, Truncated = truncated };
            int events = r.ReadInt32();
            if (events < 0 || events > ShotSimulator.MaxEvents) throw new InvalidDataException("Неверное число событий в записи удара.");
            for (int i = 0; i < events; i++)
            {
                double time = r.ReadDouble();
                var type = (ShotEventType)r.ReadByte();
                int ball = r.ReadInt32(), other = r.ReadInt32();
                double speed = r.ReadDouble();
                int rail = r.ReadInt32();
                result.AddEvent(new ShotEvent(time, type, ball, other, speed, rail));
            }
            for (int ball = 0; ball < balls; ball++)
            {
                int knots = r.ReadInt32();
                if (knots < 0 || knots > ShotSimulator.MaxEvents * 2) throw new InvalidDataException("Неверная траектория в записи удара.");
                for (int k = 0; k < knots; k++)
                {
                    double time = r.ReadDouble();
                    result.AddKnot(ball, time, ReadState(r));
                }
            }
            var final = new BallState[balls];
            for (int ball = 0; ball < balls; ball++) final[ball] = ReadState(r);
            result.Finish(duration, final);
            return result;
        }

        /// <summary>Удара не было (время хода вышло): шары стоят, событий нет — судья видит «не коснулся».</summary>
        public static ShotResult Still(BallModel model, IReadOnlyList<BallState> balls)
        {
            var result = new ShotResult(model, balls.Count);
            var final = new BallState[balls.Count];
            for (int i = 0; i < final.Length; i++)
            {
                final[i] = balls[i];
                result.AddKnot(i, 0, balls[i]);
            }
            result.Finish(0, final);
            return result;
        }

        private static void Write(BinaryWriter w, in BallState s)
        {
            Write(w, s.Position);
            Write(w, s.Velocity);
            Write(w, s.AngularVelocity);
            w.Write((byte)s.Motion);
        }

        private static void Write(BinaryWriter w, in Vec3 v)
        {
            w.Write(v.X);
            w.Write(v.Y);
            w.Write(v.Z);
        }

        private static BallState ReadState(BinaryReader r) => new BallState
        {
            Position = ReadVec(r),
            Velocity = ReadVec(r),
            AngularVelocity = ReadVec(r),
            Motion = (BallMotion)r.ReadByte(),
        };

        private static Vec3 ReadVec(BinaryReader r) => new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
    }
}
