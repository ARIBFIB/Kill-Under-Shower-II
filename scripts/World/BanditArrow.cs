using Godot;

// change5 - arrow fired by bandit archers. Flies straight until it hits you or a wall.
// A raised shield in front of you blocks most of the damage (PlayerHealth handles that).
public partial class BanditArrow : Node3D
{
    public Vector3 Dir = Vector3.Forward;
    public int Damage = 10;

    // >>> EDIT THESE <<<
    const float Speed = 24f;     // metres per second (you can dodge sideways)
    const float Life = 3f;

    float _age;
    bool _init;

    public override void _Ready()
    {
        var mat = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.4f, 0.2f) };
        var shaft = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.02f, Height = 0.9f, Material = mat },
            RotationDegrees = new Vector3(90f, 0f, 0f)
        };
        AddChild(shaft);
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!_init)
        {
            _init = true;
            if (Mathf.Abs(Dir.Normalized().Dot(Vector3.Up)) < 0.98f) LookAt(GlobalPosition + Dir, Vector3.Up);
        }
        _age += d;
        var step = Dir * Speed * d;
        var q = PhysicsRayQueryParameters3D.Create(GlobalPosition, GlobalPosition + step);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count > 0)
        {
            var col = hit["collider"].AsGodotObject() as Node;
            if (col != null && col.Name == "HeroBody") PlayerHealth.Instance?.TakeDamage(Damage, GlobalPosition);
            QueueFree();
            return;
        }
        GlobalPosition += step;
        if (_age > Life) QueueFree();
    }
}
