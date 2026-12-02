namespace XrfPredictor;

internal sealed class MainForm : Form
{
    private readonly ModelCatalog catalog;
    private readonly List<string> files = new();
    private readonly List<Prediction> results = new();
    private readonly ListBox fileList = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };
    private readonly DataGridView table = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
        AllowUserToDeleteRows = false, RowHeadersVisible = false, MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = Color.White, BorderStyle = BorderStyle.None };
    private readonly SpectrumPlot plot = new() { Dock = DockStyle.Fill };
    private readonly Button add = Button("Add files…");
    private readonly Button clear = Button("Clear");
    private readonly Button template = Button("Save template");
    private readonly Button run = Button("Predict", true);
    private readonly Button export = Button("Export results");
    private readonly Label status = Label("Add spectra to get started.", 10);
    private readonly Label value = Label("—", 24);
    private readonly ProgressBar progress = new() { Dock = DockStyle.Bottom, Height = 5 };
    private CancellationTokenSource? cancellation;
    private bool busy;

    private readonly Panel sourcePanel = new() { BackColor = Color.White };
    private readonly Panel resultPanel = new() { BackColor = Color.White };
    private readonly Label title = Label("Ash Content Prediction", 16, FontStyle.Bold);
    private readonly Label spectraTitle = Label("Spectra", 11, FontStyle.Bold);
    private readonly Label spectraHint = Label("CSV or TSV files", 10);
    private readonly Label resultTitle = Label("Predicted ash content", 11, FontStyle.Bold);
    private bool layoutReady;
    private bool layingOut;

    public MainForm(ModelCatalog catalog)
    {
        SuspendLayout();
        this.catalog = catalog;
        Text = "Ash Content Prediction";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(241, 245, 249);
        ClientSize = new Size(1080, 720); MinimumSize = new Size(900, 620);
        StartPosition = FormStartPosition.CenterScreen;
        sourcePanel.Controls.AddRange([spectraTitle, spectraHint, add, clear, fileList, template]);
        resultPanel.Controls.AddRange([resultTitle, value, run, export, table, plot]);
        Controls.AddRange([title, sourcePanel, resultPanel, status, progress]);
        fileList.Dock = table.Dock = plot.Dock = progress.Dock = DockStyle.None;
        spectraHint.ForeColor = Color.FromArgb(100, 116, 139);
        fileList.BorderStyle = BorderStyle.None;
        fileList.ForeColor = Color.FromArgb(51, 65, 85);
        value.ForeColor = Color.FromArgb(13, 148, 136);
        status.AutoSize = false; status.AutoEllipsis = true;
        foreach (var item in new[] { ("file", "File"), ("id", "Sample"), ("ad", "Ash (%)") }) table.Columns.Add(item.Item1, item.Item2);
        table.RowTemplate.Height = 36;
        table.GridColor = Color.FromArgb(235, 240, 245);
        table.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        table.ColumnHeadersDefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
        table.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 4, 8, 4);
        table.DefaultCellStyle.Padding = new Padding(8, 4, 8, 4);
        table.DefaultCellStyle.ForeColor = Color.FromArgb(51, 65, 85);
        table.Columns["ad"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        table.Columns["ad"].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        table.EnableHeadersVisualStyles = false;
        table.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        table.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
        table.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        table.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(241, 245, 249);
        table.ColumnHeadersDefaultCellStyle.SelectionBackColor = table.ColumnHeadersDefaultCellStyle.BackColor;
        table.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.FromArgb(51, 65, 85);
        table.DefaultCellStyle.SelectionBackColor = Color.FromArgb(204, 251, 241);
        table.DefaultCellStyle.SelectionForeColor = Color.FromArgb(15, 23, 42);
        table.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        table.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
        table.SelectionChanged += (_, _) => { if (table.CurrentRow?.Tag is Prediction p) { value.Text = $"{p.Ad:F2}%"; plot.ShowSpectrum(catalog.Energy, p.Spectrum.Raw); } };
        run.Enabled = false; export.Enabled = false;
        add.Click += (_, _) => { using var dialog = new OpenFileDialog { Filter = "Spectra (*.csv;*.tsv)|*.csv;*.tsv", Multiselect = true }; if (dialog.ShowDialog(this) == DialogResult.OK) AddFiles(dialog.FileNames); };
        clear.Click += (_, _) => { files.Clear(); RefreshFiles(); };
        template.Click += (_, _) => { using var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "spectrum_template.csv" }; if (dialog.ShowDialog(this) == DialogResult.OK) { try { SpectraCsv.WriteTemplate(dialog.FileName, catalog, false); status.Text = "Template saved."; } catch (Exception ex) { MessageBox.Show(this, ex.Message); } } };
        run.Click += async (_, _) => await PredictAsync();
        export.Click += (_, _) => { using var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = "predictions.csv" }; if (dialog.ShowDialog(this) == DialogResult.OK) { try { PredictionEngine.Export(dialog.FileName, results); status.Text = "Results exported."; } catch (Exception ex) { MessageBox.Show(this, ex.Message); } } };
        AllowDrop = true;
        DragEnter += (_, e) => { if (!busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy; };
        DragDrop += (_, e) => { if (!busy && e.Data?.GetData(DataFormats.FileDrop) is string[] paths) AddFiles(paths); };
        FormClosing += (_, e) => { if (busy) { e.Cancel = true; cancellation?.Cancel(); status.Text = "Stopping…"; } };
        layoutReady = true;
        ResumeLayout(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!layoutReady || layingOut) return;
        layingOut = true;
        try
        {
            int Px(int value) => (int)Math.Ceiling(value * DeviceDpi / 96f);
            int margin = Px(20), gap = Px(12), pad = Px(16);
            int textHeight = spectraHint.PreferredSize.Height;
            int buttonHeight = Math.Max(Px(34), textHeight + Px(12));
            int ButtonWidth(Button b) => TextRenderer.MeasureText(b.Text, b.Font, Size.Empty, TextFormatFlags.SingleLine).Width + Px(16);
            title.Location = new Point(margin, Px(16));
            int bodyTop = title.Bottom + Px(20);
            int statusHeight = textHeight + Px(8);
            progress.SetBounds(margin, ClientSize.Height - Px(12), Math.Max(1,ClientSize.Width-2*margin), Px(3));
            status.SetBounds(margin, progress.Top - statusHeight - Px(5), progress.Width, statusHeight);
            int bodyHeight = Math.Max(1, status.Top - gap - bodyTop);
            int bodyWidth = Math.Max(1, ClientSize.Width - 2 * margin);
            int leftWidth = Math.Max(Px(200), (int)(bodyWidth * 0.28));
            sourcePanel.SetBounds(margin, bodyTop, leftWidth, bodyHeight);
            resultPanel.SetBounds(sourcePanel.Right + gap, bodyTop, Math.Max(1, bodyWidth-leftWidth-gap), bodyHeight);
            int inner = Math.Max(1, sourcePanel.Width - 2*pad);
            spectraTitle.Location = new Point(pad,pad);
            spectraHint.Location = new Point(pad,spectraTitle.Bottom+Px(4));
            int buttonY = spectraHint.Bottom+Px(14);
            int addWidth = ButtonWidth(add), clearWidth=ButtonWidth(clear);
            if (addWidth+gap+clearWidth <= inner)
            {
                add.SetBounds(pad,buttonY,addWidth,buttonHeight);
                clear.SetBounds(add.Right+gap,buttonY,clearWidth,buttonHeight);
            }
            else
            {
                add.SetBounds(pad,buttonY,inner,buttonHeight);
                clear.SetBounds(pad,add.Bottom+Px(6),inner,buttonHeight);
            }
            template.SetBounds(pad,sourcePanel.Height-pad-buttonHeight,inner,buttonHeight);
            int listTop=Math.Max(add.Bottom,clear.Bottom)+Px(14);
            fileList.SetBounds(pad,listTop,inner,Math.Max(1,template.Top-Px(14)-listTop));
            resultTitle.Location=new Point(pad,pad);
            value.Location=new Point(pad,resultTitle.Bottom+Px(8));
            int actionY=value.Bottom+Px(12);
            run.SetBounds(pad,actionY,ButtonWidth(run),buttonHeight);
            export.SetBounds(run.Right+gap,actionY,ButtonWidth(export),buttonHeight);
            int tableTop=run.Bottom+Px(14);
            int available=Math.Max(1,resultPanel.Height-pad-tableTop);
            int chartHeight=Math.Min(Px(240),Math.Max(4*textHeight+Px(60),(int)(available*0.55)));
            int tableHeight=Math.Max(1,available-chartHeight-gap);
            table.SetBounds(pad,tableTop,Math.Max(1,resultPanel.Width-2*pad),tableHeight);
            plot.SetBounds(pad,table.Bottom+gap,table.Width,chartHeight);
        }
        finally { layingOut=false; }
    }

    private void AddFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
            if (File.Exists(path) && !files.Contains(path, StringComparer.OrdinalIgnoreCase)) files.Add(path);
        RefreshFiles();
    }

    private void RefreshFiles()
    {
        fileList.Items.Clear(); fileList.Items.AddRange(files.Select(x => (object)Path.GetFileName(x)).ToArray());
        ResetResults(); run.Enabled = files.Count > 0; status.Text = files.Count == 0 ? "Add spectra to get started." : $"{files.Count} file(s) added. Ready to predict.";
    }

    private void ResetResults()
    { results.Clear(); table.Rows.Clear(); value.Text = "—"; plot.ShowSpectrum(null, null); export.Enabled = false; progress.Value = 0; }

    private async Task PredictAsync()
    {
        if (busy) return;
        ResetResults(); busy = true; add.Enabled = clear.Enabled = template.Enabled = run.Enabled = false;
        cancellation = new CancellationTokenSource(); var token = cancellation.Token;
        var reporter = new Progress<(int Percent, string Message)>(x => { progress.Value = x.Percent; status.Text = x.Message; });
        try
        {
            status.Text = "Reading spectra…";
            var paths = files.ToArray();
            var predictions = await Task.Run(() => {
                var spectra = new List<Spectrum>();
                foreach (var path in paths) spectra.AddRange(SpectraCsv.Read(path, catalog, token));
                return new PredictionEngine(catalog).Predict(spectra, reporter, token);
            }, token);
            token.ThrowIfCancellationRequested(); results.AddRange(predictions);
            foreach (var p in results)
            {
                int i = table.Rows.Add(Path.GetFileName(p.Spectrum.Source), p.Spectrum.SampleId, p.Ad.ToString("F3"));
                table.Rows[i].Tag = p;
            }
            if (table.Rows.Count > 0) { table.ClearSelection(); table.CurrentCell = table.Rows[0].Cells[0]; table.Rows[0].Selected = true; value.Text = $"{results[0].Ad:F2}%"; plot.ShowSpectrum(catalog.Energy, results[0].Spectrum.Raw); }
            status.Text = $"{results.Count} prediction(s). Select a row to view its spectrum.";
        }
        catch (OperationCanceledException) { ResetResults(); status.Text = "Stopped."; }
        catch (Exception ex) { ResetResults(); status.Text = "Check the selected file."; MessageBox.Show(this, ex.Message, "Unable to predict", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { busy = false; cancellation.Dispose(); cancellation = null; add.Enabled = clear.Enabled = template.Enabled = true; run.Enabled = files.Count > 0; export.Enabled = results.Count > 0; }
    }

    private static Label Label(string text, float size, FontStyle style = FontStyle.Regular) => new() { Text = text, AutoSize = true, Margin = Padding.Empty, UseCompatibleTextRendering = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(51,65,85), Font = new Font("Segoe UI", size, style) };
    private static Button Button(string text, bool primary = false) => new()
    {
        Text = text, AutoSize = false, FlatStyle = FlatStyle.Flat,
        FlatAppearance = { BorderColor = Color.FromArgb(215,224,233), MouseOverBackColor = primary ? Color.FromArgb(15,130,120) : Color.FromArgb(241,245,249) },
        BackColor = primary ? Color.FromArgb(13,148,136) : Color.White,
        ForeColor = primary ? Color.White : Color.FromArgb(51,65,85)
    };
}
