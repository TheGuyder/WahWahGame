using UnityEngine;

[RequireComponent(typeof(SpriteRenderer))]
public class DayNightShadow : MonoBehaviour
{
    public enum ShadowMode
    {
        ObjectSilhouette,
        CustomSprite
    }

    [Header("Источник формы")]
    [SerializeField] private ShadowMode shadowMode = ShadowMode.ObjectSilhouette;
    [SerializeField] private Sprite customShadowSprite;
    [Tooltip("Использовать общие настройки контроллера. Отключите, чтобы настроить тень только для этого спрайта.")]
    [SerializeField] private bool useControllerSettings = true;

    [Header("Материалы")]
    [Tooltip("Необязательно: материал-силуэт только для этого объекта. По умолчанию берётся из контроллера.")]
    [SerializeField] private Material flatColorMaterial;
    [SerializeField] private Material customSpriteMaterial;

    [Header("Цвет и порядок")]
    [SerializeField] private Color shadowColor = new Color(0.06f, 0.08f, 0.12f, 1f);
    [SerializeField] private string shadowSortingLayer = "";
    [SerializeField] private int orderInLayer = -1;

    [Header("Длина и ширина")]
    [SerializeField] private float noonLength = 0.08f;
    [SerializeField] private float horizonLength = 2.8f;
    [SerializeField] private float noonWidth = 0.45f;
    [SerializeField] private float horizonWidth = 1f;
    [SerializeField] private float lengthCurve = 1f;
    [SerializeField] private float offsetPerLength = 0.5f;

    [Header("Рассвет и закат")]
    [SerializeField] private float twilightHours = 1f;

    private static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");

    private SpriteRenderer sourceRenderer;
    private SpriteRenderer shadowRenderer;
    private Transform shadowTransform;
    private Material defaultMaterial;
    private MaterialPropertyBlock propertyBlock;
    private ShadowMode appliedMode;

    private void Awake()
    {
        sourceRenderer = GetComponent<SpriteRenderer>();
        propertyBlock = new MaterialPropertyBlock();

        GameObject shadowObject = new GameObject("Generated Shadow");
        shadowObject.layer = gameObject.layer;
        shadowTransform = shadowObject.transform;
        shadowTransform.SetParent(transform, false);

        shadowRenderer = shadowObject.AddComponent<SpriteRenderer>();
        defaultMaterial = shadowRenderer.sharedMaterial;

        ApplyMode();
    }

