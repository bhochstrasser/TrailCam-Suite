using System.Windows;

namespace TrailCamOrganizer;

public partial class ComparisonWindow : Window
{
    public ComparisonWindow(string report)
    {
        InitializeComponent();
        ReportText.Text = report;
    }
    private void Copy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(ReportText.Text); Status.Text = "Report copied."; }
        catch (System.Runtime.InteropServices.ExternalException) { Status.Text = "Clipboard unavailable. Select text and press Ctrl+C."; }
    }
}
