using System;
namespace MoldCore.Placement {
 public static class SelectionNames {
  public static bool Clean(string name){return !string.IsNullOrWhiteSpace(name)&&name.IndexOf("Selection_",StringComparison.OrdinalIgnoreCase)<0&&name.IndexOf("Brp:",StringComparison.OrdinalIgnoreCase)<0&&name.IndexOf("RSur:",StringComparison.OrdinalIgnoreCase)<0&&name.IndexOf("BEdge:",StringComparison.OrdinalIgnoreCase)<0;}
  public static string Resolve(object selected,string partName,string fallback){
   object current=selected;
   for(int i=0;i<3&&current!=null;i++){
    string name="";try{name=Convert.ToString(((dynamic)current).Name);}catch{}
    if(name==partName)return fallback;
    if(Clean(name))return name;
    try{current=((dynamic)current).Parent;}catch{break;}
   }
   return fallback;
  }
 }
}
