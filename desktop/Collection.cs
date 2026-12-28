using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;
using Json = System.Collections.Generic.Dictionary<string,object>;

public partial class Launcher {
    CollectionHub collection;
    static BitmapImage ScenePicture(){
        var picture=new BitmapImage();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Collection.png")){
            picture.BeginInit();picture.CacheOption=BitmapCacheOption.OnLoad;picture.StreamSource=stream;picture.EndInit();
        }
        picture.Freeze();return picture;
    }
    void OpenCollection(string start){
        if(collection!=null){
            var current=collection.Dialog;
            if(current.WindowState==WindowState.Minimized)current.WindowState=WindowState.Normal;
            current.Activate();return;
        }
        var hub=new CollectionHub(this);collection=hub;
        var area=SystemParameters.WorkArea;double scale=Math.Min(1.08,Math.Min((area.Width-56)/1120,(area.Height-90)/640));
        hub.Dialog=new Window{Title="万象收藏",Owner=Window.GetWindow(view),Content=new Viewbox{Child=hub.Frame},
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Width=1120*scale+16,Height=640*scale+39,
            MinWidth=700,MinHeight=420,Background=ColorOf("#F9F3DD")};
        hub.Dialog.PreviewKeyDown+=hub.Keys;
        hub.Dialog.Closed+=delegate {hub.Stop();collection=null;};
        hub.Dialog.Show();hub.Navigate(start);
    }

    public partial class CollectionHub {
        readonly Launcher owner;
        public readonly Grid Frame=new Grid{Width=1120,Height=640};
        public Window Dialog;
        public readonly Grid Scene;
        public Guide Book;
        public Neighbors Friends;
        public readonly PictureViewer Viewer;
        public readonly List<Entry> Items=new List<Entry>();
        public List<Entry> Filtered=new List<Entry>();
        readonly Dictionary<string,TextBlock> badges=new Dictionary<string,TextBlock>();

        readonly HashSet<string> found=new HashSet<string>();
        readonly DispatcherTimer poll=new DispatcherTimer {Interval=TimeSpan.FromSeconds(5)};

        readonly TextBox query;
        readonly StackPanel tiles;
        readonly Canvas desk;
        const string All="全部收藏", Snow="沐雪季生物";
        const string Brown="#392D28", Ivory="#FFFBE1";
        static readonly string[] Names={"植物","家具","生物","杂物","服饰","菜肴"};
        string category="";bool setting,refreshing;
        int unlocked=-1;
        Entry chosen;
        public string Route {get;private set;}
        bool showingProfile;
        public T GetEl<T>(string name) where T:class{return (T)Scene.FindName(name);}
        public Button Btn(string name){return GetEl<Button>(name);}
        TextBlock Text(string name){return GetEl<TextBlock>(name);}
        void Click(string key,Action action){Btn(key).Click+=delegate{action();};}
        static TextBlock Caption(string label,int size,string color,bool bold=false){
            return new TextBlock{Text=label,Foreground=ColorOf(color),FontSize=size,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        }
        static string Kind(Entry item){
            if(item.Category=="recipe")return "菜肴";
            if(item.Category=="fish"||item.Category=="coast"||item.Category=="insect")return "生物";
            return item.Category;
        }
        public CollectionHub(Launcher app){
            owner=app;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Collection.xaml")) Scene=(Grid)XamlReader.Load(stream);
            desk=GetEl<Canvas>("Desk");query=GetEl<TextBox>("Query");tiles=GetEl<StackPanel>("Tiles");
            GetEl<Image>("Background").Source=ScenePicture();GetEl<Image>("Portrait").Source=Portrait("yunguo.png",96);
            Viewer=new PictureViewer(Scene,()=>Btn("ToList").Focus());
            LoadIndex();FindLinks();LoadGrowing();LoadCrafting();

            MakeDesk();
            Click("Friends",()=>Navigate("友邻"));SetupBrowse();
            Click("Next",()=>Step(1));Click("Previous",()=>Step(-1));

            BindPicture();

            poll.Tick+=delegate {UpdateStars();};Home();
        }
        void LoadIndex(){
            string dir=Path.Combine(Assets,"collection");
            Json data=owner.json.Deserialize<Json>(File.ReadAllText(Path.Combine(dir,"index.json")));
            foreach(Json row in (System.Collections.IEnumerable)data["entries"]){
                string file=Path.GetFileName(Get(row,"icon")),p=Path.Combine(dir,"images",file);
                var fields=row["details"] as Json;
                Items.Add(new Entry{Id=Get(row,"id"),Data=row,Name=Get(row,"name"),Category=Get(row,"category"),Group=Get(row,"group"),
                    ImagePath=File.Exists(p)?p:Icon(file),Description=Get(row,"description")+" "+String.Join(" ",fields.Values)});
            }
            Items.AddRange(owner.creatures);Items.AddRange(owner.dishes);
            Text("Total").Text=Items.Count+" 项";
            Json people=owner.json.Deserialize<Json>(File.ReadAllText(Path.Combine(Assets,"state","neighbors.json")));
            foreach(Json row in (System.Collections.IEnumerable)people["entries"])
                Items.Add(new Entry{Data=row,Id="friend-"+Get(row,"en"),Category="友邻",Name=Get(row,"name"),Group=Get(row,"stage"),
                    ImagePath=Path.Combine(Assets,"neighbors",Path.GetFileName(Get(row,"file"))),Description=String.Join(" ",row.Values)});
        }
        void AddAt(FrameworkElement child,int x,int y){Canvas.SetLeft(child,x);Canvas.SetTop(child,y);desk.Children.Add(child);}
        Button Hot(string name,int x,int y,int w,int h,Action click){
            var key=new Button{Background=Brushes.Transparent,Width=w,Height=h,Padding=new Thickness(0),ToolTip=name};
            AutomationProperties.SetName(key,name);key.Click+=delegate{click();};AddAt(key,x,y);return key;
        }
        void Category(string name,int x,int y,int left,int top,int width,int height){
            var title=Caption(name,30,Ivory,true);title.HorizontalAlignment=HorizontalAlignment.Center;
            var tag=new Border{Width=110,Height=50,CornerRadius=new CornerRadius(21),Background=ColorOf(Brown),Child=title};
            AddAt(tag,x-2,y-3);
            var count=Caption("",17,"#FFE591",true);count.HorizontalAlignment=HorizontalAlignment.Center;badges[name]=count;
            var progress=new Border{Width=171,Height=31,Background=ColorOf("#493830"),CornerRadius=new CornerRadius(16),Child=count};
            AddAt(progress,x,y+46);
            var key=Hot(name,left,top,width,height,()=>Navigate(name));
            key.MouseEnter+=delegate{tag.Background=ColorOf("#724322");title.Foreground=ColorOf("#FFE69C");};
            key.MouseLeave+=delegate{tag.Background=ColorOf(Brown);title.Foreground=ColorOf(Ivory);};
        }
        void MakeDesk(){
            Category("植物",533,196,403,67,309,226);Category("杂物",966,201,761,90,390,195);
            Category("家具",198,437,163,293,239,226);Category("服饰",820,352,661,285,346,162);
            Category("生物",547,496,403,369,322,208);Category("菜肴",943,530,748,447,374,170);
            Hot(Snow,943,7,169,54,()=>Navigate(Snow));Hot("搜索全部收藏（Ctrl+F）",1122,11,51,51,()=>Navigate(All));
            Hot("关闭万象收藏",1183,10,64,53,()=>{if(Dialog!=null)Dialog.Close();});
        }
        void Progress(){
            foreach(var name in Names){
                if(name=="生物"){
                    int total=owner.creatures.Count;
                    badges[name].Text=unlocked<0?"未同步  /  "+total:(100*unlocked/Math.Max(1,total))+"%   "+unlocked+"/"+total;
                    continue;
                }
                int count=Items.Count(item=>Kind(item)==name);
                badges[name].Text="共 "+count+(name=="菜肴"?" 道":" 项");
            }
        }
        public void SetProgress(Json stars){
            found.Clear();int count=0,known=0;foreach(var e in owner.creatures){int star;if(int.TryParse(Get(stars,e.Id),out star)){known++;if(star>0){count++;found.Add(e.Id);}}}
            unlocked=known==0?-1:count;Progress();
        }
        async void UpdateStars(){
            if(refreshing)return;refreshing=true;
            try{
                var file=Path.Combine(Assets,"state","star_map.json");
                if(owner.online)SetProgress(await owner.Request("api/stars"));
                else if(File.Exists(file))SetProgress(owner.json.Deserialize<Json>(File.ReadAllText(file)));
            }catch(Exception){unlocked=-1;Progress();}finally{refreshing=false;}
        }
        void Mount(Grid page,string route){
            Stop();Route=route;Frame.Children.Clear();Frame.Children.Add(page);
            if(Dialog!=null)Dialog.Title=route=="首页"?"万象收藏":"万象收藏 · "+route;
        }
        public void Stop(){poll.Stop();if(Book!=null)Book.Poll.Stop();}
        void Layers(bool home,bool detail){
            showingProfile=detail;
            GetEl<Viewbox>("Home").Visibility=home?Visibility.Visible:Visibility.Collapsed;
            GetEl<Grid>("Browse").Visibility=home||detail?Visibility.Collapsed:Visibility.Visible;
            GetEl<Grid>("Profile").Visibility=detail?Visibility.Visible:Visibility.Collapsed;
        }
        public void Home(){
            if(Viewer.IsOpen)Viewer.Close();
            giftMode=false;guideOffsets.Clear();parents.Clear();category="";chosen=null;Layers(true,false);Mount(Scene,"首页");Progress();UpdateStars();Btn("Friends").Focus();
            if(Dialog!=null)poll.Start();
        }
        void ShowBook(bool recipe,Action exit){
            if(Book==null)Book=new Guide(owner,recipe);else Book.ShowBook(recipe);
            Book.Exit=exit;Mount(Book.Page,recipe?"菜肴":"生物");
            if(!recipe){if(Dialog!=null)Book.Poll.Start();Book.Sync();}
        }
        void ShowFriends(Action exit){
            Friends=new Neighbors(owner);Friends.Close=exit;ReturnFriends();
        }
        void ReturnFriends(){Mount(Friends.Page,"友邻");}
        readonly Dictionary<string,Entry> giftIndex=new Dictionary<string,Entry>();
        readonly Dictionary<Entry,List<Entry>> components=new Dictionary<Entry,List<Entry>>();
        readonly Stack<Entry> parents=new Stack<Entry>();
        readonly Dictionary<Entry,Json> metadata=new Dictionary<Entry,Json>();
        bool giftMode;
        List<Entry> gifts;
        public Entry SelectedItem {get{return chosen;}}
        public Entry ResolveGift(string name){return giftIndex[name.Trim()];}
        public List<Entry> Parts(Entry set){return components[set];}
        static string Field(Entry item,string key){return Get((Json)item.Data["details"],key);}
        void FindLinks(){
            var data=owner.json.Deserialize<Json>(File.ReadAllText(Path.Combine(Assets,"collection","set-info.json")));
            var notes=(Json)data["info"];
            var singles=Items.Where(i=>!Flag(i.Data,"supplemental") && i.Category!="友邻").ToList();
            foreach(Json row in (System.Collections.IEnumerable)data["extra"])
                singles.Add(new Entry{Id=Get(row,"id"),Data=row,Name=Get(row,"name"),ImagePath=Icon(Get(row,"icon")),Group=Get(row,"group"),Category=Get(row,"category")});
            foreach(var item in Items.Where(i=>Flag(i.Data,"supplemental"))){
                components[item]=singles.Where(i=>i.Category==item.Category && Field(i,"所属"+item.Group)==item.Name).ToList();
            }
            foreach(var item in singles.Concat(components.Keys)){
                string key=item.Name;
                if(item.Group=="套装" && notes.ContainsKey(key+"（套装）"))key+="（套装）";
                if(key=="果果乐实验箱")key+="（装饰物）";
                if(notes.ContainsKey(key) && !(key=="竹子" && item.Category=="植物"))metadata[item]=(Json)notes[key];
            }
            foreach(var friend in Items.Where(i=>i.Category=="友邻")){
                foreach(string name in friend.Field("love").Split('、')){
                    var match=singles.Single(i=>i.Name==name && (name!="竹子" || i.Category=="杂物"));
                    giftIndex[name]=match;
                }
            }
        }
        public void Gift(Entry e){
            gifts=Get(Friends.Current,"love").Split('、').Select(ResolveGift).ToList();
            giftMode=true;parents.Clear();OpenItem(e);
        }
        void LeaveDetail(){
            if(parents.Count>0){
                var previous=parents.Pop();OpenItem(previous);
                if(previous.Category=="植物" && guideOffsets.Count>0){
                    var info=GetEl<ScrollViewer>("Info");info.UpdateLayout();info.ScrollToVerticalOffset(guideOffsets.Pop());
                }
                return;
            }
            if(giftMode){giftMode=false;Layers(false,false);ReturnFriends();return;}
            ToGrid();
        }

        public void Navigate(string name){
            if(name=="" || name=="首页"){Home();return;}
            if(name=="生物"||name=="菜肴"){ShowBook(name=="菜肴",Home);return;}
            if(name=="友邻"){ShowFriends(Home);return;}
            StartBrowse(name);
        }

        IEnumerable<Entry> Scope(){
            if(category==All)return Items;
            if(category==Snow)return owner.creatures.Where(e=>e.Field("region").Contains("沐雪"));
            return Items.Where(e=>Kind(e)==category);
        }
        public static BitmapSource ImageFor(Entry e,int limit){
            if(Kind(e)=="生物"||Kind(e)=="菜肴")return Art.Picture(e,false,true);
            var path=e.ImagePath;
            if(e.Group=="套装"){
                var preview=Path.Combine(Assets,"collection","outfits",Path.GetFileName(path));
                if(File.Exists(preview))path=preview;
            }
            var source=new BitmapImage();source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;
            if(limit>0)source.DecodePixelWidth=limit;source.UriSource=new Uri(path);source.EndInit();source.Freeze();return source;
        }


        public void Keys(object sender,KeyEventArgs e){
            if(Book!=null && Frame.Children.Contains(Book.Page)){Book.KeyDown(sender,e);return;}
            if(Friends!=null && Frame.Children.Contains(Friends.Page)){Friends.Keys(sender,e);return;}
            if(Viewer.HandleKey(e))return;
            if(e.Key==Key.Escape){if(showingProfile)LeaveDetail();else if(Route!="首页")Back();else if(Dialog!=null)Dialog.Close();}
            else if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){
                if(giftMode)return;
                if(Route=="首页")Navigate(All);
                else if(showingProfile){parents.Clear();ToGrid();}
                if(!Searching)Search(true);else {query.Focus();query.SelectAll();}
            }
            else if(showingProfile && (e.Key==Key.Left||e.Key==Key.Right))Step(e.Key==Key.Left?-1:1);
            else if(!showingProfile && Route!="首页" && (e.Key==Key.PageUp||e.Key==Key.PageDown))Turn(e.Key==Key.PageUp?-1:1);
            else if(query.IsKeyboardFocused && e.Key==Key.Enter && Filtered.Count>0)OpenItem(Filtered[0]);
            else return;e.Handled=true;
        }
    }
}
