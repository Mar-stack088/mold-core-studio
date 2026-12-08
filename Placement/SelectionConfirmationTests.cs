using System;using System.Windows.Forms;using MoldCore.Placement;
class SelectionConfirmationTests {
 [STAThread]static int Main(){try{
  var items=new[]{new PlacementItem{Name="旋转.2"},new PlacementItem{Name="曲面.3"}};
  foreach(bool accept in new[]{false,true})using(var dialog=SelectionConfirmation.Create(items)){
   var names=(TextBox)dialog.Controls.Find("SelectedObjects",true)[0];if(!names.Text.Contains("旋转.2")||!names.Text.Contains("曲面.3"))throw new Exception("Missing selected names");
   dialog.Shown+=delegate{dialog.BeginInvoke(new Action(delegate{((Button)dialog.Controls.Find(accept?"ConfirmSelection":"CancelSelection",true)[0]).PerformClick();}));};
   if(dialog.ShowDialog()!=(accept?DialogResult.OK:DialogResult.Cancel))throw new Exception("Wrong confirmation result");
  }
  Console.WriteLine("SELECTION_CONFIRMATION_PASS: object names, confirm and cancel");return 0;
 }catch(Exception ex){Console.WriteLine(ex);return 1;}}
}
