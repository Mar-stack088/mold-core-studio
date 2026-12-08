using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Reflection;

namespace MoldCore.BodyText {
 public sealed class TextBinding {
  public object App, Editor, Part, SourceBody, PlaneReference, PositionPoint;
  public double[] SupportAxis;
  public double[] Axis;
  public string LastPositionNote;
  public TextBinding(object app,object editor,object part,object body,object plane) {
   App=app;Editor=editor;Part=part;SourceBody=body;PlaneReference=plane;
   dynamic e=editor;dynamic ms=e.GetService("MeasurableService");
   dynamic measure=ms.GetMeasurable(plane,(short)7);
   object values=new object[]{0.0,0.0,0.0,0.0,0.0,0.0,0.0,0.0,0.0};
   measure.GetPlane(ref values);object[] a=(object[])values;Axis=new double[9];
   for(int i=0;i<9;i++)Axis[i]=Convert.ToDouble(a[i]);
   // B427 live probe: GetPlane origin is in millimetres (Z=10 for a 10 mm offset plane).
   double ul=Length(Axis,3),vl=Length(Axis,6);
   if(ul<0.99||vl<0.99)throw new Exception("无法取得有效刻字平面坐标系");
   for(int i=3;i<6;i++)Axis[i]/=ul;
   for(int i=6;i<9;i++)Axis[i]/=vl;
   SupportAxis=(double[])Axis.Clone();
  }
  public static double[] FrameForView(double[] axis,double[] sight,double[] up) {
   double[] n={axis[4]*axis[8]-axis[5]*axis[7],axis[5]*axis[6]-axis[3]*axis[8],axis[3]*axis[7]-axis[4]*axis[6]};
   if(n[0]*sight[0]+n[1]*sight[1]+n[2]*sight[2]>0)for(int i=0;i<3;i++)n[i]=-n[i];
   double[] h={up[1]*n[2]-up[2]*n[1],up[2]*n[0]-up[0]*n[2],up[0]*n[1]-up[1]*n[0]};
   double length=Length(h,0);
   if(length<1e-8){double[] right={sight[1]*up[2]-sight[2]*up[1],sight[2]*up[0]-sight[0]*up[2],sight[0]*up[1]-sight[1]*up[0]};double dot=right[0]*n[0]+right[1]*n[1]+right[2]*n[2];for(int i=0;i<3;i++)h[i]=right[i]-dot*n[i];length=Length(h,0);}
   if(length<1e-8)throw new Exception("无法确定当前视图方向，请先稍微转动模型再选面");
   for(int i=0;i<3;i++)h[i]/=length;
   double[] v={n[1]*h[2]-n[2]*h[1],n[2]*h[0]-n[0]*h[2],n[0]*h[1]-n[1]*h[0]};
   var result=(double[])axis.Clone();for(int i=0;i<3;i++){result[i+3]=h[i];result[i+6]=v[i];}return result;
  }
  public void OrientFromCurrentView(){EnsureActive();dynamic viewer=((dynamic)App).ActiveWindow.ActiveViewer,vp=viewer.Viewpoint3D;object sight=new object[]{0.0,0.0,0.0},up=new object[]{0.0,0.0,0.0};vp.GetSightDirection(ref sight);vp.GetUpDirection(ref up);var s=(object[])sight;var u=(object[])up;Axis=FrameForView(Axis,new[]{Convert.ToDouble(s[0]),Convert.ToDouble(s[1]),Convert.ToDouble(s[2])},new[]{Convert.ToDouble(u[0]),Convert.ToDouble(u[1]),Convert.ToDouble(u[2])});FaceView();}
  public void FaceView(){EnsureActive();dynamic viewer=((dynamic)App).ActiveWindow.ActiveViewer,vp=viewer.Viewpoint3D;double[] a=Axis;object[] sight={-(a[4]*a[8]-a[5]*a[7]),-(a[5]*a[6]-a[3]*a[8]),-(a[3]*a[7]-a[4]*a[6])};vp.PutSightDirection(sight);vp.PutUpDirection(new object[]{a[6],a[7],a[8]});viewer.Viewpoint3D=vp;}
  public void UsePositionPoint(object reference){
   double[] q=null;
   try {
    dynamic ms=((dynamic)Editor).GetService("MeasurableService");
    dynamic m=ms.GetMeasurable(reference,(short)8);object x=0.0,y=0.0,z=0.0;m.GetPoint(out x,out y,out z);
    q=new double[]{Convert.ToDouble(x),Convert.ToDouble(y),Convert.ToDouble(z)};
   } catch(Exception ex) {
    throw new InvalidOperationException("无法读取定位点坐标。请先在CATIA原生Point窗口点OK，确认当前零件更新成功后重新选点；已保留上次有效定位。",ex);
   }
   foreach(double value in q)if(double.IsNaN(value)||double.IsInfinity(value))throw new InvalidOperationException("定位点坐标不是有限数值，已保留上次有效定位。");
   {
    double[] a=Axis;
    double distance=(q[0]-SupportAxis[0])*(a[4]*a[8]-a[5]*a[7])+(q[1]-SupportAxis[1])*(a[5]*a[6]-a[3]*a[8])+(q[2]-SupportAxis[2])*(a[3]*a[7]-a[4]*a[6]);
    if(Math.Abs(distance)>0.02)throw new Exception("定位点不在刻字平面上");
    for(int i=0;i<3;i++)Axis[i]=q[i];
    LastPositionNote="定位点按数值坐标对齐";
   }
   PositionPoint=reference;
  }
  public void RefreshPosition(){if(PositionPoint!=null)UsePositionPoint(PositionPoint);}
  static double Length(double[] a,int k){return Math.Sqrt(a[k]*a[k]+a[k+1]*a[k+1]+a[k+2]*a[k+2]);}
  public void CenterOnTargetPlane() {
   dynamic e=Editor,p=Part,ms=e.GetService("MeasurableService");object x=0.0,y=0.0,z=0.0;
   try {dynamic surface=ms.GetMeasurable(PlaneReference,(short)10);if(Convert.ToDouble(surface.GetArea())<=0)throw new Exception();surface.GetCOfG(out x,out y,out z);}
   catch {dynamic volume=ms.GetMeasurable(p.CreateReferenceFromObject(SourceBody),(short)11);volume.GetCOfG(out x,out y,out z);}
   double[] q={Convert.ToDouble(x),Convert.ToDouble(y),Convert.ToDouble(z)};
   double u=0,v=0;for(int i=0;i<3;i++){u+=(q[i]-Axis[i])*Axis[i+3];v+=(q[i]-Axis[i])*Axis[i+6];}
   for(int i=0;i<3;i++)Axis[i]=Axis[i]+u*Axis[i+3]+v*Axis[i+6];
  }
  public void EnsureActive() {
   dynamic a=App;dynamic active=a.ActiveEditor.ActiveObject;
   try{object mb=active.MainBody;}catch{active=active.Part;}
   if(!Same(Part,(object)active))throw new Exception("当前零件已切换，请重新选择目标和平面");
  }
  public static bool Same(object a,object b){
   if(a==null||b==null)return false;
   if(!Marshal.IsComObject(a)||!Marshal.IsComObject(b))return object.ReferenceEquals(a,b);
   IntPtr pa=Marshal.GetIUnknownForObject(a),pb=Marshal.GetIUnknownForObject(b);
   try{return pa==pb;}finally{Marshal.Release(pa);Marshal.Release(pb);}
  }
 }
 public sealed class TextResult {
  public string Id;
  public string OperationStage;
  public object Body, Support, Parameters, Sketch, Feature;
  public double SourceVolume, WorkingVolume, ResultVolume, ExpectedChange;
  public bool Preview;
 }
 public sealed class NativePointSession {
  public TextBinding Binding;public object Set,PreviousWork;
 }
 public static class CatiaTextService {
  public static NativePointSession BeginNativePoint(TextBinding b) {
   b.EnsureActive();dynamic p=b.Part,sel=((dynamic)b.Editor).Selection;
   var session=new NativePointSession{Binding=b,PreviousWork=p.InWorkObject};
   try{dynamic set=p.HybridBodies.Add();session.Set=set;set.Name="刻字定位点";p.InWorkObject=set;sel.Clear();sel.Add(b.PlaneReference);((dynamic)b.App).StartCommand("Point");return session;}
   catch{CancelNativePoint(session);throw;}
  }
  public static object CompleteNativePoint(NativePointSession session) {
   session.Binding.EnsureActive();dynamic set=session.Set,p=session.Binding.Part;
   if(set.HybridShapes.Count==0)throw new Exception("尚未取得新点；请先在CATIA原生Point窗口点OK，再返回这里。");
   object point=set.HybridShapes.Item(set.HybridShapes.Count);session.Binding.UsePositionPoint((object)p.CreateReferenceFromObject(point));
   try{p.InWorkObject=session.PreviousWork;}catch{}return point;
  }
  public static void CancelNativePoint(NativePointSession session) {
   if(session==null)return;session.Binding.EnsureActive();dynamic p=session.Binding.Part;
   try{
    if(session.Set!=null){
     dynamic sel=((dynamic)session.Binding.Editor).Selection;
     // 取消 = 使用者不要这个点：整集连点一起删，不留空壳与残点
     try{dynamic set=session.Set;int n=(int)set.HybridShapes.Count;
      for(int i=n;i>=1;i--){try{sel.Clear();sel.Add(set.HybridShapes.Item(i));sel.Delete();}catch{}}
     }catch{}
     try{sel.Clear();sel.Add(session.Set);sel.Delete();}catch{}
     try{p.Update();}catch{}
    }
   }
   finally{try{p.InWorkObject=session.PreviousWork;}catch{}}
  }
  public sealed class IneffectiveDirectionException:Exception {public IneffectiveDirectionException(string message):base(message){}}
  public static TextResult CreateWithDirectionFallback(TextBinding binding,TextOptions options,bool preview,Action<string> log) {
   try{return Create(binding,options,preview,log);}
   catch(Exception ex) {
    if(preview||options.Reverse||!(ex is IneffectiveDirectionException))throw;
    log("当前法向没有产生有效切削，正在校验相反加工方向…");
    TextOptions opposite=options.Copy();opposite.Reverse=true;
    TextResult result=Create(binding,opposite,false,log);options.Reverse=true;
    log("相反方向体积校验通过，已自动反转加工方向。");return result;
   }
  }
  public static TextResult Rebuild(TextBinding b,TextOptions options,TextResult previous,Action<string> log) {
   if(previous==null)return CreateWithDirectionFallback(b,options,false,log);
   b.EnsureActive();if(!TextBinding.Same(previous.Body,b.SourceBody)||previous.Feature==null)throw new Exception("本次结果不属于所选Body，请重新打开刻字窗口");
   dynamic p=b.Part;object oldWork=p.InWorkObject;TextResult next=null;bool suspended=false;
   dynamic target=b.SourceBody;
   if(!TextBinding.Same((object)target.Shapes.Item(target.Shapes.Count),previous.Feature))
    throw new Exception("此刻字后已有其他实体特征，不能直接替换；请先在CATIA中处理后续特征，或使用更多菜单新建一处刻字。");
   try {
    p.Inactivate(previous.Feature);suspended=true;p.Update();
    next=CreateWithDirectionFallback(b,options,false,log);
   }catch(Exception ex){
    try{if(next!=null)Delete(b,next);if(suspended){p.Activate(previous.Feature);p.Update();}}
    catch(Exception rollback){throw new Exception(ex.Message+"；恢复旧刻字失败："+rollback.Message,ex);}
    throw;
   }finally{try{p.InWorkObject=oldWork;}catch{}}
   // The new feature is independent of the old sketch/support; only our previous engraving is removed.
   try{Delete(b,previous);p.Update();}catch(Exception ex){log("[WARN] 新刻字已校验通过；旧刻字清理未完成，请检查特征树。旧特征已停用："+ex.Message);}
   log("已在所选Body内替换本次刻字。");return next;
  }
  public static object CreatePositionPoint(TextBinding binding,double u,double v) {
   if(double.IsNaN(u)||double.IsInfinity(u)||double.IsNaN(v)||double.IsInfinity(v))throw new ArgumentException("坐标必须是有限数值");
   binding.EnsureActive();dynamic p=binding.Part;object previous=p.InWorkObject;object set=null;
   double[] q=new double[3];for(int i=0;i<3;i++)q[i]=binding.Axis[i]+u*binding.Axis[i+3]+v*binding.Axis[i+6];
   try {
    dynamic hb=p.HybridBodies.Add();set=hb;hb.Name="BT_定位_"+Guid.NewGuid().ToString("N");
    double[] a=binding.SupportAxis;double pu=0,pv=0;for(int i=0;i<3;i++){pu+=(q[i]-a[i])*a[i+3];pv+=(q[i]-a[i])*a[i+6];}
    dynamic point=p.HybridShapeFactory.AddNewPointOnPlane(binding.PlaneReference,pu,pv);point.FirstDirection=p.HybridShapeFactory.AddNewDirectionByCoord(a[3],a[4],a[5]);point.SetSecondDirection(a[6],a[7],a[8]);hb.AppendHybridShape(point);point.Name="刻字定位点";p.Update();
    binding.UsePositionPoint((object)p.CreateReferenceFromObject(point));return point;
   }catch{if(set!=null){dynamic sel=((dynamic)binding.Editor).Selection;sel.Clear();sel.Add(set);sel.Delete();}throw;}
   finally{try{p.InWorkObject=previous;}catch{}}
  }
  public static double Volume(object editor,object part,object body) {
   dynamic e=editor,p=part;dynamic ms=e.GetService("MeasurableService");
   return Convert.ToDouble(ms.GetMeasurable(p.CreateReferenceFromObject(body),(short)11).GetVolume())*1e9;
  }
  public static TextResult Create(TextBinding binding,TextOptions options,bool preview,Action<string> log) {
   options.Validate();binding.EnsureActive();binding.RefreshPosition();
   if(binding.LastPositionNote!=null)log(binding.LastPositionNote);
   ContourData contours=TextContours.Build(options);
   if(!preview)ValidateFootprint(binding,contours);
   else log("3D 预览只显示位置；即使越界也允许预览，生成时才做贴合检查。");
   if(!preview&&binding.PositionPoint==null)CreatePositionPoint(binding,0,0);
   if(options.Raised&&!preview) {
    // A shallow temporary inward cut proves the entire glyph footprint has backing material.
    // Vertex checks alone can miss strokes spanning a hole or a concave boundary.
    TextOptions inward=options.Copy();inward.Raised=false;inward.Depth=Math.Min(options.Depth,0.01);
    TextResult proof=Create(binding,inward,false,delegate(string message){log("凸字贴合预检："+message);});
    Delete(binding,proof);((dynamic)binding.Part).Update();
   }
   dynamic part=binding.Part,editor=binding.Editor;
   object oldWork=part.InWorkObject;
   var result=new TextResult{Id="BT_"+Guid.NewGuid().ToString("N"),Preview=preview,OperationStage="读取目标实体体积"};
   try {
    result.SourceVolume=Volume(binding.Editor,binding.Part,binding.SourceBody);
    if(result.SourceVolume<=0)throw new Exception("目标必须是有体积的实体 Body");
    result.OperationStage="建立内部轮廓容器";dynamic owner;
    if(preview) {owner=part.HybridBodies.Add();result.Support=owner;owner.Name="刻字预览_"+result.Id;}
    else {
     owner=binding.SourceBody;result.Body=owner;result.WorkingVolume=result.SourceVolume;
     part.InWorkObject=owner;
     dynamic internalSets=owner.HybridBodies;
     dynamic internalSet=internalSets==null?part.HybridBodies.Add():internalSets.Add();result.Support=internalSet;internalSet.Name="刻字内部定义_"+result.Id;
    }
    part.InWorkObject=owner;
    return BuildSketchAndFeature(binding,options,preview,contours,result,owner,log);
   } catch(Exception ex) {
    try {Delete(binding,result);} catch(Exception rollback){throw new Exception(ex.Message+"；回滚未完成："+rollback.Message,ex);}
    if(ex is IneffectiveDirectionException)throw;
    throw new InvalidOperationException("刻字失败阶段："+result.OperationStage+"；"+ex.Message,ex);
   } finally {try{part.InWorkObject=oldWork;}catch{}}
  }
  static TextResult BuildSketchAndFeature(TextBinding b,TextOptions o,bool preview,ContourData c,TextResult r,
    dynamic owner,Action<string> log) {
   dynamic part=b.Part;
   r.OperationStage="建立文字草图";
   dynamic support=r.Support;part.InWorkObject=support;
   dynamic sketch=support.HybridSketches.Add(b.PlaneReference);
   sketch.Name=r.Id+"_文字轮廓";
   if(preview)r.Sketch=sketch;
   object[] axis=new object[9];for(int i=0;i<9;i++)axis[i]=b.Axis[i];sketch.SetAbsoluteAxisData(axis);
   r.OperationStage="写入文字轮廓";dynamic factory=sketch.OpenEdition();
   try {foreach(PointF[] ring in c.Rings)for(int i=0;i<ring.Length;i++) {
    PointF p=ring[i],q=ring[(i+1)%ring.Length];
    factory.CreateLine((double)p.X,(double)p.Y,(double)q.X,(double)q.Y);
   }} finally{sketch.CloseEdition();}
   part.Update();
   log("轮廓："+c.Rings.Count+" 环 / "+c.Segments+" 段 / 面积 "+c.InkArea.ToString("F4")+" mm²");
   if(preview){log("3D 草图预览已生成，未修改目标实体");return r;}
   r.OperationStage="建立点关联平移轮廓";dynamic origin=part.HybridShapeFactory.AddNewPointCoord(b.Axis[0],b.Axis[1],b.Axis[2]);support.AppendHybridShape(origin);origin.Name="内部定位快照";
   dynamic translation=part.HybridShapeFactory.AddNewEmptyTranslate();translation.ElemToTranslate=part.CreateReferenceFromObject(sketch);translation.VectorType=1;translation.FirstPoint=part.CreateReferenceFromObject(origin);translation.SecondPoint=b.PositionPoint;support.AppendHybridShape(translation);translation.Name="点驱动文字轮廓";part.Update();
   r.OperationStage="投影点关联轮廓";part.InWorkObject=owner;dynamic projected=owner.Sketches.Add(b.PlaneReference);r.Sketch=projected;projected.Name=r.Id+"_点关联轮廓";projected.SetAbsoluteAxisData(axis);dynamic projectedFactory=projected.OpenEdition();try{projectedFactory.CreateProjections(part.CreateReferenceFromObject(translation));}finally{projected.CloseEdition();}part.Update();sketch=projected;
   part.InWorkObject=sketch;
   r.OperationStage=o.Raised?"生成凸字实体特征":"生成凹刻实体特征";dynamic feature=o.Raised ? part.ShapeFactory.AddNewPad(sketch,o.Depth) : part.ShapeFactory.AddNewPocket(sketch,o.Depth);
   r.Feature=feature;
   feature.Name=r.Id+(o.Raised?"_凸字":"_凹刻");
   feature.DirectionOrientation=o.Raised ? (o.Reverse?1:0) : (o.Reverse?0:1);part.Update();
   r.OperationStage="校验实际加工体积";r.ResultVolume=Volume(b.Editor,b.Part,r.Body);r.ExpectedChange=c.InkArea*o.Depth;
   double actual=o.Raised?r.ResultVolume-r.WorkingVolume:r.WorkingVolume-r.ResultVolume;
   if(Math.Abs(actual-r.ExpectedChange)>Math.Max(0.001,r.ExpectedChange*0.005)) {
    string message="体积校验失败：实际变化 "+actual.ToString("F4")+"，预期 "+r.ExpectedChange.ToString("F4")+" mm³。请检查文字是否越界、加工方向或目标平面。";
    if(Math.Abs(actual)<=Math.Max(0.001,r.ExpectedChange*0.02))throw new IneffectiveDirectionException(message);
    throw new Exception(message);
   }
   return FinishParameters(b,o,r,feature,log);
  }
  static TextResult FinishParameters(TextBinding b,TextOptions o,TextResult r,dynamic feature,Action<string> log) {
   r.OperationStage="创建刻字参数集";
   dynamic part=b.Part;
   dynamic knowledge=part.GetItem("KnowledgeObjects");
   dynamic set=knowledge.GetKnowledgeRootSet(true,0).Factory.CreateParametersSet(r.Id+"_刻字PS");r.Parameters=set;
   dynamic f=set.Factory;
   f.CreateString("ID",r.Id);f.CreateString("版本","BT1");f.CreateString("文字",o.Text);f.CreateString("字体",o.Font);
   f.CreateString("方式",o.Raised?"凸字":"凹刻");
   f.CreateString("镜像",o.Mirror?"是":"否");f.CreateString("反转方向",o.Reverse?"是":"否");
   f.CreateString("源Body",Convert.ToString(((dynamic)b.SourceBody).Name));
   for(int i=0;i<9;i++)f.CreateReal("坐标轴"+i,b.Axis[i]);
   f.CreateDimension("字高","LENGTH",o.Height);f.CreateDimension("字深","LENGTH",o.Depth);
   f.CreateDimension("字间距","LENGTH",o.Spacing);f.CreateDimension("行间距","LENGTH",o.LineGap);
   f.CreateReal("宽比",o.WidthRatio);f.CreateReal("旋转角度",o.Angle);
   f.CreateReal("文字锚点",o.Anchor);
   f.CreateDimension("偏移X","LENGTH",o.X);f.CreateDimension("偏移Y","LENGTH",o.Y);
   part.Update();log("体积校验通过；已在所选Body内刻字。ID="+r.Id);
   return r;
  }
  public static TextOptions ReadOptions(TextResult r) {
   dynamic parameters=((dynamic)r.Parameters).Collection;
   var values=new Dictionary<string,object>();
   for(int i=1;i<=parameters.Count;i++) {
    dynamic p=parameters.Item(i);string name=Convert.ToString(p.Name);int slash=name.LastIndexOf('\\');
    values[slash<0?name:name.Substring(slash+1)]=p.Value;
   }
   var o=new TextOptions{Text=Convert.ToString(values["文字"]),Font=Convert.ToString(values["字体"]),
    Height=Convert.ToDouble(values["字高"]),Depth=Convert.ToDouble(values["字深"]),WidthRatio=Convert.ToDouble(values["宽比"]),
    Spacing=Convert.ToDouble(values["字间距"]),LineGap=Convert.ToDouble(values["行间距"]),Angle=Convert.ToDouble(values["旋转角度"]),
    X=Convert.ToDouble(values["偏移X"]),Y=Convert.ToDouble(values["偏移Y"]),Raised=Convert.ToString(values["方式"])=="凸字",
    Mirror=Convert.ToString(values["镜像"])=="是",Reverse=Convert.ToString(values["反转方向"])=="是"};
   if(values.ContainsKey("文字锚点"))o.Anchor=Convert.ToInt32(values["文字锚点"]);
   o.Validate();return o;
  }
  static void ValidateFootprint(TextBinding b,ContourData data) {
   dynamic p=b.Part,e=b.Editor;
   object measure=e.GetService("MeasurableService").GetMeasurable(p.CreateReferenceFromObject(b.SourceBody),(short)1);
   var modifier=new ParameterModifier(7);for(int j=3;j<7;j++)modifier[j]=true;
   foreach(var ring in data.Rings)foreach(PointF point in ring) {
    double x=b.Axis[0]+b.Axis[3]*point.X+b.Axis[6]*point.Y;
    double y=b.Axis[1]+b.Axis[4]*point.X+b.Axis[7]*point.Y;
    double z=b.Axis[2]+b.Axis[5]*point.X+b.Axis[8]*point.Y;
    object[] args={x,y,z,0.0,0.0,0.0,0.0};
    measure.GetType().InvokeMember("DistanceMinToPoint",BindingFlags.InvokeMethod,null,measure,args,new[]{modifier},null,null);
    double dx=x-Convert.ToDouble(args[4]),dy=y-Convert.ToDouble(args[5]),dz=z-Convert.ToDouble(args[6]);
    double distance=Math.Sqrt(dx*dx+dy*dy+dz*dz);
    if(distance>0.02)throw new Exception("文字局部离目标表面 "+distance.ToString("F3")+" mm（轮廓点 "+x.ToString("F2")+", "+y.ToString("F2")+", "+z.ToString("F2")+"）。先点「3D预览」看实际位置，再移动定位点、切换文字锚点或旋转。生成要求误差不超过0.02 mm。");
   }
  }
  public static void Delete(TextBinding b,TextResult r) {
   if(r==null)return;
   dynamic e=b.Editor;dynamic sel=e.Selection;bool any=false;sel.Clear();
   // Never select Body here: it is the user's actual target, not an owned copy.
   foreach(object item in new[]{r.Feature,r.Sketch,r.Support,r.Parameters})if(item!=null){sel.Add(item);any=true;}
   if(any)sel.Delete();((dynamic)b.Part).Update();
  }
 }
}
