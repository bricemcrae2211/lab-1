<<<<<<< Updated upstream

using System.Collections.Generic;
=======
using System;
using System.Collections.Generic;   
using System.Linq;
>>>>>>> Stashed changes
using UnityEngine;

[ExecuteAlways]
[AddComponentMenu("Environment/DayNight Cycle - Stars Manager")]
public class StarsManager : MonoBehaviour   
{
    [Header("Stars (optional)")]
    [Tooltip("A GameObject representing stars (particle system or sky dome). Enabled when it's night.")]
    public GameObject starsObject;
    [Tooltip("If true and stars are null the script will create a simple star particle system at runtime.")]
    public bool generateStarsIfMissing = true;

    [Header("Stars follow player")]
    [Tooltip("Transform of the player. If null the script will try to find an object with tag 'Player'.")]
    public Transform playerTransform;
    [Tooltip("If true the stars GameObject will follow the player position (not rotation) and be positioned above.")]
    public bool attachStarsToPlayer = true;
    [Tooltip("Vertical offset above player for the stars (meters).")]
    public float starsHeightAbovePlayer = 500f;
    [Tooltip("Quantize stars world position to this grid size when following player. Reduces sparkle when camera moves.")]
    public float starsPositionSnap = 0.5f;
    [Tooltip("When following player smooth vertical movement to avoid immediate jumps (seconds).")]
    public float starsVerticalSmoothTime = 0.5f;

    [Header("Star placement safety")]
    [Tooltip("Minimum horizontal distance (XZ) from player to stars when placed.")]
    public float minHorizontalDistance = 50f;
    [Tooltip("Search radius (XZ) to look for trees/objects to place stars above.")]
    public float treeSearchRadius = 100f;
    [Tooltip("Extra height above detected tree top to place stars so they appear in front.")]
    public float extraHeightAboveTrees = 10f;
    [Tooltip("Layer mask to use when detecting trees. If left 0 the script will fallback to renderer name heuristic.")]
    public LayerMask treeLayerMask = 0;

    [Header("Star Lights")]
    [Tooltip("How many small point lights to generate to approximate star glow. Keep low for performance.")]
    public int starLightCount = 200;
    [Tooltip("Intensity of each generated star light.")]
    public float starLightIntensity = 0.6f;
    [Tooltip("Multiplier applied to starStartSize to compute light range.")]
    public float starLightRangeMultiplier = 6f;

    [Header("Star Visuals (heavy)")]
    [Tooltip("Particle start size for stars.")]
    public float starStartSize = 0.18f;
    [Tooltip("Particle rate per second (rough). Big value -> thousands of visible particles.")]
    public float starRate = 12000f;
    [Tooltip("Star particle system radius.")]
    public float starRadius = 800f;

    // generated helper references
    Material generatedStarMaterial;
    List<Light> generatedStarLights = new List<Light>();
    GameObject starLightsContainer;

    // caching
    Camera mainCamera;
    Vector3 lastSnappedStarsPosition = Vector3.one * float.MinValue;
    ParticleSystem starsParticleSystem;
    ParticleSystemRenderer starsRenderer;

    // vertical smoothing state (kept but unused when exact follow requested)
    float currentStarsY;
    float starsYVelocity;

    void OnValidate()
    {
        if (generateStarsIfMissing) EnsureStarsCreated();

        // try find player if needed
        if (playerTransform == null && attachStarsToPlayer)
        {
            var pgo = GameObject.FindWithTag("Player");
            if (pgo != null) playerTransform = pgo.transform;
        }

        // refresh particle renderer material if updated
        if (starsObject != null)
        {
            starsParticleSystem = starsObject.GetComponent<ParticleSystem>();
            starsRenderer = starsObject.GetComponent<ParticleSystemRenderer>();
        }
    }

    void Start()
    {
        mainCamera = Camera.main ?? FindObjectOfType<Camera>();
        if (generateStarsIfMissing) EnsureStarsCreated();

        if (playerTransform == null && attachStarsToPlayer)
        {
            var pgo = GameObject.FindWithTag("Player");
            if (pgo != null) playerTransform = pgo.transform;
        }
    }

