using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace XrfPredictor;

public sealed class ModelCatalog
{
    public double[] Energy { get; }
    public double Tolerance { get; }
    public double TrainingMin { get; }
    public double TrainingMax { get; }
    public string Version { get; }
    private readonly Dictionary<string, (string Resource, string Hash, int Count)> models = new();

    public ModelCatalog()
    {
        using var stream = Open("XrfPredictor.Assets.manifest.json");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        Energy = root.GetProperty("energy").EnumerateArray().Select(x => x.GetDouble()).ToArray();
        Tolerance = root.GetProperty("energy_tolerance_keV").GetDouble();
        TrainingMin = root.GetProperty("training_ad_min").GetDouble();
        TrainingMax = root.GetProperty("training_ad_max").GetDouble();
        Version = root.GetProperty("version").GetString()!;
        foreach (var model in root.GetProperty("models").EnumerateArray())
            models.Add(model.GetProperty("name").GetString()!, (
                model.GetProperty("resource").GetString()!, model.GetProperty("onnx_sha256").GetString()!,
                model.GetProperty("members").GetInt32()));
        if (Energy.Length != 710 || models.Count != 1 || models.Values.Any(m => m.Count != 1))
            throw new InvalidDataException("Unable to load application data.");
    }

    private static Stream Open(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
        ?? throw new InvalidDataException($"Missing application resource: {name}");

    public byte[] ReadModel(string name)
    {
        var model = models[name];
        using var stream = Open(model.Resource);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var bytes = memory.ToArray();
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(model.Hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Unable to load application data.");
        return bytes;
    }

    public int Match(double energy)
    {
        int i = Array.BinarySearch(Energy, energy);
        if (i >= 0) return i;
        i = ~i;
        if (i < Energy.Length && Math.Abs(Energy[i] - energy) <= Tolerance) return i;
        if (i > 0 && Math.Abs(Energy[i - 1] - energy) <= Tolerance) return i - 1;
        return -1;
    }
}
