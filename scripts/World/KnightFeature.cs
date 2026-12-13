using Godot;

// change2 (knight step 1) - starts the knight feature. Later steps add more children here.
public partial class KnightFeature : Node
{
    public override void _Ready()
    {
        AddChild(new Interaction { Name = "Interaction" });
        AddChild(new PlayerGear { Name = "PlayerGear" });
        AddChild(new WeaponStand { Name = "WeaponStand" });
        AddChild(new MeleeCombat { Name = "MeleeCombat" });
        AddChild(new PlayerHealth { Name = "PlayerHealth" });   // change2
        AddChild(new Stamina { Name = "Stamina" });   // change4
        AddChild(new BanditCamp { Name = "BanditCamp" });
        AddChild(new Progress { Name = "Progress" });   // change3
        AddChild(new Contracts { Name = "Contracts" });   // change7
        AddChild(new DayNight { Name = "DayNight" });   // change8
        AddChild(new VillageLife { Name = "VillageLife" });   // change9
        AddChild(new QuestBoard { Name = "QuestBoard" });   // change3   // change2   // change1
        AddChild(new TrainingDummy { Name = "TrainingDummy" });   // change1
        AddChild(new TribeSystem { Name = "TribeSystem" });   // change3 tribes
    }
}