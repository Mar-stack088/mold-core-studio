using System;using System.Collections.Generic;using System.Runtime.InteropServices;
namespace MoldCore.Placement {
 public sealed class PlacementItem {public object Value,Reference;public string Name,DiagnosticName;public int Kind;}
 public sealed class PlacementResult {public object Group,FromAxis,ToAxis;public bool Committed;public List<PlacementItem> Sources=new List<PlacementItem>();public List<int> Visibility=new List<int>();}
 public sealed class PlacementService {
  public object App,Editor,Part;
  public PlacementService(){dynamic a=Marshal.GetActiveObject("CATIA.Application");App=a;Editor=a.ActiveEditor;dynamic p=((dynamic)Editor).ActiveObject;try{int count=p.Bodies.Count;}catch{p=p.Part;}Part=p;}
  public void EnsureEditor(){if(!Same(Editor,((dynamic)App).ActiveEditor))throw new InvalidOperationException("活动零件已切换，请回到选点时的零件，或关闭本窗口后重新开始。");}
  static bool Same(object a,object b){IntPtr x=Marshal.GetIUnknownForObject(a),y=Marshal.GetIUnknownForObject(b);try{return x==y;}finally{Marshal.Release(x);Marshal.Release(y);}}
  public List<PlacementItem> Pick(bool multiple){
   EnsureEditor();dynamic sel=((dynamic)Editor).Selection,p=Part;bool preselected=sel.Count2>0&&(multiple||sel.Count2==1);
   if(preselected)for(int k=1;k<=sel.Count2;k++)try{object hit=sel.Item2(k);object rf=HitReference(hit,multiple);if(multiple){if(SourceKind(rf)==0)preselected=false;}else ReadPoint(new PlacementItem{Reference=rf});}catch{preselected=false;}
   if(!preselected)sel.Clear();
   try{
    string prompt=multiple?"点选要定位的曲面或实体，选中后弹窗确认":"选择定位点、顶点或圆边（取圆心）";
    string status="Normal";if(!preselected){if(multiple)status=sel.SelectMultipleElements(new object[]{"AnyObject"},prompt,false,2,true);else status=sel.SelectElement2(new object[]{"AnyObject"},ref prompt,false);}
    if(status!="Normal")return null;var list=new List<PlacementItem>();
    for(int i=1;i<=sel.Count2;i++){dynamic hit=sel.Item2(i);object value=hit.Value,rf=HitReference((object)hit,multiple);int kind=0;
     if(multiple){kind=SourceKind(rf);if(kind==0)throw new ArgumentException("请选择有边界的曲面、实体Body或实体特征；暂不支持装配组件、基准平面和点线。");}
     string raw="";try{raw=Convert.ToString(((dynamic)value).Name);}catch{}
     string partName="";try{partName=Convert.ToString(p.Name);}catch{}
     string name=SelectionNames.Resolve(value,partName,multiple?"所选曲面/实体":"所选顶点/圆心");
     if(!multiple){var xyz=ReadPoint(new PlacementItem{Reference=rf});name+=" · ("+xyz[0].ToString("F2")+", "+xyz[1].ToString("F2")+", "+xyz[2].ToString("F2")+")";}
     bool duplicate=false;foreach(var old in list)if(Same(value,old.Value))duplicate=true;
     if(!duplicate)list.Add(new PlacementItem{Value=value,Reference=rf,Name=name,DiagnosticName=raw,Kind=kind});
    }
    if(!multiple&&list.Count!=1)throw new ArgumentException("每次请选择一个点");
    if(!multiple)ReadPoint(list[0]);return list;
   }finally{sel.Clear();}
  }
  public double[] ReadPoint(PlacementItem item){EnsureEditor();dynamic ms=((dynamic)Editor).GetService("MeasurableService");object x=0.0,y=0.0,z=0.0;try{ms.GetMeasurable(item.Reference,(short)8).GetPoint(out x,out y,out z);}catch{try{ms.GetMeasurable(item.Reference,(short)2).GetCenter(out x,out y,out z);}catch{throw new ArgumentException("所选对象读不到点坐标；请选择点、顶点或圆边。");}}return new[]{Convert.ToDouble(x),Convert.ToDouble(y),Convert.ToDouble(z)};}
  int SourceKind(object rf){try{int t=((dynamic)Part).HybridShapeFactory.GetGeometricalFeatureType(rf);if(t==6)return 0;}catch{}try{if(Measure(rf,11)>0)return 7;}catch{}try{if(Measure(rf,10)>0)return 5;}catch{}return 0;}
  object HitReference(object item,bool geometry){dynamic hit=item;try{object rf=((dynamic)Part).CreateReferenceFromObject(hit.Value);if(geometry){if(SourceKind(rf)>0)return rf;}else{ReadPoint(new PlacementItem{Reference=rf});return rf;}}catch{}try{return (object)hit.Reference;}catch{throw new ArgumentException("所选对象无法建立几何引用，请选择树中的曲面/实体，或3D中的点、顶点和圆边。");}}
  public PlacementResult Build(IList<PlacementItem> sources,RigidFit fit){
   EnsureEditor();if(sources==null||sources.Count==0)throw new ArgumentException("请先选择要定位的对象");
   dynamic p=Part,hsf=p.HybridShapeFactory;object work=p.InWorkObject;var r=new PlacementResult();string id="MP_"+Guid.NewGuid().ToString("N").Substring(0,10);
   try{
    dynamic a=p.AxisSystems.Add();r.FromAxis=a;a.Name=id+"_参考坐标";SetAxis(a,new[]{0.0,0,0},new[]{1.0,0,0},new[]{0.0,1,0});
    dynamic b=p.AxisSystems.Add();r.ToAxis=b;b.Name=id+"_目标坐标";SetAxis(b,fit.Translation,new[]{fit.Rotation[0,0],fit.Rotation[1,0],fit.Rotation[2,0]},new[]{fit.Rotation[0,1],fit.Rotation[1,1],fit.Rotation[2,1]});p.UpdateObject(a);p.UpdateObject(b);
    dynamic group=p.HybridBodies.Add();r.Group=group;group.Name=id+"_多点定位";p.InWorkObject=group;
    object ar=p.CreateReferenceFromObject(a),br=p.CreateReferenceFromObject(b);
    foreach(var source in sources){
     double original=Measure(source.Reference,source.Kind==7?11:10);if(!(original>0)||double.IsInfinity(original))throw new InvalidOperationException("移动对象面积/体积无效，请选择有边界的曲面或实体。");var before=Center(source.Reference,source.Kind==7?11:10);
     dynamic placed=hsf.AddNewAxisToAxis(source.Reference,ar,br);group.AppendHybridShape(placed);placed.Name="定位_"+source.Name;
     if(source.Kind==7)placed.VolumeResult=true;placed.CreationMode=true;p.UpdateObject(placed);
     object rr=p.CreateReferenceFromObject(placed);double actual=Measure(rr,source.Kind==7?11:10);
     if(Math.Abs(actual-original)>Math.Max(1e-12,Math.Abs(original)*1e-6))throw new InvalidOperationException("变换结果面积/体积不一致；实体变换可能缺少GSO许可。");
     var expected=fit.Apply(before);var after=Center(rr,source.Kind==7?11:10);double err=0;for(int j=0;j<3;j++)err+=(after[j]-expected[j])*(after[j]-expected[j]);if(Math.Sqrt(err)>.001)throw new InvalidOperationException("CATIA实际位置与计算结果不一致，已撤回预览。");
    }
    Show(a,1);Show(b,1);p.Update();return r;
   }catch{try{Remove(r);}catch(Exception cleanup){throw new InvalidOperationException("定位失败且预览回滚未完成："+cleanup.Message,cleanup);}throw;}
   finally{try{p.InWorkObject=work;}catch{}}
  }
  static void SetAxis(dynamic a,double[] o,double[] x,double[] y){a.OriginType=1;a.XAxisType=1;a.YAxisType=1;a.PutOrigin(new object[]{o[0],o[1],o[2]});a.PutXAxis(new object[]{x[0],x[1],x[2]});a.PutYAxis(new object[]{y[0],y[1],y[2]});}
  double Measure(object rf,int kind){dynamic m=((dynamic)Editor).GetService("MeasurableService").GetMeasurable(rf,(short)kind);return kind==11?Convert.ToDouble(m.GetVolume()):Convert.ToDouble(m.GetArea());}
  double[] Center(object rf,int kind){dynamic m=((dynamic)Editor).GetService("MeasurableService").GetMeasurable(rf,(short)kind);object x=0.0,y=0.0,z=0.0;m.GetCOfG(out x,out y,out z);return new[]{Convert.ToDouble(x),Convert.ToDouble(y),Convert.ToDouble(z)};}
  public void Commit(PlacementResult r,IList<PlacementItem> sources,bool hide){EnsureEditor();if(r==null||r.Committed)throw new InvalidOperationException("没有可执行的预览");if(hide)try{foreach(var s in sources){int v=Visibility(s.Value);r.Sources.Add(s);r.Visibility.Add(v);Show(s.Value,1);}}catch{Restore(r);throw;}r.Committed=true;}
  public void Remove(PlacementResult r){if(r==null)return;EnsureEditor();if(r.Committed)Restore(r);Delete(r.Group);r.Group=null;Delete(r.ToAxis);r.ToAxis=null;Delete(r.FromAxis);r.FromAxis=null;((dynamic)Part).Update();}
  void Restore(PlacementResult r){for(int i=0;i<r.Sources.Count;i++)Show(r.Sources[i].Value,r.Visibility[i]);r.Sources.Clear();r.Visibility.Clear();r.Committed=false;}
  void Delete(object value){if(value==null)return;dynamic s=((dynamic)Editor).Selection;try{s.Clear();s.Add(value);s.Delete();}finally{s.Clear();}}
  int Visibility(object value){dynamic s=((dynamic)Editor).Selection;try{s.Clear();s.Add(value);object v=0;s.VisProperties.GetShow(out v);return Convert.ToInt32(v);}finally{s.Clear();}}
  void Show(object value,int vis){dynamic s=((dynamic)Editor).Selection;try{s.Clear();s.Add(value);s.VisProperties.SetShow(vis);}finally{s.Clear();}}
 }
}
