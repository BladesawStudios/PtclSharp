using System.Numerics;
using PtclSharp.Assets;

namespace PtclSharp.Romfs;

/// <summary>Reads the .pmesh cache <see cref="MeshDumpTool"/> writes: an effect file's draw models and volume primitives.</summary>
internal sealed class MeshCache
{
    public Dictionary<ulong, EffectMesh> Meshes { get; } = [];

    public Dictionary<ulong, (Vector3 Position, Vector3 Normal)[]> Primitives { get; } = [];

    public void Read(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (new string(reader.ReadChars(4)) != "PMSH" || reader.ReadUInt32() != 2)
            throw new InvalidDataException("bad mesh cache");
        uint models = reader.ReadUInt32(), primitives = reader.ReadUInt32();
        for (uint m = 0; m < models; m++)
        {
            ulong id = reader.ReadUInt64();
            int vertices = (int)reader.ReadUInt32(), indices = (int)reader.ReadUInt32();
            EffectTopology topology = reader.ReadUInt32() switch { 1 => EffectTopology.TriangleStrip, 2 => EffectTopology.Lines, _ => EffectTopology.Triangles };
            var data = new float[vertices * EffectMesh.FloatsPerVertex];
            for (int i = 0; i < data.Length; i++)
                data[i] = reader.ReadSingle();
            var index = new uint[indices];
            for (int i = 0; i < indices; i++)
                index[i] = reader.ReadUInt32();
            Meshes[id] = new EffectMesh(data, index, topology);
        }
        for (uint p = 0; p < primitives; p++)
        {
            ulong id = reader.ReadUInt64();
            var points = new (Vector3, Vector3)[(int)reader.ReadUInt32()];
            for (int i = 0; i < points.Length; i++)
                points[i] = (Vector(reader), Vector(reader));
            Primitives[id] = points;
        }
    }

    static Vector3 Vector(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
}
