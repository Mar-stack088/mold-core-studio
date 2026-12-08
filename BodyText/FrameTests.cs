using System;using MoldCore.BodyText;
class FrameTests{
 static double Dot(double[] a,double[] b){return a[0]*b[0]+a[1]*b[1]+a[2]*b[2];}
 static void Need(bool b,string s){if(!b)throw new Exception(s);}
 static int Main(){try{
 double[][] axes={new[]{0.0,0,0,1,0,0,0,1,0},new[]{0.0,0,0,-1,0,0,0,1,0},new[]{0.0,0,0,0,1,0,0,0,1},new[]{0.0,0,0,0,-1,0,0,0,1},new[]{0.0,0,0,1,0,0,0,0,1},new[]{0.0,0,0,-1,0,0,0,0,1}};
 double[] sight={-0.8,-0.36,-0.48},up={-0.4,-0.18,0.88},right={sight[1]*up[2]-sight[2]*up[1],sight[2]*up[0]-sight[0]*up[2],sight[0]*up[1]-sight[1]*up[0]};
 foreach(var axis in axes){var f=TextBinding.FrameForView(axis,sight,up);double[] h={f[3],f[4],f[5]},v={f[6],f[7],f[8]},n={h[1]*v[2]-h[2]*v[1],h[2]*v[0]-h[0]*v[2],h[0]*v[1]-h[1]*v[0]};Need(Math.Abs(Dot(h,h)-1)<1e-8&&Math.Abs(Dot(v,v)-1)<1e-8&&Math.Abs(Dot(h,v))<1e-8,"orthonormal frame");Need(Dot(h,right)>0&&Dot(v,up)>0&&Math.Abs(Dot(h,up))<1e-8,"text frame must read screen right/up");Need(Dot(n,sight)<0,"text must face viewer");}
 Console.WriteLine("PASS SIX FACE NORMALS / SCREEN-RIGHT TEXT / VIEWER-FACING / NO MIRROR");return 0;
 }catch(Exception ex){Console.WriteLine("FAIL "+ex.Message);return 1;}}
}
