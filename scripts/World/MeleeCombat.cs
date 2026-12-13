using Godot;
using System;

// change2 (combat) - Left click = 3-hit sword combo. Hold right mouse = raise the Shield.
// The player model has no sword clips, so the arm bones are posed in code on top of the running animation.
public partial class MeleeCombat : Node
{
    // >>> EDIT THESE <<<
    const float SwingTime = 0.55f;    // seconds per swing
    const float HitAt = 0.55f;        // moment of impact (0..1 of the swing)
    const float ComboWindow = 0.45f;  // click again within this time for the next swing
    const float Reach = 2.6f;         // metres
    const float HalfArc = 70f;        // degrees
    static readonly int[] Damage = { 20, 25, 40 };

    CharacterBody3D _hero;
    Node3D _visual;
    Skeleton3D _sk;
    Node _tpp, _shop;
    Node3D _rig;   // change1-rig: cached camera rig
    float _t = -1f, _sinceSwing = 99f, _block;
    int _combo;
    bool _hitDone, _queued;

    public static MeleeCombat Instance;
    public bool Blocking => _block > 0.6f;

    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        Instance = this;
        ProcessPriority = 100;   // run after the AnimationPlayer so our arm pose wins
    }

    bool Find()
    {
        if (_hero == null || !IsInstanceValid(_hero))
        {
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
            _sk = null;
        }
        if (_hero == null) return false;
        if (_sk == null || !IsInstanceValid(_sk))
        {
            _visual = _hero.GetNodeOrNull<Node3D>("Visual");
            if (_visual == null) return false;
            var l = _visual.FindChildren("*", "Skeleton3D", true, false);
            if (l.Count == 0) return false;
            _sk = (Skeleton3D)l[0];
        }
        if (_tpp == null) _tpp = GetTree().Root.GetNodeOrNull("ThirdPersonPlayer");
        return true;
    }

    bool CanFight()
    {
        if (Interaction.Locked || Input.MouseMode != Input.MouseModeEnum.Captured) return false;
        if (_tpp != null && !_tpp.IsPhysicsProcessing()) return false;   // riding a horse
        if (!_hero.CanProcess()) return false;                            // world editor
        if (_shop == null || !IsInstanceValid(_shop)) _shop = GetTree().Root.FindChild("ShopSystem", true, false);
        if (_shop is ShopSystem s && s.GunOut) return false;              // AxeGun is in the hand
        return true;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventMouseButton mb || !mb.Pressed || mb.ButtonIndex != MouseButton.Left) return;
        var gear = PlayerGear.Instance;
        if (gear == null || !gear.SwordEquipped || !Find() || !CanFight()) return;
        if (Stamina.Instance != null && !Stamina.Instance.TryUse(Stamina.SwingCost))   // change4
        {
            Interaction.Instance?.ShowToast("Too tired!", 0.6f);
            return;
        }
        if (_t < 0f) Begin(); else _queued = true;
    }

    void Begin()
    {
        _combo = _sinceSwing <= ComboWindow ? (_combo + 1) % ArmPose.Swings.Length : 0;
        _t = 0f; _hitDone = false; _queued = false; Sfx.Play("swing");
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        if (!Find()) return;
        var gear = PlayerGear.Instance;
        bool fight = CanFight();

        bool wantBlock = fight && gear != null && gear.ShieldEquipped && _t < 0f && Input.IsMouseButtonPressed(MouseButton.Right)
                         && (Stamina.Instance == null || Stamina.Instance.CanBlock);   // change4
        _block = Mathf.MoveToward(_block, wantBlock ? 1f : 0f, d * 7f);

        if (wantBlock) { FaceCamera(); Stamina.Instance?.Drain(Stamina.BlockDrain, d); }   // change4
        if (_t >= 0f && !fight) _t = -1f;
        if (_t >= 0f)
        {
            _t += d / SwingTime;
            FaceCamera();
            if (!_hitDone && _t >= HitAt) { _hitDone = true; Hit(); }
            if (_t >= 1f)
            {
                _t = -1f; _sinceSwing = 0f;
                if (_queued) Begin();
            }
        }
        else _sinceSwing += d;

        if (_t >= 0f) ArmPose.Swing(_sk, _visual, _combo, _t);
        if (_block > 0.001f) ApplyBlock();
    }

    void FaceCamera()
    {
        if (_rig == null || !IsInstanceValid(_rig))
            _rig = GetTree().Root.FindChild("HeroCamRig", true, false) as Node3D;
        if (_rig != null) _visual.Rotation = new Vector3(0, _rig.Rotation.Y + Mathf.Pi, 0);
    }

    void ApplyBlock()
    {
        Turn("LeftArm", Vector3.Right, -50f * _block);
        Turn("LeftForeArm", Vector3.Right, -55f * _block);
        Turn("LeftHand", Vector3.Right, 105f * _block);              // keeps the shield upright
        Turn("LeftArm", Vector3.Up, -30f * _block);                  // bring it in front of the chest
    }

    void Turn(string bone, Vector3 axis, float deg) => ArmPose.Turn(_sk, _visual, bone, axis, deg);

    void Hit()
    {
        var fwd = _visual.GlobalTransform.Basis.Z.Normalized();
        foreach (var n in GetTree().GetNodesInGroup("hittable"))
        {
            if (n is not IHittable target || n is not Node3D t) continue;
            var to = t.GlobalPosition - _hero.GlobalPosition;
            if (Mathf.Abs(to.Y) > 2.5f) continue;
            to.Y = 0;
            if (to.Length() > Reach || (to.Length() > 0.3f && fwd.AngleTo(to.Normalized()) > Mathf.DegToRad(HalfArc))) continue;
            HitSource.Player = true;   // change3: tribes need to know it was YOU
            if (t is not BanditEnemy be || be.Alive) { Sfx.Play("hit", t.GlobalPosition); Sfx.Shake(0.03f); } try { target.TakeHit(Damage[_combo] + Progress.SwordBonus, to.Normalized()); }
            finally { HitSource.Player = false; }
        }
    }
}