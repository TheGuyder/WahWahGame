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
        GameObject[] roots = scene.GetRootGameObjects();

        foreach (GameObject root in roots)
        {
            SpriteRenderer[] renderers = root.GetComponentsInChildren<SpriteRenderer>(true);

            foreach (SpriteRenderer spriteRenderer in renderers)
            {
                if (spriteRenderer.GetComponent<DayNightShadow>() != null)
                    continue;
                if (spriteRenderer.GetComponentInParent<DayNightShadow>() != null)
                    continue;

                DayNightShadow shadow = Undo.AddComponent<DayNightShadow>(spriteRenderer.gameObject);
                PrefabUtility.RecordPrefabInstancePropertyModifications(shadow);
                addedCount++;
            }
        }

        if (addedCount > 0)
            EditorSceneManager.MarkSceneDirty(scene);

        EditorUtility.DisplayDialog(
            "Day Night Shadows",
            addedCount > 0
                ? $"Добавлено компонентов теней: {addedCount}. Сохраните сцену (Ctrl+S / Cmd+S), чтобы закрепить изменения."
                : "На всех SpriteRenderer этой сцены уже есть компонент тени.",
            "OK"
        );
    }
}