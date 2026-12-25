using System.Diagnostics;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Stages;

static class Capture
{
    public static ProcessStartInfo StartInfo(params string[] args)
    {
        var psi=new ProcessStartInfo(Path.GetFullPath("Ikemen_GO.exe")){WorkingDirectory=Environment.CurrentDirectory,UseShellExecute=false};
        foreach(var a in args)psi.ArgumentList.Add(a);
        return psi;
    }
    public static Process Play(Stage s, Fighters players) => Process.Start(StartInfo("-p1",players.P1,"-p2",players.P2,"-p1.ai","8","-p2.ai","8","-rounds","1","-s",s.Id))!;
    public static bool MakeThumb(Stage s,string png)
    {
        var image=Stage.Image(png) ?? throw new InvalidDataException("未取得截图");
        if(image.PixelWidth!=1280 || image.PixelHeight!=720)throw new InvalidDataException("截图分辨率异常");
        var reduced=new TransformedBitmap(image,new ScaleTransform(.375,.375));
        var pixels=new byte[reduced.PixelWidth*reduced.PixelHeight*4];
        new FormatConvertedBitmap(reduced,PixelFormats.Bgra32,null,0).CopyPixels(pixels,4*reduced.PixelWidth,0);
        bool visible=false;
        for(int i=0;i<pixels.Length;i+=4)if(pixels[i]+pixels[i+1]+pixels[i+2]>30){visible=true;break;}
        if(!visible)return false;
        var encoder=new JpegBitmapEncoder{QualityLevel=91};encoder.Frames.Add(BitmapFrame.Create(reduced));
        Directory.CreateDirectory(Path.GetDirectoryName(s.Thumb)!);
        Directory.CreateDirectory(Path.GetDirectoryName(s.Preview)!);
        using(var output=File.Create(s.Thumb+".new"))encoder.Save(output);
        // Keep the numbered files in the private folder until IKEMEN exits. It reuses free numbers.
        if(png!=s.Preview) {File.Copy(png,s.Preview+".new",true);File.Move(s.Preview+".new",s.Preview,true);}
        File.Move(s.Thumb+".new",s.Thumb,true);
        if(File.Exists(s.ErrorFile))File.Delete(s.ErrorFile);
        return true;
    }
    static string ReadLog(string name)
    {
        if(!File.Exists(name))return "";
        using var file=new FileStream(name,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        using var reader=new StreamReader(file);return reader.ReadToEnd();
    }
    static void Batch(List<Stage> batch, string character, Action<Stage,string> finish,CancellationToken ct,bool retry)
    {
        string dir=Stage.Store+"run-"+Guid.NewGuid().ToString("N")+"/";
        Directory.CreateDirectory(dir);
        try {
            var config=File.ReadAllText("save/config.ini");
            foreach(var (key,val) in new Dictionary<string,string>{["System"]=dir+"capture.lua",["ScreenshotFolder"]=dir,["WindowTitle"]="StagePreview",["GameWidth"]="1280",["GameHeight"]="720",["WindowWidth"]="1280",["WindowHeight"]="720",["VSync"]="0",["Fullscreen"]="0",["Framerate"]="60"}) {
                var rule=new Regex($@"(?im)^[ \t]*{key}[ \t]*=[^\r\n]*");if(rule.Count(config)!=1)throw new InvalidDataException("当前引擎的 save/config.ini 无法唯一定位配置项 "+key+"，暂不支持自动截图。原配置已保留。");
                config=rule.Replace(config,key+" = "+val);
            }
            using(var lua=Assembly.GetExecutingAssembly().GetManifestResourceStream("capture.lua")!)using(var f=File.Create(dir+"capture.lua"))lua.CopyTo(f);
            File.WriteAllText(dir+"config.ini",config);
            File.WriteAllLines(dir+"queue.txt",batch.Select(s=>s.Id));
            var psi=StartInfo("-config",dir+"config.ini","-p1",character,"-p2",character,"-s",batch[0].Id,"-capture-dir",dir,"-nosound","-nomusic","-nojoy","-windowed","-togglelifebars","-speedtest",retry?"5":"12","-shot-tick",retry?"510":"364");
            psi.RedirectStandardError=true;psi.RedirectStandardOutput=true;psi.CreateNoWindow=true;
            using var proc=Process.Start(psi)!;
            var stderr=proc.StandardError.ReadToEndAsync();var stdout=proc.StandardOutput.ReadToEndAsync();
            var watchdog=Stopwatch.StartNew();int count=0,logLen=0;
            string progress="";
            try {
                while(true) {
                    bool ended=proc.WaitForExit(220);
                    progress=ReadLog(dir+"progress.txt");
                    if(progress.Length>logLen){logLen=progress.Length;watchdog.Restart();}
                    while(count<batch.Count && progress.Contains("done "+(count+1)+"\n")) {
                        var png=dir+$"StagePreview{count:000}.png";
                        if(!File.Exists(png) && !ended)break;
                        bool ok=File.Exists(png)&&MakeThumb(batch[count],png);
                        finish(batch[count++],ok?"":"预览画面为空，请保持 IKEMEN GO 窗口可见后重新截图。");
                    }
                    if(ended)break;
                    ct.ThrowIfCancellationRequested();
                    if(watchdog.Elapsed.TotalSeconds>24)break;
                }
            } finally {if(!proc.HasExited){proc.Kill();proc.WaitForExit();}}
            if(progress.Contains("cancel"))throw new OperationCanceledException();
            if(count<batch.Count) {
                var lines=(progress+"\n"+stderr.Result+"\n"+stdout.Result).Split('\n').Where(l=>l.Length>0 && !l.StartsWith("Check "));
                finish(batch[count],"实机截图失败，检查素材后可重试。\n"+string.Join("\n",lines.TakeLast(8)));
            }
        } finally { try { Directory.Delete(dir,true); } catch(IOException){} }
    }
    public static void Run(IReadOnlyList<Stage> items,Action<int,Stage,string> onStage,CancellationToken ct,string first="")
    {
        if(items.Count==0)return;
        if(!File.Exists("save/config.ini") || !File.Exists("external/script/main.lua"))
            throw new InvalidOperationException("自动截图需要 save/config.ini 和 external/script/main.lua。请先运行一次兼容的 IKEMEN GO。\n仍可浏览场景和保存名单。");
        var character=Fighters.ForCapture(first);
        int pos=0,finished=0;
        var pending=items.ToList();
        while(pos<pending.Count) {
            ct.ThrowIfCancellationRequested();
            bool retry=pos>=items.Count;
            var batch=pending.Skip(pos).Take(retry?1:Math.Min(40,items.Count-pos)).ToList();
            Batch(batch,character,(s,error)=>{
                pos++;
                if(error!="" && !retry){pending.Add(s);return;}
                if(error!=""){Directory.CreateDirectory(Path.GetDirectoryName(s.ErrorFile)!);File.WriteAllText(s.ErrorFile,error);}
                onStage(++finished,s,error);
            },ct,retry);
        }
    }
}