    // Public API called by NightCycle
    public void UpdateStars(float sunElevation)
    {
        bool isNight = sunElevation < 0f;
        bool showStars = isNight && starsObject != null;

        if (starsObject == null) return;

        if (starsParticleSystem == null) starsParticleSystem = starsObject.GetComponent<ParticleSystem>();
        if (starsRenderer == null) starsRenderer = starsObject.GetComponent<ParticleSystemRenderer>();

        if (attachStarsToPlayer && playerTransform != null)
        {
            Vector3 exact = playerTransform.position + Vector3.up * starsHeightAbovePlayer;
            // snap XZ
            float s = Mathf.Max(0.0001f, starsPositionSnap);
            Vector3 snapped = new Vector3(
                Mathf.Round(exact.x / s) * s,
                exact.y,
                Mathf.Round(exact.z / s) * s
            );

            // adjust to avoid being too close to player and to sit above nearby trees
            Vector3 adjusted = AdjustStarsPositionForTreesAndDistance(snapped, playerTransform.position);
            starsObject.transform.position = adjusted;

            // initialize vertical smoothing state on first placement
            if (lastSnappedStarsPosition == Vector3.one * float.MinValue)
            {
                currentStarsY = adjusted.y;
                starsYVelocity = 0f;
            }
            lastSnappedStarsPosition = adjusted;
            starsObject.transform.rotation = Quaternion.identity;
        }
        else
        {
            if (starsObject.transform.parent != null) starsObject.transform.SetParent(null);
        }

        // Frustum culling
        bool rendererVisible = true;
        if (mainCamera == null) mainCamera = Camera.main ?? FindObjectOfType<Camera>();

        if (mainCamera != null && starsRenderer != null)
        {
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(mainCamera);
            Bounds bounds = new Bounds(starsObject.transform.position, Vector3.one * (starRadius * 2f));
            rendererVisible = GeometryUtility.TestPlanesAABB(planes, bounds);
        }

        if (starsObject.activeSelf != showStars) starsObject.SetActive(showStars);

        if (starsRenderer != null)
        {
            bool shouldEnableRenderer = showStars && rendererVisible;
            if (starsRenderer.enabled != shouldEnableRenderer)
                starsRenderer.enabled = shouldEnableRenderer;
        }

        if (starsParticleSystem != null)
        {
            if (showStars && !starsParticleSystem.isPlaying) starsParticleSystem.Play();
            if (!showStars && starsParticleSystem.isPlaying) starsParticleSystem.Stop();
        }

        foreach (var l in generatedStarLights)
        {
            if (l != null && l.enabled != showStars) l.enabled = showStars;
        }
    }

