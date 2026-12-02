using System.Globalization;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace XrfPredictor;

public sealed record Spectrum(string Source, string SampleId, float[] Raw);

public static class SpectraCsv
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] EnergyHeaders = ["energy_kev", "energy", "能量", "能量(kev)"];

    public static List<Spectrum> Read(string path, ModelCatalog catalog, CancellationToken token = default)
    {
        try
        {
            using var probe = new StreamReader(path, new UTF8Encoding(false, true), true);
            string first = probe.ReadLine() ?? throw new InvalidDataException("The file is empty.");
            string delimiter = first.Contains('\t') && !first.Contains(',') ? "\t" : ",";
            using var parser = new TextFieldParser(path, new UTF8Encoding(false, true), true);
            parser.SetDelimiters(delimiter);
            parser.HasFieldsEnclosedInQuotes = true;
            parser.TrimWhiteSpace = true;
            var header = parser.ReadFields() ?? throw new InvalidDataException("The header row is missing.");
            if (header.Length < 2) throw new InvalidDataException("Use a CSV with energy headers and spectrum values.");
            var rows = EnergyHeaders.Contains(header[0].ToLowerInvariant())
                ? ReadVertical(parser, header, path, catalog, token)
                : ReadWide(parser, header, path, catalog, token);
            if (rows.Count == 0) throw new InvalidDataException("No spectra found.");
            foreach (var row in rows) Validate(row.Raw, row.SampleId);
            return rows;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or MalformedLineException or DecoderFallbackException or FormatException)
        { throw new InvalidDataException($"{Path.GetFileName(path)}: {ex.Message}", ex); }
    }

    private static List<Spectrum> ReadWide(TextFieldParser parser, string[] header, string path,
        ModelCatalog catalog, CancellationToken token)
    {
        int[] columns = Enumerable.Repeat(-1, catalog.Energy.Length).ToArray();
        var energies = new HashSet<double>();
        for (int col = 0; col < header.Length; col++)
        {
            if (!double.TryParse(header[col], NumberStyles.Float, Inv, out double e) || !double.IsFinite(e) || e < 0 || e > 50) continue;
            if (!energies.Add(e)) throw new InvalidDataException($"Duplicate energy header: {e} keV.");
            int index = catalog.Match(e);
            if (index < 0) continue;
            if (columns[index] >= 0) throw new InvalidDataException($"Duplicate energy channel: {e} keV.");
            columns[index] = col;
        }
        CheckCoverage(columns, catalog);
        int id = Array.FindIndex(header, x => x.Equals("SampleID", StringComparison.OrdinalIgnoreCase)
            || x.Equals("sample_id", StringComparison.OrdinalIgnoreCase) || x == "样品编号");
        var result = new List<Spectrum>();
        while (!parser.EndOfData)
        {
            token.ThrowIfCancellationRequested();
            long line = parser.LineNumber;
            var fields = parser.ReadFields()!;
            if (fields.Length != header.Length) throw new InvalidDataException($"Row {line}: expected {header.Length} columns, found {fields.Length}.");
            var raw = columns.Select(col => Count(fields[col], line, header[col])).ToArray();
            string sample = id >= 0 ? fields[id].Trim() : $"Sample {result.Count + 1}";
            if (sample.Length == 0) throw new InvalidDataException($"Row {line}: sample name is empty.");
            result.Add(new Spectrum(path, sample, raw));
        }
        return result;
    }

    private static List<Spectrum> ReadVertical(TextFieldParser parser, string[] header, string path,
        ModelCatalog catalog, CancellationToken token)
    {
        if (header.Skip(1).Any(string.IsNullOrWhiteSpace) || header.Skip(1).Distinct().Count() != header.Length - 1)
            throw new InvalidDataException("Use a different name for each spectrum column.");
        float[][] spectra = header.Skip(1).Select(_ => new float[catalog.Energy.Length]).ToArray();
        int[] seen = Enumerable.Repeat(-1, catalog.Energy.Length).ToArray();
        var energies = new HashSet<double>();
        while (!parser.EndOfData)
        {
            token.ThrowIfCancellationRequested();
            long line = parser.LineNumber;
            var fields = parser.ReadFields()!;
            if (fields.Length != header.Length) throw new InvalidDataException($"Row {line}: the column count does not match the header.");
            if (!double.TryParse(fields[0], NumberStyles.Float, Inv, out double e) || !double.IsFinite(e))
                throw new InvalidDataException($"Row {line}: enter a numeric energy value.");
            if (!energies.Add(e)) throw new InvalidDataException($"Row {line}: duplicate energy {e} keV.");
            int index = catalog.Match(e);
            if (index < 0)
            {
                if (e >= 0.8 && e < 15) throw new InvalidDataException($"Row {line}: energy {e} keV does not match the template.");
                continue;
            }
            if (seen[index] >= 0) throw new InvalidDataException($"Row {line}: duplicate energy channel.");
            seen[index] = 1;
            for (int col = 1; col < header.Length; col++) spectra[col - 1][index] = Count(fields[col], line, header[col]);
        }
        CheckCoverage(seen, catalog);
        return spectra.Select((raw, i) => new Spectrum(path, header[i + 1], raw)).ToList();
    }

    private static void CheckCoverage(int[] indices, ModelCatalog catalog)
    {
        int missing = Array.FindIndex(indices, i => i < 0);
        if (missing >= 0) throw new InvalidDataException($"Missing energy channel: {catalog.Energy[missing]:F5} keV.");
    }

    private static float Count(string text, long line, string column)
    {
        if (!float.TryParse(text, NumberStyles.Float, Inv, out float value) || !float.IsFinite(value) || value < 0)
            throw new InvalidDataException($"Row {line}, column {column}: enter a non-negative numeric count.");
        return value;
    }

    public static void Validate(float[] raw, string sample)
    {
        if (raw.Length != 710 || raw.Any(x => !float.IsFinite(x) || x < 0))
            throw new InvalidDataException($"{sample}: check the spectrum values.");
        double mean = raw.Average(x => (double)x);
        double sd = Math.Sqrt(raw.Average(x => Math.Pow(x - mean, 2)));
        if (sd < 1e-8) throw new InvalidDataException($"{sample}: the spectrum is empty or constant.");
    }

    public static string Cell(string text)
    {
        // Prevent filenames / sample IDs being interpreted as spreadsheet formulas.
        if (text.TrimStart().StartsWithAny('=', '+', '-', '@') || text.StartsWith('\t') || text.StartsWith('\r')) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private static bool StartsWithAny(this string text, params char[] values) => text.Length > 0 && values.Contains(text[0]);

    public static void WriteTemplate(string path, ModelCatalog catalog, bool vertical)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        if (vertical)
        {
            writer.WriteLine("Energy_keV,Sample_1");
            foreach (double e in catalog.Energy) writer.WriteLine($"{e.ToString("F5", Inv)},");
        }
        else
        {
            writer.WriteLine("SampleID," + string.Join(",", catalog.Energy.Select(e => e.ToString("F5", Inv))));
            writer.WriteLine("Sample_1," + new string(',', catalog.Energy.Length - 1));
        }
    }
}
