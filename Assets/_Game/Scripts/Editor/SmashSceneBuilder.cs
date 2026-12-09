#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FPS.Smash
{
    public static class SmashSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Mode_Smash.unity";

        [MenuItem("Tools/FPS/Build Smash Arena Scene")]
        public static void BuildSmashScene()
        {
            Build2DScene<SmashMode>(ScenePath, "SmashMode");
        }

        static void Build2DScene<T>(string path, string rootName) where T : Component
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var root = new GameObject(rootName);
            root.AddComponent<T>();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 40f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.04f, 0.08f);
            camGo.AddComponent<AudioListener>();
            camGo.transform.position = new Vector3(0f, 5f, -20f);

            EditorSceneManager.SaveScene(scene, path);
            RegisterInBuildSettings(path);
            AssetDatabase.SaveAssets();
            Debug.Log("[SmashSceneBuilder] Built and registered " + path);
        }

        static void RegisterInBuildSettings(string path)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].path == path)
                {
                    list[i].enabled = true;
                    EditorBuildSettings.scenes = list.ToArray();
                    return;
                }
            }
            list.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
#endif
