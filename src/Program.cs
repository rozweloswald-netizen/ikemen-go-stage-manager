using System.Windows;
using Microsoft.Win32;

namespace Stages;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var cli=args.FirstOrDefault() is "--scan" or "--capture";
        try {
#if QA
            if(args.FirstOrDefault()=="--test")return Manager.Test();
#endif
            if(cli && args.Length!=2)throw new ArgumentException("请指定 IKEMEN GO 根目录。");
            string root=cli ? Path.GetFullPath(args[1]) : AppContext.BaseDirectory;
            if(!cli && !File.Exists(Path.Combine(root,"Ikemen_GO.exe"))) {
                var dialog=new OpenFolderDialog { Title="选择包含 Ikemen_GO.exe 的游戏目录" };
                if(dialog.ShowDialog()!=true)return 0;
                root=dialog.FolderName;
            }
            Environment.CurrentDirectory=root;
            if(!File.Exists("Ikemen_GO.exe") || !File.Exists(Roster.FileName) || !Directory.Exists("stages"))
                throw new InvalidOperationException("游戏目录需要包含 Ikemen_GO.exe、data/select.def 和 stages 文件夹。\n"+root);
            using var mutex=new Mutex(true,"Local\\IKEMEN_StageManager_"+Environment.CurrentDirectory.Replace('\\','_').ToLowerInvariant(),out var created);
            if(!created)throw new InvalidOperationException("该游戏目录的场景管理器已经打开。");
            if(cli) {
                Directory.CreateDirectory(Stage.Store);
                var all=Stage.Scan();
                var roster=new Roster();
                roster.ApplyState(all);
                var list=all.Where(s=>s.NeedsCapture).ToList();
                using var log=new StreamWriter(Stage.Store+"scan.log"){AutoFlush=true};
                log.WriteLine($"扫描 {all.Count}，已启用 {roster.Active.Count}，待截图 {list.Count}，未管理 {roster.Unmanaged}");
                foreach(var s in all.Where(s=>s.Error!=""))log.WriteLine(s.Id+" "+s.Error);
                int failed=0;
                if(args[0]=="--capture")Capture.Run(list,(n,s,err)=>{if(err!="")failed++;log.WriteLine($"{n}/{list.Count} {s.Id} {err}");},default,Manager.LoadPrefs().P1);
                return failed==0?0:1;
            }
            var app=new Application();
            return app.Run(new Manager());
        } catch(Exception ex) {
            if(cli)File.WriteAllText(Path.Combine(Path.GetTempPath(),"ikemen-stage-manager-failure.log"),ex.ToString());else MessageBox.Show(ex.Message,"场景管理器");
            return 1;
        }
    }
}
