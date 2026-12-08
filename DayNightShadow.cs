using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(SpriteRenderer))]
public class DayNightShadow : MonoBehaviour
{
    public enum ShadowMode
    {
        ObjectSilhouette,
        CustomSprite
    }

    private static readonly List<DayNightShadow> ActiveShadows = new List<DayNightShadow>(128);
    public static IReadOnlyList<DayNightShadow> AllActive => ActiveShadows;

    [Header("Источник формы")]
    [SerializeField] private ShadowMode shadowMode = ShadowMode.ObjectSilhouette;
    [SerializeField] private Sprite customShadowSprite;
    [Tooltip("Включите, если хотите задать индивидуальную длину/ширину тени специально для этого объекта вместо общих настроек контроллера.")]
    [SerializeField] private bool overrideControllerSettings = false;

    [Header("Дополнительно для этого объекта")]
    [Tooltip("Сдвиг точки крепления тени (например, если pivot спрайта не ровно у корней/ног).")]
    [SerializeField] private Vector2 baseOffset = Vector2.zero;
    [Tooltip("Множитель длины тени для этого конкретного объекта (1 = как у всех).")]
    [Range(0.1f, 3f)]
    [SerializeField] private float lengthMultiplier = 1f;

    [Header("Индивидуальные настройки (если включён Override Controller Settings)")]
    [SerializeField] private Material flatColorMaterial;
    [SerializeField] private Material customSpriteMaterial;
    [SerializeField] private Color shadowColor = new Color(0.05f, 0.08f, 0.14f, 1f);
    [SerializeField] private string shadowSortingLayer = "";
    [FormerlySerializedAs("orderInLayer")]
    [SerializeField] private int shadowSortingOrder = -950;
    [SerializeField] private float noonLength = 0.26f;
    [SerializeField] private float horizonLength = 2.15f;
    [SerializeField] private float noonWidth = 0.85f;
    [SerializeField] private float horizonWidth = 1.05f;
    [SerializeField] private float lengthCurve = 1.35f;
    [SerializeField] private float offsetPerLength = 0f;
    [SerializeField] private float twilightHours = 1.4f;

    private SpriteRenderer sourceRenderer;

    // Кэшированные данные кадра для рендера в общую RenderTexture карту теней
    private bool isVisibleThisFrame;
    private Sprite currentSprite;
    private Matrix4x4 shadowMatrix;

    // Кэш меша для быстрого рисования через CommandBuffer.DrawMesh без создания дочерних GameObject'ов
    private static readonly Dictionary<int, Mesh> SpriteMeshCache = new Dictionary<int, Mesh>(64);

    public bool IsReadyToRender => isVisibleThisFrame && currentSprite != null;
    public Sprite CurrentSprite => currentSprite;
    public Matrix4x4 ShadowMatrix => shadowMatrix;

    private void Awake()
    {
        sourceRenderer = GetComponent<SpriteRenderer>();

        if (DayNightShadowController.ShouldSkipRenderer(sourceRenderer))
        {
            enabled = false;
            return;
        }

        // Гарантируем валидный множитель для старых префабов, где поле ещё не было сериализовано
        if (lengthMultiplier <= 0.001f)
            lengthMultiplier = 1f;
    }

    private void OnEnable()
    {
        if (sourceRenderer == null)
            sourceRenderer = GetComponent<SpriteRenderer>();

        if (DayNightShadowController.ShouldSkipRenderer(sourceRenderer))
        {
            enabled = false;
            return;
        }

        if (lengthMultiplier <= 0.001f)
            lengthMultiplier = 1f;

        if (!ActiveShadows.Contains(this))
            ActiveShadows.Add(this);
    }

    private void OnDisable()
    {
        isVisibleThisFrame = false;
        ActiveShadows.Remove(this);
    }

