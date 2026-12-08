using System;using MoldCore.Placement;
public class NamedTestObject {public string Name{get;set;}public object Parent{get;set;}}
class SelectionNameTests {
 static int Main(){try{var feature=new NamedTestObject{Name="旋转.2"};var face=new NamedTestObject{Name="Selection_RSur:(Face:(Brp:(GSMRotate.1;...)))",Parent=feature};var vertex=new NamedTestObject{Name="Selection_BorderFVertex:(BEdge:(Brp:...))",Parent=feature};
  if(SelectionNames.Resolve(face,"模型","曲面")!="旋转.2")throw new Exception("face owner");if(SelectionNames.Resolve(vertex,"模型","顶点")!="旋转.2")throw new Exception("vertex owner");
  if(SelectionNames.Resolve(new NamedTestObject{Name="自定义定位面"},"模型","曲面")!="自定义定位面")throw new Exception("custom name");
  if(SelectionNames.Resolve(new NamedTestObject{Name="Selection_RSur:(Face:...)",Parent=new NamedTestObject{Name="模型"}},"模型","曲面")!="曲面")throw new Exception("must not expose model or raw reference");
  Console.WriteLine("SELECTION_NAME_TESTS_PASS");return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}
