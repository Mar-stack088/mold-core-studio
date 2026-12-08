using System.Drawing;
using System.Drawing.Drawing2D;
namespace MoldCore.BodyText {
 public static class FeatureArtwork {
  public static Bitmap Render(bool engraving,int width,int height) {
   var image=new Bitmap(width,height);
   using(var g=Graphics.FromImage(image)) {
    g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Color.FromArgb(17,26,39));
    g.ScaleTransform(width/200f,height/130f);
    using(var grid=new Pen(Color.FromArgb(30,51,73),0.8f)) {
     for(int x=0;x<220;x+=20)g.DrawLine(grid,x,0,x,130);
     for(int y=0;y<140;y+=20)g.DrawLine(grid,0,y,200,y);
    }
    PointF[] top={new PointF(98,16),new PointF(172,52),new PointF(98,88),new PointF(24,52)};
    using(var left=new SolidBrush(Color.FromArgb(75,104,132)))g.FillPolygon(left,new[]{top[3],top[2],new PointF(98,116),new PointF(24,80)});
    using(var right=new SolidBrush(Color.FromArgb(40,67,94)))g.FillPolygon(right,new[]{top[2],top[1],new PointF(172,80),new PointF(98,116)});
    using(var fill=new SolidBrush(Color.FromArgb(176,201,221)))g.FillPolygon(fill,top);
    using(var edge=new Pen(Color.FromArgb(112,183,245),1.4f))g.DrawPolygon(edge,top);
    if(engraving) {
     using(var path=new GraphicsPath())using(var family=new FontFamily("Segoe UI")) {
      path.AddString("A01",family,(int)FontStyle.Bold,28,new PointF(0,0),StringFormat.GenericDefault);
      using(var matrix=new Matrix(1,0.48f,-1,0.48f,86,30))path.Transform(matrix);
      using(var dark=new SolidBrush(Color.FromArgb(18,45,72)))g.FillPath(dark,path);
      using(var pen=new Pen(Color.FromArgb(42,134,218),0.7f))g.DrawPath(pen,path);
     }
    } else {
     using(var dark=new SolidBrush(Color.FromArgb(17,36,56)))g.FillEllipse(dark,80,43,38,19);
     using(var pen=new Pen(Color.FromArgb(32,130,246),2.2f)) {
      g.DrawEllipse(pen,80,43,38,19);g.DrawLine(pen,43,89,86,110);g.DrawLine(pen,43,85,43,94);g.DrawLine(pen,86,106,86,115);
      g.DrawEllipse(pen,56,39,6,3);g.DrawEllipse(pen,130,61,6,3);
     }
    }
   }return image;
  }
 }
}
