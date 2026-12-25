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
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Json = System.Collections.Generic.Dictionary<string,object>;

public partial class Launcher {

    static BitmapImage Portrait(string file,int width){
        var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;
        if(width>0)img.DecodePixelWidth=width;
        img.UriSource=new Uri(Path.Combine(Assets,"neighbors",Path.GetFileName(file)));img.EndInit();img.Freeze();return img;
    }
    void OpenGift(Entry entry){
        if(collection!=null) collection.Gift(entry);
    }
    public partial class Guide {
        public void OpenEntry(Entry entry){
            bool recipe=entry.Category=="recipe";
            if(cooking!=recipe) ShowBook(recipe);
            if(!recipe){
                int category=Array.IndexOf(Tabs,entry.Category);
                if(category<0)return;
                Switch(category);
            }
            Detail(entry);
        }
    }
    public class Neighbors {
        readonly Launcher host;
        public readonly Grid Page;
        public Action Close;
        readonly List<Json> data=new List<Json>();
        readonly Dictionary<string,BitmapSource> thumbs=new Dictionary<string,BitmapSource>();
        public List<Json> Results;
        public Json Current;
        readonly TextBox search;
        readonly UniformGrid faces;
        readonly StackPanel regions;
        bool archived,byDate;
        public readonly PictureViewer Viewer;
        string region="全部";
        static readonly Brush Ink=ColorOf("#443528"),Gold=ColorOf("#FFDA78"),Muted=ColorOf("#705A41"),Red=ColorOf("#973A30");
        public T El<T>(string id) where T:class{return (T)Page.FindName(id);}
        public Button B(string id){return El<Button>(id);}
        void Show(string id,bool on){El<UIElement>(id).Visibility=on?Visibility.Visible:Visibility.Collapsed;}
        void Bind(string id,Action action){B(id).Click+=delegate{action();};}
        static TextBlock Label(string s,int size,Brush color,bool bold=false){
            return new TextBlock{Text=s,FontSize=size,Foreground=color,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        }
        public Neighbors(Launcher owner){
            host=owner;
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Neighbors.xaml"))Page=(Grid)XamlReader.Load(s);
            var root=host.json.Deserialize<Json>(File.ReadAllText(Path.Combine(Assets,"state","neighbors.json")));
            foreach(Json item in (System.Collections.IEnumerable)root["entries"])data.Add(item);
            search=El<TextBox>("Search");faces=El<UniformGrid>("Faces");regions=El<StackPanel>("Regions");
            search.TextChanged+=delegate{Refresh();};Bind("Erase",()=>{search.Clear();search.Focus();});
            Bind("Reset",()=>{region="全部";search.Clear();Refresh();});
            Bind("Order",()=>{byDate=!byDate;Refresh();});
            Bind("Archive",()=>{archived=!archived;region="全部";search.Clear();BuildTabs();Refresh();});
            Bind("GoBack",Back);Bind("Prior",()=>Move(-1));Bind("After",()=>Move(1));
            Viewer=new PictureViewer(Page,()=>{Show("Profile",true);B("Zoom").Focus();});
            Bind("Zoom",OpenArt);
            El<Image>("Hero").Cursor=Cursors.Hand;
            El<Image>("Hero").MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;OpenArt();};
            BuildTabs();Refresh();
        }
        bool Included(Json item){return (Get(item,"stage")=="历史资料")==archived;}
        void BuildTabs(){
            regions.Children.Clear();
            foreach(string key in archived?new[]{"全部","诺森","帕夏"}:new[]{"全部","禾夏","塔法","诺森","沐雪季"}){
                var b=new Button {Content=key,Padding=new Thickness(15,3,15,3),Margin=new Thickness(1,0,1,0)};
                b.Click+=delegate{region=key;Refresh();};regions.Children.Add(b);
            }
        }
        static int DateKey(Json row){var parts=Get(row,"birthday").TrimEnd('日').Split('月');return int.Parse(parts[0])*100+int.Parse(parts[1]);}
        void Refresh(){
            string q=search.Text.Trim();Show("SearchHint",q.Length==0);Show("Erase",q.Length!=0);
            foreach(Button b in regions.Children){bool on=(string)b.Content==region;b.Background=on?Gold:Brushes.Transparent;b.Foreground=on?Ink:Brushes.White;}
            var rows=data.Where(Included).Where(r=>region=="全部"||region==Get(r,"region")||region==Get(r,"stage"));
            var fields=new[]{"name","en","job","region","birthday","stage","meet","love","like","help","talent"};
            if(q.Length>0)rows=rows.Where(r=>fields.Any(key=>Get(r,key).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0));
            Results=(byDate?rows.OrderBy(DateKey):rows).ToList();
            faces.Children.Clear();Show("NoMatches",Results.Count==0);
            B("Archive").Content=archived?"返回当前名册":"历史资料  ·  2 位";
            B("Order").Content=byDate?"恢复默认顺序":"按生日排序";
            El<TextBlock>("Result").Text=(archived?"历史资料 · 不代表当前可邀约":"友邻名册")+"   "+Results.Count+" / "+data.Count(Included);
            foreach(var item in Results){
                var name=Get(item,"name");var file=Get(item,"file");
                if(!thumbs.ContainsKey(file)) thumbs[file]=Portrait(file,310);
                var tile=new Grid{Width=188,Height=220};
                bool snow=Get(item,"stage")=="沐雪季";
                tile.Children.Add(new Border {Width=164,Height=98,Margin=new Thickness(0,0,0,63),VerticalAlignment=VerticalAlignment.Bottom,CornerRadius=new CornerRadius(75,75,49,49),
                    Background=new LinearGradientBrush(Colors.Transparent,((SolidColorBrush)ColorOf(snow?"#C2DFEB":"#F0D4B2")).Color,90)});
                tile.Children.Add(new Image{Source=thumbs[file],Width=176,Height=158,VerticalAlignment=VerticalAlignment.Top});
                if(snow){var badge=new Border {Background=ColorOf("#3A6A88"),CornerRadius=new CornerRadius(11),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Padding=new Thickness(9,3,9,3),Child=Label("沐雪季",12,Brushes.White,true)};tile.Children.Add(badge);}
                var info=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,4)};
                var title=Label(name,20,Ink,true);title.HorizontalAlignment=HorizontalAlignment.Center;info.Children.Add(title);
                info.Children.Add(Label(Get(item,"region")+"   ·   "+Get(item,"birthday"),14,Muted));tile.Children.Add(info);
                var btn=new Button{Content=tile,Background=Brushes.Transparent,Margin=new Thickness(3),Padding=new Thickness(0),ToolTip=name+" · "+Get(item,"job")+" · 喜爱："+Get(item,"love")};
                AutomationProperties.SetName(btn,name+" "+Get(item,"job"));btn.Click+=delegate{Detail(item);};faces.Children.Add(btn);
            }
        }
        static DockPanel Line(string caption, UIElement content,Brush color){
            var row=new DockPanel {Margin=new Thickness(0,6,0,6)};
            var key=Label(caption,15,color,true);key.Width=85;key.VerticalAlignment=VerticalAlignment.Top;key.Margin=new Thickness(0,2,0,0);
            row.Children.Add(key);row.Children.Add(content);return row;
        }
        public readonly List<Button> GiftButtons=new List<Button>();
        Action returnFromLink;
        public void OpenPerson(string name){
            var person=data.First(p=>Get(p,"name")==name);
            archived=Get(person,"stage")=="历史资料";BuildTabs();Refresh();
            Detail(person);returnFromLink=Close;
        }
        public void Detail(Json person){
            Current=person;Show("Roster",false);Show("Profile",true);
            El<TextBlock>("PageNumber").Text=(archived?"历史资料":"友邻档案")+"     "+(Results.IndexOf(person)+1).ToString("00")+"  /  "+Results.Count.ToString("00");
            B("Prior").IsEnabled=B("After").IsEnabled=Results.Count>1;
            El<Image>("Hero").Source=Art.Trim(Portrait(Get(person,"file"),960));
            var panel=El<StackPanel>("Facts");panel.Children.Clear();
            var heading=new StackPanel{Orientation=Orientation.Horizontal};
            heading.Children.Add(Label(Get(person,"name"),33,Ink,true));
            var en=Label(Get(person,"en"),18,Muted,true);en.Margin=new Thickness(15,8,0,0);heading.Children.Add(en);panel.Children.Add(heading);
            var sub=Label(String.Join("   ·   ",new[]{Get(person,"region"),Get(person,"job"),Get(person,"birthday")+"生日",Get(person,"stage")}),16,Ink,true);
            sub.Margin=new Thickness(0,5,0,12);panel.Children.Add(sub);
            panel.Children.Add(Line("相遇地点",Label(Get(person,"meet"),16,Ink),Muted));
            if(!archived)panel.Children.Add(Line("邀请入住",Label("好感达到 3 级后，完成待办委托并确认星球有空位。",15,Ink),Muted));
            panel.Children.Add(new Border {Height=1,Background=ColorOf("#D2B996"),Margin=new Thickness(0,6,0,8)});
            var favorites=new WrapPanel();GiftButtons.Clear();
            foreach(string name in Get(person,"love").Split('、')){
                var linked=host.collection.ResolveGift(name);
                var pair=new StackPanel{Orientation=Orientation.Horizontal};
                pair.Children.Add(new Image{Source=CollectionHub.ImageFor(linked,74),Width=29,Height=29,Margin=new Thickness(0,0,4,0)});
                pair.Children.Add(Label(name,14,Ink,true));
                var button=new Button{Content=pair,Background=Gold,Padding=new Thickness(7,1,10,1),ToolTip="查看"+linked.Group+"："+name,Margin=new Thickness(0,1,5,4)};
                AutomationProperties.SetName(button,"打开："+name);button.Click+=delegate{host.OpenGift(linked);};
                GiftButtons.Add(button);favorites.Children.Add(button);
            }

            panel.Children.Add(Line("喜爱礼物",favorites,ColorOf("#975223")));
            panel.Children.Add(Line("好感偏好",Label(Get(person,"like"),16,Ink),Muted));
            panel.Children.Add(Line("反感物品",Label(Get(person,"avoid"),16,Red),Red));
            panel.Children.Add(new Border{Height=1,Background=ColorOf("#D2B996"),Margin=new Thickness(0,7,0,8)});
            panel.Children.Add(Line("同行专长",Label(Get(person,"talent"),16,Ink),Muted));
            if(Get(person,"weak").Length>0)panel.Children.Add(Line("不擅长",Label(Get(person,"weak"),16,Ink),Muted));
            panel.Children.Add(Line("亲密度",Label(Get(person,"help"),16,Ink),Muted));
            var note=Label(archived?"仅供历史参考，当前版本未确认开放，礼物与能力可能有变。":"资料更新于 2026-12-23  ·  来源：BWIKI、木木、PetitPlanet101",13,archived?Red:Muted);
            note.Margin=new Thickness(0,12,0,0);panel.Children.Add(note);
            El<ScrollViewer>("Info").ScrollToTop();B("GoBack").Focus();
        }
        void Move(int delta){int count=Results.Count;if(count>1)Detail(Results[(Results.IndexOf(Current)+count+delta)%count]);}
        void OpenArt(){
            var art=Portrait(Get(Current,"file"),0);
            Show("Profile",false);Viewer.Open(Get(Current,"name"),art);
        }
        void Back(){
            if(Viewer.IsOpen)Viewer.Close();
            else if(returnFromLink!=null){var back=returnFromLink;returnFromLink=null;back();}
            else if(Current!=null){var index=Results.IndexOf(Current);Current=null;Show("Profile",false);Show("Roster",true);if(index>=0)faces.Children[index].Focus();}
            else if(search.Text.Length>0)search.Clear();
            else if(Close!=null)Close();
        }
        public void Keys(object sender,KeyEventArgs e){
            if(Viewer.HandleKey(e))return;
            if(e.Key==Key.Escape)Back();
            else if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){if(Current!=null)Back();search.Focus();search.SelectAll();}
            else if(Current!=null && (e.Key==Key.Left || e.Key==Key.Right))Move(e.Key==Key.Left?-1:1);
            else if(Current==null && search.IsKeyboardFocused && e.Key==Key.Enter && Results.Count>0)Detail(Results[0]);
            else return;e.Handled=true;
        }
    }
}
