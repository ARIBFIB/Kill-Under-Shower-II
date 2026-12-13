using Godot;
using System;
using System.Collections.Generic;

// change29 - rail network between all kingdoms (data only; rails are built in later steps)
// Every rail line has its own station at the edge of each kingdom (facing the other end of the line).
public static class RailNetwork
{
    // >>> EDIT THESE <<<
    public const float RingGap = 95f;          // station distance beyond the kingdom radius (m)
    public const float ClearOther = 95f;       // rails stay this far (beyond radius) from every other kingdom
    public const float Spacing = 8f;           // distance between points of a rail line (m)
    public const float MinStationAngle = 0.4f; // two lines leaving one kingdom are at least this far apart (rad)
    public const int ExtraLoops = 14;          // extra lines so that one broken line does not cut the network
    public const float MaxLoopLength = 800f;
    public const float MaxLineLength = 1800f;
    const float TransferCost = 50f;            // route finder prefers fewer stops

    public class Station { public int Id, Kingdom, Line; public Vector2 Pos; public float Angle; public string Name; }
    public class Line { public int A, B, StationA, StationB; public Vector2[] Points; public float Length, MinRadius; public Rect2 Box; }
    public class Crossing { public int Line, Road; public Vector2 Pos; }

    public class Route
    {
        public bool Found;
        public float Length;
        public readonly List<int> Kingdoms = new();
        public readonly List<int> Lines = new();
        public readonly List<bool> Forward = new();

        // the points of every line of the route, in travel order
        public List<Vector2[]> Pieces()
        {
            var list = new List<Vector2[]>();
            for (int i = 0; i < Lines.Count; i++)
            {
                var pts = (Vector2[])RailNetwork.Lines[Lines[i]].Points.Clone();
                if (!Forward[i]) Array.Reverse(pts);
                list.Add(pts);
            }
            return list;
        }
    }

    public static readonly List<Station> Stations = new();
    public static readonly List<Line> Lines = new();
    public static readonly List<Crossing> Crossings = new();
    static readonly List<List<(int other, int line)>> Adj = new();
    static readonly string[] Compass = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
    public static float TotalLength { get; private set; }
    public static int DeadEnds { get; private set; }

    static RailNetwork() { Generate(); }

    public static int Degree(int kingdom) => kingdom >= 0 && kingdom < Adj.Count ? Adj[kingdom].Count : 0;

    static void Generate()
    {
        try
        {
            var all = KingdomData.All;
            var rng = new RandomNumberGenerator { Seed = (ulong)(KingdomData.Seed + 31337) };
            var edges = Topology(rng);
            BuildLines(edges, rng);
            for (int i = 0; i < all.Count; i++) Adj.Add(new List<(int, int)>());
            for (int li = 0; li < Lines.Count; li++)
            {
                Adj[Lines[li].A].Add((Lines[li].B, li));
                Adj[Lines[li].B].Add((Lines[li].A, li));
            }
            NameStations();
            FindCrossings();
            float minR = float.MaxValue;
            foreach (var l in Lines) { TotalLength += l.Length; minR = Mathf.Min(minR, l.MinRadius); }
            for (int i = 0; i < all.Count; i++) if (Adj[i].Count < 2) { DeadEnds++; GD.Print($"[Rail] dead end: {all[i].Name} ({Adj[i].Count} line)"); }
            GD.Print($"[Rail] kingdoms {all.Count}, lines {Lines.Count}, stations {Stations.Count}, {TotalLength / 1000f:0.0} km, road crossings {Crossings.Count}, dead ends {DeadEnds}, tightest curve {minR:0} m");
        }
        catch (Exception ex) { GD.PushError("[Rail] " + ex); }
    }

    // ------------------------------------------------------------ geometry helpers
    static float Ccw(Vector2 a, Vector2 b, Vector2 c) => (c.Y - a.Y) * (b.X - a.X) - (b.Y - a.Y) * (c.X - a.X);

