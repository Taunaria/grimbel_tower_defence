using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Grimbel.Map
{
    internal enum Contours { Off, All, Selective }

    // Use the depth retained by the overlay camera, before it draws the grid.
    internal sealed class ContourPass : ScriptableRenderPass
    {
        readonly Camera ink, world;
        readonly MeshFilter scenery;
        readonly Material paint, filter;
        readonly MissionModels models;
        readonly List<Material> ids = new();
        internal Contours Mode;

        internal ContourPass(Camera ink, Camera world, MeshFilter scenery, Material paint, MissionModels models)
        {
            this.ink = ink;
            this.world = world;
            this.scenery = scenery;
            this.paint = paint;
            this.models = models;
            filter = new Material(Resources.Load<Shader>("Contours"));
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        internal void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            GapView.Release(filter);
            foreach (var id in ids) GapView.Release(id);
        }

        void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera != ink || Mode == Contours.Off || world.cullingMask == 0) return;
            filter.SetFloat("_VillageTime",paint.GetFloat("_VillageTime"));
            filter.SetFloat("_SecondRing",Mathf.Clamp01((camera.pixelHeight-720)/720f));
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        sealed class Data
        {
            internal readonly List<(Renderer renderer, Material tag, int parts)> draws = new();
            internal Mesh plants;
            internal Matrix4x4 transform;
            internal Material filter;
            internal TextureHandle mask;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var buffers = frame.Get<UniversalResourceData>();
            if (buffers.isActiveTargetBackBuffer) return;
            var color = buffers.activeColorTexture;
            var desc = graph.GetTextureDesc(color);
            if (desc.msaaSamples != MSAASamples.None) return;
            desc.name = "PP2 visible models";
            desc.format = GraphicsFormat.R16_SFloat;
            desc.clearBuffer = true;
            desc.clearColor = Color.clear;
            var mask = graph.CreateTexture(desc);
            using (var pass = graph.AddRasterRenderPass<Data>(desc.name,out var data))
            {
                data.filter = filter;
                data.plants = Mode == Contours.All ? scenery.sharedMesh : null;
                data.transform = scenery.transform.localToWorldMatrix;
                data.draws.Clear();
                int index = 0;
                foreach (var pair in models.Silhouettes)
                {
                    if (Mode == Contours.Selective && pair.Key.name is "Tree" or "Barrow" or "Boulder") continue;
                    // One ID per model, shared by skin, equipment and all submeshes.
                    if (index == ids.Count)
                    {
                        var tag = new Material(filter);
                        tag.SetFloat("_ModelId",index+2);
                        ids.Add(tag);
                    }
                    var material = ids[index++];
                    foreach (var renderer in pair.Value)
                    {
                        if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                        var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh :
                            renderer.GetComponent<MeshFilter>()?.sharedMesh;
                        if (mesh) data.draws.Add((renderer,material,mesh.subMeshCount));
                    }
                }
                pass.SetRenderAttachment(mask,0);
                pass.SetRenderAttachmentDepth(buffers.activeDepthTexture,AccessFlags.Read);
                pass.SetRenderFunc(static (Data d,RasterGraphContext ctx) =>
                {
                    if (d.plants) ctx.cmd.DrawMesh(d.plants,d.transform,d.filter,0,1);
                    foreach (var draw in d.draws)
                        for (int part=0; part<draw.parts; part++)
                            ctx.cmd.DrawRenderer(draw.renderer,draw.tag,part,0);
                });
            }
            using (var pass = graph.AddRasterRenderPass<Data>("PP2 inner contours",out var data))
            {
                data.mask = mask;
                data.filter = filter;
                pass.UseTexture(mask);
                pass.SetRenderAttachment(color,0,AccessFlags.ReadWrite);
                pass.SetRenderFunc(static (Data d,RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd,d.mask,new Vector4(1,1,0,0),d.filter,2));
            }
        }
    }
}
