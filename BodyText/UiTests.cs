using System;using System.Reflection;using System.Drawing;using System.Windows.Forms;using System.Runtime.InteropServices;using MoldCore.BodyText;
class BodyUiTests {
 static BindingFlags F=BindingFlags.NonPublic|BindingFlags.Instance;
 static object Field(Form f,string s){return f.GetType().GetField(s,F).GetValue(f);}
 static void Call(Form f,string s,params object[] args){f.GetType().GetMethod(s,F).Invoke(f,args);Application.DoEvents();}
 static void Need(bool b,string s){if(!b)throw new Exception(s);}
 [STAThread]static int Main(string[] args){try{
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  var asm=Assembly.Load(System.IO.File.ReadAllBytes(args[0]));var root=asm.GetType("MoldCoreV2_vst_OnPremise2025_00000143_A_1.ThisApplication");
  var type=root.GetNestedType("BodyTextForm",BindingFlags.NonPublic);
  for(int i=0;i<3;i++)using(var f=(Form)Activator.CreateInstance(type,true)){
   f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-4000,-4000);f.Show();Application.DoEvents();
   Need(Field(f,"_preview")!=null,"preview missing");
   if(i==0)using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(Point.Empty,f.Size));bmp.Save("BodyText/ui-r81.png");}
   f.Size=f.MinimumSize;Application.DoEvents();var actions=(Control)Field(f,"_actions");Need(actions.Visible,"actions hidden");
   foreach(Control button in actions.Controls)Need(actions.ClientRectangle.Contains(button.Bounds),"action clipped: "+button.Text);
   Need(actions.Controls.Count==4,"Too many primary actions");
   f.Close();Console.WriteLine("PASS UI cycle "+i);
  }
  using(var hub=(Form)Activator.CreateInstance(root.GetNestedType("HubForm",BindingFlags.NonPublic),true)){
   hub.StartPosition=FormStartPosition.Manual;hub.Location=new Point(-4000,-4000);hub.Show();Application.DoEvents();using(var bmp=new Bitmap(hub.Width,hub.Height)){hub.DrawToBitmap(bmp,new Rectangle(Point.Empty,hub.Size));bmp.Save("BodyText/hub-r81.png");}hub.Close();
  }
  if(args.Length>1&&args[1]=="real")using(var f=(Form)Activator.CreateInstance(type,true)){
   dynamic app=Marshal.GetActiveObject("CATIA.Application"),e=app.ActiveEditor,p=e.ActiveObject;dynamic body=null;
   for(int i=1;i<=p.Bodies.Count;i++)if((string)p.Bodies.Item(i).Name=="BT_TEST_BASE"){body=p.Bodies.Item(i);break;}
   Need(body!=null,"not a test part");dynamic hb=null;
   for(int i=1;i<=p.HybridBodies.Count;i++)if((string)p.HybridBodies.Item(i).Name=="BT_TEST_SUPPORT"){hb=p.HybridBodies.Item(i);break;}
   Need(hb!=null,"test support missing");dynamic plane=hb.HybridShapes.Item(1),sel=e.Selection;
   f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-4000,-4000);f.Show();Application.DoEvents();
   sel.Clear();sel.Add(body);Call(f,"PickBody");Need(Field(f,"_body")!=null,"PickBody failed");
   dynamic viewer=app.ActiveWindow.ActiveViewer,vp=viewer.Viewpoint3D;vp.PutSightDirection(new object[]{0.0,0.0,-1.0});vp.PutUpDirection(new object[]{0.0,1.0,0.0});viewer.Viewpoint3D=vp;
   sel.Clear();sel.Add(plane);Call(f,"PickPlane");Need(Field(f,"_binding")!=null,"PickPlane failed");
   dynamic point=p.HybridShapeFactory.AddNewPointCoord(20.0,15.0,10.0);hb.AppendHybridShape(point);p.Update();
   sel.Clear();sel.Add(point);Call(f,"PickPoint");
   object binding=Field(f,"_binding");var axis=(double[])binding.GetType().GetField("Axis").GetValue(binding);
   Need(Math.Abs(axis[0]-20)<0.0001&&Math.Abs(axis[1]-15)<0.0001&&Math.Abs(axis[2]-10)<0.0001,"point units or origin wrong");
   int hbCount=p.HybridBodies.Count;Call(f,"CreatePositionPoint",1.0,1.0);Need(p.HybridBodies.Count==hbCount+1,"point not created");
   Need(Math.Abs(axis[0]-21)<0.0001&&Math.Abs(axis[1]-16)<0.0001,"new point not used for placement");
   Call(f,"Generate",true);Need(Field(f,"_ghost")!=null,"3D preview failed");
   Call(f,"Generate",false);Need(Field(f,"_last")!=null,"generate failed");
   object previous=Field(f,"_last");((TextBox)Field(f,"_text")).Text="口日回";((NumericUpDown)Field(f,"_height")).Value=4;
   Call(f,"Generate",false);Need(!object.ReferenceEquals(previous,Field(f,"_last")),"rebuild failed");
   ((NumericUpDown)Field(f,"_height")).Value=7;
   Call(f,"ReadParameters");Need(((NumericUpDown)Field(f,"_height")).Value==4,"parameter read failed");
   Need(!((RichTextBox)Field(f,"_log")).Text.Contains("失败"),"UI logged failure");
   Call(f,"ViewResult");Need(!((RichTextBox)Field(f,"_log")).Text.Contains("失败"),"result visibility failed");
   int bodyCount=p.Bodies.Count;bool newClicked=false;
   foreach(Control c in ((Control)Field(f,"_actions")).Controls)if(c.ContextMenuStrip!=null){((ToolStripMenuItem)c.ContextMenuStrip.Items[0]).PerformClick();newClicked=true;}
   Need(newClicked&&Field(f,"_last")==null&&p.Bodies.Count==bodyCount,"new engraving deleted old geometry");
   ((NumericUpDown)Field(f,"_y")).Value=-10;
   Call(f,"Generate",false);Need(Field(f,"_last")!=null&&p.Bodies.Count==bodyCount,"new engraving must stay inside selected Body");
   Console.WriteLine(((RichTextBox)Field(f,"_log")).Text);f.Close();Console.WriteLine("PASS REAL UI SELECTION / PREVIEW / GENERATE / REBUILD / PARAMETER READ");
  }
  using(var a=FeatureArtwork.Render(false,432,288))a.Save("BodyText/card-geometry.png");using(var a=FeatureArtwork.Render(true,432,288))a.Save("BodyText/card-engraving.png");
  return 0;
 }catch(Exception e){Console.WriteLine("UI FAIL "+e.GetType().Name+" "+e.Message);if(e.InnerException!=null)Console.WriteLine(e.InnerException.Message);return 1;}}
}
