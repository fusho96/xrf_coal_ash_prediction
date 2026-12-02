namespace XrfPredictor;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) => MessageBox.Show(e.Exception.Message,
            "Unable to complete the action", MessageBoxButtons.OK, MessageBoxIcon.Error);
        try { Application.Run(new MainForm(new ModelCatalog())); }
        catch (Exception e)
        {
            MessageBox.Show("Unable to start the application.\n" + e.Message,
                "Ash Content Prediction", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