    public void EnsureStarsCreated()
    {
        if (starsObject == null)
        {
            var existing = GameObject.Find("Stars (generated)");
            if (existing != null) starsObject = existing;
            else
            {
                var s = new GameObject("Stars (generated)");
                var ps = s.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.loop = true;
                main.playOnAwake = true;
                main.startLifetime = 9999f;
                main.startSpeed = 0f;
                main.startSize = starStartSize;
                main.maxParticles = Mathf.Max(20000, Mathf.RoundToInt(starRate * 2f));
                main.simulationSpace = attachStarsToPlayer ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;

                var emission = ps.emission;
                emission.rateOverTime = starRate;

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = starRadius;
                shape.radiusThickness = 1f;

                ps.Stop();

                var psr = s.GetComponent<ParticleSystemRenderer>();
                Material starMat = null;
                var add = Shader.Find("Particles/Alpha Blended");
                var add2 = Shader.Find("Particles/Additive");
                var std = Shader.Find("Particles/Standard Unlit");

                if (add2 != null) starMat = new Material(add2);
                else if (add != null) starMat = new Material(add);
                else if (std != null) starMat = new Material(std);
                else starMat = new Material(Shader.Find("Unlit/Color"));

                Color tint = new Color(0.88f, 0.9f, 1f, 1f);
                if (starMat.HasProperty("_TintColor")) starMat.SetColor("_TintColor", tint);
                if (starMat.HasProperty("_Color")) starMat.SetColor("_Color", tint);
                if (starMat.HasProperty("_EmissionColor")) starMat.SetColor("_EmissionColor", tint * 2f);

                psr.sharedMaterial = starMat;
                generatedStarMaterial = starMat;

                starsObject = s;
            }
        }
        else
        {
            var psExisting = starsObject.GetComponent<ParticleSystem>();
            if (psExisting != null)
            {
                var main = psExisting.main;
                main.startSize = starStartSize;
                main.maxParticles = Mathf.Max(20000, Mathf.RoundToInt(starRate * 2f));
                main.simulationSpace = attachStarsToPlayer ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
                main.startLifetime = 9999f;
                main.startSpeed = 0f;

                var emission = psExisting.emission;
                emission.rateOverTime = starRate;

                var shape = psExisting.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = starRadius;
                shape.radiusThickness = 1f;

                var psr = starsObject.GetComponent<ParticleSystemRenderer>();
                if (psr != null && generatedStarMaterial != null)
                {
                    psr.sharedMaterial = generatedStarMaterial;
                }
            }
        }

        if (attachStarsToPlayer && playerTransform == null)
        {
            var pgo = GameObject.FindWithTag("Player");
            if (pgo != null) playerTransform = pgo.transform;
        }

        if (starsObject != null)
        {
            starsParticleSystem = starsObject.GetComponent<ParticleSystem>();
            starsRenderer = starsObject.GetComponent<ParticleSystemRenderer>();
            if (starsParticleSystem != null)
            {
                var main = starsParticleSystem.main;
                main.simulationSpace = attachStarsToPlayer ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            }

            if (starLightsContainer == null)
            {
                var existingLights = starsObject.transform.Find("StarLights (generated)");
                if (existingLights != null) starLightsContainer = existingLights.gameObject;
                else
                {
                    starLightsContainer = new GameObject("StarLights (generated)");
                    starLightsContainer.transform.SetParent(starsObject.transform, false);
                    starLightsContainer.transform.localPosition = Vector3.zero;
                }
            }

            if (generatedStarLights.Count != starLightCount)
            {
                foreach (var l in generatedStarLights)
                {
                    if (l != null) DestroyImmediate(l.gameObject);
                }
                generatedStarLights.Clear();

                for (int i = 0; i < starLightCount; i++)
                {
                    var go = new GameObject("StarLight_" + i);
                    go.transform.SetParent(starLightsContainer.transform, false);
                    Vector3 pos = Random.onUnitSphere * Random.Range(starRadius * 0.6f, starRadius);
                    pos.y = Mathf.Abs(pos.y);
                    go.transform.localPosition = pos;

                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = new Color(0.95f, 0.96f, 1f);
                    l.intensity = starLightIntensity;
                    l.range = Mathf.Max(0.1f, starStartSize * starLightRangeMultiplier);
                    l.shadows = LightShadows.None;
                    l.enabled = false;
                    generatedStarLights.Add(l);
                }
            }
            else
            {
                foreach (var l in generatedStarLights)
                {
                    if (l != null)
                    {
                        l.range = Mathf.Max(0.1f, starStartSize * starLightRangeMultiplier);
                        l.intensity = starLightIntensity;
                    }
                }
            }
        }
    }

    Vector3 AdjustStarsPositionForTreesAndDistance(Vector3 candidate, Vector3 playerPos)
    {
        Vector3 result = candidate;

        Vector3 delta = result - playerPos;
        delta.y = 0f;
        float horizDist = delta.magnitude;
        if (horizDist < minHorizontalDistance && horizDist > 0.0001f)
        {
            float push = (minHorizontalDistance - horizDist);
            Vector3 pushDir = delta.normalized;
            result += pushDir * push;
        }
        else if (horizDist <= 0.0001f)
        {
            result += new Vector3(minHorizontalDistance, 0f, 0f);
        }

        float highest = float.MinValue;
        bool found = false;

        if (treeLayerMask != 0)
        {
            Collider[] cols = Physics.OverlapSphere(playerPos, treeSearchRadius, treeLayerMask, QueryTriggerInteraction.Ignore);
            foreach (var c in cols)
            {
                if (c == null) continue;
                Bounds b = c.bounds;
                if (b.max.y > highest)
                {
                    highest = b.max.y;
                    found = true;
                }
            }
        }
        else
        {
            var rends = FindObjectsOfType<Renderer>();
            foreach (var r in rends)
            {
                if (r == null) continue;
                if (!r.gameObject.activeInHierarchy) continue;
                if (!r.name.ToLower().Contains("tree") && (r.gameObject.tag == null || !r.gameObject.tag.Equals("Tree"))) continue;
                if (Vector3.Distance(playerPos, r.bounds.center) > treeSearchRadius) continue;
                if (r.bounds.max.y > highest)
                {
                    highest = r.bounds.max.y;
                    found = true;
                }
            }
        }

        if (found)
        {
            float desiredY = highest + extraHeightAboveTrees;
            if (result.y < desiredY) result.y = desiredY;
        }

        float minY = playerPos.y + starsHeightAbovePlayer;
        if (result.y < minY) result.y = minY;

        return result;
    }
}