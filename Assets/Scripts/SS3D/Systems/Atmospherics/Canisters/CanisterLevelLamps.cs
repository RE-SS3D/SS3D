#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// Client: the three lamps down a portable canister's side say how full it is, one lit at a time, at /tg/'s canister
    /// light pressures (<c>get_pressure_state</c>; its two lowest lights share the lowest lamp). Green is low and red is
    /// full, the reverse of /tg/ (owner, 2026-12-16: green reads as safe), and the red one blinks once the casing strains.
    /// The artist's mesh has the
    /// lamps as one slot of three faces, each on its own palette row, so a state is a shared material whose maps light one
    /// row: no property block, which would take the canister out of the GPU Resident Drawer. Large tanks have no lamps.
    /// </summary>
    public static class CanisterLevelLamps
    {
        public enum Level
        {
            /// <summary>Under 10 kPa: no lamp lit.</summary>
            Empty,
            Low,
            Half,
            Full,
        }

        /// <summary>How long a straining canister's red lamp stays lit, then dark.</summary>
        public const float BlinkSeconds = 0.4f;

        private const float EmptyBelowKpa = 10f;
        private const float HalfFromKpa = CanisterRelease.AtmosphereKpa * 10f;
        private const float FullFromKpa = CanisterRelease.AtmosphereKpa * 40f;

        /// <summary>The lamps' slot on the canister mesh; a casing without it has no lamps.</summary>
        private const int LampSlot = 1;

        /// <summary>The palette is 16 x 16; only its rows matter to the lamps.</summary>
        private const int Rows = 16;

        private static readonly int BaseMapId = Shader.PropertyToID("_MainTex");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

        // Palette rows from the bottom: the generic canister's top lamp sits on another row than the others'.
        private static readonly LampRow[] LampRows =
        {
            new(1, Level.Full, new Color32(155, 31, 31, 255), new Color32(53, 5, 12, 255)),
            new(6, Level.Full, new Color32(155, 31, 31, 255), new Color32(53, 5, 12, 255)),
            new(4, Level.Half, new Color32(230, 220, 51, 255), new Color32(85, 60, 18, 255)),
            new(11, Level.Low, new Color32(70, 125, 16, 255), new Color32(29, 53, 6, 255)),
        };

        private static Material[] Materials;

        public static Level LevelOf(float pressureKpa)
        {
            if (pressureKpa < EmptyBelowKpa)
                return Level.Empty;

            if (pressureKpa < HalfFromKpa)
                return Level.Low;

            return pressureKpa < FullFromKpa ? Level.Half : Level.Full;
        }

        public static void Show(GameObject canister, Level level)
        {
            if (!canister.TryGetComponent(out MeshRenderer body))
                return;

            Material[] slots = body.sharedMaterials;
            if (slots.Length <= LampSlot || slots[LampSlot] == null)
                return;

            // Unity's null check: leaving play mode destroys the materials but keeps the array.
            if (Materials == null || Materials[0] == null)
                Materials = CreateMaterials(slots[LampSlot]);

            Material wanted = Materials[(int)level];
            if (slots[LampSlot] == wanted)
                return;

            slots[LampSlot] = wanted;
            body.sharedMaterials = slots;
        }

        private static Material[] CreateMaterials(Material source)
        {
            Material[] materials = new Material[(int)Level.Full + 1];
            for (int i = 0; i < materials.Length; i++)
            {
                Level level = (Level)i;
                Material material = new(source) { name = $"CanisterLamps{level}" };
                material.SetTexture(BaseMapId, LampMap(level, glow: false));
                material.SetTexture(EmissionMapId, LampMap(level, glow: true));
                materials[i] = material;
            }

            return materials;
        }

        private static Texture2D LampMap(Level level, bool glow)
        {
            Texture2D map = new(1, Rows, TextureFormat.RGBA32, false)
            {
                name = $"CanisterLamps{level}{(glow ? "Glow" : "Albedo")}",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };

            Color32[] rows = new Color32[Rows];
            foreach (LampRow row in LampRows)
                rows[row.Row] = row.Level == level ? row.Lit : glow ? new Color32(0, 0, 0, 255) : row.Dark;

            map.SetPixels32(rows);
            map.Apply();
            return map;
        }

        private readonly struct LampRow
        {
            public readonly int Row;
            public readonly Level Level;
            public readonly Color32 Lit;
            public readonly Color32 Dark;

            public LampRow(int row, Level level, Color32 lit, Color32 dark)
            {
                Row = row;
                Level = level;
                Lit = lit;
                Dark = dark;
            }
        }
    }
}
