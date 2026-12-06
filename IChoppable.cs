using UnityEngine;

/// <summary>
/// Всё, что игрок может рубить: стоящее дерево, упавший ствол, бревно.
/// </summary>
public interface IChoppable
{
    bool CanBeChopped { get; }

    /// <param name="attackerPosition">Позиция игрока.</param>
    /// <param name="hitPoint">Точка попадания (ближайшая к игроку точка коллайдера).</param>
    void Hit(Vector2 attackerPosition, Vector2 hitPoint);
}

/// <summary>Данные для отметки разруба: пунктирная линия поперёк бревна.</summary>
public struct CutPreview
{
    public Vector2 markCenter;   // центр линии разруба (на оси бревна)
    public Vector2 axisDir;      // направление бревна на экране (единичный вектор)
    public float thickness;      // толщина (ширина) бревна — длина линии
}

/// <summary>То, что умеет показать, где оно разрубится, если ударить прямо сейчас.</summary>
public interface ICutPreviewable
{
    /// <param name="attackerPosition">Позиция игрока (от неё зависит, рубка это поперёк или раскол на дрова).</param>
    bool TryGetCutPreview(Vector2 attackerPosition, Vector2 hitPoint, out CutPreview preview);
}
