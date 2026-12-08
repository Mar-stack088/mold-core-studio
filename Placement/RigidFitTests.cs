using System;using MoldCore.Placement;
class RigidFitTests {
 static void Assert(bool x,string m){if(!x)throw new Exception(m);}
 static void Reject(double[][] x,double[][] y){try{RigidFit.Solve(x,y);throw new Exception("accepted invalid");}catch(ArgumentException){}}
 static int Main(){try{
  double[][] a={new[]{0.0,0,0},new[]{20.0,0,0},new[]{0.0,30,0},new[]{4.0,9,13}};
  for(int n=0;n<80;n++) {double t=n*Math.PI/39;double c=Math.Cos(t),s=Math.Sin(t);double[][] b=new double[a.Length][];for(int i=0;i<a.Length;i++)b[i]=new[]{-a[i][1]+123,c*a[i][0]-s*a[i][2]-57,s*a[i][0]+c*a[i][2]+88};var f=RigidFit.Solve(a,b);Assert(f.MaxError<1e-8,"rigid pose "+n);Assert(Math.Abs(f.Determinant-1)<1e-10,"proper rotation");}
  double[][] planar={a[0],a[1],a[2]};var identity=RigidFit.Solve(planar,planar);Assert(identity.MaxError<1e-8,"planar");
  double[][] mirrored=new double[a.Length][];for(int i=0;i<a.Length;i++)mirrored[i]=new[]{-a[i][0],a[i][1],a[i][2]};var mir=RigidFit.Solve(a,mirrored);Assert(mir.MaxError>1&&mir.Determinant>0,"reject reflection as exact");
  double[][] noisy=new double[a.Length][];for(int i=0;i<a.Length;i++)noisy[i]=new[]{a[i][0]+(i==2?.1:0),a[i][1],a[i][2]};var fit=RigidFit.Solve(a,noisy);Assert(fit.Rms>0&&fit.MaxError<.1,"noise fit");
  Reject(new[]{a[0],a[0],a[2]},planar);Reject(new[]{new[]{0.0,0,0},new[]{1.0,0,0},new[]{2.0,0,0}},planar);Reject(new[]{a[0],a[1]},new[]{a[0],a[1]});
  var bad=new[]{new[]{double.NaN,0,0},a[1],a[2]};Reject(bad,planar);
  Console.WriteLine("RIGID_FIT PASS: 80 poses, planar, reflection, noise, invalid inputs");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}}
}
