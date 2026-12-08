using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MoldCore.BodyText {
 public sealed class TextOptions {
  public string Text="模芯123", Font="Microsoft YaHei";
  public double Height=5, WidthRatio=1, Spacing=0, LineGap=2, Angle=0, X=0, Y=0, Depth=0.5;
  public bool Mirror=false, Raised=false, Reverse=false;
  public int Anchor=0;
  public TextOptions Copy(){return (TextOptions)MemberwiseClone();}
  public void Validate() {
   if(string.IsNullOrWhiteSpace(Text)||Text.Length>200) throw new ArgumentException("请输入 1～200 个字符");
   foreach(double n in new[]{Height,WidthRatio,Spacing,LineGap,Angle,X,Y,Depth})
    if(double.IsNaN(n)||double.IsInfinity(n)) throw new ArgumentException("参数必须是有限数值");
   if(Height<0.5||Height>100||WidthRatio<0.1||WidthRatio>10||Depth<=0||Depth>50||Spacing<0||LineGap<0)
    throw new ArgumentException("字高 0.5～100 mm，宽比 0.1～10，深度 0～50 mm，间距不能为负");
  }
 }
 public sealed class ContourData {
  public readonly List<PointF[]> Rings=new List<PointF[]>();
  public double InkArea;
  public int Segments;
  public RectangleF Bounds;
 }
 public static class TextContours {
  [DllImport("gdi32.dll",CharSet=CharSet.Unicode)] static extern uint GetGlyphIndicesW(IntPtr dc,string text,int count,ushort[] indices,uint flags);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
  static void ValidateGlyphs(Graphics g,Font font,string text) {
   IntPtr dc=g.GetHdc(),hf=font.ToHfont(),previous=IntPtr.Zero;
   try {
    previous=SelectObject(dc,hf);ushort[] indices=new ushort[text.Length];
    if(GetGlyphIndicesW(dc,text,text.Length,indices,1)==uint.MaxValue)throw new Exception("字体字形检查失败");
    for(int i=0;i<text.Length;i++)if(!char.IsWhiteSpace(text[i])&&indices[i]==65535)
     throw new ArgumentException("字体缺少字符「"+text[i]+"」，请更换字体；不使用静默替代字形");
   } finally {if(previous!=IntPtr.Zero)SelectObject(dc,previous);DeleteObject(hf);g.ReleaseHdc(dc);}
  }
  public static ContourData Build(TextOptions o) {
   o.Validate();
   using(var family=new FontFamily(o.Font))
   using(var font=new Font(family,1000,FontStyle.Regular,GraphicsUnit.Pixel))
   using(var image=new Bitmap(1,1))
   using(var g=Graphics.FromImage(image))
   using(var format=(StringFormat)StringFormat.GenericTypographic.Clone())
   using(var path=new GraphicsPath(FillMode.Alternate)) {
    format.FormatFlags|=StringFormatFlags.MeasureTrailingSpaces;
    ValidateGlyphs(g,font,o.Text);
    string[] lines=o.Text.Replace("\r","").Split('\n');
    var linePaths=new List<GraphicsPath>();
    try {
     float actualHeight=0;
     foreach(string line in lines)using(var boundsPath=new GraphicsPath()) {
      if(!string.IsNullOrWhiteSpace(line)) {
       boundsPath.AddString(line,family,(int)FontStyle.Regular,1000,new PointF(0,0),format);
       actualHeight=Math.Max(actualHeight,boundsPath.GetBounds().Height);
      }
     }
     if(actualHeight<=0)throw new ArgumentException("文字没有可生成的轮廓");
     float scale=(float)o.Height/actualHeight;
     foreach(string line in lines) {
      var lp=new GraphicsPath(); linePaths.Add(lp);
      float advance=0;
      var letters=StringInfo.GetTextElementEnumerator(line);
      while(letters.MoveNext()) {
       string ch=(string)letters.Current;
       if(!string.IsNullOrWhiteSpace(ch)) lp.AddString(ch,family,(int)FontStyle.Regular,1000,new PointF(advance,0),format);
       advance+=g.MeasureString(ch,font,int.MaxValue,format).Width+(float)(o.Spacing/scale/o.WidthRatio);
      }
     }
     for(int i=0;i<linePaths.Count;i++) {
      var lp=linePaths[i];if(lp.PointCount==0)continue;
      RectangleF b=lp.GetBounds();
      using(var m=new Matrix(scale*(float)o.WidthRatio,0,0,-scale,
       -b.Left*scale*(float)o.WidthRatio,b.Bottom*scale-(float)(i*(o.Height+o.LineGap)))) lp.Transform(m);
      path.AddPath(lp,false);
     }
    } finally {foreach(var p in linePaths)p.Dispose();}
    // Flatten in local millimetres before placement: translation must not alter tessellation or anchoring.
    path.Flatten(null,(float)Math.Min(0.02,o.Height/250));
    RectangleF anchorBounds=path.GetBounds();
    if(o.Anchor<0||o.Anchor>8)throw new ArgumentException("文字锚点无效");
    using(var m=new Matrix(1,0,0,1,-anchorBounds.Left-anchorBounds.Width*(o.Anchor%3)/2f,-anchorBounds.Top-anchorBounds.Height*(o.Anchor/3)/2f))path.Transform(m);
    if(o.Mirror) using(var m=new Matrix(-1,0,0,1,0,0))path.Transform(m);
    double rad=o.Angle*Math.PI/180;float cs=(float)Math.Cos(rad),sn=(float)Math.Sin(rad);
    using(var m=new Matrix(cs,sn,-sn,cs,(float)o.X,(float)o.Y))path.Transform(m);
    // Tolerance is applied after coordinates are converted to millimetres.
    var data=new ContourData();data.Bounds=path.GetBounds();
    PointF[] pts=path.PathPoints;byte[] types=path.PathTypes;
    var ring=new List<PointF>();
    for(int i=0;i<pts.Length;i++) {
     if((types[i]&7)==0) {if(ring.Count!=0)throw new Exception("发现未闭合文字路径");}
     if(ring.Count==0||Distance(ring[ring.Count-1],pts[i])>0.00001)ring.Add(pts[i]);
     if((types[i]&128)!=0) {
      if(ring.Count>1&&Distance(ring[0],ring[ring.Count-1])<0.00001)ring.RemoveAt(ring.Count-1);
      if(ring.Count<3)throw new Exception("文字轮廓退化，请增大字高或更换字体");
      data.Rings.Add(ring.ToArray());data.Segments+=ring.Count;ring.Clear();
     }
    }
    if(ring.Count!=0||data.Segments==0)throw new Exception("文字轮廓未闭合");
    if(data.Segments>12000)throw new Exception("轮廓超过 12000 段，请减少文字或使用更简单的字体");
    foreach(var r in data.Rings) {
     int nesting=0;
     foreach(var other in data.Rings)if(other!=r&&Contains(other,r[0]))nesting++;
     data.InkArea+=Math.Abs(SignedArea(r))*(nesting%2==0?1:-1);
    }
    return data;
   }
  }
  public static double SignedArea(PointF[] p) {double a=0;for(int i=0;i<p.Length;i++){var q=p[(i+1)%p.Length];a+=p[i].X*q.Y-q.X*p[i].Y;}return a/2;}
  static bool Contains(PointF[] p,PointF q) {bool inside=false;for(int i=0,j=p.Length-1;i<p.Length;j=i++)if((p[i].Y>q.Y)!=(p[j].Y>q.Y)&&q.X<(p[j].X-p[i].X)*(q.Y-p[i].Y)/(p[j].Y-p[i].Y)+p[i].X)inside=!inside;return inside;}
  static double Distance(PointF a,PointF b) {double x=a.X-b.X,y=a.Y-b.Y;return Math.Sqrt(x*x+y*y);}
 }
}
