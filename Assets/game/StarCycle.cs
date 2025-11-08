using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[ExecuteAlways]
[AddComponentMenu("Environment/DayNight Cycle - Stars Manager")]
public class StarsManager : MonoBehaviour
{
    [Header("Player")]
    public Transform playerTransform;
    public bool autoFindPlayer = true;

    [Header("Stars")]
    public int starCount = 2000;
    [Tooltip("Minimum star size")]
    public float starMinSize = 3f;
    [Tooltip("Maximum star size")]
    public float starMaxSize = 5f;
    [Tooltip("Radius of the star dome")]
    public float domeRadius = 1000f;
    [Range(0f, 1f), Tooltip("Coverage of the dome (0 = small, 1 = full)")]
    public float domeCoverage = 1f;

    [Header("Night Window")]
    [Range(0, 23)]
    public int activeFromHour = 20;
    [Range(0, 23)]
    public int activeUntilHour = 6;

    [Header("Determinism")]
    public int seed = 12345;

    const string ContainerName = "Stars_Container";

    private Dictionary<int, GameObject> createdStars = new Dictionary<int, GameObject>();
    private Material starMaterial;
    private List<int> activationOrder = new List<int>();

    void Start()
    {
        if (autoFindPlayer && playerTransform == null)
        {
            var p = GameObject.FindWithTag("Player");
            if (p != null) playerTransform = p.transform;
        }
        RebuildActivationOrder();
    }

    void Update()
    {
        if (playerTransform == null && autoFindPlayer)
        {
            var p = GameObject.FindWithTag("Player");
            if (p != null) playerTransform = p.transform;
        }
        if (playerTransform == null) return;

        UpdateContainerTransforms();

        var tod = FindObjectOfType<TimeOfDay>();
        if (tod == null) return;

        float hour = tod.MinutesOfDay / 60f;
        if (hour >= 24f) hour -= 24f;

        HandleCreationDestruction(hour);
    }

    private void UpdateContainerTransforms()
    {
        var container = GetContainer();
        if (container != null && container.transform.parent != playerTransform)
            container.transform.SetParent(playerTransform, false);
        if (container != null) container.transform.rotation = Quaternion.identity;
    }

    private void HandleCreationDestruction(float hour)
    {
        if (hour >= activeFromHour && hour < activeFromHour + 3f)
            GraduallyCreateStars(hour);
        else if ((hour >= activeFromHour + 3f && hour < 24f) || (hour >= 0f && hour < activeUntilHour))
            GraduallyCreateStars(activeFromHour + 3f);
        else if (hour >= activeUntilHour && hour < activeUntilHour + 3f)
            GraduallyDeleteStars(hour);
        else
            DestroyAllStars();
    }

    private void GraduallyCreateStars(float hour)
    {
        EnsureActivationOrder();

        if (createdStars.Count < starCount)
        {
            float t = Mathf.InverseLerp(activeFromHour, activeFromHour + 3f, hour);
            int targetCount = Mathf.RoundToInt(Mathf.Lerp(0, starCount, t));
            int toCreate = targetCount - createdStars.Count;
            if (toCreate > 0)
            {
                var indices = activationOrder.Where(i => !createdStars.ContainsKey(i)).Take(toCreate).ToList();
                CreateStarsByIndices(indices);
            }
        }
    }

    private void GraduallyDeleteStars(float hour)
    {
        if (createdStars.Count > 0)
        {
            float t = Mathf.InverseLerp(activeUntilHour, activeUntilHour + 3f, hour);
            int targetRemaining = Mathf.RoundToInt(Mathf.Lerp(starCount, 0, t));
            int toRemove = createdStars.Count - targetRemaining;
            if (toRemove > 0)
            {
                var keys = createdStars.Keys.Take(toRemove).ToList();
                RemoveStarsByIndices(keys);
            }
        }
    }

    private void DestroyAllStars()
    {
        var container = GetContainer();
        if (container != null)
        {
            if (Application.isPlaying) Destroy(container);
            else DestroyImmediate(container);
        }
        createdStars.Clear();
    }

    private void CreateStarsByIndices(List<int> indices)
    {
        var container = GetContainer() ?? new GameObject(ContainerName);
        container.transform.SetParent(playerTransform, false);

        if (starMaterial == null)
        {
            var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            starMaterial = new Material(shader);
            if (starMaterial.HasProperty("_Color"))
                starMaterial.SetColor("_Color", Color.white);
        }

        float cosTheta = Mathf.Clamp(1f - 2f * domeCoverage, -1f, 1f);

        foreach (var index in indices)
        {
            Vector3 dir;
            int tries = 0;
            do { dir = DeterministicDirection(index); tries++; }
            while (dir.y < cosTheta && tries < 256);

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Star_" + index;
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }

            go.transform.SetParent(container.transform, false);
            go.transform.localPosition = dir.normalized * domeRadius;
            go.transform.localScale = Vector3.one * DeterministicSize(index);

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = starMaterial;

            createdStars[index] = go;
        }
    }

    private void RemoveStarsByIndices(List<int> indices)
    {
        foreach (var idx in indices)
        {
            if (!createdStars.TryGetValue(idx, out var go) || go == null) continue;
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
            createdStars.Remove(idx);
        }
    }

    private GameObject GetContainer()
    {
        if (playerTransform == null) return null;
        var t = playerTransform.Find(ContainerName);
        return t ? t.gameObject : null;
    }

    // deterministic unit direction from integer seed/index
    private Vector3 DeterministicDirection(int index)
    {
        var rng = new System.Random(seed ^ (index * 16777619));
        double u = rng.NextDouble();
        double v = rng.NextDouble();
        double theta = 2.0 * Math.PI * u;
        double phi = Math.Acos(1.0 - 2.0 * v);
        float x = (float)(Math.Sin(phi) * Math.Cos(theta));
        float y = (float)(Math.Cos(phi));
        float z = (float)(Math.Sin(phi) * Math.Sin(theta));
        return new Vector3(x, y, z).normalized;
    }

    private float DeterministicSize(int index)
    {
        var rng = new System.Random(seed ^ (index * 374761393));
        float t = (float)rng.NextDouble();
        return Mathf.Lerp(starMinSize, starMaxSize, t);
    }

    private void RebuildActivationOrder()
    {
        activationOrder.Clear();
        for (int i = 0; i < starCount; i++) activationOrder.Add(i);
    }

    private void EnsureActivationOrder()
    {
        if (activationOrder == null || activationOrder.Count != starCount) RebuildActivationOrder();
    }
}