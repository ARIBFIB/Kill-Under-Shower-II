using Godot;

// change1 (step 6) - alag alag nasl ke ghode: assets/vehicles/horses
public partial class HorseHerd : Node
{
    // >>> EDIT THESE <<<
    const string Dir = "res://assets/vehicles/horses/";
    const float RowZ = -14f;       // hero ke start se kitna peeche/aage (z)
    const float Spacing = 6f;      // ghodon ke darmiyan faasla

    //   file, naam, height(m), walk speed, gallop speed, sawaari ho sakti hai?
    static readonly (string File, string Name, float Height, float Walk, float Gallop, bool Ride)[] Breeds =
    {
        ("war-horse.glb",        "War Horse",    2.5f, 6f,   15f, true),
        ("race-horse.glb",       "Race Horse",   2.4f, 8f,   22f, true),
        ("bay-horse.glb",        "Bay Horse",    2.3f, 6f,   15f, true),
        ("arabian-horse.glb",    "Arabian",      2.2f, 7f,   18f, true),
        ("draft-horse.glb",      "Draft Horse",  2.7f, 5f,   12f, true),
        ("friesian-horse.glb",   "Friesian",     2.4f, 6f,   15f, true),
        ("paint-horse.glb",      "Paint Horse",  2.3f, 6f,   15f, true),
        ("appaloosa-horse.glb",  "Appaloosa",    2.3f, 6f,   16f, true),
        ("palomino-horse.glb",   "Palomino",     2.3f, 6f,   16f, true),
        ("western-horse.glb",    "Western Horse",2.3f, 6f,   15f, true),
        ("shetland-pony.glb",    "Shetland Pony",1.5f, 4f,   9f,  false),
        ("foal.glb",             "Foal",         1.4f, 4f,   9f,  false),
    };

    public override void _Ready()
    {
        for (int i = 0; i < Breeds.Length; i++)
        {
            var b = Breeds[i];
            string path = Dir + b.File;
            if (!ResourceLoader.Exists(path) && !System.IO.File.Exists(ProjectSettings.GlobalizePath(path))) continue;
            float x = (i - (Breeds.Length - 1) * 0.5f) * Spacing;
            AddChild(new HorseMount
            {
                Name = "Horse_" + i,
                ModelPath = path,
                BreedName = b.Name,
                HorseHeight = b.Height,
                WalkSpeed = b.Walk,
                GallopSpeed = b.Gallop,
                Rideable = b.Ride,
                SpawnOffset = new Vector3(x, 0f, RowZ),
                SpawnDelay = 1.5f + i * 1.2f
            });
        }
    }
}