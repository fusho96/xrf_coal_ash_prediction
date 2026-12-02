# Ash Content Prediction

## [Download the Windows app (.zip)](https://github.com/fusho96/xrf_coal_ash_prediction/raw/refs/heads/main/AshContentPrediction-Windows-x64.zip)

1. Download and extract **AshContentPrediction-Windows-x64.zip**.
2. Open **XrfPredictor.exe**.
3. Click **Add files** to select one or more CSV / TSV spectra files.
4. Click **Predict**, then select a result to view its spectrum.
5. Click **Export results** to save the predictions as CSV.

The ZIP includes one-spectrum and two-spectrum examples. Use **Save template** to create a blank input file.

![Ash Content Prediction](docs/preview.png)

### Source code

The desktop app source and bundled model are in `source/`. To build on a development computer with the .NET 8 SDK, run:

```powershell
powershell -ExecutionPolicy Bypass -File .\source\build.ps1
```
