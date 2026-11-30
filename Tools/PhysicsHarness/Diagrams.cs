using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using LocalBarsPool.Physics;
using LocalBarsPool.Tests;

// Простой растр + PNG без зависимостей: вид сверху на стол и траектории.
public sealed class Canvas
{
    readonly int w, h; readonly byte[] px; readonly double scale, x0, y0;

    public Canvas(int width, double minX, double minY, double maxX, double maxY, (byte, byte, byte) bg)
    {
        w = width; scale = width / (maxX - minX); h = (int)Math.Ceiling((maxY - minY) * scale);
        x0 = minX; y0 = maxY; px = new byte[w * h * 3];
        for (int i = 0; i < w * h; i++) { px[i * 3] = bg.Item1; px[i * 3 + 1] = bg.Item2; px[i * 3 + 2] = bg.Item3; }
    }

    (double, double) Map(double x, double y) => ((x - x0) * scale, (y0 - y) * scale);

    void Dot(double fx, double fy, double r, (byte, byte, byte) c)
    {
        for (int yy = (int)(fy - r - 1); yy <= (int)(fy + r + 1); yy++)
            for (int xx = (int)(fx - r - 1); xx <= (int)(fx + r + 1); xx++)
            {
                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                double d = Math.Sqrt((xx - fx) * (xx - fx) + (yy - fy) * (yy - fy));
                double a = Math.Clamp(r + 0.5 - d, 0, 1);
                if (a <= 0) continue;
                int i = (yy * w + xx) * 3;
                px[i] = (byte)(px[i] * (1 - a) + c.Item1 * a);
                px[i + 1] = (byte)(px[i + 1] * (1 - a) + c.Item2 * a);
                px[i + 2] = (byte)(px[i + 2] * (1 - a) + c.Item3 * a);
            }
    }

    public void Line(Vec3 a, Vec3 b, double thick, (byte, byte, byte) c)
    {
        var (ax, ay) = Map(a.X, a.Y); var (bx, by) = Map(b.X, b.Y);
        double len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        int n = Math.Max(1, (int)(len * 2));
        for (int i = 0; i <= n; i++) Dot(ax + (bx - ax) * i / n, ay + (by - ay) * i / n, thick / 2, c);
    }

    public void Circle(Vec3 c, double r, double thick, (byte, byte, byte) col, bool fill = false)
    {
        var (cx, cy) = Map(c.X, c.Y); double rp = r * scale;
        if (fill) { Dot(cx, cy, rp, col); return; }
        int n = Math.Max(24, (int)(rp * 6));
        for (int i = 0; i < n; i++) { double t = 2 * Math.PI * i / n; Dot(cx + rp * Math.Cos(t), cy + rp * Math.Sin(t), thick / 2, col); }
    }

    public void Save(string path)
    {
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new MemoryStream();
        WriteBE(ihdr, w); WriteBE(ihdr, h); ihdr.Write(new byte[] { 8, 2, 0, 0, 0 });
        Chunk(fs, "IHDR", ihdr.ToArray());
        var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
            for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(px, y * w * 3, w * 3); }
        Chunk(fs, "IDAT", raw.ToArray());
        Chunk(fs, "IEND", new byte[0]);
    }

    static void WriteBE(Stream s, int v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }

    static uint[] crcTable;

    static void Chunk(Stream s, string type, byte[] data)
    {
        if (crcTable == null)
        {
            crcTable = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; crcTable[n] = c; }
        }
        var t = System.Text.Encoding.ASCII.GetBytes(type);
        WriteBE(s, data.Length); s.Write(t); s.Write(data);
        uint crc = 0xFFFFFFFF;
        foreach (var b in t.Concat(data)) crc = crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        WriteBE(s, (int)(crc ^ 0xFFFFFFFF));
    }
}

public static class Diagrams
{
    static readonly (byte, byte, byte)[] Palette = {
        (255, 255, 255), (255, 214, 0), (40, 110, 255), (235, 50, 40), (150, 60, 200), (255, 140, 0), (30, 170, 70), (150, 30, 40),
        (20, 20, 20), (255, 235, 120), (120, 170, 255), (255, 130, 120), (200, 140, 240), (255, 190, 110), (130, 220, 150), (210, 110, 120) };

    static readonly (byte, byte, byte) Felt = (18, 92, 62);

    static void Table(Canvas c, TableGeometry g)
    {
        var rail = ((byte)230, (byte)200, (byte)140);
        foreach (var l in g.Lines) c.Line(l.Start, l.End, 2, rail);
        foreach (var a in g.Arcs) c.Circle(a.Center, a.Radius, 1.5, rail);
        foreach (var d in g.Drops) c.Line(d.Start, d.End, 1.5, ((byte)10, (byte)10, (byte)10));
    }

    static void Paths(Canvas c, ShotResult r, double R, double dt = 0.002, int colorOffset = 0)
    {
        for (int i = 0; i < r.BallCount; i++)
        {
            var col = Palette[(i + colorOffset) % Palette.Length];
            var start = r.Sample(i, 0).Position;
            c.Circle(start, R, 1, ((byte)(col.Item1 / 2 + 60), (byte)(col.Item2 / 2 + 60), (byte)(col.Item3 / 2 + 60)));
            Vec3 prev = start;
            for (double t = dt; t <= r.Duration + dt; t += dt)
            {
                var s = r.Sample(i, Math.Min(t, r.Duration));
                c.Line(prev, s.Position, s.Motion == BallMotion.Airborne ? 3.5 : 1.6, col);
                prev = s.Position;
                if (!s.InPlay) break;
            }
            var end = r.FinalStates[i];
            if (end.InPlay) c.Circle(end.Position, R, 1, col, true);
        }
    }

