using System;using System.IO;using System.Drawing;using System.Collections.Generic;
namespace WhaleDesk {
 // Geometry is observation data. The model still confirms the game and label.
 public static class AwayButtonTarget {
  static bool Yellow(Color c){return c.R>=180&&c.G>=140&&c.B<=120&&c.R>=c.G&&c.G-c.B>=70;}
  static bool ButtonDark(Color c){return c.R>=20&&c.R<=45&&c.G>=20&&c.G<=50&&c.B>=25&&c.B<=60&&Math.Abs(c.R-c.G)<=10&&c.B>=c.G&&c.B-c.G<=18;}
  static List<Rectangle> Candidates(Bitmap picture){
   if(picture.Width<600||picture.Height<400||picture.Width>3840||picture.Height>2160)throw new IOException("畫面尺寸不符，未點擊。");
   int left=picture.Width*600/1000,top=picture.Height*700/1000,right=picture.Width*950/1000,bottom=picture.Height*950/1000;
   int width=right-left,height=bottom-top;
   var pixels=new bool[width*height];var yellow=new bool[pixels.Length];var visited=new bool[pixels.Length];
   for(int y=0;y<height;y++)for(int x=0;x<width;x++){var colour=picture.GetPixel(left+x,top+y);int index=y*width+x;yellow[index]=Yellow(colour);pixels[index]=yellow[index]||ButtonDark(colour);}
   var candidates=new List<Rectangle>();var queue=new Queue<int>();
   for(int i=0;i<pixels.Length;i++){
    if(!pixels[i]||visited[i])continue;queue.Enqueue(i);visited[i]=true;int minX=width,minY=height,maxX=0,maxY=0,count=0,yellowCount=0;
    while(queue.Count>0){int p=queue.Dequeue(),x=p%width,y=p/width;count++;if(yellow[p])yellowCount++;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
     foreach(int n in new[]{x>0?p-1:-1,x+1<width?p+1:-1,y>0?p-width:-1,y+1<height?p+width:-1})if(n>=0&&pixels[n]&&!visited[n]){visited[n]=true;queue.Enqueue(n);}
    }
    var box=new Rectangle(left+minX,top+minY,maxX-minX+1,maxY-minY+1);
    if(box.Width<picture.Width*.08||box.Width>picture.Width*.25||box.Height<picture.Height*.04||box.Height>picture.Height*.12||count<box.Width*box.Height*.60||yellowCount<box.Width*box.Height*.05)continue;
    if(minX==0||minY==0||maxX==width-1||maxY==height-1)continue;
    candidates.Add(box);
   }
   return candidates;
  }
  static Point Centre(Rectangle target,Bitmap picture){return new Point((int)Math.Round((target.Left+target.Width/2)*1000.0/picture.Width),(int)Math.Round((target.Top+target.Height/2)*1000.0/picture.Height));}
  public static string Hint(string png){
   using(var stream=new MemoryStream(Convert.FromBase64String(png)))using(var picture=new Bitmap(stream)){
    var candidates=Candidates(picture);
    if(candidates.Count!=1)return "目前畫面沒有唯一可核對的含黃色元素的按鈕候選；不可猜測按鈕位置。";
    var point=Centre(candidates[0],picture);
    return "本張圖片的像素偵測提供一個含黃色元素的按鈕候選，中心的0至1000座標為 x="+point.X+"、y="+point.Y+"。這只是位置資料，不代表允許點擊。你必須自行查看整張圖，確認目標遊戲及候選中的『開始遊戲』文字、無彈窗且按鈕可用；僅在全部符合時，click_start 使用上述座標，不要重新估算。若它不是開始遊戲按鈕，請勿選用。";
   }
  }
  public static AwayDecision Refine(AwayDecision model,string png){
   if(model.decision!="click_start")return model;
   using(var stream=new MemoryStream(Convert.FromBase64String(png)))using(var picture=new Bitmap(stream)){
    int mx=picture.Width*model.x/1000,my=picture.Height*model.y/1000;
    var candidates=Candidates(picture).FindAll(box=>box.Contains(mx,my));
    if(candidates.Count!=1)throw new IOException("模型指出的位置無法核對為唯一的開始按鈕，未點擊；請重新觀察。");
    var target=candidates[0];var centre=Centre(target,picture);int px=picture.Width*centre.X/1000,py=picture.Height*centre.Y/1000;
    if(!target.Contains(new Rectangle(px-26,py-14,52,28)))throw new IOException("按鈕中央沒有足夠的驗證範圍，未點擊。");
    return new AwayDecision{decision=model.decision,game=model.game,reason=model.reason,x=centre.X,y=centre.Y};
   }
  }
 }
}