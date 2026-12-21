
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using System.IO;
using System.Text;

public class MM2TerrainRenderer : MonoBehaviour {
    private const string DLL = "mm2_unity_bridge";
    private const float FEET_TO_METERS = 0.3048f;

    [Header("Terrain Generation")]
    public int cellsPerChunk = 128;
    public float diagnosticSurfaceOffsetMeters = 0.02f;

    [Header("Terrain Material")]
    public Material terrainMaterial;

    private GameObject generatedRoot;
    private Material fallbackMaterial;

    private readonly List<Texture2D> runtimeTextures =
        new List<Texture2D>();

    private readonly List<Material> runtimeMaterials =
        new List<Material>();

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_copy_track_surface_ids(
    IntPtr bike,
    [Out] byte[] output,
    UIntPtr outputCount
);

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_copy_track_surface_zones(
        IntPtr bike,
        [Out] float[] output,
        UIntPtr outputCount
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_get_track_terrain_info(
        IntPtr bike,
        out uint size,
        out float scale,
        out float originX,
        out float originZ,
        out float originHeight
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_copy_track_terrain_heights(
        IntPtr bike,
        [Out] float[] output,
        UIntPtr outputCount
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_copy_track_terrain_normals(
        IntPtr bike,
        [Out] sbyte[] output,
        UIntPtr outputCount
    );


    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_get_track_texture_layout(
        IntPtr bike,
        out uint textureCount,
        out uint tileCount,
        out uint tileSize
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_copy_track_tiles(
        IntPtr bike,
        [Out] uint[] output,
        UIntPtr outputCount
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_get_track_texture_info(
        IntPtr bike,
        uint textureIndex,
        out uint size
    );

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    private static extern int mm2_copy_track_texture_rgba8(
        IntPtr bike,
        uint textureIndex,
        [Out] byte[] output,
        UIntPtr outputCount
    );

    public void BuildFromBike(IntPtr bike) {
        if (bike == IntPtr.Zero) {
            Debug.LogError("Cannot generate terrain: invalid bike handle.");
            return;
        }

        // ------------------------------------------------
        // TERRAIN INFORMATION
        // ------------------------------------------------

        uint terrainSize;
        float terrainScale;
        float originX;
        float originZ;
        float originHeight;

        int infoResult = mm2_get_track_terrain_info(
            bike,
            out terrainSize,
            out terrainScale,
            out originX,
            out originZ,
            out originHeight
        );

        if (infoResult != 1) {
            Debug.LogError("Failed to retrieve terrain information.");
            return;
        }

        if (terrainSize < 2 ||
            terrainScale <= 0f ||
            float.IsNaN(terrainScale) ||
            float.IsInfinity(terrainScale)) {
            Debug.LogError("Invalid terrain dimensions or scale.");
            return;
        }

        ulong count64 = (ulong)terrainSize * terrainSize;

        if (count64 > (ulong)int.MaxValue ||
    count64 * 3UL > (ulong)int.MaxValue) {
            Debug.LogError("Terrain is too large for Unity arrays.");
            return;
        }

        int size = (int)terrainSize;
        int sampleCount = (int)count64;

        Debug.Log(
            "TERRAIN DATA | Size: " + size +
            " x " + size +
            " | Scale: " + terrainScale +
            " | Origin: (" + originX + ", " + originZ + ")" +
            " | Origin Height: " + originHeight
        );

        // ------------------------------------------------
        // HEIGHTS
        // ------------------------------------------------

        float[] heights = new float[sampleCount];

        int heightResult = mm2_copy_track_terrain_heights(
            bike,
            heights,
            new UIntPtr((uint)sampleCount)
        );

        if (heightResult != 1) {
            Debug.LogError("Failed to retrieve terrain heights.");
            return;
        }

        // ------------------------------------------------
        // NORMALS
        // ------------------------------------------------

        int normalCount = sampleCount * 3;
        sbyte[] rawNormals = new sbyte[normalCount];

        int normalResult = mm2_copy_track_terrain_normals(
            bike,
            rawNormals,
            new UIntPtr((uint)normalCount)
        );

        if (normalResult != 1) {
            Debug.LogError("Failed to retrieve terrain normals.");
            return;
        }

        // Retrieve terrain surface IDs.
        byte[] surfaceIds = new byte[sampleCount];

        int surfaceResult = mm2_copy_track_surface_ids(
            bike,
            surfaceIds,
            new UIntPtr((uint)sampleCount)
        );

        if (surfaceResult != 1) {
            Debug.LogError("Failed to retrieve terrain surface IDs.");
            return;
        }

        // Retrieve the eight SCN surface-zone profiles.
        float[] zoneData = new float[8 * 5];

        int zoneResult = mm2_copy_track_surface_zones(
            bike,
            zoneData,
            new UIntPtr((uint)zoneData.Length)
        );

        if (zoneResult != 1) {
            Debug.LogError("Failed to retrieve terrain surface zones.");
            return;
        }

        // Count how many height samples belong to each zone.
        int[] surfaceCounts = new int[8];
        int unknownSurfaceCount = 0;

        foreach (byte surface in surfaceIds) {
            if (surface < 8)
                surfaceCounts[surface]++;
            else
                unknownSurfaceCount++;
        }

        // Print the distribution and physical properties.
        for (int i = 0; i < 8; i++) {
            Debug.Log(
                "ENV SURFACE " + i +
                " | Samples: " + surfaceCounts[i] +
                " | Friction: " + zoneData[i * 5].ToString("F2") +
                " | Drag: " + zoneData[i * 5 + 1].ToString("F2") +
                " | Traction: " + zoneData[i * 5 + 2].ToString("F2") +
                " | Dust: " + (zoneData[i * 5 + 3] > 0.5f) +
                " | Dirt: " + (zoneData[i * 5 + 4] > 0.5f)
            );
        }

        Debug.Log(
            "ENV SURFACE SUMMARY | Unknown IDs: " + unknownSurfaceCount
        );

        // ------------------------------------------------
        // TEXTURE AND TILE INFORMATION
        // ------------------------------------------------

        uint textureCountU;
        uint tileCountU;
        uint tileSizeU;

        int layoutResult = mm2_get_track_texture_layout(
            bike,
            out textureCountU,
            out tileCountU,
            out tileSizeU
        );

        if (layoutResult != 1 ||
            textureCountU > 4096 ||
            tileCountU > 1000000 ||
            tileSizeU == 0 ||
            tileCountU > int.MaxValue / 4) {
            Debug.LogError("Failed to retrieve valid terrain texture layout.");
            return;
        }

        int textureCount = (int)textureCountU;
        int tileCount = (int)tileCountU;
        int tileSize = (int)tileSizeU;

        Debug.Log(
            "TERRAIN TEXTURES | Textures: " + textureCount +
            " | Tiles: " + tileCount +
            " | Tile Size: " + tileSize
        );

        // Each terrain cell gets the texture assigned to its tile.
        int cellsPerSide = size - 1;

        int[] cellTextureIndices =
            new int[cellsPerSide * cellsPerSide];

        for (int i = 0; i < cellTextureIndices.Length; i++)
            cellTextureIndices[i] = -1;

        // Read tile records: X, Z, Size, Texture index.
        uint[] tileData = new uint[tileCount * 4];

        if (tileData.Length > 0) {
            int tileResult = mm2_copy_track_tiles(
                bike,
                tileData,
                new UIntPtr((uint)tileData.Length)
            );

            if (tileResult != 1) {
                Debug.LogError("Failed to retrieve terrain tile assignments.");
                return;
            }

            for (int i = 0; i < tileCount; i++) {
                uint tileX = tileData[i * 4];
                uint tileZ = tileData[i * 4 + 1];
                uint tileSizeInUnits = tileData[i * 4 + 2];
                uint textureIndex = tileData[i * 4 + 3];

                if (tileSizeInUnits == 0 ||
                    tileX >= (uint)cellsPerSide ||
                    tileZ >= (uint)cellsPerSide ||
                    textureIndex >= textureCountU) {
                    continue;
                }

                int x0 = (int)tileX;
                int z0 = (int)tileZ;

                int x1 = Mathf.Min(
                    cellsPerSide,
                    x0 + (int)Math.Min(
                        tileSizeInUnits,
                        (uint)cellsPerSide
                    )
                );

                int z1 = Mathf.Min(
                    cellsPerSide,
                    z0 + (int)Math.Min(
                        tileSizeInUnits,
                        (uint)cellsPerSide
                    )
                );

                for (int z = z0; z < z1; z++) {
                    for (int x = x0; x < x1; x++) {
                        cellTextureIndices[
                            z * cellsPerSide + x
                        ] = (int)textureIndex;
                    }
                }
            }
        }

        int[] textureTileCounts = new int[textureCount];

        for (int i = 0; i < tileCount; i++) {
            uint textureIndex = tileData[i * 4 + 3];

            if (textureIndex < textureCountU) {
                textureTileCounts[(int)textureIndex]++;
            }
        }



        // ------------------------------------------------
        // LOAD ORIGINAL TERRAIN TEXTURES
        // ------------------------------------------------

        Shader shader = GetTerrainShader();

        if (shader == null) {
            Debug.LogError("No suitable terrain shader found.");
            return;
        }

        Material newFallback = CreateFallbackMaterial(shader);

        Material[] textureMaterials =
            new Material[textureCount + 1];

        List<Texture2D> newTextures =
            new List<Texture2D>();

        List<Material> newMaterials =
            new List<Material>();

        for (int i = 0; i < textureCount; i++) {
            uint textureDimension;

            int textureInfoResult = mm2_get_track_texture_info(
                bike,
                (uint)i,
                out textureDimension
            );

            if (textureInfoResult != 1 ||
                textureDimension == 0 ||
                textureDimension > 4096) {
                Debug.LogWarning(
                    "Skipping invalid terrain texture " + i
                );

                textureMaterials[i] = newFallback;
                continue;
            }

            int dimension = (int)textureDimension;

            ulong byteCount64 =
    (ulong)dimension * (ulong)dimension * 4UL;

            if (byteCount64 > int.MaxValue) {
                textureMaterials[i] = newFallback;
                continue;
            }

            byte[] rgba = new byte[(int)byteCount64];

            int textureResult = mm2_copy_track_texture_rgba8(
                bike,
                (uint)i,
                rgba,
                new UIntPtr((uint)rgba.Length)
            );

            if (textureResult != 1) {
                Debug.LogWarning(
                    "Could not retrieve terrain texture " + i
                );

                textureMaterials[i] = newFallback;
                continue;
            }

            // OpenMCM2 exports RGBA images top-down.
            // Unity's raw texture pixel rows are bottom-up.
            byte[] bottomUp = FlipRows(rgba, dimension);

            Texture2D texture = new Texture2D(
                dimension,
                dimension,
                TextureFormat.RGBA32,
                false,
                false
            );

            texture.name = "ENV_Terrain_Texture_" + i;
            texture.LoadRawTextureData(bottomUp);
            texture.Apply(false, false);

            // Export a copy for visual inspection.
            string exportDirectory = Path.Combine(
                Application.persistentDataPath,
                "ENV_Terrain_Texture_Review"
            );

            Directory.CreateDirectory(exportDirectory);

            string imagePath = Path.Combine(
                exportDirectory,
                "terrain_" + i.ToString("D3") + ".png"
            );

            File.WriteAllBytes(imagePath, texture.EncodeToPNG());

            // Keep the runtime texture usable without a CPU copy.
            texture.Apply(false, true);

            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.anisoLevel = 4;

            Material material = CreateTextureMaterial(
                shader,
                texture
            );

            newTextures.Add(texture);
            newMaterials.Add(material);

            textureMaterials[i] = material;
        }

        textureMaterials[textureCount] = newFallback;

        Debug.Log(
            "TERRAIN TEXTURE LOAD COMPLETE | Loaded: " +
            newTextures.Count + " / " + textureCount
        );

        // ------------------------------------------------
        // GENERATE TERRAIN MESH
        // ------------------------------------------------

        ClearGeneratedTerrain();

        fallbackMaterial = newFallback;
        runtimeTextures.AddRange(newTextures);
        runtimeMaterials.AddRange(newMaterials);

        generatedRoot = new GameObject("Generated_ENV_Terrain");

        generatedRoot.transform.SetPositionAndRotation(
            Vector3.zero,
            Quaternion.identity
        );

        generatedRoot.transform.localScale = Vector3.one;

        int chunkSize = Mathf.Clamp(cellsPerChunk, 16, 254);

        int createdChunks = 0;

        for (int startZ = 0; startZ < size - 1; startZ += chunkSize) {
            for (int startX = 0; startX < size - 1; startX += chunkSize) {
                int cellsX = Mathf.Min(chunkSize, size - 1 - startX);
                int cellsZ = Mathf.Min(chunkSize, size - 1 - startZ);

                BuildChunk(
                    startX,
                    startZ,
                    cellsX,
                    cellsZ,
                    size,
                    terrainScale,
                    originX,
                    originZ,
                    originHeight,
                    heights,
                    rawNormals,
                    cellTextureIndices,
                    tileSize,
                    textureMaterials
                );

                createdChunks++;
            }
        }

        StringBuilder html = new StringBuilder();

        html.Append(@"
<!DOCTYPE html>
<html>
<head>
<meta charset='utf-8'>
<title>ENV Terrain Texture Review</title>
<style>
body {
    background: #222;
    color: white;
    font-family: Arial;
}
.grid {
    display: grid;
    grid-template-columns: repeat(6, 180px);
    gap: 12px;
}
figure {
    margin: 0;
    background: #383838;
    padding: 8px;
}
img {
    width: 164px;
    height: 164px;
    object-fit: contain;
    background: #111;
}
figcaption {
    text-align: center;
    font-size: 13px;
    padding-top: 6px;
}
</style>
</head>
<body>
<h2>ENV Terrain Textures</h2>
<div class='grid'>
");

        for (int i = 0; i < textureCount; i++) {
            string filename = "terrain_" + i.ToString("D3") + ".png";

            html.Append("<figure>");

            if (runtimeMaterials.Count >= 0 &&
                textureMaterials[i] != newFallback) {
                html.Append(
                    "<img src='" + filename + "'>"
                );
            } else {
                html.Append("<div>Texture unavailable</div>");
            }

            html.Append(
                "<figcaption>Texture " + i +
                "<br>Tiles: " + textureTileCounts[i] +
                "</figcaption></figure>"
            );
        }

        html.Append("</div></body></html>");

        string reviewPath = Path.Combine(
            Application.persistentDataPath,
            "ENV_Terrain_Texture_Review",
            "index.html"
        );

        File.WriteAllText(reviewPath, html.ToString());

        Debug.Log("TERRAIN TEXTURE CATALOG: " + reviewPath);

        Debug.Log(
            "ENV TERRAIN GENERATED | Vertices: " + sampleCount +
            " | Chunks: " + createdChunks +
            " | Textures: " + textureCount
        );
    }

    // ------------------------------------------------
    // MESH GENERATION
    // ------------------------------------------------

    private void BuildChunk(
        int startX,
        int startZ,
        int cellsX,
        int cellsZ,
        int terrainSize,
        float terrainScale,
        float originX,
        float originZ,
        float originHeight,
        float[] heights,
        sbyte[] rawNormals,
        int[] cellTextureIndices,
        int tileSize,
        Material[] textureMaterials
    ) {
        int verticesX = cellsX + 1;
        int verticesZ = cellsZ + 1;

        int vertexCount = verticesX * verticesZ;

        Vector3[] vertices = new Vector3[vertexCount];
        Vector3[] normals = new Vector3[vertexCount];
        Vector2[] uvs = new Vector2[vertexCount];

        // Build vertices, normals and texture coordinates.
        for (int z = 0; z < verticesZ; z++) {
            for (int x = 0; x < verticesX; x++) {
                int globalX = startX + x;
                int globalZ = startZ + z;

                int sourceIndex =
                    globalZ * terrainSize + globalX;

                int localIndex =
                    z * verticesX + x;

                float trackX = globalX * terrainScale;
                float trackZ = globalZ * terrainScale;

                float unityX =
                    (originX - trackX) * FEET_TO_METERS;

                float unityZ =
                    (originZ - trackZ) * FEET_TO_METERS;

                float unityY =
                    (heights[sourceIndex] - originHeight)
                    * FEET_TO_METERS
                    + diagnosticSurfaceOffsetMeters;

                vertices[localIndex] = new Vector3(
                    unityX,
                    unityY,
                    unityZ
                );

                Vector3 normal = new Vector3(
                    -rawNormals[sourceIndex * 3] / 127f,
                    rawNormals[sourceIndex * 3 + 1] / 127f,
                    -rawNormals[sourceIndex * 3 + 2] / 127f
                );

                normals[localIndex] =
                    normal.sqrMagnitude > 0.000001f
                    ? normal.normalized
                    : Vector3.up;

                uvs[localIndex] = new Vector2(
                    globalX / (float)tileSize,
                    globalZ / (float)tileSize
                );
            }
        }

        // Group triangles by their assigned terrain texture.
        Dictionary<int, List<int>> submeshTriangles =
            new Dictionary<int, List<int>>();

        for (int z = 0; z < cellsZ; z++) {
            for (int x = 0; x < cellsX; x++) {
                int globalX = startX + x;
                int globalZ = startZ + z;

                int cellIndex =
                    globalZ * (terrainSize - 1) + globalX;

                int textureIndex =
                    cellTextureIndices[cellIndex];

                int materialIndex =
                    textureIndex >= 0 &&
                    textureIndex < textureMaterials.Length - 1
                    ? textureIndex
                    : textureMaterials.Length - 1;

                if (!submeshTriangles.TryGetValue(
                    materialIndex,
                    out List<int> triangles)) {
                    triangles = new List<int>();
                    submeshTriangles.Add(materialIndex, triangles);
                }

                int v00 = z * verticesX + x;
                int v10 = v00 + 1;
                int v01 = v00 + verticesX;
                int v11 = v01 + 1;

                if (((globalX + globalZ) & 1) == 0) {
                    // Even cell: diagonal 00 to 11.
                    AddTriangle(triangles, v00, v01, v11);
                    AddTriangle(triangles, v00, v11, v10);
                } else {
                    // Odd cell: diagonal 10 to 01.
                    AddTriangle(triangles, v00, v01, v10);
                    AddTriangle(triangles, v10, v01, v11);
                }
            }
        }

        Mesh mesh = new Mesh();

        mesh.name = "ENV_Terrain_" + startX + "_" + startZ;
        mesh.indexFormat = IndexFormat.UInt16;

        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;

        mesh.subMeshCount = submeshTriangles.Count;

        Material[] usedMaterials =
            new Material[submeshTriangles.Count];

        int submesh = 0;

        foreach (KeyValuePair<int, List<int>> entry
            in submeshTriangles) {
            mesh.SetTriangles(
                entry.Value,
                submesh,
                false
            );

            usedMaterials[submesh] =
                textureMaterials[entry.Key];

            submesh++;
        }

        mesh.RecalculateBounds();

        GameObject chunk = new GameObject(mesh.name);

        chunk.transform.SetParent(
            generatedRoot.transform,
            false
        );

        MeshFilter filter = chunk.AddComponent<MeshFilter>();
        MeshRenderer renderer = chunk.AddComponent<MeshRenderer>();

        filter.sharedMesh = mesh;
        renderer.sharedMaterials = usedMaterials;
        renderer.receiveShadows = true;
    }

    private static void AddTriangle(
        List<int> triangles,
        int a,
        int b,
        int c
    ) {
        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    // ------------------------------------------------
    // TEXTURE HELPERS
    // ------------------------------------------------

    private static byte[] FlipRows(byte[] source, int dimension) {
        int rowBytes = dimension * 4;

        byte[] result = new byte[source.Length];

        for (int y = 0; y < dimension; y++) {
            Buffer.BlockCopy(
                source,
                y * rowBytes,
                result,
                (dimension - 1 - y) * rowBytes,
                rowBytes
            );
        }

        return result;
    }

    private Shader GetTerrainShader() {
        if (terrainMaterial != null)
            return terrainMaterial.shader;

        Shader shader =
            Shader.Find("Universal Render Pipeline/Lit");

        if (shader == null)
            shader = Shader.Find("Standard");

        return shader;
    }

    private Material CreateTextureMaterial(
    Shader shader,
    Texture2D texture
) {
        Material material = terrainMaterial != null
            ? new Material(terrainMaterial)
            : new Material(shader);

        material.name = "ENV_Terrain_Material";

        material.mainTexture = texture;

        if (material.HasProperty("_BaseMap"))
            material.SetTexture("_BaseMap", texture);

        if (material.HasProperty("_MainTex"))
            material.SetTexture("_MainTex", texture);

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", Color.white);

        if (material.HasProperty("_Color"))
            material.SetColor("_Color", Color.white);

        // Matte terrain: eliminate metallic and gloss.
        if (material.HasProperty("_Metallic"))
            material.SetFloat("_Metallic", 0f);

        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", 0f);

        if (material.HasProperty("_Glossiness"))
            material.SetFloat("_Glossiness", 0f);

        // Disable specular and environmental reflections (URP Lit).
        if (material.HasProperty("_SpecularHighlights"))
            material.SetFloat("_SpecularHighlights", 0f);

        if (material.HasProperty("_EnvironmentReflections"))
            material.SetFloat("_EnvironmentReflections", 0f);

        material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

        return material;
    }

    private Material CreateFallbackMaterial(Shader shader) {
        Material material = new Material(shader);
        material.name = "ENV_Terrain_Untextured";

        Color debugColor = new Color(
            0.35f,
            0.72f,
            0.36f,
            1f
        );

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", debugColor);

        if (material.HasProperty("_Color"))
            material.SetColor("_Color", debugColor);

        return material;
    }

    // ------------------------------------------------
    // CLEANUP
    // ------------------------------------------------

    private void ClearGeneratedTerrain() {
        if (generatedRoot != null) {
            Destroy(generatedRoot);
            generatedRoot = null;
        }

        foreach (Material material in runtimeMaterials) {
            if (material != null)
                Destroy(material);
        }

        foreach (Texture2D texture in runtimeTextures) {
            if (texture != null)
                Destroy(texture);
        }

        runtimeMaterials.Clear();
        runtimeTextures.Clear();

        if (fallbackMaterial != null) {
            Destroy(fallbackMaterial);
            fallbackMaterial = null;
        }
    }

    private void OnDestroy() {
        ClearGeneratedTerrain();
    }
}
