using System;
using System.Collections.Generic;
using UnityEngine;

namespace EvoSim.Unity
{
    /// <summary>
    /// Plants the study area's trees from a placement file (tools/vegetation/place_trees.py)
    /// as ordinary GameObjects under this one, whenever it is enabled, in edit and play mode.
    ///
    /// Terrain tree instances were tried first: Unity handles each of them on the CPU every
    /// frame, and 21,000 LOD-grouped firs cost 30-60 ms per frame on the development laptop.
    /// Plain renderers go through URP's GPU Resident Drawer instead, which culls, picks LODs
    /// and instances on the GPU. The trees are rebuilt from the file rather than saved in the
    /// scene, which would add tens of megabytes to it.
    /// </summary>
    [ExecuteAlways]
    public class TreeField : MonoBehaviour
    {
        [SerializeField] TextAsset placement;
        [SerializeField] Terrain terrain;
        [Tooltip("Tree prefabs, matched by name to the prototypes listed in the placement file.")]
        [SerializeField] GameObject[] prototypes = Array.Empty<GameObject>();

        [Serializable]
        class Placement
        {
            public string[] prototypes;
            public float[] x;
            public float[] z;
            public int[] prototype;
            public float[] heightScale;
            public float[] widthScale;
            public float[] rotation;
        }

        /// <summary>Number of trees currently planted.</summary>
        public int Count => transform.childCount;

        void OnEnable() => Plant();

        void OnDisable() => Clear();

        public void Configure(TextAsset placementFile, Terrain onTerrain, GameObject[] treePrefabs)
        {
            placement = placementFile;
            terrain = onTerrain;
            prototypes = treePrefabs;
            if (isActiveAndEnabled) Plant();
        }

        public void Plant()
        {
            Clear();
            if (placement == null || terrain == null) return;

            var file = JsonUtility.FromJson<Placement>(placement.text);
            var byName = new Dictionary<string, GameObject>();
            foreach (var prefab in prototypes)
                if (prefab != null) byName[prefab.name] = prefab;
            var map = Array.ConvertAll(file.prototypes, name => byName.TryGetValue(name, out var prefab) ? prefab : null);

            var origin = terrain.transform.position;
            for (int i = 0; i < file.x.Length; i++)
            {
                var prefab = map[file.prototype[i]];
                if (prefab == null) continue;
                var position = new Vector3(origin.x + file.x[i], 0f, origin.z + file.z[i]);
                position.y = origin.y + terrain.SampleHeight(position);
                var rotation = Quaternion.Euler(0f, file.rotation[i] * Mathf.Rad2Deg, 0f);
                var tree = Instantiate(prefab, position, rotation, transform);
                tree.transform.localScale = new Vector3(file.widthScale[i], file.heightScale[i], file.widthScale[i]);
                // Rebuilt on every enable: never saved, and kept out of the hierarchy window.
                tree.hideFlags = HideFlags.DontSave | HideFlags.HideInHierarchy | HideFlags.NotEditable;
            }
        }

        void Clear()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }
    }
}
