using System;
using System.Collections.Generic;
using File = System.IO.File;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Automation;
using Json = System.Collections.Generic.Dictionary<string,object>;

public partial class Launcher {
    // Preserve the visible order in the supplied recordings. The catalog itself
    // only describes cookware, so use stable recipe IDs for the dish sections.
    static readonly Dictionary<string,int[]> Meals = new Dictionary<string,int[]> {
        {"炒菜", new int[] {29, 36, 38, 40, 43, 46, 47, 75, 96}},
        {"炖菜", new int[] {28, 31, 49, 50, 51, 59, 61, 64, 66, 67, 68, 77, 89, 95}},
        {"烧烤", new int[] {300, 301, 302, 305, 306, 307, 310, 311, 314, 320, 321, 333}},
        {"汤羹", new int[] {27, 32, 37, 41, 52, 54, 65, 73, 76, 82, 90, 91, 504}},
        {"甜点", new int[] {48, 56, 57, 60, 80, 97, 98, 99, 312, 313, 315, 316, 318, 322, 323, 325, 326, 327, 328, 330, 331, 334, 336, 337, 338, 339, 340, 341}},
        {"饮品", new int[] {24, 25, 26, 69, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118, 119}},
        {"炸物", new int[] {53, 55, 58, 83, 324, 335}},
        {"主食", new int[] {30, 33, 34, 35, 39, 42, 44, 45, 62, 63, 70, 71, 72, 74, 78, 79, 81, 84, 85, 86, 87, 88, 92, 93, 94, 303, 304, 308, 309, 317, 319, 329, 332, 500, 501, 502, 503, 505, 506, 507, 508}},
    };
    static string MealGroup(string id) {
        if(id.StartsWith("21400")) return "奇迹盛宴";
        if(id=="2140101") return "主食";
        int code;
        if(id.StartsWith("211") && int.TryParse(id.Substring(3),out code))
            foreach(var group in Meals) if(group.Value.Contains(code)) return group.Key;
        return "其他菜肴";
    }
    static string CreatureGroup(Entry e) {
        string area=e.Field("spawn_area"), galaxy=e.Field("spawn_galaxy");
        bool fish=e.Category=="fish", bug=e.Category=="insect";
        if(e.Field("region").Contains("沐雪")) return (fish?(area=="海岸"?"鱼跃海渊":"鱼跃河川"):bug?"虫鸣山林":"潮间拾趣")+"·沐雪";
        if(bug){
            var season=e.Field("spawn_season");
            if(season.Contains("冬"))return "冬日虫语";
            if(season.Contains("春"))return "虫鸣春晓";
            if(season=="夏")return "盛夏虫鸣";
        }
        if(galaxy!="全地区") {
            string part=galaxy.Replace("星海·","");
            if(galaxy.StartsWith("星海")) return (fish?"星屿之沧":bug?"虫舞星屿":"星屿潮汐")+(part=="星海"?"":"（"+part+"）");
            return (fish?"鱼游四海":bug?"山野虫鸣":"浅滩生灵")+"（"+part+"）";
        }
        bool annual=e.Field("spawn_season")=="全年";
        if(fish) return (annual?"鱼游四季":"季节游鱼")+(area=="海岸"?"·海洋":"·淡水");
        if(bug) return "四季虫歌"+(area=="空中"||area=="河流"?"·高空":area=="树上"?"·树上":"·地面");
        return annual?"四季潮间带":"潮汐物语";
    }

    public class Tile {
        public string Name {get;set;}
        public BitmapSource Picture {get;set;}
        public double PictureOpacity {get;set;}
        public string Mark {get;set;}
        public Brush MarkBrush {get;set;}
        public Color Tint {get;set;}
    }

