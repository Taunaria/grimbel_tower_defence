using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Grimbel.Map
{
    internal enum Look { A, B, C }

    // Scoped to the classic mission. Never modify the scene's shared profile.
    internal sealed class SummerLook
    {
        const int InkLayer = 5; // UI
        readonly Camera world, ink;
        readonly UniversalAdditionalCameraData data;
        readonly int originalMask;
        readonly Volume volume;
        readonly VolumeProfile profile;
        readonly Bloom bloom;
        readonly MeshFilter surface, overlay, scenery;
        readonly Material paint;
        DioramaPass diorama;
        ContourPass outline;
        readonly Material terrain, lines;
        internal Look Current { get; private set; }

        internal SummerLook(Camera world, MeshFilter surface, Material terrain, MeshFilter scenery, Material paint)
        {
            this.world = world;
            this.scenery = scenery;
            this.paint = paint;
            this.surface = surface;
            this.terrain = terrain;
            originalMask = world.cullingMask;
            data = world.GetUniversalAdditionalCameraData();
            // URP exposes overlay depth preservation only as a serialized setting.
            var root = Object.Instantiate(Resources.Load<GameObject>("InkCamera"),world.transform,false);
            ink = root.GetComponent<Camera>();
            volume = root.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            var grade = profile.Add<ColorAdjustments>();
            grade.postExposure.Override(.14f);
            grade.contrast.Override(6);
            grade.saturation.Override(12);
            profile.Add<WhiteBalance>().temperature.Override(6);
            var ranges = profile.Add<ShadowsMidtonesHighlights>();
            ranges.shadows.Override(new Vector4(.89f,.96f,1,0));
            ranges.midtones.Override(new Vector4(1,.99f,.94f,0));
            ranges.highlights.Override(new Vector4(1,.98f,.95f,-.05f));
            profile.Add<Vignette>().intensity.Override(0);
            bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(.32f);
            bloom.clamp.Override(3);
            bloom.maxIterations.Override(4);
            bloom.highQualityFiltering.Override(true);

            var mesh = new GameObject("Raster") { layer = InkLayer };
            overlay = mesh.AddComponent<MeshFilter>();
            lines = new Material(Resources.Load<Shader>("BoardInk"));
            lines.SetTexture("_Cells", terrain.GetTexture("_Cells"));
            var renderer = mesh.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = lines;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void Select(Look look, Focus focus, Contours contours, MissionModels models)
        {
            Current = look;
            if (contours != Contours.Off) outline ??= new ContourPass(ink,world,scenery,paint,models);
            if (outline != null) outline.Mode = contours;
            if (focus != Focus.Sharp) diorama ??= new DioramaPass(ink,scenery,paint);
            if (diorama != null) diorama.Mode = focus;
            bool separate = look != Look.A;
            volume.enabled = separate;
            bloom.intensity.Override(look == Look.C ? .18f : 0);
            terrain.SetFloat("_SeparateInk", separate ? 1 : 0);
            world.cullingMask = separate ? originalMask & ~(1 << InkLayer) : originalMask;
            if (separate && !data.cameraStack.Contains(ink)) data.cameraStack.Add(ink);
            if (!separate) data.cameraStack.Remove(ink);
            ink.enabled = separate;
            overlay.gameObject.SetActive(separate);
            Sync();
        }

        internal void Sync()
        {
            if (Current == Look.A) return;
            ink.orthographicSize = world.orthographicSize;
            ink.nearClipPlane = world.nearClipPlane;
            ink.farClipPlane = world.farClipPlane;
            overlay.sharedMesh = surface.sharedMesh;
            lines.SetFloat("_Grid", terrain.GetFloat("_Grid"));
            lines.SetVector("_Hover", terrain.GetVector("_Hover"));
        }

        internal void Dispose()
        {
            // The camera child and the separate terrain renderer may already
            // have gone away when the scene unloads.
            if (world) world.cullingMask = originalMask;
            if (terrain) terrain.SetFloat("_SeparateInk", 0);
            if (data && ink) data.cameraStack.Remove(ink);
            if (volume) volume.enabled = false;
            diorama?.Dispose();
            outline?.Dispose();
            GapView.Release(lines);
            foreach (var component in profile.components) GapView.Release(component);
            if (overlay) GapView.Release(overlay.gameObject);
            if (ink) GapView.Release(ink.gameObject);
            GapView.Release(profile);
        }
    }
}