    // Биток на передней отметке, 15 шаров треугольником с вершиной на задней, зазор и разброс как в живой пирамиде.
    static BallState[] Rack(TableSpec t, double gap, double jitter, uint seed)
    {
        double R = t.BallRadius, apex = t.PlayLength / 4;
        var balls = new System.Collections.Generic.List<BallState> { Shots.At(t, -t.PlayLength / 4, 0) };
        double Noise() { seed = seed * 1664525 + 1013904223; return ((seed >> 8) / 16777216.0 - 0.5) * 2 * jitter; }
        for (int row = 0; row < 5; row++)
            for (int k = 0; k <= row; k++)
                balls.Add(Shots.At(t, apex + row * (Math.Sqrt(3) * R + gap) + Noise(), (k - row / 2.0) * (2 * R + gap) + Noise()));
        return balls.ToArray();
    }

    static Canvas WholeTable(TableSpec t, ShotSimulator sim)
    {
        var c = new Canvas(1800, -t.PlayLength / 2 - 0.06, -t.PlayWidth / 2 - 0.06, t.PlayLength / 2 + 0.06, t.PlayWidth / 2 + 0.06, Felt);
        Table(c, sim.Geometry);
        return c;
    }

    public static void Render(string dir)
    {
        Directory.CreateDirectory(dir);
        {
            var t = TableSpec.Pyramid12Ft; var sim = new ShotSimulator(t, PhysicsParams.Pyramid);
            var r = sim.Simulate(Rack(t, 1e-4, 2e-5, 3), 0, new ShotParams(0, Shots.Deg(5), 0, 0, 6.0), CueSpec.Pyramid);
            var c = WholeTable(t, sim); Paths(c, r, t.BallRadius); c.Save(Path.Combine(dir, "physics-break-pyramid.png"));
        }
        {
            var t = TableSpec.Pool9Ft; var sim = new ShotSimulator(t, PhysicsParams.Pool);
            var r = sim.Simulate(Rack(t, 1e-4, 2e-5, 2), 0, new ShotParams(0, Shots.Deg(5), 0, 0.1, 8.0), CueSpec.Pool);
            var c = WholeTable(t, sim); Paths(c, r, t.BallRadius); c.Save(Path.Combine(dir, "physics-break-pool.png"));
        }
        {
            // Сверху вниз: оттяжка, удар в центр, накат; справа сверху массе; внизу прыжок через шар и правило 30°.
            var t = TableSpec.Pool9Ft; var sim = new ShotSimulator(t, PhysicsParams.Pool);
            var c = WholeTable(t, sim);
            double R = t.BallRadius;
            void Shot(double y, double height, double speed) =>
                Paths(c, sim.Simulate(new[] { Shots.At(t, -0.9, y), Shots.At(t, -0.45, y) }, 0, new ShotParams(0, 0, 0, height, speed), CueSpec.Pool), R);
            Shot(0.45, -0.5, 2.5);
            Shot(0.15, 0.0, 2.0);
            Shot(-0.15, 0.5, 2.0);
            Paths(c, sim.Simulate(new[] { Shots.At(t, 0.1, 0.5) }, 0, new ShotParams(0, Shots.Deg(70), 0.4, 0, 2.5), CueSpec.Pool), R);
            Paths(c, sim.Simulate(new[] { Shots.At(t, -0.9, -0.45), Shots.At(t, -0.65, -0.45) }, 0, new ShotParams(0, Shots.Deg(50), 0, 0, 3.5), CueSpec.Pool), R);
            Paths(c, sim.Simulate(new[] { Shots.Rolling(t, 0.0, -0.1 + R, 1.2, 0), Shots.At(t, 0.4, -0.1) }), R);
            c.Save(Path.Combine(dir, "physics-reference-shots.png"));
        }
        {
            var t = TableSpec.Pyramid12Ft; var sim = new ShotSimulator(t, PhysicsParams.Pyramid);
            double hl = t.PlayLength / 2, hw = t.PlayWidth / 2;
            var c = new Canvas(1400, hl - 0.32, hw - 0.17, hl + 0.06, hw + 0.06, Felt);
            Table(c, sim.Geometry);
            var noSpin = sim.Simulate(new[] { Shots.Rolling(t, hl - 0.3, hw - sim.ContactDistance, 0.8, 0) });
            var withSpin = sim.Simulate(new[] { Shots.Rolling(t, hl - 0.3, hw - sim.ContactDistance, 0.8, 0, -60) });
            Paths(c, noSpin, t.BallRadius, 0.0005, 0);
            Paths(c, withSpin, t.BallRadius, 0.0005, 3);
            c.Save(Path.Combine(dir, "physics-pyramid-corner.png"));
            Console.WriteLine($"corner: no spin pocket={Shots.PocketOf(noSpin, 0)}, spin pocket={Shots.PocketOf(withSpin, 0)}");
        }
        Console.WriteLine("saved to " + dir);
    }
}
