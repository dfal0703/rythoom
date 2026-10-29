using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 몬스터가 죽은 자리에 떨어지는 경험치 오브. 플레이어가 획득 범위(BasePickupRange에 스탯 제단의
/// 경험치 획득 범위 배율을 곱한 값) 안에 들어오면 플레이어 쪽으로 빨려가기 시작하고(한 번 빨리기
/// 시작하면 범위를 벗어나도 계속 따라온다), CollectDistance 안에 닿으면 GameManager.AddExperience로
/// 경험치를 주고 사라진다. 범위 밖에서는 제자리에서 위아래로 둥실거린다.
///
/// 오브가 MaxOrbs개 이상이면 새로 만들지 않고 가장 가까운 기존 오브에 값을 합친다(Spawn) — 한꺼번에
/// 많이 잡아도 노드 수가 무한정 늘지 않고 경험치도 줄어들지 않는다. 합쳐진 오브는 값에 따라 조금
/// 커 보인다. 이동은 _PhysicsProcess의 delta 누적이라 일시정지 중에는 같이 멈춘다.
/// </summary>
public partial class ExperienceOrb : Node3D
{
    public const string OrbGroup = "experience_orb";
    public const int MaxOrbs = 200;

    [Export] public float BasePickupRange = 3.5f;
    [Export] public float CollectDistance = 0.9f;
    [Export] public float MagnetStartSpeed = 6f;
    [Export] public float MagnetAcceleration = 40f;
    [Export] public float MagnetMaxSpeed = 28f;
    [Export] public float BobAmplitude = 0.12f;
    [Export] public float BobHz = 0.8f;
    [Export] public float BaseSpriteSize = 0.35f;
    [Export] public Color OrbColor = new(0.45f, 1f, 0.55f, 1f);

    private static int _liveCount;

    public double Value { get; private set; }

    private GameManager _gameManager = null!;
    private Node3D? _player;
    private Sprite3D _icon = null!;
    private bool _magnetized;
    private float _speed;
    private float _bobPhase;
    private bool _collected;

    /// <summary>position에 amount만큼의 경험치를 가진 오브를 떨어뜨린다. 오브가 가득 찬 상태면 가장 가까운
    /// 기존 오브에 합친다. 오브는 caller가 속한 씬의 루트에 붙는다.</summary>
    public static void Spawn(Node caller, Vector3 position, double amount)
    {
        if (amount <= 0.0)
            return;

        var tree = caller.GetTree();
        if (_liveCount >= MaxOrbs)
        {
            ExperienceOrb? nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (Node node in tree.GetNodesInGroup(OrbGroup))
            {
                if (node is not ExperienceOrb orb || orb._collected)
                    continue;
                float distance = orb.GlobalPosition.DistanceSquaredTo(position);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = orb;
                }
            }

            if (nearest is not null)
            {
                nearest.AddValue(amount);
                return;
            }
        }

        var created = new ExperienceOrb { Value = amount };
        tree.CurrentScene.AddChild(created);
        created.GlobalPosition = position;
    }

    private void AddValue(double amount)
    {
        Value += amount;
        UpdateSpriteSize();
    }

    public override void _Ready()
    {
        _liveCount++;
        AddToGroup(OrbGroup);
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _bobPhase = GD.Randf() * Mathf.Tau;
        _speed = MagnetStartSpeed;

        _icon = new Sprite3D();
        SpriteBillboard.ApplyTo(_icon, PlaceholderSprite.OrbTexture, OrbColor);
        AddChild(_icon);
        UpdateSpriteSize();
    }

    public override void _ExitTree()
    {
        _liveCount--;
    }

    /// <summary>값이 클수록 조금 크게 보인다(제곱근으로 완만하게, 최대 2배).</summary>
    private void UpdateSpriteSize()
    {
        float scale = Mathf.Min(2f, 1f + 0.12f * Mathf.Sqrt((float)Value - 1f > 0f ? (float)Value - 1f : 0f));
        _icon.PixelSize = BaseSpriteSize * scale / PlaceholderSprite.OrbTexture.GetWidth();
    }

    public override void _Process(double delta)
    {
        if (_magnetized || _icon is null)
            return;

        _bobPhase += (float)delta * Mathf.Tau * BobHz;
        _icon.Position = new Vector3(0f, Mathf.Sin(_bobPhase) * BobAmplitude, 0f);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_collected)
            return;

        _player ??= GetTree().GetFirstNodeInGroup("player") as Node3D;
        if (_player is null)
            return;

        Vector3 toPlayer = _player.GlobalPosition - GlobalPosition;
        float distance = toPlayer.Length();

        if (!_magnetized)
        {
            float range = BasePickupRange * (float)_gameManager.Progression.Stats.PickupRangeMultiplier;
            if (distance > range)
                return;
            _magnetized = true;
            _icon.Position = Vector3.Zero;
        }

        if (distance <= CollectDistance)
        {
            Collect();
            return;
        }

        _speed = Mathf.Min(_speed + MagnetAcceleration * (float)delta, MagnetMaxSpeed);
        GlobalPosition += toPlayer / distance * Mathf.Min(_speed * (float)delta, distance);
    }

    private void Collect()
    {
        _collected = true;
        _gameManager.AddExperience(Value);
        QueueFree();
    }
}
