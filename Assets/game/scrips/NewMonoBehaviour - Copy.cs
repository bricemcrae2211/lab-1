using System;
using UnityEngine;

[Serializable]
public struct PeakCenter
{
    public Vector2 pos;         // world X,Z
    public float heightMeters;  // positive = mountain, negative = valley
    public float baseRadius;
    public float coreRadius;
    public float shapeSeed;
    public float axisX;
    public float axisY;
    public float rotation;
    public int terrainId;
}