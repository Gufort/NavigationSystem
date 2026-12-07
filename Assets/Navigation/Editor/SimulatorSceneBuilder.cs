using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

namespace Navigation.Editor
{
    [InitializeOnLoad]
    public static class SimulatorSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/FuzzyNavigation.unity";
        static SimulatorSceneBuilder()
        {
            EditorApplication.delayCall += EnsureScene;
        }

        static void EnsureScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            if (!System.IO.File.Exists(ScenePath))
            {
                Build();
                return;
            }
            // Migrate the original bootstrap-only scene to a saved, inspectable Canvas.
            if (!System.IO.File.ReadAllText(ScenePath).Contains("--- !u!223") && SceneManager.GetActiveScene().path == ScenePath)
                Build();
        }
        [MenuItem("Navigation/Rebuild simulator scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("Stop Play Mode before rebuilding the scene.");
                return;
            }
            foreach (var folder in new[] { "Prefabs", "Fonts" })
                if (!AssetDatabase.IsValidFolder("Assets/Navigation/" + folder))
                    AssetDatabase.CreateFolder("Assets/Navigation", folder);
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                scene = System.IO.File.Exists(ScenePath) ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive) : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Navigation/Fonts/NavigationFont.asset");
            if (font == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
                font = TMP_FontAsset.CreateFontAsset(source);
                font.name = "NavigationFont";
                font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                AssetDatabase.CreateAsset(font, "Assets/Navigation/Fonts/NavigationFont.asset");
                foreach (var texture in font.atlasTextures)
                    AssetDatabase.AddObjectToAsset(texture, font);
                AssetDatabase.AddObjectToAsset(font.material, font);
                EditorUtility.SetDirty(font);
            }
            SimulatorUI ui = null;
            foreach (var candidate in scene.GetRootGameObjects())
            {
                ui = candidate.GetComponent<SimulatorUI>();
                if (ui != null)
                    break;
            }
            if (ui == null)
                ui = new GameObject("Fuzzy Navigation Simulator", typeof(RectTransform)).AddComponent<SimulatorUI>();
            ui.font = font;
            ui.sourceFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
            ui.BuildPreview();
            PrefabUtility.SaveAsPrefabAsset(ui.gameObject, "Assets/Navigation/Prefabs/Simulator.prefab");
            EditorSceneManager.SaveScene(scene, ScenePath);
            var entries = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!entries.Exists(s => s.path == ScenePath))
                entries.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = entries.ToArray();
            AssetDatabase.SaveAssets();
            if (previous.IsValid() && previous.isLoaded)
                SceneManager.SetActiveScene(previous);
            Debug.Log("Navigation simulator scene and prefab generated: " + ScenePath);
        }
    }
}
