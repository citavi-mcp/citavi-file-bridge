using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using SwissAcademic.Citavi;

// R1: every plan any test prepares must be shown completely. A new kind of step cannot slip past the window unseen.
static class PlanViewCheck {
 internal static XmlDocument Prepare(Project p,XmlElement proposal,string path,string runtime,string token,XmlDocument snapshot,string id=null,CloudWriteSafety safety=null){
  var plan=CitaviWritePlans.Prepare(p,proposal,path,runtime,token,snapshot,id,safety);
  ShowsEverything(p,plan.DocumentElement,path,runtime);return plan;
 }
 static readonly System.Text.RegularExpressions.Regex IdList=new System.Text.RegularExpressions.Regex("^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}([,; |]+[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12})*$");
 internal static void ShowsEverything(Project p,XmlElement plan,string path,string runtime){
  using(var view=CitaviWritePlans.ViewPlan(p,plan,CitaviWritePlans.Hash(plan),path,runtime,null)){
   string text=view.Text();var missing=new List<string>();
   Action<string,string> need=delegate(string name,string value){
    if(String.IsNullOrEmpty(value)||CitaviWritePlans.SilentInView(name)||IdList.IsMatch(value))return;
    if(name=="source")value=Path.GetFileName(value);
    if(!text.Contains(PlanView.Shown(value))&&!new[]{"true","false","Automatic","Manual","Low","Middle","High","NotStarted","Started","Advanced","Done","Male","Female","Neutral","Unknown"}.Contains(value)&&!name.EndsWith("ype"))missing.Add(name+"="+value);
   };
   if(view.Subject==""||view.Id.Length!=8||view.Body.Count<1||view.Body.Count+view.Warnings.Count<2)missing.Add("subject, id or body");
   foreach(XmlElement e in plan["command"].SelectNodes(".//*[not(self::personPlan or self::relationPlan or self::people or self::relations or self::cataloguePreview or self::typePreview or self::periodicalSource or ancestor::personPlan or ancestor::relationPlan or ancestor::people or ancestor::relations or ancestor::cataloguePreview or ancestor::typePreview)]")){
    // With an existing title the metadata only identify it and nothing of them is written.
    var record=e.SelectSingleNode("ancestor-or-self::record") as XmlElement;
    if(record!=null&&record.HasAttribute("existingId")&&e.Name!="file"||e.Name=="step"||e.Name=="expected")continue;
    foreach(XmlAttribute a in e.Attributes)if(!(e.Name=="field"&&a.Name=="name"||a.Name=="field"||e.Name=="record"&&a.Name!="allowNewReason"||e.Name=="parent"))need(a.Name,a.Value);
    if(e.SelectNodes("*").Count==0)need(e.Name,e.HasAttribute("encoding")?CitaviMacro.ReadScalar(e):e.InnerText);
   }
   foreach(XmlElement inner in plan["command"].SelectNodes(".//personPlan|.//relationPlan")){
    if(inner.ParentNode.Name=="cataloguePreview")continue;
    foreach(XmlElement after in inner.SelectNodes("after/state//*[@id]")){
     var before=after.GetAttribute("id")==""?null:inner.SelectSingleNode("before/state//"+after.Name+"[@id='"+after.GetAttribute("id")+"']") as XmlElement;
     foreach(XmlAttribute a in after.Attributes)if(a.Name!="id"&&(before==null||before.GetAttribute(a.Name)!=a.Value))need(a.Name,a.Value);
    }
   }
   if(missing.Count>0)throw new Exception("R1 the window hides "+String.Join(", ",missing)+" in "+plan["command"].GetAttribute("operation")+":\n"+text);
   string dump=Environment.GetEnvironmentVariable("CB_VIEW_DUMP");if(dump!=null)File.WriteAllText(Path.Combine(dump,plan["command"].GetAttribute("operation")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".txt"),view.Title+"\n"+view.Subject+"\n\n"+text);
  }
 }
}
