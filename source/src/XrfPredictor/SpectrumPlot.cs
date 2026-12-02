using System.Drawing.Drawing2D;
using System.Globalization;

namespace XrfPredictor;

internal sealed class SpectrumPlot : UserControl
{
    private float[]? counts;
    private double[]? energy;
    private RectangleF plotArea;
    private double top;
    private readonly Label countTitle = AxisLabel("Counts");
    private readonly Label energyTitle = AxisLabel("Energy (keV)");
    private readonly Label emptyText = AxisLabel("Select a result to view its spectrum.");
    private readonly Label[] yLabels = Enumerable.Range(0, 5).Select(_ => AxisLabel("")).ToArray();
    private readonly Label[] xLabels = new[] { "0.8", "5", "10", "15" }.Select(AxisLabel).ToArray();
    private readonly double[] xTicks = [0.8, 5, 10, 15];
    private bool ready;

    public SpectrumPlot()
    {
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        BackColor = Color.White;
        SetStyle(ControlStyles.ResizeRedraw, true);
        AccessibleName = "Selected spectrum";
        Controls.AddRange([countTitle, energyTitle, emptyText, .. yLabels, .. xLabels]);
        ready = true;
        UpdateLabels();
        LayoutAxes();
    }

    private static Label AxisLabel(string text) => new()
    {
        Text = text, AutoSize = true, Margin = Padding.Empty, Padding = Padding.Empty,
        UseCompatibleTextRendering = false, ForeColor = Color.FromArgb(71, 85, 105), BackColor = Color.White
    };

    public void ShowSpectrum(double[]? axis, float[]? values)
    {
        energy = axis; counts = values;
        UpdateLabels();
        LayoutAxes(); Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    { base.OnFontChanged(e); if (ready) { LayoutAxes(); Invalidate(); } }

    protected override void OnSizeChanged(EventArgs e)
    { base.OnSizeChanged(e); if (ready) LayoutAxes(); }

    private void UpdateLabels()
    {
        bool hasData = counts != null && energy != null;
        countTitle.Text = hasData ? "Counts" : "";
        energyTitle.Text = hasData ? "Energy (keV)" : "";
        emptyText.Text = hasData ? "" : "Select a result to view its spectrum.";
        if (hasData)
        {
            double max = counts!.Max();
            double step = Math.Pow(10, Math.Floor(Math.Log10(max)) - 1);
            top = Math.Ceiling(max / step) * step;
        }
        for (int i = 0; i < yLabels.Length; i++)
            yLabels[i].Text = hasData ? (top * i / 4).ToString(top >= 10 ? "N0" : "0.0", CultureInfo.InvariantCulture) : "";
        for (int i = 0; i < xLabels.Length; i++)
            xLabels[i].Text = hasData ? xTicks[i].ToString("0.#", CultureInfo.InvariantCulture) : "";
    }

    private void LayoutAxes()
    {
        if (!ready) return;
        int Px(int value) => (int)Math.Ceiling(value * DeviceDpi / 96f);
        emptyText.Location = new Point(Math.Max(0, (Width - emptyText.Width) / 2), Math.Max(0, (Height - emptyText.Height) / 2));
        if (counts == null || energy == null) return;

        int left = yLabels.Max(l => l.Width) + Px(14);
        int right = xLabels[^1].Width / 2 + Px(14);
        int chartTop = countTitle.Height + Px(24);
        int bottom = energyTitle.Height + xLabels.Max(l => l.Height) + Px(28);
        plotArea = new RectangleF(left, chartTop, Math.Max(1, Width - left - right), Math.Max(1, Height - chartTop - bottom));
        countTitle.Location = new Point(left, Px(6));
        energyTitle.Location = new Point(left + ((int)plotArea.Width - energyTitle.Width) / 2, Height - energyTitle.Height - Px(6));
        for (int i = 0; i < yLabels.Length; i++)
            yLabels[i].Location = new Point(left - yLabels[i].Width - Px(10),
                (int)Math.Round(plotArea.Bottom - plotArea.Height * i / 4) - yLabels[i].Height / 2);
        for (int i = 0; i < xLabels.Length; i++)
        {
            int x = (int)Math.Round(plotArea.Left + (xTicks[i] - 0.8) / 14.2 * plotArea.Width);
            xLabels[i].Location = new Point(x - xLabels[i].Width / 2, (int)plotArea.Bottom + Px(8));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (counts == null || energy == null || plotArea.Width < 2 || plotArea.Height < 2) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float dpi = DeviceDpi / 96f;
        using var grid = new Pen(Color.FromArgb(230, 236, 242), dpi);
        for (int i = 0; i <= 4; i++)
        {
            float y = plotArea.Bottom - plotArea.Height * i / 4;
            g.DrawLine(grid, plotArea.Left, y, plotArea.Right, y);
        }
        var points = counts.Select((v, i) => new PointF(
            plotArea.Left + (float)((energy[i] - 0.8) / 14.2) * plotArea.Width,
            plotArea.Bottom - (float)(v / top) * plotArea.Height)).ToArray();
        using var shade = new GraphicsPath();
        shade.AddLine(points[0].X, plotArea.Bottom, points[0].X, points[0].Y);
        shade.AddLines(points);
        shade.AddLine(points[^1].X, points[^1].Y, points[^1].X, plotArea.Bottom);
        shade.CloseFigure();
        using var fill = new SolidBrush(Color.FromArgb(16, 13, 148, 136));
        g.FillPath(fill, shade);
        using var line = new Pen(Color.FromArgb(13, 148, 136), 1.5f * dpi);
        g.DrawLines(line, points);
    }
}
