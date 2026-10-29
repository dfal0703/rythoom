using System.Collections.Generic;
using System.Linq;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Player;
using Rythoom.Core;
using Rythoom.Core.Combat;
using Rythoom.Core.Items;
using Rythoom.Core.Progression;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 선택지 화면 — 레벨업(악보 해금 / 스킬 강화 3지선다), 스탯 제단(기본 스탯 증가 3지선다), 부서진
/// 상자(나온 아이템을 받을지 말지 2지선다)가 같이 쓴다.
/// GameManager.LevelUpChoiceRequested를 받으면 게임을 멈추고(GetTree().Paused) 마우스를 보이게
/// 한 뒤 카드를 띄운다 — DeathScreen과 같은 ProcessMode=Always 패턴. 카드를 누르거나 1/2/3 키를 누르면 GameManager.ChooseLevelUp으로
/// 돌려주고, 대기 중인 선택이 더 있으면 같은 화면에서 이어서 다음 카드를 보여주며 없으면
/// 닫고 게임을 재개한다.
///
/// 사격 중이던 클릭이 그대로 카드를 눌러버리지 않도록, 카드가 뜬 직후 InputDelaySeconds 동안은
/// 카드가 비활성 상태다. 선택을 건너뛰고 일시정지 메뉴로 빠지지 못하도록 열려 있는 동안
/// ESC는 무시한다. 사망 화면이 떠 있어야 하는 상황(체력 0)에서는 열지 않는다.
///
/// 레이아웃은 코드에서 만든다 — 카드 수가 선택지마다 달라 씬 노드로 고정할 수 없다.
/// </summary>
public partial class LevelUpScreen : Control
{
    [Export] public float InputDelaySeconds = 0.6f;
    [Export] public Vector2 CardSize = new(280f, 300f);
    [Export] public float CardGap = 24f;
    [Export] public int TitleFontSize = 44;
    [Export] public int HintFontSize = 16;
    [Export] public int CardTagFontSize = 16;
    [Export] public int CardNameFontSize = 28;
    [Export] public int CardFontSize = 18;
    [Export] public int CardPadding = 20;
    [Export] public Color DimColor = new(0f, 0f, 0f, 0.7f);
    [Export] public Color TitleColor = new(1f, 0.85f, 0.25f, 1f);
    [Export] public Color EnhanceTagColor = new(0.4f, 0.9f, 0.55f, 1f);
    [Export] public Color StatTagColor = new(0.45f, 0.78f, 1f, 1f);
    [Export] public Color ItemTagColor = new(1f, 0.65f, 0.3f, 1f);
    [Export] public Color DeclineTagColor = new(0.7f, 0.7f, 0.75f, 1f);
    [Export] public Color HintColor = new(1f, 1f, 1f, 0.7f);
    [Export] public Color CardColor = new(0.12f, 0.12f, 0.15f, 0.96f);
    [Export] public Color CardHoverColor = new(0.2f, 0.2f, 0.26f, 0.98f);
    [Export] public Color CardBorderColor = new(1f, 1f, 1f, 0.35f);
    [Export] public Color CardBodyColor = new(0.9f, 0.9f, 0.9f, 1f);
    /// <summary>입력 잠금 동안 카드를 흐리게 보이는 배율 — 아직 못 누른다는 표시.</summary>
    [Export] public Color LockedCardModulate = new(1f, 1f, 1f, 0.5f);

    private GameManager _gameManager = null!;
    private PlayerHealth _health = null!;
    private Label _titleLabel = null!;
    private Label _hintLabel = null!;
    private HBoxContainer _cardRow = null!;
    private readonly List<Button> _cardButtons = new();
    private Tween? _unlockTween;
    private bool _inputLocked;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;

