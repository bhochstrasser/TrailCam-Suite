using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TrailCam.Shared.Editor;

namespace TrailCamEditor;

public partial class MainWindow
{
    private async void CompileHistoryClick(object sender,RoutedEventArgs e)
    {
        if(queueBusy)return;
        queueBusy=true;RefreshControls();
        try
        {
            var roots=HistoryDataRoots().Select(p=>Path.Combine(p,"CompileLogs")).ToArray();
            var (rows,skipped)=await Task.Run(()=>CompilationHistory.Load(roots));
            var groups=CompilationHistory.Group(rows);
            var w=SessionDialog("Compilation history",1080);
            w.SizeToContent=SizeToContent.Manual;w.Height=650;w.MinWidth=680;w.MinHeight=400;w.ResizeMode=ResizeMode.CanResize;
            w.MaxWidth=Math.Max(680,SystemParameters.WorkArea.Width-40);
            w.MaxHeight=Math.Max(400,SystemParameters.WorkArea.Height-40);
            var root=new DockPanel{Margin=new Thickness(16)};w.Content=root;
            var top=new StackPanel{Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
            var scopeRow=new DockPanel{Margin=new Thickness(0,0,0,6)};
            var navigate=new Button{Content="View attempts...",MinWidth=140,Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Top};
            DockPanel.SetDock(navigate,Dock.Right);scopeRow.Children.Add(navigate);
            var filter=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            var all=new RadioButton{Content="All sessions",GroupName="HistoryScope",Margin=new Thickness(0,0,18,0),VerticalAlignment=VerticalAlignment.Center};
            var current=new RadioButton{Content="Current session",GroupName="HistoryScope",IsEnabled=sessionPath is not null,Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center};
            var path=new TextBlock{Text=sessionPath??"",VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,MaxWidth=Math.Max(170,w.Width-460)};
            all.SetResourceReference(Control.ForegroundProperty,"TextBrush");current.SetResourceReference(Control.ForegroundProperty,"TextBrush");
            filter.Children.Add(all);filter.Children.Add(current);filter.Children.Add(path);scopeRow.Children.Add(filter);top.Children.Add(scopeRow);
            w.SizeChanged+=(_,_)=>path.MaxWidth=Math.Max(170,w.ActualWidth-460);
            var count=new TextBlock{TextWrapping=TextWrapping.Wrap};count.SetResourceReference(StyleProperty,"MutedText");top.Children.Add(count);
            var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
            DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
            var detail=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=170,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(8)};
            detail.SetResourceReference(Control.BackgroundProperty,"WindowBrush");detail.SetResourceReference(Control.ForegroundProperty,"TextBrush");
            detail.SetResourceReference(Control.BorderBrushProperty,"BorderBrush");DockPanel.SetDock(detail,Dock.Bottom);root.Children.Add(detail);
            var list=new ListBox{SelectionMode=SelectionMode.Single,Margin=new Thickness(0,0,0,8),FontSize=13};
            list.SetResourceReference(Control.BackgroundProperty,"SurfaceBrush");list.SetResourceReference(Control.ForegroundProperty,"TextBrush");list.SetResourceReference(Control.BorderBrushProperty,"BorderBrush");
            list.ItemContainerStyle=(Style)FindResource("QueueItem");list.DisplayMemberPath="Line";list.FontFamily=new FontFamily("Consolas");
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
            var header=new TextBlock{FontSize=13,FontFamily=new FontFamily("Consolas"),Margin=new Thickness(6,0,0,4)};
            DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);root.Children.Add(list);
            CompilationSessionGroup? drilled=null,returnGroup=null;
            bool switching=false;
            bool GroupView()=>all.IsChecked==true&&drilled is null;
            Button Add(string label,Action action)
            {
                var b=new Button{Content=label,Margin=new Thickness(4,0,0,4)};
                b.Click+=(_,_)=>action();actions.Children.Add(b);return b;
            }
            CompilationAttempt? Selected()=>list.SelectedItem as CompilationAttempt;
            void ShowSelected()
            {
                if(Selected() is { } r)ShowCompileReport(r.Summary,r.Status=="SUCCESS"?r.Output:null,r.Directory,owner:w);
            }
            var logs=Add("Open log folder",()=>{if(Selected() is { } r)OpenPath(r.Directory);});
            var summary=Add("View summary",ShowSelected);
            var folder=Add("Open output folder",()=>{if(Selected() is { } r&&Path.IsPathFullyQualified(r.Output)&&Path.GetDirectoryName(r.Output) is { } d&&Directory.Exists(d))OpenPath(d);});
            var play=Add("Play video",()=>{if(Selected() is {Status:"SUCCESS"} r&&Path.IsPathFullyQualified(r.Output)&&File.Exists(r.Output))OpenPath(r.Output);});
            var snapshot=Add("Open snapshot folder",()=>{if(Selected()?.Snapshot is { } p&&Path.IsPathFullyQualified(p)&&File.Exists(p))OpenPath(Path.GetDirectoryName(p)!);});
            Add("Close",()=>w.Close());
            string GroupDetails(CompilationSessionGroup g)
            {
                var last=g.LastSuccessful;
                return $"Session: {g.Session}\nAttempts: {g.Rows.Length:N0} · Successful: {g.Successes:N0} · Canceled: {g.Canceled:N0} · Failed: {g.Failed:N0} · Other: {g.Other:N0}\n"+
                    $"Latest attempt: {g.Latest.Started} · {g.Latest.Status}\nLast successful: {(last is null?"None":last.Started+" · "+last.Output)}";
            }
            void UpdateSelection()
            {
                if(switching)return;
                var g=list.SelectedItem as CompilationSessionGroup;
                var r=Selected();
                detail.Text=g is not null?GroupDetails(g)+"\n\nDouble-click the session or choose View attempts to inspect individual attempts.":
                    r is not null?$"Session: {r.Session}\nLog: {r.Directory}\nOutput: {r.Output}\nEncoder: {r.Encoder} · Bitrate: {r.Rate} · Decode: {r.Decode} · Workers: {r.Workers}\nElapsed: {r.Elapsed} · Size: {r.Size}\n\n{r.Summary}":"";
                detail.ScrollToHome();
                navigate.Content=drilled is null?"View attempts...":"Back to all sessions";
                navigate.IsEnabled=all.IsChecked==true&&(drilled is not null||g is not null);
                logs.IsEnabled=summary.IsEnabled=r is not null;
                bool full=r is not null&&Path.IsPathFullyQualified(r.Output);
                folder.IsEnabled=full&&Directory.Exists(Path.GetDirectoryName(r!.Output));
                play.IsEnabled=full&&r!.Status=="SUCCESS"&&File.Exists(r.Output);
                snapshot.IsEnabled=r?.Snapshot is { } p&&Path.IsPathFullyQualified(p)&&File.Exists(p);
            }
            void Apply(bool restore=false)
            {
                switching=true;
                try
                {
                    if(GroupView())
                    {
                        header.Text=CompilationSessionGroup.Header;
                        list.ItemsSource=groups;
                        list.SelectedItem=restore?returnGroup:null;
                        if(list.SelectedIndex<0&&groups.Length>0)list.SelectedIndex=0;
                        int unlinked=groups.Count(g=>!g.Latest.NamedSession);
                        count.Text=$"All sessions: {groups.Length-unlinked:N0} named session(s) · {rows.Length:N0} attempts"+(unlinked>0?$" · {unlinked:N0} unlinked":"");
                    }
                    else
                    {
                        header.Text=CompilationAttempt.Header;
                        var visible=drilled?.Rows??rows.Where(r=>ReviewQueue.Paths.Equals(r.Session,sessionPath)).ToArray();
                        list.ItemsSource=visible;list.SelectedIndex=visible.Length==0?-1:0;
                        count.Text=$"Compilation attempts: {(drilled?.SessionName??Path.GetFileName(sessionPath)??"(untitled)")} · {visible.Length:N0} attempts";
                    }
                    if(skipped>0)count.Text+=$" · {skipped:N0} unreadable log folder(s)";
                    if(list.SelectedItem is { } selected)list.ScrollIntoView(selected);
                }
                finally{switching=false;}
                UpdateSelection();
            }
            void Navigate()
            {
                if(all.IsChecked!=true)return;
                if(drilled is not null){drilled=null;Apply(restore:true);}
                else if(list.SelectedItem is CompilationSessionGroup selected)
                {returnGroup=selected;drilled=selected;Apply();}
            }
            void ScopeChanged()
            {
                drilled=null;returnGroup=null;Apply();
            }
            all.Checked+=(_,_)=>ScopeChanged();current.Checked+=(_,_)=>ScopeChanged();
            navigate.Click+=(_,_)=>Navigate();list.SelectionChanged+=(_,_)=>UpdateSelection();
            list.MouseDoubleClick+=(_,e)=>
            {
                if(e.OriginalSource is not DependencyObject origin||ItemsControl.ContainerFromElement(list,origin) is not ListBoxItem)return;
                if(GroupView())Navigate();else ShowSelected();
                e.Handled=true;
            };
            list.KeyDown+=(_,e)=>
            {
                if(e.Key!=Key.Enter)return;
                if(GroupView())Navigate();else ShowSelected();
                e.Handled=true;
            };
            if(sessionPath is not null)current.IsChecked=true;else all.IsChecked=true;
            Apply();w.ShowDialog();
        }
        catch(Exception ex){SessionError("Could not read compilation history: "+ex.Message);}
        finally{queueBusy=false;RefreshControls();}
    }
}
