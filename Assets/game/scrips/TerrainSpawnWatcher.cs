using System;
using System.Collections.Generic;
using UnityEngine;

namespace Assets.game.scrips
{
    // Detects new Terrain objects and raises TerrainSpawned exactly once per chunk.
    public class TerrainSpawnWatcher : MonoBehaviour
    {
        public static event Action<Terrain> TerrainSpawned;

        private readonly HashSet<int> known = new HashSet<int>();

        void OnEnable()
        {
            // Ignore terrains that already exist; we only care about new spawns
            var active = Terrain.activeTerrains;
            for (int i = 0; i < active.Length; i++)
                if (active[i] != null) known.Add(active[i].GetInstanceID());
        }

        void Update()
        {
            var active = Terrain.activeTerrains;

            // Emit events for newly discovered terrains
            for (int i = 0; i < active.Length; i++)
            {
                var t = active[i];
                if (t == null) continue;
                int id = t.GetInstanceID();
                if (known.Add(id))
                    TerrainSpawned?.Invoke(t);
            }

            // Cleanup destroyed terrains from the known set
            var stillActive = new HashSet<int>();
            for (int i = 0; i < active.Length; i++)
                if (active[i] != null) stillActive.Add(active[i].GetInstanceID());

            var toRemove = new List<int>();
            foreach (var id in known)
                if (!stillActive.Contains(id)) toRemove.Add(id);

            for (int i = 0; i < toRemove.Count; i++)
                known.Remove(toRemove[i]);
        }
    }
}