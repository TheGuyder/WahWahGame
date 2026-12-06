using System.Collections.Generic;
using UnityEngine;

public class RevealPlayer : MonoBehaviour
{
    [SerializeField] private SpriteRenderer playerSprite;
    [SerializeField] private LayerMask revealAreaLayers;
    [SerializeField, Min(0.01f)] private float scanInterval = 0.05f;
    [SerializeField, Min(1)] private int maxResults = 64;

    private Collider2D[] results;
    private ContactFilter2D filter;
    private float nextScanTime;

    private HashSet<RevealTree> currentTrees = new HashSet<RevealTree>();
    private HashSet<RevealTree> previousTrees = new HashSet<RevealTree>();

    private void Awake()
    {
        if (playerSprite == null)
            playerSprite = GetComponentInChildren<SpriteRenderer>();

        results = new Collider2D[maxResults];

        filter = new ContactFilter2D();
        filter.SetLayerMask(revealAreaLayers);
        filter.useTriggers = true;
    }

    private void Update()
    {
        if (playerSprite == null || Time.time < nextScanTime)
            return;

        nextScanTime = Time.time + scanInterval;
        ScanNearbyTrees();
    }

    private void ScanNearbyTrees()
    {
        Bounds playerBounds = playerSprite.bounds;
        Vector2 center = new Vector2(playerBounds.center.x, playerBounds.center.y);
        Vector2 size = new Vector2(playerBounds.size.x, playerBounds.size.y);

        int count = Physics2D.OverlapBox(
            center,
            size,
            0f,
            filter,
            results
        );

        currentTrees.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider2D hit = results[i];
            if (hit == null)
                continue;

            RevealTree tree = hit.GetComponentInParent<RevealTree>();
            if (tree == null || !tree.ContainsPlayer(playerBounds))
                continue;

            currentTrees.Add(tree);
            tree.ShowReveal(center);
        }

        foreach (RevealTree oldTree in previousTrees)
        {
            if (oldTree != null && !currentTrees.Contains(oldTree))
                oldTree.HideReveal();
        }

        HashSet<RevealTree> temp = previousTrees;
        previousTrees = currentTrees;
        currentTrees = temp;
    }

    private void OnDisable()
    {
        foreach (RevealTree tree in previousTrees)
        {
            if (tree != null)
                tree.HideReveal();
        }

        previousTrees.Clear();
        currentTrees.Clear();
    }
}