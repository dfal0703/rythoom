using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Rythoom.Adapter.Audio;

/// <summary>Project DJ의 런타임 FX 종류. ID는 확장의 EnumWrapper 상수를 이름으로 찾아
/// 쓴다 — 편집기용 PDJE_EDITOR_ARG의 같은 이름 상수(FILTER=0 등)와는 값이 다른
/// 별개 열거형이라 숫자를 직접 적으면 엉뚱한 효과가 켜진다.</summary>
public enum PdjeFx
{
    Compressor,
    Distortion,
    Echo,
    Eq,
    Filter,
    Flanger,
    OscFilter,
    Panner,
    Phaser,
    Robot,
    Roll,
    Trance,
    Vol,
}

/// <summary>FX 인자 키(대소문자 구분). HLswitch는 0 = 하이패스, 1 = 로우패스,
/// VolPower는 선형 진폭 배율(0.5 = 절반)로 실측했다.</summary>
public static class PdjeFxKey
{
    public const string FilterMode = "HLswitch";
    public const string FilterFreq = "Filterfreq";
    public const string VolPower = "VolPower";
    public const string EchoDryWet = "EchoDryWet";
    public const string EchoBps = "EchoBps";
    public const string EchoFeedback = "EchoFeedback";
}

/// <summary>
/// Project DJ Godot(GDExtension) 호출을 한 곳에 가둔 래퍼. 확장 클래스는 C# 타입이
/// 없어 ClassDB.Instantiate + Call(문자열)로만 부를 수 있으므로 메서드 이름, 인자
/// 순서, 열거형 ID를 이 파일만 안다. 확장이 없거나 초기화에 실패하면 IsReady가
/// false로 남고 이후 모든 호출은 조용히 false를 돌려준다(게임은 기존 오디오 경로로
/// 계속 돈다).
///
/// 이 라이브러리는 Godot AudioServer를 거치지 않고 자체 장치로 출력한다 — Godot
/// 버스 볼륨과 GetTree().Paused가 적용되지 않으므로 볼륨은 VOL FX로, 일시정지는
/// Deactivate/Activate로 직접 처리해야 한다. 재생 위치는 읽을 수 없고, 장치가 소비한
/// 프레임 수(ConsumedFrames, 48kHz)만 읽을 수 있다 — Deactivate 중에는 멈추고
/// 재개하면 이어서 센다.
/// </summary>
public partial class PdjeBridge : Node
{
    public const int SampleRate = 48000;

    private const string WrapperClass = "PDJE_Wrapper";
    private const string FxEnumClass = "EnumWrapper";
    private const string ManualModeConstant = "FULL_MANUAL_RENDER";
    private const string RenderCompleteMessage = "RENDER COMPLETE";

    private static readonly Dictionary<PdjeFx, string> FxConstantNames = new()
    {
        [PdjeFx.Compressor] = "COMPRESSOR",
        [PdjeFx.Distortion] = "DISTORTION",
        [PdjeFx.Echo] = "ECHO",
        [PdjeFx.Eq] = "EQ",
        [PdjeFx.Filter] = "FILTER",
        [PdjeFx.Flanger] = "FLANGER",
        [PdjeFx.OscFilter] = "OCSFILTER",
        [PdjeFx.Panner] = "PANNER",
        [PdjeFx.Phaser] = "PHASER",
        [PdjeFx.Robot] = "ROBOT",
        [PdjeFx.Roll] = "ROLL",
        [PdjeFx.Trance] = "TRANCE",
        [PdjeFx.Vol] = "VOL",
    };

    private readonly Dictionary<PdjeFx, long> _fxIds = new();
    private readonly HashSet<PdjeFx> _fxEnabled = new();

    private GodotObject? _engine;
    private GodotObject? _player;
    private GodotObject? _musicPanel;
    private GodotObject? _editor;
    private GodotObject? _fxHandle;
    private GodotObject? _fxArgs;
    private long _manualMode;

    public bool IsReady { get; private set; }
    public bool PlayerReady { get; private set; }
    public bool IsDeviceActive { get; private set; }
    public string LoadedTitle { get; private set; } = "";
    public string UnavailableReason { get; private set; } = "";

    /// <summary>확장 DLL이 이 프로세스에 로드돼 있는지(설치 여부 확인용).</summary>
    public static bool ExtensionInstalled => ClassDB.ClassExists(WrapperClass);

