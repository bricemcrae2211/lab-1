using UnityEngine;

[System.Serializable]
public class BiomeGizmo
{
    public string name;
    public Color color;

    // Optional material to assign to Terrain.materialTemplate for this biome
    public Material material;

    // Optional TerrainLayer to use when painting this biome. If null the cluster script's biomeLayers list is used.
    public TerrainLayer terrainLayer;
}
