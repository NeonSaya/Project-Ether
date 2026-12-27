using System;
using System.Collections.Generic;
using OsuVR.Storyboard.Engine;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace OsuVR.Storyboard
{
    /// <summary>同尺寸高频小图可共用一次绑定。图层顺序、像素、各级 mip 与混合方式均保留。</summary>
    internal sealed class SBSpriteBatches : IDisposable
    {
        const int MinimumUses = 15;
        const int MaxSide = 256;
        const int FirstArrayPass = 3;
        const int MaxCopies = 4 * 1024 * 1024;
        readonly List<Texture2DArray> pages = new List<Texture2DArray>();

        internal int Count => pages.Count;

        internal Texture2DArray Page(int key) => pages[~key];

        internal void Group(
            in SBFlatTimelineData data,
            List<Texture2D> textures,
            Material material,
            NativeArray<int4> bindings
        )
        {
            if (
                data.SpriteCount < 256
                || textures.Count < 2
                || !SystemInfo.supports2DArrayTextures
                || (SystemInfo.copyTextureSupport & CopyTextureSupport.DifferentTypes) == 0
                || material.FindPass("SB_AlphaArray") != FirstArrayPass
                || material.FindPass("SB_AdditiveArray") != FirstArrayPass + 1
            )
                return;
            int limit = Math.Min(128, SystemInfo.maxTextureArraySlices);
            if (limit < 2)
                return;
            var uses = new int[textures.Count];
            for (int i = 0; i < data.SpriteCount; i++)
            {
                var s = data.Sprites[i];
                if (s.TexIndex >= 0)
                    uses[s.TexIndex]++;
                for (int j = 0; j < s.AnimFrameCount; j++)
                {
                    int id = data.FrameMap[s.AnimFrameMapOffset + j];
                    if (id >= 0)
                        uses[id]++;
                }
            }

            var groups = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < textures.Count; i++)
            {
                var tex = textures[i];
                if (
                    uses[i] < MinimumUses
                    || tex == null
                    || tex.width > MaxSide
                    || tex.height > MaxSide
                    || tex.format != TextureFormat.RGBA32
                    || tex.activeMipmapLimit != 0
                )
                    continue;
                var size = new Vector2Int(tex.width, tex.height);
                if (!groups.TryGetValue(size, out var group))
                    groups.Add(size, group = new List<int>());
                group.Add(i);
            }

            int available = MaxCopies;
            foreach (var pair in groups)
            {
                var ids = pair.Value;
                int width = pair.Key.x,
                    height = pair.Key.y;
                int bytes = 0;
                for (int m = 0; m < textures[ids[0]].mipmapCount; m++)
                    bytes += Math.Max(1, width >> m) * Math.Max(1, height >> m) * 4;

                for (int start = 0; start < ids.Count; start += limit)
                {
                    int length = Math.Min(limit, ids.Count - start);
                    if (length < 2 || length * bytes > available)
                        continue;
                    Texture2DArray page = null;
                    try
                    {
                        page = new Texture2DArray(
                            width,
                            height,
                            length,
                            TextureFormat.RGBA32,
                            true,
                            true
                        )
                        {
                            name = "Storyboard sprite array",
                            filterMode = FilterMode.Trilinear,
                            wrapMode = TextureWrapMode.Clamp,
                            anisoLevel = 1,
                        };
                        if (
                            page.graphicsFormat != textures[ids[start]].graphicsFormat
                            || page.mipmapCount != textures[ids[start]].mipmapCount
                        )
                            continue;
                        // 先释放可读副本，复制 GPU 纹理后再 Apply 会覆盖复制结果。
                        page.Apply(false, true);
                        for (int layer = 0; layer < length; layer++)
                            Graphics.CopyTexture(textures[ids[start + layer]], 0, page, layer);

                        int key = ~pages.Count;
                        pages.Add(page);
                        page = null;
                        available -= length * bytes;
                        for (int layer = 0; layer < length; layer++)
                        {
                            int id = ids[start + layer];
                            bindings[id] = new int4(width, height, key, layer);
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[SBRenderer] 小图合批不可用，保留原纹理：{e.Message}");
                        return;
                    }
                    finally
                    {
                        if (page != null)
                            StoryboardRenderer.ReleaseObject(page);
                    }
                }
            }
        }

        public void Dispose()
        {
            foreach (var page in pages)
                StoryboardRenderer.ReleaseObject(page);
            pages.Clear();
        }
    }
}
