using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Json = System.Collections.Generic.Dictionary<string, object>;

public partial class Launcher {
    const string Origin = "http://127.0.0.1:8791/";
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
#if REVIEW
    static readonly string Assets = Directory.GetCurrentDirectory();
#else
    static readonly string Assets = Path.Combine(Root, "_internal");
#endif
    readonly HttpClient http;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
    readonly Grid view;
    readonly ComboBox interval;
    readonly List<Entry> creatures, dishes;
    bool online, auto, capturing, busy, checking, dark, closing, offlineThemeChanged;
    int servicePid;
    Task<Json> stopRequest;
    string problem = "";
    int selectedSeconds = 10;

    T Find<T>(string name) where T : class { return (T)view.FindName(name); }
    Button Btn(string name) { return Find<Button>(name); }
    TextBlock Txt(string name) { return Find<TextBlock>(name); }
    static SolidColorBrush ColorOf(string hex) { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex); }
    static string Get(Json row, string key) { object v; return row.TryGetValue(key, out v) ? Convert.ToString(v) : ""; }
    static bool Flag(Json row, string key) { return Get(row, key) == "True"; }

    public class Entry {
        public Json Data;
        public string Name, ImagePath, Description, Id, Group, Category;
        public int Number;
        public BitmapSource Color, Mono;
        public bool HasHD;
        public string Field(string field){return Get(Data,field).Trim();}
    }
    static string Icon(string file) {
        string path = Path.Combine(Assets, "icons", Path.GetFileName(file));
        return File.Exists(path) ? path : null;
    }
    List<Entry> ReadBook(string file, bool recipe) {
        var data = json.Deserialize<Json>(File.ReadAllText(Path.Combine(Assets, "state", file)));
        var book = new List<Entry>();
        foreach (Json row in (System.Collections.IEnumerable)data["entries"]) {
            var item = new Entry {Data=row, Name=Get(row,"name").Trim(), ImagePath=Icon(Get(row,"icon")),
                Id=Get(row,recipe?"id":"config_id"), Category=recipe?"recipe":Get(row,"category")};
            item.Group=recipe?MealGroup(item.Id):CreatureGroup(item);
            item.Description=item.Group+" "+String.Join(" ",row.Values.Select(v=>Convert.ToString(v)));
            book.Add(item);
        }
        // Number entries once, before filtering or sorting. Seasonal groups lead the creature index.
        var sorted=recipe ? book.OrderBy(item=>{
            int i=Meals.Keys.ToList().IndexOf(item.Group);
            return i<0 ? (item.Group=="奇迹盛宴"?100:101) : i;
        }).ToList() : book.OrderBy(item=>{
            if(item.Group.Contains("沐雪")) return 0;
            if(item.Group=="四季虫歌·地面")return 1;
            if(item.Group=="四季虫歌·树上")return 2;
            if(item.Group=="四季虫歌·高空")return 3;
            if(item.Group=="冬日虫语")return 6;
            if(item.Group=="虫鸣春晓")return 7;
            return item.Field("spawn_galaxy")=="全地区"?4:5;
        }).ToList();
        var result=sorted.GroupBy(item=>item.Group).SelectMany(group=>group).ToList();
        foreach(var category in result.GroupBy(item=>item.Category)){
            int number=0;foreach(var item in category)item.Number=++number;
        }
        return result;
    }
    void Palette(bool night) {
        dark = night;
        string[] keys = {"Ink", "Paper", "Banner", "Soft", "Muted", "Line", "Accent"};
        string[] colors = night ? new [] {"#EDFAF5", "#162F36", "#1B4449", "#214249", "#B7D4D3", "#45646B", "#98E2BF"}
            : new [] {"#193E40", "#FFFEF8", "#D9F0E7", "#F1F7F2", "#496769", "#C9DCD4", "#146C60"};
        for(int i=0; i<keys.Length; i++) view.Resources[keys[i]] = ColorOf(colors[i]);
        Btn("Theme").Content = dark ? "日间模式" : "夜间模式";
    }

    public Launcher() : this(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false }) {}
    Launcher(HttpMessageHandler handler) {
        http=new HttpClient(handler){BaseAddress=new Uri(Origin),Timeout=TimeSpan.FromMinutes(16)};
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.xaml"))
            view = (Grid)XamlReader.Load(stream);
        Palette(false);
        interval=Find<ComboBox>("Interval");
        foreach (int seconds in new [] {5,10,30,60}) interval.Items.Add(seconds + " 秒");
        interval.SelectedIndex=1;
        creatures=ReadBook("codex_catalog.json",false); dishes=ReadBook("recipe_catalog.json",true);
        Find<Image>("Globe").Source = new BitmapImage(new Uri(Icon("1764_Furn_302dabaijian_lansexingqiuyi_b.png")));
        Find<Image>("CollectionPreview").Source = ScenePicture();
        Btn("Collection").Click += delegate { OpenCollection(""); };
        Btn("OpenMap").Click += delegate { try { Process.Start(Origin); } catch (Exception ex) { MessageBox.Show(ex.Message); } };
        Btn("Once").Click += async delegate { await Send("api/snapshot/capture", new Json()); };
        Btn("Auto").Click += async delegate { await ChangeAuto(!auto); };
        interval.SelectionChanged += async delegate {
            if (interval.SelectedItem == null) return;
            int value = int.Parse(interval.SelectedItem.ToString().Split(' ')[0]);
            if (value==selectedSeconds) return;
            selectedSeconds=value; if (online) await ChangeAuto(auto);
        };
        Btn("Theme").Click += async delegate {
            if (!online) {Palette(!dark);offlineThemeChanged=true;return;}
            await Send("api/theme", new Json {{"theme",dark ? "light" : "dark"}});
        };
        Btn("Service").Click += async delegate {
            if(!online) await Connect();
            else if(MessageBox.Show("停止后将清除本次地图快照，保留图鉴进度。确定停止吗？", "停止本地服务", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)==MessageBoxResult.Yes)
                await Send("api/shutdown", new Json());
        };
        timer.Tick += async delegate { await Refresh(); };
        try {
            var theme=Path.Combine(Assets,"state","theme.json");
            if(File.Exists(theme))Palette(Get(json.Deserialize<Json>(File.ReadAllText(theme)),"theme")=="dark");
        } catch(Exception) { /* Missing or malformed preferences must not block offline use. */ }
        Display(null);
    }
    void Controls() {
        Btn("OpenMap").IsEnabled = online;
        Btn("Once").IsEnabled = online && !busy && !capturing;
        Btn("Once").Content = capturing ? "抓取中…" : "单次抓取";
        Btn("Auto").Content = auto ? "停止持续抓取" : "持续抓取";
        Btn("Auto").IsEnabled = interval.IsEnabled = online && !busy;
        Btn("Service").IsEnabled = !busy && !capturing;
        Btn("Service").Content = online ? "停止服务" : "启动服务";
        Btn("Theme").IsEnabled = !busy;
    }
    void Display(Json state) {
        online = state != null;
        auto = online && Flag(state,"auto_on"); capturing = online && Flag(state,"capturing");
        Txt("Status").Text = !online ? "服务未启动" : capturing ? "正在抓取" : auto ? "持续抓取中" : "服务运行中";
        Find<System.Windows.Shapes.Ellipse>("Light").Fill = ColorOf(online ? (dark ? "#8AE9B4" : "#117661") : "#BC802C");
        string snapshot = "启动服务后即可打开地图";
        if(online) {
            selectedSeconds = Convert.ToInt32(state["auto_interval"]);
            string option = selectedSeconds+" 秒";
            if (!interval.Items.Contains(option)) interval.Items.Add(option);
            interval.SelectedItem=option;
            snapshot = Flag(state,"monitoring") ? "已加载上次快照" : "等待首次抓取";
            if (state["last_capture"] != null) snapshot="最近抓取  " + new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(Convert.ToDouble(state["last_capture"])).ToLocalTime().ToString("MM-dd  HH:mm:ss");
        }
        Txt("Snapshot").Text=snapshot;
        var error = problem.Length>0 ? problem : online ? Get(state,"last_error") : "";
        bool warn = error.Length>0;
        Txt("Info").Text = warn ? error : !online ? "点击「启动服务」后可抓取地图。万象收藏可离线使用。" :
            (auto ? "每 "+selectedSeconds+" 秒刷新一次。" : "进入岛屿后可手动抓取。")+"关闭主窗口将停止服务并清除地图快照，保留图鉴进度。";
        Txt("Info").Foreground = warn ? ColorOf(dark ? "#FFBB97" : "#9B3D22") : (Brush)view.Resources["Muted"];
        Controls();
    }
    async Task<Json> Request(string path, Json payload=null) {
        using(var cts = new CancellationTokenSource(payload==null ? 2500 : path=="api/snapshot/capture" ? 930000 : 20000))
        using(var req = new HttpRequestMessage(payload==null ? HttpMethod.Get : HttpMethod.Post,path)) {
            if(payload!=null) {
                req.Headers.Add("X-PetitPlanet-Action","1");
                if(path=="api/shutdown") req.Headers.Add("X-PetitPlanet-Stop","1");
                req.Content=new StringContent(json.Serialize(payload),Encoding.UTF8,"application/json");
            }
            using(var response=await http.SendAsync(req,cts.Token)) {
                var text=await response.Content.ReadAsStringAsync();
                var body = await Task.Run(()=>new JavaScriptSerializer {MaxJsonLength=32*1024*1024}.Deserialize<Json>(text));
                if(body==null || (path=="api/health" && !body.ContainsKey("auto_interval"))) throw new InvalidDataException("8791 端口不是资源地图服务。");
                if(path=="api/health" && (!Flag(body,"elevated") || !body.ContainsKey("service_pid")))
                    throw new InvalidOperationException("旧版或非管理员服务占用了 8791 端口，请先在旧版停止服务，再点启动服务。");
                if(path=="api/health" && servicePid!=0 && Convert.ToInt32(body["service_pid"])!=servicePid)
                    throw new InvalidOperationException("地图服务已更换，请重新点击启动服务。");
                if(!response.IsSuccessStatusCode || (payload!=null && !Flag(body,"ok"))) throw new InvalidOperationException(Get(body,"error"));
                return body;
            }
        }
    }
    async Task Connect() {
        if(busy || closing) return;
        busy=true; Controls(); problem="";Txt("Status").Text="正在启动…";
        try {
            Json result;
            servicePid=0;
            try { result=await Request("api/health"); }
            catch(HttpRequestException) { result=null; }
            if(closing)return;
            if(result==null) {
                var service=Path.Combine(Root,"MapService.exe");
                if(!File.Exists(service)) throw new FileNotFoundException("找不到 MapService.exe，请完整解压便携包。");
                string args="--no-browser --desktop-pid="+Process.GetCurrentProcess().Id;
                using(var p=Process.Start(new ProcessStartInfo(service,args){WorkingDirectory=Root, UseShellExecute=false, CreateNoWindow=true})) {
                    servicePid=p.Id;
                    for(int i=0;i<20 && result==null && !closing;i++){
                        await Task.Delay(250);
                        if(closing || p.HasExited)break;
                        try {result=await Request("api/health");} catch(HttpRequestException) {if(p.HasExited) break;}
                    }
                    if(closing)return;
                    if(result==null) throw new InvalidOperationException("启动失败，请检查本机 8791 端口后重试。");
                }
            }
            if(Flag(result,"stopping"))throw new InvalidOperationException("服务正在退出，请稍后再点启动服务。");
            servicePid=Convert.ToInt32(result["service_pid"]);
            if(offlineThemeChanged){
                await Request("api/theme",new Json{{"theme",dark?"dark":"light"}});
                offlineThemeChanged=false;
            } else Palette(Get(await Request("api/theme"),"theme")=="dark");
            if(!closing){Display(result);timer.Start();}
        } catch(Exception ex) {problem=ex.Message;Display(null);} finally {busy=false;Controls();}
    }
    async Task Refresh() {
        if(checking || busy || closing || !online) return;
        checking=true;
        try {
            var health=await Request("api/health");
            var theme=await Request("api/theme");
            if(!busy && online && !closing) {
                if(Flag(health,"stopping")){timer.Stop();servicePid=0;Display(null);return;}
                bool next=Get(theme,"theme")=="dark";
                if(next!=dark) Palette(next);
                Display(health);
            }
        } catch(Exception) { if(!busy && online && !closing) {timer.Stop();problem="服务已断开，点击「启动服务」可重新连接。";Display(null);} }
        finally {checking=false;}
    }
    Task ChangeAuto(bool on) { return Send("api/auto",new Json {{"on",on},{"interval",selectedSeconds}}); }
    async Task Send(string path, Json body) {
        if(!online || busy || closing) return;
        busy=true; problem=""; capturing=path=="api/snapshot/capture"; Controls();
        try {
            await Request("api/health");
            if(closing)return;
            if(path=="api/shutdown") {
                stopRequest=Request(path,body);
                try {await stopRequest;} finally {stopRequest=null;}
                timer.Stop();servicePid=0;await Task.Delay(600);Display(null);
            } else await Request(path,body);
            if(path=="api/theme") Palette(Get(body,"theme")=="dark");
        } catch(Exception ex) {problem=ex.Message;Txt("Info").Text=problem;}
        finally {busy=false;capturing=false;Controls();}
        await Refresh();
    }
    async Task StopOnClose() {
        closing=true;timer.Stop();view.IsEnabled=false;
        Txt("Status").Text="正在停止服务…";
        Txt("Info").Text="正在结束抓取并清理地图快照，图鉴进度会保留。";
        try {
            // Do not use Send here: a pending capture can have busy set for minutes.
            if(stopRequest!=null) await stopRequest;
            else if(servicePid>0) {
                var state=await Request("api/health");
                if(!Flag(state,"stopping")) await Request("api/shutdown",new Json());
            }
        } catch(Exception) {
            // The launched service also waits on the desktop process handle.
        }
    }
    void BindExit(Window window) {
        bool stopped=false;
        window.Closing+=async delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(stopped)return;
            if(servicePid==0 && !closing){closing=true;timer.Stop();return;}
            e.Cancel=true;
            if(closing)return;
            await StopOnClose();
            await Task.Yield();
            stopped=true;window.Close();
        };
    }
    [STAThread] public static int Main() {
        try {
            if(!new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)){
                MessageBox.Show("请以管理员身份启动资源地图。","需要管理员权限");return 1;
            }
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,"PetitPlanetMap.Desktop.v135",out first)){
                if(!first){signal.Set();return 0;}
                var app=new Application(); var gui=new Launcher();
                var w=new Window {Title="星布谷地 · 资源地图", Width=560, Height=538, MinWidth=490, MinHeight=420, WindowStartupLocation=WindowStartupLocation.CenterScreen, Content=gui.view};
                gui.BindExit(w);
                w.Loaded += delegate {
                    var args=Environment.GetCommandLineArgs();
                    if(args.Contains("--collection"))gui.OpenCollection("");
                    else if(args.Contains("--neighbors"))gui.OpenCollection("友邻");
                    else if(args.Contains("--codex") || args.Contains("--recipes"))gui.OpenCollection(args.Contains("--recipes")?"菜肴":"生物");
                };
                var registered=ThreadPool.RegisterWaitForSingleObject(signal, delegate {
                    w.Dispatcher.BeginInvoke(new Action(delegate {if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal; w.Activate();}));
                },null,Timeout.Infinite,false);
                int result=app.Run(w); registered.Unregister(null); return result;
            }
        } catch(Exception ex) {MessageBox.Show(ex.GetBaseException().Message,"资源地图启动失败");return 1;}
    }
}
