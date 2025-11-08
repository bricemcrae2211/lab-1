using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

[AddComponentMenu("Environment/Constellation Manager (Minimal)")]
public class ConstellationManager : MonoBehaviour
{
    [Header("Data (assign the TextAsset you provided)")]
    public TextAsset constellationDataFile;

    [Header("Stars")]
    public int starCount = 2000; // not used to limit data-driven constellations but kept for parity
    [Tooltip("Minimum star size (used for per-star deterministic sizing)")]
    public float starMinSize = 3f;
    [Tooltip("Maximum star size (used for per-star deterministic sizing)")]
    public float starMaxSize = 5f;
    [Tooltip("Radius of the star dome")]
    public float domeRadius = 1000f;
    [Range(0f, 1f), Tooltip("Coverage of the dome (0 = small, 1 = full)")]
    public float domeCoverage = 1f;

    [Header("Night Window (stars appear gradually like StarsManager)")]
    [Range(0, 23)]
    public int activeFromHour = 20;
    [Range(0, 23)]
    public int activeUntilHour = 6;

    [Header("Determinism")]
    public int seed = 12345;

    [Header("Behavior")]
    [Tooltip("If true the constellation container will follow the player's position (not camera) and will NOT rotate with the player.")]
    public bool attachToPlayer = true;

    [Header("Player")]
    [Tooltip("Assign player Transform (will be auto-found by tag 'Player' if Auto Find is enabled).")]
    public Transform playerTransform;
    public bool autoFindPlayer = true;

    [Header("Output")]
    [Tooltip("If true, PrintSummary will also log star positions for each constellation.")]
    public bool logPositions = false;

    const string ContainerName = "Constellations_Container";

    // parsed groups (small wrapper)
    private class ConstellationEntry
    {
        public string name;
        public List<Vector3> stars = new List<Vector3>();
        public List<string> starNames = new List<string>(); // store parsed star names when available
    }

    // runtime state
    private List<ConstellationEntry> _groups;
    private GameObject _container;
    private Dictionary<int, GameObject> _createdStars = new Dictionary<int, GameObject>(); // flat index -> GameObject
    private List<int> _activationOrder = new List<int>(); // deterministic order of flat indices
    private List<(int groupIndex, int starIndex)> _indexMap = new List<(int, int)>(); // flat index -> (group, star)
    private List<GameObject> _groupContainers; // per-group GameObjects under the main container

    // lightweight flat star material (shared)
    private Material _starMaterial;

    // time to ramp up/down in hours (same as StarsManager)
    private const float RampHours = 3f;

    // Context menu / runtime API
    [ContextMenu("Build Constellations")]
    public void BuildConstellations()
    {
        ClearConstellations(); // clear previously created stars & container

        if (constellationDataFile == null || string.IsNullOrWhiteSpace(constellationDataFile.text))
        {
            Debug.LogWarning("ConstellationManager: No data file assigned or file is empty.");
            return;
        }

        _groups = ParseFile(constellationDataFile.text);
        LogSummary(_groups);

        // prepare group containers list
        _groupContainers = new List<GameObject>(_groups.Count);
        for (int i = 0; i < _groups.Count; i++) _groupContainers.Add(null);

        BuildIndexMapAndOrder(_groups);

        // Immediately update spawn state according to current time (so using Play or manual call reacts)
        float hour = GetCurrentHour();
        HandleCreationDestruction(hour);
    }

    [ContextMenu("Clear Constellations")]
    public void ClearConstellations()
    {
        // try under player, then this transform, then main camera
        Transform existingT = null;
        if (playerTransform != null) existingT = playerTransform.Find(ContainerName);
        if (existingT == null) existingT = transform.Find(ContainerName);
        if (existingT == null && Camera.main != null) existingT = Camera.main.transform.Find(ContainerName);

        if (existingT != null)
        {
            if (Application.isPlaying) Destroy(existingT.gameObject);
            else DestroyImmediate(existingT.gameObject);
        }

        _createdStars.Clear();
        _activationOrder.Clear();
        _indexMap.Clear();
        _groups = null;
        _container = null;

        // clear group containers references
        if (_groupContainers != null)
        {
            _groupContainers.Clear();
            _groupContainers = null;
        }

        if (_starMaterial != null)
        {
            if (Application.isPlaying) Destroy(_starMaterial);
            else DestroyImmediate(_starMaterial);
            _starMaterial = null;
        }
    }

