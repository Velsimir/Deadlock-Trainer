using System.Drawing;
using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer.Drills;

public sealed class ArenaVisuals
{
    const int RingSegments = 48;
    const int Posts = 24;
    const float PostHeight = 90f;
    const float InnerGap = 18f;
    const float Lift = 10f;
    const float ProbeUp = 90f;
    const float ProbeDown = 200f;

    static readonly Color RingColor = Color.FromArgb(255, 0, 225, 200);
    static readonly Color InnerColor = Color.FromArgb(170, 0, 170, 230);

    readonly List<CBeam> _beams = new();

    public int Count => _beams.Count;

    public void Create(AimLocation location)
    {
        Remove();
        _beams.AddRange(CBeam.CreatePolyline(Ring(location, location.Radius, RingSegments), 7f, RingColor, true));
        _beams.AddRange(CBeam.CreatePolyline(Ring(location, location.Radius - InnerGap, RingSegments), 3f, InnerColor, true));

        foreach (var foot in Ring(location, location.Radius, Posts))
        {
            var post = CBeam.Create(foot, foot + new Vector3(0f, 0f, PostHeight), 5f, RingColor);
            if (post != null) _beams.Add(post);
        }
    }

    public void Remove()
    {
        if (_beams.Count > 0) CBeam.RemoveAll(_beams);
    }

    static List<Vector3> Ring(AimLocation location, float radius, int count)
    {
        var points = new List<Vector3>(count);
        for (var i = 0; i < count; i++)
        {
            var angle = MathF.Tau * i / count;
            var x = location.Center.X + MathF.Cos(angle) * radius;
            var y = location.Center.Y + MathF.Sin(angle) * radius;
            points.Add(new Vector3(x, y, GroundZ(location, x, y) + Lift));
        }
        return points;
    }

    static float GroundZ(AimLocation location, float x, float y)
    {
        var start = new Vector3(x, y, location.Center.Z + ProbeUp);
        var end = new Vector3(x, y, location.Center.Z - ProbeDown);
        var trace = CGameTrace.Create();
        Trace.SimpleTrace(start, end, RayType_t.Line, RnQueryObjectSet.Static, InteractionLayer.Solid, InteractionLayer.Trigger, InteractionLayer.None, CollisionGroup.Default, ref trace, null);
        if (trace.StartInSolid || trace.Fraction >= 1f) return location.Center.Z;
        return start.Z - (ProbeUp + ProbeDown) * trace.Fraction;
    }
}
