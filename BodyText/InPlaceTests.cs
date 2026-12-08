using System;using System.Runtime.InteropServices;using MoldCore.BodyText;
class InPlaceTests {
 static void Need(bool value,string message){if(!value)throw new Exception(message);}
 [STAThread]static int Main(){try{
  dynamic app=Marshal.GetActiveObject("CATIA.Application");object created=null;app.GetSessionService("PLMNewService").PLMCreate("3DShape",out created);dynamic e=created,p=e.ActiveObject;
  dynamic body=p.Bodies.Add();body.Name="BT_TEST_BASE";p.InWorkObject=body;
  dynamic sk=body.Sketches.Add(p.CreateReferenceFromObject(p.OriginElements.PlaneXY)),f=sk.OpenEdition();
  f.CreateLine(0.0,0.0,40.0,0.0);f.CreateLine(40.0,0.0,40.0,30.0);f.CreateLine(40.0,30.0,0.0,30.0);f.CreateLine(0.0,30.0,0.0,0.0);sk.CloseEdition();p.ShapeFactory.AddNewPad(sk,10.0);p.Update();
  dynamic other=p.Bodies.Add();other.Name="UNRELATED_BODY";
  dynamic hb=p.HybridBodies.Add();hb.Name="BT_TEST_SUPPORT";dynamic pl=p.HybridShapeFactory.AddNewPlaneOffset(p.CreateReferenceFromObject(p.OriginElements.PlaneXY),10.0,false);hb.AppendHybridShape(pl);p.Update();
  var binding=new TextBinding((object)app,(object)e,(object)p,(object)body,(object)p.CreateReferenceFromObject(pl));
  var o=new TextOptions{Text="示例文本",Height=3,X=3,Y=4};int count=p.Bodies.Count,shapes=body.Shapes.Count;double before=CatiaTextService.Volume((object)e,(object)p,(object)body);
  var result=CatiaTextService.CreateWithDirectionFallback(binding,o,false,Console.WriteLine);
  Need(TextBinding.Same(result.Body,(object)body),"result must be the selected Body");
  Need(p.Bodies.Count==count,"must not add result Bodies");Need((string)body.Name=="BT_TEST_BASE","must not rename target Body");
  Need(body.Shapes.Count==shapes+1,"feature must be inside selected Body");Need(other.Shapes.Count==0,"unrelated Body changed");
  Need(Math.Abs(before-CatiaTextService.Volume((object)e,(object)p,(object)body)-result.ExpectedChange)<0.001,"selected Body not engraved");
  dynamic internalSet=result.Support;Need(internalSet.HybridShapes.Count==2,"must not generate auxiliary planes");
  dynamic linkedPoint=null;for(int i=1;i<=p.HybridBodies.Count;i++){dynamic set=p.HybridBodies.Item(i);if(((string)set.Name).StartsWith("BT_定位_"))linkedPoint=set.HybridShapes.Item(1);}
  Need(linkedPoint!=null,"editable plane point missing");double initialOffset=linkedPoint.XOffset.Value;
  object cx=0.0,cy=0.0,cz=0.0;dynamic measure=e.GetService("MeasurableService").GetMeasurable(p.CreateReferenceFromObject(body),(short)11);measure.GetCOfG(out cx,out cy,out cz);double oldCenter=Convert.ToDouble(cx);
  linkedPoint.XOffset.Value=initialOffset+2;p.Update();measure=e.GetService("MeasurableService").GetMeasurable(p.CreateReferenceFromObject(body),(short)11);measure.GetCOfG(out cx,out cy,out cz);
  Need(Math.Abs(CatiaTextService.Volume((object)e,(object)p,(object)body)-result.ResultVolume)<0.001,"point motion changed amount of material");
  Need(Math.Abs(Convert.ToDouble(cx)-oldCenter+2*result.ExpectedChange/result.ResultVolume)<0.00001,"point does not drive text natively");
  linkedPoint.XOffset.Value=initialOffset;p.Update();Console.WriteLine("PASS MULTI-RING TEXT FOLLOWS POINT / NO NEW PLANES");
  double cutVolume=CatiaTextService.Volume((object)e,(object)p,(object)body);int supportCount=p.HybridBodies.Count;
  o.X=1000;bool failed=false;try{CatiaTextService.Rebuild(binding,o,result,Console.WriteLine);}catch(Exception ex){failed=true;Console.WriteLine("EXPECTED REBUILD REJECT "+ex.Message);}
  Need(failed&&!p.IsInactive(result.Feature),"failed rebuild must reactivate old feature");
  Need(Math.Abs(CatiaTextService.Volume((object)e,(object)p,(object)body)-cutVolume)<0.001&&p.HybridBodies.Count==supportCount,"failed rebuild changed old result");
  o.X=3;o.Reverse=true;failed=false;try{CatiaTextService.Rebuild(binding,o,result,Console.WriteLine);}catch{failed=true;}
  Need(failed&&!p.IsInactive(result.Feature)&&body.Shapes.Count==shapes+1,"failed feature rebuild did not restore previous engraving");
  Need(Math.Abs(CatiaTextService.Volume((object)e,(object)p,(object)body)-cutVolume)<0.001,"failed feature rebuild changed previous volume");
  o.Reverse=false;o.Depth=0.7;o.Text="B8";result=CatiaTextService.Rebuild(binding,o,result,Console.WriteLine);
  Need(p.Bodies.Count==count&&body.Shapes.Count==shapes+1,"rebuild must replace only this feature");
  Need(Math.Abs(before-CatiaTextService.Volume((object)e,(object)p,(object)body)-result.ExpectedChange)<0.001,"rebuild volume includes previous cut");
  Console.WriteLine("PASS REBUILD REPLACEMENT / FAILED REBUILD RESTORES PREVIOUS");
  p.InWorkObject=body;dynamic downstream=p.ShapeFactory.AddNewPad(sk,12.0);p.Update();double downstreamVolume=CatiaTextService.Volume((object)e,(object)p,(object)body);
  failed=false;try{CatiaTextService.Rebuild(binding,o,result,Console.WriteLine);}catch{failed=true;}
  Need(failed&&!p.IsInactive(result.Feature)&&body.Shapes.Count==shapes+2,"must preserve later user features");
  Need(Math.Abs(CatiaTextService.Volume((object)e,(object)p,(object)body)-downstreamVolume)<0.001,"later user geometry changed");
  dynamic selection=e.Selection;selection.Clear();selection.Add(downstream);selection.Delete();p.Update();Console.WriteLine("PASS LATER USER FEATURES PRESERVED");
  CatiaTextService.Delete(binding,result);p.Update();Need(p.Bodies.Count==count&&body.Shapes.Count==shapes,"delete must remove only owned engraving");
  Need(Math.Abs(CatiaTextService.Volume((object)e,(object)p,(object)body)-before)<0.001,"base geometry not restored");
  Console.WriteLine("PASS SELECTED BODY IDENTITY / NO EXTRA BODY / SCOPED DELETE");
  o.Reverse=true;failed=false;try{CatiaTextService.Create(binding,o,false,Console.WriteLine);}catch{failed=true;}
  Need(failed&&body.Shapes.Count==shapes&&p.Bodies.Count==count,"wrong direction leaked geometry");Need(Math.Abs(CatiaTextService.Volume((object)e,(object)p,(object)body)-before)<0.001,"wrong direction changed base");
  o.Reverse=false;o.Raised=true;result=CatiaTextService.CreateWithDirectionFallback(binding,o,false,Console.WriteLine);
  Need(p.Bodies.Count==count&&body.Shapes.Count==shapes+1,"raised lettering must use target Body");CatiaTextService.Delete(binding,result);
  Need(Math.Abs(CatiaTextService.Volume((object)e,(object)p,(object)body)-before)<0.001,"raised preview proof changed base");
  Console.WriteLine("PASS DIRECT RAISED / FAILED FEATURE ROLLBACK");return 0;
 }catch(Exception ex){Console.WriteLine("FAIL "+ex.ToString());return 1;}}
}