    [ContextMenu("Print Constellation Summary")]
    public void PrintSummary()
    {
        if (constellationDataFile == null || string.IsNullOrWhiteSpace(constellationDataFile.text))
        {
            Debug.LogWarning("ConstellationManager: No data file assigned or file is empty.");
            return;
        }
        var groups = ParseFile(constellationDataFile.text);
        LogSummary(groups);
    }

    void Start()
    {
        if (autoFindPlayer && playerTransform == null)
        {
            var p = GameObject.FindWithTag("Player");
            if (p != null) playerTransform = p.transform;
        }

        // auto-build only when a file is assigned
        if (constellationDataFile != null) BuildConstellations();
    }

    void Update()
    {
        if (autoFindPlayer && playerTransform == null)
        {
            var p = GameObject.FindWithTag("Player");
            if (p != null) playerTransform = p.transform;
        }

        // If not built yet, do nothing.
        if (_groups == null || _groups.Count == 0) return;

        // keep container positioned at player but never rotate with player
        if (attachToPlayer && playerTransform != null)
        {
            var container = GetOrCreateContainer(createIfMissing: true);
            if (container != null)
            {
                container.transform.position = playerTransform.position;
                container.transform.rotation = Quaternion.identity; // world rotation lock
            }
        }

        float hour = GetCurrentHour();
        HandleCreationDestruction(hour);
    }

    // ----- Time & creation management -----
    private float GetCurrentHour()
    {
        var tod = FindObjectOfType<TimeOfDay>();
        if (tod == null) return activeFromHour + RampHours; // default to "night fully on"
        float hour = tod.MinutesOfDay / 60f;
        if (hour >= 24f) hour -= 24f;
        return hour;
    }

    private void HandleCreationDestruction(float hour)
    {
        // same logic as StarsManager: ramp up from activeFromHour -> activeFromHour+RampHours,
        // stay on until activeUntilHour, ramp down around activeUntilHour -> +RampHours.
        if (IsInRampUpWindow(hour))
            GraduallyCreateStars(hour);
        else if (IsFullyOnWindow(hour))
            GraduallyCreateStars(activeFromHour + RampHours);
        else if (IsInRampDownWindow(hour))
            GraduallyDeleteStars(hour);
        else
            DestroyAllStarsImmediate();
    }

    private bool IsInRampUpWindow(float hour) =>
        hour >= activeFromHour && hour < activeFromHour + RampHours;

    private bool IsFullyOnWindow(float hour) =>
        (hour >= activeFromHour + RampHours && hour < 24f) || (hour >= 0f && hour < activeUntilHour);

    private bool IsInRampDownWindow(float hour) =>
        hour >= activeUntilHour && hour < activeUntilHour + RampHours;

    private void GraduallyCreateStars(float hour)
    {
        EnsureActivationOrder();

        int total = _indexMap.Count;
        if (_createdStars.Count < total)
        {
            float t = Mathf.InverseLerp(activeFromHour, activeFromHour + RampHours, hour);
            int targetCount = Mathf.RoundToInt(Mathf.Lerp(0, total, t));
            int toCreate = targetCount - _createdStars.Count;
            if (toCreate > 0)
            {
                var to = new List<int>();
                foreach (var idx in _activationOrder)
                {
                    if (!_createdStars.ContainsKey(idx))
                    {
                        to.Add(idx);
                        if (to.Count >= toCreate) break;
                    }
                }
                CreateStarsByIndices(to);
            }
        }
    }

