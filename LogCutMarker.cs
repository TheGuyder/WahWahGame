using UnityEngine;

/// <summary>
/// Отметка разруба: линия поперёк лежащего ствола или бревна (по его ширине) в том месте,
/// где оно разрубится, если ударить прямо сейчас.
///
/// Спрайт линии можно назначить свой (Line Sprite). Он НЕ растягивается, а тайлится (повторяется)
/// по ширине бревна, так что на толстых и тонких брёвнах пунктир выглядит одинаково.
/// Для корректного тайлинга у спрайта лучше выставить Mesh Type = Full Rect (Sprite Editor / Import Settings).
/// Если спрайт не назначен — рисуется белый пунктир по умолчанию.
///
/// PlayerChopper создаёт отметку сам. Чтобы настроить её — добавьте этот компонент на пустой объект сцены
/// и перетащите его в поле Marker у PlayerChopper.
/// </summary>
public class LogCutMarker : MonoBehaviour
{
    [Tooltip("Свой спрайт линии. Тайлится по ширине бревна. Пусто = белый пунктир по умолчанию.")]
    public Sprite lineSprite;
    [Tooltip("ВКЛ — спрайт нарисован вертикально (узор идёт вдоль оси Y). ВЫКЛ — горизонтально (вдоль оси X). " +
             "Для спрайта по умолчанию не важно.")]
    public bool spriteIsVertical = false;
    [Tooltip("Масштаб спрайта (размер штрихов и толщина линии)")]
    public float spriteScale = 1f;
    public Color lineColor = Color.white;
    [Tooltip("На сколько линия выступает за края бревна (0 = ровно по ширине)")]
    public float linePadding = 0f;
    public int sortingOrder = 500;

    SpriteRenderer line;
    Sprite defaultSprite;
    bool visible = true;

    void Awake()
    {
        var go = new GameObject("Line");
        go.transform.SetParent(transform, false);

        line = go.AddComponent<SpriteRenderer>();
        line.drawMode = SpriteDrawMode.Tiled;               // тайлинг, а не растягивание
        line.tileMode = SpriteTileMode.Continuous;
        line.sortingOrder = sortingOrder;

        Hide();
    }

    void OnDestroy()
    {
        if (defaultSprite != null)
        {
            Destroy(defaultSprite.texture);
            Destroy(defaultSprite);
        }
    }

    public void Hide()
    {
        if (!visible) return;
        visible = false;
        gameObject.SetActive(false);
    }

    Sprite GetSprite()
    {
        if (lineSprite != null) return lineSprite;
        if (defaultSprite == null) defaultSprite = MakeDefaultDashSprite();
        return defaultSprite;
    }

    /// <summary>Белый пунктир: штрих 20 px, пропуск 12 px, толщина 4 px (при 100 px на юнит).</summary>
    static Sprite MakeDefaultDashSprite()
    {
        const int w = 32, h = 4, dash = 20;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat
        };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            px[y * w + x] = x < dash ? Color.white : new Color(1f, 1f, 1f, 0f);
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    public void Show(CutPreview pv)
    {
        if (!visible)
        {
            visible = true;
            gameObject.SetActive(true);
        }

        Sprite spr = GetSprite();
        if (line.sprite != spr) line.sprite = spr;

        float scale = Mathf.Max(0.0001f, spriteScale);
        Vector2 d = pv.axisDir.normalized;
        Vector2 p = new Vector2(-d.y, d.x);                          // поперёк бревна
        float lengthInSpriteUnits = (pv.thickness + linePadding * 2f) / scale;

        // Тайлится вдоль оси узора спрайта; толщина линии — натуральная толщина спрайта
        Vector2 natural = spr.bounds.size;
        Vector2 size;
        float angle = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
        if (spriteIsVertical)
        {
            size = new Vector2(natural.x, lengthInSpriteUnits);
            angle -= 90f;
        }
        else
        {
            size = new Vector2(lengthInSpriteUnits, natural.y);
        }

        Transform t = line.transform;
        t.localScale = new Vector3(scale, scale, 1f);
        t.rotation = Quaternion.Euler(0f, 0f, angle);
        line.size = size;
        line.color = lineColor;

        // Нарисованный прямоугольник привязан к pivot спрайта — сдвигаем так, чтобы его центр лёг на метку
        Vector2 pivotNorm = new Vector2(spr.pivot.x / Mathf.Max(1f, spr.rect.width),
                                        spr.pivot.y / Mathf.Max(1f, spr.rect.height));
        Vector2 localCenter = new Vector2((0.5f - pivotNorm.x) * size.x, (0.5f - pivotNorm.y) * size.y) * scale;
        Vector2 worldOffset = (Vector2)(t.rotation * new Vector3(localCenter.x, localCenter.y, 0f));
        t.position = new Vector3(pv.markCenter.x - worldOffset.x, pv.markCenter.y - worldOffset.y, 0f);
    }
}
