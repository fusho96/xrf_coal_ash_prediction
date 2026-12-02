using System.Globalization;
using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace XrfPredictor;

public sealed record Prediction(Spectrum Spectrum, double Ad);

public sealed class PredictionEngine(ModelCatalog catalog)
{
    public List<Prediction> Predict(IReadOnlyList<Spectrum> spectra,
        IProgress<(int Percent, string Message)>? progress = null, CancellationToken token = default)
    {
        if (spectra.Count == 0) throw new ArgumentException("Add spectra first.");
        foreach (var spectrum in spectra) SpectraCsv.Validate(spectrum.Raw, spectrum.SampleId);
        using var options = new SessionOptions();
        options.IntraOpNumThreads = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2));
        options.InterOpNumThreads = 1;
        using var session = new InferenceSession(catalog.ReadModel("PRNET_REL"), options);
        var result = new List<Prediction>();
        for (int start = 0; start < spectra.Count; start += 16)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(16, spectra.Count - start);
            var buffer = new float[count * 710];
            for (int b = 0; b < count; b++) Array.Copy(spectra[start + b].Raw, 0, buffer, b * 710, 710);
            var tensor = new DenseTensor<float>(buffer, new[] { count, 710 });
            using var output = session.Run(new[] { NamedOnnxValue.CreateFromTensor("raw_spectra", tensor) });
            var values = output.Single().AsTensor<float>();
            for (int b = 0; b < count; b++)
            {
                float ad = values[b, 0];
                if (!float.IsFinite(ad)) throw new InvalidDataException($"No prediction was returned for {spectra[start+b].SampleId}.");
                result.Add(new Prediction(spectra[start+b], ad));
            }
            progress?.Report(((start + count) * 100 / spectra.Count, $"Predicting {start + count} of {spectra.Count} spectra"));
        }
        token.ThrowIfCancellationRequested();
        return result;
    }

    public static void Export(string path, IEnumerable<Prediction> predictions)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine("SourceFile,SampleID,Ash_percent");
        foreach (var p in predictions)
            writer.WriteLine(string.Join(",", SpectraCsv.Cell(p.Spectrum.Source), SpectraCsv.Cell(p.Spectrum.SampleId),
                p.Ad.ToString("F6", CultureInfo.InvariantCulture)));
    }
}
