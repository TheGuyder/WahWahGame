using UnityEngine;

public class SpriteRevealWhenCovered : MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField] private SpriteRenderer treeSprite;
    [SerializeField] private Collider2D revealArea;
    [SerializeField] private Transform player;
    [SerializeField] private SpriteRenderer playerSprite;

    [Header("Просвет")]
    [SerializeField, Min(0.01f)] private float radius = 1f;
    [SerializeField, Min(0.01f)] private float softEdge = 0.4f;

    private MaterialPropertyBlock propertyBlock;

    private static readonly int RevealCenterId = Shader.PropertyToID("_RevealCenter");
    private static readonly int RevealRadiusId = Shader.PropertyToID("_RevealRadius");
    private static readonly int FeatherId = Shader.PropertyToID("_Feather");
    private static readonly int RevealStrengthId = Shader.PropertyToID("_RevealStrength");

    private void Awake()
    {
        propertyBlock = new MaterialPropertyBlock();
    }

    private void LateUpdate()
    {
        if (treeSprite == null || revealArea == null ||
            player == null || playerSprite == null)
        {
            return;
        }

        Bounds area = revealArea.bounds;
        Bounds character = playerSprite.bounds;

        // Просвет включается, когда весь спрайт персонажа находится в области.
        bool fullyInside =
            area.Contains(character.min) &&
            area.Contains(character.max);

        treeSprite.GetPropertyBlock(propertyBlock);
        propertyBlock.SetVector(RevealCenterId, player.position);
        propertyBlock.SetFloat(RevealRadiusId, radius);
        propertyBlock.SetFloat(FeatherId, softEdge);
        propertyBlock.SetFloat(RevealStrengthId, fullyInside ? 1f : 0f);
        treeSprite.SetPropertyBlock(propertyBlock);
    }
}