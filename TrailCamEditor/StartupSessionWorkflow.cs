namespace TrailCamEditor;

public partial class MainWindow
{
    // Use the same loader, validation, relinking and unsaved-change protection
    // as File > Open Session. Never bypass recovery or load an unverified file.
    internal void OpenStartupSession(string path)
    {
        OpenSession(path);
    }
}
