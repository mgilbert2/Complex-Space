using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Removes legacy burrows embedded in the recovered terrain. The four burrows
/// parented to active gophers are separate meshes and are deliberately retained.
/// </summary>
public static class GopherBurrowCleanup
{
    const string OutputDirectory = "Assets/Gopher/Generated/";
    const float PositionWeldScale = 100000;

    public sealed class Burrow
    {
        public Bounds bounds;
        public readonly HashSet<int> vertices = new HashSet<int>();
    }

    public static void ApplyAndCheck()
    {
        Apply();
        GopherSceneCheck.Run();
    }

    [MenuItem("Tools/Hyperbolica Gophers/Remove Unused Burrows")]
    public static void Apply()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play Mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(GopherSceneBuilder.ScenePath);
        Directory.CreateDirectory("Logs/GopherVisualBackups");
        File.Copy(GopherSceneBuilder.ScenePath,
            "Logs/GopherVisualBackups/Before-unused-burrows-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".unity");

        int removed = 0;
        var report = new List<string>();
        foreach (var chart in UnityEngine.Object.FindObjectsByType<FarmChart>(FindObjectsSortMode.None))
        {
            if (!chart.name.StartsWith("Farm_")) continue;
            var filter = chart.GetComponent<MeshFilter>();
            var skin = chart.GetComponent<SkinnedMeshRenderer>();
            var original = GetTerrainMesh(chart.gameObject);
            if (!original) continue;
            string name = chart.name.Split(' ')[0];
            var burrows = FindEmbeddedBurrows(original);
            if (burrows.Count == 0)
            {
                // Reapplying also refreshes the masks from the untouched source
                // art, rather than repeatedly painting an already edited map.
                if (AssetDatabase.GetAssetPath(original).EndsWith("NoUnusedBurrows.asset"))
                {
                    var recovered = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Gopher/Recovered/Mesh/" + name + ".asset");
                    CleanBakedShadows(chart.gameObject, original, original.triangles.ToList(), FindEmbeddedBurrows(recovered), name);
                }
                continue;
            }
            if (original.subMeshCount != 1) throw new InvalidOperationException("Unexpected multi-material terrain: " + chart.name);

            var removedVertices = new HashSet<int>(burrows.SelectMany(burrow => burrow.vertices));
            var triangles = original.triangles;
            var retainedTriangles = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (removedVertices.Contains(triangles[i])) continue;
                retainedTriangles.Add(triangles[i]);
                retainedTriangles.Add(triangles[i + 1]);
                retainedTriangles.Add(triangles[i + 2]);
            }

            // Keep the original vertices, UVs and normals; only the disconnected
            // soil-rim faces are removed. The ground below remains watertight.
            var mesh = UnityEngine.Object.Instantiate(original);
            mesh.name = original.name + " - no unused burrows";
            mesh.triangles = retainedTriangles.ToArray();
            mesh.RecalculateBounds();
            var cleanedMesh = SaveAsset(mesh, OutputDirectory + name + "NoUnusedBurrows.asset");
            if (filter) filter.sharedMesh = cleanedMesh;
            else skin.sharedMesh = cleanedMesh;

            foreach (var collider in chart.GetComponents<WarpCollider>())
            {
                for (int i = 0; i < collider.boundingMeshes.Length; i++)
                    if (collider.boundingMeshes[i] == original) collider.boundingMeshes[i] = cleanedMesh;
                EditorUtility.SetDirty(collider);
            }

            CleanBakedShadows(chart.gameObject, original, retainedTriangles, burrows, name);
            removed += burrows.Count;
            report.Add(chart.name + ": removed " + burrows.Count + " unused burrows and their baked shadows.");
        }

