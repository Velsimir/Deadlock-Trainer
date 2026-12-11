using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeadlockTrainer;

public sealed class SavedSpot
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }

    [JsonIgnore]
    public Vector3 Position => new(X, Y, Z);

    public static SavedSpot From(Vector3 position, float yaw)
    {
        return new SavedSpot { X = position.X, Y = position.Y, Z = position.Z, Yaw = yaw };
    }

    public static SavedSpot? Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<SavedSpot>(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this));
    }
}
