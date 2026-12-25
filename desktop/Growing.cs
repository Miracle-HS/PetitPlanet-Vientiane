using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

public partial class Launcher {
    public class GrowingData {
        public Dictionary<string,string[][]> pairs {get;set;}
        public Dictionary<string,string> variants {get;set;}
        public Dictionary<string,string[]> links {get;set;}
        public string[] fertilizer {get;set;}
    }
    public partial class CollectionHub {
        GrowingData growing;
        Dictionary<string,Entry> plants;
        readonly Dictionary<string,List<string>> promotes=new Dictionary<string,List<string>>();
        readonly Dictionary<string,List<string>> offspring=new Dictionary<string,List<string>>();
        readonly Stack<double> guideOffsets=new Stack<double>();
        public readonly List<Button> PlantLinks=new List<Button>();
        static void AddRelation(Dictionary<string,List<string>> map,string from,string to){
            if(!map.ContainsKey(from))map[from]=new List<string>();
            if(!map[from].Contains(to))map[from].Add(to);
        }
        void LoadGrowing(){
            growing=owner.json.Deserialize<GrowingData>(File.ReadAllText(Path.Combine(Assets,"collection","growing.json")));
            plants=Items.Where(e=>e.Group=="作物" || e.Group=="花").ToDictionary(e=>e.Name);
            foreach(var target in growing.pairs){
                var item=plants[target.Key];item.Description+=" 异色花 配花 ";
                foreach(var pair in target.Value){
                    item.Description+=(pair[0]==pair[1]?" 自交 ":" 杂交 ")+String.Join(" ",pair);
                    foreach(string parent in pair)AddRelation(offspring,parent,target.Key);
                }
            }
            foreach(var link in growing.links){
                plants[link.Key].Description+=" 焕彩果王 "+String.Join(" ",link.Value);
                foreach(string flower in link.Value)AddRelation(promotes,flower,link.Key);
            }
        }
        static TextBlock Tip(string text,bool heading=false){
            var line=Caption(text,heading?16:15,heading?"#285634":"#473A29",heading);
            line.LineHeight=23;line.Margin=new Thickness(0,heading?12:3,0,4);return line;
        }
        Button PlantButton(string target){
            var entry=plants[target];var panel=new StackPanel{Orientation=Orientation.Horizontal};
            panel.Children.Add(new Image{Source=ImageFor(entry,80),Width=32,Height=32,Margin=new Thickness(0,0,5,0)});
            panel.Children.Add(Caption(target,14,Brown,true));
            var b=new Button{Tag=entry,Content=panel,ToolTip="查看培育方式："+target,Margin=new Thickness(0,3,6,3),Padding=new Thickness(9,2,10,2),Background=ColorOf("#FFF9DE")};
            AutomationProperties.SetName(b,"查看 "+target);PlantLinks.Add(b);
            b.Click+=delegate {
                if(chosen==entry)return;
                if(parents.Count>0 && parents.Peek()==entry){LeaveDetail();return;}
                if(parents.Contains(entry)){
                    while(parents.Count>0 && parents.Peek()!=entry){parents.Pop();guideOffsets.Pop();}
                    LeaveDetail();return;
                }
                guideOffsets.Push(GetEl<ScrollViewer>("Info").VerticalOffset);parents.Push(chosen);OpenItem(entry);
            };return b;
        }
        void LinkGroup(StackPanel host,string title,IEnumerable<string> names){
            var group=names.Distinct().ToArray();if(group.Length==0)return;
            host.Children.Add(Tip(title+"   ·   "+group.Length,true));
            var wrap=new WrapPanel();foreach(string name in group)wrap.Children.Add(PlantButton(name));host.Children.Add(wrap);
        }
        void FlowerInfo(StackPanel panel,Entry item){
            string[][] pairs;bool special=growing.pairs.TryGetValue(item.Name,out pairs);
            if(special){
                panel.Children.Add(Tip(pairs.Length>1?"获得途径 · 以下组合任选一种":"获得途径 · 亲本组合",true));
                foreach(var pair in pairs){
                    var wrap=new WrapPanel();bool same=pair[0]==pair[1];
                    wrap.Children.Add(Tip(same?"自交   ":"杂交   "));wrap.Children.Add(PlantButton(pair[0]));
                    wrap.Children.Add(Tip(same?"  × 2 株":" ＋  "));if(!same)wrap.Children.Add(PlantButton(pair[1]));panel.Children.Add(wrap);
                }
            }else{
                panel.Children.Add(Tip("获得途径 · 基础花色",true));
                string region=Field(item,"产地");if(region.Length>0)panel.Children.Add(Tip("产地："+region+"。可寻找对应花种或花株。"));
            }
            panel.Children.Add(Tip("同品种花株相邻种植，旁边留出空格，每天浇水。访客或友邻帮浇可提高出现新色的机会，具体增幅未确认。"));
            if(offspring.ContainsKey(item.Name))LinkGroup(panel,"作为亲本可培育",offspring[item.Name]);
            if(promotes.ContainsKey(item.Name))LinkGroup(panel,"可能促成的焕彩果王",promotes[item.Name]);
        }
        void CropInfo(StackPanel panel,Entry item){
            var type=Field(item,"果实类型");var variety=Field(item,"品种");
            var family=plants.Values.Where(x=>x.Group=="作物" && Field(x,"品种")==variety).ToList();
            bool king=type=="梦幻果王"||type=="焕彩果王";
            panel.Children.Add(Tip("获得途径 · "+type,true));
            if(king){
                panel.Children.Add(Tip("1. 在同一 2×2 田块保留下列两株成熟的"+variety+"，先不要采收。"));
                var parentsRow=new WrapPanel();foreach(string form in new[]{"丰硕","奇异"})parentsRow.Children.Add(PlantButton(family.Single(x=>Field(x,"果实类型")==form).Name));panel.Children.Add(parentsRow);
                panel.Children.Add(Tip("2. 补种"+variety+"幼苗，每天浇水，成熟时有机会长成占四格的梦幻果王。"));
                if(type=="焕彩果王"){
                    panel.Children.Add(Tip("3. 种植能力满级后，梦幻果王才有机会转为焕彩。下列花卉可作为周边配色参考，不需要全部种下，也不保证成功。"));
                    LinkGroup(panel,"可尝试搭配的花",growing.links[item.Name]);
                }else LinkGroup(panel,"满级后可能转化",family.Where(x=>Field(x,"果实类型")=="焕彩果王").Select(x=>x.Name));
            }else{
                string rule;if(!growing.variants.TryGetValue(type,out rule))rule=type=="瘦小"?"长期缺水可能导致退化。想避免瘦小，请每天浇水。":"种下"+variety+"并每天浇水，成熟后采收。";
                panel.Children.Add(Tip(rule));
                LinkGroup(panel,"同品种变异",family.Where(x=>x!=item && new[]{"丰硕","奇异","梦幻果王"}.Contains(Field(x,"果实类型"))).Select(x=>x.Name));
            }
            var help=new Expander{Header="施肥指南 · 提质、增产和速生",Margin=new Thickness(0,10,0,10),FontSize=15,Foreground=ColorOf("#285634"),FontWeight=FontWeights.Bold};
            var list=new StackPanel();foreach(string t in growing.fertilizer){var line=Tip(t);line.FontWeight=FontWeights.Normal;list.Children.Add(line);}help.Content=list;
            help.Expanded+=delegate{help.Dispatcher.BeginInvoke(new Action(()=>help.BringIntoView()));};panel.Children.Add(help);
        }
        void GrowingInfo(StackPanel panel,Entry e){
            PlantLinks.Clear();
            if(e.Group=="花")FlowerInfo(panel,e);else if(e.Group=="作物")CropInfo(panel,e);
            else return;
            panel.Children.Add(Caption("培育条件仅供参考，暂无可核实的成功率。",13,"#655B46"));
        }
    }
}