        CheckOnlyActiveBurrows(UnityEngine.Object.FindFirstObjectByType<GopherStage>());
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        report.Add("Removed " + removed + " legacy burrows. Exactly four active gopher burrows remain.");
        Directory.CreateDirectory("Logs/GopherChecks");
        File.WriteAllLines("Logs/GopherChecks/BurrowCleanup.txt", report);
        Debug.Log("[Gopher] " + string.Join("\n", report));
    }

    /// <summary>
    /// Identifies the recovered soil-rim topology after welding UV/normal seams.
    /// Dimension limits exclude the well, portal, fences and other large props.
    /// </summary>
    public static List<Burrow> FindEmbeddedBurrows(Mesh mesh)
    {
        var positions = mesh.vertices;
        var triangles = mesh.triangles;
        var weldedPositions = new Dictionary<Vector3Int, int>();
        var welded = new int[positions.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            var key = Vector3Int.RoundToInt(positions[i] * PositionWeldScale);
            if (!weldedPositions.TryGetValue(key, out int index))
            {
                index = weldedPositions.Count;
                weldedPositions.Add(key, index);
            }
            welded[i] = index;
        }

        var parents = Enumerable.Range(0, weldedPositions.Count).ToArray();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Union(parents, welded[triangles[i]], welded[triangles[i + 1]]);
            Union(parents, welded[triangles[i]], welded[triangles[i + 2]]);
        }
        var components = new Dictionary<int, List<int>>();
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int root = Find(parents, welded[triangles[i]]);
            if (!components.TryGetValue(root, out var faces)) components[root] = faces = new List<int>();
            faces.Add(triangles[i]); faces.Add(triangles[i + 1]); faces.Add(triangles[i + 2]);
        }

        var results = new List<Burrow>();
        foreach (var faces in components.Values)
        {
            var unique = new HashSet<int>(faces.Select(vertex => welded[vertex]));
            if (unique.Count != 60 && unique.Count != 62) continue;
            var bounds = new Bounds(positions[faces[0]], Vector3.zero);
            foreach (int index in faces) bounds.Encapsulate(positions[index]);
            if (bounds.size.x < 0.06f || bounds.size.x > 0.17f ||
                bounds.size.z < 0.06f || bounds.size.z > 0.17f ||
                bounds.size.y > 0.06f || Mathf.Abs(bounds.center.y) > 0.09f) continue;

            var edges = new Dictionary<(int, int), int>();
            for (int i = 0; i < faces.Count; i += 3)
            {
                AddEdge(edges, welded[faces[i]], welded[faces[i + 1]]);
                AddEdge(edges, welded[faces[i + 1]], welded[faces[i + 2]]);
                AddEdge(edges, welded[faces[i + 2]], welded[faces[i]]);
            }
            int boundaryEdges = edges.Values.Count(count => count == 1);
            int eulerCharacteristic = unique.Count - edges.Count + faces.Count / 3;
            if (eulerCharacteristic != 1 || boundaryEdges != (unique.Count == 60 ? 12 : 14)) continue;
            var burrow = new Burrow { bounds = bounds };
            burrow.vertices.UnionWith(faces);
            results.Add(burrow);
        }
        return results;
    }

    public static void CheckOnlyActiveBurrows(GopherStage stage)
    {
        if (!stage || stage.gophers.Length != 4) throw new InvalidOperationException("Expected four active gophers.");
        foreach (var chart in UnityEngine.Object.FindObjectsByType<FarmChart>(FindObjectsSortMode.None))
        {
            if (!chart.name.StartsWith("Farm_")) continue;
            var mesh = GetTerrainMesh(chart.gameObject);
            if (mesh && FindEmbeddedBurrows(mesh).Count > 0)
                throw new InvalidOperationException("Unused soil rim remains in " + chart.name);
            if (mesh && AssetDatabase.GetAssetPath(mesh).EndsWith("NoUnusedBurrows.asset"))
                CheckShadowCenters(chart.gameObject, mesh);
        }
        var activeActors = new HashSet<Transform>(stage.gophers.Select(actor => actor.transform));
        var burrows = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(transform => transform.name == "Recovered dirt burrow").ToArray();
        if (burrows.Length != 4 || burrows.Any(burrow => !activeActors.Contains(burrow.parent)) ||
            activeActors.Any(actor => actor.Cast<Transform>().Count(child => child.name == "Recovered dirt burrow") != 1))
            throw new InvalidOperationException("Each of the four gophers must own exactly one burrow.");
    }

    static Mesh GetTerrainMesh(GameObject tile)
    {
        var filter = tile.GetComponent<MeshFilter>();
        if (filter) return filter.sharedMesh;
        var skin = tile.GetComponent<SkinnedMeshRenderer>();
        return skin ? skin.sharedMesh : null;
    }

    static void CheckShadowCenters(GameObject tile, Mesh mesh)
    {
        string name = tile.name.Split(' ')[0];
        var recovered = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Gopher/Recovered/Mesh/" + name + ".asset");
        var textures = tile.GetComponent<SetTextures>();
        if (!textures || !textures.aomap) throw new InvalidOperationException("Cleaned terrain shadow map is missing.");
        var image = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        try
        {
            image.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(textures.aomap)));
            var positions = mesh.vertices;
            var uv = mesh.uv;
            var triangles = mesh.triangles;
            foreach (var burrow in FindEmbeddedBurrows(recovered))
            {
                var center = new Vector2(burrow.bounds.center.x, burrow.bounds.center.z);
                float nearestHeight = float.MaxValue;
                Vector2 groundUv = Vector2.zero;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int ia = triangles[i], ib = triangles[i + 1], ic = triangles[i + 2];
                    var a = positions[ia]; var b = positions[ib]; var c = positions[ic];
                    var ab = new Vector2(b.x - a.x, b.z - a.z);
                    var ac = new Vector2(c.x - a.x, c.z - a.z);
                    float area = Cross(ab, ac);
                    if (Mathf.Abs(area) < 1e-9f) continue;
                    var ap = center - new Vector2(a.x, a.z);
                    float wb = Cross(ap, ac) / area;
                    float wc = Cross(ab, ap) / area;
                    if (wb < -1e-5f || wc < -1e-5f || wb + wc > 1.00001f) continue;
                    float height = Mathf.Abs(a.y + wb * (b.y - a.y) + wc * (c.y - a.y));
                    if (height >= nearestHeight) continue;
                    nearestHeight = height;
                    groundUv = uv[ia] + wb * (uv[ib] - uv[ia]) + wc * (uv[ic] - uv[ia]);
                }
                if (nearestHeight == float.MaxValue || image.GetPixelBilinear(groundUv.x, groundUv.y).r < 0.95f)
                    throw new InvalidOperationException("An unused burrow still has a baked dark opening in " + tile.name);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(image); }
    }

    static void CleanBakedShadows(GameObject tile, Mesh source, List<int> triangles, List<Burrow> burrows, string name)
    {
        var textures = tile.GetComponent<SetTextures>();
        if (!textures || !textures.aomap) return;
        string sourcePath = "Assets/Gopher/Recovered/Texture2D/" + name + ".png";
        var image = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        if (!image.LoadImage(File.ReadAllBytes(sourcePath))) throw new InvalidOperationException("Cannot read " + sourcePath);
        var pixels = image.GetPixels();
        var positions = source.vertices;
        // HyperEngine intentionally uses UV0 for baked AO and UV1 for the
        // color palette (see HyperCore.cginc), opposite to many Unity shaders.
        var uv = source.uv;
        if (uv.Length != positions.Length) throw new InvalidOperationException("Missing terrain AO coordinates.");
        foreach (var burrow in burrows)
        {
            float innerRadius = Mathf.Max(burrow.bounds.size.x, burrow.bounds.size.z) * 0.5f + 0.008f;
            float outerRadius = innerRadius + 0.025f;
            var center = new Vector2(burrow.bounds.center.x, burrow.bounds.center.z);
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                var bounds = new Bounds(positions[a], Vector3.zero);
                bounds.Encapsulate(positions[b]); bounds.Encapsulate(positions[c]);
                if (bounds.min.x > center.x + outerRadius || bounds.max.x < center.x - outerRadius ||
                    bounds.min.z > center.y + outerRadius || bounds.max.z < center.y - outerRadius || bounds.min.y > 0.15f) continue;
                PaintShadow(pixels, image.width, image.height, positions[a], positions[b], positions[c], uv[a], uv[b], uv[c], center, innerRadius, outerRadius);
            }
        }
        image.SetPixels(pixels); image.Apply();
        string output = OutputDirectory + name + "NoUnusedBurrowsAO.png";
        File.WriteAllBytes(output, image.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(image);
        AssetDatabase.ImportAsset(output);
        var importer = (TextureImporter)AssetImporter.GetAtPath(output);
        importer.sRGBTexture = false;
        importer.SaveAndReimport();
        textures.aomap = AssetDatabase.LoadAssetAtPath<Texture2D>(output);
        EditorUtility.SetDirty(textures);
        var renderer = tile.GetComponent<Renderer>();
        var materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            var material = new Material(materials[i]);
            material.name = name + " without unused burrows";
            material.SetTexture("_AOTex", textures.aomap);
            materials[i] = SaveAsset(material, OutputDirectory + name + "NoUnusedBurrows" + i + ".mat");
        }
        renderer.sharedMaterials = materials;
    }

    static void PaintShadow(Color[] pixels, int width, int height, Vector3 a, Vector3 b, Vector3 c,
        Vector2 ua, Vector2 ub, Vector2 uc, Vector2 center, float innerRadius, float outerRadius)
    {
        float area = Cross(ub - ua, uc - ua);
        if (Mathf.Abs(area) < 1e-12f) return;
        int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(ua.x, Mathf.Min(ub.x, uc.x)) * width), 0, width - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(ua.x, Mathf.Max(ub.x, uc.x)) * width), 0, width - 1);
        int y0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(ua.y, Mathf.Min(ub.y, uc.y)) * height), 0, height - 1);
        int y1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(ua.y, Mathf.Max(ub.y, uc.y)) * height), 0, height - 1);
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            var ap = new Vector2((x + 0.5f) / width, (y + 0.5f) / height) - ua;
            float wb = Cross(ap, uc - ua) / area;
            float wc = Cross(ub - ua, ap) / area;
            if (wb < -1e-5f || wc < -1e-5f || wb + wc > 1.00001f) continue;
            var position = a + wb * (b - a) + wc * (c - a);
            float distance = Vector2.Distance(new Vector2(position.x, position.z), center);
            if (distance >= outerRadius) continue;
            float t = Mathf.InverseLerp(innerRadius, outerRadius, distance);
            float blend = 1 - t * t * (3 - 2 * t);
            int index = y * width + x;
            pixels[index] = Color.Lerp(pixels[index], Color.white, blend);
        }
    }

    static float Cross(Vector2 a, Vector2 b) { return a.x * b.y - a.y * b.x; }
    static void AddEdge(Dictionary<(int, int), int> edges, int a, int b)
    {
        var key = (Math.Min(a, b), Math.Max(a, b));
        edges.TryGetValue(key, out int count); edges[key] = count + 1;
    }
    static int Find(int[] parents, int index)
    {
        while (parents[index] != index) { parents[index] = parents[parents[index]]; index = parents[index]; }
        return index;
    }
    static void Union(int[] parents, int a, int b) { parents[Find(parents, a)] = Find(parents, b); }
    static T SaveAsset<T>(T asset, string path) where T : UnityEngine.Object
    {
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!existing) { AssetDatabase.CreateAsset(asset, path); return asset; }
        EditorUtility.CopySerialized(asset, existing); UnityEngine.Object.DestroyImmediate(asset); return existing;
    }
}
