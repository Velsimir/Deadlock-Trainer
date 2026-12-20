using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed record OverviewView(Vector3 Target, float Distance, float Pitch, float Yaw, int Visible, int Checked, bool ClearLine, float Height);

public sealed record OverviewCandidate(OverviewView View, float Score, float EyeDistance);

public static class OverviewCamera
{
    const float TargetLift = 40f;
    const float RingShare = 0.75f;
    const int RingPoints = 8;
    const float ClearFraction = 0.985f;

    const float PitchWeight = 0.3f;
    const float DistanceWeight = 30f;
    const float CoverGap = 30f;
    const float MinCoverDistance = 350f;
    const float CoverAllowance = 60f;

    static readonly float[] Pitches = { 45f, 55f, 65f, 75f, 85f };
    static readonly float[] DistanceShares = { 1f, 0.85f, 0.7f, 0.55f };
    static readonly Dictionary<string, OverviewView> Cache = new();

    public static void Reset()
    {
        Cache.Clear();
    }

    public static OverviewView For(AimLocation location, AimDrillConfig config)
    {
        if (Cache.TryGetValue(location.Key, out var cached)) return cached;

        var best = Candidates(location, config).MaxBy(candidate => candidate.Score);
        var view = best?.View ?? new OverviewView(location.Center + new Vector3(0f, 0f, TargetLift), location.Radius, 85f, location.Spot.Yaw, 0, RingPoints + 1, false, location.Radius);
        Cache[location.Key] = view;
        return view;
    }

    public static List<OverviewCandidate> Candidates(AimLocation location, AimDrillConfig config)
    {
        var target = location.Center + new Vector3(0f, 0f, TargetLift);
        var points = new List<Vector3> { target };
        for (var i = 0; i < RingPoints; i++)
        {
            var angle = MathF.Tau * i / RingPoints;
            points.Add(target + new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f) * (location.Radius * RingShare));
        }

        var coverZ = location.MaxZ + CoverAllowance;
        var candidates = new List<OverviewCandidate>();
        foreach (var share in DistanceShares)
        {
            var distance = location.Radius * config.OverviewDistanceFactor * share;
            foreach (var pitch in Pitches)
            {
                for (var step = 0; step < 8; step++)
                {
                    var yaw = Normalize(location.Spot.Yaw + step * 45f);
                    var forward = Forward(pitch, yaw);
                    var eye = target - forward * distance;
                    var reach = Reach(eye, target);
                    var clear = reach >= ClearFraction;
                    var viewTarget = target;
                    var viewDistance = distance;
                    if (!clear && Shows(eye, target, coverZ) && distance * reach - CoverGap >= MinCoverDistance)
                    {
                        viewDistance = distance * reach - CoverGap;
                        viewTarget = eye + forward * viewDistance;
                        clear = true;
                    }

                    var visible = 0;
                    foreach (var point in points)
                        if (Shows(eye, point, coverZ)) visible++;

                    var score = (clear ? 100f : 0f)
                                + visible * 10f
                                + share * DistanceWeight
                                - MathF.Abs(pitch - config.OverviewPitch) * PitchWeight
                                - MathF.Min(step, 8 - step) * 0.4f;
                    candidates.Add(new OverviewCandidate(new OverviewView(viewTarget, viewDistance, pitch, yaw, visible, points.Count, clear, eye.Z - location.Center.Z), score, distance));
                }
            }
        }

        return candidates;
    }

    static bool Shows(Vector3 eye, Vector3 point, float coverZ)
    {
        var reach = Reach(eye, point);
        return reach >= ClearFraction || (reach > 0f && eye.Z + (point.Z - eye.Z) * reach <= coverZ);
    }

    static float Reach(Vector3 eye, Vector3 point)
    {
        var trace = CGameTrace.Create();
        Trace.SimpleTrace(eye, point, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, null);
        return trace.StartInSolid ? 0f : trace.Fraction;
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
