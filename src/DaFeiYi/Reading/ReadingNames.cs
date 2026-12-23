using System;
using System.Collections.Generic;
using System.Text;
namespace LightTranslate {
 internal static class ReadingNames {
  internal static string Label(IList<ReadingMaterial> materials,ReadingMaterial target) {
   int number=0; foreach(var item in materials) { if((item.Image==null)==(target.Image==null)) number++; if(item.Id==target.Id) break; }
   return ProductLanguage.T(target.Image==null?"文字":"图片")+" "+number;
  }
  internal static string Transcript(ReadingSession session) {
   var text=new StringBuilder(); for(int i=0;i<session.Turns.Count;i++) {
    if(i>0) text.Append("\n\n---\n\n"); text.Append("### ").Append(ProductLanguage.Interface=="en"?"Question ":"提问 ").Append(i+1).Append("\n\n").Append(session.Turns[i].Question).Append("\n\n").Append(session.Turns[i].Answer);
   } return text.ToString();
  }
 }
}