    /// <summary>엔진을 만들고 루트 DB를 연다. 경로는 user:// 형식 허용.</summary>
    public bool Initialize(string rootDbPath, string sandboxPath)
    {
        if (IsReady)
            return true;

        if (!ExtensionInstalled)
            return Unavailable("Project DJ 확장이 설치되어 있지 않습니다 (tools/install_project_dj.ps1).");

        var engine = ClassDB.Instantiate(WrapperClass).AsGodotObject();
        if (engine is null)
            return Unavailable("PDJE_Wrapper 인스턴스를 만들 수 없습니다.");
        if (engine is Node node)
            AddChild(node);
        _engine = engine;

        EnsureParentDirectory(rootDbPath);
        EnsureParentDirectory(sandboxPath);
        _sandboxPath = sandboxPath;

        if (!_engine.Call("InitEngine", rootDbPath).AsBool())
            return Unavailable("InitEngine 실패 (루트 DB를 열 수 없음).");

        _manualMode = ClassDB.ClassGetIntegerConstant(WrapperClass, ManualModeConstant);
        foreach (var pair in FxConstantNames)
        {
            if (!ClassDB.ClassHasIntegerConstant(FxEnumClass, pair.Value))
                return Unavailable($"EnumWrapper.{pair.Value} 상수를 찾을 수 없습니다 (확장 버전 확인).");
            _fxIds[pair.Key] = ClassDB.ClassGetIntegerConstant(FxEnumClass, pair.Value);
        }

        IsReady = true;
        return true;
    }

    private string _sandboxPath = "";

    /// <summary>수동 렌더 플레이어를 만든다. bufferFrames는 장치 콜백 단위 프레임 수.</summary>
    public bool InitPlayer(int bufferFrames)
    {
        if (!IsReady || _engine is null)
            return false;
        if (PlayerReady)
            return true;

        if (!_engine.Call("InitPlayer", _manualMode, "void", bufferFrames).AsBool())
            return Fail("InitPlayer 실패");

        _player = _engine.Call("GetPlayer").AsGodotObject();
        _musicPanel = _player?.Call("GetMusicControlPanel").AsGodotObject();
        PlayerReady = _player is not null && _musicPanel is not null;
        return PlayerReady || Fail("플레이어/음악 패널을 가져올 수 없습니다.");
    }

    public bool IsMusicRegistered(string title, string composer)
    {
        if (!IsReady || _engine is null)
            return false;
        return _engine.Call("SearchMusic", title, composer, -1.0).AsGodotArray().Count > 0;
    }

    /// <summary>wav 파일을 루트 DB에 곡으로 등록한다(편집기 흐름: 곡 설정 → 렌더 → 푸시).
    /// 같은 title이 이미 있으면 아무것도 하지 않는다. wavPath는 파일시스템 경로.</summary>
    public bool RegisterMusic(string title, string composer, string wavPath, double sourceBpm)
    {
        if (!IsReady || _engine is null)
            return false;
        if (IsMusicRegistered(title, composer))
            return true;

        var editor = OpenEditor();
        if (editor is null)
            return Fail("InitEditor 실패");

        var musicArg = ClassDB.Instantiate("PDJE_EDITOR_ARG").AsGodotObject();
        if (musicArg is null)
            return Fail("PDJE_EDITOR_ARG를 만들 수 없습니다.");

        if (!editor.Call("ConfigNewMusic", title, composer, wavPath, "0").AsBool())
            return Fail($"곡 설정 실패: {wavPath}");

        musicArg.Call("InitMusicArg", title, sourceBpm.ToString("R", CultureInfo.InvariantCulture), 0, 0, 4);
        if (!editor.Call("AddLine", musicArg).AsBool())
            return Fail("곡 BPM 행 추가 실패");

        string renderMessage = editor.Call("render", "reg_" + title).AsString();
        if (renderMessage != RenderCompleteMessage)
            return Fail($"렌더 실패: {renderMessage}");

        return editor.Call("pushToRootDB", title, composer).AsBool() || Fail("루트 DB 등록 실패");
    }

    /// <summary>편집기는 한 번 열면 프로세스 끝까지 열어 두고 재사용한다 — 닫았다가 다시 여는
    /// InitEditor는 실패한다.</summary>
    private GodotObject? OpenEditor()
    {
        if (_editor is not null)
            return _editor;
        if (_engine is null || !_engine.Call("InitEditor", "rythoom", "none", _sandboxPath).AsBool())
            return null;

        _editor = _engine.Call("GetEditor").AsGodotObject();
        return _editor;
    }

