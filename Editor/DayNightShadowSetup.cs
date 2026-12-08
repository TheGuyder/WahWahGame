using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DayNightShadowSetup
{
    private const string MenuPath = "Tools/WahWah Game/Apply Day Night Shadows To Open Scene";

    [MenuItem(MenuPath)]
    private static void ApplyToOpenScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            EditorUtility.DisplayDialog(
                "Day Night Shadows",
                "Сначала откройте сцену, в которой нужно добавить тени.",
                "OK"
            );
            return;
        }

        int addedCount = 0;
        int removedBgCount = 0;
        GameObject[] roots = scene.GetRootGameObjects();

        foreach (GameObject root in roots)
        {
            SpriteRenderer[] renderers = root.GetComponentsInChildren<SpriteRenderer>(true);

            foreach (SpriteRenderer spriteRenderer in renderers)
            {
                if (DayNightShadowController.ShouldSkipRenderer(spriteRenderer))
                {
                    DayNightShadow wrongShadow = spriteRenderer.GetComponent<DayNightShadow>();
                    if (wrongShadow != null)
                    {
                        Undo.DestroyObjectImmediate(wrongShadow);
                        removedBgCount++;
                    }
                    continue;
                }

                if (spriteRenderer.GetComponent<DayNightShadow>() != null)
                    continue;
                if (spriteRenderer.GetComponentInParent<DayNightShadow>() != null)
                    continue;

                DayNightShadow shadow = Undo.AddComponent<DayNightShadow>(spriteRenderer.gameObject);
                PrefabUtility.RecordPrefabInstancePropertyModifications(shadow);
                addedCount++;
            }
        }

        if (addedCount > 0 || removedBgCount > 0)
            EditorSceneManager.MarkSceneDirty(scene);

        EditorUtility.DisplayDialog(
            "Day Night Shadows",
            $"Готово!\nДобавлено компонентов теней: {addedCount}\nУдалено ошибочных теней с фона: {removedBgCount}\n\nСохраните сцену (Ctrl+S / Cmd+S).",
            "OK"
        );
    }
}
