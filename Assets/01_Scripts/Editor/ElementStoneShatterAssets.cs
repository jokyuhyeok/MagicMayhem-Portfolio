using System;
using System.Collections.Generic;
using ElementObstacle;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class ElementStoneShatterAssets
{
    private const string Folder = "Assets/05_VFX/ElementStone";
    private const string FragmentPath = Folder + "/ElementStoneFragments.prefab";

    [MenuItem("Tools/Element Stone/Build Shatter Assets")]
    public static void Build()
    {
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/ElementStoneShatter.shader");
        if (shader == null || ShaderUtil.ShaderHasError(shader))
        {
            throw new InvalidOperationException("마력석 셰이더 컴파일을 확인하세요.");
        }
        Material electricity = MakeMaterial("M_StoneShatter_Electricity", shader,
            new Color(0.371f, 0.392f, 1f), false);
        Material fire = MakeMaterial("M_StoneShatter_Fire", shader,
            new Color(1f, 0.559f, 0.371f), true);
        var root = new GameObject("ElementStoneFragments");
        root.SetActive(false);
        float volume = 0f;
        try
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02_Prefabs/ElementObstacle/ElementStone_Fire.prefab");
            ParticleSystem surface = Array.Find(source.GetComponentsInChildren<ParticleSystem>(true), p => p.name == "Geometric_Shield_DarkFill");
            Mesh original = surface.GetComponent<ParticleSystemRenderer>().mesh;
            Vector3[] vertices = original.vertices;
            int[] triangles = original.triangles;
            int count = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3[] tetra = { vertices[triangles[i]], vertices[triangles[i + 1]], vertices[triangles[i + 2]], original.bounds.center };
                float pieceVolume = Mathf.Abs(Vector3.Dot(tetra[1] - tetra[0], Vector3.Cross(tetra[2] - tetra[0], tetra[3] - tetra[0]))) / 6f;
                if (pieceVolume < 0.00001f)
                {
                    continue;
                }
                Vector3 center = (tetra[0] + tetra[1] + tetra[2] + tetra[3]) / 4f;
                volume += pieceVolume;
                Mesh mesh = MakeTetra(tetra, center, count);
                var piece = new GameObject("Fragment_" + count++);
                piece.transform.SetParent(root.transform, false);
                piece.transform.localPosition = center;
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = piece.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = electricity;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            if (volume <= 0f || count < 10 || count > 20)
            {
                throw new InvalidOperationException("원본 마력석 파편 부피/개수 검증 실패");
            }
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, FragmentPath);
            ConfigureStone("Electricity", prefab, electricity, false);
            ConfigureStone("Fire", prefab, fire, true);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static Mesh MakeTetra(Vector3[] points, Vector3 center, int index)
    {
        int[][] faces = { new[] { 0, 1, 2 }, new[] { 0, 3, 1 }, new[] { 0, 2, 3 }, new[] { 1, 3, 2 } };
        var vertices = new List<Vector3>();
        var barycentric = new List<Vector3>();
        var stonePositions = new List<Vector3>();
        var triangles = new List<int>();
        var outerFaces = new List<Vector2>();
        foreach (int[] face in faces)
        {
            Vector3 a = points[face[0]], b = points[face[1]], c = points[face[2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - center) < 0f)
            {
                (b, c) = (c, b);
            }
            foreach (Vector3 point in new[] { a, b, c })
            {
                triangles.Add(vertices.Count);
                vertices.Add(point - center);
                stonePositions.Add(point);
                outerFaces.Add(new Vector2(face[0] == 0 && face[1] == 1 && face[2] == 2 ? 1f : 0f, 0f));
            }
            barycentric.Add(Vector3.right);
            barycentric.Add(Vector3.up);
            barycentric.Add(Vector3.forward);
        }
        string path = Folder + "/StoneFragment_" + index + ".asset";
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool create = mesh == null;
        if (create)
        {
            mesh = new Mesh();
        }
        mesh.Clear();
        mesh.name = "StoneFragment_" + index;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, barycentric);
        mesh.SetUVs(1, stonePositions);
        mesh.SetUVs(2, outerFaces);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (create)
        {
            AssetDatabase.CreateAsset(mesh, path);
        }
        else
        {
            EditorUtility.SetDirty(mesh);
        }
        return mesh;
    }

    private static Material MakeMaterial(string name, Shader shader, Color color, bool fire)
    {
        string path = Folder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetColor("_GlowColor", color * 3f);
        material.SetColor("_BodyColor", new Color(color.r * 0.12f, color.g * 0.12f, color.b * 0.12f, 1f));
        material.SetFloat("_Fire", fire ? 1f : 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void ConfigureStone(string suffix, GameObject fragments, Material material, bool fire)
    {
        string path = "Assets/02_Prefabs/ElementObstacle/ElementStone_" + suffix + ".prefab";
        GameObject stone = PrefabUtility.LoadPrefabContents(path);
        try
        {
            ElementStoneShatter shatter = stone.GetComponent<ElementStoneShatter>();
            if (shatter == null)
            {
                shatter = stone.AddComponent<ElementStoneShatter>();
            }
            var serialized = new SerializedObject(shatter);
            serialized.FindProperty("_surfaceParticles").objectReferenceValue = Array.Find(stone.GetComponentsInChildren<ParticleSystem>(true), p => p.name == "Geometric_Shield_DarkFill");
            serialized.FindProperty("_fragmentsPrefab").objectReferenceValue = fragments;
            serialized.FindProperty("_material").objectReferenceValue = material;
            serialized.FindProperty("_glowColor").colorValue = material.GetColor("_GlowColor");
            serialized.FindProperty("_fireDissolve").boolValue = fire;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var source = new SerializedObject(stone.GetComponent<ElementStone>());
            source.FindProperty("_shatter").objectReferenceValue = shatter;
            source.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(stone, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(stone);
        }
    }
}
