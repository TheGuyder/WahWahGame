using System;
using UnityEngine;
using UnityEngine.Events;

// Повесить на монстра (или любой объект, у которого есть здоровье) вместе с Collider2D.
// Получает урон от ударов игрока.
public class Health : MonoBehaviour, IHittable
{
    public float maxHealth = 10f;
    public bool destroyOnDeath = true;
    public float destroyDelay = 0f;

    [Header("События (можно повесить звук, анимацию и т.д.)")]
    public UnityEvent onDamaged;
    public UnityEvent onDeath;

    // Для кода: например, NPC подписывается и убегает от того, кто ударил
    public event Action<HitInfo> Damaged;

    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    void Awake()
    {
        CurrentHealth = maxHealth;
    }

    public void OnHit(HitInfo hit)
    {
        TakeDamage(hit);
    }

    public void TakeDamage(HitInfo hit)
    {
        if (IsDead || hit.damage <= 0f) return;

        CurrentHealth -= hit.damage;

        Damaged?.Invoke(hit);
        onDamaged?.Invoke();

        if (CurrentHealth <= 0f)
            Die();
    }

    private void Die()
    {
        IsDead = true;
        onDeath?.Invoke();

        if (destroyOnDeath)
            Destroy(gameObject, destroyDelay);
    }
}
