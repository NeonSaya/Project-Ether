using UnityEngine;

namespace OsuVR
{
    /// <summary>与 EtherStage.fbx 的两套 UV 对应。UV0 是表面色阶或灯光通道，UV1 是幕布移近时的位移。</summary>
    internal sealed class SpectrumStageGeometry
    {
        internal const int PaletteWidth = 128;
        internal const int RampRows = 16;
        internal const int PaletteHeight = 32;
        internal const int Zones = 12;
        internal const int Rail = 8;
        internal const int Wing = Rail + Zones;
        internal const int Crown = Wing + Zones;
        internal const int Horizon = Crown + Zones;
        internal const int Deck = Horizon + Zones;
        internal const int NearPort = Deck + 1;
        internal const int FarPort = Deck + 2;
        internal const int Fan = Deck + 3;

        // 57、58 是两组喷口，59 到 63 是随画质逐级启用的地灯。偶数下标为左侧。
        internal const int SocketCount = (PaletteWidth / 2 - NearPort) * 2;
        internal const int FirstFan = (Fan - NearPort) * 2;
        internal const int FanCount = SocketCount - FirstFan;
        internal const int NearArcPair = 0;
        internal const int FarArcPair = 3;
        internal const int ArcMask = (1 << NearArcPair) | (1 << FarArcPair);
        internal const int AllPairs = (1 << (FanCount / 2)) - 1;
        internal const float Inlay = .01f;
        private readonly Mesh[] shells = new Mesh[4];
        private readonly Mesh[] emitters = new Mesh[4];
        private readonly StagePanelMesh builder = new();
        internal StagePanelMesh Mounts => builder;
        private bool loaded;

        internal bool Build(
            int tier,
            float proximity,
            Mesh structure,
            Mesh lamps,
            Vector3[] sockets
        ) => BuildWithOverture(tier, proximity, structure, lamps, sockets, null);

        internal bool BuildWithOverture(
            int tier,
            float proximity,
            Mesh structure,
            Mesh lamps,
            Vector3[] sockets,
            Mesh additionalShell
        )
        {
            if (!loaded)
            {
                foreach (var mesh in Resources.LoadAll<Mesh>("Stage/EtherStage"))
                {
                    string tag = mesh.name;
                    if (tag.Length != 6 || tag[5] < '0' || tag[5] > '3')
                        continue;
                    int level = tag[5] - '0';
                    if (tag.StartsWith("Shell", System.StringComparison.Ordinal))
                        shells[level] = mesh;
                    if (tag.StartsWith("Light", System.StringComparison.Ordinal))
                        emitters[level] = mesh;
                }
                loaded = true;
            }

            if (
                !BuildFrame(tier, proximity, structure, additionalShell)
                || !builder.Assemble(lamps, emitters, tier, proximity, sockets)
            )
            {
                Debug.LogWarning("[Stage] 侧台模型缺少可读网格或位移通道，保留基础舞台。");
                return false;
            }
            return true;
        }

        internal bool BuildFrame(int tier, float proximity, Mesh structure, Mesh additionalShell) =>
            builder.AssembleFrame(structure, shells, tier, proximity, additionalShell);
    }
}
