using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using Grimbel.Simulation;

namespace Grimbel.Map
{
    internal enum Focus { Sharp, Light, Strong, Mask }

    // Only on the final Ink camera, with the world's depth still intact.
    internal sealed class DioramaPass : ScriptableRenderPass
    {
        static readonly int MaskId = Shader.PropertyToID("_GtdNeedles");
        readonly Camera ink;
        readonly MeshFilter trees;
        readonly Material paint, filter;
        internal Focus Mode;

        internal DioramaPass(Camera ink, MeshFilter trees, Material paint)
        {
            this.ink = ink;
            this.trees = trees;
            this.paint = paint;
            filter = new Material(Resources.Load<Shader>("Diorama"));
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            requiresIntermediateTexture = true;
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        internal void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            GapView.Release(filter);
        }

        void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera != ink || Mode == Focus.Sharp || !trees || !trees.sharedMesh) return;
            Vector3 axis = camera.transform.forward;
            var direction = new Vector2(axis.x,axis.z).normalized;
            filter.SetVector("_Axis",new Vector4(direction.x,direction.y,LastGap.Width*.5f,LastGap.Depth*.5f));
            filter.SetFloat("_VillageTime",paint.GetFloat("_VillageTime"));
            filter.SetFloat("_ShowMask",Mode == Focus.Mask ? 1 : 0);
            float pixels = camera.pixelHeight / (2*camera.orthographicSize);
            filter.SetFloat("_Sigma",Mathf.Clamp(pixels*(Mode == Focus.Light ? .035f : .10f),.5f,3.5f));
            filter.SetFloat("_Mix",Mode == Focus.Light ? .48f : 1);
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        sealed class Data
        {
            internal Mesh mesh;
            internal Matrix4x4 transform;
            internal Material material;
            internal TextureHandle source;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var buffers = frame.Get<UniversalResourceData>();
            if (buffers.isActiveTargetBackBuffer) return;
            var color = buffers.activeColorTexture;
            var desc = graph.GetTextureDesc(color);
            if (desc.msaaSamples != MSAASamples.None) return;
            desc.name = "PP3 graded world";
            desc.clearBuffer = false;
            var copy = graph.CreateTexture(desc);
            graph.AddBlitPass(color,copy,Vector2.one,Vector2.zero,passName:desc.name);

            desc.name = "PP3 visible needles";
            desc.format = GraphicsFormat.R8_UNorm;
            desc.clearBuffer = true;
            desc.clearColor = Color.clear;
            var mask = graph.CreateTexture(desc);
            using (var pass = graph.AddRasterRenderPass<Data>(desc.name,out var data))
            {
                data.mesh = trees.sharedMesh;
                data.transform = trees.transform.localToWorldMatrix;
                data.material = filter;
                pass.SetRenderAttachment(mask,0);
                pass.SetRenderAttachmentDepth(buffers.activeDepthTexture,AccessFlags.Read);
                pass.SetGlobalTextureAfterPass(mask,MaskId);
                pass.SetRenderFunc(static (Data d,RasterGraphContext ctx) =>
                    ctx.cmd.DrawMesh(d.mesh,d.transform,d.material,0,0));
            }
            using (var pass = graph.AddRasterRenderPass<Data>("PP3 selective focus",out var data))
            {
                data.source = copy;
                data.material = filter;
                pass.UseTexture(copy);
                pass.UseGlobalTexture(MaskId);
                pass.SetRenderAttachment(color,0);
                pass.SetRenderFunc(static (Data d,RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd,d.source,new Vector4(1,1,0,0),d.material,1));
            }
        }
    }
}
