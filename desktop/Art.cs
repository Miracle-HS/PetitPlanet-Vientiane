using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Launcher {
    // Keep full-color artwork separate from the desaturated list thumbnail.
    public static class Art {
        static BitmapSource Load(string path) {
            var image=new BitmapImage();
            using(var file=File.OpenRead(path)){
                var header=BitmapFrame.Create(file,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
                int w=header.PixelWidth,h=header.PixelHeight;
                file.Position=0;
                image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
                if(Math.Max(w,h)>384){
                    if(w>=h)image.DecodePixelWidth=384;else image.DecodePixelHeight=384;
                }
                image.StreamSource=file;image.EndInit();image.Freeze();
            }
            return image;
        }
        // Trim only the display copy. Keep the original untouched for full view.
        public static BitmapSource Trim(BitmapSource source){
            var rgba=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            int w=rgba.PixelWidth,h=rgba.PixelHeight,left=w,top=h,right=-1,bottom=-1;
            var pixels=new byte[w*h*4];rgba.CopyPixels(pixels,w*4,0);
            for(int row=0;row<h;row++)for(int col=0;col<w;col++){
                if(pixels[(row*w+col)*4+3]<8)continue;
                left=Math.Min(left,col);right=Math.Max(right,col);
                top=Math.Min(top,row);bottom=Math.Max(bottom,row);
            }
            if(right<left || bottom<top)return source;
            left=Math.Max(0,left-2);top=Math.Max(0,top-2);
            right=Math.Min(w-1,right+2);bottom=Math.Min(h-1,bottom+2);
            var crop=new CroppedBitmap(source,new System.Windows.Int32Rect(left,top,right-left+1,bottom-top+1));
            crop.Freeze();return crop;
        }
        static BitmapSource Original(Entry item) {
            var folder=Path.Combine(Root,"icons-hd");
            foreach(string file in new[]{Path.GetFileName(item.ImagePath), Path.GetFileName(item.Id)+".png"}) {
                var candidate=Path.Combine(folder,file);
                if(!File.Exists(candidate))continue;
                try {
                    var bitmap=Load(candidate);
                    if(Math.Max(bitmap.PixelWidth,bitmap.PixelHeight)>64) return bitmap;
                } catch(IOException) { } catch(NotSupportedException) { }
                catch(FileFormatException) { } catch(UnauthorizedAccessException) { }
                catch(ArgumentException) { }
            }
            return null;
        }
        public static BitmapSource Picture(Entry item,bool gray,bool detail){
            if(item.Color==null){
                var larger=Original(item); item.HasHD=larger!=null;
                item.Color=larger??Load(item.ImagePath);
            }
            if(detail && !item.HasHD) {
                var file=Path.Combine(Root,"_internal","previews",Path.GetFileName(item.ImagePath));
                if(File.Exists(file))return Load(file);
            }
            if(!gray)return item.Color;
            if(item.Mono!=null)return item.Mono;
            var src=new FormatConvertedBitmap(item.Color,PixelFormats.Pbgra32,null,0);
            int w=src.PixelWidth,h=src.PixelHeight,stride=w*4;
            var pixels=new byte[stride*h];src.CopyPixels(pixels,stride,0);
            for(int i=0;i<pixels.Length;i+=4){
                // Rec. 709 on premultiplied channels; preserve transparent edges.
                byte y=(byte)((19*pixels[i]+183*pixels[i+1]+54*pixels[i+2]+128)>>8);
                pixels[i]=pixels[i+1]=pixels[i+2]=y;
            }
            item.Mono=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,stride);
            item.Mono.Freeze();return item.Mono;
        }
    }
}
