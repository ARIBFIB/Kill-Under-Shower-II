using Godot;

public partial class FreeCamera : Camera3D
{
    [Export] public float Speed = 10f;
    [Export] public float BoostMultiplier = 4f;
    [Export] public float MouseSensitivity = 0.003f;

    private float _yaw;
    private float _pitch;

    public void SyncAnglesFromRotation()
    {
        _yaw = Rotation.Y;
        _pitch = Rotation.X;
    }

    public override void _Ready()
    {
        Input.MouseMode = Input.MouseModeEnum.Captured;
        SyncAnglesFromRotation();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _yaw -= mm.Relative.X * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSensitivity, -1.55f, 1.55f);
            Rotation = new Vector3(_pitch, _yaw, 0);
        }
        else if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp) Speed *= 1.2f;
            else if (mb.ButtonIndex == MouseButton.WheelDown) Speed /= 1.2f;
            else if (Input.MouseMode != Input.MouseModeEnum.Captured)
                Input.MouseMode = Input.MouseModeEnum.Captured;
        }
        else if (e is InputEventKey k && k.Pressed && k.Keycode == Key.Escape)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    public override void _Process(double delta)
    {
        Vector3 dir = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) dir -= Transform.Basis.Z;
        if (Input.IsKeyPressed(Key.S)) dir += Transform.Basis.Z;
        if (Input.IsKeyPressed(Key.A)) dir -= Transform.Basis.X;
        if (Input.IsKeyPressed(Key.D)) dir += Transform.Basis.X;
        if (Input.IsKeyPressed(Key.E)) dir += Vector3.Up;
        if (Input.IsKeyPressed(Key.Q)) dir -= Vector3.Up;

        if (dir != Vector3.Zero)
        {
            float s = Speed * (Input.IsKeyPressed(Key.Shift) ? BoostMultiplier : 1f);
            GlobalPosition += dir.Normalized() * s * (float)delta;
        }
    }
}