    private void LateUpdate()
    {
        if (sourceRenderer == null || shadowRenderer == null)
            return;

        if (appliedMode != shadowMode)
            ApplyMode();

        DayNightShadowController clock = DayNightShadowController.Instance;
        if (clock == null)
            return;

        ApplyMaterial(clock);
        ApplySorting(clock);

        if (shadowMode == ShadowMode.ObjectSilhouette)
        {
            shadowRenderer.sprite = sourceRenderer.sprite;
            shadowRenderer.flipX = sourceRenderer.flipX;
            shadowRenderer.flipY = sourceRenderer.flipY;
            shadowRenderer.drawMode = sourceRenderer.drawMode;
            shadowRenderer.size = sourceRenderer.size;
            shadowRenderer.maskInteraction = sourceRenderer.maskInteraction;
        }
        else
        {
            shadowRenderer.sprite = customShadowSprite;
        }

        float noonLengthValue = GetSetting(clock, noonLength, clock.NoonShadowLength);
        float horizonLengthValue = GetSetting(clock, horizonLength, clock.HorizonShadowLength);
        float noonWidthValue = GetSetting(clock, noonWidth, clock.NoonShadowWidth);
        float horizonWidthValue = GetSetting(clock, horizonWidth, clock.HorizonShadowWidth);
        float curveValue = GetSetting(clock, lengthCurve, clock.ShadowLengthCurve);
        float offsetValue = GetSetting(clock, offsetPerLength, clock.ShadowOffsetPerLength);

        float dayLength = clock.SunsetHour - clock.SunriseHour;
        if (dayLength <= 0f)
            return;

        float hour = clock.CurrentHour;
        float t = Mathf.Clamp01((hour - clock.SunriseHour) / dayLength);
        float sunHeight = Mathf.Sin(t * Mathf.PI);
        float lengthFactor = Mathf.Pow(
            1f - sunHeight,
            Mathf.Max(0.01f, curveValue)
        );

        float length = Mathf.Lerp(noonLengthValue, horizonLengthValue, lengthFactor);
        float width = Mathf.Lerp(noonWidthValue, horizonWidthValue, lengthFactor);

        float angle = t * 180f;
        shadowTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        shadowTransform.localScale = new Vector3(width, length, 1f);

        Vector3 longAxis = new Vector3(
            -Mathf.Sin(angle * Mathf.Deg2Rad),
            Mathf.Cos(angle * Mathf.Deg2Rad),
            0f
        );
        shadowTransform.localPosition = longAxis * (length - noonLengthValue) * offsetValue;

        float twilight = GetSetting(clock, twilightHours, clock.TwilightHours);
        float fadeIn = twilight > 0f
            ? Smooth01((hour - (clock.SunriseHour - twilight)) / twilight)
            : 1f;
        float fadeOut = twilight > 0f
            ? 1f - Smooth01((hour - clock.SunsetHour) / twilight)
            : 1f;

        float dayAlpha = GetSetting(clock, shadowColor.a, clock.DayShadowOpacity);
        float nightAlpha = clock.NightShadowOpacity;
        float alpha = Mathf.Lerp(dayAlpha * Mathf.Min(fadeIn, fadeOut), nightAlpha, clock.NightBlend);
        Color color = Color.Lerp(
            GetSetting(clock, shadowColor, clock.DayShadowColor),
            clock.NightShadowColor,
            clock.NightBlend
        );
        color.a = alpha;

        if (shadowMode == ShadowMode.ObjectSilhouette)
        {
            shadowRenderer.color = Color.white;
            shadowRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor(ShadowColorId, color);
            shadowRenderer.SetPropertyBlock(propertyBlock);
        }
        else
        {
            shadowRenderer.SetPropertyBlock(null);
            shadowRenderer.color = color;
        }

        shadowRenderer.enabled =
            sourceRenderer.enabled &&
            shadowRenderer.sprite != null &&
            color.a > 0.001f;
    }

    private void ApplyMode()
    {
        appliedMode = shadowMode;

        if (shadowRenderer == null)
            return;

        if (shadowMode == ShadowMode.ObjectSilhouette)
        {
            shadowRenderer.sharedMaterial = flatColorMaterial != null
                ? flatColorMaterial
                : DayNightShadowController.Instance != null &&
                  DayNightShadowController.Instance.ShadowMaterial != null
                    ? DayNightShadowController.Instance.ShadowMaterial
                    : defaultMaterial;
        }
        else
        {
            shadowRenderer.sharedMaterial = customSpriteMaterial != null
                ? customSpriteMaterial
                : defaultMaterial;
            shadowRenderer.SetPropertyBlock(null);
        }
    }

    private void ApplyMaterial(DayNightShadowController clock)
    {
        if (shadowMode != ShadowMode.ObjectSilhouette || flatColorMaterial != null)
            return;

        Material silhouetteMaterial = clock.ShadowMaterial != null
            ? clock.ShadowMaterial
            : defaultMaterial;

        if (shadowRenderer.sharedMaterial != silhouetteMaterial)
            shadowRenderer.sharedMaterial = silhouetteMaterial;
    }

    private void ApplySorting(DayNightShadowController clock)
    {
        string layer = useControllerSettings
            ? clock.ShadowSortingLayer
            : shadowSortingLayer;

        if (string.IsNullOrEmpty(layer))
            shadowRenderer.sortingLayerID = sourceRenderer.sortingLayerID;
        else
            shadowRenderer.sortingLayerName = layer;

        int orderOffset = useControllerSettings
            ? clock.ShadowOrderOffset
            : orderInLayer;
        shadowRenderer.sortingOrder = sourceRenderer.sortingOrder + orderOffset;
    }

    private float GetSetting(DayNightShadowController clock, float localValue, float globalValue)
    {
        return useControllerSettings ? globalValue : localValue;
    }

    private Color GetSetting(DayNightShadowController clock, Color localValue, Color globalValue)
    {
        return useControllerSettings ? globalValue : localValue;
    }

    private static float Smooth01(float value)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value));
    }
}