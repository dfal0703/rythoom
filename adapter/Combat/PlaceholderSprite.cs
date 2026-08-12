using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// HD2D 방식 placeholder 텍스처 생성기. 실제 픽셀아트가 들어오기 전까지, 3D 프리미티브
/// 메쉬 대신 카메라를 향하는 2D 스프라이트(Sprite3D)에 붙일 간단한 실루엣 텍스처를
/// 코드로 만들어 쓴다. 색은 텍스처가 아니라 Sprite3D.Modulate로 입히므로 텍스처 자체는
/// 흑백 하나씩만 만들어 재사용한다. 실제 아트가 들어오면 이 파일과 사용처의
/// Texture 할당 줄만 지우면 됨.
/// </summary>
public static class PlaceholderSprite
{
    private static Texture2D? _orbTexture;
    private static Texture2D? _blobTexture;
    private static Texture2D? _squareTexture;

    /// <summary>제단 위에 떠 있는 원소 아이콘용 원형 텍스처.</summary>
    public static Texture2D OrbTexture => _orbTexture ??= BuildOrbTexture();

    /// <summary>샌드백 같은 캐릭터형 소품용 단순 실루엣 텍스처.</summary>
    public static Texture2D BlobTexture => _blobTexture ??= BuildBlobTexture();

    /// <summary>적 placeholder용 단순 사각형 텍스처 — 실제 아트 나오기 전까지 자리만
    /// 채우는 용도라 그냥 흰 사각형 하나로 퉁친다.</summary>
    public static Texture2D SquareTexture => _squareTexture ??= BuildSquareTexture();

    private static Texture2D BuildOrbTexture(int size = 64)
    {
        var image = Image.Create(size, size, false, Image.Format.Rgba8);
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

    private static Texture2D BuildBlobTexture(int width = 40, int height = 64)
    {
        var image = Image.Create(width, height, false, Image.Format.Rgba8);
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

    private static Texture2D BuildSquareTexture(int size = 32)
    {
        var image = Image.Create(size, size, false, Image.Format.Rgba8);
        image.Fill(new Color(1, 1, 1, 1));
        return ImageTexture.CreateFromImage(image);
    }
}