    public partial class Guide {
        readonly Launcher host;
        public readonly Grid Page;
        public Action Exit;
        public Action ReturnFromLink;
        public readonly DispatcherTimer Poll = new DispatcherTimer { Interval=TimeSpan.FromSeconds(5) };
        readonly TextBox query;
        readonly ScrollViewer list;
        readonly StackPanel sections;
        public List<Entry> Visible = new List<Entry>();
        readonly HashSet<string> folded = new HashSet<string>();
        readonly Dictionary<string,int> stars=new Dictionary<string,int>();
        readonly Dictionary<string,double> offsets=new Dictionary<string,double>();
        readonly Dictionary<Entry,Button> buttons=new Dictionary<Entry,Button>();
        // The dish order and cookware filter change only on explicit menu actions.
        // Keep the existing WPF templates mounted while typing.
        readonly List<Action<string>> dishFilters=new List<Action<string>>();
        StackPanel emptyResult;
        static readonly string[] Tabs={"fish","insect","coast"}, Labels={"水生生物","陆地生物","海岸生物"}, TabNames={"FishTab","BugTab","CoastTab"};
        static readonly string[] Filters={"全部生物","已解锁","未解锁"}, Utensils={"全部厨具","煮锅","烤箱","榨汁机","特殊烹饪"};
        static readonly string[] Sorts={"默认顺序","名称顺序","品质优先","星级优先"};
        static readonly Brush Ink=ColorOf("#45382D"), Cream=ColorOf("#FFFAE3"), Gold=ColorOf("#FFD466");
        string sectionKey {get {return cooking?"recipes":Tabs[tab];}}
        bool cooking, syncing, updating, grouped=true;
        int tab, filter, sort, infoTab;
        public Entry Selected;
        public readonly PictureViewer Viewer;
        public T El<T>(string name) where T:class { return (T)Page.FindName(name); }
        public Button B(string name){return El<Button>(name);}
        TextBlock T(string name){return El<TextBlock>(name);}
        void Show(string name,bool show){El<UIElement>(name).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
        bool Shown(string name){return El<UIElement>(name).Visibility==Visibility.Visible;}
        int Stars(Entry item){int n;return stars.TryGetValue(item.Id,out n)?n:0;}
        bool Synced { get {return !cooking && stars.Count>0;} }
        static Color C(string hex){return (Color)ColorConverter.ConvertFromString(hex);}
        static LinearGradientBrush Fade(string top,string bottom,double end=1.0) {
            return new LinearGradientBrush(C(top), C(bottom), new Point(0,0), new Point(0,end));
        }
        static TextBlock Label(string text,double size,Brush color,bool bold=false){
            return new TextBlock { Text=text,FontSize=size,FontWeight=bold?FontWeights.Bold:FontWeights.Normal, Foreground=color,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center };
        }
        void Click(string name, Action action){ B(name).Click+=delegate {action();}; }
        public Guide(Launcher launcher,bool recipe){
            host=launcher;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Handbook.xaml")) Page=(Grid)XamlReader.Load(stream);
            query=El<TextBox>("Query");list=El<ScrollViewer>("List");sections=El<StackPanel>("Sections");
            for(int i=0;i<3;i++){int index=i;Click(TabNames[i],()=>Switch(index));}
            Click("FindItem",Search); Click("Return",Back); Click("Sort",()=>Options(false));Click("Progress",()=>Options(true));
            Click("Previous",()=>Step(-1)); Click("Next",()=>Step(1));
            Click("Basics",()=>Info(0));Click("Record",()=>Info(1));Click("About",()=>Info(2));
            query.TextChanged+=delegate {
                if(updating)return;
                if(cooking) FilterDishes(query.Text.Trim(),0); else Render(0);
            };
            Page.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){
                if(Shown("Options") && !El<Border>("Options").IsMouseOver && !B("Sort").IsMouseOver && !B("Progress").IsMouseOver) Show("Options",false);
            };
            Viewer=new PictureViewer(Page,()=>B("ExpandArt").Focus());
            Click("ExpandArt",()=>{
                if(Selected!=null) Viewer.Open(Selected.Name,Art.Picture(Selected,false,true));
            });
            SetupPantry(); Poll.Tick+=delegate {Sync();}; ShowBook(recipe);
        }
        public void ShowBook(bool recipe){
            ReturnFromLink=null;
            if(Viewer.IsOpen)Viewer.Close();
            Show("Pantry",false); cooking=recipe; Selected=null;tab=filter=sort=0;grouped=true;folded.Clear();offsets.Clear();

            Show("Kinds",!recipe);Show("IndexPage",true);Show("DetailPage",false);Show("Options",false);Show("QueryBox",false);
            El<Rectangle>("Wash").Fill=Fade(recipe?"#E4BB80":"#83D9AE","#F7F6E5",.25);
            El<Path>("Wave").Fill=ColorOf(recipe?"#D9AE70":"#84D5AC");
            B("Progress").Background=ColorOf(recipe?"#99581E":"#21785F");
            T("Hint").Text=recipe?"搜索菜名、食材或厨具":"跨分类搜索生物或栖息地";
            updating=true;query.Clear();updating=false; Render(0);
        }
        public async void Sync(){
            if(syncing || cooking) return;
            syncing=true;
            try {
                Json data;
                if(host.online) data=await host.Request("api/stars");
                else {
                    var local=System.IO.Path.Combine(Assets,"state","star_map.json");
                    if(!File.Exists(local)) return;
                    data=host.json.Deserialize<Json>(File.ReadAllText(local));
                }
                if(!cooking && data!=null) SetStars(data);
            } catch(Exception) { /* The handbook also works without a running service. */ }
            finally {syncing=false;}
        }
        public void SetStars(Json data){
            var values=new Dictionary<string,int>();
            foreach(var item in host.creatures){int n;if(int.TryParse(Get(data,item.Id),out n)) values[item.Id]=n;}
            if(stars.Count==values.Count && values.All(p=>stars.ContainsKey(p.Key) && stars[p.Key]==p.Value)) return;
            stars.Clear();foreach(var kv in values)stars.Add(kv.Key,kv.Value);
            if(!Synced)filter=0;
            var old=Selected; Render(list.VerticalOffset);
            if(old!=null){if(Visible.Contains(old))Detail(old);else ToIndex();}
        }
        void Switch(int index){
            if(query.Text.Length==0)offsets[sectionKey]=list.VerticalOffset;tab=index;
            updating=true;query.Clear();updating=false;Show("QueryBox",false);Show("Options",false);
            double y;offsets.TryGetValue(sectionKey,out y);Render(y);
        }
        void Search(){
            if(Selected!=null)ToIndex();Show("Options",false);
            if(Shown("QueryBox")){query.Clear();Show("QueryBox",false);B("FindItem").Focus();return;}
            Show("QueryBox",true);query.Focus();query.SelectAll();
        }
        void Back(){
            if(Shown("Options"))Show("Options",false);
            else if(Selected!=null)ToIndex();
            else if(Shown("QueryBox"))Search();
            else if(Exit!=null)Exit();
        }
        public void KeyDown(object sender,KeyEventArgs ev){
            if(Viewer.HandleKey(ev))return;
            if(Shown("Pantry")){
                var search=El<TextBox>("MaterialQuery");
                if(ev.Key==Key.Escape)HidePantry();
                else if(ev.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();}
                else if(!search.IsKeyboardFocused && (ev.Key==Key.Left || ev.Key==Key.Right))SelectSlot(slot+(ev.Key==Key.Left?-1:1));
                else return;
                ev.Handled=true;return;
            }
            if(ev.Key==Key.Escape)Back();
            else if(ev.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){if(Shown("QueryBox")&&Selected==null){query.Focus();query.SelectAll();}else Search();}
            else if(Selected!=null && (ev.Key==Key.Left||ev.Key==Key.Right))Step(ev.Key==Key.Left?-1:1);
            else if(query.IsKeyboardFocused && ev.Key==Key.Enter && Visible.Count>0)Detail(Visible[0]);
            else return;ev.Handled=true;
        }
        void Options(bool filters){
            var panel=El<StackPanel>("Choices"); var box=El<Border>("Options");
            var side=filters?HorizontalAlignment.Left:HorizontalAlignment.Right;
            if(Shown("Options") && box.HorizontalAlignment==side){Show("Options",false);return;}
            box.HorizontalAlignment=side;box.Margin=new Thickness(60,0,60,68);
            panel.Children.Clear();Show("Options",true);
            if(filters && !cooking && !Synced){
                panel.Children.Add(Label("还没有同步收藏进度。抓取后可按解锁状态筛选，现在可查看全部资料。",15,Ink));return;
            }
            var choices=filters?(cooking?Utensils:Filters):Sorts.Take(cooking?3:4).ToArray();
            for(int i=0;i<choices.Length;i++){
                int index=i;bool active=(filters?filter:sort)==index;
                var option=new Button { Content=choices[i], Foreground=Ink,Background=active?Gold:Brushes.Transparent,Margin=new Thickness(0,2,0,2) };
                option.Click+=delegate {if(filters)filter=index;else sort=index;Show("Options",false);Render(0);};panel.Children.Add(option);
            }
            if(!filters){
                var group=new Button{Content=grouped?"取消分组":"按类别分组",Margin=new Thickness(0,8,0,0)};
                group.Click+=delegate{grouped=!grouped;Show("Options",false);Render(0);};panel.Children.Add(group);
            }
        }
        static int Rank(Entry e){return e.Field("quality")=="gold"?2:e.Field("quality")=="purple"?1:0;}
        static string Secondary(Entry e){return e.Category=="fish"?"水生生物":e.Category=="insect"?"陆地生物":"海岸生物";}
        string CountText(List<Entry> items){return Synced ? items.Count(e=>Stars(e)>0)+"/"+items.Count : items.Count+(cooking?" 道":" 种");}
        public void Render(double offset){
            string q=query.Text.Trim();bool searching=q.Length>0;Show("Hint",!searching);
            for(int i=0;i<Tabs.Length;i++){bool selected=!searching&&tab==i;B(TabNames[i]).Background=selected?Gold:Brushes.Transparent;B(TabNames[i]).Foreground=selected?Ink:Cream;}
            var scope=cooking?host.dishes:host.creatures.Where(e=>searching||e.Category==Tabs[tab]).ToList();
            string heading=cooking?"菜肴":searching?"全部生物":Labels[tab];
            T("Kind").Text=cooking?"岛屿手册":"生物";T("Heading").Text=heading+"   "+CountText(scope);
            B("Progress").Content=cooking?Utensils[filter]+"   /   "+scope.Count+" 道":Synced?Filters[filter]+"   ·   已收集 "+CountText(scope):"全部生物   ·   进度未同步";
            T("SortLabel").Text=(grouped?"分组":"平铺")+"  /  "+Sorts[sort];
            IEnumerable<Entry> selectedItems=scope;
            if(!cooking && searching)selectedItems=selectedItems.Where(e=>MatchesQuery(e,q));
            if(filter>0)selectedItems=selectedItems.Where(e=>cooking?e.Field("method")==Utensils[filter]:(Stars(e)>0)==(filter==1));
            sections.Children.Clear();buttons.Clear();Visible.Clear();dishFilters.Clear();emptyResult=null;
            foreach(var g in selectedItems.GroupBy(e=>grouped?e.Group:"全部条目")){
                IEnumerable<Entry> entries=g;
                if(sort==1)entries=entries.OrderBy(e=>e.Name,StringComparer.Create(new System.Globalization.CultureInfo("zh-CN"),false));
                if(sort==2)entries=entries.OrderByDescending(Rank);
                if(sort==3)entries=entries.OrderByDescending(Stars);
                var items=entries.ToList();
                if(!cooking)Visible.AddRange(items);
                AddGroup(g.Key,items,searching);
            }
            if(cooking)FilterDishes(q,offset);else FinishResults(searching,offset);
        }
        static bool MatchesQuery(Entry e,string q){
            return q.Length==0 || e.Description.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
        }
        void FilterDishes(string q,double offset){
            Show("Hint",q.Length==0);
            Visible.Clear();
            foreach(var apply in dishFilters)apply(q);
            FinishResults(q.Length>0,offset);
        }
        void FinishResults(bool searching,double offset){
            T("Matches").Text=searching||filter!=0?"找到 "+Visible.Count+" 条":"";
            if(Visible.Count==0 && emptyResult==null){
                emptyResult=new StackPanel();
                var empty=Label("没有匹配的条目",22,Ink,true);empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=new Thickness(0,142,0,21);emptyResult.Children.Add(empty);
                var clear=new Button{Content="清空搜索与筛选",HorizontalAlignment=HorizontalAlignment.Center,Padding=new Thickness(26,9,26,9)};
                clear.Click+=delegate{
                    filter=0;updating=true;query.Clear();updating=false;Show("QueryBox",false);Render(0);
                };
                emptyResult.Children.Add(clear);sections.Children.Add(emptyResult);
            }
            if(emptyResult!=null)emptyResult.Visibility=Visible.Count==0?Visibility.Visible:Visibility.Collapsed;
            list.ScrollToVerticalOffset(offset);
        }
        void AddGroup(string title,List<Entry> entries,bool searching){
            string key=sectionKey+"/"+title;
            var row=new DockPanel{Width=950};
            var triangle=new Path{Data=Geometry.Parse("M1,10 Q0,8 8,1 Q16,8 15,10 Z"),Fill=Cream,Stretch=Stretch.Uniform,Width=14,RenderTransformOrigin=new Point(.5,.5)};
            row.Children.Add(new Border{Background=Ink,Width=26,Height=26,CornerRadius=new CornerRadius(13),Child=triangle,Margin=new Thickness(0,0,9,0)});
            bool winter=title.Contains("沐雪");
            row.Children.Add(new Border{Background=winter?ColorOf("#4A82B9"):Brushes.Transparent,CornerRadius=new CornerRadius(14),Padding=new Thickness(winter?13:0,2,9,2),Child=Label(title,16,winter?Brushes.White:Ink,true)});
            var count=Label(CountText(entries),14,ColorOf("#635A44"),true);count.Margin=new Thickness(8,0,0,0);row.Children.Add(count);
            var end=new Path {Fill=Ink,Stretch=Stretch.Uniform,Height=23,Width=26,Margin=new Thickness(10,0,0,0),Data=Geometry.Parse("M2,10 L2,6 H7 C0,-1 10,-2 13,5 C17,-2 27,-1 19,6 H24 V11 H14 V7 H12 V11 H2 Z M9,5 H12 Q7,0 9,5 M14,5 H18 Q19,0 14,5 M4,13 H12 V23 H4 Z M14,13 H22 V23 H14 Z")};
            DockPanel.SetDock(end,Dock.Right);row.Children.Add(end);
            var dots=new Line{X1=0,X2=900,Stretch=Stretch.Fill,VerticalAlignment=VerticalAlignment.Bottom,Stroke=ColorOf("#948970"),StrokeDashArray=new DoubleCollection{1,2},StrokeThickness=1.5,Margin=new Thickness(12,0,0,4)};row.Children.Add(dots);
            var header=new Button{Background=Brushes.Transparent,Content=row,Margin=new Thickness(0,2,0,5),ToolTip="展开或收起"+title};
            AutomationProperties.SetName(header,title+" "+CountText(entries));sections.Children.Add(header);
            var wrap=new WrapPanel {Width=984,ItemWidth=164,ItemHeight=163};
            // Fixed WrapPanel slots reserve space even for Collapsed children.
            if(cooking)wrap.ItemWidth=wrap.ItemHeight=double.NaN;
            foreach(var item in entries){
                int n=Stars(item);string quality=item.Field("quality");
                string tint=quality=="gold"?"#ECD088":quality=="purple"?"#D4BEDD":quality=="green"?"#A7D7CD":"#DCD8C6";
                string mark=cooking?item.Field("difficulty"):!Synced?item.Field("level_label"):n>0?new string('◆',Math.Min(3,n)):"未解锁";
                bool locked=Synced && n==0;
                var tile=new Tile {Name=item.Name,Picture=Art.Picture(item,locked,false),
                    PictureOpacity=locked ? 0.72:1.0, Mark=mark,
                    MarkBrush=ColorOf(locked?"#494849":!cooking && n>0?"#915606":"#655B46"),
                    Tint=C(locked?"#CBC9C4":tint)};
                var button=new Button {Content=tile, ContentTemplate=(DataTemplate)Page.Resources["Tile"], Background=Brushes.Transparent, Padding=new Thickness(0),Margin=new Thickness(3,1,3,1), ToolTip=item.Name+" · "+(cooking?item.Field("ingredients"):item.Field("spawn_area")) };
                AutomationProperties.SetName(button,item.Name+" "+mark);
                if(cooking){button.Width=158;button.Height=161;} // 164 x 163 including margins
                button.Click+=delegate {Detail(item);};buttons[item]=button;wrap.Children.Add(button);
            }
            Action<bool> expand=open=>{wrap.Visibility=open?Visibility.Visible:Visibility.Collapsed;triangle.RenderTransform=new RotateTransform(open?0:180);};
            if(cooking){
                dishFilters.Add(q=>{
                    int matches=0;
                    foreach(var entry in entries){
                        bool match=MatchesQuery(entry,q);
                        var button=buttons[entry];
                        var visibility=match?Visibility.Visible:Visibility.Collapsed;
                        if(button.Visibility!=visibility)button.Visibility=visibility;
                        if(match){Visible.Add(entry);matches++;}
                    }
                    header.Visibility=matches>0?Visibility.Visible:Visibility.Collapsed;
                    count.Text=matches+" 道";
                    AutomationProperties.SetName(header,title+" "+count.Text);
                    expand(matches>0 && (q.Length>0 || !folded.Contains(key)));
                });
            }else expand(searching||!folded.Contains(key));
            header.Click+=delegate{bool open=wrap.Visibility!=Visibility.Visible;if(open)folded.Remove(key);else folded.Add(key);expand(open);};
            sections.Children.Add(wrap);
        }
        public void ToIndex(){
            if(ReturnFromLink!=null){var back=ReturnFromLink;ReturnFromLink=null;back();return;}
            Entry selected=Selected;Selected=null;Show("IndexPage",true);Show("DetailPage",false);
            if(selected!=null && buttons.ContainsKey(selected)){
                var b=buttons[selected];var wrap=(WrapPanel)b.Parent;
                if(wrap.Visibility!=Visibility.Visible){var i=sections.Children.IndexOf(wrap);if(i>0)((Button)sections.Children[i-1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
                b.Focus();b.BringIntoView();
            }
        }
        public void Step(int change){
            int i=Visible.IndexOf(Selected);if(i<0||Visible.Count==0)return;
            Detail(Visible[(i+change+Visible.Count)%Visible.Count]);
        }
        public void Detail(Entry e){
            if(Selected==null)infoTab=0;Selected=e; Show("Options",false);Show("IndexPage",false);Show("DetailPage",true);
            B("Previous").IsEnabled=B("Next").IsEnabled=Visible.Count>1;
            Show("DishDetail",cooking);Show("BioDetail",!cooking);Show("Print",cooking);
            var detail=El<Grid>("DetailPage");var art=El<Image>("Art");
            string green=e.Category=="insect"?"#597634":e.Category=="fish"?"#397969":"#347083";
            detail.Background=cooking?Fade("#E9D098","#F4F0D9",.72):Fade(green,e.Category=="insect"?"#D1E5A1":"#D4EBD3",.82);
            El<Grid>("Showcase").Margin=cooking?new Thickness(0,0,480,0):new Thickness(0,0,0,182);
            var source=Art.Picture(e,false,true);
            art.Source=e.HasHD ? Art.Trim(source) : source;
            art.Width=e.HasHD ? (cooking?421:475) : 210;
            art.Height=e.HasHD ? (cooking?380:344) : 182;
            var shadow=El<Ellipse>("ArtShade");
            double height=Math.Min(art.Height,art.Width*art.Source.Height/art.Source.Width);
            shadow.Margin=new Thickness(0,height+33,0,0);
            if(SystemParameters.ClientAreaAnimation){
                art.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.55,1,TimeSpan.FromMilliseconds(145)));
                var movement=new TranslateTransform();art.RenderTransform=movement;
                movement.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(12,0,TimeSpan.FromMilliseconds(210)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            }
            if(cooking)Dish(e);else Bio(e);
        }
        static Border Badge(string text,Brush back,Brush fore){
            return new Border{CornerRadius=new CornerRadius(12),Padding=new Thickness(12,3,12,3),Background=back,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,9,4),Child=Label(text,14,fore,true)};
        }
        void Dish(Entry e){
            var side=El<StackPanel>("DishText");side.Children.Clear();
            side.Children.Add(Label(e.Number.ToString("000")+"    /    "+e.Group,15,Ink,true));
            side.Children.Add(Label(e.Name,29,Ink,true));
            var tags=new StackPanel{Orientation=Orientation.Horizontal};
            tags.Children.Add(Badge(e.Field("difficulty"),Ink,Cream));
            tags.Children.Add(Badge(e.Field("method"),ColorOf("#865721"),Brushes.White));
            side.Children.Add(tags);
            side.Children.Add(new Line{X2=444,Stroke=Ink,StrokeDashArray=new DoubleCollection{1,2},StrokeThickness=1.5,Margin=new Thickness(0,10,0,10)});
            var pairs=new [] {new[]{"星系风味",e.Field("flavor")},new[]{"口味",e.Field("tastetype").Replace("|"," / ")},new[]{"厨具",e.Field("method")},new[]{"食材",e.Field("ingredients")}};
            foreach(var pair in pairs){
                if(pair[1].Length==0)continue;
                var row=new DockPanel();var left=Label(pair[0],15,Ink);left.Width=64;row.Children.Add(left);
                if(pair[0]=="食材"){
                    var arrow=new Path{Stroke=Ink,StrokeThickness=2.5,Data=Geometry.Parse("M1,1 L7,7 L1,13"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,2,0)};
                    DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
                    var materials=Label(pair[1],15,Ink,true);materials.TextAlignment=TextAlignment.Right;row.Children.Add(materials);
                    IngredientLink=new Button{Content=row,ToolTip="点击查看每一份食材的备选材料",Padding=new Thickness(14,10,14,10),
                        HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,3,0,3),Background=ColorOf("#FFE09B")};
                    AutomationProperties.SetName(IngredientLink,"查看食材参考："+pair[1]);
                    IngredientLink.Click+=delegate{OpenPantry();}; side.Children.Add(IngredientLink);continue;
                }
                var value=Label(pair[1],16,Ink,true);value.TextAlignment=TextAlignment.Right;row.Children.Add(value);
                side.Children.Add(new Border{Padding=new Thickness(16,10,16,10),Background=ColorOf("#68FFFFF8"),CornerRadius=new CornerRadius(12),Child=row,Margin=new Thickness(0,2,0,2)});
            }
            var effect=Label("食用效果    增加 "+e.Field("stamina")+" 力气",17,Ink,true);effect.Margin=new Thickness(9,17,0,10);side.Children.Add(effect);
            var desc=Label(e.Field("description"),15,Ink);desc.Margin=new Thickness(9,0,9,0);desc.LineHeight=25;side.Children.Add(desc);
        }
        string Status(Entry e){return !Synced?"进度未同步":Stars(e)==0?"未解锁":Stars(e)+" 星";}
        void Bio(Entry e){
            var title=El<StackPanel>("BioTitle"); title.Children.Clear();
            var tags=new StackPanel{Orientation=Orientation.Horizontal};
            tags.Children.Add(Badge(e.Number.ToString("000"),Cream,Ink));tags.Children.Add(Badge(Status(e),Ink,Gold));title.Children.Add(tags);
            title.Children.Add(Label(e.Name,31,Brushes.White,true));
            title.Children.Add(Label(Secondary(e)+"  ·  "+e.Field("level_label"),16,Cream,true));Info(infoTab);
        }
        void Info(int index){
            infoTab=index;string[] tabs={"Basics","Record","About"};
            for(int i=0;i<3;i++){B(tabs[i]).Foreground=i==index?Ink:Cream;B(tabs[i]).Background=i==index?Cream:ColorOf("#495737");}
            var hostGrid=El<Grid>("BioInfo");hostGrid.Children.Clear();var e=Selected;
            var rows=new System.Windows.Controls.Primitives.UniformGrid {Rows=1,Margin=new Thickness(0,11,0,0)};hostGrid.Children.Add(rows);
            Action<string,string> add=(key,value)=>{
                var panel=new StackPanel();panel.Children.Add(Label(key,14,ColorOf("#4A5537")));
                var val=Label(value,17,Ink,true);val.Margin=new Thickness(0,6,0,0);panel.Children.Add(val);
                rows.Children.Add(new Border{BorderBrush=ColorOf("#40647536"),BorderThickness=new Thickness(0,0,1,0),Padding=new Thickness(12,4,12,0),Child=panel});
            };
            string region=e.Field("region");if(region.Length==0)region=e.Field("spawn_galaxy");
            var where=e.Field("location");if(where.Length==0)where=e.Field("spawn_area");
            if(index==0){add("地区",region);add("出没地",where);add("活跃季节",e.Field("spawn_season"));add("出没时间",e.Field("spawn_time"));add("活跃天气",e.Field("spawn_weather"));}
            else if(index==1){add("收藏状态",Status(e));add("最高星级",Stars(e)>0?Stars(e)+" 星":Synced?"尚无记录":"未同步");add("分类收集",CountText(host.creatures.Where(a=>a.Category==e.Category).ToList()));add("全部生物",CountText(host.creatures));}
            else {add("生物分类",Secondary(e));add("品质",e.Field("level_label"));add("活动区域",e.Field("spawn_area"));add("星系",e.Field("spawn_galaxy"));add("图鉴分组",e.Group);}
        }
    }
}
