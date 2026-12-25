using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Launcher {
    // Both books are laid out inside a Viewbox. Do all pan/zoom arithmetic in
    // the stationary canvas coordinates, not relative to the moving image.
    public sealed class PictureViewer {
        readonly Grid layer;
        readonly Canvas viewport;
        readonly Image picture;
        readonly MatrixTransform transform=new MatrixTransform();
        readonly Action onClose;
        double fit, scale, x, y;
        Point down, origin;
        bool pressed, dragged;
        public bool IsOpen {get{return layer.Visibility==Visibility.Visible;}}
        public Matrix Pose {get{return transform.Matrix;}}
        Point Center {get{return new Point(viewport.ActualWidth/2,viewport.ActualHeight/2);}}
        public PictureViewer(Grid parent,Action close){
            onClose=close;
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("PictureViewer.xaml"))
                layer=(Grid)XamlReader.Load(s);
            parent.Children.Add(layer);Panel.SetZIndex(layer,100);
            viewport=(Canvas)layer.FindName("Viewport");picture=(Image)layer.FindName("Picture");
            picture.RenderTransform=transform;
            viewport.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                e.Handled=true;Close();
            };
            viewport.SizeChanged+=delegate {if(IsOpen) Reset();};
            viewport.MouseWheel+=delegate(object sender,MouseWheelEventArgs e){
                Cancel();Zoom(Math.Pow(1.20,e.Delta/120.0),e.GetPosition(viewport));e.Handled=true;
            };
            viewport.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                viewport.Focus();
                if(viewport.CaptureMouse()) Begin(e.GetPosition(viewport));
                e.Handled=true;
            };
            viewport.MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!pressed)return;
                if(e.LeftButton!=MouseButtonState.Pressed){Cancel();return;}
                Drag(e.GetPosition(viewport));e.Handled=true;
            };
            viewport.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                End(e.GetPosition(viewport));e.Handled=true;
            };
            viewport.LostMouseCapture+=delegate {pressed=dragged=false;CursorState();};
            layer.IsVisibleChanged+=delegate {if(!layer.IsVisible) Cancel();};
        }
        public void Open(string name,BitmapSource source){
            picture.Source=source;picture.Width=source.PixelWidth;picture.Height=source.PixelHeight;
            System.Windows.Automation.AutomationProperties.SetName(viewport,name+"，滚轮缩放，拖动平移，右键或 Esc 返回详情");
            layer.Visibility=Visibility.Visible;layer.UpdateLayout();Reset();viewport.Focus();
        }
        public void Close(){
            if(!IsOpen)return;
            Cancel();layer.Visibility=Visibility.Collapsed;picture.Source=null;onClose();
        }
        void Cancel(){
            pressed=dragged=false;
            if(viewport.IsMouseCaptured)viewport.ReleaseMouseCapture();
            CursorState();
        }
        void CursorState(){viewport.Cursor=dragged?Cursors.SizeAll:Cursors.Hand;}
        void Reset(){
            Cancel();if(picture.Source==null || Center.X<=0 || Center.Y<=0)return;
            fit=Math.Min(viewport.ActualWidth/picture.Width,viewport.ActualHeight/picture.Height);
            scale=fit;Place(0,0);
        }
        static double Bound(double offset,double extent,double size){
            return extent<=size ? (size-extent)/2 : Math.Max(size-extent,Math.Min(0,offset));
        }
        void Place(double left,double top){
            x=Bound(left,picture.Width*scale,viewport.ActualWidth);
            y=Bound(top,picture.Height*scale,viewport.ActualHeight);
            transform.Matrix=new Matrix(scale,0,0,scale,x,y);
        }
        public void Zoom(double ratio,Point anchor){
            if(!IsOpen || scale<=0)return;
            var next=Math.Min(8*fit,Math.Max(fit,scale*ratio));
            var change=next/scale;scale=next;
            Place(anchor.X-(anchor.X-x)*change,anchor.Y-(anchor.Y-y)*change);
        }
        public void Begin(Point pt){down=pt;origin=new Point(x,y);pressed=true;dragged=false;}
        public void Drag(Point pt){
            if(!pressed)return;
            Vector delta=pt-down;
            if(!dragged && Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            dragged=true;CursorState();Place(origin.X+delta.X,origin.Y+delta.Y);
        }
        public void End(Point pt){
            if(!pressed)return;
            Drag(pt);bool click=!dragged;Cancel();
            if(!click)return;
            if(scale>fit*1.00001)Reset();else Zoom(Math.Max(2.5,1/fit),pt);
        }
        public bool HandleKey(KeyEventArgs e){
            if(!IsOpen)return false;
            switch(e.Key){
                case Key.Escape:Close();break;
                case Key.Add:case Key.OemPlus:Zoom(1.25,Center);break;
                case Key.Subtract:case Key.OemMinus:Zoom(.8,Center);break;
                case Key.D0:case Key.NumPad0:Reset();break;
                case Key.Left:Place(x+65,y);break;case Key.Right:Place(x-65,y);break;
                case Key.Up:Place(x,y+65);break;case Key.Down:Place(x,y-65);break;
                default:return true;
            }
            e.Handled=true;return true;
        }
    }
}
