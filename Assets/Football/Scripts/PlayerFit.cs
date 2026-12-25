using System;
using UnityEngine;

// Shape-key offsets exported from Art/PlayerFit.blend. The live rig retains
// its own sizing, skin weights, kit colors and shirt numbers.
internal static class PlayerFit
{
    [Serializable]
    internal sealed class Patch
    {
        public int columns, rows;
        public float[] offsets;

        public Vector3 Sample(float turn, float height)
        {
            float x = Mathf.Repeat(turn, 1f) * columns;
            float y = Mathf.Clamp01(height) * (rows - 1);
            int col = Mathf.FloorToInt(x) % columns;
            int nextCol = (col + 1) % columns;
            int row = Mathf.FloorToInt(y);
            int nextRow = Mathf.Min(row + 1, rows - 1);
            float blend = x - Mathf.Floor(x);
            return Vector3.Lerp(
                Vector3.Lerp(Offset(col, row), Offset(nextCol, row), blend),
                Vector3.Lerp(Offset(col, nextRow), Offset(nextCol, nextRow), blend),
                y - row);
        }

        Vector3 Offset(int col, int row)
        {
            int i = (row * columns + col) * 3;
            return new Vector3(offsets[i], offsets[i + 1], offsets[i + 2]);
        }
    }

    [Serializable]
    sealed class Asset
    {
        public Patch jersey, jerseyDrape, jerseyTrail, jerseySweep, shorts, sock, boot, face;
    }

    static Asset fit;
    internal static Patch Jersey => Shapes.jersey;
    internal static Patch JerseyDrape => Shapes.jerseyDrape;
    internal static Patch JerseyTrail => Shapes.jerseyTrail;
    internal static Patch JerseySweep => Shapes.jerseySweep;
    internal static Patch Shorts => Shapes.shorts;
    internal static Patch Sock => Shapes.sock;
    internal static Patch Boot => Shapes.boot;
    internal static Patch Face => Shapes.face;

    static Asset Shapes
    {
        get
        {
            if (fit != null) return fit;
            var resource = Resources.Load<TextAsset>("PlayerFit");
            fit = resource ? JsonUtility.FromJson<Asset>(resource.text) : new Asset();
            return fit;
        }
    }
}