    /// <summary>
    /// Вызывается контроллером в LateUpdate перед рендером общей карты теней.
    /// Считает реалистичную проекцию тени на землю вокруг основания (ног/ствола) спрайта.
    /// </summary>
    public void UpdateShadowProjection(
        DayNightShadowController clock,
        Vector2 shadowDirection,
        float sunElevation01,
        Rect cameraWorldBounds)
    {
        isVisibleThisFrame = false;

        if (sourceRenderer == null || !sourceRenderer.enabled || !gameObject.activeInHierarchy)
            return;

        Sprite sprite = shadowMode == ShadowMode.ObjectSilhouette
            ? sourceRenderer.sprite
            : customShadowSprite;

        if (sprite == null)
            return;

        currentSprite = sprite;

        float mult = lengthMultiplier > 0.001f ? lengthMultiplier : 1f;
        float noonLen = GetSetting(noonLength, clock.NoonShadowLength) * mult;
        float horizLen = GetSetting(horizonLength, clock.HorizonShadowLength) * mult;
        float noonWid = GetSetting(noonWidth, clock.NoonShadowWidth);
        float horizWid = GetSetting(horizonWidth, clock.HorizonShadowWidth);
        float curve = GetSetting(lengthCurve, clock.ShadowLengthCurve);
        float extraOffset = GetSetting(offsetPerLength, clock.ShadowOffsetPerLength);

        // Высота светила: 1 в полдень (короткая чёткая тень), 0 у горизонта (длинная мягкая тень)
        float lengthFactor = Mathf.Pow(1f - Mathf.Clamp01(sunElevation01), Mathf.Max(0.05f, curve));
        float lengthScale = Mathf.Lerp(noonLen, horizLen, lengthFactor);
        float widthScale = Mathf.Lerp(noonWid, horizWid, lengthFactor);

        // Находим точку основания объекта в мире:
        // Если pivot спрайта уже задан у основания (как у твоих деревьев и игрока), transform.position — это и есть корни/ноги.
        // Если pivot по центру (мелкие предметы/камни), привязываем основание ближе к нижней границе спрайта, чтобы тень вращалась вокруг низа.
        Bounds localSpriteBounds = sprite.bounds;
        Transform t = sourceRenderer.transform;
        Vector3 lossy = t.lossyScale;

        float spriteHeight = Mathf.Max(0.001f, localSpriteBounds.size.y);
        float pivotFromBottomRatio = Mathf.Clamp01(-localSpriteBounds.min.y / spriteHeight);

        Vector3 anchorLocal = Vector3.zero;
        if (pivotFromBottomRatio > 0.3f && pivotFromBottomRatio < 0.7f)
        {
            anchorLocal.y = localSpriteBounds.min.y * 0.8f;
        }

        Vector3 worldAnchor = t.TransformPoint(anchorLocal) + (Vector3)baseOffset;

        // Быстрое отсечение объектов далеко за пределами камеры с запасом на длину падающей тени
        float maxReach = Mathf.Max(localSpriteBounds.size.x * Mathf.Abs(lossy.x), spriteHeight * Mathf.Abs(lossy.y))
                         * Mathf.Max(1f, lengthScale) + 2f;
        if (worldAnchor.x + maxReach < cameraWorldBounds.xMin ||
            worldAnchor.x - maxReach > cameraWorldBounds.xMax ||
            worldAnchor.y + maxReach < cameraWorldBounds.yMin ||
            worldAnchor.y - maxReach > cameraWorldBounds.yMax)
        {
            return;
        }

        // Направление падения тени на земле (локальная ось +Y спрайта ложится вдоль shadowDirection)
        float angleDeg = Mathf.Atan2(-shadowDirection.x, shadowDirection.y) * Mathf.Rad2Deg;
        Quaternion worldRot = Quaternion.Euler(0f, 0f, angleDeg);

        // Учитываем масштаб исходного объекта и отражение (flipX / flipY)
        bool flipX = shadowMode == ShadowMode.ObjectSilhouette && sourceRenderer.flipX;
        bool flipY = shadowMode == ShadowMode.ObjectSilhouette && sourceRenderer.flipY;

        float signX = (lossy.x < 0f ? -1f : 1f) * (flipX ? -1f : 1f);
        float signY = (lossy.y < 0f ? -1f : 1f) * (flipY ? -1f : 1f);

        Vector3 finalScale = new Vector3(
            Mathf.Abs(lossy.x) * widthScale * signX,
            Mathf.Abs(lossy.y) * lengthScale * signY,
            1f
        );

        // Компенсируем сдвиг anchorLocal, чтобы точка основания стояла как вкопанная при вращении тени вокруг объекта
        Vector3 scaledAnchorOffset = new Vector3(
            anchorLocal.x * finalScale.x,
            anchorLocal.y * finalScale.y,
            0f
        );
        Vector3 extraPush = (Vector3)(shadowDirection * ((lengthScale - noonLen) * extraOffset));
        Vector3 worldPos = worldAnchor - (worldRot * scaledAnchorOffset) + extraPush;
        worldPos.z = 0f;

        shadowMatrix = Matrix4x4.TRS(worldPos, worldRot, finalScale);
        isVisibleThisFrame = true;
    }

    public static Mesh GetOrCreateSpriteMesh(Sprite sprite)
    {
        if (sprite == null)
            return null;

        int id = sprite.GetInstanceID();
        if (SpriteMeshCache.TryGetValue(id, out Mesh cached) && cached != null)
            return cached;

        Vector2[] spriteVerts = sprite.vertices;
        ushort[] spriteTris = sprite.triangles;
        Vector2[] spriteUVs = sprite.uv;

        Vector3[] verts3D = new Vector3[spriteVerts.Length];
        Color32[] colors = new Color32[spriteVerts.Length];
        Color32 white = new Color32(255, 255, 255, 255);
        for (int i = 0; i < spriteVerts.Length; i++)
        {
            verts3D[i] = new Vector3(spriteVerts[i].x, spriteVerts[i].y, 0f);
            colors[i] = white;
        }

        int[] tris = new int[spriteTris.Length];
        for (int i = 0; i < spriteTris.Length; i++)
            tris[i] = spriteTris[i];

        Mesh mesh = new Mesh
        {
            name = $"ShadowMesh_{sprite.name}",
            hideFlags = HideFlags.HideAndDontSave
        };
        mesh.SetVertices(verts3D);
        mesh.SetUVs(0, spriteUVs);
        mesh.SetColors(colors);
        mesh.SetTriangles(tris, 0, true);

        SpriteMeshCache[id] = mesh;
        return mesh;
    }

    public static void ClearMeshCache()
    {
        foreach (KeyValuePair<int, Mesh> kv in SpriteMeshCache)
        {
            if (kv.Value != null)
                DestroyImmediate(kv.Value);
        }
        SpriteMeshCache.Clear();
    }

    private float GetSetting(float localValue, float globalValue)
    {
        return overrideControllerSettings ? localValue : globalValue;
    }
}
