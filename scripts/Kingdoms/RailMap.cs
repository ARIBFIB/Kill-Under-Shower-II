using Godot;
using System.Collections.Generic;

// change29 - F9: rail network map. Click two kingdoms to see the route between them.
public partial class RailMap : Node
{
    // >>> EDIT THESE <<<
    const Key OpenKey = Key.F9;

    RailView _view;
    bool _open;
    Input.MouseModeEnum _mouseBefore;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var layer = new CanvasLayer { Layer = 70 };
        AddChild(layer);
        _view = new RailView { ClipContents = true, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        layer.AddChild(_view);
        _view.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        RailNetwork.ExportJson("user://rail_network.json");
    }

    void SetOpen(bool open)
    {
        if (open == _open) return;
        if (open)
        {
            if (GetTree().Paused) return;               // another menu is open
            _mouseBefore = Input.MouseMode;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _view.Reset(GetViewport().GetVisibleRect().Size);
        }
        else Input.MouseMode = _mouseBefore;
        _open = open;
        _view.Visible = open;
        GetTree().Paused = open;
        _view.QueueRedraw();
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == OpenKey) { SetOpen(!_open); GetViewport().SetInputAsHandled(); return; }
            if (!_open) return;
            if (k.Keycode == Key.Escape) SetOpen(false);
            else if (k.Keycode == Key.R) _view.ClearRoute();
            else if (k.Keycode == Key.X) { _view.ShowCrossings = !_view.ShowCrossings; _view.QueueRedraw(); }
            else if (k.Keycode == Key.C) { _view.Center = Vector2.Zero; _view.QueueRedraw(); }
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!_open) return;
        if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp) _view.ZoomAt(mb.Position, 1.2f);
            else if (mb.ButtonIndex == MouseButton.WheelDown) _view.ZoomAt(mb.Position, 1f / 1.2f);
            else if (mb.ButtonIndex == MouseButton.Left) _view.Pick(mb.Position);
            else if (mb.ButtonIndex == MouseButton.Right) _view.ClearRoute();
        }
        else if (e is InputEventMouseMotion mm && (mm.ButtonMask & MouseButtonMask.Left) != 0)
        {
            _view.Center -= mm.Relative / _view.Zoom;
            _view.QueueRedraw();
        }
        GetViewport().SetInputAsHandled();
    }

    partial class RailView : Control
    {
        public float Zoom = 0.15f;
        public Vector2 Center;
        public bool ShowCrossings = true;
        int _from = -1, _to = -1;
        RailNetwork.Route _route;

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
            Zoom = Mathf.Clamp(Zoom * factor, 0.06f, 1.5f);
            Center += before - ToWorld(at);
            QueueRedraw();
        }

        public void ClearRoute() { _from = -1; _to = -1; _route = null; QueueRedraw(); }

        public void Pick(Vector2 at)
        {
            int hit = -1;
            float best = float.MaxValue;
            for (int i = 0; i < KingdomData.All.Count; i++)
            {
                float d = ToScreen(KingdomData.All[i].Pos).DistanceTo(at);
                float rad = Mathf.Max(14f, KingdomData.All[i].Radius * Zoom);
                if (d < rad && d < best) { best = d; hit = i; }
            }
            if (hit < 0) return;
            if (_from < 0 || _to >= 0) { _from = hit; _to = -1; _route = null; }
            else { _to = hit; _route = RailNetwork.FindRoute(_from, _to); }
            QueueRedraw();
        }

        void Write(Vector2 at, string text, int size, Color color, bool centred = false)
        {
            var font = ThemeDB.FallbackFont;
            if (centred) at.X -= font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X * 0.5f;
            DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, 5, Colors.Black);
            DrawString(font, at, text, HorizontalAlignment.Left, -1, size, color);
        }

        public override void _Draw()
        {
            var screen = new Rect2(Vector2.Zero, Size);
            DrawRect(screen, new Color(0.06f, 0.08f, 0.07f, 0.97f));
            float half = KingdomData.WorldHalf, home = KingdomData.HomeForestHalf;
            DrawRect(new Rect2(ToScreen(new Vector2(-half, -half)), Vector2.One * half * 2f * Zoom), new Color(0.17f, 0.23f, 0.14f));
            DrawRect(new Rect2(ToScreen(new Vector2(-home, -home)), Vector2.One * home * 2f * Zoom), new Color(0.10f, 0.32f, 0.17f));

            // roads (faint)
            foreach (var road in KingdomData.Roads)
            {
                var line = new Vector2[road.Points.Length];
                for (int i = 0; i < line.Length; i++) line[i] = ToScreen(road.Points[i]);
                DrawPolyline(line, new Color(0.55f, 0.55f, 0.55f, 0.45f), 1.3f);
            }

            // rails
            var railColor = new Color(0.95f, 0.60f, 0.15f);
            foreach (var l in RailNetwork.Lines)
            {
                var line = new Vector2[l.Points.Length];
                for (int i = 0; i < line.Length; i++) line[i] = ToScreen(l.Points[i]);
                DrawPolyline(line, railColor, Zoom > 0.3f ? 3.5f : 2.4f);
            }

            // the chosen route
            if (_route != null && _route.Found)
                foreach (var piece in _route.Pieces())
                {
                    var line = new Vector2[piece.Length];
                    for (int i = 0; i < line.Length; i++) line[i] = ToScreen(piece[i]);
                    DrawPolyline(line, Colors.Yellow, 5.5f);
                }

            if (ShowCrossings)
                foreach (var c in RailNetwork.Crossings)
                {
                    var p = ToScreen(c.Pos);
                    if (screen.HasPoint(p)) DrawCircle(p, 3.5f, new Color(1f, 0.25f, 0.25f));
                }

            // stations
            foreach (var s in RailNetwork.Stations)
            {
                var p = ToScreen(s.Pos);
                if (!screen.Grow(20).HasPoint(p)) continue;
                DrawRect(new Rect2(p - Vector2.One * 3f, Vector2.One * 6f), Colors.White);
                DrawRect(new Rect2(p - Vector2.One * 3f, Vector2.One * 6f), Colors.Black, false, 1f);
                if (Zoom > 0.45f) Write(p + new Vector2(6, -6), s.Name, 10, new Color(0.9f, 0.9f, 0.9f));
            }

            // kingdoms
            for (int i = 0; i < KingdomData.All.Count; i++)
            {
                var k = KingdomData.All[i];
                var at = ToScreen(k.Pos);
                if (!screen.Grow(60).HasPoint(at)) continue;
                float r = Mathf.Max(5f, k.Radius * Zoom * 0.55f);
                DrawCircle(at, r + 2f, Colors.Black);
                DrawCircle(at, r, KingdomData.StyleColors[(int)k.Style]);
                if (RailNetwork.Degree(i) >= 3) DrawArc(at, r + 5f, 0, Mathf.Tau, 24, Colors.White, 1.5f);
                if (i == _from) DrawArc(at, r + 8f, 0, Mathf.Tau, 32, new Color(0.3f, 1f, 0.3f), 3f);
                if (i == _to) DrawArc(at, r + 8f, 0, Mathf.Tau, 32, new Color(1f, 0.3f, 0.3f), 3f);
                Write(at + new Vector2(0, r + 14f), k.Name, 12, Colors.White, true);
            }

            DrawRect(screen, Colors.Black, false, 3f);
            Write(new Vector2(16, 28), $"RAIL NETWORK  -  {RailNetwork.Lines.Count} lines, {RailNetwork.TotalLength / 1000f:0.0} km, {RailNetwork.Stations.Count} stations", 20, Colors.White);
            Write(new Vector2(16, 52), "Wheel: zoom | Drag: ghumayein | Click: shuru aur manzil chunein | R ya Right click: saaf", 13, Colors.White);
            Write(new Vector2(16, 70), "X: road crossings (laal) | C: markaz par | F9 ya Esc: band | Safed ring = junction (3+ lines)", 13, Colors.White);
            Write(new Vector2(16, 88), $"Dead end: {RailNetwork.DeadEnds}   Road crossings: {RailNetwork.Crossings.Count}", 13, new Color(0.8f, 0.8f, 0.8f));

            // route panel
            var rows = new List<string>();
            if (_from >= 0) rows.Add("Shuru: " + KingdomData.All[_from].Name);
            else rows.Add("Kisi kingdom par click karein (shuru)");
            if (_to >= 0 && _route != null)
            {
                rows.Add("Manzil: " + KingdomData.All[_to].Name);
                if (!_route.Found) rows.Add("Koi rail raasta nahi mila");
                else
                {
                    rows.Add($"Faasla: {_route.Length / 1000f:0.0} km   |   beech ke station: {Mathf.Max(0, _route.Kingdoms.Count - 2)}");
                    var names = new List<string>();
                    foreach (int k in _route.Kingdoms) names.Add(KingdomData.All[k].Name);
                    for (int i = 0; i < names.Count; i += 5)
                        rows.Add((i == 0 ? "Raasta: " : "        ") + string.Join(" > ", names.GetRange(i, Mathf.Min(5, names.Count - i))));
                }
            }
            else if (_from >= 0) rows.Add("Ab manzil kingdom par click karein");
            float h = rows.Count * 20f + 16f;
            DrawRect(new Rect2(10, Size.Y - h - 10, 640, h), new Color(0, 0, 0, 0.75f));
            for (int i = 0; i < rows.Count; i++) Write(new Vector2(20, Size.Y - h + 12 + i * 20f), rows[i], 14, Colors.White);
        }
    }
}