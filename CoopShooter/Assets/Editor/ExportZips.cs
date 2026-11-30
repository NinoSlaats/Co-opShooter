#if UNITY_EDITOR
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

// Maakt twee zip-bestanden naast je projectmap (C:\Users\<naam>\):
//  - CoopShooter_Spel.zip    : het gebouwde spel. Uitpakken en CoopShooter.exe starten, geen Unity nodig.
//  - CoopShooter_Project.zip : het hele Unity-project (Assets, Packages, ProjectSettings).
//                              Uitpakken en openen in Unity Hub met Unity 6.6 (6000.6.1f1).
// Menu: CoopShooter -> Maak zip-bestanden om te delen
public static class ExportZips
{
    [MenuItem("CoopShooter/Maak zip-bestanden om te delen")]
    public static void MakeZips()
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        string parent = Directory.GetParent(project).FullName;
        string build = Path.Combine(parent, "CoopShooter_Build");

        AssetDatabase.SaveAssets();

        // 1. Het spel
        string spelZip = Path.Combine(parent, "CoopShooter_Spel.zip");
        bool hasBuild = File.Exists(Path.Combine(build, "CoopShooter.exe"));
        if (hasBuild)
        {
            if (File.Exists(spelZip)) File.Delete(spelZip);
            using (ZipArchive zip = ZipFile.Open(spelZip, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.GetFiles(build, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(build.Length + 1).Replace('\\', '/');
                    if (rel.StartsWith("CoopShooter_BackUpThisFolder_ButDontShipItWithYourGame")) continue;   // alleen voor jezelf
                    zip.CreateEntryFromFile(file, "CoopShooter/" + rel, System.IO.Compression.CompressionLevel.Optimal);
                }
            }
        }

        // 2. Het project
        string projectZip = Path.Combine(parent, "CoopShooter_Project.zip");
        if (File.Exists(projectZip)) File.Delete(projectZip);
        int count = 0;
        using (ZipArchive zip = ZipFile.Open(projectZip, ZipArchiveMode.Create))
        {
            foreach (string folder in new[] { "Assets", "Packages", "ProjectSettings" })
            {
                string dir = Path.Combine(project, folder);
                if (!Directory.Exists(dir)) continue;
                foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(project.Length + 1).Replace('\\', '/');
                    zip.CreateEntryFromFile(file, "CoopShooter/" + rel, System.IO.Compression.CompressionLevel.Optimal);
                    count++;
                }
            }
            foreach (string name in new[] { ".gitignore", ".gitattributes", "README.md" })
            {
                string file = Path.Combine(project, name);
                if (File.Exists(file)) { zip.CreateEntryFromFile(file, "CoopShooter/" + name); count++; }
            }
        }

        string msg = $"Klaar! In {parent}:\n\n";
        msg += hasBuild ? $"CoopShooter_Spel.zip  ({Size(spelZip)})\n  -> om te spelen, geen Unity nodig\n\n"
                        : "CoopShooter_Spel.zip: NIET gemaakt (bouw eerst de .exe)\n\n";
        msg += $"CoopShooter_Project.zip  ({Size(projectZip)}, {count} bestanden)\n  -> het hele Unity-project";
        EditorUtility.DisplayDialog("Zip-bestanden gemaakt", msg, "OK");
        EditorUtility.RevealInFinder(projectZip);
    }

    static string Size(string file)
    {
        return $"{new FileInfo(file).Length / (1024f * 1024f):0.0} MB";
    }
}
#endif