    /// <summary>곡 하나를 패널에 올린다. 한 번에 한 곡만 올려둔다(이전 곡은 내림).</summary>
    public bool LoadMusic(string title, string composer, double bpm)
    {
        if (!PlayerReady || _musicPanel is null)
            return false;

        UnloadMusic();
        _musicPanel.Call("LoadMusic", title, composer, bpm);
        // BPM은 곡 검색 필터라 등록값과 소수 자릿수까지 같아야 찾는다 — 못 찾으면 필터를 끄고(-1) 다시 찾는다.
        if (!ContainsLoaded(title))
            _musicPanel.Call("LoadMusic", title, composer, -1.0);
        if (!ContainsLoaded(title))
            return Fail($"LoadMusic 실패: {title}");

        LoadedTitle = title;
        _fxHandle = _musicPanel.Call("getFXHandle", title).AsGodotObject();
        _fxArgs = _fxHandle?.Call("GetArgSetter").AsGodotObject();
        return _fxHandle is not null && _fxArgs is not null || Fail("FX 핸들을 가져올 수 없습니다.");
    }

    public void UnloadMusic()
    {
        if (_musicPanel is null || LoadedTitle == "")
            return;

        _musicPanel.Call("SetMusic", LoadedTitle, false);
        _musicPanel.Call("UnloadMusic", LoadedTitle);
        LoadedTitle = "";
        _fxHandle = null;
        _fxArgs = null;
        _fxEnabled.Clear();
    }

    /// <summary>재생 속도를 target/origin 배로 맞춘다(절대 지정 — 누적되지 않음). 곡의
    /// 원래 BPM이 origin, 듣고 싶은 BPM이 target이다.</summary>
    public bool SetTempo(double targetBpm, double originBpm)
    {
        if (_musicPanel is null || LoadedTitle == "")
            return false;
        return _musicPanel.Call("ChangeBpm", LoadedTitle, targetBpm, originBpm).AsBool();
    }

    /// <summary>장치를 켜 둔다(소비 프레임 카운트 시작). 재생 호출 지연이 장치 시작
    /// 시간을 포함하지 않도록 곡을 틀기 전에 미리 부른다.</summary>
    public bool ActivateDevice()
    {
        if (!PlayerReady || _player is null)
            return false;
        if (IsDeviceActive)
            return true;

        IsDeviceActive = _player.Call("Activate").AsBool();
        return IsDeviceActive;
    }

    public bool DeactivateDevice()
    {
        if (!PlayerReady || _player is null || !IsDeviceActive)
            return false;

        bool ok = _player.Call("Deactivate").AsBool();
        if (ok)
            IsDeviceActive = false;
        return ok;
    }

    /// <summary>올려둔 곡을 처음부터 튼다. 방금 로드한(또는 멈춘 뒤 되감은) 곡은 이미
    /// 0 위치라 Cue 없이 켜기만 하면 된다 — 시작 직후 Cue를 부르면 앞 ~90ms가 두 번
    /// 재생된다.</summary>
    public bool Play()
    {
        if (!PlayerReady || _musicPanel is null || LoadedTitle == "")
            return false;
        if (!ActivateDevice())
            return false;
        return _musicPanel.Call("SetMusic", LoadedTitle, true).AsBool();
    }

    /// <summary>재생 중인 곡의 위치를 frame(48kHz 프레임)으로 옮긴다 — 루프 이음새에 쓴다.
    /// 옮긴 뒤에도 계속 재생된다. 호출부터 소리가 바뀌기까지 Play보다 약 4ms 더 걸린다(버퍼 48 기준).</summary>
    public bool SeekToFrame(long frame)
    {
        if (!PlayerReady || _musicPanel is null || LoadedTitle == "")
            return false;
        return _musicPanel.Call("CueMusic", LoadedTitle, frame.ToString(CultureInfo.InvariantCulture)).AsBool();
    }

    /// <summary>재생을 멈추고 위치를 유지한다. 끄는 지연과 다시 켜는 지연이 같아(각 약 142ms)
    /// 멈췄다 이어도 박 어긋남이 생기지 않는다.</summary>
    public bool PauseMusic() =>
        PlayerReady && _musicPanel is not null && LoadedTitle != ""
        && _musicPanel.Call("SetMusic", LoadedTitle, false).AsBool();

    public bool ResumeMusic() =>
        PlayerReady && _musicPanel is not null && LoadedTitle != ""
        && _musicPanel.Call("SetMusic", LoadedTitle, true).AsBool();

