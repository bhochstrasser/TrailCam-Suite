using System.IO;
using System.Windows;
using TrailCam.Shared.Editor;
using TrailCam.UI;

namespace TrailCamEditor;

public partial class MainWindow
{
    private SourceHistory sourceHistory=new();
    private string[] HistoryDataRoots()
    {
        // Earlier history is copied only when the per-user migration is accepted.
        return [EditorDataRoot];
    }
    private bool IsHistorical(string path)=>sourceFingerprints.TryGetValue(path,out var f)&&sourceHistory.Matches(path,f);
    private void ApplySourceHistory(SourceHistory index)
    {
        sourceHistory=index;
        foreach(var row in recordings)row.Historical=IsHistorical(row.FullPath);
        RefreshReviewSummary();
    }
    private void ReloadSourceHistory()=>ApplySourceHistory(SourceHistory.Load(HistoryDataRoots()));
    private async Task RefreshSourceHistoryAsync()
    {
        var roots=HistoryDataRoots();
        ApplySourceHistory(await Task.Run(()=>SourceHistory.Load(roots)));
    }
    private bool ConfirmHistoricalSelection(IReadOnlyDictionary<string,SourceFingerprint> captured)
    {
        var matches=captured.Where(p=>sourceHistory.Matches(p.Key,p.Value)).Select(p=>Path.GetFileName(p.Key)).ToArray();
        if(matches.Length==0&&sourceHistory.Skipped==0)return true;
        string detail=$"{matches.Length:N0} selected recording(s) match previously compiled or exported sources, including exclusions.";
        if(matches.Length>0)detail+="\n"+string.Join("\n",matches.Take(6));
        detail+="\n\nMatches use filename, size and last-write timestamp (not a content hash). You may edit these again; no recordings are skipped.";
        if(sourceHistory.Skipped>0)detail+=$"\n{sourceHistory.Skipped:N0} history record(s) could not be read; matches may be incomplete.";
        return ThemedDialog.Show(this,detail+"\n\nContinue with this selection?","Editing history",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
}
