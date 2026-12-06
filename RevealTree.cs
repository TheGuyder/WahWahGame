using UnityEngine;

public class RevealTree : MonoBehaviour
{
    [SerializeField] private SpriteRenderer treeSprite;
    [SerializeField] private Collider2D revealArea;
    [SerializeField, Min(0.01f)] private float radius = 1f;
    [SerializeField, Min(0.01f)] private float softEdge = 0.4f;

    private MaterialPropertyBlock properties;

    private static readonly int CenterId = Shader.PropertyToID("_RevealCenter");
    private static readonly int RadiusId = Shader.PropertyToID("_RevealRadius");
    private static readonly int FeatherId = Shader.PropertyToID("_Feather");
    private static readonly int StrengthId = Shader.PropertyToID("_RevealStrength");

    private void Awake()
    {
        if (treeSprite == null)
            treeSprite = GetComponentInChildren<SpriteRenderer>();

        if (revealArea == null)
            revealArea = GetComponentInChildren<Collider2D>();

        properties = new MaterialPropertyBlock();

        if (treeSprite != null)
            treeSprite.GetPropertyBlock(properties);
    }

    public bool ContainsPlayer(Bounds playerBounds)
    {
        if (revealArea == null)
            return false;

        Bounds area = revealArea.bounds;
        return area.Contains(playerBounds.min) && area.Contains(playerBounds.max);
    }

    public void ShowReveal(Vector2 worldCenter)
    {
        if (treeSprite == null)
            return;

        treeSprite.GetPropertyBlock(properties);
        properties.SetVector(CenterId, new Vector4(worldCenter.x, worldCenter.y, 0f, 0f));
        properties.SetFloat(RadiusId, radius);
        properties.SetFloat(FeatherId, softEdge);
        properties.SetFloat(StrengthId, 1f);
        treeSprite.SetPropertyBlock(properties);
    }

    public void HideReveal()
    {
        if (treeSprite == null)
            return;

        treeSprite.GetPropertyBlock(properties);
        properties.SetFloat(StrengthId, 0f);
        treeSprite.SetPropertyBlock(properties);
    }
}