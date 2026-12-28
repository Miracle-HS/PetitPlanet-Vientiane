using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Json=System.Collections.Generic.Dictionary<string,object>;

public partial class Launcher {
    public partial class CollectionHub {
        readonly HashSet<string> folded=new HashSet<string>();
        readonly Dictionary<string,Button> tabs=new Dictionary<string,Button>();
        readonly Dictionary<Entry,string> searchText=new Dictionary<Entry,string>();
        readonly Dictionary<Entry,BitmapSource> searchImages=new Dictionary<Entry,BitmapSource>();
        const int BatchSize=36;
        string group="";int order,rendered;bool painting;
        bool Sets { get{return group=="套组" || group=="套装";} }
        bool PlantGroups { get{return category=="植物" && (group=="作物"||group=="花"||group=="异色花"||group=="果王");} }
        ScrollViewer Stream { get{return GetEl<ScrollViewer>("Stream");} }
        static readonly string[] Sorts={"默认顺序","按名称排序"};
        static readonly string[] FirstFurniture={"花野栖居","露芽星","麦田拾穗","野风蒲草","听丰年","牧流云","小雏菊","红伞之森","桃林侠风","毛绒偶憩","星空街","果果乐"};
        static readonly string[] FirstOutfits={"寻梦星河","寻梦星辰","云摇晴空","乌有雨","星野之境","星空漫步","烈日缠布","歪小喵魔女","灰鹰巫骑","幽蓝闹火","流云如蕊","糖梦乐园"};
        static int ReferenceOrder(Entry item){
            int i=Array.IndexOf(item.Category=="家具"?FirstFurniture:FirstOutfits,item.Name);return i<0?999:i;
        }

        void BindPicture(){
            GetEl<Image>("Art").MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                e.Handled=true;if(chosen!=null)Viewer.Open(chosen.Name,ImageFor(chosen,0));
            };
        }

