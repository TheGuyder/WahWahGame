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

    [Header("Материалы")]
    [Tooltip("Материал с шейдером Flat Color Sprite Mask.")]
    [SerializeField] private Material flatColorMaterial;
    [SerializeField] private Material customSpriteMaterial;

    [Header("Цвет и порядок")]
    [SerializeField] private Color shadowColor = new Color(0.03f, 0.08f, 0.18f, 1f);
    [SerializeField] private string shadowSortingLayer = "Shadows";
    [SerializeField] private int orderInLayer = 0;
    [SerializeField] private string shadowLayerName = "Shadow";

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
        shadowTransform = shadowObject.transform;
        shadowTransform.SetParent(transform, false);

        int layerIndex = LayerMask.NameToLayer(shadowLayerName);
        if (layerIndex >= 0)
            shadowObject.layer = layerIndex;
        else
            Debug.LogWarning($"Layer '{shadowLayerName}' не найден.", this);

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

        shadowRenderer.sortingLayerName = shadowSortingLayer;
        shadowRenderer.sortingOrder = orderInLayer;

        if (shadowMode == ShadowMode.ObjectSilhouette)
        {
            shadowRenderer.sprite = sourceRenderer.sprite;
            shadowRenderer.flipX = sourceRenderer.flipX;
            shadowRenderer.flipY = sourceRenderer.flipY;
            shadowRenderer.size = sourceRenderer.size;
        }
        else
        {
            shadowRenderer.sprite = customShadowSprite;
        }

        float dayLength = clock.SunsetHour - clock.SunriseHour;
        if (dayLength <= 0f)
            return;

        float hour = clock.CurrentHour;
        float t = Mathf.Clamp01((hour - clock.SunriseHour) / dayLength);

        // Максимальная высота солнца — в полдень.
        float sunHeight = Mathf.Sin(t * Mathf.PI);
        float lengthFactor = Mathf.Pow(
            1f - sunHeight,
            Mathf.Max(0.01f, lengthCurve)
        );

        float length = Mathf.Lerp(noonLength, horizonLength, lengthFactor);
        float width = Mathf.Lerp(horizonWidth, noonWidth, lengthFactor);

        // На рассвете — 0°, в полдень — 90°, на закате — 180°.
        float angle = t * 180f;
        shadowTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
        shadowTransform.localScale = new Vector3(width, length, 1f);

        float offset = (length - noonLength) * offsetPerLength;
        Vector3 longAxis = new Vector3(
            -Mathf.Sin(angle * Mathf.Deg2Rad),
            Mathf.Cos(angle * Mathf.Deg2Rad),
            0f
        );
        shadowTransform.localPosition = longAxis * offset;

        float fadeIn = 1f;
        float fadeOut = 1f;

        if (twilightHours > 0f)
        {
            fadeIn = Smooth01(
                (hour - (clock.SunriseHour - twilightHours)) / twilightHours
            );
            fadeOut = 1f - Smooth01(
                (hour - clock.SunsetHour) / twilightHours
            );
        }

        Color color = shadowColor;
        color.a *= Mathf.Min(fadeIn, fadeOut);

        if (shadowMode == ShadowMode.ObjectSilhouette)
        {
            // Цвет задаёт шейдер, чтобы детали исходного спрайта не проступали.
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

    private static float Smooth01(float value)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value));
    }
}