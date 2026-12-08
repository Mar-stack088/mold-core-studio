using System;using System.IO;using System.Reflection;using System.Windows.Forms;using System.Runtime.InteropServices;
class DiagnosticTests {
 [STAThread]static int Main(string[] args){try{
  var asm=Assembly.Load(File.ReadAllBytes(args[0]));var type=asm.GetType("MoldCoreV2_vst_OnPremise2025_00000143_A_1.ThisApplication+BodyTextForm",true);
  using(var form=(Form)Activator.CreateInstance(type,true)){
   var flags=BindingFlags.Instance|BindingFlags.NonPublic;string operation="DIAGNOSTIC_SELFTEST_"+Guid.NewGuid().ToString("N");
   var failure=new InvalidOperationException("self-test outer",new COMException("self-test COM failure",unchecked((int)0x80004005)));
   type.GetMethod("ReportFailure",flags).Invoke(form,new object[]{operation,failure});
   Console.WriteLine(((RichTextBox)type.GetField("_log",flags).GetValue(form)).Text);
   string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"模芯工坊","Logs","engraving-"+DateTime.Now.ToString("yyyyMMdd")+".log");
   string saved=File.ReadAllText(path);int index=saved.LastIndexOf(operation,StringComparison.Ordinal);if(index<0)throw new Exception("failure not persisted");saved=saved.Substring(index);
   foreach(string expected in new[]{"HRESULT=0x80004005","self-test COM failure","SHA256=","ProcessBits=","Font="})if(!saved.Contains(expected))throw new Exception("missing evidence: "+expected);
   string displayed=((RichTextBox)type.GetField("_log",flags).GetValue(form)).Text;if(!displayed.Contains(path)||!displayed.Contains("0x80004005"))throw new Exception("user cannot locate diagnostic log");
   Console.WriteLine("PASS PERSISTENT ERROR LOG / INNER HRESULT / STACK / EXECUTABLE SHA256 / USER LOG LOCATION");
  }return 0;
 }catch(Exception ex){Console.WriteLine("FAIL "+ex);return 1;}}
}
