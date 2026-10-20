using Godot;
using Rythoom.Core.Audio;

namespace Rythoom.Adapter.Resources;

/// <summary>
/// Core.Audio.MusicTrackDefinition의 Godot Resource 래퍼. resources/music/{Id}.tres로
/// 두고 WeaponResource.MusicTrackId에 Id를 적으면 그 무기의 음악이 된다. Audio는
/// Project DJ로 넘기기 위해 wav로 다시 저장하므로 임포트 설정의 압축(Compress/Mode)을
/// Disabled(PCM)로 둬야 한다.
/// </summary>
[GlobalClass]
public partial class MusicTrackResource : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string Composer { get; set; } = "rythoom";
    [Export] public AudioStreamWav? Audio { get; set; }
    [Export] public double SourceBpm { get; set; } = 60.0;
    [Export] public int LoopBars { get; set; } = 0;

    public MusicTrackDefinition ToCore() => new(Id, Composer, SourceBpm, LoopBars);
}