    /// <summary>곡을 끄고 0 위치로 되감아 둔다.</summary>
    public bool Stop()
    {
        if (!PlayerReady || _musicPanel is null || LoadedTitle == "")
            return false;
        bool ok = _musicPanel.Call("SetMusic", LoadedTitle, false).AsBool();
        _musicPanel.Call("CueMusic", LoadedTitle, "0");
        return ok;
    }

    /// <summary>장치가 지금까지 소비한 프레임 수(48kHz). 장치가 꺼져 있으면 멈춘 값.</summary>
    public long ConsumedFrames()
    {
        if (_player is null)
            return 0;
        string text = _player.Call("GetConsumedFrames").AsString();
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long frames) ? frames : 0;
    }

    public bool SetFxEnabled(PdjeFx fx, bool enabled)
    {
        if (_fxHandle is null || !_fxIds.TryGetValue(fx, out long id))
            return false;

        bool ok = _fxHandle.Call("FX_ON_OFF", id, enabled).AsBool();
        if (ok)
        {
            if (enabled)
                _fxEnabled.Add(fx);
            else
                _fxEnabled.Remove(fx);
        }
        return ok;
    }

    public bool SetFxArg(PdjeFx fx, string key, double value)
    {
        if (_fxArgs is null || !_fxIds.TryGetValue(fx, out long id))
            return false;
        return _fxArgs.Call("SetFXArg", id, key, value).AsBool();
    }

    /// <summary>FX가 꺼져 있으면 켠 뒤 인자를 설정한다.</summary>
    public bool SetFx(PdjeFx fx, string key, double value) =>
        (_fxEnabled.Contains(fx) || SetFxEnabled(fx, true)) && SetFxArg(fx, key, value);

    /// <summary>선형 볼륨(1 = 원본). 볼륨 FX는 한 번 켜 두고 값만 바꾼다.</summary>
    public bool SetVolume(double linear) => SetFx(PdjeFx.Vol, PdjeFxKey.VolPower, Math.Max(0.0, linear));

    /// <summary>등록된 곡에 비트 감지(Beat This, CPU)를 돌려 박 시각(초)을 돌려준다. 38초 곡에
    /// 약 8초가 걸리는 동기 호출이라 개발 도구에서만 쓴다. 감지 결과가 없으면 빈 배열.</summary>
    public double[] DetectBeats(string modelPath, string title, string composer, double bpm)
    {
        if (!IsReady || _engine is null)
            return Array.Empty<double>();

        var ai = ClassDB.Instantiate("PDJE_AI").AsGodotObject();
        var detector = ai?.Call("CreateBeatThisDetector", modelPath).AsGodotObject();
        if (detector is null || !detector.Call("IsInitialized").AsBool())
        {
            Fail($"비트 감지 모델을 열 수 없습니다: {modelPath}");
            return Array.Empty<double>();
        }

        var result = detector.Call("DetectMusic", _engine, title, composer, bpm).AsGodotObject();
        return result is null ? Array.Empty<double>() : result.Call("get_beats").AsFloat64Array();
    }

    private bool ContainsLoaded(string title)
    {
        if (_musicPanel is null)
            return false;
        foreach (var entry in _musicPanel.Call("GetLoadedMusicList").AsGodotArray())
        {
            if (entry.AsString() == title)
                return true;
        }
        return false;
    }

    private static void EnsureParentDirectory(string path)
    {
        string global = ProjectSettings.GlobalizePath(path);
        string? parent = System.IO.Path.GetDirectoryName(global.TrimEnd('/', '\\'));
        if (!string.IsNullOrEmpty(parent))
            DirAccess.MakeDirRecursiveAbsolute(parent);
    }

    private bool Unavailable(string reason)
    {
        UnavailableReason = reason;
        return false;
    }

    private bool Fail(string message)
    {
        GD.PushWarning($"[PdjeBridge] {message}");
        return false;
    }

    public override void _ExitTree()
    {
        if (_player is not null && IsDeviceActive)
        {
            if (LoadedTitle != "")
                _musicPanel?.Call("SetMusic", LoadedTitle, false);
            _player.Call("Deactivate");
            IsDeviceActive = false;
        }

        if (_editor is not null)
            _engine?.Call("CloseEditor");

        _editor = null;
        _fxArgs = null;
        _fxHandle = null;
        _musicPanel = null;
        _player = null;
        _engine = null;
        IsReady = false;
        PlayerReady = false;
    }
}
