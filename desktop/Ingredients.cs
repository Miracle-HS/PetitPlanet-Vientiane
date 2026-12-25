using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;

public partial class Launcher {
    public class Material {
        public string Name {get;set;}
        public string Hint {get;set;}
        public string File {get;set;}
        public string Grade {get;set;}
        public string[] Tags {get;set;}
    }

    public partial class Guide {
        readonly static List<Material> stock=LoadStock();
        int slot;
        string[] requirements;
        public Button IngredientLink;
        static List<Material> LoadStock(){
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("pantry.json"))
            using(var reader=new StreamReader(stream))
                return new JavaScriptSerializer().Deserialize<List<Material>>(reader.ReadToEnd());
        }
        public static List<Material> Candidates(string requirement){
            string grade=requirement.Contains("（金）")?"gold":requirement.Contains("（紫）")?"purple":"";
            var tags=requirement.Replace("（金）","").Replace("（紫）","").Split('/')
                .Select(x=>x.Trim()).Where(x=>x!="紫色" && x!="金色").ToArray();
            return stock.Where(m=>(grade=="" || m.Grade==grade) && tags.Any(t=>m.Tags.Contains(t)))
                .OrderBy(m=>m.Grade==""?0:m.Grade=="white"?1:m.Grade=="purple"?2:3).ToList();
        }
        void SetupPantry(){
            Click("DismissPantry",HidePantry);
            El<TextBox>("MaterialQuery").TextChanged+=delegate {if(Shown("Pantry"))ShowCandidates();};
            var panel=El<Grid>("Pantry");
            panel.MouseLeftButtonDown+=delegate(object source,MouseButtonEventArgs e){
                if(e.OriginalSource==panel){e.Handled=true;HidePantry();}
            };
        }
        void OpenPantry(){
            requirements=Selected.Field("ingredients").Split('、');
            T("FoodTitle").Text=Selected.Name+"  ·  食材参考";
            El<Image>("FoodPicture").Source=Art.Picture(Selected,false,false);
            var slots=El<System.Windows.Controls.Primitives.UniformGrid>("Slots");
            slots.Children.Clear();
            for(int i=0;i<requirements.Length;i++){
                int index=i;var text=Label((i+1)+"   "+requirements[i],15,Ink,true);text.TextAlignment=TextAlignment.Center;
                var b=new Button{Content=text,Margin=new Thickness(4,0,4,0),Padding=new Thickness(6,1,6,1)};
                b.Click+=delegate{SelectSlot(index);};slots.Children.Add(b);
            }
            Show("Pantry",true);SelectSlot(0);
        }
        void HidePantry(){
            Show("Pantry",false);
            if(IngredientLink!=null)IngredientLink.Focus();
        }
        public void SelectSlot(int i){
            var slots=El<System.Windows.Controls.Primitives.UniformGrid>("Slots");
            slot=(i+requirements.Length)%requirements.Length;
            for(int n=0;n<slots.Children.Count;n++)((Button)slots.Children[n]).Background=n==slot?Gold:ColorOf("#F0E6CE");
            slots.Children[slot].Focus();
            var search=El<TextBox>("MaterialQuery");
            if(search.Text.Length==0)ShowCandidates();else search.Clear();
        }
        void ShowCandidates(){
            string rule=requirements[slot];
            var query=El<TextBox>("MaterialQuery").Text.Trim(); Show("MaterialHint",query.Length==0);
            var options=Candidates(rule);
            var result=options.Where(m=>(m.Name+" "+m.Hint+" "+String.Join(" ",m.Tags)).Contains(query)).ToList();
            var list=El<WrapPanel>("MaterialList"); list.Children.Clear();
            T("SlotSummary").Text="第 "+(slot+1)+" 份   /   "+rule+"     ·     "+result.Count+" 种参考";
            var empty=T("MaterialEmpty");
            empty.Text=result.Count>0?"":options.Count>0?"没有匹配的食材，请换个关键词。":
                rule=="自由搭配"?"配方标注为自由搭配，本地资料没有固定用料清单。":
                "本地资料未列出这个配方的具体用料，请以游戏内说明为准。";
            foreach(var item in result){
                var row=new DockPanel();
                var path=Icon(item.File);
                if(path!=null){
                    var known=host.creatures.FirstOrDefault(c=>c.ImagePath==path);
                    var src=known==null ? new BitmapImage(new Uri(path)) : Art.Picture(known,false,false);
                    row.Children.Add(new Image{Source=src,Width=49,Height=49,Margin=new Thickness(0,0,12,0)});
                }
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var name=Label(item.Name,15,Ink,true);text.Children.Add(name);
                var quality=item.Grade=="gold"?"金色":item.Grade=="purple"?"紫色":item.Grade=="white"?"白色":"";
                string sub=String.Join("  ·  ",new[]{quality,item.Hint}.Where(s=>!String.IsNullOrWhiteSpace(s)));
                if(sub.Length>0)text.Children.Add(Label(sub,13,ColorOf(item.Grade=="gold"?"#89520B":item.Grade=="purple"?"#724299":"#6E5B40")));
                row.Children.Add(text);list.Children.Add(new Border{Background=ColorOf("#F4EEDB"),CornerRadius=new CornerRadius(13),Padding=new Thickness(14,4,8,4),Margin=new Thickness(4),Child=row});
            }
            El<ScrollViewer>("MaterialScroll").ScrollToHome();
        }
    }
}
