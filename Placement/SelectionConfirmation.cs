using System.Collections.Generic;using System.Drawing;using System.Text;using System.Windows.Forms;
namespace MoldCore.Placement {
 public static class SelectionConfirmation {
  public static Form Create(IList<PlacementItem> items){
   var f=new Form{Text="确认移动对象",ClientSize=new Size(470,240),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,StartPosition=FormStartPosition.CenterScreen,TopMost=true,Font=new Font("Microsoft YaHei UI",10),BackColor=Color.FromArgb(244,246,249),ForeColor=Color.FromArgb(36,50,71)};
   f.Controls.Add(new Label{Text="已选 "+items.Count+" 个对象，是否确定？",AutoSize=true,Location=new Point(22,20)});
   var text=new StringBuilder();for(int i=0;i<items.Count;i++)text.AppendLine((i+1)+". "+items[i].Name);
   f.Controls.Add(new TextBox{Name="SelectedObjects",Text=text.ToString(),Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Location=new Point(22,55),Size=new Size(426,112),BackColor=Color.White,ForeColor=Color.FromArgb(36,50,71),BorderStyle=BorderStyle.FixedSingle,TabStop=false});
   var ok=new Button{Name="ConfirmSelection",Text="确定",DialogResult=DialogResult.OK,Location=new Point(242,187),Size=new Size(98,34),BackColor=Color.FromArgb(40,125,238),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
   var cancel=new Button{Name="CancelSelection",Text="取消",DialogResult=DialogResult.Cancel,Location=new Point(350,187),Size=new Size(98,34),FlatStyle=FlatStyle.Flat,BackColor=Color.White};cancel.FlatAppearance.BorderColor=Color.FromArgb(220,227,237);ok.FlatAppearance.BorderSize=0;f.Controls.Add(ok);f.Controls.Add(cancel);f.AcceptButton=ok;f.CancelButton=cancel;return f;
  }
 }
}
