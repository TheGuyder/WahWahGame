using UnityEngine;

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

    public float CurrentHour => currentHour;
    public float SunriseHour => sunriseHour;
    public float SunsetHour => sunsetHour;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        currentHour = (currentHour + Time.deltaTime * 24f / secondsPerGameDay) % 24f;
    }

    // Можно вызывать из другого скрипта, например SetTime(8f).
    public void SetTime(float hour)
    {
        currentHour = Mathf.Repeat(hour, 24f);
    }
}