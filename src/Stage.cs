global using System.IO;
global using System.Text;
global using System.Text.RegularExpressions;
using System.ComponentModel;
using System.Windows.Media.Imaging;

namespace Stages;

public sealed class Stage : INotifyPropertyChanged
{
    public const string Store = "ikemen_stage_manager/";
    public static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    public static string Normal(string file) => file.Trim().Replace('\\','/');
    public string Id { get; init; } = "";
    public string FileName => Path.GetFileNameWithoutExtension(Id);
    public string Relative => Id[7..];
    public string Preview => Store+"previews/"+Path.ChangeExtension(Relative,"png");
    public string Thumb => Store+"thumbnails/"+Path.ChangeExtension(Relative,"jpg");
    public string ErrorFile => Store+"errors/"+Path.ChangeExtension(Relative,"txt");
    public string Name { get; private set; } = "";
    public string Author { get; private set; } = "";
    public string Folder => Relative.Contains('/') ? Relative.Split('/')[0] : "根目录";
    public string Music { get; private set; } = "";
    public bool MusicOk { get; private set; }
    public string MusicTip => MusicOk ? Music : (Music.Length==0 ? "未配置背景音乐" : "找不到音乐文件  "+Music);
    public string Spr { get; private set; } = "";
    public string Coords { get; private set; } = "";
    public bool Wide { get; private set; }
    public string Aspect => Wide ? "16:9" : Coords;
    public bool Animated { get; private set; }
    public bool Shared { get; set; }
    public string Error { get; private set; } = "";
    public static Stage Missing(string id)=>new(){Id=id,Name=Path.GetFileNameWithoutExtension(id),Error="已列入名单，但找不到有效的场景 DEF"};
    public string CaptureError => File.Exists(ErrorFile) ? File.ReadAllText(ErrorFile) : "";
    public bool Bad => Error.Length!=0 || File.Exists(ErrorFile);
    public bool CanApply => Error.Length==0 && File.Exists(Id) && (Spr=="" || File.Exists(Spr)) &&
        (Model=="" || File.Exists(Model)) && (WasOn || !File.Exists(ErrorFile));
    public bool Ready => File.Exists(Preview) && File.Exists(Thumb) && new FileInfo(Preview).Length>0 && new FileInfo(Thumb).Length>0;
    public bool NeedsCapture => Error.Length==0 && (!Ready || new[]{Id,Spr,Model}.Where(File.Exists).Any(p=>File.GetLastWriteTimeUtc(p)>File.GetLastWriteTimeUtc(Preview)));
    string Model = "";
    public bool WasOn { get; set; }
    public int Order { get; set; } = int.MaxValue;
    bool selected;
    public bool Selected { get=>selected; set { if(selected==value)return; selected=value; Notify(nameof(Selected)); Notify(nameof(Changed)); Notify(nameof(ChangeLabel)); } }
    public bool Changed => Selected!=WasOn;
    public string ChangeLabel=>Selected?"将启用":"将停用";
    public string Alias { get; set; } = "";
    public string Title => Alias.Length==0 ? Name : Alias;
    public string Subtitle => Folder+"   /   "+FileName;
    public string Hint => Name+"\n"+Id+"\n"+Author+"  ·  "+Coords+"\n"+MusicTip;
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Notify(string key)=>PropertyChanged?.Invoke(this,new(key));
    BitmapImage? thumb;
    public BitmapImage? Picture => thumb ??= Image(Thumb);
    public void RefreshPicture(){thumb=null;Notify("");}
    public static BitmapImage? Image(string path)
    {
        try {
            using var stream=File.OpenRead(path);
            var im=new BitmapImage();im.BeginInit();im.CacheOption=BitmapCacheOption.OnLoad;im.StreamSource=stream;im.EndInit();im.Freeze();return im;
        } catch { return null; }
    }
    static string Locate(string def,string raw)
    {
        if(string.IsNullOrWhiteSpace(raw) || Path.IsPathRooted(raw)) return "";
        foreach(string dir in new[]{Path.GetDirectoryName(def)!,"","data"}) {
            string path=Normal(Path.Combine(dir,raw));
            if(File.Exists(path) && new FileInfo(path).Length>0)return path;
        }
        return "";
    }
    static Stage? Load(string path)
    {
        var raw=File.ReadAllBytes(path);
        string text=Encoding.UTF8.GetString(raw).TrimStart('\uFEFF');
        var fields=new Dictionary<string,string>(Paths);
        string section=""; bool bg=false;
        foreach(var line in text.Split('\n')) {
            string v=line.Split(';',2)[0].Trim(); if(v.Length==0)continue;
            if(v.StartsWith('[')) {section=v.Split(']')[0].TrimStart('[').Trim();if(Paths.Equals(section,"bgdef"))bg=true;continue;}
            int p=v.IndexOf('=');if(p<1)continue;
            fields.TryAdd(section+"."+v[..p].Trim(),v[(p+1)..].Trim().Trim('"').Trim());
        }
        if(!bg)return null;
        string Get(string k,string fallback="")=>fields.GetValueOrDefault(k,fallback);
        var s=new Stage{Id=path,Author=Get("info.author","作者未知"),Music=Normal(Get("music.bgmusic"))};
        s.Name=Get("info.displayname",Get("info.name",s.FileName));if(s.Name.Length==0 || s.Name.Contains('�'))s.Name=s.FileName;
        s.Animated=Regex.IsMatch(text,@"(?im)^[ \t]*(?:\[(?:begin\s+action|bgctrl)|(?:sin\.[xy]|velocity|vel|model)\s*=)");
        var c=Get("stageinfo.localcoord","320,240").Split(',');
        if(c.Length>=2 && int.TryParse(c[0],out int w) && int.TryParse(c[1],out int h) && h>0) { s.Coords=$"{w}×{h}";s.Wide=Math.Abs((double)w/h-16d/9)<.02; }
        else s.Coords="未知";
        s.MusicOk=Locate(path,s.Music).Length>0;
        string spr=Normal(Get("bgdef.spr"));s.Spr=Locate(path,spr);
        string model=Get("bgdef.model");s.Model=Locate(path,model);
        if(s.Spr=="" && (spr!="" || s.Model==""))s.Error="缺少场景素材  "+spr;
        if(model!="" && s.Model=="")s.Error="缺少 3D 模型  "+model;
        if(path.IndexOfAny([',',';','\r','\n'])>=0)s.Error="文件名包含名单分隔符，请先改名";
        return s;
    }
    public static List<Stage> Scan()
    {
        var list=new List<Stage>();
        foreach(var path in Directory.EnumerateFiles("stages","*.def",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false}).Select(Normal).Order(Paths)) {
            if(Load(path) is Stage s)list.Add(s);
        }
        foreach(var g in list.Where(s=>s.Spr!="").GroupBy(s=>Path.GetFullPath(s.Spr),Paths).Where(g=>g.Count()>1))foreach(var s in g)s.Shared=true;
        return list;
    }
}
