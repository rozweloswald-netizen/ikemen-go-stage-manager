using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Runtime.InteropServices;

namespace Stages;

public partial class Manager : Window
{
    public static readonly DependencyProperty CardWidthProperty=DependencyProperty.Register(nameof(CardWidth),typeof(double),typeof(Manager),new PropertyMetadata(320d));
    public static readonly DependencyProperty CardHeightProperty=DependencyProperty.Register(nameof(CardHeight),typeof(double),typeof(Manager),new PropertyMetadata(260d));
    public double CardWidth {get=>(double)GetValue(CardWidthProperty);set=>SetValue(CardWidthProperty,value);}
    public double CardHeight {get=>(double)GetValue(CardHeightProperty);set=>SetValue(CardHeightProperty,value);}
    const string SettingsFile=Stage.Store+"settings.json";
    public class Options
    {
        public int Zoom {get;set;}=1;
        public Dictionary<string,string> Labels {get;set;}=new();
        public string P1 {get;set;}="";
        public string P2 {get;set;}="";
    }
    internal static Options LoadPrefs() => File.Exists(SettingsFile)
        ? JsonSerializer.Deserialize<Options>(File.ReadAllText(SettingsFile)) ?? new() : new();
    Options prefs=new();
    List<Stage> all=[],shown=[],slides=[];
    List<Stage[]> rows=[];
    Roster roster=null!;
    bool ready, updating;
    int cols,index;
    CancellationTokenSource? cancel;
    Stage Current=>slides[index];
    bool Dirty=>all.Any(s=>s.Changed);
    bool Previewing=>Lightbox.Visibility==Visibility.Visible;
    int Pending=>all.Count(s=>s.NeedsCapture);
    readonly DispatcherTimer resizeTimer=new(){Interval=TimeSpan.FromMilliseconds(110)};
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
    static void DarkTitle(Window w){int on=1;DwmSetWindowAttribute(new WindowInteropHelper(w).Handle,20,ref on,4);}

