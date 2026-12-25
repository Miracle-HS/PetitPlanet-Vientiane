using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Json=System.Collections.Generic.Dictionary<string,object>;

public partial class Launcher {
    public class CraftData {
        public Dictionary<string,Blueprint> recipes {get;set;}
        public Dictionary<string,string> ways {get;set;}
        public Dictionary<string,string> hints {get;set;}
    }
    public class Blueprint {
        public string card {get;set;}
        public Supply[] materials {get;set;}
    }
    public class Supply {
        public string name {get;set;}
        public int count {get;set;}
    }

    public partial class CollectionHub {
        CraftData craft;
        readonly Dictionary<string,Entry> supplies=new Dictionary<string,Entry>();
        public readonly List<Button> MaterialLinks=new List<Button>();

        bool CanMake(Entry item){return item.Category=="家具" && craft.recipes.ContainsKey(item.Id);}
        void LoadCrafting(){
            var path=Path.Combine(Assets,"collection","crafting.json");
            craft=owner.json.Deserialize<CraftData>(File.ReadAllText(path));
            foreach(var name in craft.recipes.Values.SelectMany(r=>r.materials).Select(m=>m.name).Distinct()){
                supplies[name]=Items.Single(e=>e.Name==name && (e.Category=="杂物" || Kind(e)=="生物" || (e.Category=="植物" && name!="竹子")));
            }
            foreach(var item in Items.Where(CanMake)){
                var recipe=craft.recipes[item.Id];
                item.Description+=" 可制作 配方 创想卡 "+recipe.card+" "+String.Join(" ",recipe.materials.Select(m=>m.name));
            }
        }

        void CraftInfo(StackPanel facts,Entry item,Json fields){
            MaterialLinks.Clear();
            string way;
            if(item.Category=="杂物" || item.Name=="杂草"){
                if(craft.hints.TryGetValue(item.Name,out way))fields["获得途径"]=way;
            }
            if(item.Category!="家具" || components.ContainsKey(item))return;
            if(craft.ways.TryGetValue(item.Id,out way))fields["获得途径"]=way;
            Blueprint recipe;
            if(!craft.recipes.TryGetValue(item.Id,out recipe))return;
            var heading=new DockPanel{Margin=new Thickness(0,7,0,6)};
            heading.Children.Add(Caption("制作配方",18,Brown,true));
            var hint=Caption("点击材料查看详情",13,"#694C31");
            hint.HorizontalAlignment=HorizontalAlignment.Right;heading.Children.Add(hint);facts.Children.Add(heading);
            var row=new WrapPanel{Margin=new Thickness(0,0,0,8)};
            foreach(var part in recipe.materials){
                var entry=supplies[part.name];
                var content=new DockPanel{Width=216};
                var pic=new Image{Source=ImageFor(entry,112),Width=46,Height=46,Margin=new Thickness(0,0,8,0)};
                var amount=Caption("× "+part.count,16,"#81421F",true);
                DockPanel.SetDock(amount,Dock.Right);content.Children.Add(amount);content.Children.Add(pic);
                content.Children.Add(Caption(part.name,15,Brown,true));
                var button=new Button{Content=content,Tag=entry,ToolTip="查看"+part.name,Background=ColorOf("#FFF9E9"),
                    Margin=new Thickness(0,2,8,5),Padding=new Thickness(10,5,10,5)};
                AutomationProperties.SetName(button,part.name+" × "+part.count);
                button.Click+=delegate{parents.Push(item);OpenItem(entry);};
                MaterialLinks.Add(button);row.Children.Add(button);
            }
            facts.Children.Add(row);
            var origin=String.IsNullOrEmpty(recipe.card)?"待确认":recipe.card;
            if(origin.Length>26)origin=origin.Replace("：「","：\n「");
            var source=Caption("创想卡来源："+origin,15,Brown,true);
            source.LineHeight=23;source.Margin=new Thickness(0,0,0,8);facts.Children.Add(source);
            if(fields.ContainsKey("获得途径")){
                fields["成品获取"]=fields["获得途径"];fields.Remove("获得途径");
            }
        }
    }
}
