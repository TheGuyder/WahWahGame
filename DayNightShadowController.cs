using UnityEngine;
using UnityEngine.Rendering.Universal;

public class DayNightShadowController : MonoBehaviour
{
    public static DayNightShadowController Instance { get; private set; }

    [Header("Время")]
    [Range(0f, 24f)]
    [SerializeField] private float currentHour = 12f;
    [SerializeField] private float sunriseHour = 6f;
    [SerializeField] private float sunsetHour = 18f;
    [Min(1f)]
    [SerializeField] private float secondsPerGameDay = 600f;

    [Header("Освещение")]
    [Tooltip("Если не назначен, контроллер найдёт или создаст глобальный 2D-свет.")]
    [SerializeField] private Light2D globalLight;

    private static readonly float[] LightingHours =
    {
        0f, 5f, 6f, 8f, 12f, 16f, 18f, 20f, 24f
    };

    private static readonly Color[] LightingColors =
    {
        new Color(0.48f, 0.62f, 1f),
        new Color(0.48f, 0.62f, 1f),
        new Color(1f, 0.82f, 0.63f),
        new Color(1f, 0.98f, 0.9f),
        new Color(1f, 0.92f, 0.78f),
        new Color(1f, 0.68f, 0.42f),
        new Color(1f, 0.48f, 0.28f),
        new Color(0.48f, 0.62f, 1f),
        new Color(0.48f, 0.62f, 1f)
    };

    private static readonly float[] LightingIntensities =
    {
        0.42f, 0.42f, 0.92f, 1.15f, 0.98f, 0.86f, 0.72f, 0.42f, 0.42f
    };

    public float CurrentHour => currentHour;
    public float SunriseHour => sunriseHour;
    public float SunsetHour => sunsetHour;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("В сцене найдено несколько контроллеров времени суток.", this);
            return;
        }

        Instance = this;
        ResolveGlobalLight();
        UpdateLighting();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        currentHour = (currentHour + Time.deltaTime * 24f / secondsPerGameDay) % 24f;
        UpdateLighting();
    }

    private void ResolveGlobalLight()
    {
        if (globalLight != null && globalLight.lightType == Light2D.LightType.Global)
            return;

        Light2D[] sceneLights = FindObjectsOfType<Light2D>();
        foreach (Light2D sceneLight in sceneLights)
        {
            if (sceneLight.lightType == Light2D.LightType.Global)
            {
                globalLight = sceneLight;
                return;
            }
        }

        GameObject lightObject = new GameObject("Day Night Global Light");
        globalLight = lightObject.AddComponent<Light2D>();
        globalLight.lightType = Light2D.LightType.Global;
    }

    private void UpdateLighting()
    {
        if (globalLight == null)
            return;

        float hour = Mathf.Repeat(currentHour, 24f);
        int nextIndex = 1;

        while (nextIndex < LightingHours.Length - 1 && hour >= LightingHours[nextIndex])
            nextIndex++;

        int previousIndex = nextIndex - 1;
        float segment = Mathf.InverseLerp(
            LightingHours[previousIndex],
            LightingHours[nextIndex],
            hour
        );
        segment = Mathf.SmoothStep(0f, 1f, segment);

        globalLight.color = Color.Lerp(
            LightingColors[previousIndex],
            LightingColors[nextIndex],
            segment
        );
        globalLight.intensity = Mathf.Lerp(
            LightingIntensities[previousIndex],
            LightingIntensities[nextIndex],
            segment
        );
    }

    // Можно вызывать из другого скрипта, например SetTime(8f).
    public void SetTime(float hour)
    {
        currentHour = Mathf.Repeat(hour, 24f);
        UpdateLighting();
    }
}