        _health = GetNode<PlayerHealth>("%Health");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        BuildLayout();
        _gameManager.LevelUpChoiceRequested += OnLevelUpChoiceRequested;
    }

    public override void _ExitTree()
    {
        _gameManager.LevelUpChoiceRequested -= OnLevelUpChoiceRequested;
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible)
            return;
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        if (key.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        int index = key.Keycode switch
        {
            Key.Key1 => 0,
            Key.Key2 => 1,
            Key.Key3 => 2,
            _ => -1,
        };
        if (index < 0)
            return;

        GetViewport().SetInputAsHandled();
        Choose(index);
    }

    private void BuildLayout()
    {
        var dim = new ColorRect { Color = DimColor, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(dim);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 20);
        center.AddChild(column);

        _titleLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _titleLabel.AddThemeFontSizeOverride("font_size", TitleFontSize);
        _titleLabel.AddThemeColorOverride("font_color", TitleColor);
        column.AddChild(_titleLabel);

        _hintLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _hintLabel.AddThemeFontSizeOverride("font_size", HintFontSize);
        _hintLabel.AddThemeColorOverride("font_color", HintColor);
        column.AddChild(_hintLabel);

        _cardRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        _cardRow.AddThemeConstantOverride("separation", Mathf.RoundToInt(CardGap));
        column.AddChild(_cardRow);
    }

    private void OnLevelUpChoiceRequested()
    {
        if (_health.CurrentHealth <= 0.0)
            return;

        ShowChoices();
    }

    private void ShowChoices()
    {
        _titleLabel.Text = _gameManager.CurrentChoiceSource switch
        {
            ChoiceSource.StatAltar => "스탯 제단",
            ChoiceSource.Chest => "보물 상자",
            _ => $"레벨 {_gameManager.CurrentLevelUpLevel}",
        };

        foreach (var oldButton in _cardButtons)
        {
            _cardRow.RemoveChild(oldButton);
            oldButton.QueueFree();
        }
        _cardButtons.Clear();

        var choices = _gameManager.CurrentLevelUpChoices;
        string keys = string.Join(" / ", Enumerable.Range(1, choices.Count));
        _hintLabel.Text = $"하나를 선택하세요  ({keys} 키로도 선택할 수 있습니다)";
        for (int i = 0; i < choices.Count; i++)
        {
            var button = CreateCard(i, choices[i]);
            _cardRow.AddChild(button);
            _cardButtons.Add(button);
        }

        LockInput();

        if (!Visible)
        {
            Visible = true;
            GetTree().Paused = true;
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    /// <summary>카드 한 장 — 눌리는 Button 위에 종류(색 구분)/이름/설명 라벨을 위쪽부터 쌓는다.
    /// Button 자체 텍스트는 세로 중앙에 놓여 카드마다 시작 위치가 달라지므로 쓰지 않는다.</summary>
    private Button CreateCard(int index, LevelUpChoice choice)
    {
        string name;
        string tag;
        string body;
        Color tagColor;
        Color borderColor = CardBorderColor;
        switch (choice.Kind)
        {
            case LevelUpChoiceKind.UnlockSheet:
                name = SkillDescriptions.NameOf(choice.SkillId);
                tag = $"[{index + 1}]  악보 해금";
                body = SkillDescriptions.FindDetail(choice.SkillId) ?? "";
                tagColor = TitleColor;
                break;
            case LevelUpChoiceKind.EnhanceSkill:
                int nextLevel = _gameManager.SkillEnhancements.LevelOf(choice.SkillId) + 1;
                name = SkillDescriptions.NameOf(choice.SkillId);
                tag = $"[{index + 1}]  스킬 강화  Lv.{nextLevel}";
                body = SkillDescriptions.FindEnhancement(choice.SkillId, nextLevel) ?? "";
                tagColor = EnhanceTagColor;
                break;
            case LevelUpChoiceKind.BoostDamage:
                int boostLevel = _gameManager.SkillEnhancements.DamageBoostLevelOf(choice.SkillId);
                name = SkillDescriptions.NameOf(choice.SkillId);
                tag = $"[{index + 1}]  피해 증가  +{boostLevel * SkillEnhancements.DamageBoostPerLevel * 100:0}% → +{(boostLevel + 1) * SkillEnhancements.DamageBoostPerLevel * 100:0}%";
                body = SkillDescriptions.DamageBoostText(choice.SkillId);
                tagColor = EnhanceTagColor;
                break;
            case LevelUpChoiceKind.TakeItem:
                int ownedLevel = _gameManager.Progression.Items.LevelOf(choice.Item);
                int nextItemLevel = ownedLevel + 1;
                Rarity itemRarity = ItemEffects.RarityOf(choice.Item);
                string itemRarityText = $"[{RarityInfo.NameOf(itemRarity)}]";
                name = ItemDescriptions.NameOf(choice.Item);
                tag = ownedLevel == 0
                    ? $"[{index + 1}]  {itemRarityText} 아이템 획득"
                    : $"[{index + 1}]  {itemRarityText} 아이템 강화  Lv.{nextItemLevel}";
                body = ItemDescriptions.Describe(choice.Item, nextItemLevel);
                if (ownedLevel > 0)
                    body += $"\n\n현재 Lv.{ownedLevel} → Lv.{nextItemLevel}";
                tagColor = RarityColors.For(itemRarity);
                borderColor = tagColor;
                break;
            case LevelUpChoiceKind.DeclineItem:
                name = "받지 않는다";
                tag = $"[{index + 1}]  획득 안 함";
                body = $"{ItemDescriptions.NameOf(choice.Item)} 아이템을 포기한다.\n\n상자는 다시 열 수 없다.";
                var owned = _gameManager.Progression.Items;
                if (owned.LevelOf(ItemKind.Discernment) > 0 && owned.DeclineCount < ItemEffects.DiscernmentMaxDeclines)
                    body += $"\n\n안목 {owned.DeclineCount}/{ItemEffects.DiscernmentMaxDeclines} → {owned.DeclineCount + 1}/{ItemEffects.DiscernmentMaxDeclines}";
                tagColor = DeclineTagColor;
                break;
            default:
                name = StatDescriptions.NameOf(choice.Stat);
                tag = $"[{index + 1}]  [{RarityInfo.NameOf(choice.Rarity)}] 스탯 증가";
                body = $"{StatDescriptions.IncreaseText(choice.Stat, choice.Rarity)}\n\n{StatDescriptions.CurrentText(choice.Stat, _gameManager.Progression.Stats)}";
                tagColor = RarityColors.For(choice.Rarity);
                borderColor = tagColor;
                break;
        }

        var button = new Button { CustomMinimumSize = CardSize, FocusMode = FocusModeEnum.None };
        button.AddThemeStyleboxOverride("normal", CreateCardStyle(CardColor, borderColor));
        button.AddThemeStyleboxOverride("disabled", CreateCardStyle(CardColor, borderColor));
        button.AddThemeStyleboxOverride("hover", CreateCardStyle(CardHoverColor, TitleColor));
        button.AddThemeStyleboxOverride("pressed", CreateCardStyle(CardColor, TitleColor));
        button.Pressed += () => Choose(index);

        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" })
            margin.AddThemeConstantOverride(side, CardPadding);
        button.AddChild(margin);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 12);
        margin.AddChild(column);

        column.AddChild(CreateCardLabel(tag, CardTagFontSize, tagColor));
        column.AddChild(CreateCardLabel(name, CardNameFontSize, Colors.White));
        column.AddChild(CreateCardLabel(body, CardFontSize, CardBodyColor, wrap: true));
        return button;
    }

    private static Label CreateCardLabel(string text, int fontSize, Color color, bool wrap = false)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static StyleBoxFlat CreateCardStyle(Color background, Color border)
    {
        var style = new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
        };
        style.SetBorderWidthAll(2);
        return style;
    }

    private void LockInput()
    {
        _inputLocked = true;
        foreach (var button in _cardButtons)
        {
            button.Disabled = true;
            button.Modulate = LockedCardModulate;
        }

        _unlockTween?.Kill();
        _unlockTween = CreateTween();
        _unlockTween.TweenInterval(InputDelaySeconds);
        _unlockTween.TweenCallback(Callable.From(UnlockInput));
    }

    private void UnlockInput()
    {
        _inputLocked = false;
        foreach (var button in _cardButtons)
        {
            button.Disabled = false;
            button.Modulate = Colors.White;
        }
    }

    private void Choose(int index)
    {
        if (_inputLocked || index < 0 || index >= _cardButtons.Count)
            return;

        _gameManager.ChooseLevelUp(index);

        // ChooseLevelUp이 대기 중인 다음 레벨업을 같은 호출 안에서 열었다면 ShowChoices가 이미
        // 다시 불려 카드가 새로 깔려 있다 — 더 열린 게 없을 때만 닫는다.
        if (_gameManager.CurrentLevelUpChoices.Count == 0)
            Close();
    }

    private void Close()
    {
        _unlockTween?.Kill();
        Visible = false;
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }
}
