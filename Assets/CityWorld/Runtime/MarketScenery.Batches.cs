using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.World
{
    internal sealed partial class MarketScenery
    {
        Material facade;
        Shader wallShader;

        Material Walls(Material source)
        {
            if (!wallShader || !source.HasProperty("_BaseMap") ||
                !source.GetTexture("_BaseMap") || source.GetTexture("_BaseMap").name!="AlleyAtlas") return source;
            if (facade) return facade;
            facade=new Material(wallShader){ name="Market walls at "+MarketLighting.PlaceName(stage) };
            facade.SetTexture("_BaseMap",source.GetTexture("_BaseMap"));
            facade.SetColor("_BaseColor",source.GetColor("_BaseColor"));
            facade.SetColor("_Sunset",stage is 1 or 5 ? new Color(1f,.76f,.83f) : new Color(.57f,.74f,1f));
            facade.SetColor("_Cool",stage is 1 or 5 ? new Color(.62f,.68f,.85f) : new Color(.47f,.58f,.78f));
            facade.SetFloat("_Ground",transform.position.y);
            return facade;
        }

        // Merge only the render surfaces of the static buildings. Keep the authored
        // colliders and world transforms intact for the grapple, occlusion and AI.
        internal void BatchBuildings(Transform interior, Transform perimeter)
        {
            var batches = new Dictionary<(Vector2Int, Material, ShadowCastingMode), List<MeshRenderer>>();
            var renderers = new List<MeshRenderer>(2048);
            wallShader=Resources.Load<Shader>("Market Walls");
            Index(interior);
            Index(perimeter);

            int combined=0, draws=0;
            foreach (var pair in batches)
            {
                var list=pair.Value;
                if (list.Count<3) continue;
                var pieces=new CombineInstance[list.Count];
                int verticesNeeded=0;
                for(int i=0;i<list.Count;i++)
                {
                    var part=list[i];
                    var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                    pieces[i]=new CombineInstance { mesh=mesh, transform=local*part.transform.localToWorldMatrix };
                    verticesNeeded+=mesh.vertexCount;
                }
                var block=new Mesh { name="Baked facades "+draws };
                if (verticesNeeded>65534) block.indexFormat=IndexFormat.UInt32;
                block.CombineMeshes(pieces,true,true,false);
                if (block.vertexCount==0)
                {
                    Destroy(block);
                    continue;
                }
                block.UploadMeshData(true);
                blocks.Add(block);
                var holder=new GameObject(block.name,typeof(MeshFilter),typeof(MeshRenderer));
                holder.transform.SetParent(transform,false);
                holder.GetComponent<MeshFilter>().sharedMesh=block;
                var renderer=holder.GetComponent<MeshRenderer>();
                renderer.sharedMaterial=pair.Key.Item2;
                renderer.shadowCastingMode=pair.Key.Item3;
                renderer.lightProbeUsage=LightProbeUsage.Off;
                renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                foreach(var item in list) item.enabled=false;
                combined+=list.Count;
                draws++;
            }
            if(Debug.isDebugBuild) Debug.Log($"MARKET_BLOCKS district={stage} renderers={combined} groups={draws} facades={(bool)facade} murals={artCount}");

            void Index(Transform cityBlocks)
            {
                if(!cityBlocks) return;
                cityBlocks.GetComponentsInChildren(false,renderers);
                foreach (var surface in renderers)
                {
                    if(!surface.enabled || !surface.sharedMaterial || surface.HasPropertyBlock() ||
                        !surface.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh ||
                        !mf.sharedMesh.isReadable || mf.sharedMesh.subMeshCount!=1) continue;
                    var center=surface.bounds.center;
                    Vector2Int cell=new(Mathf.FloorToInt(center.x/19f),Mathf.FloorToInt(center.z/24f));
                    var wall= Walls(surface.sharedMaterial);
                    if (wall!=surface.sharedMaterial) surface.sharedMaterial=wall;
                    var key=(cell,wall,surface.shadowCastingMode);
                    if (!batches.TryGetValue(key,out var batch))
                    {
                        batch=new List<MeshRenderer>(32);
                        batches.Add(key,batch);
                    }
                    batch.Add(surface);
                }
            }
        }
    }
}
