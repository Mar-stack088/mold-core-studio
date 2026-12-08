using System;
using System.Collections.Generic;
namespace MoldCore.Geometry {
 internal sealed class BoundarySegment {
  internal bool Circular,Linear;
  internal double X,Y,Z,Radius,Angle,Length,NX,NY,NZ;
 }
 internal sealed class CircularBoundary {
  internal double X,Y,Z,Radius;
  internal bool Compound;
 }
 internal static class HoleBoundaryRecognition {
  internal static bool TryRecognize(IList<BoundarySegment> edges,double perimeter,out CircularBoundary result) {
   result=null;if(edges==null||edges.Count==0||edges.Count>64||!(perimeter>0))return false;
   BoundarySegment first=null;foreach(var e in edges)if(e.Circular){first=e;break;}
   if(first==null)return false;
   double norm=Math.Sqrt(first.NX*first.NX+first.NY*first.NY+first.NZ*first.NZ);
   if(!(norm>0.99&&norm<1.01))return false;
   var radii=new List<double>();var angles=new List<double>();double total=0,straight=0;int lines=0;
   const double tol=0.0001;
   foreach(var e in edges) {
    if(!Finite(e.Length)||e.Length<=0)return false;total+=e.Length;
    if(e.Linear){straight+=e.Length;lines++;continue;}
    if(!e.Circular||!Finite(e.Radius)||!Finite(e.Angle)||e.Radius<=0||e.Angle<=0||e.Angle>360.0001)return false;
    if(Dist(e.X-first.X,e.Y-first.Y,e.Z-first.Z)>tol)return false;
    double en=Math.Sqrt(e.NX*e.NX+e.NY*e.NY+e.NZ*e.NZ);if(!(en>0.99&&en<1.01))return false;
    double dot=(e.NX*first.NX+e.NY*first.NY+e.NZ*first.NZ)/(norm*en);if(Math.Abs(dot)<0.999999)return false;
    if(Math.Abs(e.Length-e.Radius*e.Angle*Math.PI/180)>Math.Max(tol,e.Length*1e-6))return false;
    int k=radii.FindIndex(r=>Math.Abs(r-e.Radius)<=tol);if(k<0){radii.Add(e.Radius);angles.Add(0);k=radii.Count-1;}
    angles[k]+=e.Angle;
   }
   if(Math.Abs(total-perimeter)>Math.Max(tol,perimeter*1e-6))return false;
   bool compound=false;double radius=0;
   if(radii.Count==1&&lines==0&&Math.Abs(angles[0]-360)<0.0001)radius=radii[0];
   else if(radii.Count==2&&lines==2&&angles[0]>180&&angles[0]<360&&Math.Abs(angles[0]-angles[1])<0.0001) {
    double gap=Math.Abs(radii[0]-radii[1]);if(Math.Abs(straight-2*gap)>tol)return false;
    radius=Math.Max(radii[0],radii[1]);compound=true;
   } else return false;
   result=new CircularBoundary{X=first.X,Y=first.Y,Z=first.Z,Radius=radius,Compound=compound};return true;
  }
  static bool Finite(double x){return !double.IsNaN(x)&&!double.IsInfinity(x);}
  static double Dist(double x,double y,double z){return Math.Sqrt(x*x+y*y+z*z);}
 }
}
