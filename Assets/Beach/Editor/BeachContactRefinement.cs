using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BeachContactRefinement
{
    [MenuItem("Tools/Beach/Refine contact and coastal palms")]
    public static void ApplyAndCheck()
    {
        EditorSceneManager.OpenScene(BeachSceneBuilder.ScenePath);
        var puzzle = Object.FindFirstObjectByType<BeachPuzzle>();
        // Use the actual lid and side geometry, without the empty corners of a box.
        var collider = puzzle.chest.GetComponent<WarpCollider>();
        collider.boundingBoxes = System.Array.Empty<WarpCollider.Box>();
        collider.boundingMeshes = new[] { puzzle.chest.GetComponent<MeshFilter>().sharedMesh };
        puzzle.player.collisionRadiusRatio = 0.25f;
        // Player already supplies the walking plane at y=0. The recovered sand
        // mesh includes raised detail around the pit; treating it as a solid
        // obstacle deflects the capsule before it can reach the movable chest.
        // The scripted completion controls the chest's descent into the pit.
        foreach (var floor in GameObject.Find("Beach — treasure area only").GetComponents<WarpCollider>())
            Object.DestroyImmediate(floor);

        var landmarks = GameObject.Find("Beach landmarks").transform;
        var old = landmarks.Find("Distant coastal palms");
        if (old) Object.DestroyImmediate(old.gameObject);
        var source = landmarks.Find("Palm landmark");
        if (!source) throw new System.InvalidOperationException("Existing palm landmark is missing.");
        var grove = new GameObject("Distant coastal palms");
        grove.transform.SetParent(landmarks, false);
        // An arc of grounded, similarly sized landmarks exposes changes in
        // apparent direction and spacing as the participant crosses the beach.
        var positions = new[] {
            new Vector3(-4.8f,0,4.15f), new Vector3(-3.9f,0,4.2f),
            new Vector3(-3f,0,4.25f), new Vector3(-2.1f,0,4.25f),
            new Vector3(-1.2f,0,4.2f), new Vector3(-0.3f,0,4.1f),
            new Vector3(0.6f,0,3.9f), new Vector3(1.5f,0,3.65f),
            new Vector3(2.4f,0,3.5f), new Vector3(3.3f,0,3.2f),
            new Vector3(4.2f,0,2.9f), new Vector3(5f,0,2.25f),
            new Vector3(5.7f,0,1.8f), new Vector3(3.2f,0,-0.8f)
        };
        for (int i = 0; i < positions.Length; i++)
        {
            if (!BeachFootprint.Contains(positions[i], 0.15f))
                throw new System.InvalidOperationException("Coastal palm is outside the sand: " + positions[i]);
            // Share the existing mesh/material assets rather than duplicating them.
            var palm = Object.Instantiate(source.gameObject, grove.transform);
            palm.name = "Coastal palm " + (i + 1).ToString("00");
            palm.transform.localPosition = positions[i];
            palm.transform.localRotation = Quaternion.Euler(0, i * 137.5f, 0);
            palm.transform.localScale = Vector3.one * (1f + (i % 3 - 1) * 0.08f);
        }
        EditorSceneManager.MarkSceneDirty(puzzle.gameObject.scene);
        EditorSceneManager.SaveScene(puzzle.gameObject.scene);
        AssetDatabase.SaveAssets();
        if (Application.isBatchMode) BeachPlayCheck.Run();
        else BeachPlayCheck.RunInOpenEditor();
    }
}
