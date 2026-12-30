using System;
using UnityEngine;

namespace OsuVR
{
    /// <summary>演奏弧翼的资源和独立灯光色表。导入网格由 Resources 管理。</summary>
    internal sealed class OvertureRig
    {
        private const int Width = 32;
        private const int Height = 16;
        private const string ResourcePath = "Stage/EtherOverture";
        private readonly Mesh[] shells = new Mesh[2];
        private readonly Mesh[] lights = new Mesh[2];
        private readonly Color32[] pixels = new Color32[Width * Height];
        private readonly OvertureLights lighting = new();
        private Mesh target;
        private Renderer renderer;
        private int builtLevel = -1;
        private float builtProximity;
        private bool active;
#if UNITY_EDITOR
        private bool showForCapture = true;
#endif

        internal Texture2D Palette { get; }

        internal static OvertureRig Load()
        {
            var meshes = Resources.LoadAll<Mesh>(ResourcePath);
            if (meshes.Length == 0)
                return null;
            var rig = new OvertureRig(meshes);
            return rig.Palette != null ? rig : null;
        }

        internal OvertureRig(Mesh[] meshes)
        {
            int seen = 0;
            foreach (var mesh in meshes)
            {
                if (mesh == null)
                    continue;
                int slot = mesh.name switch
                {
                    "OvertureShell0" => 0,
                    "OvertureShell1" => 1,
                    "OvertureLight0" => 2,
                    "OvertureLight1" => 3,
                    _ => -1,
                };
                if (slot < 0)
                    continue;
                int bit = 1 << slot;
                if ((seen & bit) != 0)
                    return;
                seen |= bit;
                if (
                    !mesh.isReadable
                    || mesh.vertexCount == 0
                    || mesh.subMeshCount != 1
                    || mesh.GetTopology(0) != MeshTopology.Triangles
                    || mesh.GetIndexCount(0) == 0
                    || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)
                    || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1)
                )
                    continue;
                if (slot < 2)
                    shells[slot] = mesh;
                else
                    lights[slot - 2] = mesh;
            }
            if (
                (shells[0] == null || lights[0] == null) && (shells[1] == null || lights[1] == null)
            )
                return;
            Palette = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "Overture_Palette",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
        }

        internal void Attach(MeshFilter part)
        {
            target = part.sharedMesh;
            renderer = part.GetComponent<Renderer>();
            renderer.enabled = false;
            var material = renderer.sharedMaterial;
            if (material.HasProperty("_QueueControl"))
                material.SetFloat("_QueueControl", 1f);
            material.renderQueue = 2880;
        }

        internal Mesh Prepare(int tier, float proximity, bool allowed, StagePanelMesh builder)
        {
            int level = tier >= 2 ? 1 : 0;
            if (!allowed || Palette == null || shells[level] == null || lights[level] == null)
            {
                Hide();
                return null;
            }
            // 档位或幕布位置变动只重建几何，继续沿用原来的灯光余韵。
            if (level != builtLevel || !Mathf.Approximately(proximity, builtProximity))
            {
                builder.AssembleOvertureLights(target, lights[level], proximity);
                builtLevel = level;
                builtProximity = proximity;
            }
            return shells[level];
        }

        internal void Illuminate(
            in StageLightingSystem.StageResponse r,
            in StageProfile style,
            StageChoreography motion,
            StageHitLights left,
            StageHitLights right,
            Color cool,
            Color warm,
            float gain,
            float dt,
            bool reset,
            bool ending,
            float curtain
        )
        {
            bool changed = lighting.Write(
                pixels,
                r,
                style,
                motion,
                left,
                right,
                cool,
                warm,
                gain,
                r.IsPaused ? 0f : dt,
                reset || !active,
                ending,
                curtain
            );
            if (changed || !active)
            {
                Palette.SetPixels32(pixels);
                Palette.Apply(false, false);
            }
            if (!active)
            {
                active = true;
                SyncRenderer();
            }
        }

        private void SyncRenderer()
        {
#if UNITY_EDITOR
            renderer.enabled = active && showForCapture;
#else
            renderer.enabled = active;
#endif
        }

#if UNITY_EDITOR
        internal void SetCaptureVisibility(bool show)
        {
            showForCapture = show;
            SyncRenderer();
        }
#endif

        internal void Hide()
        {
            if (!active)
                return;
            active = false;
            SyncRenderer();
            lighting.Reset();
            Array.Clear(pixels, 0, pixels.Length);
        }

        internal void Dispose()
        {
            Hide();
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(Palette);
            else
                UnityEngine.Object.DestroyImmediate(Palette);
        }
    }
}
