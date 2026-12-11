using System.Numerics;
using DeadworksManaged.Api;

namespace DeadlockTrainer;

public static class EntityText
{
    public static string Describe(CBaseEntity? entity)
    {
        if (entity == null) return "null";
        return Safe(() => $"{entity.DesignerName}#{entity.EntityIndex}") ?? "invalid";
    }

    public static int IndexOf(CBaseEntity? entity)
    {
        if (entity == null) return -1;
        try
        {
            return entity.EntityIndex;
        }
        catch
        {
            return -1;
        }
    }

    public static T? Safe<T>(Func<T?> read)
    {
        try
        {
            return read();
        }
        catch
        {
            return default;
        }
    }

    public static Vector3 FlatForward(float yawDegrees)
    {
        var yaw = yawDegrees * MathF.PI / 180f;
        return new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
    }
}
