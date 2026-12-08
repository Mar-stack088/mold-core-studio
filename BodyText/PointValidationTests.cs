using System;using MoldCore.BodyText;
public sealed class PointTestEditor {public object GetService(string name){return new PointTestMeasures();}}
public sealed class PointTestMeasures {
 public object GetMeasurable(object reference,short kind){return kind==7?(object)new PointTestPlane():new PointTestValue(reference);}
}
public sealed class PointTestPlane {public void GetPlane(ref object values){values=new object[]{0.0,0.0,10.0,1.0,0.0,0.0,0.0,1.0,0.0};}}
public sealed class PointTestValue {
 object value;public PointTestValue(object reference){value=reference;}
 public void GetPoint(out object x,out object y,out object z){if(!(value is double[]))throw new InvalidOperationException("Point measurement unavailable");var q=(double[])value;x=q[0];y=q[1];z=q[2];}
}
class PointValidationTests {
 static void Need(bool value,string message){if(!value)throw new Exception(message);}
 static int Main(){try{
  var binding=new TextBinding(new object(),new PointTestEditor(),new object(),new object(),new object());
  object original=new double[]{5.0,6.0,10.0};binding.UsePositionPoint(original);
  foreach(object invalid in new object[]{new object(),new double[]{double.NaN,6.0,10.0},new double[]{5.0,double.PositiveInfinity,10.0},new double[]{5.0,6.0,15.0}}){
   bool rejected=false;try{binding.UsePositionPoint(invalid);}catch{rejected=true;}
   Need(rejected,"unreadable/nonfinite/off-plane point must be rejected");
   Need(object.ReferenceEquals(binding.PositionPoint,original)&&binding.Axis[0]==5&&binding.Axis[1]==6&&binding.Axis[2]==10,"failed adoption changed previous point or frame");
  }
  binding.UsePositionPoint(new double[]{7.0,8.0,10.0});Need(binding.Axis[0]==7&&binding.Axis[1]==8,"valid point adoption failed");
  Console.WriteLine("PASS UNREADABLE / NONFINITE / OFF-PLANE REJECTION / PREVIOUS POINT PRESERVED");return 0;
 }catch(Exception ex){Console.WriteLine("FAIL "+ex.Message);return 1;}}
}