    private void GraduallyDeleteStars(float hour)
    {
        int total = _indexMap.Count;
        if (_createdStars.Count > 0)
        {
            float t = Mathf.InverseLerp(activeUntilHour, activeUntilHour + RampHours, hour);
            int targetRemaining = Mathf.RoundToInt(Mathf.Lerp(total, 0, t));
            int toRemove = _createdStars.Count - targetRemaining;
            if (toRemove > 0)
            {
                // remove last activated first for nicer fade (reverse activation order)
                var keys = new List<int>(_createdStars.Keys);
                keys.Sort((a, b) => _activationOrder.IndexOf(b).CompareTo(_activationOrder.IndexOf(a)));
                var removeList = keys.GetRange(0, Math.Min(toRemove, keys.Count));
                RemoveStarsByIndices(removeList);
            }
        }
    }

    private void DestroyAllStarsImmediate()
    {
        var container = GetOrCreateContainer(createIfMissing: false);
        if (container != null)
        {
            if (Application.isPlaying) Destroy(container);
            else DestroyImmediate(container);
        }
        _createdStars.Clear();

        // clear group containers references
        if (_groupContainers != null)
        {
            _groupContainers.Clear();
            _groupContainers = null;
        }
    }

    // ----- Creation helpers (data-driven flattened index) -----
    private void BuildIndexMapAndOrder(List<ConstellationEntry> groups)
    {
        _indexMap.Clear();
        _activationOrder.Clear();

        for (int gi = 0; gi < groups.Count; gi++)
        {
            var g = groups[gi];
            for (int si = 0; si < g.stars.Count; si++)
            {
                _indexMap.Add((gi, si));
            }
        }

        // activation order deterministic: 0..N-1 (could be shuffled deterministically if desired)
        for (int i = 0; i < _indexMap.Count; i++) _activationOrder.Add(i);
    }

    private void EnsureActivationOrder()
    {
        if (_activationOrder == null || _activationOrder.Count != _indexMap.Count)
            BuildIndexMapAndOrder(_groups);
    }