        void SetupBrowse(){
            // Descriptions now include growing and crafting metadata. Index once per hub.
            foreach(var e in Items)searchText[e]=e.Name+" "+e.Group+" "+Kind(e)+" "+e.Field("quality")+" "+e.Description;
            Click("Find",()=>Search(!Searching));Click("Back",Back);Click("ToList",LeaveDetail);
            Click("DetailSearch",()=>{if(giftMode){LeaveDetail();return;}parents.Clear();ToGrid();Search(true);});
            Click("Clear",()=>{query.Clear();query.Focus();});
            Click("Order",()=>{var m=GetEl<Border>("OrderMenu");m.Visibility=m.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;});
            for(int i=0;i<Sorts.Length;i++){int j=i;var b=new Button{Content=Sorts[i],Margin=new Thickness(1,3,1,3)};
                b.Click+=delegate{order=j;GetEl<Border>("OrderMenu").Visibility=Visibility.Collapsed;Filter();};GetEl<StackPanel>("OrderChoices").Children.Add(b);}
            Scene.PreviewMouseDown+=delegate {if(!GetEl<Border>("OrderMenu").IsMouseOver && !Btn("Order").IsMouseOver)GetEl<Border>("OrderMenu").Visibility=Visibility.Collapsed;};
            Stream.ScrollChanged+=delegate{if(!painting && Stream.VerticalOffset+Stream.ViewportHeight>=Stream.ExtentHeight-260)More();};
            query.TextChanged+=delegate{if(!setting)Filter(true);};
        }
        bool Searching {get{return GetEl<Border>("SearchBox").Visibility==Visibility.Visible;}}
        void Search(bool on){
            GetEl<Border>("SearchBox").Visibility=on?Visibility.Visible:Visibility.Collapsed;
            GetEl<Border>("TabShell").Visibility=on?Visibility.Collapsed:Visibility.Visible;
            setting=true;if(!on)query.Clear();setting=false;Filter();
            if(on){query.Focus();query.SelectAll();}
        }
        void Back(){
            if(GetEl<Border>("OrderMenu").Visibility==Visibility.Visible)GetEl<Border>("OrderMenu").Visibility=Visibility.Collapsed;
            else if(Searching && category!=All) Search(false);else Home();
        }
        void StartBrowse(string name){
            category=name;Mount(Scene,name);Layers(false,false);giftMode=false;order=0;parents.Clear();
            Text("Heading").Text=name;Text("Hint").Text=name=="家具"?"搜索家具、制作材料或创想卡来源":"搜索名称、分组、产地或礼物";
            GetEl<System.Windows.Shapes.Path>("Wave").Fill=ColorOf(name=="家具"?"#E4AD8B":name=="服饰"?"#F5C56F":"#ADD689");
            var host=GetEl<StackPanel>("Tabs");host.Children.Clear();tabs.Clear();
            var keys=Scope().Select(e=>category==All?Kind(e):e.Group).Distinct().ToList();
            if(name=="家具")keys.Insert(1,"可制作");
            if(name=="植物"){keys.Insert(1,"果王");keys.Insert(keys.IndexOf("花")+1,"异色花");}keys.Add("全部");
            foreach(string key in keys){
                var tab=new Button{Content=key,Padding=new Thickness(keys.Count>9?6:10,4,keys.Count>9?6:10,4),FontSize=14};
                tab.Click+=delegate{SelectGroup(key);};host.Children.Add(tab);tabs.Add(key,tab);
            }
            GetEl<Border>("OrderMenu").Visibility=Visibility.Collapsed;

            group=name==All||name==Snow?"全部":keys[0];setting=true;query.Clear();setting=false;Search(name==All);
        }
        public void SelectGroup(string key){group=key;Search(false);}
        bool InGroup(Entry e){
            if(group=="全部")return true;
            if(category=="家具" && group=="可制作")return CanMake(e);
            if(category=="植物" && group=="异色花")return e.Group=="花" && growing.pairs.ContainsKey(e.Name);
            if(category=="植物" && group=="果王")return e.Group=="作物" && Field(e,"果实类型").Contains("果王");
            if(category=="植物" && group=="作物")return e.Group==group && !Field(e,"果实类型").Contains("焕彩");
            return group==(category==All?Kind(e):e.Group);
        }
        public void Filter(bool typing=false){
            if(setting)return;
            string q=query.Text.Trim();Text("Hint").Visibility=q==""?Visibility.Visible:Visibility.Collapsed;
            if(!typing)foreach(var pair in tabs){bool selected=pair.Key==group;pair.Value.Background=selected?ColorOf("#FFD671"):Brushes.Transparent;pair.Value.Foreground=selected?ColorOf(Brown):ColorOf(Ivory);}
            var results=Scope();
            if(!Searching)results=results.Where(InGroup);
            if(q.Length!=0)results=results.Where(e=>searchText[e].IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
            if(order==1)results=results.OrderBy(e=>e.Name,StringComparer.Create(new System.Globalization.CultureInfo("zh-CN"),false));
            else if(Sets&&!Searching)results=results.OrderBy(ReferenceOrder);
            var matches=results.ToList();
            if(!typing || !matches.SequenceEqual(Filtered)){Filtered=matches;Draw();}
            Stream.ScrollToHome();
        }
        void Draw(){
            painting=true;tiles.Children.Clear();rendered=0;
            Btn("Order").Content=Sorts[order]+"    /    排序";
            Text("Subheading").Text=(Searching?"搜索结果":group)+"   "+Filtered.Count;
            Text("Result").Text=category==Snow?"沐雪季星屿特产":category==All?"跨分类检索":"";
            Text("NoResult").Visibility=Filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
            if(PlantGroups&&!Searching){
                foreach(var cluster in Filtered.GroupBy(e=>Field(e,"品种"))){
                    var key=group+cluster.Key;var items=cluster.ToList();
                    var row=new WrapPanel{Width=1010};foreach(var item in items)row.Children.Add(Card(item,false));
                    var header=new Button{HorizontalContentAlignment=HorizontalAlignment.Left,Content=(folded.Contains(key)?"展开    ":"收起    ")+cluster.Key+"      "+items.Count+" 种",Foreground=ColorOf(Brown),Background=ColorOf("#E9E9CE"),Margin=new Thickness(2,6,4,4)};
                    row.Visibility=folded.Contains(key)?Visibility.Collapsed:Visibility.Visible;
                    header.Click+=delegate{if(!folded.Remove(key))folded.Add(key);row.Visibility=folded.Contains(key)?Visibility.Collapsed:Visibility.Visible;header.Content=(folded.Contains(key)?"展开    ":"收起    ")+cluster.Key+"      "+items.Count+" 种";};
                    tiles.Children.Add(header);tiles.Children.Add(row);
                }
                rendered=Filtered.Count;
            }
            painting=false;More();
        }
        public void More(){
            if(painting || rendered>=Filtered.Count)return;painting=true;
            var row=new WrapPanel{Width=1010};int end=Math.Min(Filtered.Count,rendered+BatchSize);
            for(;rendered<end;rendered++){var e=Filtered[rendered];row.Children.Add(Card(e,components.ContainsKey(e)&&e.Category=="家具"));}
            tiles.Children.Add(row);painting=false;
        }
        public void Turn(int change){if(change>0)Stream.PageDown();else Stream.PageUp();}
        BitmapSource Thumbnail(Entry item,bool wide){
            // Only cache the first batches of global results. Art owns dish and creature images.
            int size=wide?464:246;
            if(category!=All || rendered>=BatchSize || Kind(item)=="生物" || Kind(item)=="菜肴")return ImageFor(item,size);
            BitmapSource image;
            if(searchImages.TryGetValue(item,out image))return image;
            if(searchImages.Count>=BatchSize*3)searchImages.Clear();
            return searchImages[item]=ImageFor(item,size);
        }
        Button Card(Entry item,bool wide){
            bool set=components.ContainsKey(item);bool locked=Kind(item)=="生物" && unlocked>=0 && !found.Contains(item.Id);
            var panel=new StackPanel{Width=wide?232:148};
            var pic=new Image{Source=locked?Art.Picture(item,true,false):Thumbnail(item,wide),Width=wide?230:140,Height=wide?116:set?145:96,Stretch=Stretch.Uniform,Opacity=locked?0.70:1};
            RenderOptions.SetBitmapScalingMode(pic,BitmapScalingMode.HighQuality);
            panel.Children.Add(pic);
            bool collected=Kind(item)=="生物" && unlocked>=0 && found.Contains(item.Id);
            string label=set?components[item].Count+" 件组件":locked?"未解锁":collected?"已收集":category==All?Kind(item):item.Group;
            if(CanMake(item) && (group!="可制作" || Searching))label+="  ·  可制作";
            var status=Caption(label,set?15:12,collected?"#106144":"#70563A",true);status.TextAlignment=TextAlignment.Center;panel.Children.Add(status);
            var title=Caption(item.Name,14,Brown,true);title.TextAlignment=TextAlignment.Center;title.MaxHeight=38;title.TextTrimming=TextTrimming.CharacterEllipsis;panel.Children.Add(title);
            var button=new Button{Tag=item,Content=panel,Width=wide?246:162,Height=wide?179:set?210:160,Margin=new Thickness(3),Padding=new Thickness(1),Background=ColorOf(set?"#EAE5CE":"#FAF6E6"),ToolTip=item.Name};
            AutomationProperties.SetName(button,item.Name);button.Click+=delegate{parents.Clear();OpenItem(item);};return button;
        }
        List<Entry> Siblings(){
            if(parents.Count==0)return giftMode?gifts:Filtered;
            var parent=parents.Peek();
            if(components.ContainsKey(parent))return components[parent];
            if(CanMake(parent))return craft.recipes[parent.Id].materials.Select(m=>supplies[m.name]).ToList();
            return plants.Values.Where(p=>p.Group==chosen.Group && Field(p,"品种")==Field(chosen,"品种")).ToList();
        }
        public Entry CurrentItem {get{return chosen;}}
        public void OpenItem(Entry item){
            chosen=item;var kind=Kind(item);
            if(kind=="生物"||kind=="菜肴"){
                ShowBook(kind=="菜肴",LeaveDetail);Book.OpenEntry(item);Book.ReturnFromLink=LeaveDetail;return;
            }
            if(kind=="友邻"){ShowFriends(ToGrid);Friends.OpenPerson(item.Name);return;}
            if(!Frame.Children.Contains(Scene))Mount(Scene,kind);
            Layers(false,true);
            var list=Siblings();bool set=components.ContainsKey(item);
            Btn("ToList").Content=parents.Count>0?(CanMake(parents.Peek())?"返回配方":parents.Peek().Category=="植物"?"返回上级":"返回"+parents.Peek().Group):giftMode?"返回友邻":"返回列表";
            Btn("DetailSearch").Visibility=giftMode?Visibility.Collapsed:Visibility.Visible;
            Text("PageNo").Text=(set?item.Group+"详情":kind)+"     "+(list.IndexOf(item)+1)+" / "+list.Count;
            GetEl<Grid>("Profile").Background=new LinearGradientBrush(((SolidColorBrush)ColorOf(kind=="家具"?"#E4BC98":kind=="服饰"?"#F3D194":"#C3DFA7")).Color,ColorOf("#F8F3DF").Color,90);
            var image=GetEl<Image>("Art");bool outfit=item.Group=="套装";
            image.Width=outfit?410:set?402:360;image.Height=outfit?490:405;
            image.Margin=new Thickness(85,0,0,0);image.ToolTip="单击查看大图";
            var picture=ImageFor(item,0);image.Source=outfit?picture:Art.Trim(picture);

            var facts=GetEl<StackPanel>("Facts");facts.Children.Clear();
            facts.Children.Add(Caption(item.Name,28,Brown,true));
            var tag=Caption(item.Group+(item.Field("quality")==""?"":"   ·   "+item.Field("quality")+"品质"),15,"#694C31",true);tag.Margin=new Thickness(0,5,0,10);facts.Children.Add(tag);
            Text("Status").Text=outfit?"鞋履补绘预览":giftMode && parents.Count==0?"喜爱礼物   ·   "+Get(Friends.Current,"name"):"";
            Json note; if(!metadata.TryGetValue(item,out note))note=new Json();
            if(set){
                var parts=components[item];
                facts.Children.Add(Caption("包含组件   ·   "+parts.Count+" 件",16,Brown,true));
                var grid=new WrapPanel{Margin=new Thickness(0,9,0,7)};
                foreach(var part in parts){
                    var icon=new Image{Source=ImageFor(part,116),Width=51,Height=51};
                    var b=new Button{Tag=part,Content=icon,Width=61,Height=61,Margin=new Thickness(2),Padding=new Thickness(0),ToolTip=part.Name,Background=ColorOf("#FFF9E9")};
                    AutomationProperties.SetName(b,part.Name);b.Click+=delegate{parents.Push(item);OpenItem(part);};grid.Children.Add(b);
                }
                facts.Children.Add(grid);
                if(note.ContainsKey("集齐奖励"))facts.Children.Add(new Border{CornerRadius=new CornerRadius(22),Padding=new Thickness(17,9,17,9),Background=ColorOf(Brown),Child=Caption("游戏内集齐奖励       "+Get(note,"集齐奖励"),16,"#FFE498",true)});
            }
            GrowingInfo(facts,item);
            if(item.Field("description").Length>0){var desc=Caption(item.Field("description"),16,Brown);desc.Margin=new Thickness(0,10,0,10);facts.Children.Add(desc);}
            var fields=new Json((Json)item.Data["details"]);
            if(note.ContainsKey("获得途径"))fields["获得途径"]=note["获得途径"];
            CraftInfo(facts,item,fields);
            if(item.Group=="花"||item.Group=="作物"){
                fields.Remove("获得途径");fields.Remove("杂交组合");fields.Remove("促成变异");
            }
            foreach(var pair in fields){
                if(pair.Key=="关联单品")continue;
                var row=new DockPanel();var caption=Caption(pair.Key,14,"#745F40");caption.Width=98;row.Children.Add(caption);
                row.Children.Add(Caption(Convert.ToString(pair.Value),15,Brown,true));
                facts.Children.Add(new Border{CornerRadius=new CornerRadius(10),Background=ColorOf("#FFF9E9"),Padding=new Thickness(14,9,14,9),Margin=new Thickness(0,6,0,0),Child=row});
            }
            if(note.ContainsKey("漫谈")){
                var toggle=new Button{Content="漫谈",Margin=new Thickness(0,12,0,5),Width=117,HorizontalAlignment=HorizontalAlignment.Left};
                var desc=Caption(Get(note,"漫谈"),15,Brown);desc.Visibility=Visibility.Collapsed;
                toggle.Click+=delegate{desc.Visibility=desc.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;if(desc.Visibility==Visibility.Visible)desc.BringIntoView();};
                facts.Children.Add(toggle);facts.Children.Add(desc);
            }
            var credit=Caption(item.Name=="潮间曲乐谱架"?"历史参考 · 本地图标与友邻资料":"资料来源：星布谷地 BWIKI",13,"#705434");credit.Margin=new Thickness(0,10,0,0);facts.Children.Add(credit);
            GetEl<ScrollViewer>("Info").ScrollToTop();Btn("Next").IsEnabled=Btn("Previous").IsEnabled=list.Count>1;Btn("ToList").Focus();
        }
        void Step(int delta){var list=Siblings();int count=list.Count;if(count>1)OpenItem(list[(list.IndexOf(chosen)+count+delta)%count]);}
        public void ToGrid(){
            guideOffsets.Clear();var y=Stream.VerticalOffset;int previous=rendered;Mount(Scene,category);Layers(false,false);
            Filter();while(rendered<Math.Min(previous,Filtered.Count))More();
            Stream.UpdateLayout();Stream.ScrollToVerticalOffset(y);
        }
    }
}
