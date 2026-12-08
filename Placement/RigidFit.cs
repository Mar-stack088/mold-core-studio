using System;
namespace MoldCore.Placement {
 public sealed class RigidFit {
  public double[,] Rotation=new double[3,3];public double[] Translation=new double[3],Errors;public double Rms,MaxError;
  public double Determinant {get{var r=Rotation;return r[0,0]*(r[1,1]*r[2,2]-r[1,2]*r[2,1])-r[0,1]*(r[1,0]*r[2,2]-r[1,2]*r[2,0])+r[0,2]*(r[1,0]*r[2,1]-r[1,1]*r[2,0]);}}
  public double[] Apply(double[] p){var q=new double[3];for(int i=0;i<3;i++){q[i]=Translation[i];for(int j=0;j<3;j++)q[i]+=Rotation[i,j]*p[j];}return q;}
  public static RigidFit Solve(double[][] from,double[][] to){
   Validate(from);Validate(to);if(from.Length!=to.Length)throw new ArgumentException("两侧点数必须一致");
   int n=from.Length;var ca=Center(from);var cb=Center(to);var s=new double[3,3];
   for(int k=0;k<n;k++)for(int i=0;i<3;i++)for(int j=0;j<3;j++)s[i,j]+=(from[k][i]-ca[i])*(to[k][j]-cb[j]);
   double xx=s[0,0],xy=s[0,1],xz=s[0,2],yx=s[1,0],yy=s[1,1],yz=s[1,2],zx=s[2,0],zy=s[2,1],zz=s[2,2];
   double[,] h={{xx+yy+zz,yz-zy,zx-xz,xy-yx},{yz-zy,xx-yy-zz,xy+yx,zx+xz},{zx-xz,xy+yx,-xx+yy-zz,yz+zy},{xy-yx,zx+xz,yz+zy,-xx-yy+zz}};
   var v=new double[4,4];for(int i=0;i<4;i++)v[i,i]=1;
   for(int it=0;it<100;it++){
    int p=0,q=1;double max=0,scale=0;for(int i=0;i<4;i++){scale=Math.Max(scale,Math.Abs(h[i,i]));for(int j=i+1;j<4;j++)if(Math.Abs(h[i,j])>max){max=Math.Abs(h[i,j]);p=i;q=j;}}
    if(max<Math.Max(1e-25,scale*1e-15))break;
    double theta=.5*Math.Atan2(2*h[p,q],h[q,q]-h[p,p]),c=Math.Cos(theta),sn=Math.Sin(theta),pp=h[p,p],qq=h[q,q],pq=h[p,q];
    h[p,p]=c*c*pp-2*c*sn*pq+sn*sn*qq;h[q,q]=sn*sn*pp+2*c*sn*pq+c*c*qq;h[p,q]=h[q,p]=0;
    for(int k=0;k<4;k++){if(k!=p&&k!=q){double kp=h[k,p],kq=h[k,q];h[k,p]=h[p,k]=c*kp-sn*kq;h[k,q]=h[q,k]=sn*kp+c*kq;}double vp=v[k,p],vq=v[k,q];v[k,p]=c*vp-sn*vq;v[k,q]=sn*vp+c*vq;}
   }
   int largest=0;for(int i=1;i<4;i++)if(h[i,i]>h[largest,largest])largest=i;
   double w=v[0,largest],x=v[1,largest],y=v[2,largest],z=v[3,largest];
   var f=new RigidFit();f.Rotation=new double[,]{{1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)},{2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)},{2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)}};
   for(int i=0;i<3;i++){f.Translation[i]=cb[i];for(int j=0;j<3;j++)f.Translation[i]-=f.Rotation[i,j]*ca[j];}
   f.Errors=new double[n];double sum=0;for(int k=0;k<n;k++){double e=Distance(f.Apply(from[k]),to[k]);f.Errors[k]=e;sum+=e*e;f.MaxError=Math.Max(f.MaxError,e);}f.Rms=Math.Sqrt(sum/n);return f;
  }
  static double[] Center(double[][] p){var c=new double[3];for(int i=0;i<p.Length;i++)for(int j=0;j<3;j++)c[j]+=(p[i][j]-p[0][j])/p.Length;for(int j=0;j<3;j++)c[j]+=p[0][j];return c;}
  static double Distance(double[] a,double[] b){double s=0;for(int j=0;j<3;j++){double d=a[j]-b[j];s+=d*d;}return Math.Sqrt(s);}
  static void Validate(double[][] p){
   if(p==null||p.Length<3)throw new ArgumentException("至少需要三对不共线的定位点");
   for(int i=0;i<p.Length;i++){if(p[i]==null||p[i].Length!=3)throw new ArgumentException("点坐标不完整");foreach(double d in p[i])if(double.IsNaN(d)||double.IsInfinity(d))throw new ArgumentException("点坐标无效");for(int j=0;j<i;j++)if(Distance(p[i],p[j])<1e-6)throw new ArgumentException("定位点重复，请选不同位置");}
   int far=1;for(int i=2;i<p.Length;i++)if(Distance(p[i],p[0])>Distance(p[far],p[0]))far=i;
   double len=Distance(p[far],p[0]),best=0;for(int i=1;i<p.Length;i++){double x=p[far][0]-p[0][0],y=p[far][1]-p[0][1],z=p[far][2]-p[0][2],u=p[i][0]-p[0][0],v=p[i][1]-p[0][1],w=p[i][2]-p[0][2];double a=y*w-z*v,b=z*u-x*w,c=x*v-y*u;best=Math.Max(best,Math.Sqrt(a*a+b*b+c*c));}
   if(best/len<Math.Max(1e-6,len*1e-6))throw new ArgumentException("定位点共线或过于接近直线，请增加侧向定位点");
  }
 }
}
