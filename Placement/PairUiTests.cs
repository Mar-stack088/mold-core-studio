using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using MoldCore.Placement;
class PairUiTests {
 static BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
 static void Call(PlacementForm f,string name,params object[] args){typeof(PlacementForm).GetMethod(name,F).Invoke(f,args);}
 static T Field<T>(PlacementForm f,string name){return (T)typeof(PlacementForm).GetField(name,F).GetValue(f);}
 [STAThread]static int Main(string[] args){try{
  var dummy=(PlacementService)FormatterServices.GetUninitializedObject(typeof(PlacementService));
  using(var f=new PlacementForm(null,dummy)){
   if(args.Length>0&&args[0].StartsWith("--preview")){
    var list=Field<List<PointPair>>(f,"pairs");list[0].A=new PlacementItem{Name="旋转.2 · (20.00, 42.50, 0.00)"};list[0].B=new PlacementItem{Name="产品面 · (42.50, 20.00, 15.00)"};list[1].A=new PlacementItem{Name="旋转.2 · (85.00, 22.30, 0.00)"};Call(f,"RefreshRows");f.Text+=" · 界面预览";f.Shown+=delegate{if(args[0]=="--preview-min")f.Size=f.MinimumSize;};Application.Run(f);return 0;
   }
   var rows=Field<List<PointPair>>(f,"pairs");var grid=Field<DataGridView>(f,"grid");var keepA=new PlacementItem{Name="已有A点"};var keepB=new PlacementItem{Name="已有B点"};rows[0].A=keepA;rows[0].B=keepB;
   Call(f,"AddPair");if(rows.Count!=4||grid.Rows.Count!=4||grid.CurrentRow.Index!=3)throw new Exception("Add did not append and select a row");
   Call(f,"DeletePair",1);if(rows.Count!=3||rows[0].A!=keepA||rows[0].B!=keepB)throw new Exception("Delete damaged other point pairs");
   for(int i=0;i<64;i++)Call(f,"AddPair");if(rows.Count!=67||grid.Rows.Count!=67)throw new Exception("Pair count is capped");
   if(!(grid.Columns["a"] is DataGridViewButtonColumn)||!(grid.Columns["b"] is DataGridViewButtonColumn)||!(grid.Columns["delete"] is DataGridViewButtonColumn))throw new Exception("Missing per-row actions");
   while(rows.Count>0)Call(f,"DeletePair",rows.Count-1);if(grid.Rows.Count!=0)throw new Exception("Cannot delete all rows");
   Call(f,"AddPair");if(rows.Count!=1||grid.Rows.Count!=1)throw new Exception("Cannot add after empty");
   if(Field<Button>(f,"preview").Enabled)throw new Exception("Incomplete pairs can preview");
   Call(f,"AddPair");Call(f,"AddPair");foreach(var pair in rows){pair.A=keepA;pair.B=keepB;}Field<List<PlacementItem>>(f,"sources").Add(new PlacementItem{Name="旋转.2"});Call(f,"RefreshRows");if(!Field<Button>(f,"preview").Enabled)throw new Exception("Complete pairs cannot preview");
   rows[1].B=null;Call(f,"RefreshRows");if(Field<Button>(f,"preview").Enabled)throw new Exception("Incomplete extra row ignored");
   typeof(DataGridView).GetMethod("OnCellContentClick",F).Invoke(grid,new object[]{new DataGridViewCellEventArgs(4,1)});if(rows.Count!=2||rows[0].A!=keepA)throw new Exception("Per-row delete failed");
   var committed=new PlacementResult{Committed=true};typeof(PlacementForm).GetField("result",F).SetValue(f,committed);Call(f,"UpdateReady");if(Field<Button>(f,"add").Enabled||grid.Enabled)throw new Exception("Committed result editable");Call(f,"Reset");if(!committed.Committed||rows.Count!=3)throw new Exception("Reset damaged prior committed round");
   f.StartPosition=FormStartPosition.Manual;f.Location=new System.Drawing.Point(-2000,-2000);f.Show();Application.DoEvents();f.Close();
  }
  Console.WriteLine("PAIR_UI_PASS: dynamic 67 rows, per-row A/B/delete, preserve data, empty/add, readiness");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}}
}
