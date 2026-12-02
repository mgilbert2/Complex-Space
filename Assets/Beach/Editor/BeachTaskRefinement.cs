using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BeachTaskRefinement
{
    public static void ApplyAndCheck()
    {
        BeachShoreline.ApplyToOpenScene();
        var world = UnityEngine.Object.FindFirstObjectByType<BeachWorld>();
        var puzzle = world.GetComponent<BeachPuzzle>();
        if (world.umbrella) UnityEngine.Object.DestroyImmediate(world.umbrella.gameObject);
        world.umbrella = null;
        foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child && (child.name.IndexOf("shovel", StringComparison.OrdinalIgnoreCase) >= 0 || child.name == "Turquoise flag at treasure hole"))
                    UnityEngine.Object.DestroyImmediate(child.gameObject);

        var beach = GameObject.Find("Beach — treasure area only");
        foreach (var collider in beach.GetComponents<WarpCollider>()) UnityEngine.Object.DestroyImmediate(collider);
        var floor = beach.AddComponent<WarpCollider>();
        floor.boundingMeshes = new[] { beach.GetComponent<MeshFilter>().sharedMesh };
        floor.removeFloorTriangles = true;

        var colliderBox = world.chest.GetComponent<WarpCollider>();
        var bounds = world.chest.GetComponent<MeshFilter>().sharedMesh.bounds;
        colliderBox.boundingBoxes = new[] { new WarpCollider.Box { pos = bounds.center, size = bounds.size } };
        colliderBox.boundingMeshes = Array.Empty<Mesh>();
        colliderBox.boundingCylinders = Array.Empty<WarpCollider.Cylinder>();
        colliderBox.boundingSpheres = Array.Empty<WarpCollider.Sphere>();
        colliderBox.boundingTriangles = Array.Empty<WarpCollider.Triangle>();
        colliderBox.boundingPlanes = Array.Empty<WarpCollider.Plane>();
        colliderBox.removeFloorTriangles = true;

        var material = new Material(Shader.Find("Custom/HyperbolicShader"));
        material.SetColor("_Color", new Color(0.04f, 0.85f, 0.95f));
        material.SetFloat("_Ambient", 1);
        material.EnableKeyword("GLOW");
        const string materialPath = "Assets/Beach/Generated/TreasureArrow.mat";
        var savedMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (savedMaterial) { EditorUtility.CopySerialized(material, savedMaterial); UnityEngine.Object.DestroyImmediate(material); }
        else { AssetDatabase.CreateAsset(material, materialPath); savedMaterial = material; }
        var previous = GameObject.Find("Floating treasure arrow");
        if (previous) UnityEngine.Object.DestroyImmediate(previous);
        var arrow = new GameObject("Floating treasure arrow");
        arrow.transform.position = puzzle.hole.position + Vector3.up * 0.42f;
        arrow.AddComponent<HyperObject>().allowCulling = false;
        arrow.AddComponent<BeachGoalArrow>().hole = puzzle.hole;
        var shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shaft.name = "Arrow shaft";
        shaft.transform.SetParent(arrow.transform, false);
        shaft.transform.localPosition = Vector3.up * 0.17f;
        shaft.transform.localScale = new Vector3(0.035f, 0.06f, 0.035f);
        UnityEngine.Object.DestroyImmediate(shaft.GetComponent<Collider>());
        shaft.GetComponent<Renderer>().sharedMaterial = savedMaterial;
        var mesh = new Mesh { name = "Downward arrowhead" };
        mesh.vertices = new[] { Vector3.zero, new Vector3(-0.085f,0.13f,-0.085f), new Vector3(0.085f,0.13f,-0.085f), new Vector3(0.085f,0.13f,0.085f), new Vector3(-0.085f,0.13f,0.085f) };
        mesh.triangles = new[] { 0,1,2,0,2,3,0,3,4,0,4,1,1,4,3,1,3,2 };
        mesh.RecalculateNormals();
        const string meshPath = "Assets/Beach/Generated/TreasureArrowhead.asset";
        var savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (savedMesh) { EditorUtility.CopySerialized(mesh, savedMesh); UnityEngine.Object.DestroyImmediate(mesh); }
        else { AssetDatabase.CreateAsset(mesh, meshPath); savedMesh = mesh; }
        arrow.AddComponent<MeshFilter>().sharedMesh = savedMesh;
        arrow.AddComponent<MeshRenderer>().sharedMaterial = savedMaterial;
        EditorUtility.SetDirty(world);
        EditorUtility.SetDirty(colliderBox);
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        BeachPlayCheck.Run();
    }
}