    public Manager()
    {
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-34);Height=Math.Min(Height,SystemParameters.WorkArea.Height-42);
        SourceInitialized+=(_,_)=>DarkTitle(this);
        resizeTimer.Tick+=(_,_)=>{resizeTimer.Stop();LayoutCards(true);};
        Title+="   ·   "+Environment.CurrentDirectory;
        try{prefs=LoadPrefs();}catch(JsonException){Warn("偏好文件损坏，将使用默认显示设置。游戏名单未受影响。");}
        SizeControl.Value=prefs.Zoom;
        Aspect.ItemsSource=new[]{"全部比例","宽屏 16:9","其他比例"};Aspect.SelectedIndex=0;
        Sort.ItemsSource=new[]{"游戏名单顺序","场景名称","作者","文件夹","同源排在一起","最近修改"};Sort.SelectedIndex=0;
        Scan();
        Loaded+=(_,_)=>{LayoutCards(false);Keyboard.ClearFocus();};
    }
    void SavePrefs()
    {
        prefs.Zoom=(int)SizeControl.Value;
        try {Directory.CreateDirectory(Stage.Store);File.WriteAllText(SettingsFile+".tmp",JsonSerializer.Serialize(prefs,new JsonSerializerOptions{WriteIndented=true}));File.Move(SettingsFile+".tmp",SettingsFile,true);}catch(Exception e){Warn(e.Message);}
    }
    void Scan()
    {
        var scanned=Stage.Scan();var current=new Roster();current.ApplyState(scanned);
        string? folder=Folders.SelectedItem as string;
        foreach(var s in scanned)s.Alias=prefs.Labels.GetValueOrDefault(s.Id,"");
        ready=false;all=scanned;roster=current;
        Folders.ItemsSource=all.Select(s=>s.Folder).Distinct().Order(Stage.Paths).Prepend("全部文件夹").ToArray();
        Folders.SelectedIndex=folder!=null ? Math.Max(0,Folders.Items.IndexOf(folder)) : 0;
        ready=true;UpdateShots();Refresh();
    }
    void UpdateShots(){int n=Pending;ShotLabel.Text=n==0?"补齐预览":$"补齐预览  {n}";}
    void FilterEvent(object sender,RoutedEventArgs e)
    {
        if(!ready||updating)return;
        if(sender==TabChanged){updating=true;Search.Clear();Folders.SelectedIndex=0;Aspect.SelectedIndex=0;updating=false;}
        Refresh();
    }
    void ResetFilters(object sender,RoutedEventArgs e)
    {
        updating=true;Search.Clear();TabAll.IsChecked=true;Folders.SelectedIndex=0;Aspect.SelectedIndex=0;updating=false;Refresh();
    }
    void ClearQuery(object sender,RoutedEventArgs e){Search.Clear();Search.Focus();}
    void Refresh(bool keep=false)
    {
        string query=Search.Text.Trim();
        Placeholder.Visibility=Search.Text==""?Visibility.Visible:Visibility.Collapsed;
        ClearSearch.Visibility=Search.Text==""?Visibility.Collapsed:Visibility.Visible;
        IEnumerable<Stage> filtered=all;
        if(Folders.SelectedIndex>0)filtered=filtered.Where(s=>s.Folder==(string)Folders.SelectedItem);
        if(Aspect.SelectedIndex>0)filtered=filtered.Where(s=>s.Wide==(Aspect.SelectedIndex==1));
        foreach(var word in query.Split(' ',StringSplitOptions.RemoveEmptyEntries))filtered=filtered.Where(s=>($"{s.Title} {s.Name} {s.Author} {s.Id} {s.Music}").Contains(word,StringComparison.OrdinalIgnoreCase));
        var group=filtered.ToList();
        Func<Stage,bool>[] predicates=[_=>true,s=>s.Selected,s=>!s.Selected,s=>!s.MusicOk,s=>s.Shared,s=>s.Bad,s=>s.Changed];
        string[] labels=["全部","已启用","未启用","缺少音乐","同源版本","异常","待应用"];
        int tab=0;
        for(int i=0;i<labels.Length;i++) {
            var b=(RadioButton)Tabs.Children[i]; if(b.IsChecked==true)tab=i;
            b.Content=labels[i]+"  "+(i==6?all:group).Count(predicates[i]);
        }
        var set=group.Where(predicates[tab]);
        shown=(Sort.SelectedIndex switch {
            1=>set.OrderBy(s=>s.Title,Stage.Paths),2=>set.OrderBy(s=>s.Author,Stage.Paths),3=>set.OrderBy(s=>s.Folder,Stage.Paths),
            4=>set.OrderBy(s=>s.Spr,Stage.Paths),5=>set.OrderByDescending(s=>File.GetLastWriteTimeUtc(s.Id)),
            _ when tab==4=>set.OrderBy(s=>s.Spr,Stage.Paths),_=>set.OrderByDescending(s=>s.WasOn).ThenBy(s=>s.Order)
        }).ThenBy(s=>s.Id,Stage.Paths).ToList();
        Empty.Visibility=shown.Count==0?Visibility.Visible:Visibility.Collapsed;
        Result.Text=$"显示 {shown.Count} 张";
        LayoutCards(keep);Stats();
    }
    static T? FindChild<T>(DependencyObject root) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++) {
            var child=VisualTreeHelper.GetChild(root,i);if(child is T target)return target;
            if(FindChild<T>(child) is T found)return found;
        }
        return null;
    }
    void LayoutCards(bool keep)
    {
        if(!ready || GridList.ActualWidth<300)return;
        double width=GridList.ActualWidth-12;
        int[] sizes=[262,324,421,570];
        int count=Math.Clamp((int)Math.Round(width/sizes[(int)SizeControl.Value]),1,Math.Max(1,(int)(width/254)));
        var scroll=FindChild<ScrollViewer>(GridList);
        double offset=keep?(scroll?.VerticalOffset??0):0;
        int first=(int)(offset/CardHeight)*cols;
        bool sizeChanged=count!=cols;cols=count;
        CardWidth=Math.Floor(width/cols);CardHeight=Math.Round((CardWidth-16)*9/16)+86;
        if(!sizeChanged && keep && rows.SelectMany(x=>x).SequenceEqual(shown))return;
        rows=shown.Chunk(cols).ToList();GridList.ItemsSource=rows;
        scroll?.ScrollToVerticalOffset(sizeChanged?first/cols*CardHeight:offset);
    }
    void ResizeCards(object sender,RoutedEventArgs e){if(ready){resizeTimer.Stop();resizeTimer.Start();}}
    void RoundPreview(object sender,SizeChangedEventArgs e){var g=(Grid)sender;g.Clip=new RectangleGeometry(new Rect(0,0,g.ActualWidth,g.ActualHeight+9),9,9);}
    void Stats()
    {
        int on=all.Count(s=>s.Selected),add=all.Count(s=>s.Changed&&s.Selected),remove=all.Count(s=>s.Changed&&!s.Selected);
        CheckedCount.Text=on.ToString();Total.Text="/ "+all.Count+" 张";
        Summary.Text=Dirty?$"将启用 {add} 张，停用 {remove} 张":"当前名单  ·  "+Roster.FileName;
        Tip.Text=on==0?"请至少保留一张场景。":roster.Unmanaged>0?$"有 {roster.Unmanaged} 行未识别，保存时将原样保留。":Dirty?"保存时自动备份名单，重启游戏后生效。":"点击图片查看大图，勾选或取消后保存。";
        SaveBtn.IsEnabled=Dirty&&on>0 && cancel==null;Undo.IsEnabled=Dirty;PresetsBtn.IsEnabled=cancel==null;
    }
    void SetStage(Stage s,bool state)
    {
        if(state && s.Bad && !s.WasOn){Warn(s.Error+s.CaptureError);return;}
        s.Selected=state;
    }
    void ToggleCard(object sender,RoutedEventArgs e)
    {
        // Ignore updates from binding, including recycled cards and preset changes.
        var box=(CheckBox)sender;
        if(box.DataContext is not Stage s || box.IsChecked is not bool state || s.Selected==state)return;
        SetStage(s,state);
        if(s.Selected!=state)box.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();
        Refresh(true);
    }
    void Bulk(Func<Stage,bool> check)
    {
        int skip=0;
        foreach(var s in shown){bool state=check(s);if(state&&s.Bad&&!s.WasOn){skip++;continue;}s.Selected=state;}
        Refresh(true);if(skip>0)Warn($"已跳过 {skip} 个异常场景。");
    }
    void AllShown(object sender,RoutedEventArgs e)=>Bulk(_=>true);
    void NoneShown(object sender,RoutedEventArgs e)=>Bulk(_=>false);
    void InvertShown(object sender,RoutedEventArgs e)=>Bulk(s=>!s.Selected);
    void UndoAll(object sender,RoutedEventArgs e){foreach(var s in all)s.Selected=s.WasOn;Refresh(true);}
    void OpenCard(object sender,MouseButtonEventArgs e)
    {
        if(((FrameworkElement)sender).DataContext is not Stage s || !shown.Contains(s))return;
        slides=shown.ToList();index=slides.IndexOf(s);Lightbox.Visibility=Visibility.Visible;Library.IsEnabled=false;Lightbox.Focus();ShowSlide();
    }
    void ShowSlide()
    {
        var s=Current;Lightbox.DataContext=s;Position.Text=$"{index+1}  /  {slides.Count}";
        BigImage.Source=Stage.Image(s.Preview);
        NoImage.Text=BigImage.Source!=null?"":s.Bad?s.Error+s.CaptureError:"暂无实机图。点击右下方的「重新截图」。";
        BigToggle.Content=s.Selected?"✓  已勾选，点击取消":"＋  勾选这张";
        FullInfo.Text=$"{s.Author}    ·    {s.Coords}    ·    {(s.Animated?"含动态层":"场景预览")}"+(s.Changed?"    ·    待应用":"");
        Song.Text="音乐    "+s.MusicTip;Song.ToolTip=Song.Text;
        if(s.Bad && BigImage.Source!=null){Song.Text="最近检查异常，当前显示上次的预览。悬停查看详情。";Song.ToolTip=s.Error+s.CaptureError;}
    }
    void Step(int d){index=(index+d+slides.Count)%slides.Count;ShowSlide();}
    void Previous(object sender,RoutedEventArgs e)=>Step(-1);
    void Next(object sender,RoutedEventArgs e)=>Step(1);
    void ToggleBig(object sender,RoutedEventArgs e){SetStage(Current,!Current.Selected);ShowSlide();Stats();}
    void ClosePreview(object sender,RoutedEventArgs e)
    {
        var current=Current;BigImage.Source=null;Lightbox.DataContext=null;Lightbox.Visibility=Visibility.Collapsed;Library.IsEnabled=true;slides=[];
        Refresh(true);int n=shown.IndexOf(current);if(n>=0&&cols>0)GridList.ScrollIntoView(rows[n/cols]);Keyboard.ClearFocus();
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(PresetPanel.IsVisible) {
            if(e.Key==Key.Escape){ClosePresets(sender,e);e.Handled=true;}
            return;
        }
        if(Previewing) {
            e.Handled=true;
            switch(e.Key){case Key.Left:Step(-1);break;case Key.Right:Step(1);break;case Key.Space:if(!e.IsRepeat)ToggleBig(sender,e);break;case Key.Escape:ClosePreview(sender,e);break;default:e.Handled=false;break;}
        } else if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.F){Search.Focus();Search.SelectAll();e.Handled=true;}
        else if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key==Key.S){OpenPresets(sender,e);e.Handled=true;}
        else if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.S && SaveBtn.IsEnabled){Save(sender,e);e.Handled=true;}
        else if(e.Key==Key.Escape&&Search.IsKeyboardFocused){Search.Clear();Keyboard.ClearFocus();e.Handled=true;}
    }
    bool Confirm(string body,string title)=>MessageBox.Show(this,body,title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Warn(string message)=>MessageBox.Show(this,message,"场景管理器",MessageBoxButton.OK,MessageBoxImage.Information);
    void Try(Action action){try{action();}catch(Exception ex){Warn(ex.Message);}}
    bool Free(){if(cancel==null)return true;Warn("正在生成预览，请先停止截图或等待完成。");return false;}
    void Trial(object sender,RoutedEventArgs e)
    {
        if(!Free())return;
        var s=(Stage)((FrameworkElement)sender).DataContext;
        if(s.Error!=""||!File.Exists(s.Id)){Warn("场景文件不可用。\n"+s.Id+"\n"+s.Error);return;}
        Try(()=>Capture.Play(s,Fighters.Resolve(prefs.P1,prefs.P2)).Dispose());
    }
    void ChooseFighters(object sender,RoutedEventArgs e)
    {
        if(!Free())return;
        var fields=new StackPanel();
        TextBox Field(string label,string value) {
            fields.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,6,0,6)});
            var box=new TextBox{Text=value};fields.Children.Add(box);return box;
        }
        var first=Field("1P",prefs.P1);var second=Field("2P",prefs.P2);
        string info="输入角色目录名或相对 chars 的路径，例如 kfm 或 kfm/kfm.def。\n留空时优先使用 kfm 和名单中的可用角色。只有一个角色时可双方共用。";
        while(Prompt("试玩角色",info,fields,"保存设置")) {
            string p1=first.Text.Trim(),p2=second.Text.Trim();
            try { if(p1!=""||p2!="")Fighters.Resolve(p1,p2); }
            catch(InvalidOperationException ex) { Warn(ex.Message);continue; }
            prefs.P1=p1;prefs.P2=p2;SavePrefs();return;
        }
    }
    void Rescan(object sender,RoutedEventArgs e)
    {
        if(!Free()||Dirty&&!Confirm("重新读取磁盘名单会放弃本次未保存的勾选。继续吗？","重新扫描"))return;
        Try(()=>{Scan();Tip.Text=Pending==0?"扫描完成，实机预览已齐全。":$"还有 {Pending} 张预览可更新，点击右上角的「补齐预览」。";});
    }
    void Save(object sender,RoutedEventArgs e)
    {
        if(!Free())return;
        var selected=all.Count(s=>s.Selected);
        string extra=roster.Unmanaged>0?$"\n另有 {roster.Unmanaged} 行未识别，将原样保留。":"";
        if(!Confirm($"{Summary.Text}\n\n{Path.GetFullPath(Roster.FileName)}\n只更新 [ExtraStages]，保留 {selected} 张已勾选的场景。{extra}\n写入前会备份当前名单，角色配置和场景文件都会保留。\n\n确认应用？","保存场景选择"))return;
        Try(()=>{var file=roster.Save(all);roster=new Roster();roster.ApplyState(all);Refresh(true);Tip.Text=file==""?"名单没有变化。":"已保存并备份。下次启动 IKEMEN GO 时生效。";});
    }
    bool Prompt(string title,string info,FrameworkElement field,string action)
    {
        var win=new Window{Owner=this,Title=title,Background=(Brush)FindResource("Base"),Foreground=Foreground,FontFamily=FontFamily,FontSize=14,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=510,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
        win.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("Theme.xaml",UriKind.Relative)});
        win.SourceInitialized+=(_,_)=>DarkTitle(win);
        var body=new StackPanel{Margin=new Thickness(22)};body.Children.Add(new TextBlock{Text=info,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,16)});body.Children.Add(field);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,22,0,0)};
        var no=new Button{IsCancel=true,Content="取消",Margin=new Thickness(0,0,12,0)};var yes=new Button{IsDefault=true,Content=action,Style=(Style)FindResource("Primary")};yes.Click+=(_,_)=>win.DialogResult=true;
        buttons.Children.Add(no);buttons.Children.Add(yes);body.Children.Add(buttons);win.Content=body;win.Loaded+=(_,_)=>field.Focus();
        bool result=win.ShowDialog()==true;body.Children.Remove(field);return result;
    }
    void Rename(object sender,RoutedEventArgs e)
    {
        var s=Current;var box=new TextBox{Text=s.Alias,MaxLength=80};box.SelectAll();
        if(!Prompt("设置场景别名",s.Name+"\n仅在管理器显示，留空恢复原名。",box,"保存别名"))return;
        s.Alias=box.Text.Trim();prefs.Labels[s.Id]=s.Alias;SavePrefs();s.Notify(nameof(Stage.Title));ShowSlide();
    }
    void Backups(object sender,RoutedEventArgs e)
    {
        if(!Free())return;
        Try(()=>{
            var paths=Roster.History().ToArray();if(paths.Length==0){Warn("暂时没有备份。每次保存或恢复前，程序都会自动备份 data/select.def。");return;}
            var history=paths.Select(path=> {var time=File.GetCreationTime(path);try{return $"{time:yyyy-MM-dd   HH:mm:ss}      ·      {new Roster(path).Active.Count} 张场景";}catch{return time+"   无法读取";}}).ToArray();
            var box=new ComboBox{ItemsSource=history,SelectedIndex=0};
            if(!Prompt("恢复历史场景","恢复 data/select.def 的整个 [ExtraStages] 段，保留现在的角色配置。\n恢复前会再备份一次当前名单。"+(Dirty?"\n本次尚未保存的勾选将被放弃。":""),box,"恢复此版本"))return;
            roster.Restore(paths[box.SelectedIndex]);Scan();Tip.Text="场景名单已恢复，重启游戏后生效。";
        });
    }
    void Generate(object sender,RoutedEventArgs e)=>StartCapture(all.Where(s=>s.NeedsCapture||s.Error==""&&s.Bad).ToList());
    void Reshoot(object sender,RoutedEventArgs e){var s=Current;if(s.Error!=""){Warn(s.Error);return;}ClosePreview(sender,e);StartCapture([s]);}
    async void StartCapture(List<Stage> items)
    {
        if(!Free())return;
        if(items.Count==0){Warn("现有预览已齐全。需要更新某一张时，可在大图下点击「重新截图」。");return;}
        if(!Confirm($"将启动静音 IKEMEN GO 窗口，生成 {items.Count} 张实机预览。\n截图期间可以继续浏览，停止时会保留已完成的图片。\n\n现在开始？","生成预览"))return;
        cancel=new CancellationTokenSource();var token=cancel.Token;ProgressBox.Visibility=Visibility.Visible;ProgressLabel.Text="正在启动 IKEMEN GO…";ShootBtn.IsEnabled=false;Stats();
        int errors=0;string message;
        try {
            await Task.Run(()=>Capture.Run(items,(n,s,err)=>Dispatcher.Invoke(()=>{
                if(err!="")errors++;s.RefreshPicture();ProgressLabel.Text=$"正在截图   {n} / {items.Count}     {s.Title}";
            }),token,prefs.P1),token);
            message=$"已更新 {items.Count-errors} 张预览"+(errors==0?"。":$"，{errors} 张失败，请查看异常页。");
        } catch(OperationCanceledException){message="已停止，已完成的截图已保留。";}catch(Exception ex){message="截图中断。";Warn(ex.Message);}
        finally {cancel.Dispose();cancel=null;ProgressBox.Visibility=Visibility.Collapsed;ShootBtn.IsEnabled=true;}
        UpdateShots();Refresh(true);Tip.Text=message;if(Previewing)ShowSlide();
    }
    void CancelCapture(object sender,RoutedEventArgs e)=>cancel?.Cancel();
    void ClosingWindow(object? sender,CancelEventArgs e)
    {
        if(cancel!=null){e.Cancel=true;cancel.Cancel();Tip.Text="正在停止截图，稍后即可关闭。";return;}
        if(Dirty&&!Confirm("当前勾选尚未应用到游戏。退出会放弃未应用的勾选，已保存的预设会保留。\n\n确认退出吗？","退出场景管理器")){e.Cancel=true;return;}
        if(prefs.Zoom!=(int)SizeControl.Value)SavePrefs();
    }
}
