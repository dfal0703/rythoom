using System;
using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// HD2D 방식 placeholder 텍스처 생성기 — 실제 픽셀아트가 들어오기 전까지, 3D
/// 프리미티브 메쉬 대신 카메라를 향하는 2D 스프라이트(Sprite3D)에 붙일 간단한
/// 실루엣 텍스처를 코드로 만든다. 색은 텍스처가 아니라 Sprite3D.Modulate로
/// 입히므로 텍스처 자체는 흑백 하나씩만 만들어 재사용한다.
/// </summary>
public static class PlaceholderSprite
{
    private static Texture2D? _orbTexture;
    private static Texture2D? _blobTexture;
    private static Texture2D? _muzzleFlashTexture;
    private static Texture2D? _muzzleGlowTexture;

    /// <summary>제단 위에 떠 있는 원소 아이콘용 원형 텍스처.</summary>
    public static Texture2D OrbTexture => _orbTexture ??= BuildOrbTexture();

    /// <summary>샌드백 같은 캐릭터형 소품용 단순 실루엣 텍스처.</summary>
    public static Texture2D BlobTexture => _blobTexture ??= BuildBlobTexture();

    /// <summary>총구 화염의 또렷한 별 모양 코어 — 색이 항상 고정(불꽃)이라 다른
    /// 텍스처와 달리 흑백이 아니라 중심(백열)~가장자리(주황) 그라데이션을 직접
    /// 굽는다(Modulate로 틴트할 일이 없어서).</summary>
    public static Texture2D MuzzleFlashTexture => _muzzleFlashTexture ??= BuildMuzzleFlashTexture();

    /// <summary>총구 화염 뒤에 겹쳐 까는 크고 부드러운 광원 — 실제 총구화염 사진도
    /// 또렷한 불꽃 하나가 아니라 그 주위로 넓게 번지는 부드러운 빛무리가 함께
    /// 보인다. 별 모양 없이 순수 원형 감쇠만 있어 MuzzleFlashTexture보다 훨씬 크게
    /// 깔아도 형태가 튀지 않는다.</summary>
    public static Texture2D MuzzleGlowTexture => _muzzleGlowTexture ??= BuildMuzzleGlowTexture();

    private static Texture2D BuildOrbTexture(int size = 64)
    {
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        Vector2 center = new(size / 2f, size / 2f);
        float radius = size / 2f - 2f;
        Vector2 highlightCenter = center + new Vector2(-radius * 0.35f, -radius * 0.35f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new(x + 0.5f, y + 0.5f);
                float dist = p.DistanceTo(center);
                if (dist > radius)
                {
                    image.SetPixel(x, y, new Color(0, 0, 0, 0));
                    continue;
                }

                float shade = 1.0f - Mathf.Clamp(dist / radius * 0.6f, 0f, 0.6f);
                float highlight = Mathf.Clamp(1.0f - p.DistanceTo(highlightCenter) / (radius * 0.6f), 0f, 1f) * 0.5f;
                float v = Mathf.Clamp(shade + highlight, 0f, 1f);
                image.SetPixel(x, y, new Color(v, v, v, 1));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>중심에서 4방향으로 뾰족하게 뻗는 별 모양(각도의 cos 4배수로 뾰족한
    /// 정도를 조절) + 거리에 따른 부드러운 감쇠(alpha)로, 실제 총구화염처럼 "부피"가
    /// 아니라 밝은 평면 플레어로 보이게 한다. 3D 콘/구체 프리미티브보다 이 쪽이
    /// 자연스럽다 — 어느 각도에서 봐도(빌보드) 항상 또렷한 별 모양이 유지된다.</summary>
    private static Texture2D BuildMuzzleFlashTexture(int size = 64)
    {
        const float coreRadiusRatio = 0.3f;
        const float spikeSharpness = 6f;
        return BuildRadialFlareTexture(size, new Color(1f, 0.98f, 0.9f), new Color(1f, 0.55f, 0.15f),
            glowPower: 1.1f,
            maxRadiusRatioForAngle: angle =>
                coreRadiusRatio + (1f - coreRadiusRatio) * Mathf.Pow(Mathf.Max(Mathf.Cos(angle * 4f), 0f), spikeSharpness));
    }

    /// <summary>별 모양 스파이크 없이 중심에서 부드럽게 퍼지는 원형 감쇠만 굽는다 —
    /// MuzzleFlashTexture(코어)와 겹쳐서 크게 깔아두는 광원용.</summary>
    private static Texture2D BuildMuzzleGlowTexture(int size = 64) =>
        BuildRadialFlareTexture(size, new Color(1f, 0.95f, 0.8f), new Color(1f, 0.45f, 0.1f), glowPower: 2.2f);

    /// <summary>MuzzleFlashTexture/MuzzleGlowTexture가 공유하는 방사형 텍스처 루프 —
    /// 중심에서 바깥으로 inner→outer 색이 섞이고 알파가 감쇠한다.
    /// maxRadiusRatioForAngle을 생략하면 순수 원형(Glow), 각도별 최대 반경 함수를
    /// 주면 그 모양(예: 별 스파이크, Flash)대로 잘린다.</summary>
    private static Texture2D BuildRadialFlareTexture(int size, Color inner, Color outer, float glowPower,
        Func<float, float>? maxRadiusRatioForAngle = null)
    {
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        Vector2 center = new(size / 2f, size / 2f);
        float maxSpan = size / 2f - 1f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 offset = new Vector2(x + 0.5f, y + 0.5f) - center;
                float distRatio = offset.Length() / maxSpan;
                float maxRadiusRatio = maxRadiusRatioForAngle is null
                    ? 1f
                    : maxRadiusRatioForAngle(Mathf.Atan2(offset.Y, offset.X));
                if (distRatio > maxRadiusRatio)
                {
                    image.SetPixel(x, y, new Color(0, 0, 0, 0));
                    continue;
                }

                float falloff = 1f - distRatio / maxRadiusRatio;
                float alpha = Mathf.Pow(falloff, glowPower);
                Color color = inner.Lerp(outer, distRatio);
                image.SetPixel(x, y, new Color(color.R, color.G, color.B, alpha));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    private static Texture2D BuildBlobTexture(int width = 40, int height = 64)
    {
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        Vector2 headCenter = new(width / 2f, height * 0.22f);
        float headRadius = width * 0.28f;
        Rect2 bodyRect = new(width * 0.12f, height * 0.32f, width * 0.76f, height * 0.62f);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bool inHead = new Vector2(x + 0.5f, y + 0.5f).DistanceTo(headCenter) <= headRadius;
                bool inBody = bodyRect.HasPoint(new Vector2(x, y));
                image.SetPixel(x, y, inHead || inBody ? new Color(1, 1, 1, 1) : new Color(0, 0, 0, 0));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }
}