    private void CreateStarsByIndices(List<int> indices)
    {
        var container = GetOrCreateContainer(createIfMissing: true);

        // create shared flat/unlit material if needed (lightweight)
        if (_starMaterial == null)
        {
            var shader = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
            _starMaterial = new Material(shader);
            if (_starMaterial.HasProperty("_Color")) _starMaterial.SetColor("_Color", Color.white);
            // Prefer alpha blending for a soft look if using Sprites/Default shader
            _starMaterial.renderQueue = 3000;
        }

        foreach (var idx in indices)
        {
            if (idx < 0 || idx >= _indexMap.Count) continue;
            if (_createdStars.ContainsKey(idx)) continue;

            var map = _indexMap[idx];
            var group = _groups[map.groupIndex];
            var dir = group.stars[map.starIndex].normalized;

            // ensure per-constellation container exists
            var groupContainer = GetOrCreateGroupContainer(map.groupIndex, group.name);

            // use a quad for a flat, cheap star
            GameObject go;
#if UNITY_2017_1_OR_NEWER
            go = GameObject.CreatePrimitive(PrimitiveType.Quad);
#else
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
#endif

            // use star name if parsed, otherwise fallback to index
            string starLabel = (group.starNames != null && map.starIndex < group.starNames.Count && !string.IsNullOrEmpty(group.starNames[map.starIndex]))
                ? group.starNames[map.starIndex]
                : $"Star_{map.starIndex}";

            go.name = $"{SanitizeName(group.name)}_{SanitizeName(starLabel)}";

            // remove collider
            var col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }

            go.transform.SetParent(groupContainer.transform, false);

            // Place exactly on the dome surface
            go.transform.localPosition = dir * domeRadius;

            // Flat appearance: rotate quad to face the camera direction at spawn (will remain flat)
            var cam = Camera.main;
            if (cam != null && go.transform.childCount == 0)
            {
                // Make quad face camera initially (keeps correct orientation)
                go.transform.rotation = Quaternion.LookRotation(go.transform.position - cam.transform.position);
            }
            else
            {
                go.transform.rotation = Quaternion.identity;
            }

            // Deterministic size per star using group name and star index
            float finalSize = DeterministicSize(group.name, map.starIndex);

            // Quad is 1x1 on X,Y — scale X and Y to finalSize, keep small Z
            go.transform.localScale = new Vector3(finalSize, finalSize, 1f);

            // renderer configuration: unlit, no shadows, lightweight
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = _starMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            _createdStars[idx] = go;
        }
    }

    private void RemoveStarsByIndices(List<int> indices)
    {
        foreach (var idx in indices)
        {
            if (!_createdStars.TryGetValue(idx, out var go) || go == null) continue;
            if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
            _createdStars.Remove(idx);
        }
    }

    private GameObject GetOrCreateContainer(bool createIfMissing)
    {
        if (_container != null) return _container;

        // If attachToPlayer is true, we do NOT parent to the player (to avoid inheriting rotation).
        // Container will be placed at player position each frame in Update.
        // Otherwise parent under this manager.
        Transform searchParent = transform;

        // Try find existing container under player first (in case created previously)
        if (playerTransform != null)
        {
            var found = playerTransform.Find(ContainerName);
            if (found != null)
            {
                _container = found.gameObject;
                return _container;
            }
        }

        // try under this transform
        var existing = transform.Find(ContainerName);
        if (existing != null)
        {
            _container = existing.gameObject;
            return _container;
        }

        // try main camera as last resort
        if (Camera.main != null)
        {
            var camFound = Camera.main.transform.Find(ContainerName);
            if (camFound != null)
            {
                _container = camFound.gameObject;
                return _container;
            }
        }

        if (!createIfMissing) return null;

        _container = new GameObject(ContainerName);
        // Parent to this manager to keep scene hierarchy tidy (container kept unrotated in Update)
        _container.transform.SetParent(transform, false);
        _container.transform.localPosition = Vector3.zero;
        _container.transform.localRotation = Quaternion.identity;
        return _container;
    }

    // create or return existing per-constellation container under main container
    private GameObject GetOrCreateGroupContainer(int gi, string gname)
    {
        if (_groupContainers == null)
        {
            _groupContainers = new List<GameObject>();
        }
        while (_groupContainers.Count <= gi) _groupContainers.Add(null);
        if (_groupContainers[gi] != null) return _groupContainers[gi];

        var root = GetOrCreateContainer(createIfMissing: true);
        var go = new GameObject(SanitizeName(gname));
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        _groupContainers[gi] = go;
        return go;
    }

    // ----- Deterministic helpers -----
    private float DeterministicSize(string cname, int starIndex)
    {
        // combine seed, constellation name and star index for deterministic RNG
        unchecked
        {
            int h = seed;
            h = (h * 397) ^ (cname != null ? cname.GetHashCode() : 0);
            h = (h * 397) ^ starIndex;
            var rng = new System.Random(h);
            float t = (float)rng.NextDouble();
            return Mathf.Lerp(starMinSize, starMaxSize, t);
        }
    }

    // ----- Parsing (unchanged except capturing star names) -----
    private List<ConstellationEntry> ParseFile(string text)
    {
        var result = new List<ConstellationEntry>();
        var lookup = new Dictionary<string, ConstellationEntry>(StringComparer.OrdinalIgnoreCase);
        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        var bracedStar = new Regex(@"^\s*""(?<s>[^""]+)""\s*,\s*(?<x>[-\d.eE]+)\s*,\s*(?<y>[-\d.eE]+)\s*,\s*(?<z>[-\d.eE]+)\s*$");
        var csvLine = new Regex(@"^\s*(?<c>[^,{}""]+)\s*,\s*""(?<s>[^""]+)""\s*,\s*(?<x>[-\d.eE]+)\s*,\s*(?<y>[-\d.eE]+)\s*,\s*(?<z>[-\d.eE]+)\s*$");

        var stack = new Stack<string>();

        for (int i = 0; i < lines.Length; i++)
        {
            var raw = lines[i].Trim();
            if (raw.Length == 0) continue;
            if (raw.StartsWith("#") || raw.StartsWith("//")) continue;

            if (raw == "{") continue;
            if (raw == "}")
            {
                if (stack.Count > 0) stack.Pop();
                continue;
            }

            int nextIdx = i + 1;
            while (nextIdx < lines.Length && string.IsNullOrWhiteSpace(lines[nextIdx])) nextIdx++;
            bool nextIsOpenBrace = nextIdx < lines.Length && lines[nextIdx].Trim().StartsWith("{");

            if (nextIsOpenBrace)
            {
                var pushedName = raw;
                stack.Push(pushedName);

                if (!lookup.TryGetValue(pushedName, out var entry))
                {
                    entry = new ConstellationEntry { name = pushedName };
                    lookup[pushedName] = entry;
                    result.Add(entry);
                }

                i = nextIdx;
                continue;
            }

            if (stack.Count > 0)
            {
                var top = stack.Peek();
                var m = bracedStar.Match(raw);
                if (m.Success && !string.IsNullOrEmpty(top))
                {
                    if (!float.TryParse(m.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) continue;
                    if (!float.TryParse(m.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float y)) continue;
                    if (!float.TryParse(m.Groups["z"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) continue;

                    if (!lookup.TryGetValue(top, out var entry))
                    {
                        entry = new ConstellationEntry { name = top };
                        lookup[top] = entry;
                        result.Add(entry);
                    }

                    entry.stars.Add(new Vector3(x, y, z).normalized);
                    entry.starNames.Add(m.Groups["s"].Value.Trim());
                    continue;
                }
            }

            var mcsv = csvLine.Match(raw);
            if (mcsv.Success)
            {
                var cname = mcsv.Groups["c"].Value.Trim();
                if (!float.TryParse(mcsv.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) continue;
                if (!float.TryParse(mcsv.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float y)) continue;
                if (!float.TryParse(mcsv.Groups["z"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) continue;

                if (!lookup.TryGetValue(cname, out var entry))
                {
                    entry = new ConstellationEntry { name = cname };
                    lookup[cname] = entry;
                    result.Add(entry);
                }
                entry.stars.Add(new Vector3(x, y, z).normalized);
                entry.starNames.Add(mcsv.Groups["s"].Value.Trim());
                continue;
            }
        }

        var filtered = new List<ConstellationEntry>();
        foreach (var e in result)
            if (e.stars != null && e.stars.Count > 0)
                filtered.Add(e);

        return filtered;
    }

    private string SanitizeName(string s)
    {
        var outName = Regex.Replace(s ?? "Constellation", @"[^\w\d _\-]", "_").Trim();
        return string.IsNullOrEmpty(outName) ? "Constellation" : outName;
    }

    // small summary log so you know counts & where before spawn
    private void LogSummary(List<ConstellationEntry> groups)
    {
        int total = 0;
        foreach (var g in groups) total += g.stars.Count;
        Debug.Log($"ConstellationManager: Found {groups.Count} constellations with {total} stars total.");
        foreach (var e in groups)
        {
            Debug.Log($" - {e.name}: {e.stars.Count} stars");
            if (logPositions)
            {
                for (int i = 0; i < e.stars.Count; i++)
                {
                    var v = e.stars[i];
                    Debug.Log($"    [{i}] {e.name} => {v.x.ToString("F6", CultureInfo.InvariantCulture)}, {v.y.ToString("F6", CultureInfo.InvariantCulture)}, {v.z.ToString("F6", CultureInfo.InvariantCulture)}");
                }
            }
        }
    }
}