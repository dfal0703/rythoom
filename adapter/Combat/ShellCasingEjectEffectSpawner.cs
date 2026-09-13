using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// ShellCasingEjectEffect 스폰 헬퍼 — MuzzleFlashEffectSpawner와 달리 총구(카메라)
/// 자식으로 붙이지 않고 씬 루트에 직접 추가해 월드 공간에서 자유 낙하하게 한다
/// (Projectile과 같은 방식 — 카메라가 회전해도 이미 날아간 탄피가 같이 돌면
/// 부자연스럽기 때문). referenceBasis는 발사 순간 카메라(또는 총구)의 방향으로,
/// 여기서 오른쪽(X)/위(Y)/뒤(+Z, 플레이어 쪽) 성분을 뽑아 초기 속도를 만든다.
/// </summary>
public static class ShellCasingEjectEffectSpawner
{
    private static PackedScene? _scene;

    private const float EjectRightSpeed = 1.7f;
    private const float EjectUpSpeed = 1.1f;
    private const float EjectBackSpeed = 0.25f;
    /// <summary>스폰 지점을 총구보다 오른쪽/아래/뒤로 살짝 옮겨 총열 메쉬 안이
    /// 아니라 리시버 오른쪽(약실 부근, 실제 배출구에 더 가까운 위치)에서
    /// 튀어나오는 것처럼 보이게 한다(사용자 요청으로 뒤쪽 오프셋 추가).</summary>
    private const float SpawnRightOffset = 0.06f;
    private const float SpawnUpOffset = -0.03f;
    private const float SpawnBackOffset = 0.18f;

    public static void Spawn(Node parentForTree, Vector3 spawnPosition, Basis referenceBasis)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/shell_casing_eject_effect.tscn");
        var instance = _scene.Instantiate<ShellCasingEjectEffect>();

        Vector3 right = referenceBasis.X;
        Vector3 up = referenceBasis.Y;
        Vector3 back = referenceBasis.Z; // Godot 기준 -Z가 정면이라 +Z가 카메라 뒤쪽(플레이어 쪽).

        Vector3 velocity = right * EjectRightSpeed + up * EjectUpSpeed + back * EjectBackSpeed;
        var angularVelocityDegrees = new Vector3(
            (float)GD.RandRange(-260.0, 260.0),
            (float)GD.RandRange(-200.0, 200.0),
            (float)GD.RandRange(360.0, 620.0));

        parentForTree.GetTree().CurrentScene.AddChild(instance);
        instance.GlobalPosition = spawnPosition + right * SpawnRightOffset + up * SpawnUpOffset + back * SpawnBackOffset;
        instance.Launch(velocity, angularVelocityDegrees);
    }
}
