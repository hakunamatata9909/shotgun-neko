using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    public static class MarketCatAuthoring
    {
        const string Source = "Assets/PlayerAssets/MarmaladeCat/MarmaladeCat.prefab";
        const string Gameplay = "Assets/NightRun/Player/Market Cat.prefab";

        // Reuse precisely the same animated pose/camera for both benchmark passes.
        // Map weights back to the destination rig in the mesh's own bind-pose order.
        public static bool SetBenchmarkMesh(AlleyPlayer player, bool optimized)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(optimized ? Gameplay : Source);
            if (!asset || !player) return false;
            var source = asset.GetComponentInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer destination = null;
            foreach (var skin in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skin.sharedMesh && skin.sharedMesh.bindposeCount > 0) { destination = skin; break; }
            if (source == null || destination == null || source.sharedMesh == null) return false;
            var transforms = new Dictionary<string,Transform>();
            foreach (var t in destination.GetComponentInParent<Animator>().GetComponentsInChildren<Transform>(true))
                transforms[t.name] = t;
            var sourceBones = source.bones;
            var remapped = new Transform[sourceBones.Length];
            for (int i=0; i<remapped.Length; i++)
                if (sourceBones[i] == null || !transforms.TryGetValue(sourceBones[i].name,out remapped[i])) return false;
            destination.bones = remapped;
            destination.sharedMesh = source.sharedMesh;
            destination.localBounds = source.localBounds;
            return true;
        }
    }
}
