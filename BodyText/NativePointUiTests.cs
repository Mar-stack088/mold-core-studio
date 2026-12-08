using System;using System.Reflection;using System.Drawing;using System.Windows.Forms;using System.Runtime.InteropServices;
class NativePointUiTests{
 static BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;static object Field(Form f,string s){return f.GetType().GetField(s,F).GetValue(f);}static void Call(Form f,string s,params object[] args){f.GetType().GetMethod(s,F).Invoke(f,args);Application.DoEvents();}
 [STAThread]static int Main(string[] args){try{
 Application.EnableVisualStyles();dynamic app=Marshal.GetActiveObject("CATIA.Application");object created=null;app.GetSessionService("PLMNewService").PLMCreate("3DShape",out created);dynamic e=created,p=e.ActiveObject;
 dynamic fixture=p.Bodies.Add();fixture.Name="BT_TEST_BASE";p.InWorkObject=fixture;dynamic baseSketch=fixture.Sketches.Add(p.CreateReferenceFromObject(p.OriginElements.PlaneXY)),factory=baseSketch.OpenEdition();factory.CreateLine(0.0,0.0,40.0,0.0);factory.CreateLine(40.0,0.0,40.0,30.0);factory.CreateLine(40.0,30.0,0.0,30.0);factory.CreateLine(0.0,30.0,0.0,0.0);baseSketch.CloseEdition();p.ShapeFactory.AddNewPad(baseSketch,10.0);
 dynamic support=p.HybridBodies.Add();support.Name="BT_TEST_SUPPORT";support.AppendHybridShape(p.HybridShapeFactory.AddNewPlaneOffset(p.CreateReferenceFromObject(p.OriginElements.PlaneXY),10.0,false));p.Update();dynamic body=null,plane=null;
 for(int i=1;i<=p.Bodies.Count;i++)if((string)p.Bodies.Item(i).Name=="BT_TEST_BASE")body=p.Bodies.Item(i);
 for(int i=1;i<=p.HybridBodies.Count;i++)if((string)p.HybridBodies.Item(i).Name=="BT_TEST_SUPPORT")plane=p.HybridBodies.Item(i).HybridShapes.Item(1);
 if(body==null||plane==null)throw new Exception("Not isolated test fixture");
 var asm=Assembly.Load(System.IO.File.ReadAllBytes(args[0]));var root=asm.GetType("MoldCoreV2_vst_OnPremise2025_00000143_A_1.ThisApplication");var type=root.GetNestedType("BodyTextForm",BindingFlags.NonPublic);
 using(var form=(Form)Activator.CreateInstance(type,true)){
 form.StartPosition=FormStartPosition.Manual;form.Location=new Point(20,100);form.Show();Application.DoEvents();dynamic sel=e.Selection;sel.Clear();sel.Add(body);Call(form,"PickBody");
 dynamic viewer=app.ActiveWindow.ActiveViewer,vp=viewer.Viewpoint3D;vp.PutSightDirection(new object[]{0.0,0.0,-1.0});vp.PutUpDirection(new object[]{0.0,1.0,0.0});viewer.Viewpoint3D=vp;
 sel.Clear();sel.Add(plane);Call(form,"PickPlane");int initialBodies=p.Bodies.Count,initialSets=p.HybridBodies.Count;Call(form,"NewPointDialog");
 Console.WriteLine("NATIVE POINT READY - confirm in CATIA, then adopt in helper");int code=1;var timer=new Timer{Interval=300};DateTime started=DateTime.Now;
 timer.Tick+=delegate{try{
 if(DateTime.Now-started>TimeSpan.FromMinutes(4))throw new Exception("native UI test timed out");
 if((bool)Field(form,"_busy"))return;timer.Stop();object binding=Field(form,"_binding");object point=binding.GetType().GetField("PositionPoint").GetValue(binding);
 if(args.Length>1&&args[1]=="cancel"){
 if(point!=null||p.HybridBodies.Count!=initialSets)throw new Exception("cancel did not restore selection and empty set count");Console.WriteLine("PASS NATIVE POINT CANCEL / NO POINT ADOPTED / EMPTY SET CLEANUP");
 }else{
 if(point==null)throw new Exception("native point not adopted");Call(form,"Generate",false);if(Field(form,"_last")==null||p.Bodies.Count!=initialBodies)throw new Exception("native point generation failed");Console.WriteLine(((RichTextBox)Field(form,"_log")).Text);Console.WriteLine("PASS NATIVE POINT COMMAND / ADOPTION / DIRECT GENERATION");
 }code=0;form.Close();Application.ExitThread();
 }catch(Exception ex){timer.Stop();Console.WriteLine("FAIL "+ex.Message);form.Close();Application.ExitThread();}};
 timer.Start();Application.Run();timer.Dispose();return code;
 }
 }catch(Exception ex){Console.WriteLine("FAIL "+ex);return 1;}}
}
