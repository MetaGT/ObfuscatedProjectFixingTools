
using UnityEngine;
using UnityEditor;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

public class DuplicateScriptScanner : EditorWindow
{
    private string[] scanFolders =
    {
        "Assets/Assembly-CSharp",
        "Assets/Scripts"
    };

    private Vector2 scroll;
    private List<DuplicateGroup> duplicates = new List<DuplicateGroup>();
    private bool scanned;
    private bool showContents = true;
    private bool showClasses = true;
    private bool showNames = true;

    private class DuplicateGroup
    {
        public string type;
        public List<string> paths;
    }

    [MenuItem("Tools/Meta.cs/Duplicate Script Scanner")]
    public static void OpenWindow()
    {
        GetWindow<DuplicateScriptScanner>("Duplicate Scanner");
    }

    void OnGUI()
    {
        GUILayout.Space(10);
        GUILayout.Label("Duplicate Script Scanner", EditorStyles.boldLabel);
        GUILayout.Label("Scanning Assembly-CSharp and Scripts folders.");

        GUILayout.Space(10);

        foreach (string folder in scanFolders)
        {
            EditorGUILayout.LabelField(folder);
        }

        GUILayout.Space(8);

        showNames = EditorGUILayout.Toggle("Check Duplicate Names", showNames);
        showContents = EditorGUILayout.Toggle("Check Identical Contents", showContents);
        showClasses = EditorGUILayout.Toggle("Check Duplicate Classes", showClasses);

        GUILayout.Space(10);

        if (GUILayout.Button("SCAN BOTH FOLDERS", GUILayout.Height(35)))
        {
            Scan();
        }

        GUILayout.Space(10);

        if (scanned)
        {
            EditorGUILayout.HelpBox(
                duplicates.Count == 0
                    ? "No duplicates found!"
                    : "Found " + duplicates.Count + " duplicate groups.",
                duplicates.Count == 0 ? MessageType.Info : MessageType.Warning
            );
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);

        foreach (var group in duplicates)
        {
            GUILayout.Space(8);
            EditorGUILayout.BeginVertical("box");

            EditorGUILayout.LabelField(group.type, EditorStyles.boldLabel);

            foreach (string path in group.paths)
            {
                EditorGUILayout.BeginHorizontal();

                EditorGUILayout.LabelField(Path.GetFileName(path));

                if (GUILayout.Button("Select", GUILayout.Width(55)))
                {
                    Object asset = AssetDatabase.LoadAssetAtPath<Object>(path);

                    if (asset != null)
                    {
                        Selection.activeObject = asset;
                        EditorGUIUtility.PingObject(asset);
                    }
                }

                if (GUILayout.Button("Delete", GUILayout.Width(55)))
                {
                    if (EditorUtility.DisplayDialog(
                        "Delete Script",
                        "Are you sure you want to delete:\n" + path,
                        "Delete",
                        "Cancel"))
                    {
                        AssetDatabase.DeleteAsset(path);
                        AssetDatabase.Refresh();
                        Scan();
                        GUIUtility.ExitGUI();
                    }
                }

                EditorGUILayout.EndHorizontal();

                EditorGUILayout.LabelField(path, EditorStyles.miniLabel);
            }

            EditorGUILayout.EndVertical();
        }

        EditorGUILayout.EndScrollView();
    }

    void Scan()
    {
        duplicates.Clear();
        scanned = true;

        List<string> scripts = new List<string>();

        foreach (string folder in scanFolders)
        {
            if (!AssetDatabase.IsValidFolder(folder))
                continue;

            scripts.AddRange(
                Directory.GetFiles(
                    folder,
                    "*.cs",
                    SearchOption.AllDirectories
                )
            );
        }

        scripts = scripts.Distinct().ToList();

        if (showNames)
        {
            AddGroups(
                scripts.GroupBy(x => Path.GetFileName(x)),
                "Duplicate File Names"
            );
        }

        if (showContents)
        {
            AddGroups(
                scripts.GroupBy(x => GetHash(x)),
                "Identical Script Contents"
            );
        }

        if (showClasses)
        {
            Dictionary<string, List<string>> classGroups =
                new Dictionary<string, List<string>>();

            foreach (string file in scripts)
            {
                string content = File.ReadAllText(file);

                var matches = Regex.Matches(
                    content,
                    @"\b(?:class|struct|interface|enum)\s+([A-Za-z_][A-Za-z0-9_]*)"
                );

                foreach (Match match in matches)
                {
                    string className = match.Groups[1].Value;

                    if (!classGroups.ContainsKey(className))
                        classGroups[className] = new List<string>();

                    classGroups[className].Add(file);
                }
            }

            foreach (var group in classGroups)
            {
                List<string> paths = group.Value.Distinct().ToList();

                if (paths.Count > 1)
                {
                    duplicates.Add(new DuplicateGroup
                    {
                        type = "Duplicate Class: " + group.Key,
                        paths = paths
                    });
                }
            }
        }

        Repaint();
    }

    void AddGroups(
        IEnumerable<IGrouping<string, string>> groups,
        string type)
    {
        foreach (var group in groups)
        {
            List<string> paths = group.ToList();

            if (paths.Count > 1)
            {
                duplicates.Add(new DuplicateGroup
                {
                    type = type,
                    paths = paths
                });
            }
        }
    }

    string GetHash(string path)
    {
        byte[] data = File.ReadAllBytes(path);

        using (SHA256 sha = SHA256.Create())
        {
            return System.Convert.ToBase64String(
                sha.ComputeHash(data)
            );
        }
    }
}
