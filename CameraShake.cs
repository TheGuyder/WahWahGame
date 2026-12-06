using UnityEngine;

/// <summary>
/// Лёгкая тряска камеры при ударе дерева о землю.
/// Повесьте на камеру. Если камеру двигает другой скрипт слежения —
/// повесьте это на родительский пустой объект камеры.
/// Если на сцене нет CameraShake — вызов Shake просто ничего не делает.
/// </summary>
public class CameraShake : MonoBehaviour
{
    static CameraShake instance;

    float amplitude, duration, timer;
    Vector3 lastOffset;

    void Awake() => instance = this;

    public static void Shake(float amplitude, float duration)
    {
        if (instance == null) return;
        instance.amplitude = amplitude;
        instance.duration = duration;
        instance.timer = duration;
    }

    void LateUpdate()
    {
        transform.position -= lastOffset;   // убираем прошлый сдвиг
        lastOffset = Vector3.zero;

        if (timer > 0f)
        {
            timer -= Time.deltaTime;
            float k = Mathf.Clamp01(timer / duration);
            Vector2 r = Random.insideUnitCircle * amplitude * k;
            lastOffset = new Vector3(r.x, r.y, 0f);
            transform.position += lastOffset;
        }
    }
}
