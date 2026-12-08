using System;
using System.Drawing;
using MoldCore.BodyText;
class ContourTests {
 static void Need(bool b,string s) {if(!b)throw new Exception(s);}
 static int Main() {try {
  foreach(string s in new[]{"口","日","回","B","8","模芯123"}) {
   var o=new TextOptions();o.Text=s;
   var p=TextContours.Build(o);
   Need(p.Rings.Count>0&&p.InkArea>0,s+" empty");
   foreach(var r in p.Rings) Need(r.Length>=3,s+" invalid ring");
   if(s=="口"||s=="回"||s=="8") Need(p.Rings.Count>=2,s+" missing holes");
   Console.WriteLine("PASS "+s+" rings="+p.Rings.Count+" segments="+p.Segments+" area="+p.InkArea.ToString("F4"));
  }
  var a=new TextOptions();a.Text="口";var b=TextContours.Build(a);a.Height*=2;var c=TextContours.Build(a);
  Need(Math.Abs(c.InkArea/b.InkArea-4)<0.03,"height scaling");
  a.Text="口\n口";Need(TextContours.Build(a).Rings.Count==b.Rings.Count*2,"multiline");
  var spaced=new TextOptions{Text="口口"};float before=TextContours.Build(spaced).Bounds.Width;spaced.Spacing=1;
  Need(Math.Abs(TextContours.Build(spaced).Bounds.Width-before-1)<0.001,"spacing not millimetres");
  var anchored=new TextOptions{Text="示例文本",Anchor=4};var centered=TextContours.Build(anchored).Bounds;
  Need(Math.Abs(centered.Left+centered.Right)<0.001&&Math.Abs(centered.Top+centered.Bottom)<0.001,"center anchor incorrect");
  a.Text="口";a.Height=5;a.Angle=30;a.Mirror=true;Need(Math.Abs(TextContours.Build(a).InkArea/b.InkArea-1)<0.02,"rotation/mirror area");
  a.Font="Arial";a.Text="模";bool missing=false;try{TextContours.Build(a);}catch(ArgumentException){missing=true;}Need(missing,"missing glyph silently accepted");
  a.Text="";bool bad=false;try {TextContours.Build(a);}catch(ArgumentException){bad=true;}Need(bad,"empty accepted");
  Console.WriteLine("ALL CONTOUR TESTS PASS");return 0;
 }catch(Exception e){Console.WriteLine("FAIL "+e.Message);return 1;}}
}