    static bool SegCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        float d1 = Ccw(a, b, c), d2 = Ccw(a, b, d), d3 = Ccw(c, d, a), d4 = Ccw(c, d, b);
        return d1 * d2 < 0f && d3 * d4 < 0f;
    }

    static float Wrap(float a)
    {
        while (a > Mathf.Pi) a -= Mathf.Tau;
        while (a < -Mathf.Pi) a += Mathf.Tau;
        return a;
    }

    static bool HasEdge(List<(int a, int b)> edges, int i, int j)
    {
        foreach (var e in edges) if ((e.a == i && e.b == j) || (e.a == j && e.b == i)) return true;
        return false;
    }

    static int Deg(List<(int a, int b)> edges, int i)
    {
        int d = 0;
        foreach (var e in edges) if (e.a == i || e.b == i) d++;
        return d;
    }

    // ------------------------------------------------------------ topology (which kingdom connects to which)
    static bool EdgeOk(int a, int b, List<(int a, int b)> edges, bool relax)
    {
        var all = KingdomData.All;
        Vector2 pa = all[a].Pos, pb = all[b].Pos;
        float L = pa.DistanceTo(pb);
        float ra = all[a].Radius + RingGap, rb = all[b].Radius + RingGap;
        if (L < (ra + rb + 120f) * (relax ? 0.85f : 1f)) return false;     // too close: no room for two stations
        float m = relax ? 105f : 125f;
        for (int k = 0; k < all.Count; k++)
        {
            if (k == a || k == b) continue;
            if (Geometry2D.GetClosestPointToSegment(all[k].Pos, pa, pb).DistanceTo(all[k].Pos) < all[k].Radius + m) return false;
        }
        foreach (var e in edges)
        {
            if (e.a == a || e.a == b || e.b == a || e.b == b)
            {
                int s = (a == e.a || a == e.b) ? a : b;
                int o1 = s == a ? b : a;
                int o2 = s == e.a ? e.b : e.a;
                var v1 = all[o1].Pos - all[s].Pos;
                var v2 = all[o2].Pos - all[s].Pos;
                if (Mathf.Abs(Wrap(v1.Angle() - v2.Angle())) < MinStationAngle) return false;
                continue;
            }
            if (SegCross(pa, pb, all[e.a].Pos, all[e.b].Pos)) return false;
        }
        return true;
    }

    static List<(int a, int b)> Topology(RandomNumberGenerator rng)
    {
        var all = KingdomData.All;
        int n = all.Count;
        var cand = new List<(float d, int a, int b)>();
        for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
            {
                float d = all[a].Pos.DistanceTo(all[b].Pos);
                if (d < MaxLineLength) cand.Add((d, a, b));
            }
        cand.Sort((x, y) => x.d.CompareTo(y.d));

        var parent = new int[n];
        for (int i = 0; i < n; i++) parent[i] = i;
        int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
        int Comps() { int c = 0; for (int i = 0; i < n; i++) if (Find(i) == i) c++; return c; }

        var edges = new List<(int a, int b)>();
        // 1) shortest tree (every kingdom reachable)
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var c in cand)
            {
                if (Find(c.a) == Find(c.b)) continue;
                if (EdgeOk(c.a, c.b, edges, pass == 1)) { edges.Add((c.a, c.b)); parent[Find(c.a)] = Find(c.b); }
            }
            if (Comps() == 1) break;
        }
        if (Comps() > 1) GD.PushWarning($"[Rail] network has {Comps()} separate parts");

        // 2) every kingdom gets at least 2 lines
        for (int i = 0; i < n; i++)
        {
            if (Deg(edges, i) >= 2) continue;
            var opts = new List<(float d, int j)>();
            for (int j = 0; j < n; j++)
                if (j != i && !HasEdge(edges, i, j)) opts.Add((all[i].Pos.DistanceTo(all[j].Pos), j));
            opts.Sort((x, y) => x.d.CompareTo(y.d));
            bool done = false;
            for (int pass = 0; pass < 2 && !done; pass++)
                for (int q = 0; q < Math.Min(10, opts.Count); q++)
                {
                    int j = opts[q].j;
                    int a = Math.Min(i, j), b = Math.Max(i, j);
                    if (EdgeOk(a, b, edges, pass == 1)) { edges.Add((a, b)); done = true; break; }
                }
        }

        // 3) a few extra loops
        int extra = 0;
        foreach (var c in cand)
        {
            if (c.d > MaxLoopLength || extra >= ExtraLoops) continue;
            if (HasEdge(edges, c.a, c.b)) continue;
            if (rng.Randf() < 0.4f && EdgeOk(c.a, c.b, edges, false)) { edges.Add((c.a, c.b)); extra++; }
        }
        return edges;
    }

    // ------------------------------------------------------------ the rail lines themselves
    static Vector2[] Resample(List<Vector2> dense)
    {
        var res = new List<Vector2> { dense[0] };
        float acc = 0f;
        for (int i = 1; i < dense.Count; i++)
        {
            Vector2 a = dense[i - 1], b = dense[i];
            float seg = a.DistanceTo(b);
            while (seg > 0.0001f && acc + seg >= Spacing)
            {
                float need = Spacing - acc;
                a = a.Lerp(b, need / seg);
                seg -= need; acc = 0f;
                res.Add(a);
            }
            acc += seg;
        }
        var last = dense[dense.Count - 1];
        if (res[res.Count - 1].DistanceTo(last) > 0.5f) res.Add(last); else res[res.Count - 1] = last;
        return res.ToArray();
    }

    static Vector2[] MakeLine(int a, int b, float bow)
    {
        var all = KingdomData.All;
        Vector2 ca = all[a].Pos, cb = all[b].Pos;
        Vector2 sa = ca + (cb - ca).Normalized() * (all[a].Radius + RingGap);
        Vector2 sb = cb + (ca - cb).Normalized() * (all[b].Radius + RingGap);
        var n = (sb - sa).Orthogonal().Normalized();
        var ctrl = (sa + sb) * 0.5f + n * bow * 2f;      // control point offset 2*bow gives a bend of 'bow' metres
        var dense = new List<Vector2>();
        for (int i = 0; i <= 200; i++)
        {
            float t = i / 200f, u = 1f - t;
            dense.Add(sa * (u * u) + ctrl * (2f * u * t) + sb * (t * t));
        }
        return Resample(dense);
    }

    static bool ClearOfOthers(int a, int b, Vector2[] pts)
    {
        var all = KingdomData.All;
        for (int k = 0; k < all.Count; k++)
        {
            if (k == a || k == b) continue;
            float lim = all[k].Radius + ClearOther;
            foreach (var p in pts) if (p.DistanceTo(all[k].Pos) < lim) return false;
        }
        return true;
    }

    static Rect2 BoxOf(Vector2[] pts)
    {
        var r = new Rect2(pts[0], Vector2.Zero);
        foreach (var p in pts) r = r.Expand(p);
        return r;
    }

    static bool CrossesAny(Vector2[] pts)
    {
        var box = BoxOf(pts).Grow(2f);
        foreach (var other in Lines)
        {
            if (!box.Intersects(other.Box)) continue;
            for (int i = 0; i < pts.Length - 1; i++)
                for (int j = 0; j < other.Points.Length - 1; j++)
                    if (SegCross(pts[i], pts[i + 1], other.Points[j], other.Points[j + 1])) return true;
        }
        return false;
    }

    static float PathLength(Vector2[] p)
    {
        float s = 0f;
        for (int i = 1; i < p.Length; i++) s += p[i].DistanceTo(p[i - 1]);
        return s;
    }

    static float MinRadiusOf(Vector2[] p)
    {
        float best = float.MaxValue;
        for (int i = 6; i < p.Length - 6; i++)
        {
            Vector2 a = p[i - 3], b = p[i], c = p[i + 3];
            float ab = a.DistanceTo(b), bc = b.DistanceTo(c), ca = c.DistanceTo(a);
            float area = Mathf.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) * 0.5f;
            if (area < 1e-4f) continue;
            best = Mathf.Min(best, ab * bc * ca / (4f * area));
        }
        return best == float.MaxValue ? 99999f : best;
    }

    static void BuildLines(List<(int a, int b)> edges, RandomNumberGenerator rng)
    {
        var all = KingdomData.All;
        foreach (var e in edges)
        {
            float L = all[e.a].Pos.DistanceTo(all[e.b].Pos);
            float sign = rng.Randf() < 0.5f ? 1f : -1f;
            float[] bows = { 0.04f * sign, -0.04f * sign, 0f, 0.08f * sign, -0.08f * sign };
            Line line = null;
            foreach (float f in bows)
            {
                var pts = MakeLine(e.a, e.b, f * L);
                if (!ClearOfOthers(e.a, e.b, pts)) continue;
                if (CrossesAny(pts)) continue;
                line = new Line { A = e.a, B = e.b, Points = pts, Length = PathLength(pts), MinRadius = MinRadiusOf(pts), Box = BoxOf(pts) };
                break;
            }
            if (line == null) { GD.PushWarning($"[Rail] line dropped: {all[e.a].Name} - {all[e.b].Name}"); continue; }
            int li = Lines.Count;
            var sa = new Station { Id = Stations.Count, Kingdom = e.a, Line = li, Pos = line.Points[0], Angle = (line.Points[0] - all[e.a].Pos).Angle() };
            Stations.Add(sa);
            var sb = new Station { Id = Stations.Count, Kingdom = e.b, Line = li, Pos = line.Points[line.Points.Length - 1], Angle = (line.Points[line.Points.Length - 1] - all[e.b].Pos).Angle() };
            Stations.Add(sb);
            line.StationA = sa.Id; line.StationB = sb.Id;
            Lines.Add(line);
        }
    }

    static void NameStations()
    {
        var all = KingdomData.All;
        var used = new Dictionary<string, int>();
        foreach (var s in Stations)
        {
            var dir = Vector2.FromAngle(s.Angle);                 // x = east, y = south (north is -z)
            float bearing = Mathf.RadToDeg(Mathf.Atan2(dir.X, -dir.Y));
            int idx = Mathf.PosMod(Mathf.RoundToInt(bearing / 45f), 8);
            string name = $"{all[s.Kingdom].Name} {Compass[idx]} Station";
            if (used.TryGetValue(name, out int count)) { used[name] = count + 1; name += " " + (count + 1); }
            else used[name] = 1;
            s.Name = name;
        }
    }

    // where rails cross the existing roads (level crossings later)
    static void FindCrossings()
    {
        var roads = KingdomData.Roads;
        var boxes = new List<Rect2>();
        foreach (var r in roads) boxes.Add(BoxOf(r.Points).Grow(10f));
        for (int li = 0; li < Lines.Count; li++)
        {
            var pts = Lines[li].Points;
            Vector2 lastHit = new Vector2(1e9f, 1e9f);
            for (int i = 0; i < pts.Length - 1; i++)
            {
                var seg = new Rect2(pts[i], Vector2.Zero).Expand(pts[i + 1]);
                for (int ri = 0; ri < roads.Count; ri++)
                {
                    if (!boxes[ri].Intersects(seg)) continue;
                    var rp = roads[ri].Points;
                    for (int j = 0; j < rp.Length - 1; j++)
                    {
                        var v = Geometry2D.SegmentIntersectsSegment(pts[i], pts[i + 1], rp[j], rp[j + 1]);
                        if (v.VariantType != Variant.Type.Vector2) continue;
                        var hit = v.AsVector2();
                        if (hit.DistanceTo(lastHit) < 3f) continue;
                        lastHit = hit;
                        Crossings.Add(new Crossing { Line = li, Road = ri, Pos = hit });
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------ route finder
    // shortest way between two kingdoms along the rails: which kingdoms, which lines, how long
    public static Route FindRoute(int from, int to)
    {
        var r = new Route();
        int n = KingdomData.All.Count;
        if (from < 0 || to < 0 || from >= n || to >= n || Adj.Count != n) return r;
        var cost = new float[n];
        var prev = new int[n];
        var prevLine = new int[n];
        var done = new bool[n];
        for (int i = 0; i < n; i++) { cost[i] = float.PositiveInfinity; prev[i] = -1; prevLine[i] = -1; }
        cost[from] = 0f;
        for (int it = 0; it < n; it++)
        {
            int u = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < n; i++) if (!done[i] && cost[i] < best) { best = cost[i]; u = i; }
            if (u < 0) break;
            done[u] = true;
            foreach (var (other, li) in Adj[u])
            {
                float nd = cost[u] + Lines[li].Length + TransferCost;
                if (nd < cost[other]) { cost[other] = nd; prev[other] = u; prevLine[other] = li; }
            }
        }
        if (float.IsPositiveInfinity(cost[to])) return r;
        var ks = new List<int>();
        var ls = new List<int>();
        int cur = to;
        while (cur != from) { ks.Add(cur); ls.Add(prevLine[cur]); cur = prev[cur]; }
        ks.Add(from);
        ks.Reverse(); ls.Reverse();
        r.Found = true;
        r.Kingdoms.AddRange(ks);
        for (int i = 0; i < ls.Count; i++)
        {
            r.Lines.Add(ls[i]);
            r.Forward.Add(Lines[ls[i]].A == ks[i]);
            r.Length += Lines[ls[i]].Length;
        }
        return r;
    }

    // ------------------------------------------------------------ data for the trading step later
    public static void ExportJson(string path)
    {
        try
        {
            var all = KingdomData.All;
            var ks = new Godot.Collections.Array();
            for (int i = 0; i < all.Count; i++)
                ks.Add(new Godot.Collections.Dictionary { ["id"] = i, ["name"] = all[i].Name, ["x"] = all[i].Pos.X, ["z"] = all[i].Pos.Y, ["radius"] = all[i].Radius, ["rail_lines"] = Degree(i) });
            var st = new Godot.Collections.Array();
            foreach (var s in Stations)
                st.Add(new Godot.Collections.Dictionary { ["id"] = s.Id, ["name"] = s.Name, ["kingdom"] = s.Kingdom, ["line"] = s.Line, ["x"] = s.Pos.X, ["z"] = s.Pos.Y });
            var ln = new Godot.Collections.Array();
            for (int i = 0; i < Lines.Count; i++)
                ln.Add(new Godot.Collections.Dictionary { ["id"] = i, ["a"] = Lines[i].A, ["b"] = Lines[i].B, ["station_a"] = Lines[i].StationA, ["station_b"] = Lines[i].StationB, ["length_m"] = Lines[i].Length, ["points"] = Lines[i].Points.Length });
            var root = new Godot.Collections.Dictionary { ["kingdoms"] = ks, ["stations"] = st, ["lines"] = ln, ["road_crossings"] = Crossings.Count, ["total_km"] = TotalLength / 1000f };
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
            if (f != null) { f.StoreString(Json.Stringify(root, "  ")); GD.Print("[Rail] saved " + ProjectSettings.GlobalizePath(path)); }
        }
        catch (Exception ex) { GD.PushWarning("[Rail] json: " + ex.Message); }
    }
}