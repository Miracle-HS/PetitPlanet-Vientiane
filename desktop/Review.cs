using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

public partial class Launcher {
    static void Assert(bool ok, string msg){if(!ok)throw new InvalidDataException(msg);}
    static bool Chroma(BitmapSource img){
        var converted=new FormatConvertedBitmap(img,PixelFormats.Pbgra32,null,0);
        byte[] pixels=new byte[converted.PixelWidth*converted.PixelHeight*4];
        converted.CopyPixels(pixels,converted.PixelWidth*4,0);
        for(int i=0;i<pixels.Length;i+=4) if(pixels[i]!=pixels[i+1] || pixels[i]!=pixels[i+2])return true;
        return false;
    }
    static void Fire(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    static async System.Threading.Tasks.Task Render(Guide g,string name){
        var size=new Size(1120,640); g.Page.Measure(size); g.Page.Arrange(new Rect(size)); g.Page.UpdateLayout();
        await System.Threading.Tasks.Task.Delay(240);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        g.Page.UpdateLayout();var bitmap=new RenderTargetBitmap(1120,640,96,96,PixelFormats.Pbgra32);bitmap.Render(g.Page);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create("build/"+name+".png"))encoder.Save(stream);
    }
    static void SavePage(Grid grid,string name,int width=1120,int height=640){
        var size=new Size(width,height); grid.Measure(size);grid.Arrange(new Rect(size));grid.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(grid);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create("build/"+name+".png"))enc.Save(stream);
    }
    void CheckNeighbors(){
        Display(null);SavePage(view,"neighbors-launcher",544,499);
        var n=new Neighbors(this);var q=n.El<TextBox>("Search");
        Assert(n.Results.Count==10,"current");SavePage(n.Page,"neighbors-index");
        Fire((Button)n.El<StackPanel>("Regions").Children[4]);Assert(n.Results.Count==3,"season");
        Fire((Button)n.El<StackPanel>("Regions").Children[0]);Fire(n.B("Order"));Assert(Get(n.Results[0],"name")=="热贝尔","birthday");
        Fire(n.B("Order"));q.Text="苹果";Assert(n.Results.Count==1 && Get(n.Results[0],"name")=="云果","gift search");
        q.Text="9月19日";Assert(n.Results.Count==1,"date search");q.Text="未知礼品_";Assert(n.Results.Count==0,"empty");Fire(n.B("Reset"));
        Fire((Button)n.El<System.Windows.Controls.Primitives.UniformGrid>("Faces").Children[0]);
        SavePage(n.Page,"neighbors-yunguo");Fire(n.B("Zoom"));
        SavePage(n.Page,"viewer-fit");
        var v=n.Viewer;var fit=v.Pose;Assert(v.IsOpen && fit.M11>0 && fit.M11<1,"initial fit");
        var mid=new Point(560,320);v.Begin(mid);v.End(mid);
        Assert(Math.Abs(v.Pose.M11-1)<.001,"click to original size");
        var anchor=new Point(494,272);var old=v.Pose;old.Invert();var pixel=old.Transform(anchor);
        v.Zoom(1.25,anchor);Assert((v.Pose.Transform(pixel)-anchor).Length<.01,"wheel anchor");
        var previous=v.Pose;v.Begin(mid);v.Drag(new Point(702,254));v.End(new Point(702,254));
        Assert(v.Pose.M11==previous.M11 && Math.Abs(v.Pose.OffsetX-previous.OffsetX-142)<.01 && Math.Abs(v.Pose.OffsetY-previous.OffsetY+66)<.01,"drag does not reset");
        SavePage(n.Page,"viewer-pan");
        v.Begin(mid);v.End(new Point(9000,9000));Assert(v.Pose.OffsetX==0 && v.Pose.OffsetY==0,"top left bound");
        v.Begin(mid);v.End(new Point(-9000,-9000));
        Assert((v.Pose.Transform(new Point(1904,1990))-new Point(1120,640)).Length<.01,"bottom right bound");
        v.Begin(mid);v.End(mid);Assert(v.Pose==fit && Math.Abs(fit.M11*1990-640)<.01,"full height reset");
        v.Zoom(1.25,mid);Assert(v.Pose.M11>fit.M11,"zoom in");v.Zoom(.8,mid);
        v.Close();Assert(!v.IsOpen && n.Current!=null,"back to details");
        Fire(n.B("Zoom"));n.Page.UpdateLayout();Assert(v.Pose==fit,"reopen at fit");v.Close();
        Console.WriteLine("PASS: pan XY, no snap on release, bounds, zoom anchor, fit and reopen");
        Fire(n.B("Prior"));Assert(Get(n.Current,"name")=="热贝尔","previous wrap");Fire(n.B("After"));Assert(Get(n.Current,"name")=="云果","next wrap");
        foreach(var item in n.Results){
            n.Detail(item);n.Page.UpdateLayout();Assert(n.El<Image>("Hero").Source!=null,"portrait");
            Assert(n.El<ScrollViewer>("Info").ScrollableHeight<1,"overflow: "+Get(item,"name"));
        }
        Fire(n.B("GoBack")); Fire(n.B("Archive"));Assert(n.Results.Count==2,"historic");
        foreach(var item in n.Results){n.Detail(item);Assert(Get(item,"stage")=="历史资料","historical status");}
        SavePage(n.Page,"neighbors-archive"); Fire(n.B("GoBack"));Fire(n.B("Archive"));Assert(n.Results.Count==10,"archive back");
        Console.WriteLine("PASS: 10 current + 2 archived, search, zoom, season, birthday, wrap");
    }
    void CheckCollection(){
        var hub=new CollectionHub(this);collection=hub;
        Assert(hub.Items.Count==2089+317+157+12,"all categories loaded");
        var snapshot=Environment.GetEnvironmentVariable("REVIEW_STARS");
        if(!String.IsNullOrEmpty(snapshot))hub.SetProgress(json.Deserialize<Dictionary<string,object>>(File.ReadAllText(snapshot)));
        SavePage(hub.Frame,"museum-home");
        var desk=hub.GetEl<Canvas>("Desk");
        var hot=desk.Children.OfType<Button>().ToList();
        Assert(hot.Count==10,"home hotspots");
        foreach(var button in hot){
            var corner=button.TranslatePoint(new Point(button.ActualWidth,button.ActualHeight),hub.Frame);
            Assert(corner.X<=hub.Frame.ActualWidth && corner.Y<=hub.Frame.ActualHeight,"clipped home action");
        }
        Fire(hot.First(button=>(string)button.ToolTip=="植物"));
        var counters=desk.Children.OfType<Border>().Select(b=>b.Child as TextBlock).Where(t=>t!=null).Select(t=>t.Text).ToList();
        Assert(counters.Count(t=>t.Contains("/"))==1 && counters.Count(t=>t.StartsWith("共 "))==5,"only creatures track collection on home");
        Assert(hub.Scene.FindName("Only")==null,"no non-creature status filter");
        var sorts=hub.GetEl<StackPanel>("OrderChoices").Children.OfType<Button>().ToList();
        Assert(sorts.Count==2 && sorts.All(b=>!b.Content.ToString().Contains("收集")),"no manual sorting");
        Assert(hub.GetEl<TextBlock>("Result").Text=="","no local progress footer");
        hub.Home();Console.WriteLine("PASS: creature-only progress, no manual marks or status sorting");
        foreach(string section in new[]{"植物","家具","服饰","杂物","全部收藏","沐雪季生物"}){
            hub.Navigate(section);Assert(hub.Filtered.Count>0,"empty "+section);
            SavePage(hub.Frame,"museum-"+section);var first=hub.Filtered[0];
            if(section=="植物"){hub.OpenItem(first);SavePage(hub.Frame,"museum-detail");hub.ToGrid();}
            if(hub.Filtered.Count>18){hub.Turn(1);hub.Turn(-1);}
            hub.Home();
        }
        hub.Navigate("全部收藏");var search=hub.GetEl<TextBox>("Query");
        foreach(string name in new[]{"三色锦鲤","云果","幻雪","外婆菜饭"}){
            search.Text=name;var match=hub.Filtered.First(e=>e.Name==name);hub.OpenItem(match);
            if(match.Category=="友邻")Fire(hub.Friends.B("GoBack"));else Fire(hub.Book.B("Return"));
            Assert(hub.Route=="全部收藏" && search.Text==name,"back from "+name);
        }
        hub.Navigate("友邻");int clicked=0;
        foreach(bool historical in new[]{false,true}){
            if(historical)Fire(hub.Friends.B("Archive"));
            foreach(var friend in hub.Friends.Results.ToList()){
                hub.Friends.Detail(friend);var labels=Get(friend,"love").Split('、');
                Assert(labels.Length==hub.Friends.GiftButtons.Count,"gift count");
                for(int j=0;j<labels.Length;j++){
                    Fire(hub.Friends.GiftButtons[j]);var target=hub.SelectedItem;
                    Assert(target.Name==labels[j] && File.Exists(target.ImagePath) && !Flag(target.Data,"supplemental"),labels[j]);
                    if(labels[j]=="竹子")Assert(target.Category=="杂物","wrong bamboo");
                    if(labels[j]=="迎客松种子")SavePage(hub.Frame,"gift-seed");
                    if(hub.Book!=null && hub.Frame.Children.Contains(hub.Book.Page))Fire(hub.Book.B("Return"));else Fire(hub.Btn("ToList"));
                    Assert(hub.Route=="友邻" && hub.Friends.Current==friend && hub.Frame.Children.Contains(hub.Friends.Page),"back from "+labels[j]);clicked++;
                }
                Fire(hub.Friends.B("GoBack"));
            }
        }
        Assert(clicked==44,"all gifts");Console.WriteLine("PASS: 44/44 gift buttons and returns");
        foreach(var kind in new[]{"家具","服饰"}){
            hub.Navigate(kind);Assert(hub.Filtered.Count==(kind=="家具"?43:37),"initial sets");
            foreach(var set in hub.Filtered)Assert(hub.Parts(set).Count>0,"empty set: "+set.Name);
            var target=hub.Filtered.Single(e=>e.Name==(kind=="家具"?"露芽星":"星空漫步"));
            hub.OpenItem(target);SavePage(hub.Frame,"set-"+kind);
            if(kind=="服饰"){
                foreach(var look in hub.Filtered){
                    hub.OpenItem(look);var art=(BitmapSource)hub.GetEl<Image>("Art").Source;
                    Assert(art.PixelWidth==504 && art.PixelHeight==600,"outfit framing: "+look.Name);
                    if(look.Name=="星野之境")SavePage(hub.Frame,"set-starfield");
                }
                hub.OpenItem(target);
            }
            var members=hub.GetEl<StackPanel>("Facts").Children.OfType<WrapPanel>().Single();
            Assert(members.Children.Count==(kind=="家具"?18:2),"member count");
            foreach(Button b in members.Children){
                Assert(b.Content is Image && ((Image)b.Content).Opacity==1 && (string)b.ToolTip==((Entry)b.Tag).Name,"neutral components");
            }
            Assert(!hub.GetEl<TextBlock>("Status").Text.Contains("/"),"no set progress");
            Fire((Button)members.Children[0]);Assert(hub.SelectedItem==hub.Parts(target)[0],"member click");Fire(hub.Btn("ToList"));
            Assert(hub.SelectedItem==target,"back to set");Fire(hub.Btn("ToList"));hub.Home();
        }
        hub.Navigate("家具");
        hub.SelectGroup("可制作");
        Assert(hub.Filtered.Count==291,"DIY scope");
        SavePage(hub.Frame,"craft-list");
        int costRows=0;var seenMaterials=new HashSet<string>();
        foreach(var piece in hub.Filtered){
            hub.OpenItem(piece);
            var buttons=hub.MaterialLinks.ToList();
            Assert(buttons.Count>0 && buttons.Count<=5,piece.Name);
            if(piece.Name=="不知寒梅墙板" || piece.Name=="缤纷冰凌花箱" || piece.Name=="得闲茶几")SavePage(hub.Frame,"craft-"+piece.Name);
            foreach(var cost in buttons){
                var supply=(Entry)cost.Tag;costRows++;seenMaterials.Add(supply.Name);
                Assert(File.Exists(supply.ImagePath),"image: "+supply.Name);
                if(supply.Name=="竹子")Assert(supply.Category=="杂物","not bamboo tree");
                Fire(cost);Assert(hub.SelectedItem==supply,"open: "+supply.Name);
                if(hub.Book!=null && hub.Frame.Children.Contains(hub.Book.Page))Fire(hub.Book.B("Return"));
                else Fire(hub.Btn("ToList"));
                Assert(hub.SelectedItem==piece && hub.Frame.Children.Contains(hub.Scene),"return: "+piece.Name);
            }
        }
        Assert(costRows==552 && seenMaterials.Count==99,"materials");
        Fire(hub.Btn("ToList"));Fire(hub.Btn("Find"));hub.GetEl<TextBox>("Query").Text="寒松木";
        Assert(hub.Filtered.Any(i=>i.Name=="不知寒梅墙板"),"material query");
        hub.Navigate("家具");var plum=hub.Filtered.Single(i=>i.Name=="不知寒梅");hub.OpenItem(plum);
        var parts=hub.GetEl<StackPanel>("Facts").Children.OfType<WrapPanel>().Single();
        Fire(parts.Children.OfType<Button>().Single(b=>((Entry)b.Tag).Name=="不知寒梅墙板"));
        Assert(hub.MaterialLinks.Count==2,"from set");Fire(hub.MaterialLinks[0]);
        Assert(hub.SelectedItem.Name=="寒松木","plum cost");Fire(hub.Btn("ToList"));Fire(hub.Btn("ToList"));
        Assert(hub.SelectedItem==plum,"return to set");hub.Home();
        Console.WriteLine("PASS: 291 furniture recipes, 552 clicks/returns, 99 materials, search and nested navigation");
        hub.Navigate("植物");Assert(hub.Filtered.Count==85,"crop grouping");
        hub.SelectGroup("异色花");Assert(hub.Filtered.Count==48,"flower count");
        foreach(var flower in hub.Filtered){hub.OpenItem(flower);Assert(hub.PlantLinks.Count>0,flower.Name);}
        hub.OpenItem(hub.Filtered.Single(e=>e.Name=="星漫风铃草"));SavePage(hub.Frame,"grow-flower");
        Assert(hub.PlantLinks.Count(b=>((Entry)b.Tag).Name=="绯粉风铃草")==2,"two breeding routes");
        Fire(hub.PlantLinks.First());Assert(hub.SelectedItem.Name=="绯粉风铃草","follow parent");
        Fire(hub.Btn("ToList"));Assert(hub.SelectedItem.Name=="星漫风铃草","flower back");
        hub.ToGrid();hub.SelectGroup("果王");Assert(hub.Filtered.Count==85,"kings");
        foreach(var king in hub.Filtered){hub.OpenItem(king);Assert(hub.PlantLinks.Count>=3,king.Name);}
        var tomato=hub.Filtered.Single(e=>e.Name=="春翠果王番茄");hub.OpenItem(tomato);SavePage(hub.Frame,"grow-green");
        Fire(hub.PlantLinks.Single(b=>((Entry)b.Tag).Name=="青百合"));Assert(hub.SelectedItem.Name=="青百合","cross type");
        Fire(hub.PlantLinks.Single(b=>((Entry)b.Tag).Name=="紫霞百合"));Assert(hub.SelectedItem.Name=="紫霞百合","offspring");
        Fire(hub.Btn("ToList"));Fire(hub.Btn("ToList"));Assert(hub.SelectedItem==tomato,"linked back");
        hub.OpenItem(hub.Filtered.Single(e=>e.Name=="梦幻果王番茄"));SavePage(hub.Frame,"grow-dream");
        Fire(hub.PlantLinks.First());Assert(hub.SelectedItem.Name=="丰硕番茄","king parent");
        var fertilizer=hub.GetEl<StackPanel>("Facts").Children.OfType<Expander>().Single();fertilizer.IsExpanded=true;
        SavePage(hub.Frame,"grow-feed");hub.Home();
        Console.WriteLine("PASS: 48 rare flowers, 85 kings, linked plant history and 37 full outfit previews");
        Console.WriteLine("PASS: 80 sets, member drill-down, grouped crops");
        foreach(var key in new[]{"生物","菜肴"}){hub.Navigate(key);Fire(hub.Book.B("Return"));Assert(hub.Route=="首页","hub back");}
        hub.Stop();Console.WriteLine("PASS: scene, six categories, global search, season and neighbor routes");
    }
    sealed class LocalApiTest : HttpMessageHandler {
        public int calls,stops,pid=2451;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,System.Threading.CancellationToken token){
            calls++;string body;
            switch(req.RequestUri.AbsolutePath){
                case "/api/health":body="{\"ok\":true,\"elevated\":true,\"auto_interval\":10,\"last_capture\":null,\"service_pid\":"+pid+"}";break;
                case "/api/theme":body="{\"theme\":\"light\"}";break;
                case "/api/shutdown":
                    Assert(req.Method==HttpMethod.Post && req.Headers.Contains("X-PetitPlanet-Stop") && req.Headers.Contains("X-PetitPlanet-Action"),"shutdown request");
                    stops++;body="{\"ok\":true}";break;
                default:throw new InvalidDataException(req.RequestUri.AbsolutePath);
            }
            return Task.FromResult(new HttpResponseMessage{Content=new StringContent(body)});
        }
    }
    static async Task CheckService(){
        var fake=new LocalApiTest();var gui=new Launcher(fake);
        await gui.Refresh();
        Assert(!gui.online && !gui.timer.IsEnabled && fake.calls==0 && gui.Btn("Service").IsEnabled && !gui.Btn("Once").IsEnabled && !gui.Btn("OpenMap").IsEnabled,"offline startup");
        await gui.StopOnClose();Assert(fake.calls==0,"offline exit");
        gui=new Launcher(fake);await gui.Connect();
        Assert(gui.online && gui.timer.IsEnabled && gui.Btn("OpenMap").IsEnabled && fake.calls==2,"manual start");
        await gui.Send("api/shutdown",new Dictionary<string,object>());
        Assert(!gui.online && !gui.timer.IsEnabled && fake.stops==1,"manual stop");
        await gui.Connect();gui.busy=gui.capturing=gui.auto=true;
        var window=new Window();gui.BindExit(window);
        var closed=new TaskCompletionSource<bool>();window.Closed+=delegate{closed.TrySetResult(true);};
        window.Close();
        Assert(await Task.WhenAny(closed.Task,Task.Delay(4000))==closed.Task && fake.stops==2 && !gui.timer.IsEnabled,"close during capture");
        gui=new Launcher(fake);await gui.Connect();fake.pid++;await gui.StopOnClose();
        Assert(fake.stops==2,"do not shut down a replacement service");
        Console.WriteLine("PASS: offline startup, manual start/stop, close during capture, process identity");
    }
    // Measure synchronous typing + WPF layout, not the time spent opening the window.
    static void MeasureSearch(string label, Grid page, TextBox box, Func<int> count){
        var size=new Size(1120,640);
        Action layout=()=>{page.Measure(size);page.Arrange(new Rect(size));page.UpdateLayout();};
        layout();
        var samples=new List<double>();
        var terms=new[]{"菜","菜肴","","水","水果","","鱼","鱼肉","","炒","炒鲜","炒鲜蔬","不存在的菜名",""};
        for(int i=0;i<3;i++){
            foreach(string term in terms){
                var timer=System.Diagnostics.Stopwatch.StartNew();
                box.Text=term; layout(); timer.Stop();
                if(i>0)samples.Add(timer.Elapsed.TotalMilliseconds);
                if(term=="炒鲜蔬")Assert(count()>0,"dish not found");
                if(term=="不存在的菜名")Assert(count()==0,"unexpected dish");
            }
        }
        samples.Sort();
        Console.WriteLine("{0}: {1} updates, mean={2:F2} median={3:F2} p95={4:F2} max={5:F2} ms",
            label,samples.Count,samples.Average(),samples[samples.Count/2],samples[(int)(samples.Count*.95)],samples.Last());
    }
    void CheckDishFilters(){
        var g=new Guide(this,true);Fire(g.B("FindItem"));
        var box=g.El<TextBox>("Query");var sections=g.El<StackPanel>("Sections");
        var header=(Button)sections.Children[0];var first=(WrapPanel)sections.Children[1];
        var target=(Button)first.Children[2];string name=g.Visible[2].Name;
        Fire(header);Assert(first.Visibility==Visibility.Collapsed,"fold recipe group");
        box.Text=name;var size=new Size(1120,640);g.Page.Measure(size);g.Page.Arrange(new Rect(size));g.Page.UpdateLayout();
        Assert(first.Visibility==Visibility.Visible && first.Children[2]==target && target.Visibility==Visibility.Visible,"reuse dish card");
        Assert(target.TranslatePoint(new Point(),first).X<10,"hidden dishes must not leave gaps");
        Fire(target);Assert(g.Selected.Name==name,"open filtered dish");g.ToIndex();
        box.Clear();Assert(first.Visibility==Visibility.Collapsed && g.Visible.SequenceEqual(dishes),"restore groups and order");
        foreach(string term in new[]{"水果","鱼","烤箱","炒鲜蔬","不存在的菜名",""}){
            box.Text=term;
            Assert(g.Visible.SequenceEqual(dishes.Where(e=>e.Description.Contains(term))),"filtered order: "+term);
            var cards=sections.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Where(b=>b.Visibility==Visibility.Visible);
            Assert(cards.Select(b=>((Tile)b.Content).Name).SequenceEqual(g.Visible.Select(e=>e.Name)),"dish controls: "+term);
        }
        box.Text="鱼";Fire(g.B("Progress"));Fire((Button)g.El<StackPanel>("Choices").Children[1]);
        Assert(g.Visible.SequenceEqual(dishes.Where(e=>e.Field("method")=="煮锅" && e.Description.Contains("鱼"))),"utensil and query");
        box.Text="不存在的菜名";Fire(sections.Children.OfType<StackPanel>().Single().Children.OfType<Button>().Single());
        Assert(g.Visible.Count==157 && box.Text=="","clear empty state");
        Console.WriteLine("PASS: recipe reuse, compact layout, folded groups, matching, navigation and reset");
    }
    void CheckSearch(){
        var g=new Guide(this,true);Fire(g.B("FindItem"));
        MeasureSearch("Recipes",g.Page,g.El<TextBox>("Query"),()=>g.Visible.Count);
        var hub=new CollectionHub(this);hub.Navigate("全部收藏");
        MeasureSearch("Global",hub.Frame,hub.GetEl<TextBox>("Query"),()=>hub.Filtered.Count);
        hub.Stop();
    }
    public async System.Threading.Tasks.Task Check(){
        if(Environment.GetEnvironmentVariable("REVIEW_SEARCH")=="1"){CheckSearch();return;}
        await CheckService();
        CheckDishFilters();
        CheckCollection();
        CheckNeighbors();collection=null;
        Assert(creatures.Count==317 && dishes.Count==157,"catalog");
        foreach(var e in creatures.Concat(dishes))Assert(File.Exists(e.ImagePath)&&!String.IsNullOrWhiteSpace(e.Name)&& !e.Description.Contains("??") && !e.Description.Contains("？？"),"unmasked");
        var demo=new Entry{Id="preview-replacement-check",ImagePath=Icon("1764_Furn_302dabaijian_lansexingqiuyi_b.png")};
        var sample=Path.Combine(Root,"icons-hd",demo.Id+".png");
        if(!File.Exists(sample))File.Copy(Path.Combine(Root,"_internal","previews",Path.GetFileName(creatures[0].ImagePath)),sample);
        var image=Art.Picture(demo,false,true);
        Assert(demo.HasHD && Math.Max(image.PixelWidth,image.PixelHeight)==176,"override by id");
        var g=new Guide(this,false);
        Assert(g.Visible.Count==139,"fish");
        foreach (var entry in dishes.Concat(creatures)) { Art.Picture(entry,false,false);Assert(entry.HasHD,"HD: "+entry.Name); }
        g.OpenEntry(dishes.First(e=>e.Name=="竹香苹果冰"));Assert(g.Selected.Name=="竹香苹果冰","gift recipe");
        g.ShowBook(false);g.OpenEntry(creatures.First(e=>e.Name=="独角仙"));Assert(g.Visible.Contains(g.Selected),"gift bug");g.ShowBook(false);
        var path=Environment.GetEnvironmentVariable("REVIEW_STARS");
        if(!String.IsNullOrEmpty(path)) g.SetStars(json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path)));
        else g.SetStars(new Dictionary<string,object>{{g.Visible[0].Id,1},{g.Visible[1].Id,2}});
        await Render(g,"guide-fish");
        var scroller=g.El<ScrollViewer>("List");scroller.ScrollToVerticalOffset(227);g.Page.UpdateLayout();
        Assert(scroller.ScrollableHeight>0 && scroller.VerticalOffset>0,"scroll");scroller.ScrollToHome();g.Page.UpdateLayout();
        var sections=g.El<StackPanel>("Sections");Fire((Button)sections.Children[0]);Assert(sections.Children[1].Visibility==Visibility.Collapsed,"collapse");Fire((Button)sections.Children[0]);
        Fire(g.B("Progress"));Fire((Button)g.El<StackPanel>("Choices").Children[2]);
        Assert(g.Visible.Count>0 && g.Visible.All(e=>!string.IsNullOrEmpty(e.Name)),"locked");
        var thumb=(Tile)((Button)((WrapPanel)sections.Children[1]).Children[0]).Content;
        Assert(!Chroma(thumb.Picture),"locked thumbnail must be grayscale");
        Assert(Chroma(Art.Picture(g.Visible[0],false,true)),"detail must remain colorful");
        Assert(!Chroma(thumb.Picture),"opening detail must not recolor thumbnail");
        g.Detail(g.Visible[0]); Assert(g.El<Image>("Art").Source!=null,"locked image");
        await Render(g,"guide-locked");Fire(g.B("ExpandArt"));g.Page.UpdateLayout();
        Assert(g.Viewer.IsOpen && g.Viewer.Pose.M11>1,"large creature view");g.Viewer.Close();
        Fire(g.B("Record"));Fire(g.B("About"));Fire(g.B("Return"));
        Fire(g.B("Progress"));Fire((Button)g.El<StackPanel>("Choices").Children[0]);
        Fire(g.B("CoastTab"));Assert(g.Visible.Count==82,"coast");Fire(g.B("BugTab"));Assert(g.Visible.Count==96,"insects");
        await Render(g,"guide-insects");g.Detail(g.Visible.First(e=>e.Name=="猩红蜻蜓"));await Render(g,"guide-bio-detail");
        Fire(g.B("Return"));Fire(g.B("FindItem"));var query=g.El<TextBox>("Query");query.Text="锦鲤";Assert(g.Visible.Count>0,"cross search");query.Text="!!empty!!";Assert(g.Visible.Count==0,"empty");
        g.ShowBook(true);Assert(g.Visible.Count==157 && g.Visible[0].Name=="炒鲜蔬" && g.Visible[2].Id=="2110038","food order");
        await Render(g,"guide-dishes");g.Detail(g.Visible[0]);Fire(g.B("Next"));Fire(g.B("Next"));Assert(g.Selected.Id=="2110038","navigation");
        await Render(g,"guide-dish-detail");Fire(g.B("ExpandArt"));g.Page.UpdateLayout();
        Assert(g.Viewer.IsOpen && g.Viewer.Pose.M11>1,"large dish view");g.Viewer.Close();Fire(g.IngredientLink);
        var list=g.El<WrapPanel>("MaterialList");var fields=g.El<System.Windows.Controls.Primitives.UniformGrid>("Slots");
        Assert(fields.Children.Count==4 && list.Children.Count>0,"ingredients");
        await Render(g,"pantry-gold");
        Fire((Button)fields.Children[1]);Assert(list.Children.Count==139,"fish candidates");
        var search=g.El<TextBox>("MaterialQuery");search.Text="三色锦鲤";Assert(list.Children.Count==1,"candidate search");
        Fire((Button)fields.Children[2]); Assert(search.Text=="" && list.Children.Count>0,"other slot");
        await Render(g,"pantry-crops"); Fire(g.B("DismissPantry"));
        Assert(g.Selected.Id=="2110038" && g.El<Grid>("Pantry").Visibility==Visibility.Collapsed,"close panel");
        var allRules=dishes.SelectMany(e=>e.Field("ingredients").Split('、')).Distinct().ToList();
        foreach(string s in allRules){
            var items=Guide.Candidates(s);
            if(s=="自由搭配"||s=="特殊配方"){Assert(items.Count==0,"no invented items");continue;}
            Assert(items.Count>0 && items.All(m=>File.Exists(Icon(m.File))),"coverage: "+s);
            if(s.Contains("（金）"))Assert(items.All(m=>m.Grade=="gold"),s);
            if(s.Contains("（紫）"))Assert(items.All(m=>m.Grade=="purple"),s);
        }
        Assert(Guide.Candidates("虾（金）").All(m=>!m.Name.Contains("龙虾")),"shrimp vs lobster");
        Assert(Guide.Candidates("海鱼").Count+Guide.Candidates("淡水鱼").Count==139,"fish split");
        Assert(Guide.Candidates("水果 / 鲜花").Any(m=>m.Tags.Contains("鲜花")),"alternatives");
        Console.WriteLine("Total requirements: "+allRules.Count+", all checked");
        g.Detail(g.Visible[0]);Fire(g.IngredientLink);Assert(fields.Children.Count==2,"repeated ingredients");Fire(g.B("DismissPantry"));
        Fire(g.B("Return"));Fire(g.B("FindItem"));query.Text="水果";Assert(g.Visible.Count>0,"ingredients");
        Fire(g.B("Sort"));Fire((Button)g.El<StackPanel>("Choices").Children[2]);Assert(g.Visible.Count>0,"sort");
        Console.WriteLine("PASS: full catalog, live star mapping, unlocked and locked, groups, search, filters, navigation, details");
    }
}
public class Review {
    [STAThread] public static int Main(){
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown }; int result=1;
        app.Dispatcher.BeginInvoke(new Action(async delegate{
            try {await new Launcher().Check();result=0;} catch(Exception e){Console.Error.WriteLine(e.ToString());}
            finally {app.Shutdown();}
        }));app.Run();return result;
    }
}
