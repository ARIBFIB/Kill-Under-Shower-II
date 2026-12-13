using Godot;

// change2 (knight step 1) - starts the knight feature. Later steps add more children here.
public partial class KnightFeature : Node
{
    public override void _Ready()
    {
        AddChild(new Interaction { Name = "Interaction" });
        AddChild(new PlayerGear { Name = "PlayerGear" });
        AddChild(new WeaponStand { Name = "WeaponStand" });
    }
}