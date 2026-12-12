using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed record OverviewView(Vector3 Target, float Distance, float Pitch, float Yaw, int Visible, int Checked, bool ClearLine);

public static class OverviewCamera
{
    const float TargetLift = 40f;
    const float RingShare = 0.75f;
    const int RingPoints = 8;
    const float ClearFraction = 0.985f;

    static readonly float[] Pitches = { 45f, 55f, 65f, 75f, 85f };
    static readonly float[] DistanceShares = { 1f, 0.82f, 0.64f };
    static readonly Dictionary<string, OverviewView> Cache = new();

    public static void Reset()
    {
        Cache.Clear();
    }

    public static OverviewView For(AimLocation location, AimDrillConfig config)
    {
        if (Cache.TryGetValue(location.Key, out var cached)) return cached;

        var target = location.Center + new Vector3(0f, 0f, TargetLift);
        var points = new List<Vector3> { target };
        for (var i = 0; i < RingPoints; i++)
        {
            var angle = MathF.Tau * i / RingPoints;
            points.Add(target + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f) * (location.Radius * RingShare));
        }

        OverviewView? best = null;
        var bestScore = float.MinValue;
        foreach (var share in DistanceShares)
        {
            var distance = location.Radius * config.OverviewDistanceFactor * share;
            foreach (var pitch in Pitches)
            {
                for (var step = 0; step < 8; step++)
                {
                    var yaw = Normalize(location.Spot.Yaw + step * 45f);
                    var eye = target - Forward(pitch, yaw) * distance;
                    var clear = Sees(eye, target);
                    var visible = 0;
                    foreach (var point in points)
                        if (Sees(eye, point)) visible++;

                    var score = (clear ? 100f : 0f)
                                + visible * 10f
                                + share * 6f
                                - MathF.Abs(pitch - config.OverviewPitch) * 0.12f
                                - MathF.Min(step, 8 - step) * 0.4f;
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = new OverviewView(target, distance, pitch, yaw, visible, points.Count, clear);
                }
            }
        }

        var view = best ?? new OverviewView(target, location.Radius, 85f, location.Spot.Yaw, 0, points.Count, false);
        Cache[location.Key] = view;
        return view;
    }

    static bool Sees(Vector3 eye, Vector3 point)
    {
        var trace = CGameTrace.Create();
        Trace.SimpleTrace(eye, point, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, null);
        return !trace.StartInSolid && trace.Fraction >= ClearFraction;
    }

    static Vector3 Forward(float pitch, float yaw)
    {
        var p = pitch * MathF.PI / 180f;
        var flat = EntityText.FlatForward(yaw);
        return new Vector3(flat.X * MathF.Cos(p), flat.Y * MathF.Cos(p), -MathF.Sin(p));
    }

    static float Normalize(float yaw)
    {
        while (yaw > 180f) yaw -= 360f;
        while (yaw < -180f) yaw += 360f;
        return yaw;
    }
}
