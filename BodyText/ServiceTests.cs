using System;using System.Runtime.InteropServices;using MoldCore.BodyText;
class ServiceTests {
 [STAThread] static int Main(){try{
 dynamic app=Marshal.GetActiveObject("CATIA.Application");dynamic e=app.ActiveEditor,p=e.ActiveObject;
 dynamic body=null;for(int i=1;i<=p.Bodies.Count;i++)if((string)p.Bodies.Item(i).Name=="BT_TEST_BASE"){body=p.Bodies.Item(i);break;}
 Console.WriteLine("TEST PART="+p.Name+" BODY="+(body==null?"null":(string)body.Name));
 if(body==null)throw new Exception("Not isolated BT_TEST_BASE cube; refusing test");
 double sourceVolume=CatiaTextService.Volume((object)e,(object)p,(object)body);Console.WriteLine("SOURCE MM3="+sourceVolume);
 if(Math.Abs(sourceVolume-12000)>0.001)throw new Exception("Not isolated BT_TEST_BASE cube; refusing test");
 dynamic hb=p.HybridBodies.Item(p.HybridBodies.Count);dynamic plane=hb.HybridShapes.Item(1);
 var b=new TextBinding((object)app,(object)e,(object)p,(object)body,(object)p.CreateReferenceFromObject(plane));
 Console.WriteLine("AXIS="+string.Join(",",b.Axis));
 var o=new TextOptions{Text="口日回B8模芯123",Height=3,X=2,Y=3};
 var preview=CatiaTextService.Create(b,o,true,Console.WriteLine);Console.WriteLine("PASS PREVIEW");
 var cut=CatiaTextService.Create(b,o,false,Console.WriteLine);Console.WriteLine("PASS CUT "+(cut.SourceVolume-cut.ResultVolume));CatiaTextService.Delete(b,cut);
 o.Raised=true;var raised=CatiaTextService.Create(b,o,false,Console.WriteLine);Console.WriteLine("PASS RAISED "+(raised.ResultVolume-raised.SourceVolume));CatiaTextService.Delete(b,raised);
 int bodies=p.Bodies.Count,sets=p.HybridBodies.Count;o.X=5000;bool rejected=false;
 try{CatiaTextService.Create(b,o,false,Console.WriteLine);}catch(Exception ex){rejected=true;Console.WriteLine("NEGATIVE "+ex.Message);}
 if(!rejected||p.Bodies.Count!=bodies||p.HybridBodies.Count!=sets)throw new Exception("Outside-text rollback failed");
 Console.WriteLine("PASS OUTSIDE NEGATIVE AND ROLLBACK");p.Update();
  o.X=2;o.Raised=false;o.Reverse=true;rejected=false;
  try{CatiaTextService.Create(b,o,false,Console.WriteLine);}catch(Exception ex){rejected=true;Console.WriteLine("NEGATIVE REVERSE "+ex.Message);}
  if(!rejected||p.Bodies.Count!=bodies||p.HybridBodies.Count!=sets)throw new Exception("Wrong-direction rollback failed");
  p.Update();Console.WriteLine("PASS WRONG DIRECTION AND CREATED-GEOMETRY ROLLBACK");
  dynamic sideSupport=p.HybridBodies.Add();sideSupport.Name="BT_TEST_SIDE_PLANE";
  dynamic sidePlane=p.HybridShapeFactory.AddNewPlaneOffset(p.CreateReferenceFromObject(p.OriginElements.PlaneYZ),40.0,false);
  sideSupport.AppendHybridShape(sidePlane);p.Update();
  var sideBinding=new TextBinding((object)app,(object)e,(object)p,(object)body,(object)p.CreateReferenceFromObject(sidePlane));
  var sideOptions=new TextOptions{Text="口日",Height=2,X=2,Y=2,Angle=15};
  var sideCut=CatiaTextService.Create(sideBinding,sideOptions,false,Console.WriteLine);CatiaTextService.Delete(sideBinding,sideCut);
  sideOptions.Raised=true;var sideRaised=CatiaTextService.Create(sideBinding,sideOptions,false,Console.WriteLine);CatiaTextService.Delete(sideBinding,sideRaised);
  CatiaTextService.Delete(b,preview);
  Console.WriteLine("PASS VERTICAL PLANE AND ROTATED TEXT CUT/RAISED");
 Console.WriteLine("SERVICE TESTS PASS");return 0;
 }catch(Exception ex){Console.WriteLine("SERVICE FAIL "+ex.GetType().Name+" "+ex.Message);return 1;}}
}
