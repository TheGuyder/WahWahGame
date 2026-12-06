using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Создаёт тёплый мерцающий Point Light 2D. Контроллер ночного затемнения
/// открывает вокруг этого источника участок сцены, чтобы локальный свет был виден.
/// </summary>
public class CampfireLight : MonoBehaviour
{
    [Header("Расположение")]
    [Tooltip("Смещение источника света от центра префаба (в мировых единицах).")]
    [SerializeField] private Vector2 lightOffset = new Vector2(0f, 0.15f);

    [Header("Свет (Light2D)")]
    [SerializeField] private Color lightColor = new Color(1f, 0.6f, 0.25f, 1f);
    [Min(0.1f)] [SerializeField] private float outerRadius = 5f;
    [Min(0f)] [SerializeField] private float innerRadius = 0.5f;
    [Min(0f)] [SerializeField] private float baseIntensity = 1.1f;
    [Range(0f, 1f)] [SerializeField] private float falloff = 0.6f;

    [Header("Мерцание")]
    [Range(0f, 1f)] [SerializeField] private float flickerAmount = 0.2f;
    [Min(0.1f)] [SerializeField] private float flickerSpeed = 7f;
    [Range(0f, 0.5f)] [SerializeField] private float radiusFlicker = 0.08f;

    private Light2D fireLight;
    private float seed;

    public Vector3 LightWorldPosition =>
        fireLight != null
            ? fireLight.transform.position
            : transform.TransformPoint(new Vector3(lightOffset.x, lightOffset.y, 0f));
    public float LightRadius => outerRadius;

    private void Awake()
    {
        seed = Random.value * 100f;
        CreateLight();
    }

    private void Update()
    {
        if (fireLight == null)
            return;

        float t = Time.time * flickerSpeed + seed;
        float noise = Mathf.PerlinNoise(t, 0.3f) * 0.65f +
                      Mathf.PerlinNoise(t * 2.3f, 7.1f) * 0.35f;
        float flicker = 1f + (noise - 0.5f) * 2f * flickerAmount;

        fireLight.intensity = baseIntensity * flicker;
        fireLight.pointLightOuterRadius =
            outerRadius * (1f + (noise - 0.5f) * 2f * radiusFlicker);
    }

    private void CreateLight()
    {
        GameObject lightObject = new GameObject("Fire Light 2D");
        lightObject.transform.SetParent(transform, false);
        lightObject.transform.localPosition = WorldToLocalOffset(lightOffset);
        lightObject.transform.localScale = InverseScale();

        fireLight = lightObject.AddComponent<Light2D>();
        fireLight.lightType = Light2D.LightType.Point;
        fireLight.color = lightColor;
        fireLight.intensity = baseIntensity;
        fireLight.pointLightOuterRadius = outerRadius;
        fireLight.pointLightInnerRadius = innerRadius;
        fireLight.falloffIntensity = falloff;
        fireLight.shadowsEnabled = false;
    }

    private Vector3 InverseScale()
    {
        Vector3 s = transform.lossyScale;
        return new Vector3(
            Mathf.Approximately(s.x, 0f) ? 1f : 1f / s.x,
            Mathf.Approximately(s.y, 0f) ? 1f : 1f / s.y,
            1f);
    }

    private Vector3 WorldToLocalOffset(Vector2 offset)
    {
        Vector3 inv = InverseScale();
        return new Vector3(offset.x * inv.x, offset.y * inv.y, 0f);
    }
}