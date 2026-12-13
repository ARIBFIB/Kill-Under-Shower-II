using Godot;
using System.Collections.Generic;

// change25 - the world plan. Map, terrain, roads and kingdoms all read from here.
public static class KingdomData
{
    // >>> EDIT THESE <<<
    public const int Seed = 4747;
    public const float WorldHalf = 2200f;          // world is 4.4 x 4.4 km
    public const float HomeForestHalf = 600f;      // the forest map that exists today

    public enum Style { Fortress, Market, Farm, Forest, River, Ruins, Mining, Highland }
    public static readonly string[] StyleNames = { "Qila shehar", "Bazaar town", "Kisan gaon", "Jungle basti", "Darya kinare", "Khandar", "Mining town", "Pahari kingdom" };
    public static readonly Color[] StyleColors =
    {
        new(0.80f, 0.82f, 0.90f), new(0.40f, 0.62f, 1.00f), new(0.95f, 0.80f, 0.30f), new(0.30f, 0.80f, 0.40f),
        new(0.30f, 0.85f, 0.90f), new(0.70f, 0.50f, 0.75f), new(0.95f, 0.55f, 0.25f), new(0.90f, 0.35f, 0.30f),
    };
    // main building from the Literock pack (used when kingdoms are built)
    public static readonly string[] Landmark =
    {
        "Granite_Legion_Watchtower_III", "Avonmere_House_II", "Avonmere_House_II", "",
        "Avonmere_House_II", "", "Granite_Legion_Watchtower_III", "Wolfhold_Barracks_II",
    };
    public enum RoadKind { Stone, Brick, Dirt }
    public static readonly Color[] RoadColors = { new(0.78f, 0.78f, 0.78f), new(0.80f, 0.45f, 0.30f), new(0.65f, 0.52f, 0.32f) };

    public class Kingdom
    {
        public string Name;
        public Style Style;
        public Vector2 Pos;         // x, z in metres (north is -z)
        public float Radius;
        public int Houses, People;
    }

    public class Road
    {
        public int A, B;
        public RoadKind Kind;
        public Vector2[] Points;
    }

    static readonly string[] Names =
    {
        "Wolfhold", "Avonmere", "Graniteford", "Ravenmoor", "Oakhaven", "Duskwall", "Emberfall", "Frostgate",
        "Willowbrook", "Ironvale", "Stagrest", "Thornby", "Goldfield", "Mistharbor", "Blackpine", "Highcrag",
        "Rosemarket", "Ashenford", "Kingsreach", "Moonwell", "Hawkspire", "Barleyton", "Greymarsh", "Sunkeep",
        "Coppermine", "Elderwood", "Stormwatch", "Larkfield", "Redharbor", "Hollowmere", "Pinecross", "Silverrun",
        "Dragonrest", "Millbridge", "Shadowfen", "Brightwater", "Stonehollow", "Crowhill", "Northgate", "Amberlea",
    };

    public static readonly List<Kingdom> All = new();
    public static readonly List<Road> Roads = new();

    static KingdomData() { Generate(); }

    static void Generate()
    {
        var rng = new RandomNumberGenerator { Seed = Seed };
        All.Add(new Kingdom { Name = "Home Village", Style = Style.Farm, Pos = Vector2.Zero, Radius = 80, Houses = 8, People = 4 });

        // 7 x 7 cells, the middle 3 x 3 belong to the home forest: 40 kingdoms around it
        float cell = WorldHalf * 2f / 7f;
        int used = 0;
        for (int j = -3; j <= 3; j++)
            for (int i = -3; i <= 3; i++)
            {
                if (Mathf.Abs(i) <= 1 && Mathf.Abs(j) <= 1) continue;
                var pos = new Vector2(i * cell + rng.RandfRange(-130f, 130f), j * cell + rng.RandfRange(-130f, 130f));
                Style style;
                if (j <= -2) style = new[] { Style.Highland, Style.Fortress, Style.Mining, Style.Forest }[rng.RandiRange(0, 3)];
                else if (j >= 2) style = new[] { Style.Farm, Style.Market, Style.River, Style.Ruins }[rng.RandiRange(0, 3)];
                else style = (Style)rng.RandiRange(0, 7);
                string name = Names[used % Names.Length];
                if (name == "Wolfhold") style = Style.Highland;
                if (name == "Avonmere") style = Style.Market;
                if (name == "Graniteford") style = Style.Fortress;
                bool big = style == Style.Fortress || style == Style.Market;
                All.Add(new Kingdom
                {
                    Name = name, Style = style, Pos = pos,
                    Radius = rng.RandfRange(big ? 100f : 70f, big ? 135f : 110f),
                    Houses = rng.RandiRange(big ? 18 : 8, big ? 30 : 18),
                    People = rng.RandiRange(big ? 14 : 6, big ? 24 : 14),
                });
                used++;
            }
        BuildRoads(rng);
    }

    // every kingdom is connected (shortest tree), plus some extra loops
    static void BuildRoads(RandomNumberGenerator rng)
    {
        var inside = new List<int> { 0 };
        while (inside.Count < All.Count)
        {
            int bestA = -1, bestB = -1;
            float best = float.MaxValue;
            foreach (int a in inside)
                for (int b = 0; b < All.Count; b++)
                {
                    if (inside.Contains(b)) continue;
                    float d = All[a].Pos.DistanceTo(All[b].Pos);
                    if (d < best) { best = d; bestA = a; bestB = b; }
                }
            AddRoad(bestA, bestB, rng);
            inside.Add(bestB);
        }
        int extra = 0;
        for (int a = 1; a < All.Count && extra < 16; a++)
            for (int b = a + 1; b < All.Count; b++)
                if (All[a].Pos.DistanceTo(All[b].Pos) < 720f && !Roads.Exists(r => (r.A == a && r.B == b) || (r.A == b && r.B == a)) && rng.Randf() < 0.35f)
                { AddRoad(a, b, rng); extra++; break; }
    }

    static void AddRoad(int a, int b, RandomNumberGenerator rng)
    {
        Vector2 p0 = All[a].Pos, p2 = All[b].Pos;
        var side = (p2 - p0).Orthogonal().Normalized();
        var p1 = (p0 + p2) * 0.5f + side * rng.RandfRange(-110f, 110f);
        var pts = new Vector2[25];
        for (int i = 0; i < pts.Length; i++)
        {
            float t = i / (pts.Length - 1f);
            pts[i] = p0.Lerp(p1, t).Lerp(p1.Lerp(p2, t), t);
        }
        bool stone = All[a].Style == Style.Fortress || All[b].Style == Style.Fortress;
        bool brick = All[a].Style == Style.Market || All[b].Style == Style.Market;
        Roads.Add(new Road { A = a, B = b, Points = pts, Kind = stone ? RoadKind.Stone : brick ? RoadKind.Brick : RoadKind.Dirt });
    }
}