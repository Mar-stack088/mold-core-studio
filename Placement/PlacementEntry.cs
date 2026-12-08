using System;
namespace MoldCoreV2_vst_OnPremise2025_00000143_A_1 {
 public sealed partial class ThisApplication {
  static MoldCore.Placement.PlacementForm placementForm;
  internal static void OpenPlacement(){try{if(placementForm==null||placementForm.IsDisposed)placementForm=new MoldCore.Placement.PlacementForm(delegate{ThisApplication.R11BringCatiaFront();});placementForm.Show();placementForm.Activate();}catch(Exception ex){System.Windows.Forms.MessageBox.Show("多点定位打开失败："+ex.Message,"模芯工坊");}}
 }
}
