#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Eén klik om het spel als .exe te bouwen: menu CoopShooter -> Bouw .exe (Windows).
// Zet eerst de shaders die het spel zelf opzoekt (minimap, regen) bij "Always Included Shaders",
// bouwt dan naar de map CoopShooter_Build naast je projectmap, en opent die map.
public static class BuildGame
{
    static readonly string[] NeededShaders =
    {
        "Hidden/CoopShooter/MinimapMask",
        "Universal Render Pipeline/Particles/Unlit",
        "Skybox/Procedural"
    };

    [MenuItem("CoopShooter/Bouw .exe (Windows)")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Bouwen", "Stop eerst de Play-modus en probeer het dan opnieuw.", "OK");
            return;
        }
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
        {
            EditorUtility.DisplayDialog("Bouwen",
                "Windows Build Support is niet geinstalleerd.\n\nUnity Hub -> Installs -> tandwiel bij jouw Unity -> Add modules -> Windows Build Support.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        AddShaders();
        EnsureBaseMaterials();
        MakeModelsReadable();

        string[] scenes = ScenesToBuild();
        if (scenes.Length == 0)
        {
            EditorUtility.DisplayDialog("Bouwen", "Sla eerst je speelscene op (Ctrl+S) en probeer het opnieuw.", "OK");
            return;
        }

        string projectFolder = Directory.GetParent(Application.dataPath).FullName;
        string buildFolder = Path.Combine(Directory.GetParent(projectFolder).FullName, "CoopShooter_Build");
        string exe = Path.Combine(buildFolder, "CoopShooter.exe");

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = exe,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"Bouwen gelukt: {exe} ({summary.totalSize / (1024 * 1024)} MB)");
            EditorUtility.DisplayDialog("Bouwen gelukt!",
                $"Het spel staat in:\n{buildFolder}\n\nStart CoopShooter.exe om te testen.\nDoorsturen? Zip dan de HELE map, niet alleen de .exe.", "OK");
            EditorUtility.RevealInFinder(exe);
        }
        else
        {
            EditorUtility.DisplayDialog("Bouwen mislukt",
                $"Er gingen {summary.totalErrors} dingen mis. Kijk in de Console (rode regels) en stuur een screenshot.", "OK");
        }
    }

    // Twee materialen in Resources: dan gaat de URP Lit-shader zeker mee in de .exe
    // (het spel maakt daar al zijn gekleurde muren, kratten en kasten van)
    [MenuItem("CoopShooter/Maak basismaterialen")]
    public static void EnsureBaseMaterials()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null)
        {
            Debug.LogWarning("Bouwen: URP Lit-shader niet gevonden.");
            return;
        }
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder("Assets/Resources/CoopShooter")) AssetDatabase.CreateFolder("Assets/Resources", "CoopShooter");

        MakeMaterial("Assets/Resources/CoopShooter/BaseLit.mat", lit, false);
        MakeMaterial("Assets/Resources/CoopShooter/GlowLit.mat", lit, true);

        Shader particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (particles != null) MakeParticleMaterial("Assets/Resources/CoopShooter/ParticleSoft.mat", particles);

        AssetDatabase.SaveAssets();
    }

    // Doorzichtig deeltjes-materiaal (mist, stof, rook, regen)
    static void MakeParticleMaterial(string path, Shader shader)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;
        if (isNew) m = new Material(shader);

        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);   // doorzichtig
        m.SetFloat("_Blend", 0f);     // gewoon alpha
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        ValidateWithShaderGUI(m, "ParticlesUnlitShader");

        if (isNew) AssetDatabase.CreateAsset(m, path);
        else EditorUtility.SetDirty(m);
    }

    // Laat de eigen instellingen-code van URP het materiaal controleren (zet alle vlaggen goed)
    static void ValidateWithShaderGUI(Material m, string guiClassName)
    {
        foreach (System.Reflection.Assembly asm in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!asm.GetName().Name.Contains("RenderPipelines.Universal.Editor")) continue;
            foreach (System.Type t in asm.GetTypes())
            {
                if (t.Name != guiClassName || !typeof(ShaderGUI).IsAssignableFrom(t)) continue;
                try
                {
                    ShaderGUI gui = (ShaderGUI)System.Activator.CreateInstance(t, true);
                    gui.ValidateMaterial(m);
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning("Bouwen: kon materiaal niet controleren: " + e.Message);
                }
                return;
            }
        }
    }

    // Modellen leesbaar maken: anders slaat de looproutekaart (NavMesh) in de .exe
    // containers, vaten en de toren over, en lopen vijanden er dwars doorheen.
    [MenuItem("CoopShooter/Modellen leesbaar maken")]
    public static void MakeModelsReadable()
    {
        int changed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null || importer.isReadable) continue;
            importer.isReadable = true;
            importer.SaveAndReimport();
            changed++;
        }
        if (changed > 0) Debug.Log($"Bouwen: {changed} modellen leesbaar gemaakt (voor de looproutekaart).");
    }

    static void MakeMaterial(string path, Shader shader, bool glow)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            ValidateWithShaderGUI(existing, "LitShader");
            EditorUtility.SetDirty(existing);
            return;
        }
        Material m = new Material(shader);
        m.color = Color.white;
        if (glow)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.white);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        ValidateWithShaderGUI(m, "LitShader");
        AssetDatabase.CreateAsset(m, path);
        Debug.Log("Bouwen: materiaal gemaakt: " + path);
    }

    // De scenes uit Build Profiles; staat daar niets, dan de scene die nu open is
    static string[] ScenesToBuild()
    {
        List<string> list = new List<string>();
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
        {
            if (s.enabled && File.Exists(s.path)) list.Add(s.path);
        }
        if (list.Count > 0) return list.ToArray();

        string current = EditorSceneManager.GetActiveScene().path;
        if (string.IsNullOrEmpty(current)) return new string[0];

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(current, true) };
        return new[] { current };
    }

    // Shaders die het spel met Shader.Find opzoekt, anders laat Unity ze weg uit de .exe
    static void AddShaders()
    {
        GraphicsSettings graphics = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        if (graphics == null) return;

        SerializedObject so = new SerializedObject(graphics);
        SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
        if (list == null) return;

        foreach (string name in NeededShaders)
        {
            Shader shader = Shader.Find(name);
            if (shader == null)
            {
                Debug.LogWarning($"Bouwen: shader '{name}' niet gevonden.");
                continue;
            }

            bool already = false;
            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) { already = true; break; }
            }
            if (already) continue;

            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            Debug.Log($"Bouwen: shader '{name}' toegevoegd aan Always Included Shaders.");
        }

        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
    }
}
#endif
