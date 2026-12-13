using Godot;

public partial class PlayerController : CharacterBody3D
{
    [Export] public float WalkSpeed = 5f;
    [Export] public float SprintSpeed = 9f;
    [Export] public float JumpVelocity = 6.5f;
    [Export] public float Gravity = 20f;
    [Export] public float MouseSensitivity = 0.0025f;

    public Vector3 SpawnPoint = Vector3.Zero;
    public float FallLimitY = -1000f;
    public bool Fly = false;

    private Camera3D _cam;
    private float _pitch;

    public override void _Ready()
    {
        var capsule = new CapsuleShape3D { Radius = 0.4f, Height = 1.8f };
        AddChild(new CollisionShape3D { Shape = capsule, Position = new Vector3(0, 0.9f, 0) });

        _cam = new Camera3D { Position = new Vector3(0, 1.65f, 0), Near = 0.05f, Far = 10000f };
        AddChild(_cam);
        _cam.Current = true;

        FloorMaxAngle = Mathf.DegToRad(55f);
        FloorSnapLength = 0.4f;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-mm.Relative.X * MouseSensitivity);
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSensitivity, -1.5f, 1.5f);
            _cam.Rotation = new Vector3(_pitch, 0, 0);
        }
        else if (e is InputEventMouseButton mb && mb.Pressed && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
        else if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.Escape) Input.MouseMode = Input.MouseModeEnum.Visible;
            else if (k.Keycode == Key.F) { Fly = !Fly; Velocity = Vector3.Zero; GD.Print("Fly = ", Fly); }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;

        if (GlobalPosition.Y < FallLimitY)
        {
            GlobalPosition = SpawnPoint;
            Velocity = Vector3.Zero;
        }

        Vector3 input = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) input.Z -= 1;
        if (Input.IsKeyPressed(Key.S)) input.Z += 1;
        if (Input.IsKeyPressed(Key.A)) input.X -= 1;
        if (Input.IsKeyPressed(Key.D)) input.X += 1;

        Vector3 dir = (GlobalTransform.Basis * input);
        dir.Y = 0;
        if (dir.LengthSquared() > 0) dir = dir.Normalized();

        float speed = Input.IsKeyPressed(Key.Shift) ? SprintSpeed : WalkSpeed;
        Vector3 v = Velocity;

        if (Fly)
        {
            speed *= 3f;
            float up = 0;
            if (Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Space)) up += 1;
            if (Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.Ctrl)) up -= 1;
            v = dir * speed + Vector3.Up * up * speed;
        }
        else
        {
            v.X = dir.X * speed;
            v.Z = dir.Z * speed;
            if (!IsOnFloor()) v.Y -= Gravity * dt;
            else if (Input.IsKeyPressed(Key.Space)) v.Y = JumpVelocity;
            else v.Y = Mathf.Min(v.Y, 0f);
        }

        Velocity = v;
        MoveAndSlide();
    }
}