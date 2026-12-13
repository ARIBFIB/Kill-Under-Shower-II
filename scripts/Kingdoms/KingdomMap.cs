using Godot;

// change25 - small navigation map (N = show/hide) and big world map (M)
public partial class KingdomMap : Node
{
    // >>> EDIT THESE <<<
    const float MiniSize = 230f;
    const float MiniRange = 750f;     // metres from the player to the edge of the small map

    MapView _mini, _big;
    Node3D _hero;
    double _tick, _find;
    Input.MouseModeEnum _mouseBefore;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var layer = new CanvasLayer { Layer = 60 };
        AddChild(layer);

        _mini = new MapView { Big = false, ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_mini);
        _mini.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _mini.OffsetLeft = -MiniSize - 12; _mini.OffsetRight = -12;
        _mini.OffsetTop = 74; _mini.OffsetBottom = 74 + MiniSize;
        _mini.Zoom = MiniSize * 0.5f / MiniRange;

        _big = new MapView { Big = true, ClipContents = true, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_big);
        _big.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        GD.Print($"[Map] kingdoms {KingdomData.All.Count}, roads {KingdomData.Roads.Count}");
        WorldPlan.Ensure();   // change1
    }

    void SetBig(bool open)
    {
        if (open == _big.Visible) return;
        if (open)
        {
            if (GetTree().Paused) return;        // settings menu is open
            _mouseBefore = Input.MouseMode;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _big.Reset(GetViewport().GetVisibleRect().Size);
        }
        else Input.MouseMode = _mouseBefore;
        _big.Visible = open;
        _mini.Visible = !open;
        GetTree().Paused = open;
        _big.QueueRedraw();
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.M) { if (_big.Visible || !GetTree().Paused) { SetBig(!_big.Visible); GetViewport().SetInputAsHandled(); } return; }
            if (k.Keycode == Key.N && !_big.Visible && !GetTree().Paused) { _mini.Visible = !_mini.Visible; GetViewport().SetInputAsHandled(); return; }
            if (k.Keycode == Key.L && (_big.Visible || !GetTree().Paused)) { MapView.ShowRails = !MapView.ShowRails; _mini.QueueRedraw(); _big.QueueRedraw(); GetViewport().SetInputAsHandled(); return; }  // change30
            if (_big.Visible)
            {
                if (k.Keycode == Key.Escape) SetBig(false);
                else if (k.Keycode == Key.T) Travel();
                else if (k.Keycode == Key.C) { _big.Center = _big.Player; _big.QueueRedraw(); }
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (!_big.Visible) return;
        if (e is InputEventMouseButton mb)
        {
            if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp) _big.ZoomAt(mb.Position, 1.2f);
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown) _big.ZoomAt(mb.Position, 1f / 1.2f);
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.Left) _big.Select(mb.Position);
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.Right)
            {
                var spot = _big.ToWorld(mb.Position);
                bool remove = MapView.Marker.HasValue && _big.ToScreen(MapView.Marker.Value).DistanceTo(mb.Position) < 14f;
                MapView.Marker = remove ? null : spot;
                _big.QueueRedraw();
            }
        }
        else if (e is InputEventMouseMotion mm && (mm.ButtonMask & MouseButtonMask.Left) != 0)
        {
            _big.Center -= mm.Relative / _big.Zoom;
            _big.QueueRedraw();
        }
        GetViewport().SetInputAsHandled();
    }

    // fast travel to the selected kingdom, otherwise to the marker
    void Travel()
    {
        Vector2? target = _big._selected >= 0 ? KingdomData.All[_big._selected].Pos : MapView.Marker;
        if (target == null || GetParent().GetNodeOrNull("Frontier") is not FrontierTerrain land || !land.Ready_) return;
        SetBig(false);
        land.Teleport(target.Value);
    }

    public override void _Process(double delta)
    {
        _tick += delta; _find += delta;
        if (_tick < 0.1) return;
        _tick = 0;
        if ((_hero == null || !GodotObject.IsInstanceValid(_hero)) && _find > 1.0)
        {
            _find = 0;
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as Node3D;
        }
        if (_hero == null || !GodotObject.IsInstanceValid(_hero) || !_mini.Visible) return;
        var pos = new Vector2(_hero.GlobalPosition.X, _hero.GlobalPosition.Z);
        var heading = _mini.Heading;
        var cam = GetViewport().GetCamera3D();
        if (cam != null)
        {
            var f = -cam.GlobalTransform.Basis.Z;
            if (new Vector2(f.X, f.Z).Length() > 0.01f) heading = new Vector2(f.X, f.Z).Normalized();
        }
        if (pos.DistanceTo(_mini.Player) < 0.3f && heading.DistanceTo(_mini.Heading) < 0.02f) return;
        _mini.Player = _big.Player = pos;
        _mini.Heading = _big.Heading = heading;
        _mini.Center = pos;
        _mini.QueueRedraw();
    }

    partial class MapView : Control
    {
        public static Vector2? Marker;
        public bool Big;
        public float Zoom = 0.15f;
        public Vector2 Center, Player;
        public Vector2 Heading = new(0, -1);
        public int _selected = -1;

        public Vector2 ToScreen(Vector2 world) => Size * 0.5f + (world - Center) * Zoom;
        public Vector2 ToWorld(Vector2 screen) => Center + (screen - Size * 0.5f) / Zoom;

        public void Reset(Vector2 screen)
        {
            Center = Vector2.Zero;
            Zoom = (Mathf.Min(screen.X, screen.Y) - 60f) / (KingdomData.WorldHalf * 2f);
        }

        public void ZoomAt(Vector2 at, float factor)
        {
            var before = ToWorld(at);
            Zoom = Mathf.Clamp(Zoom * factor, 0.08f, 1.5f);
            Center += before - ToWorld(at);
            QueueRedraw();
        }

        public void Select(Vector2 at)
        {
            _selected = -1;
            for (int i = 0; i < KingdomData.All.Count; i++)
                if (ToScreen(KingdomData.All[i].Pos).DistanceTo(at) < Mathf.Max(14f, KingdomData.All[i].Radius * Zoom)) _selected = i;
            QueueRedraw();
        }

        void Write(Vector2 at, string text, int size, Color color, bool centred = false)
        {
            var font = ThemeDB.FallbackFont;
            if (centred) at.X -= font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X * 0.5f;
            DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, 5, Colors.Black);
            DrawString(font, at, text, HorizontalAlignment.Left, -1, size, color);
        }

                // change30 - rails, stations, legend and kingdom details
        public static bool ShowRails = true;

        void DrawRails()
        {
            if (!ShowRails || RailNetwork.Lines.Count == 0) return;
            var screen = new Rect2(Vector2.Zero, Size);
            var view = new Rect2(ToWorld(Vector2.Zero), Vector2.Zero).Expand(ToWorld(Size));
            var railColor = new Color(0.95f, 0.60f, 0.15f);

            foreach (var l in RailNetwork.Lines)
            {
                if (!l.Box.Intersects(view)) continue;
                var pts = new Vector2[l.Points.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = ToScreen(l.Points[i]);
                DrawPolyline(pts, Colors.Black, Big ? 4.6f : 3.6f);
                bool mine = Big && _selected >= 0 && (l.A == _selected || l.B == _selected);
                DrawPolyline(pts, mine ? Colors.Yellow : railColor, mine ? 3.4f : (Big ? 2.5f : 2f));
            }

            foreach (var s in RailNetwork.Stations)
            {
                var p = ToScreen(s.Pos);
                if (!screen.Grow(10).HasPoint(p)) continue;
                float h = Big ? 3.5f : 3f;
                DrawRect(new Rect2(p - Vector2.One * h, Vector2.One * h * 2f), Colors.White);
                DrawRect(new Rect2(p - Vector2.One * h, Vector2.One * h * 2f), Colors.Black, false, 1f);
                if (Big && Zoom > 0.30f) Write(p + new Vector2(7, -6), s.Name, 10, new Color(1f, 0.85f, 0.55f));
            }

            if (!Big)
            {
                if (RailNetwork.Stations.Count == 0) return;
                RailNetwork.Station near = RailNetwork.Stations[0];
                foreach (var s in RailNetwork.Stations)
                    if (Player.DistanceTo(s.Pos) < Player.DistanceTo(near.Pos)) near = s;
                Write(new Vector2(8, Size.Y - 26), $"{near.Name}  {Player.DistanceTo(near.Pos):0} m", 11, new Color(1f, 0.85f, 0.55f));
                return;
            }

            // ---- legend (top right)
            float x0 = Size.X - 276f, y0 = 14f;
            DrawRect(new Rect2(x0 - 10, y0 - 6, 276, 214), new Color(0, 0, 0, 0.75f));
            Write(new Vector2(x0, y0 + 14), "LEGEND", 15, Colors.White);
            float y = y0 + 36f;
            DrawLine(new Vector2(x0, y), new Vector2(x0 + 30, y), Colors.Black, 4.6f);
            DrawLine(new Vector2(x0, y), new Vector2(x0 + 30, y), railColor, 2.5f);
            Write(new Vector2(x0 + 40, y + 5), $"Rail  ({RailNetwork.Lines.Count} lines, {RailNetwork.TotalLength / 1000f:0} km)", 12, Colors.White);
            y += 20f;
            DrawRect(new Rect2(x0 + 12, y - 4, 8, 8), Colors.White);
            DrawRect(new Rect2(x0 + 12, y - 4, 8, 8), Colors.Black, false, 1f);
            Write(new Vector2(x0 + 40, y + 5), $"Station  ({RailNetwork.Stations.Count})", 12, Colors.White);
            y += 20f;
            DrawArc(new Vector2(x0 + 16, y), 6f, 0, Mathf.Tau, 20, Colors.White, 1.5f);
            Write(new Vector2(x0 + 40, y + 5), "Junction (3+ rail lines)", 12, Colors.White);
            string[] roadNames = { "Pathar ki sadak", "Eent ki sadak", "Mitti ki sadak" };
            for (int r = 0; r < 3; r++)
            {
                y += 20f;
                DrawLine(new Vector2(x0, y), new Vector2(x0 + 30, y), KingdomData.RoadColors[r], 2.5f);
                Write(new Vector2(x0 + 40, y + 5), roadNames[r], 12, Colors.White);
            }
            y += 20f;
            DrawRect(new Rect2(x0, y - 6, 30, 12), new Color(0.10f, 0.35f, 0.18f));
            Write(new Vector2(x0 + 40, y + 5), "Home jungle (purana map)", 12, Colors.White);
            y += 20f;
            DrawCircle(new Vector2(x0 + 16, y), 5f, Colors.Magenta);
            Write(new Vector2(x0 + 40, y + 5), "Marker (right click)", 12, Colors.White);
            y += 20f;
            Write(new Vector2(x0, y + 6), "L: rail on/off  |  Kingdom par click: tafseel", 11, new Color(0.8f, 0.8f, 0.8f));

            // ---- details of the selected kingdom (bottom right)
            if (_selected < 0) return;
            var k = KingdomData.All[_selected];
            var rows = new System.Collections.Generic.List<string>();
            rows.Add($"{k.Name}  -  {KingdomData.StyleNames[(int)k.Style]}");
            int stations = 0;
            foreach (var s in RailNetwork.Stations) if (s.Kingdom == _selected) stations++;
            rows.Add($"Rail stations: {stations}     Junction: {(RailNetwork.Degree(_selected) >= 3 ? "haan" : "nahi")}");
            foreach (var l in RailNetwork.Lines)
            {
                if (l.A != _selected && l.B != _selected) continue;
                int other = l.A == _selected ? l.B : l.A;
                int sid = l.A == _selected ? l.StationA : l.StationB;
                rows.Add($"  rail > {KingdomData.All[other].Name}   {l.Length / 1000f:0.0} km   ({RailNetwork.Stations[sid].Name})");
            }
            if (RailNetwork.Degree(_selected) == 0) rows.Add("  (is kingdom tak rail nahi)");
            int roads = 0;
            var roadTo = new System.Collections.Generic.List<string>();
            foreach (var rd in KingdomData.Roads)
            {
                if (rd.A != _selected && rd.B != _selected) continue;
                roads++;
                if (roadTo.Count < 4) roadTo.Add(KingdomData.All[rd.A == _selected ? rd.B : rd.A].Name);
            }
            rows.Add($"Sadak: {roads} raaste  >  {string.Join(", ", roadTo)}{(roads > 4 ? " ..." : "")}");
            float h2 = rows.Count * 18f + 16f;
            float w2 = 440f;
            DrawRect(new Rect2(Size.X - w2 - 14, Size.Y - h2 - 14, w2, h2), new Color(0, 0, 0, 0.8f));
            for (int i = 0; i < rows.Count; i++)
                Write(new Vector2(Size.X - w2 - 4, Size.Y - h2 + 4 + i * 18f), rows[i], 12, i == 0 ? KingdomData.StyleColors[(int)k.Style] : Colors.White);
        }
        // change1 - world plan layer: biomes, rivers, lakes, bridge sites, home forest coverage (B on the big map)
        bool _bDown;
        public override void _Process(double delta)
        {
            bool down = Input.IsKeyPressed(Key.B);
            if (down && !_bDown && Big && Visible) { WorldPlan.ShowLayer = !WorldPlan.ShowLayer; QueueRedraw(); }
            _bDown = down;
        }

        void DrawPlan()
        {
            WorldPlan.Ensure();
            if (!WorldPlan.ShowLayer) return;
            foreach (var rg in WorldPlan.Regions)
            {
                var c = WorldPlan.BiomeColors[(int)rg.Biome];
                DrawRect(new Rect2(ToScreen(rg.Box.Position), rg.Box.Size * Zoom), new Color(c.R, c.G, c.B, Big ? 0.22f : 0.14f));
                if (Big) Write(ToScreen(rg.Box.GetCenter()), WorldPlan.BiomeNames[(int)rg.Biome], 15, new Color(1f, 1f, 1f, 0.85f), true);
            }
            if (Big)
            {
                float h = KingdomData.HomeForestHalf, cell = WorldPlan.Cell;
                for (int cz = 0; cz < WorldPlan.CellCount; cz++)
                    for (int cx = 0; cx < WorldPlan.CellCount; cx++)
                    {
                        int n = WorldPlan.Coverage[cx, cz];
                        var o = ToScreen(new Vector2(-h + cx * cell, -h + cz * cell));
                        var col = n == 0 ? new Color(0.9f, 0.15f, 0.1f, 0.30f) : new Color(0.2f, 1f, 0.3f, Mathf.Min(0.45f, 0.08f + n * 0.012f));
                        DrawRect(new Rect2(o, Vector2.One * cell * Zoom), col);
                        DrawRect(new Rect2(o, Vector2.One * cell * Zoom), new Color(0f, 0f, 0f, 0.25f), false, 1f);
                    }
            }
            var water = new Color(0.25f, 0.55f, 0.95f, 0.95f);
            foreach (var lk in WorldPlan.Lakes)
            {
                var at = ToScreen(lk.Pos);
                DrawCircle(at, lk.Radius * Zoom, water);
                if (Big && Zoom > 0.2f) Write(at + new Vector2(0f, 4f), lk.Name, 11, Colors.White, true);
            }
            foreach (var rv in WorldPlan.Rivers)
            {
                var pts = new Vector2[rv.Points.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = ToScreen(rv.Points[i]);
                DrawPolyline(pts, water, Mathf.Max(2f, rv.Width * Zoom));
                if (Big) Write(pts[pts.Length / 2] + new Vector2(10f, 0f), rv.Name, 12, Colors.White);
            }
            foreach (var br in WorldPlan.Bridges)
            {
                var at = ToScreen(br.Pos);
                DrawRect(new Rect2(at - Vector2.One * 4f, Vector2.One * 8f), new Color(0.55f, 0.35f, 0.15f));
                DrawRect(new Rect2(at - Vector2.One * 4f, Vector2.One * 8f), Colors.Black, false, 1f);
            }
            if (!Big) return;
            float y = 300f;
            DrawRect(new Rect2(10f, y, 300f, 116f), new Color(0f, 0f, 0f, 0.75f));
            Write(new Vector2(20f, y + 20f), "PLAN LAYER  (B: on/off)", 13, Colors.White);
            Write(new Vector2(20f, y + 42f), "Laal khana = home jungle khali", 12, new Color(1f, 0.5f, 0.45f));
            Write(new Vector2(20f, y + 60f), "Hara khana = objects maujood", 12, new Color(0.5f, 1f, 0.55f));
            Write(new Vector2(20f, y + 78f), "Neela = nadi / jheel", 12, water);
            Write(new Vector2(20f, y + 96f), $"Bhoora = pul ki jagah ({WorldPlan.Bridges.Count})", 12, new Color(0.8f, 0.55f, 0.3f));
        }

        public override void _Draw()
        {
            var screen = new Rect2(Vector2.Zero, Size);
            DrawRect(screen, new Color(0.07f, 0.09f, 0.08f, Big ? 0.97f : 0.78f));
            float half = KingdomData.WorldHalf, home = KingdomData.HomeForestHalf;
            DrawRect(new Rect2(ToScreen(new Vector2(-half, -half)), Vector2.One * half * 2f * Zoom), new Color(0.20f, 0.27f, 0.16f));
            DrawRect(new Rect2(ToScreen(new Vector2(-home, -home)), Vector2.One * home * 2f * Zoom), new Color(0.10f, 0.35f, 0.18f));

            DrawPlan();   // change1
            var line = new Vector2[25];
            foreach (var road in KingdomData.Roads)
            {
                for (int i = 0; i < line.Length; i++) line[i] = ToScreen(road.Points[i]);
                DrawPolyline(line, KingdomData.RoadColors[(int)road.Kind], Big ? 2.5f : 2f);
            }
            DrawRails();  // change30

            for (int i = 0; i < KingdomData.All.Count; i++)
            {
                var k = KingdomData.All[i];
                var at = ToScreen(k.Pos);
                if (!screen.Grow(60).HasPoint(at)) continue;
                var color = KingdomData.StyleColors[(int)k.Style];
                float r = Mathf.Max(Big ? 5f : 4f, k.Radius * Zoom * 0.55f);
                DrawCircle(at, r + 2f, Colors.Black);
                DrawCircle(at, r, color);
                if (i == _selected) DrawArc(at, r + 6f, 0, Mathf.Tau, 32, Colors.Yellow, 2.5f);
                if (Big) Write(at + new Vector2(0, r + 14f), k.Name, 13, Colors.White, true);
                else if (at.DistanceTo(Size * 0.5f) < MiniSize * 0.4f) Write(at + new Vector2(0, r + 12f), k.Name, 11, Colors.White, true);
            }

            if (Marker.HasValue)
            {
                var m = ToScreen(Marker.Value);
                if (!Big) m = m.Clamp(Vector2.One * 8f, Size - Vector2.One * 8f);
                DrawCircle(m, 7f, Colors.Black);
                DrawCircle(m, 5f, Colors.Magenta);
            }

            var p = Big ? ToScreen(Player) : Size * 0.5f;
            var fwd = Heading * 11f;
            var side = Heading.Orthogonal() * 6f;
            DrawColoredPolygon(new[] { p + fwd, p - fwd * 0.6f + side, p - fwd * 0.6f - side }, Colors.Yellow);
            DrawRect(screen, Colors.Black, false, 3f);
            Write(new Vector2(Size.X * 0.5f, 18f), "N", 16, Colors.White, true);

            if (!Big)
            {
                int near = 0;
                for (int i = 1; i < KingdomData.All.Count; i++)
                    if (Player.DistanceTo(KingdomData.All[i].Pos) < Player.DistanceTo(KingdomData.All[near].Pos)) near = i;
                Write(new Vector2(8, Size.Y - 8), $"{KingdomData.All[near].Name}  {Player.DistanceTo(KingdomData.All[near].Pos):0} m   [M]", 12, Colors.White);
                return;
            }

            Write(new Vector2(16, 28), $"WORLD MAP  -  {KingdomData.All.Count - 1} kingdoms", 20, Colors.White);
            Write(new Vector2(16, 52), "Wheel: zoom | Drag: ghumayein | Click: tafseel | Right click: marker", 13, Colors.White);
            Write(new Vector2(16, 70), "T: chuni hui kingdom (ya marker) par jayein | C: meri jagah | M ya Esc: band | L: rail on/off", 13, Colors.White);
            for (int s = 0; s < KingdomData.StyleNames.Length; s++)
            {
                DrawCircle(new Vector2(24, 100 + s * 22), 6f, KingdomData.StyleColors[s]);
                Write(new Vector2(38, 105 + s * 22), KingdomData.StyleNames[s], 13, Colors.White);
            }
            if (_selected >= 0)
            {
                var k = KingdomData.All[_selected];
                float y = Size.Y - 96;
                DrawRect(new Rect2(10, y - 26, 300, 112), new Color(0, 0, 0, 0.75f));
                Write(new Vector2(20, y), k.Name, 20, KingdomData.StyleColors[(int)k.Style]);
                Write(new Vector2(20, y + 24), KingdomData.StyleNames[(int)k.Style], 14, Colors.White);
                Write(new Vector2(20, y + 44), $"Ghar: {k.Houses}   Log: {k.People}", 14, Colors.White);
                Write(new Vector2(20, y + 64), $"Doori: {Player.DistanceTo(k.Pos):0} m", 14, Colors.White);
            }
        }
    }
}