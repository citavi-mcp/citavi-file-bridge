// C5 plan execution (test and original cloud modes). One bounded native operation per immutable plan.
// PDF upload records its internal SDK saves. Other native actions wait for the separate save.
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Collections.Generic;
using SwissAcademic.Citavi;
public static class CitaviWritePlans {
    internal sealed class CompensationJournalMismatchException : InvalidOperationException {
        public CompensationJournalMismatchException(string message) : base(message) { }
    }
    public const string Version="10.1-rc15";
    static readonly string[] Operations={"apply-batch","create-category-paths","assign-categories","rename-categories","create-categories","assign-categories-batch","composite-plan","undo-composite","import-record","remove-attachment","create-person","rename-person","replace-reference-persons","merge-persons","set-publishers","edit-periodicals","create-periodical","set-person-sex","merge-periodicals","set-reference-periodical","set-reference-series","change-reference-type","set-parent-reference","convert-commentary","undo","undo-persons","undo-relations","create-knowledge-item","update-knowledge-item","add-pdf-highlight","undo-knowledge","reorder-categories","reorder-organizer","add-subheading","set-citation-style","assign-groups","assign-keywords","add-reference-link","add-task","update-task","add-saved-search","undo-organize"};
    static readonly string[] CompositeAllowedOps={"apply-batch","set-publishers","edit-periodicals","create-periodical","set-person-sex","set-reference-periodical","set-reference-series","change-reference-type","rename-person","replace-reference-persons","merge-persons","import-record","create-categories","assign-categories-batch","assign-groups","assign-keywords"};
    static readonly byte[] SqliteHeader=Encoding.ASCII.GetBytes("SQLite format 3\0");
    static XmlElement activeApplyArchiveEvidence;
    internal static Func<DateTime> UtcNow = delegate { return DateTime.UtcNow; };
    internal static int? MaxFieldChangesOverride { get; set; }
    internal static int? MaxCategoryActionsOverride { get; set; }
    internal static int? MaxAffectedReferencesOverride { get; set; }
    static int MaxFieldChanges(){return CitaviMacro.RequirePlanLimit(MaxFieldChangesOverride??CitaviMacro.PlanMaxFieldChanges,"PlanMaxFieldChanges");}
    static int MaxCategoryActions(){return CitaviMacro.RequirePlanLimit(MaxCategoryActionsOverride??CitaviMacro.PlanMaxCategoryActions,"PlanMaxCategoryActions");}
    static int MaxAffectedReferences(){return CitaviMacro.RequirePlanLimit(MaxAffectedReferencesOverride??CitaviMacro.PlanMaxAffectedReferences,"PlanMaxAffectedReferences");}
    static bool CloudUpload(string projectPath,XmlElement command){
        return projectPath.StartsWith("cloud:",StringComparison.Ordinal)&&HasPdfUpload(command);
    }
    internal static string LocalAttachmentPath(string projectPath,string uri){
        CitaviMacro.LocalProjectFile(projectPath);
        if(String.IsNullOrWhiteSpace(uri)||Path.GetFileName(uri)!=uri||uri.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
            uri.EndsWith(".")||uri.EndsWith(" "))throw new InvalidOperationException("Lokale Anhangsadresse ist kein Dateiname.");
        return CloudAttachmentUpload.LocalPath(Path.Combine(Path.GetDirectoryName(projectPath),"Citavi Attachments",uri),"Lokaler Anhang");
    }
    internal static bool HasPdfUpload(XmlElement command){return command!=null&&command.GetAttribute("operation")=="import-record"&&command.SelectNodes("record/file").Count>0;}
    internal static bool HasImportRecord(XmlElement command){return command!=null&&(command.GetAttribute("operation")=="import-record"||(command.GetAttribute("operation")=="composite-plan"&&command.SelectNodes("step[@operation='import-record']").Count>0));}
    static XmlDocument Doc(string text){var d=new XmlDocument {XmlResolver=null,PreserveWhitespace=true};d.LoadXml(text);return d;}
    public static string Hash(XmlElement e){using(var s=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(s.ComputeHash(new UTF8Encoding(false,true).GetBytes(e.OuterXml))).Replace("-","").ToLowerInvariant();}
    internal static XmlElement CopyElement(XmlDocument destination,XmlElement source){
        var copy=(XmlElement)destination.ImportNode(source,true);
        var originals=source.SelectNodes("descendant-or-self::*");
        var copies=copy.SelectNodes("descendant-or-self::*");
        for(int i=0;i<originals.Count;i++){
            var original=(XmlElement)originals[i];var imported=(XmlElement)copies[i];
            if(!original.IsEmpty&&imported.IsEmpty)imported.IsEmpty=false;
        }
        if(copy.OuterXml!=source.OuterXml)throw new InvalidOperationException("XML-Nutzlast beim Einbetten veraendert.");
        return copy;
    }
    static XmlElement SnapshotNode(XmlElement plan){return (XmlElement)plan.SelectSingleNode("before/CitaviExchangeData");}
    static XmlDocument SnapshotDocument(XmlElement root){var d=new XmlDocument {XmlResolver=null,PreserveWhitespace=true};d.AppendChild(CopyElement(d,root));return d;}
    static HashSet<string> ReferenceIds(XmlElement root){
        if(root==null||root.Name!="CitaviExchangeData")throw new InvalidOperationException("Gueltiger Snapshot erforderlich.");var set=new HashSet<string>(StringComparer.Ordinal);
        foreach(XmlElement r in root.SelectNodes("References/Reference")){Guid id;if(!Guid.TryParseExact(r.GetAttribute("id"),"D",out id)||!set.Add(id.ToString()))throw new InvalidOperationException("Titel-IDs fehlen oder sind doppelt.");}return set;
    }
    static string CanonicalXml(XmlElement element){
        if(element==null)return "";
        var copy=new XmlDocument{XmlResolver=null,PreserveWhitespace=true};copy.LoadXml(element.OuterXml);
        foreach(XmlNode n in copy.SelectNodes("//text()[normalize-space(.)='']").Cast<XmlNode>().ToArray())if(n.ParentNode.ChildNodes.Cast<XmlNode>().Any(x=>x is XmlElement))n.ParentNode.RemoveChild(n);
        CloudWriteSafety.NormalizeLinkRows(copy.DocumentElement);
        return copy.OuterXml;
    }
    static Dictionary<string,XmlElement> ReferenceElements(XmlElement root){
        if(root==null||root.Name!="CitaviExchangeData")throw new InvalidOperationException("Gueltiger Snapshot erforderlich.");
        var map=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
        foreach(XmlElement r in root.SelectNodes("References/Reference")){
            Guid id;string key=r.GetAttribute("id");
            if(!Guid.TryParseExact(key,"D",out id)||map.ContainsKey(id.ToString()))throw new InvalidOperationException("Titel-IDs fehlen oder sind doppelt.");
            map[id.ToString()]=r;
        }
        return map;
    }
    static Dictionary<string,XmlElement> EntityElements(XmlElement root,string sectionName,string itemTag,string label){
        var map=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
        var secs=root.SelectNodes(sectionName).Cast<XmlElement>().ToArray();
        if(secs.Length>1)throw new InvalidOperationException("Mehrdeutige Sektion im Snapshot: "+sectionName);
        if(secs.Length==0)return map;
        foreach(XmlNode n in secs[0].ChildNodes){
            if(n.NodeType==XmlNodeType.Whitespace||(n.NodeType==XmlNodeType.Text&&String.IsNullOrWhiteSpace(n.Value)))continue;
            var e=n as XmlElement;
            if(e==null||e.Name!=itemTag)throw new InvalidOperationException("Unerwarteter Eintrag in "+label+".");
            string id=e.GetAttribute("id");
            if(String.IsNullOrEmpty(id)||map.ContainsKey(id))throw new InvalidOperationException("Fehlende oder doppelte ID in "+label+".");
            map[id]=e;
        }
        return map;
    }
    static string CanonicalSection(XmlElement root,string sectionName){
        var secs=root.SelectNodes(sectionName).Cast<XmlElement>().ToArray();
        if(secs.Length>1)throw new InvalidOperationException("Mehrdeutige Sektion im Snapshot: "+sectionName);
        if(secs.Length==0)return "";
        var sec=secs[0];
        if(sec.Attributes.Count==0&&sec.SelectNodes("*").Count==0&&String.IsNullOrWhiteSpace(sec.InnerText))return "";
        return CanonicalXml(sec);
    }
    static void CompareRootAttributes(XmlElement before,XmlElement after){
        var bAttrs=new Dictionary<string,string>(StringComparer.Ordinal);
        var aAttrs=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(XmlAttribute a in before.Attributes)if(a.Name!="Changeset")bAttrs[a.Name]=a.Value;
        foreach(XmlAttribute a in after.Attributes)if(a.Name!="Changeset")aAttrs[a.Name]=a.Value;
        if(bAttrs.Count!=aAttrs.Count)throw new InvalidOperationException("Root-Attribute von CitaviExchangeData unerwartet veraendert.");
        foreach(var kv in bAttrs){string av;if(!aAttrs.TryGetValue(kv.Key,out av)||av!=kv.Value)throw new InvalidOperationException("Root-Attribut von CitaviExchangeData unerwartet veraendert: "+kv.Key);}
    }
    static void CompareEntityFields(XmlElement before,XmlElement after,HashSet<string> allowedTags,string label){
        if(before.Attributes.Count!=after.Attributes.Count)throw new InvalidOperationException("Attribute unerwartet veraendert an "+label+".");
        foreach(XmlAttribute a in before.Attributes)if(!after.HasAttribute(a.Name)||after.GetAttribute(a.Name)!=a.Value)throw new InvalidOperationException("Attribut "+a.Name+" unerwartet veraendert an "+label+".");
        var tags=new HashSet<string>(StringComparer.Ordinal);
        foreach(XmlElement c in before.SelectNodes("*"))tags.Add(c.Name);
        foreach(XmlElement c in after.SelectNodes("*"))tags.Add(c.Name);
        foreach(string tag in tags){
            if(allowedTags!=null&&allowedTags.Contains(tag))continue;
            var bc=before.SelectNodes(tag).Cast<XmlElement>().Select(CanonicalXml).ToArray();
            var ac=after.SelectNodes(tag).Cast<XmlElement>().Select(CanonicalXml).ToArray();
            if(!bc.SequenceEqual(ac))throw new InvalidOperationException("Ungeplante Feldaenderung an "+label+": "+tag);
        }
        var bText=before.ChildNodes.Cast<XmlNode>().Where(n=>!(n is XmlElement)&&!String.IsNullOrWhiteSpace(n.Value)).Select(n=>n.Value).ToArray();
        var aText=after.ChildNodes.Cast<XmlNode>().Where(n=>!(n is XmlElement)&&!String.IsNullOrWhiteSpace(n.Value)).Select(n=>n.Value).ToArray();
        if(!bText.SequenceEqual(aText))throw new InvalidOperationException("Ungeplante Textaenderung an "+label+".");
    }
    static Dictionary<string,List<string>> ParseOnetoNByLeft(XmlElement root,string sectionName){
        var map=new Dictionary<string,List<string>>(StringComparer.Ordinal);
        var secs=root.SelectNodes(sectionName).Cast<XmlElement>().ToArray();
        if(secs.Length>1)throw new InvalidOperationException("Mehrdeutige Verknuepfungstabelle: "+sectionName);
        if(secs.Length==0)return map;
        foreach(XmlNode n in secs[0].ChildNodes){
            if(n.NodeType==XmlNodeType.Whitespace||(n.NodeType==XmlNodeType.Text&&String.IsNullOrWhiteSpace(n.Value)))continue;
            var e=n as XmlElement;
            if(e==null||e.Name!="OnetoN"||e.SelectNodes("*").Count!=0)throw new InvalidOperationException("Unerwarteter Eintrag in Verknuepfungstabelle "+sectionName+".");
            var parts=(e.InnerText??"").Split(';');
            if(parts.Length<2||String.IsNullOrEmpty(parts[0]))throw new InvalidOperationException("Ungueltiger OnetoN-Eintrag in "+sectionName+".");
            List<string> list;
            if(!map.TryGetValue(parts[0],out list)){list=new List<string>();map[parts[0]]=list;}
            for(int i=1;i<parts.Length;i++)list.Add(parts[i]);
        }
        return map;
    }
    static void VerifyOnetoNByLeft(XmlElement before,XmlElement after,string sectionName,HashSet<string> allowedLeftIds,string label){
        var b=ParseOnetoNByLeft(before,sectionName);
        var a=ParseOnetoNByLeft(after,sectionName);
        foreach(var kv in b){
            if(allowedLeftIds!=null&&allowedLeftIds.Contains(kv.Key))continue;
            List<string> av;
            if(!a.TryGetValue(kv.Key,out av)||!kv.Value.SequenceEqual(av))throw new InvalidOperationException("Ungeplante Aenderung in "+label+" fuer ID "+kv.Key);
        }
        foreach(var kv in a){
            if(allowedLeftIds!=null&&allowedLeftIds.Contains(kv.Key))continue;
            if(!b.ContainsKey(kv.Key))throw new InvalidOperationException("Ungeplanter neuer Eintrag in "+label+" fuer ID "+kv.Key);
        }
    }
    static void VerifyOnetoNExactByLeft(XmlElement before,XmlElement after,string sectionName,Dictionary<string,string[]> expectedByLeft,string label){
        var b=ParseOnetoNByLeft(before,sectionName);
        var a=ParseOnetoNByLeft(after,sectionName);
        foreach(var kv in b){
            if(expectedByLeft.ContainsKey(kv.Key))continue;
            List<string> av;
            if(!a.TryGetValue(kv.Key,out av)||!kv.Value.SequenceEqual(av))throw new InvalidOperationException("Ungeplante Aenderung in "+label+" fuer ID "+kv.Key);
        }
        foreach(var kv in a){
            if(expectedByLeft.ContainsKey(kv.Key))continue;
            if(!b.ContainsKey(kv.Key))throw new InvalidOperationException("Ungeplanter neuer Eintrag in "+label+" fuer ID "+kv.Key);
        }
        foreach(var kv in expectedByLeft){
            List<string> av;
            if(!a.TryGetValue(kv.Key,out av))av=new List<string>();
            if(!av.SequenceEqual(kv.Value))throw new InvalidOperationException("Exportierte Zuordnung in "+label+" weicht vom Planziel ab fuer ID "+kv.Key);
        }
    }
    static string[] SplitCsv(string text){return String.IsNullOrWhiteSpace(text)?new string[0]:text.Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();}
    static Dictionary<string,string> ParseChildToParentMap(XmlElement root){
        var byParent=ParseOnetoNByLeft(root,"ReferenceReferences");
        var childToParent=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var kv in byParent){
            foreach(string childId in kv.Value){
                if(childToParent.ContainsKey(childId))throw new InvalidOperationException("Mehrdeutiges Elternwerk in ReferenceReferences fuer "+childId);
                childToParent[childId]=kv.Key;
            }
        }
        return childToParent;
    }
    static void VerifyReferenceReferencesMap(XmlElement before,XmlElement after,Dictionary<string,string> expectedParentByChild){
        var b=ParseChildToParentMap(before);
        var a=ParseChildToParentMap(after);
        foreach(var kv in b){
            if(expectedParentByChild.ContainsKey(kv.Key))continue;
            string ap;
            if(!a.TryGetValue(kv.Key,out ap)||ap!=kv.Value)throw new InvalidOperationException("Unbeteiligte Elternwerk-Verknuepfung veraendert: "+kv.Key);
        }
        foreach(var kv in a){
            if(expectedParentByChild.ContainsKey(kv.Key))continue;
            if(!b.ContainsKey(kv.Key))throw new InvalidOperationException("Unbeteiligte Elternwerk-Verknuepfung hinzugefuegt: "+kv.Key);
        }
        foreach(var kv in expectedParentByChild){
            string actualParent;a.TryGetValue(kv.Key,out actualParent);actualParent=actualParent??"";
            if(actualParent!=kv.Value)throw new InvalidOperationException("Elternwerk-Verknuepfung entspricht nicht dem Planziel fuer Titel "+kv.Key);
        }
    }
    static void VerifyReferenceReferences(XmlElement before,XmlElement after,string allowedChildId,string expectedParentId){
        var b=ParseChildToParentMap(before);
        var a=ParseChildToParentMap(after);
        foreach(var kv in b){
            if(kv.Key==allowedChildId)continue;
            string ap;
            if(!a.TryGetValue(kv.Key,out ap)||ap!=kv.Value)throw new InvalidOperationException("Unbeteiligte Elternwerk-Verknuepfung veraendert: "+kv.Key);
        }
        foreach(var kv in a){
            if(kv.Key==allowedChildId)continue;
            if(!b.ContainsKey(kv.Key))throw new InvalidOperationException("Unbeteiligte Elternwerk-Verknuepfung hinzugefuegt: "+kv.Key);
        }
        if(expectedParentId!=null){
            string actualParent;a.TryGetValue(allowedChildId,out actualParent);actualParent=actualParent??"";
            if(actualParent!=expectedParentId)throw new InvalidOperationException("Elternwerk-Verknuepfung entspricht nicht dem Planziel.");
        }
    }
    static Dictionary<string,string> ParseLocationAddress(string address,Dictionary<string,string> numbers){
        if(address.Length==0||address.Length>65536)throw new InvalidOperationException("Exportierte Location-Adresse fehlt oder ist zu gross.");
        try{return StrictJsonParser.ParseTopLevelStrings(new UTF8Encoding(false,true).GetBytes(address),numbers);}
        catch(InvalidOperationException e){throw new InvalidOperationException("Ungueltiges JSON in der exportierten Location-Adresse.",e);}
    }
    static bool IsElectronicMirrorLocation(XmlElement loc){
        if(loc==null)return false;
        string locType=loc["LocationType"]==null?"":loc["LocationType"].InnerText;
        if(!String.IsNullOrEmpty(locType)&&locType!="0")return false;
        string addr=ExportedScalar(loc,"Address");
        if(String.IsNullOrWhiteSpace(addr))return true;
        if(addr.IndexOf("CacheFilePath",StringComparison.OrdinalIgnoreCase)>=0||addr.IndexOf("LocalPath",StringComparison.OrdinalIgnoreCase)>=0||addr.IndexOf("Attachment",StringComparison.OrdinalIgnoreCase)>=0)return false;
        var numbers=new Dictionary<string,string>(StringComparer.Ordinal);
        ParseLocationAddress(addr,numbers);
        string type;
        return numbers.TryGetValue("LinkedResourceType",out type)&&type=="5";
    }
    static void VerifyLocations(XmlElement before,XmlElement after,Dictionary<string,HashSet<string>> allowedMirrorByRef,string attachmentId=null,string attachmentRefId=null,string attachmentNotes=null,string attachmentExtension=".pdf",string localPath=null){
        var bLocs=EntityElements(before,"Locations","Location","Locations");
        var aLocs=EntityElements(after,"Locations","Location","Locations");
        Func<XmlElement,string> locRef=delegate(XmlElement l){return ExportedScalar(l,"ReferenceID");};
        Func<XmlElement,string> locMirror=delegate(XmlElement l){return ExportedScalar(l,"MirrorsReferencePropertyId");};
        Func<string,string,bool> mirrorAllowed=delegate(string refId,string prop){
            HashSet<string> props;
            return allowedMirrorByRef!=null&&!String.IsNullOrEmpty(prop)&&allowedMirrorByRef.TryGetValue(refId,out props)&&props.Contains(prop);
        };
        foreach(var kv in bLocs){
            XmlElement aLoc;
            if(aLocs.TryGetValue(kv.Key,out aLoc)&&CanonicalXml(kv.Value)==CanonicalXml(aLoc))continue;
            string bRef=locRef(kv.Value),bProp=locMirror(kv.Value);
            if(aLoc==null){
                if(!mirrorAllowed(bRef,bProp)||!IsElectronicMirrorLocation(kv.Value))throw new InvalidOperationException("Ungeplante Loeschung einer Location: "+kv.Key);
            }else{
                string aRef=locRef(aLoc),aProp=locMirror(aLoc);
                bool beforeOk=mirrorAllowed(bRef,bProp),afterOk=mirrorAllowed(aRef,aProp);
                bool validMirrorTransition=aRef==bRef&&IsElectronicMirrorLocation(kv.Value)&&IsElectronicMirrorLocation(aLoc)&&((beforeOk&&(String.IsNullOrEmpty(aProp)||afterOk))||(String.IsNullOrEmpty(bProp)&&afterOk));
                if(!validMirrorTransition)throw new InvalidOperationException("Ungeplante Aenderung oder Zielverschiebung einer Location: "+kv.Key);
            }
        }
        if(attachmentId!=null){
            XmlElement location;
            if(bLocs.ContainsKey(attachmentId)||!aLocs.TryGetValue(attachmentId,out location)||ExportedScalar(location,"ReferenceID")!=attachmentRefId)
                throw new InvalidOperationException("Exportierte PDF-Location fehlt, ist nicht neu oder gehoert zum falschen Titel.");
            string address=ExportedScalar(location,"Address");
            var numbers=new Dictionary<string,string>(StringComparer.Ordinal);
            var strings=ParseLocationAddress(address,numbers);
            string type,uri,cache;
            Guid locationGuid;
            if(localPath!=null){
                if(!numbers.TryGetValue("LinkedResourceType",out type)||type!="1"||!strings.TryGetValue("UriString",out uri)||
                   !String.Equals(uri,Path.GetFileName(localPath),StringComparison.OrdinalIgnoreCase)||
                   (strings.TryGetValue("CacheFilePath",out cache)&&!String.IsNullOrEmpty(cache)&&!String.Equals(cache,localPath,StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Lokale Anhangsadresse stimmt nicht mit dem Beleg überein.");
            }
            else if(!numbers.TryGetValue("LinkedResourceType",out type)||type!="2"||!strings.TryGetValue("UriString",out uri)||
               !Guid.TryParse(uri,out locationGuid)||locationGuid.ToString()!=attachmentId||
               !strings.TryGetValue("CacheFilePath",out cache)||!new[]{".pdf",".epub"}.Contains(attachmentExtension)||!String.Equals(Path.GetExtension(cache),attachmentExtension,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Exportierte PDF-Adresse passt nicht zur journalisierten Cloud-Location.");
            if(!String.Equals(ExportedScalar(location,"Notes"),attachmentNotes??"",StringComparison.Ordinal))
                throw new InvalidOperationException("Exportierte PDF-Anhangsnotiz weicht vom Planziel ab.");
        }
        foreach(var kv in aLocs){
            if(bLocs.ContainsKey(kv.Key))continue;
            string aRef=locRef(kv.Value),aProp=locMirror(kv.Value);
            bool ok=kv.Key==attachmentId||(mirrorAllowed(aRef,aProp)&&IsElectronicMirrorLocation(kv.Value));
            if(!ok)throw new InvalidOperationException("Ungeplante neue Location: "+kv.Key);
        }
    }
    static string VerifiedImportAttachment(XmlElement plan,XmlElement journal,XmlElement reply,string targetId){
        var record=plan["command"]["record"];
        var file=record["file"];
        if(file==null)return null;
        string existingId=record.GetAttribute("existingId");
        if(journal==null||journal.Name!="import"||journal.GetAttribute("state")!="applied"||
           (plan.GetAttribute("projectPath").StartsWith("cloud:",StringComparison.Ordinal)?journal.GetAttribute("sdkUploadAttempted")!="true":journal.HasAttribute("sdkUploadAttempted"))||
           journal.GetAttribute("requestId")!=plan["command"].GetAttribute("requestId")||journal.GetAttribute("writePlanSha256")!=Hash(plan)||
           journal.GetAttribute("projectKey")!=plan.GetAttribute("projectKey")||journal.GetAttribute("projectPath")!=plan.GetAttribute("projectPath")||
           journal.GetAttribute("existingId")!=existingId||journal.GetAttribute("newReferenceId")!=(existingId==""?targetId:"")||
           journal.SelectNodes("attachment").Count!=1)
            throw new InvalidOperationException("Gebundener PDF-Importbeleg fehlt oder passt nicht zum Plan.");
        var receipt=journal["attachment"];
        string sha=file.GetAttribute("sha256");
        Guid location;
        if(file.GetAttribute("source")==""||receipt.GetAttribute("source")!=file.GetAttribute("source")||
           sha.Length!=64||!sha.All(Uri.IsHexDigit)||!String.Equals(receipt.GetAttribute("sha256"),sha,StringComparison.OrdinalIgnoreCase)||
           receipt.GetAttribute("verified")!="true"||!Guid.TryParseExact(receipt.GetAttribute("locationId"),"D",out location)||location==Guid.Empty)
            throw new InvalidOperationException("PDF-Importbeleg bestaetigt die geplante Datei und Location nicht.");
        if(!plan.GetAttribute("projectPath").StartsWith("cloud:",StringComparison.Ordinal)){
            string path=receipt.GetAttribute("path");
            if(receipt.GetAttribute("locationCreated")!="true"||
               !String.Equals(LocalAttachmentPath(plan.GetAttribute("projectPath"),Path.GetFileName(path)),path,StringComparison.OrdinalIgnoreCase)||
               !String.Equals(CitaviPdfImport.Hash(path),sha,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Lokaler Anhang passt nicht zum gesicherten Plan.");
        }
        if(reply.SelectNodes("attachment").Count!=1||CanonicalXml(reply["attachment"])!=CanonicalXml(receipt))
            throw new InvalidOperationException("PDF-Importantwort und Importbeleg widersprechen sich.");
        return location.ToString();
    }
    static HashSet<string> VerifyAddOnlyEntities(XmlElement before,XmlElement after,string sectionName,string itemTag,HashSet<string> allowedNewIds,HashSet<string> existingAllowedFields,string label){
        var b=EntityElements(before,sectionName,itemTag,label);
        var a=EntityElements(after,sectionName,itemTag,label);
        foreach(var kv in b){
            XmlElement av;
            if(!a.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Bestehender Eintrag in "+label+" unerwartet entfernt: "+kv.Key);
            if(existingAllowedFields==null){
                if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Bestehender Eintrag in "+label+" unerwartet veraendert: "+kv.Key);
            }else{
                CompareEntityFields(kv.Value,av,existingAllowedFields,label+"["+kv.Key+"]");
            }
        }
        var added=new HashSet<string>(StringComparer.Ordinal);
        foreach(var kv in a){
            if(b.ContainsKey(kv.Key))continue;
            if(allowedNewIds!=null&&!allowedNewIds.Contains(kv.Key))throw new InvalidOperationException("Ungeplanter neuer Eintrag in "+label+": "+kv.Key);
            added.Add(kv.Key);
        }
        return added;
    }
    static string CanonicalSectionWithoutAllowedEntityMeta(XmlElement root,string sectionName,string itemTag,HashSet<string> allowedModifiedIds,string label){
        var secs=root.SelectNodes(sectionName).Cast<XmlElement>().ToArray();
        if(secs.Length>1)throw new InvalidOperationException("Mehrdeutige Sektion "+label+".");
        if(secs.Length==0)return "";
        var doc=new XmlDocument{XmlResolver=null,PreserveWhitespace=true};
        var clone=(XmlElement)doc.ImportNode(secs[0],true);
        foreach(XmlNode child in clone.ChildNodes){
            var el=child as XmlElement;
            if(el==null||el.Name!=itemTag)continue;
            string id=el.GetAttribute("id");
            if(allowedModifiedIds!=null&&allowedModifiedIds.Contains(id)){
                foreach(XmlNode meta in el.ChildNodes.Cast<XmlNode>().ToArray()){
                    var me=meta as XmlElement;
                    if(me!=null&&(me.Name=="ModifiedOn"||me.Name=="ModifiedBy"))el.RemoveChild(me);
                }
            }
        }
        return CanonicalXml(clone);
    }
    static void VerifyModifiedMetaOnlyEntities(XmlElement before,XmlElement after,string sectionName,string itemTag,HashSet<string> allowedModifiedIds,string label){
        if(CanonicalSection(before,sectionName)==""&&CanonicalSection(after,sectionName)=="")return;
        if((before[sectionName]==null)!=(after[sectionName]==null))
            throw new InvalidOperationException("Sektion "+label+" unerwartet hinzugefuegt oder entfernt.");
        var b=EntityElements(before,sectionName,itemTag,label);
        var a=EntityElements(after,sectionName,itemTag,label);
        if(b.Count!=a.Count)throw new InvalidOperationException("Anzahl in "+label+" unerwartet veraendert.");
        var metaOnly=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"};
        foreach(var kv in b){
            XmlElement av;
            if(!a.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Eintrag in "+label+" verloren: "+kv.Key);
            if(allowedModifiedIds!=null&&allowedModifiedIds.Contains(kv.Key))CompareEntityFields(kv.Value,av,metaOnly,itemTag+"["+kv.Key+"]");
            else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligter Eintrag in "+label+" veraendert: "+kv.Key);
        }
        // P1 (10.1-rc13): Also compare the entire section node (attributes, element order, extra nodes) with ONLY ModifiedOn/ModifiedBy stripped on planned IDs!
        if(CanonicalSectionWithoutAllowedEntityMeta(before,sectionName,itemTag,allowedModifiedIds,label)!=
           CanonicalSectionWithoutAllowedEntityMeta(after,sectionName,itemTag,allowedModifiedIds,label))
            throw new InvalidOperationException("Ungeplante Struktur- oder Attributaenderung in Sektion "+label+".");
    }
    static void VerifyAssignCategories(XmlElement before,XmlElement after,Dictionary<string,HashSet<string>> plannedAddedByRef){
        var b=ParseOnetoNByLeft(before,"ReferenceCategories");
        var a=ParseOnetoNByLeft(after,"ReferenceCategories");
        foreach(var kv in b){
            if(plannedAddedByRef.ContainsKey(kv.Key))continue;
            List<string> av;
            if(!a.TryGetValue(kv.Key,out av)||!kv.Value.SequenceEqual(av))throw new InvalidOperationException("Ungeplante Aenderung in ReferenceCategories fuer ID "+kv.Key);
        }
        foreach(var kv in a){
            if(plannedAddedByRef.ContainsKey(kv.Key))continue;
            if(!b.ContainsKey(kv.Key))throw new InvalidOperationException("Ungeplanter neuer Eintrag in ReferenceCategories fuer ID "+kv.Key);
        }
        foreach(var kv in plannedAddedByRef){
            var expected=new HashSet<string>(StringComparer.Ordinal);
            List<string> bv;
            if(b.TryGetValue(kv.Key,out bv))foreach(string c in bv)expected.Add(c);
            foreach(string c in kv.Value)expected.Add(c);
            List<string> av;
            if(!a.TryGetValue(kv.Key,out av))av=new List<string>();
            var actualSet=new HashSet<string>(av,StringComparer.Ordinal);
            if(av.Count!=actualSet.Count||!actualSet.SetEquals(expected))
                throw new InvalidOperationException("Kategoriezuordnung in ReferenceCategories weicht vom Planziel ab fuer ID "+kv.Key);
        }
    }
    static bool IsAutomaticKeyMode(XmlElement beforeRef,string updateTypeTag){
        if(beforeRef==null)return false;
        var node=beforeRef[updateTypeTag];
        if(node==null)return true;
        string v=(node.InnerText??"").Trim();
        return v=="0"||v=="Automatic";
    }
    static void AllowDerivedKeysIfAutomatic(XmlElement beforeRef,HashSet<string> tags){
        if(beforeRef==null||tags==null)return;
        if(IsAutomaticKeyMode(beforeRef,"ShortTitleUpdateType"))tags.Add("ShortTitle");
        if(IsAutomaticKeyMode(beforeRef,"CitationKeyUpdateType"))tags.Add("CitationKey");
    }
    // Citavi recalculates inherited sort dates and automatic short titles when
    // editing a parent. Do not admit other fields, manual titles or new links.
    static void AllowInheritedChanges(Project p,XmlElement before,XmlElement after,
        Dictionary<string,XmlElement> beforeRefs,Dictionary<string,XmlElement> afterRefs,
        HashSet<string> parents,Dictionary<string,HashSet<string>> allowed){
        if(parents.Count==0||p==null)return;
        var links=ParseChildToParentMap(before);
        var current=ParseChildToParentMap(after);
        foreach(var child in p.References){
            string id=child.Id.ToString(),pid,now;
            if(!links.TryGetValue(id,out pid)||!parents.Contains(pid)||!current.TryGetValue(id,out now)||now!=pid)continue;
            if(child.ParentReference==null||child.ParentReference.Id.ToString()!=pid||
               (child.ReferenceType!=ReferenceType.Contribution&&child.ReferenceType!=ReferenceType.ContributionInLegalCommentary))continue;
            XmlElement oldRef,newRef,oldParent,parent;
            if(!beforeRefs.TryGetValue(id,out oldRef)||!afterRefs.TryGetValue(id,out newRef)||
               !beforeRefs.TryGetValue(pid,out oldParent)||!afterRefs.TryGetValue(pid,out parent))continue;
            var fields=new List<string>();
            // Citavi 7.5 inherits sorting even with a retained Year. A commentary's explicit
            // Date takes precedence, including when it happens to equal the old parent's date.
            bool ownDate=child.ReferenceType==ReferenceType.ContributionInLegalCommentary&&
                         !String.IsNullOrWhiteSpace(ExportedScalar(oldRef,"Date"));
            string oldSort=ExportedScalar(oldRef,"DateForSorting"),newSort=ExportedScalar(newRef,"DateForSorting");
            if(!ownDate&&oldSort!=newSort&&oldSort==ExportedScalar(oldParent,"DateForSorting")&&
               newSort==ExportedScalar(parent,"DateForSorting"))
                fields.Add("DateForSorting");
            if(ExportedScalar(oldRef,"ShortTitle")!=ExportedScalar(newRef,"ShortTitle")&&
               IsAutomaticKeyMode(oldRef,"ShortTitleUpdateType")&&child.ShortTitleUpdateType==UpdateType.Automatic&&
               ExportedScalar(newRef,"ShortTitle")== (child.BuildAutoShortTitle()??""))
                fields.Add("ShortTitle");
            // A parent edit can touch only the child's timestamp. Never grant general metadata rights.
            HashSet<string> tags;
            if(!allowed.TryGetValue(id,out tags))allowed[id]=tags=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn"};
            tags.UnionWith(fields);
        }
    }
    static void AddEditableFieldXmlTags(HashSet<string> tags,string field,XmlElement beforeRef){
        if(field=="Title"){tags.Add("Title");AllowDerivedKeysIfAutomatic(beforeRef,tags);}
        else if(field=="Subtitle"){tags.Add("Subtitle");AllowDerivedKeysIfAutomatic(beforeRef,tags);}
        else if(field=="PlaceOfPublication"){tags.Add("PlaceOfPublication");}
        else if(field=="Year"){tags.Add("Year");tags.Add("DateForSorting");tags.Add("YearResolved");AllowDerivedKeysIfAutomatic(beforeRef,tags);}
        else if(field=="Date"){tags.Add("Date");tags.Add("DateForSorting");tags.Add("YearResolved");AllowDerivedKeysIfAutomatic(beforeRef,tags);}
        else if(field=="Edition"){tags.Add("Edition");tags.Add("EditionNumber");}
        else if(field=="SpecificField1"){tags.Add("SpecificField1");}
        else if(field=="CustomField2"){tags.Add("CustomField2");}
        else if(field=="PageRange"){tags.Add("PageRange");tags.Add("PageRangeNumber");tags.Add("PageRangeNumeralSystem");}
        else if(field=="Volume"){tags.Add("Volume");}
        else if(field=="Number"){tags.Add("Number");}
        else if(field=="OnlineAddress"){tags.Add("OnlineAddress");}
        else if(field=="CitationKey"){tags.Add("CitationKey");tags.Add("CitationKeyUpdateType");}
        else if(field=="ShortTitle"){tags.Add("ShortTitle");tags.Add("ShortTitleUpdateType");}
        else if(field=="TitleSupplement"){tags.Add("TitleSupplement");}
        else if(field=="Doi"){tags.Add("DOI");tags.Add("Doi");}
        else if(field=="Isbn"){tags.Add("ISBN");tags.Add("Isbn");}
        else if(field=="AccessDate"){tags.Add("AccessDate");}
        else throw new InvalidOperationException("Unbekanntes Planfeld im Diff-Abgleich: "+field);
    }
    static string ExportedScalar(XmlElement entity,string tag,string alias=null){
        var nodes=entity.SelectNodes(alias==null?tag:tag+"|"+alias);
        if(nodes.Count==0)return "";
        if(nodes.Count!=1||nodes[0].SelectSingleNode("*")!=null)
            throw new InvalidOperationException("Mehrdeutiges Skalarfeld im Export: "+tag);
        return nodes[0].InnerText;
    }
    // Citavi 7 exports the complete SDK PageRange as an escaped XML fragment. A text change keeps the numbering type of the old value.
    static string PlannedPageRange(XmlElement before,string text){
        string old=before==null?"":ExportedScalar(before,"PageRange");
        var range=old==""?(SwissAcademic.PageRange)"":SwissAcademic.PageRange.FromXml(old);
        return (range.Update(text).ToXml()??"").Replace("\r\n","\n");
    }
    static void VerifyExportedField(XmlElement reference,XmlElement before,XmlElement change,bool undo,XmlElement reply){
        string field=change.GetAttribute("field");
        string expected=CitaviMacro.ReadScalar(change[undo?"before":"value"]);
        if(field=="CitationKey"||field=="ShortTitle"){
            string mode=undo?change.GetAttribute("beforeUpdateType"):"Manual";
            string modeTag=field=="CitationKey"?"CitationKeyUpdateType":"ShortTitleUpdateType";
            string exportedMode=ExportedScalar(reference,modeTag);
            bool modeMatches=mode=="Manual"?(exportedMode=="1"||exportedMode=="Manual"):
                mode=="Automatic"&&(exportedMode=="0"||exportedMode=="Automatic"||reference[modeTag]==null);
            if(!modeMatches)throw new InvalidOperationException("Exportierter "+field+"-Modus weicht vom Planziel ab.");
            if(field=="CitationKey"&&undo&&mode=="Automatic"&&expected==""){
                // The SDK may regenerate an initially empty automatic key on undo.
                var resultChange=reply["change"];
                if(resultChange!=null&&resultChange.GetAttribute("automaticRecalculated")=="true"){
                    if(reply.SelectNodes("change").Count!=1||resultChange.GetAttribute("id")!=change.GetAttribute("id")||
                       resultChange.GetAttribute("field")!=field||resultChange.GetAttribute("verified")!="true"||
                       resultChange.GetAttribute("afterUpdateType")!=mode||resultChange.SelectNodes("actual").Count!=1)
                        throw new InvalidOperationException("Ruecklesen des neu berechneten Schluessels fehlt.");
                    expected=CitaviMacro.ReadScalar(resultChange["actual"]);
                }
            }
        }
        string alias=field=="Doi"?"DOI":field=="Isbn"?"ISBN":null;
        string actual=ExportedScalar(reference,field,alias);
        if(field=="PageRange"&&(actual!=""||expected!="")){
            expected=PlannedPageRange(before,expected);
            actual=actual.Replace("\r\n","\n");
        }
        if(!String.Equals(actual,expected,StringComparison.Ordinal))
            throw new InvalidOperationException("Exportierter Feldwert weicht vom Planziel ab: "+field+" / "+change.GetAttribute("id"));
    }
    static readonly string[] ImportScalarFields={"Title","Subtitle","TitleSupplement","Year","Date","Edition","PageRange","PageCount","PlaceOfPublication","Isbn","Doi","Volume","Number","Notes","OnlineAddress","AccessDate","Date2","LanguageCode"};
    static readonly HashSet<string> ImportAllowedReferenceTags=new HashSet<string>(StringComparer.Ordinal){
        "Title","Subtitle","TitleSupplement","Year","Date","Edition","PageRange","PageCount","PlaceOfPublication","Isbn","ISBN","Doi","DOI","Volume","Number","Notes","OnlineAddress","AccessDate","Date2","LanguageCode",
        "ReferenceType","CreatedBy","CreatedOn","ModifiedBy","ModifiedOn","StaticIDs",
        "AbstractComplexity","AbstractSourceTextFormat","EvaluationComplexity","EvaluationSourceTextFormat","TableOfContentsComplexity","TableOfContentsSourceTextFormat",
        "HasLabel1","HasLabel2","Rating","CitationKeyUpdateType","ShortTitleUpdateType","ShortTitle","CitationKey",
        "DateForSorting","YearResolved","EditionNumber","PageRangeNumber","PageRangeNumeralSystem","PageCountNumber"
    };
    static readonly HashSet<string> ImportAllowedNewPersonTags=new HashSet<string>(StringComparer.Ordinal){"CreatedBy","CreatedOn","ModifiedBy","ModifiedOn","FirstName","LastName","Protected","Sex","SortFullName","UniqueFullName"};
    static readonly HashSet<string> ImportAllowedNewPublisherTags=new HashSet<string>(StringComparer.Ordinal){"CreatedBy","CreatedOn","ModifiedBy","ModifiedOn","Name","Protected","SortFullName","UniqueFullName"};
    static readonly HashSet<string> ImportAllowedNewPeriodicalTags=new HashSet<string>(StringComparer.Ordinal){"CreatedBy","CreatedOn","ModifiedBy","ModifiedOn","Name","Pagination","Protected","SortFullName","UniqueFullName"};
    static readonly HashSet<string> ImportAllowedNewSeriesTitleTags=new HashSet<string>(StringComparer.Ordinal){"CreatedBy","CreatedOn","ModifiedBy","ModifiedOn","Name","Protected","SortFullName","UniqueFullName"};
    static void VerifyOnlyAllowedChildTags(XmlElement entity,HashSet<string> allowed,string extraTag1,string extraTag2,string label,string extraTag3=null){
        foreach(XmlElement ch in entity.SelectNodes("*")){
            string n=ch.Name;
            if(!allowed.Contains(n)&&n!=extraTag1&&n!=extraTag2&&n!=extraTag3)
                throw new InvalidOperationException("Ungeplantes Feld im Import-Nachherstand fuer "+label+": "+n);
        }
    }
    static string NormalizeImportName(string s){return (s??"").Normalize().Trim();}
    static string NormalizeImportIsbn(string s){return new string((s??"").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();}
    static void VerifyImportedReference(Project p,XmlElement record,XmlElement beforeSnapshot,XmlElement afterSnapshot,XmlElement exportedRef,string newRefId,HashSet<string> createdPersons,HashSet<string> createdPublishers,HashSet<string> createdPeriodicals,bool allowLegacyEmptyAutoCitationKey=false,HashSet<string> createdSeriesTitles=null){
        if(record==null||exportedRef==null)throw new InvalidOperationException("Import-Datensatz oder exportierter neuer Titel fehlt.");
        string expectedType=record.GetAttribute("type");
        if(ExportedScalar(exportedRef,"ReferenceType")!=expectedType)
            throw new InvalidOperationException("Exportierter Dokumenttyp des neuen Titels weicht vom Importplan ab.");
        VerifyOnlyAllowedChildTags(exportedRef,ImportAllowedReferenceTags,record["periodical"]!=null?"PeriodicalID":null,record["parent"]!=null?"ParentReferenceID":null,"Reference["+newRefId+"]",record["series"]!=null?"SeriesTitleID":null);
        foreach(string flag in new[]{"HasLabel1","HasLabel2"}){
            string v=ExportedScalar(exportedRef,flag);
            if(v!=""&&v!="false")throw new InvalidOperationException("Ungeplantes Kennzeichen am neuen Titel im Import-Nachherstand: "+flag);
        }
        string rating=ExportedScalar(exportedRef,"Rating");
        if(rating!=""&&rating!="0")throw new InvalidOperationException("Ungeplante Bewertung am neuen Titel im Import-Nachherstand.");
        foreach(string zeroTag in new[]{"AbstractComplexity","AbstractSourceTextFormat","EvaluationComplexity","EvaluationSourceTextFormat","TableOfContentsComplexity","TableOfContentsSourceTextFormat"}){
            string v=ExportedScalar(exportedRef,zeroTag);
            if(v!=""&&v!="0")throw new InvalidOperationException("Ungeplanter Textmetawert am neuen Titel im Import-Nachherstand: "+zeroTag);
        }
        foreach(string ut in new[]{"CitationKeyUpdateType","ShortTitleUpdateType"}){
            string v=ExportedScalar(exportedRef,ut);
            if(v!=""&&v!="0"&&v!="Automatic")throw new InvalidOperationException("Ungeplanter Schluesselmodus am neuen Titel im Import-Nachherstand: "+ut);
        }
        if(p!=null){
            var liveRef=p.References.FirstOrDefault(x=>x.Id.ToString()==newRefId);
            if(liveRef==null)throw new InvalidOperationException("Neu erzeugter Importtitel fehlt im Projekt: "+newRefId);
            string actualShortTitle=ExportedScalar(exportedRef,"ShortTitle");
            string expectedShortTitle=liveRef.BuildAutoShortTitle()??"";
            string liveTitle=liveRef.Title??"";
            if(!String.Equals(actualShortTitle,expectedShortTitle,StringComparison.Ordinal)&&!String.Equals(actualShortTitle,liveTitle,StringComparison.Ordinal))
                throw new InvalidOperationException("Exportierter Kurztitel (ShortTitle) des neuen Titels weicht vom automatischen Sollwert ab.");
            string actualCitKey=ExportedScalar(exportedRef,"CitationKey");
            if(!String.Equals(actualCitKey,liveRef.CitationKey??"",StringComparison.Ordinal))
                throw new InvalidOperationException("Exportierter Zitationsschluessel (CitationKey) des neuen Titels weicht vom Projektstand ab.");
            bool ckEnabled=p.Engine!=null&&p.Engine.Settings!=null&&p.Engine.Settings.BibTeXCitationKey!=null&&p.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled;
            if(!ckEnabled){
                if(!String.IsNullOrEmpty(actualCitKey))
                    throw new InvalidOperationException("Ungeplanter Zitationsschluessel (CitationKey) bei deaktivierter Schluesselerzeugung.");
            }else if(!(allowLegacyEmptyAutoCitationKey&&String.IsNullOrEmpty(actualCitKey))){
                string expectedAutoKey=p.CitationKeyAssistant==null?"":(p.CitationKeyAssistant.GenerateKey(liveRef)??"");
                if(!String.Equals(actualCitKey,expectedAutoKey,StringComparison.Ordinal))
                    throw new InvalidOperationException("Exportierter Zitationsschluessel (CitationKey) des neuen Titels weicht vom automatischen Sollwert ab.");
            }
        }
        var plannedFields=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(XmlElement field in record.SelectNodes("field")){
            string name=field.GetAttribute("name");
            if(!ImportScalarFields.Contains(name)||plannedFields.ContainsKey(name))
                throw new InvalidOperationException("Unerlaubtes oder doppeltes Importfeld im Diff-Abgleich: "+name);
            plannedFields[name]=field.InnerText;
        }
        foreach(string name in ImportScalarFields){
            string expected;
            if(!plannedFields.TryGetValue(name,out expected))expected="";
            string alias=name=="Doi"?"DOI":name=="Isbn"?"ISBN":null;
            string actual=ExportedScalar(exportedRef,name,alias);
            bool ok;
            if(name=="PageRange"&&(actual!=""||expected!="")){
                string normExpected=(((SwissAcademic.PageRange)expected).ToXml()??"").Replace("\r\n","\n");
                ok=String.Equals(actual.Replace("\r\n","\n"),normExpected,StringComparison.Ordinal);
            }else if(name=="PageCount"&&(actual!=""||expected!="")){
                string normExpected=(((SwissAcademic.PageCount)expected).ToXml()??"").Replace("\r\n","\n");
                ok=String.Equals(actual.Replace("\r\n","\n"),normExpected,StringComparison.Ordinal);
            }else if(name=="Isbn"){
                ok=String.Equals(NormalizeImportIsbn(actual),NormalizeImportIsbn(expected),StringComparison.Ordinal);
            }else{
                ok=String.Equals(actual,expected,StringComparison.Ordinal);
            }
            if(!ok)throw new InvalidOperationException("Exportierter Import-Feldwert weicht vom Planziel ab: "+name);
        }
        var bPersons=EntityElements(beforeSnapshot,"Persons","Person","Persons");
        var aPersons=EntityElements(afterSnapshot,"Persons","Person","Persons");
        var linkedPersonIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var role in new[]{new[]{"author","ReferenceAuthors"},new[]{"editor","ReferenceEditors"}}){
            var planned=record.SelectNodes(role[0]).Cast<XmlElement>().ToArray();
            var map=ParseOnetoNByLeft(afterSnapshot,role[1]);
            List<string> actualIds;
            if(!map.TryGetValue(newRefId,out actualIds))actualIds=new List<string>();
            if(actualIds.Count!=planned.Length)
                throw new InvalidOperationException("Exportierte Personenliste weicht vom Importplan ab: "+role[1]);
            for(int i=0;i<planned.Length;i++){
                string wantLast=NormalizeImportName(planned[i].GetAttribute("last"));
                string wantFirst=NormalizeImportName(planned[i].GetAttribute("first"));
                XmlElement pEl;
                if(!aPersons.TryGetValue(actualIds[i],out pEl)||
                   NormalizeImportName(ExportedScalar(pEl,"LastName"))!=wantLast||
                   NormalizeImportName(ExportedScalar(pEl,"FirstName"))!=wantFirst)
                    throw new InvalidOperationException("Exportierte Person weicht vom Importplan ab: "+role[1]);
                var samePersonsAfter=aPersons.Where(kv=>NormalizeImportName(ExportedScalar(kv.Value,"LastName"))==wantLast&&NormalizeImportName(ExportedScalar(kv.Value,"FirstName"))==wantFirst).ToArray();
                if(samePersonsAfter.Length!=1||samePersonsAfter[0].Key!=actualIds[i])
                    throw new InvalidOperationException("Mehrdeutige Person im Import-Nachherstand: "+wantLast+", "+wantFirst);
                if(!bPersons.ContainsKey(actualIds[i])&&bPersons.Values.Any(el=>String.Equals(NormalizeImportName(ExportedScalar(el,"LastName")),wantLast,StringComparison.OrdinalIgnoreCase)&&String.Equals(NormalizeImportName(ExportedScalar(el,"FirstName")),wantFirst,StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Person existiert bereits in abweichender Schreibweise im Import-Vorherstand: "+wantLast+", "+wantFirst);
                linkedPersonIds.Add(actualIds[i]);
            }
        }
        if(createdPersons!=null){
            foreach(string pid in createdPersons){
                if(bPersons.ContainsKey(pid))throw new InvalidOperationException("Journalisierte neue Person existierte bereits im Vorherstand: "+pid);
                if(!linkedPersonIds.Contains(pid))throw new InvalidOperationException("Neu erzeugte Person ist nicht am Importtitel verknuepft: "+pid);
                XmlElement pEl;
                if(!aPersons.TryGetValue(pid,out pEl))throw new InvalidOperationException("Neu erzeugte Person fehlt im Nachherstand: "+pid);
                VerifyOnlyAllowedChildTags(pEl,ImportAllowedNewPersonTags,null,null,"Person["+pid+"]");
                string pProt=ExportedScalar(pEl,"Protected");
                if(pProt!=""&&pProt!="false")throw new InvalidOperationException("Ungeplanter Schreibschutz (Protected) an neu angelegter Person: "+pid);
                string expectedSex=((int)PersonTextParser.GetSexFromFirstName(ExportedScalar(pEl,"FirstName"))).ToString(System.Globalization.CultureInfo.InvariantCulture);
                string actualSex=ExportedScalar(pEl,"Sex");
                if(actualSex!=expectedSex&&(actualSex!=""||expectedSex!="0"))
                    throw new InvalidOperationException("Exportiertes Geschlecht (Sex) weicht vom Standardwert der neuen Person ab: "+pid);
            }
        }
        var pubPlan=record["publisher"];
        var pubMap=ParseOnetoNByLeft(afterSnapshot,"ReferencePublishers");
        List<string> actualPubIds;
        if(!pubMap.TryGetValue(newRefId,out actualPubIds))actualPubIds=new List<string>();
        if(pubPlan==null){
            if(actualPubIds.Count!=0)throw new InvalidOperationException("Ungeplanter Verlag am neuen Titel im Import-Nachherstand.");
            if(createdPublishers!=null&&createdPublishers.Count!=0)throw new InvalidOperationException("Ungeplanter neu erzeugter Verlag im Importjournal.");
        }else{
            var bPubs=EntityElements(beforeSnapshot,"Publishers","Publisher","Publishers");
            var aPubs=EntityElements(afterSnapshot,"Publishers","Publisher","Publishers");
            string wantPubName=NormalizeImportName(pubPlan.InnerText);
            XmlElement pubEl;
            if(actualPubIds.Count!=1||!aPubs.TryGetValue(actualPubIds[0],out pubEl)||
               NormalizeImportName(ExportedScalar(pubEl,"Name"))!=wantPubName)
                throw new InvalidOperationException("Exportierter Verlag weicht vom Importplan ab.");
            var samePubsAfter=aPubs.Where(kv=>NormalizeImportName(ExportedScalar(kv.Value,"Name"))==wantPubName).ToArray();
            if(samePubsAfter.Length!=1||samePubsAfter[0].Key!=actualPubIds[0])
                throw new InvalidOperationException("Mehrdeutiger Verlag im Import-Nachherstand: "+wantPubName);
            if(!bPubs.ContainsKey(actualPubIds[0])&&bPubs.Values.Any(el=>String.Equals(NormalizeImportName(ExportedScalar(el,"Name")),wantPubName,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Verlag existiert bereits in abweichender Schreibweise im Import-Vorherstand: "+wantPubName);
            if(createdPublishers!=null){
                foreach(string pubId in createdPublishers){
                    if(bPubs.ContainsKey(pubId))throw new InvalidOperationException("Journalisierter neuer Verlag existierte bereits im Vorherstand: "+pubId);
                    if(pubId!=actualPubIds[0])throw new InvalidOperationException("Neu erzeugter Verlag ist nicht am Importtitel verknuepft: "+pubId);
                }
                if(createdPublishers.Contains(actualPubIds[0])){
                    VerifyOnlyAllowedChildTags(pubEl,ImportAllowedNewPublisherTags,null,null,"Publisher["+actualPubIds[0]+"]");
                    string pubProt=ExportedScalar(pubEl,"Protected");
                    if(pubProt!=""&&pubProt!="false")throw new InvalidOperationException("Ungeplanter Schreibschutz (Protected) an neu angelegtem Verlag: "+actualPubIds[0]);
                }
            }
        }
        var perPlan=record["periodical"];
        string actualPerId=ExportedScalar(exportedRef,"PeriodicalID");
        if(perPlan==null){
            if(!String.IsNullOrEmpty(actualPerId))throw new InvalidOperationException("Ungeplante Zeitschrift am neuen Titel im Import-Nachherstand.");
            if(createdPeriodicals!=null&&createdPeriodicals.Count!=0)throw new InvalidOperationException("Ungeplante neu erzeugte Zeitschrift im Importjournal.");
        }else{
            var bPers=EntityElements(beforeSnapshot,"Periodicals","Periodical","Periodicals");
            var aPers=EntityElements(afterSnapshot,"Periodicals","Periodical","Periodicals");
            string wantPerName=NormalizeImportName(perPlan.InnerText);
            XmlElement perEl;
            if(String.IsNullOrEmpty(actualPerId)||!aPers.TryGetValue(actualPerId,out perEl)||
               NormalizeImportName(ExportedScalar(perEl,"Name"))!=wantPerName)
                throw new InvalidOperationException("Exportierte Zeitschrift weicht vom Importplan ab.");
            var sameNameAfter=aPers.Where(kv=>NormalizeImportName(ExportedScalar(kv.Value,"Name"))==wantPerName).ToArray();
            if(perPlan.HasAttribute("issn")){
                string wantIssn=NormalizeImportName(perPlan.GetAttribute("issn"));
                if(NormalizeImportName(ExportedScalar(perEl,"ISSN","Issn"))!=wantIssn)
                    throw new InvalidOperationException("Exportierte Zeitschriften-ISSN weicht vom Importplan ab.");
                var sameNameAndIssnAfter=sameNameAfter.Where(kv=>NormalizeImportName(ExportedScalar(kv.Value,"ISSN","Issn"))==wantIssn).ToArray();
                if(sameNameAndIssnAfter.Length!=1||sameNameAndIssnAfter[0].Key!=actualPerId)
                    throw new InvalidOperationException("Mehrdeutige Zeitschrift mit gleicher ISSN im Import-Nachherstand: "+wantPerName);
            }else{
                if(sameNameAfter.Length!=1||sameNameAfter[0].Key!=actualPerId)
                    throw new InvalidOperationException("Mehrdeutige Zeitschrift ohne ISSN im Import-Nachherstand: "+wantPerName);
            }
            if(!bPers.ContainsKey(actualPerId)&&bPers.Values.Any(el=>String.Equals(NormalizeImportName(ExportedScalar(el,"Name")),wantPerName,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Gleichnamige Zeitschrift existierte bereits im Import-Vorherstand; erst klaeren: "+wantPerName);
            if(createdPeriodicals!=null){
                foreach(string perId in createdPeriodicals){
                    if(bPers.ContainsKey(perId))throw new InvalidOperationException("Journalisierte neue Zeitschrift existierte bereits im Vorherstand: "+perId);
                    if(perId!=actualPerId)throw new InvalidOperationException("Neu erzeugte Zeitschrift ist nicht am Importtitel verknuepft: "+perId);
                }
                if(createdPeriodicals.Contains(actualPerId)){
                    VerifyOnlyAllowedChildTags(perEl,ImportAllowedNewPeriodicalTags,perPlan.HasAttribute("issn")?"ISSN":null,perPlan.HasAttribute("issn")?"Issn":null,"Periodical["+actualPerId+"]");
                    if(!perPlan.HasAttribute("issn")&&!String.IsNullOrEmpty(ExportedScalar(perEl,"ISSN","Issn")))
                        throw new InvalidOperationException("Ungeplante Zeitschriften-ISSN an neu angelegter Zeitschrift.");
                    string perProt=ExportedScalar(perEl,"Protected");
                    if(perProt!=""&&perProt!="false")throw new InvalidOperationException("Ungeplanter Schreibschutz (Protected) an neu angelegter Zeitschrift: "+actualPerId);
                    string perPag=ExportedScalar(perEl,"Pagination");
                    if(perPag!=""&&perPag!="0")throw new InvalidOperationException("Ungeplante Paginierung (Pagination) an neu angelegter Zeitschrift: "+actualPerId);
                }
            }
        }
        var serPlan=record["series"];
        string actualSerId=ExportedScalar(exportedRef,"SeriesTitleID");
        if(serPlan==null){
            if(!String.IsNullOrEmpty(actualSerId))throw new InvalidOperationException("Ungeplante Schriftenreihe am neuen Titel im Import-Nachherstand.");
            if(createdSeriesTitles!=null&&createdSeriesTitles.Count!=0)throw new InvalidOperationException("Ungeplante neu erzeugte Schriftenreihe im Importjournal.");
        }else{
            var bSers=EntityElements(beforeSnapshot,"SeriesTitles","SeriesTitle","SeriesTitles");
            var aSers=EntityElements(afterSnapshot,"SeriesTitles","SeriesTitle","SeriesTitles");
            string wantSerName=NormalizeImportName(serPlan.InnerText);
            XmlElement serEl;
            if(String.IsNullOrEmpty(actualSerId)||!aSers.TryGetValue(actualSerId,out serEl)||
               NormalizeImportName(ExportedScalar(serEl,"Name"))!=wantSerName)
                throw new InvalidOperationException("Exportierte Schriftenreihe weicht vom Importplan ab.");
            var sameSerAfter=aSers.Where(kv=>NormalizeImportName(ExportedScalar(kv.Value,"Name"))==wantSerName).ToArray();
            if(sameSerAfter.Length!=1||sameSerAfter[0].Key!=actualSerId)
                throw new InvalidOperationException("Mehrdeutige Schriftenreihe im Import-Nachherstand: "+wantSerName);
            if(!bSers.ContainsKey(actualSerId)&&bSers.Values.Any(el=>String.Equals(NormalizeImportName(ExportedScalar(el,"Name")),wantSerName,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Schriftenreihe existierte bereits in abweichender Schreibweise im Import-Vorherstand: "+wantSerName);
            if(createdSeriesTitles!=null){
                foreach(string serId in createdSeriesTitles){
                    if(bSers.ContainsKey(serId))throw new InvalidOperationException("Journalisierte neue Schriftenreihe existierte bereits im Vorherstand: "+serId);
                    if(serId!=actualSerId)throw new InvalidOperationException("Neu erzeugte Schriftenreihe ist nicht am Importtitel verknuepft: "+serId);
                }
                if(createdSeriesTitles.Contains(actualSerId)){
                    VerifyOnlyAllowedChildTags(serEl,ImportAllowedNewSeriesTitleTags,null,null,"SeriesTitle["+actualSerId+"]");
                    string serProt=ExportedScalar(serEl,"Protected");
                    if(serProt!=""&&serProt!="false")throw new InvalidOperationException("Ungeplanter Schreibschutz (Protected) an neu angelegter Schriftenreihe: "+actualSerId);
                }
            }
        }
        string exportedParentId=ExportedScalar(exportedRef,"ParentReferenceID");
        string plannedParentId=record["parent"]==null?"":record["parent"].GetAttribute("id");
        if(exportedParentId!=""&&exportedParentId!=plannedParentId)
            throw new InvalidOperationException("Exportierte ParentReferenceID des neuen Titels weicht vom Importplan ab.");
    }
    static string Journal(string runtimeRoot,XmlElement proposal,string suffix,string currentToken){
        string root=CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root");
        string token=proposal.GetAttribute("originalSessionToken");if(token=="")token=currentToken;string id=proposal.GetAttribute("undoRequestId");Guid t,g;
        if(!Guid.TryParseExact(token,"N",out t)||!Guid.TryParseExact(id,"N",out g))throw new InvalidOperationException("Ursprungssitzung/Journal-ID ungueltig.");return CloudAttachmentUpload.LocalPath(Path.Combine(root,token,id+suffix),"source journal");
    }
    static string ExpectedSourceJournalPath(string runtimeRoot,XmlElement command){
        string op=command.GetAttribute("operation");
        if(op!="undo"&&op!="undo-persons"&&op!="undo-relations"&&op!="undo-knowledge"&&op!="undo-organize"&&op!="undo-composite")throw new InvalidOperationException("Ursprungsjournal nur fuer undo/undo-persons/undo-relations/undo-knowledge/undo-organize/undo-composite.");
        string root=CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root");
        string originalToken=command.GetAttribute("originalSessionToken"),undoId=command.GetAttribute("undoRequestId");Guid t,g;
        if(!Guid.TryParseExact(originalToken,"N",out t)||!Guid.TryParseExact(undoId,"N",out g))throw new InvalidOperationException("Ursprungssitzung/Journal-ID ungueltig.");
        string suffix=JournalSuffix(op);
        return CloudAttachmentUpload.LocalPath(Path.Combine(root,originalToken,undoId+suffix),"source journal");
    }
    public static XmlDocument Prepare(Project p,XmlElement proposal,string projectPath,string runtimeRoot,string token,XmlDocument snapshot,string preparationRequestId=null,CloudWriteSafety safety=null){
        if(proposal==null||proposal.Name!="proposal"||!Operations.Contains(proposal.GetAttribute("operation")))throw new InvalidOperationException("Planoperation nicht freigegeben.");
        string op=proposal.GetAttribute("operation");ReferenceIds(snapshot.DocumentElement);
        var d=Doc("<writePlan schema='1'><before/><command/></writePlan>");var root=d.DocumentElement;var c=root["command"];
        foreach(var a in new[]{new[]{"version",Version},new[]{"id",Guid.NewGuid().ToString("N")},new[]{"projectKey",p.Key},new[]{"projectPath",projectPath},new[]{"projectName",p.Name??""},new[]{"createdUtc",UtcNow().ToString("o")}})root.SetAttribute(a[0],a[1]);
        root["before"].AppendChild(CopyElement(d,snapshot.DocumentElement));c.SetAttribute("operation",op);c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));
        foreach(XmlElement child in proposal.SelectNodes("*"))c.AppendChild(CopyElement(d,child));
        if(op=="apply-batch"){
            foreach(XmlElement change in c.SelectNodes("change")){
                var reference=p.References.FirstOrDefault(x=>x.Id.ToString()==change.GetAttribute("id"));if(reference==null)throw new InvalidOperationException("Geplanter Titel fehlt.");
                string field=change.GetAttribute("field");if(!CitaviMacro.IsEditable(field))throw new InvalidOperationException("Planfeld nicht freigegeben.");
                if(change.SelectNodes("value").Count!=1||change["value"].SelectNodes("*").Count!=0||change["value"].HasAttribute("encoding"))throw new InvalidOperationException("Neuer Feldwert fehlt oder ist mehrdeutig.");CitaviMacro.ValidateFieldValue(field,change["value"].InnerText);
                foreach(XmlNode old in change.SelectNodes("expected").Cast<XmlNode>().ToArray())change.RemoveChild(old);
                var expected=d.CreateElement("expected");CitaviMacro.WriteScalar(expected,CitaviMacro.Read(reference,field));change.PrependChild(expected);
                if(field=="CitationKey")change.SetAttribute("expectedUpdateType",reference.CitationKeyUpdateType.ToString());
                else if(field=="ShortTitle")change.SetAttribute("expectedUpdateType",reference.ShortTitleUpdateType.ToString());
            }
        }else if(new[]{"create-person","rename-person","replace-reference-persons","merge-persons"}.Contains(op)){
            if(c.SelectNodes("people").Count!=1)throw new InvalidOperationException("Genau eine Personen-Spezifikation erwartet.");var spec=c["people"];if(spec.GetAttribute("operation")!=op)throw new InvalidOperationException("Personenoperation abweichend.");
            var personPlan=CitaviPeople.Prepare(p,spec,projectPath);c.RemoveAll();c.SetAttribute("operation",op);c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));c.SetAttribute("planSha256",CitaviPeople.Hash(personPlan.DocumentElement));c.AppendChild(CopyElement(d,personPlan.DocumentElement));
        }else if(new[]{"set-publishers","edit-periodicals","create-periodical","set-person-sex","merge-periodicals","set-reference-periodical","set-reference-series","change-reference-type","set-parent-reference","convert-commentary"}.Contains(op)){
            if(c.SelectNodes("relations").Count!=1)throw new InvalidOperationException("Genau eine Relations-Spezifikation erwartet.");var spec=c["relations"];if(spec.GetAttribute("operation")!=op)throw new InvalidOperationException("Relationsoperation abweichend.");
            var relationPlan=CitaviRelations.Prepare(p,spec,projectPath,MaxAffectedReferences());c.RemoveAll();c.SetAttribute("operation",op);c.SetAttribute("requestId",Guid.NewGuid().ToString("N"));c.SetAttribute("planSha256",CitaviRelations.Hash(relationPlan.DocumentElement));c.AppendChild(CopyElement(d,relationPlan.DocumentElement));
        }else if(op=="create-knowledge-item"||op=="update-knowledge-item"||op=="add-pdf-highlight"){
            CitaviKnowledgePdf.ValidatePlanCommand(p,c,MaxAffectedReferences(),true);
        }else if(op=="reorder-categories"||op=="reorder-organizer"||op=="add-subheading"||op=="set-citation-style"||op=="assign-groups"||op=="assign-keywords"||op=="assign-categories-batch"||op=="create-categories"||op=="add-reference-link"||op=="add-task"||op=="update-task"||op=="add-saved-search"){
            CitaviOrganizeStyle.ValidatePlanCommand(p,c,MaxCategoryActions(),MaxAffectedReferences(),true);
            // P1-2 (10.1-rc5): Fail closed already in Prepare if before-snapshot lacks complete :position data when organizer order is governed!
            if(op=="add-subheading"){
                var subEl=c["subheading"];
                string subCatId=subEl==null?"":subEl.GetAttribute("categoryId");
                string subPos=subEl==null?"":(subEl.GetAttribute("position")??"end").Trim();
                string subAfterId=subEl==null?"":(subEl.GetAttribute("afterId")??"").Trim();
                var snapCats=EntityElements(snapshot.DocumentElement,"Categories","Category","Categories");
                string beforeAutoRaw=snapCats.ContainsKey(subCatId)?ExportedScalar(snapCats[subCatId],"KnowledgeItemAutoSort"):"";
                bool beforeAuto=String.Equals(beforeAutoRaw,"true",StringComparison.OrdinalIgnoreCase)||beforeAutoRaw=="1";
                if(!beforeAuto||subPos=="first"||!String.IsNullOrEmpty(subAfterId)){
                    bool bAllPos;
                    ReadStrictOrganizerPositions(snapshot.DocumentElement,subCatId,out bAllPos);
                    if(!bAllPos)throw new InvalidOperationException("Vorher-Snapshot enthaelt unvollstaendige Organizer-Positionsdaten fuer add-subheading in Kategorie "+subCatId+".");
                }
            }else if(op=="reorder-organizer"){
                var roEl=c["reorderOrganizer"];
                string roCatId=roEl==null?"":roEl.GetAttribute("categoryId");
                bool targetAuto=roEl!=null&&String.Equals(roEl.GetAttribute("targetAutoSort"),"true",StringComparison.OrdinalIgnoreCase);
                if(!targetAuto){
                    bool bAllPos;
                    ReadStrictOrganizerPositions(snapshot.DocumentElement,roCatId,out bAllPos);
                    if(!bAllPos)throw new InvalidOperationException("Vorher-Snapshot enthaelt unvollstaendige Organizer-Positionsdaten fuer reorder-organizer in Kategorie "+roCatId+".");
                }
            }
        }else if(op=="composite-plan"){
            var steps=c.SelectNodes("step").Cast<XmlElement>().ToArray();
            if(steps.Length<1||steps.Length>15)throw new InvalidOperationException("composite-plan erfordert 1 bis 15 Schritte.");
            foreach(var step in steps){
                string sOp=step.GetAttribute("operation");
                if(!CompositeAllowedOps.Contains(sOp))throw new InvalidOperationException("Schrittoperation in composite-plan nicht freigegeben: "+sOp);
                step.SetAttribute("requestId",Guid.NewGuid().ToString("N"));
                if(sOp=="apply-batch"){
                    foreach(XmlElement change in step.SelectNodes("change")){
                        var reference=p.References.FirstOrDefault(x=>x.Id.ToString()==change.GetAttribute("id"));if(reference==null)throw new InvalidOperationException("Geplanter Titel fehlt.");
                        string field=change.GetAttribute("field");if(!CitaviMacro.IsEditable(field))throw new InvalidOperationException("Planfeld nicht freigegeben.");
                        if(change.SelectNodes("value").Count!=1||change["value"].SelectNodes("*").Count!=0||change["value"].HasAttribute("encoding"))throw new InvalidOperationException("Neuer Feldwert fehlt oder ist mehrdeutig.");CitaviMacro.ValidateFieldValue(field,change["value"].InnerText);
                        foreach(XmlNode old in change.SelectNodes("expected").Cast<XmlNode>().ToArray())change.RemoveChild(old);
                        var expected=d.CreateElement("expected");CitaviMacro.WriteScalar(expected,CitaviMacro.Read(reference,field));if(expected.InnerText.Length==0)expected.IsEmpty=true;change.PrependChild(expected);
                        if(field=="CitationKey")change.SetAttribute("expectedUpdateType",reference.CitationKeyUpdateType.ToString());
                else if(field=="ShortTitle")change.SetAttribute("expectedUpdateType",reference.ShortTitleUpdateType.ToString());
                    }
                }else if(new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(sOp)){
                    if(step.SelectNodes("people").Count!=1)throw new InvalidOperationException("Genau eine Personen-Spezifikation im Composite-Schritt erwartet.");var spec=step["people"];if(spec.GetAttribute("operation")!=sOp)throw new InvalidOperationException("Personenoperation im Composite-Schritt abweichend.");
                    var personPlan=CitaviPeople.Prepare(p,spec,projectPath);
                    if(personPlan.DocumentElement.SelectNodes("before/state/references/reference").Count>MaxAffectedReferences())throw new InvalidOperationException("Personen-Schritt ueberschreitet MaxAffectedReferences.");
                }else if((CitaviRelations.IsCatalogue(sOp)||new[]{"set-reference-periodical","set-reference-series","change-reference-type"}.Contains(sOp))){
                    if(step.SelectNodes("relations").Count!=1)throw new InvalidOperationException("Genau eine Relations-Spezifikation im Composite-Schritt erwartet.");var spec=step["relations"];if(spec.GetAttribute("operation")!=sOp)throw new InvalidOperationException("Relationsoperation im Composite-Schritt abweichend.");
                    if(step.SelectNodes("*").Count!=1)throw new InvalidOperationException("Nur eine Relations-Spezifikation pro Schritt erlaubt.");
                    if(sOp=="set-reference-periodical"&&spec.HasAttribute("periodicalFromStep")){
                        int index=CreationIndex(spec,steps,Array.IndexOf(steps,step));
                        var r=p.References.Single(x=>x.Id.ToString()==spec.GetAttribute("referenceId"));
                        if(r.Periodical!=null&&r.Periodical.Protected)throw new InvalidOperationException("Bisherige Zeitschrift ist geschützt.");
                        var link=d.CreateElement("periodicalSource");
                        link.SetAttribute("creation",steps[index].GetAttribute("requestId"));
                        link.SetAttribute("previous",r.Periodical==null?"":r.Periodical.Id.ToString());
                        step.AppendChild(link);
                        continue;
                    }
                    var preparedRelation=CitaviRelations.Prepare(p,spec,projectPath,MaxAffectedReferences());
                    if(CitaviRelations.IsCatalogue(sOp)){
                        var preview=d.CreateElement("cataloguePreview");
                        preview.AppendChild(CopyElement(d,preparedRelation.DocumentElement));
                        step.AppendChild(preview);
                        foreach(XmlElement row in preview.SelectNodes("relationPlan/after/state/entry[@Name]"))
                            if(steps.Take(Array.IndexOf(steps,step)).Any(x=>x.SelectNodes("cataloguePreview/relationPlan/after/state/entry[@Name]").Cast<XmlElement>()
                               .Any(other=>String.Equals(row.GetAttribute("Name").Normalize(),other.GetAttribute("Name").Normalize(),StringComparison.OrdinalIgnoreCase))))
                                throw new InvalidOperationException("Doppelter Zeitschriftenname im Sammelplan.");
                    }
                    if(sOp=="change-reference-type"){
                        if(step.SelectNodes("*").Count!=1)throw new InvalidOperationException("Nur eine Relations-Spezifikation fuer den Typwechsel erlaubt.");
                        var preview=d.CreateElement("typePreview");
                        foreach(XmlElement item in preparedRelation.DocumentElement.SelectNodes("typeChange"))preview.AppendChild(CopyElement(d,item));
                        step.AppendChild(preview);
                    }
                }else if(sOp=="import-record"){
                    if(step.SelectNodes("record").Count!=1)throw new InvalidOperationException("Genau ein Importdatensatz im Composite-Schritt erwartet.");
                    if(step.SelectNodes("record/file").Count>0)throw new InvalidOperationException("PDF-Upload ist in composite-plan nicht erlaubt; nur Metadaten-Importe.");
                    if(!String.IsNullOrEmpty(step["record"].GetAttribute("existingId")))throw new InvalidOperationException("existingId ist in composite-plan import-record nicht erlaubt; nur neue Metadaten-Titel.");
                    CitaviPdfImport.ValidateBeforeMutation(p,step,null,runtimeRoot,projectPath);
                }else if(new[]{"create-categories","assign-categories-batch","assign-groups","assign-keywords"}.Contains(sOp)){
                    CitaviOrganizeStyle.ValidatePlanCommand(p,step,MaxCategoryActions(),MaxAffectedReferences(),true);
                }
            }
            CitaviRelations.RejectHiddenFieldSteps(p,steps);
        }else if(op=="undo"||op=="undo-persons"||op=="undo-relations"||op=="undo-knowledge"||op=="undo-organize"||op=="undo-composite"){
            string suffix=JournalSuffix(op);
            string file=Journal(runtimeRoot,proposal,suffix,token);
            string sourceSha;
            var journal=ReadAndParseBoundedXml(file,out sourceSha);
            string expectedPathComparison=projectPath;
            bool pathMatches=String.Equals(journal.GetAttribute("projectPath"),expectedPathComparison,expectedPathComparison.StartsWith("cloud:",StringComparison.Ordinal)?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase);
            if(journal.GetAttribute("projectKey")!=p.Key||!pathMatches||journal.GetAttribute("state")!="applied"||journal.GetAttribute("requestId")!=proposal.GetAttribute("undoRequestId"))throw new InvalidOperationException("Ursprungsjournal passt nicht zum Projekt oder ist nicht angewendet.");
            var source=d.CreateElement("sourceJournal");source.SetAttribute("file",file);source.SetAttribute("sha256",sourceSha);root.AppendChild(source);
            if(op=="undo-persons"){
                VerifyUndoPersonsOrigin(journal,sourceSha,safety);
                if(journal.GetAttribute("operation")=="create-person"){
                    if(safety==null)throw new InvalidOperationException("Personenanlage ohne verankerten Sicherheitsbeleg nicht ruecknehmbar.");
                    CitaviPeople.VerifyCreatedPerson(p,journal);
                }
            }
            c.SetAttribute("originalSessionToken",Path.GetFileName(Path.GetDirectoryName(file)));c.SetAttribute("undoRequestId",proposal.GetAttribute("undoRequestId"));
            if(op=="undo"){int maxFields=MaxFieldChanges();int count=journal.SelectNodes("change").Count;if(count<1||count>maxFields)throw new InvalidOperationException("Ruecknahme umfasst nicht 1 bis "+maxFields+" Felder; kleineren Plan vorbereiten.");}
            else if(op=="undo-knowledge"){CitaviKnowledgePdf.ValidateUndoKnowledge(p,file,MaxAffectedReferences());}
            else if(op=="undo-organize"){CitaviOrganizeStyle.ValidateUndoOrganize(p,file,MaxCategoryActions(),MaxAffectedReferences());}
        }else if(op=="import-record"){
            CitaviPdfImport.ValidateBeforeMutation(p,c,CitaviMacro.ImportSourceRoot,runtimeRoot,projectPath);
        }else if(op=="remove-attachment"){
            if(c.SelectNodes("attachment").Count!=1)throw new InvalidOperationException("Genau ein attachment-Element fuer remove-attachment erforderlich.");
            Reference remRef;Location remLoc;string remUri;
            CitaviMacro.ValidateRemoveAttachment(p,c["attachment"],out remRef,out remLoc,out remUri);
        }
        root.SetAttribute("originSession",token);root.SetAttribute("preparationRequestId",preparationRequestId??Guid.NewGuid().ToString("N"));root.SetAttribute("sdkSaveDuringApply",CloudUpload(projectPath,c)?"true":"false");
        string planHash=Hash(root);
        ValidateCore(p,root,projectPath,planHash,runtimeRoot,false,safety);
        if(safety!=null)safety.RecordPreparation(token,root.GetAttribute("preparationRequestId"),planHash);
        return d;
    }
    static void NativeLimits(Project p,XmlElement c,bool appliedCheckpoint=false){
        string op=c.GetAttribute("operation");Guid request;
        if(!Guid.TryParseExact(c.GetAttribute("requestId"),"N",out request))throw new InvalidOperationException("Plan-Auftrags-ID fehlt.");
        int maxAffected=MaxAffectedReferences();
        string[] children;
        if(op=="apply-batch"){
            int maxFields=MaxFieldChanges();var rows=c.SelectNodes("change").Cast<XmlElement>().ToArray();if(rows.Length<1||rows.Length>maxFields)throw new InvalidOperationException("Hoechstens "+maxFields+" Feldaenderungen je Plan.");children=new[]{"change"};var seen=new HashSet<string>();var affectedRefs=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in rows){if(!CitaviMacro.IsEditable(row.GetAttribute("field"))||!seen.Add(row.GetAttribute("id")+"|"+row.GetAttribute("field"))||row.SelectNodes("expected").Count!=1||row.SelectNodes("value").Count!=1)throw new InvalidOperationException("Planfelder unvollstaendig oder doppelt.");affectedRefs.Add(row.GetAttribute("id"));}
            if(affectedRefs.Count<1||affectedRefs.Count>maxAffected)throw new InvalidOperationException("Feldaenderungen ueberschreiten die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+") Anzahl "+affectedRefs.Count+", Grenze "+maxAffected+".");
            bool hasCitationKey=rows.Any(row=>row.GetAttribute("field")=="CitationKey");
            if(hasCitationKey){
                if(!p.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled)throw new InvalidOperationException("CitationKey ist in Citavi deaktiviert. Das Feld benoetigt einen eigenen Plan. Keine Einstellung wurde geaendert.");
                if(rows.Length!=1)throw new InvalidOperationException("CitationKey braucht einen eigenen Feldauftrag, damit automatischer Modus und Undo exakt bleiben.");
                string expectedMode=rows[0].GetAttribute("expectedUpdateType");
                if(expectedMode!="Automatic"&&expectedMode!="Manual")throw new InvalidOperationException("CitationKey erfordert expectedUpdateType Automatic oder Manual.");
                if(rows[0].HasAttribute("restoreUpdateType"))throw new InvalidOperationException("Automatischer Schluesselmodus nur aus geprueftem Undo-Journal.");
            }
            foreach(var row in rows){
                string rf=row.GetAttribute("field");
                if(rf=="ShortTitle"){
                    CitaviMacro.ValidateFieldValue(rf,row["value"].InnerText);
                    string expMode=row.GetAttribute("expectedUpdateType");
                    if(expMode!="Automatic"&&expMode!="Manual")throw new InvalidOperationException("ShortTitle erfordert expectedUpdateType Automatic oder Manual.");
                    if(row.HasAttribute("restoreUpdateType"))throw new InvalidOperationException("Automatischer Kurztitelmodus nur aus geprueftem Undo-Journal.");
                }else if(rf!="CitationKey"&&(row.HasAttribute("expectedUpdateType")||row.HasAttribute("restoreUpdateType")))throw new InvalidOperationException("Modusangabe nur fuer CitationKey oder ShortTitle erlaubt.");
            }
        }else if(new[]{"create-category-paths","assign-categories","rename-categories"}.Contains(op)){
            CitaviChapterCategories.CheckShape(c);
            string tag=op=="create-category-paths"?"path":op=="assign-categories"?"assignment":"rename";var rows=c.SelectNodes(tag);int actions=op=="create-category-paths"?c.SelectNodes("path/segment").Count:op=="assign-categories"?c.SelectNodes("assignment/category").Count:rows.Count;
            if(op=="create-category-paths"&&!p.Categories.Any(x=>x.Name==CitaviChapterCategories.RootName))actions++;
            int maxCategories=MaxCategoryActions();if(rows.Count<1||actions<1||actions>maxCategories||rows.Count>maxCategories)throw new InvalidOperationException("Hoechstens "+maxCategories+" Kategorieaktionen je Plan.");
            if(op=="assign-categories"){
                var distinctAssignRefs=new HashSet<string>(rows.Cast<XmlElement>().Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);
                if(distinctAssignRefs.Count<1||distinctAssignRefs.Count>maxAffected)throw new InvalidOperationException("Kategoriezuordnung ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+") Anzahl "+distinctAssignRefs.Count+", Grenze "+maxAffected+".");
            }
            children=new[]{tag};
        }else if(op=="remove-attachment"){
            if(c.SelectNodes("attachment").Count!=1)throw new InvalidOperationException("Genau ein attachment-Element je remove-attachment-Plan.");
            if(1>maxAffected)throw new InvalidOperationException("remove-attachment ueberschreitet MaxAffectedReferences.");
            children=new[]{"attachment"};
        }else if(op=="import-record"){
            if(c.SelectNodes("record").Count!=1)throw new InvalidOperationException("Genau ein Importdatensatz je Auftrag und vorerst je Plan.");
            if(c.SelectNodes("record/file").Count>1)throw new InvalidOperationException("Hoechstens eine PDF-Datei je import-record-Plan.");
            if(1>maxAffected)throw new InvalidOperationException("Import ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+").");
            children=new[]{"record"};
        }
        else if(new[]{"create-person","rename-person","replace-reference-persons","merge-persons"}.Contains(op)){if(c.SelectNodes("personPlan").Count!=1||c.GetAttribute("planSha256")!=CitaviPeople.Hash(c["personPlan"]))throw new InvalidOperationException("Personenplan fehlt oder ist veraendert.");if(c["personPlan"].SelectNodes("before/state/references/reference").Count>maxAffected)throw new InvalidOperationException("Personenplan ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+") Anzahl "+c.SelectNodes("personPlan/before/state/references/reference").Count+", Grenze "+maxAffected+".");children=new[]{"personPlan"};}
        else if(new[]{"set-publishers","edit-periodicals","create-periodical","set-person-sex","merge-periodicals","set-reference-periodical","set-reference-series","change-reference-type","set-parent-reference","convert-commentary"}.Contains(op)){if(c.SelectNodes("relationPlan").Count!=1||c.GetAttribute("planSha256")!=CitaviRelations.Hash(c["relationPlan"]))throw new InvalidOperationException("Relationsplan fehlt oder ist veraendert.");int affected=CitaviRelations.ParticipatingReferenceCount((XmlElement)c["relationPlan"].SelectSingleNode("before/state"));if(op=="set-publishers"&&affected>MaxFieldChanges())throw new InvalidOperationException("MaxFieldChanges überschritten.");if((affected<1&&!CitaviRelations.IsCatalogue(op))||affected>maxAffected)throw new InvalidOperationException("Relationsplan ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+") Anzahl "+affected+", Grenze "+maxAffected+".");children=new[]{"relationPlan"};}
        else if(op=="create-knowledge-item"){int cnt=c.SelectNodes("item").Count;if(cnt<1||cnt>20||cnt>maxAffected)throw new InvalidOperationException("create-knowledge-item ueberschreitet Obergrenze (1 bis "+Math.Min(20,maxAffected)+").");children=new[]{"item"};}
        else if(op=="update-knowledge-item"){int cnt=c.SelectNodes("update").Count;if(cnt<1||cnt>20||cnt>maxAffected)throw new InvalidOperationException("update-knowledge-item ueberschreitet Obergrenze (1 bis "+Math.Min(20,maxAffected)+").");children=new[]{"update"};}
        else if(op=="add-pdf-highlight"){int cnt=c.SelectNodes("highlight").Count;if(cnt<1||cnt>20||cnt>maxAffected)throw new InvalidOperationException("add-pdf-highlight ueberschreitet Obergrenze (1 bis "+Math.Min(20,maxAffected)+").");children=new[]{"highlight"};}
        else if(op=="reorder-categories"){if(c.SelectNodes("reorderCategories").Count!=1)throw new InvalidOperationException("Genau ein reorderCategories-Element erforderlich.");if(SplitCsv(c["reorderCategories"].GetAttribute("targetOrder")).Length>MaxCategoryActions())throw new InvalidOperationException("reorder-categories ueberschreitet MaxCategoryActions.");children=new[]{"reorderCategories"};}
        else if(op=="reorder-organizer"){if(c.SelectNodes("reorderOrganizer").Count!=1)throw new InvalidOperationException("Genau ein reorderOrganizer-Element erforderlich.");if(SplitCsv(c["reorderOrganizer"].GetAttribute("targetOrder")).Length>MaxCategoryActions())throw new InvalidOperationException("reorder-organizer ueberschreitet MaxCategoryActions.");children=new[]{"reorderOrganizer"};}
        else if(op=="add-subheading"){if(c.SelectNodes("subheading").Count!=1)throw new InvalidOperationException("Genau ein subheading-Element erforderlich.");children=new[]{"subheading"};}
        else if(op=="set-citation-style"){if(c.SelectNodes("citationStyle").Count!=1)throw new InvalidOperationException("Genau ein citationStyle-Element erforderlich.");children=new[]{"citationStyle"};}
        else if(op=="assign-groups"||op=="assign-keywords"||op=="assign-categories-batch"){int cnt=c.SelectNodes("assignment").Count;if(cnt<1||cnt>maxAffected)throw new InvalidOperationException(op+" ueberschreitet Obergrenze (1 bis "+maxAffected+").");children=new[]{"assignment"};}
        else if(op=="create-categories"){int cnt=c.SelectNodes("path").Count;if(cnt<1||cnt>CitaviOrganizeStyle.MaxCategoryPathsPerPlan)throw new InvalidOperationException("create-categories erfordert 1 bis "+CitaviOrganizeStyle.MaxCategoryPathsPerPlan+" Pfade (erhalten: "+cnt+").");CitaviOrganizeStyle.RequireNewCategoryLimit(p,c.SelectNodes("path").Cast<XmlElement>().Select(CitaviOrganizeStyle.CategoryPathSegments));children=new[]{"path"};}
        else if(op=="composite-plan"){
            if(c.SelectSingleNode("step/change[@field='CitationKey']")!=null)
                throw new InvalidOperationException(p.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled?
                    "CitationKey braucht einen eigenen Plan.":"CitationKey ist in Citavi deaktiviert und braucht einen eigenen Plan.");
            var steps=c.SelectNodes("step").Cast<XmlElement>().ToArray();
            if(steps.Length<1||steps.Length>15)throw new InvalidOperationException("composite-plan erfordert 1 bis 15 Schritte.");
            int totalFieldChanges=0,totalImportCount=0;
            var newCategoryPaths=new List<string[]>();
            var totalAffectedRefs=new HashSet<string>(StringComparer.Ordinal);
            // Expected values belong to the pre-plan snapshot. Never rebase them mid-plan.
            // Only pre-mutation links describe each person step's input. BeginSave sees
            // the final participants and verifies the exact recorded checkpoint separately.
            var mayRefreshShortTitle=new HashSet<string>(StringComparer.Ordinal);
            var implicitTitles=new HashSet<string>(StringComparer.Ordinal);
            var renamedAfterTitle=new HashSet<string>(StringComparer.Ordinal);
            var explicitShortTitles=new HashSet<string>(StringComparer.Ordinal);
            // Live person plans are prepared per step. Include links earlier steps can add.
            var addedLinks=new Dictionary<Guid,HashSet<string>>();
            Func<string,HashSet<string>> personRefs=delegate(string id){
                var refs=CitaviPeople.ReferencesForPerson(p,id);
                HashSet<string> added;
                if(addedLinks.TryGetValue(Guid.Parse(id),out added))refs.UnionWith(added);
                return refs;
            };
            int maxFields=MaxFieldChanges();
            foreach(var step in steps){
                string sOp=step.GetAttribute("operation");
                if(!CompositeAllowedOps.Contains(sOp))throw new InvalidOperationException("Composite-Schrittoperation nicht freigegeben: "+sOp);
                if(sOp=="import-record"&&(step.SelectNodes("record/file").Count>0||!String.IsNullOrEmpty(step["record"]==null?"":step["record"].GetAttribute("existingId"))))
                    throw new InvalidOperationException("Nur neue Metadaten-Importe ohne PDF/existingId in composite-plan erlaubt.");
                if(new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(sOp)){
                    Guid sr;if(!Guid.TryParseExact(step.GetAttribute("requestId"),"N",out sr))throw new InvalidOperationException("Composite-Schritt requestId fehlt.");
                    if(step.SelectNodes("people").Count!=1)throw new InvalidOperationException("Composite-Personenschritt erfordert genau ein people-Element.");
                    var sp=step["people"];
                    HashSet<string> stepRefs;
                    if(sOp=="replace-reference-persons"){
                        stepRefs=new HashSet<string>(StringComparer.Ordinal){sp.GetAttribute("referenceId")};
                        CitaviPeople.IncludeDescendants(p,stepRefs);
                    }else if(sOp=="rename-person"){
                        stepRefs=personRefs(sp.GetAttribute("personId"));
                        if(!appliedCheckpoint)renamedAfterTitle.UnionWith(stepRefs.Where(implicitTitles.Contains));
                    }else{
                        // Target-only references count towards the limit but their links do not move.
                        totalAffectedRefs.UnionWith(personRefs(sp.GetAttribute("targetId")));
                        stepRefs=personRefs(sp.GetAttribute("sourceId"));
                    }
                    totalAffectedRefs.UnionWith(stepRefs);
                    if(sOp!="rename-person"){
                        // Citavi can leave the pre-rename automatic value in place until relinking.
                        // Undo of that relink then rebuilds a different value before rename is undone.
                        string conflict=stepRefs.FirstOrDefault(renamedAfterTitle.Contains);
                        if(conflict!=null)
                            throw new InvalidOperationException("Automatischer ShortTitle fuer Titel "+conflict+" nach Title und rename-person nicht sicher ruecknehmbar. Personenverknuepfungen in einem separaten Plan bearbeiten.");
                        var linked=sOp=="merge-persons"?new[]{sp.GetAttribute("targetId")}:sp.SelectNodes("person").Cast<XmlElement>().Select(x=>x.GetAttribute("id"));
                        foreach(string id in linked){
                            Guid pid=Guid.ParseExact(id,"D");
                            if(!addedLinks.ContainsKey(pid))addedLinks[pid]=new HashSet<string>(StringComparer.Ordinal);
                            addedLinks[pid].UnionWith(stepRefs);
                        }
                    }
                    if(!appliedCheckpoint)mayRefreshShortTitle.UnionWith(stepRefs);
                }else if((CitaviRelations.IsCatalogue(sOp)||new[]{"set-reference-periodical","set-reference-series","change-reference-type"}.Contains(sOp))){
                    Guid sr;if(!Guid.TryParseExact(step.GetAttribute("requestId"),"N",out sr))throw new InvalidOperationException("Composite-Schritt requestId fehlt.");
                    if(step.SelectNodes("relations").Count!=1)throw new InvalidOperationException("Composite-Relationsschritt erfordert genau ein relations-Element.");
                    var stepRefs=new HashSet<string>(StringComparer.Ordinal);
                    string rid=step["relations"].GetAttribute("referenceId");
                    if(!String.IsNullOrEmpty(rid))stepRefs.Add(rid);
                    if(CitaviRelations.IsCatalogue(sOp)){
                        if(sOp=="set-publishers")totalFieldChanges+=step.SelectNodes("relations/item").Count;
                        if(step.SelectNodes("cataloguePreview/relationPlan").Count!=1)throw new InvalidOperationException("Stammdatenvorschau fehlt.");
                        foreach(XmlElement participant in step.SelectNodes("cataloguePreview/relationPlan/before/state/references/reference"))
                            stepRefs.Add(participant.GetAttribute("id"));
                    }
                    if(sOp=="change-reference-type"){
                        foreach(XmlElement item in step.SelectNodes("relations/typeChange")){
                            string id=item.GetAttribute("referenceId");
                            stepRefs.Add(id);
                            var r=p.References.FirstOrDefault(x=>x.Id.ToString()==id);
                            if(r!=null&&r.ParentReference!=null)stepRefs.Add(r.ParentReference.Id.ToString());
                            if(item.GetAttribute("parentReferenceId")!="")stepRefs.Add(item.GetAttribute("parentReferenceId"));
                        }
                        mayRefreshShortTitle.UnionWith(stepRefs);
                    }
                    CitaviPeople.IncludeDescendants(p,stepRefs);
                    totalAffectedRefs.UnionWith(stepRefs);
                }else{
                    NativeLimits(p,step);
                    if(sOp=="apply-batch"){
                        foreach(XmlElement ch in step.SelectNodes("change")){
                            string rid=ch.GetAttribute("id");
                            if(ch.GetAttribute("field")=="ShortTitle"&&ch.GetAttribute("expectedUpdateType")=="Automatic"&&mayRefreshShortTitle.Contains(rid))
                                throw new InvalidOperationException("Automatischer ShortTitle fuer Titel "+rid+" kann durch einen vorherigen Schritt neu berechnet werden. ShortTitle nach der Personen- oder Titelaenderung in einem separaten Plan bearbeiten.");
                            if(ch.GetAttribute("field")=="ShortTitle")explicitShortTitles.Add(rid);
                            totalFieldChanges++;totalAffectedRefs.Add(rid);
                        }
                        // Same-batch Title + ShortTitle has its own exact journal semantics.
                        var changedFields=new HashSet<string>(StringComparer.Ordinal);
                        foreach(XmlElement ch in step.SelectNodes("change")){
                            string field=ch.GetAttribute("field"),rid=ch.GetAttribute("id");
                            if(new[]{"Title","Subtitle","Year","Date","Edition"}.Contains(field))changedFields.Add(rid);
                            if(field=="Title"&&!explicitShortTitles.Contains(rid)&&p.References.Any(x=>x.Id.ToString()==rid&&x.ShortTitleUpdateType==UpdateType.Automatic))
                                implicitTitles.Add(rid);
                        }
                        CitaviPeople.IncludeDescendants(p,changedFields);
                        mayRefreshShortTitle.UnionWith(changedFields);
                    }else if(sOp=="create-categories"){
                        newCategoryPaths.AddRange(step.SelectNodes("path").Cast<XmlElement>().Select(CitaviOrganizeStyle.CategoryPathSegments));
                    }else if(sOp=="assign-categories-batch"||sOp=="assign-groups"||sOp=="assign-keywords"){
                        foreach(XmlElement asgn in step.SelectNodes("assignment"))totalAffectedRefs.Add(asgn.GetAttribute("referenceId"));
                    }else if(sOp=="import-record"){
                        totalImportCount++;
                    }
                }
            }
            if(totalFieldChanges>maxFields)throw new InvalidOperationException("composite-plan ueberschreitet MaxFieldChanges ("+maxFields+").");
            CitaviOrganizeStyle.RequireNewCategoryLimit(p,newCategoryPaths);
            // Apply checked this limit before the first change. In the changed project an imported title would also count as an affected one.
            if(!appliedCheckpoint&&totalAffectedRefs.Count+totalImportCount>maxAffected)throw new InvalidOperationException("composite-plan ueberschreitet MaxAffectedReferences. Anzahl "+(totalAffectedRefs.Count+totalImportCount)+", Grenze "+maxAffected+".");
            children=new[]{"step"};
        }
        else if(op=="add-reference-link"){int cnt=c.SelectNodes("link").Count;if(cnt<1||cnt>maxAffected)throw new InvalidOperationException("add-reference-link ueberschreitet Obergrenze (1 bis "+maxAffected+").");children=new[]{"link"};}
        else if(op=="add-task"||op=="update-task"){int cnt=c.SelectNodes("task").Count;if(cnt<1||cnt>maxAffected)throw new InvalidOperationException(op+" ueberschreitet Obergrenze (1 bis "+maxAffected+").");children=new[]{"task"};}
        else if(op=="add-saved-search"){if(c.SelectNodes("savedSearch").Count!=1)throw new InvalidOperationException("Genau ein savedSearch-Element erforderlich.");children=new[]{"savedSearch"};}
        else if(op=="undo"||op=="undo-persons"||op=="undo-relations"||op=="undo-knowledge"||op=="undo-organize"||op=="undo-composite")children=new string[0];
        else throw new InvalidOperationException("Native Planoperation nicht freigegeben.");
        foreach(XmlElement e in c.SelectNodes("*"))if(!children.Contains(e.Name))throw new InvalidOperationException("Unbekannte Plannutzlast.");
        var allowed=new[]{"operation","requestId","planSha256","originalSessionToken","undoRequestId"};foreach(XmlAttribute a in c.Attributes)if(!allowed.Contains(a.Name))throw new InvalidOperationException("Unbekanntes Plansteuerfeld.");
    }
    public static void Validate(Project p,XmlElement plan,string projectPath,string expectedHash,string runtimeRoot=null,CloudWriteSafety safety=null){
        ValidateCore(p,plan,projectPath,expectedHash,runtimeRoot,false,safety);
    }
    static XmlElement ReadAndParseBoundedXml(string path,out string sha256){
        FileStream lease=null;
        try{return ReadAndParseBoundedXmlWithLease(path,out sha256,out lease);}
        finally{if(lease!=null)lease.Dispose();}
    }
    static XmlElement ReadAndParseBoundedXmlWithLease(string path,out string sha256,out FileStream lease){
        const int maxBytes=64*1024*1024;
        byte[] bytes;
        lease=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            using(var ms=new MemoryStream()){
                var buf=new byte[81920];int n;
                while((n=lease.Read(buf,0,buf.Length))>0){
                    if(ms.Length+n>maxBytes)throw new InvalidOperationException("Ursprungsjournal ist zu gross (Limit 64 MiB).");
                    ms.Write(buf,0,n);
                }
                bytes=ms.ToArray();
            }
            sha256=CitaviMacro.BytesSha256(bytes);
            var jDoc=new XmlDocument{XmlResolver=null,PreserveWhitespace=true};
            using(var ms=new MemoryStream(bytes,false))
            using(var xr=XmlReader.Create(ms,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersFromEntities=0}))jDoc.Load(xr);
            return jDoc.DocumentElement;
        }catch{
            lease.Dispose();
            lease=null;
            throw;
        }
    }
    static void VerifyUndoPersonsOrigin(XmlElement journal,string actualJournalSha256,CloudWriteSafety safety){
        if(safety==null)return;
        var pPlan=journal["personPlan"];
        var jBefore=journal.SelectSingleNode("before/state") as XmlElement;
        var jAfter=journal.SelectSingleNode("after/state") as XmlElement;
        var pAfter=pPlan==null?null:pPlan.SelectSingleNode("after/state") as XmlElement;
        bool hasDerivedDiff=jAfter!=null&&pAfter!=null&&jAfter.OuterXml!=pAfter.OuterXml;
        bool hasSexDiff=false;
        if(jBefore!=null&&jAfter!=null){
            foreach(XmlElement jb in jBefore.SelectNodes("persons/person")){
                var ja=jAfter.SelectSingleNode("persons/person[@id='"+jb.GetAttribute("id")+"']") as XmlElement;
                if(ja==null||jb.GetAttribute("Sex")!=ja.GetAttribute("Sex")||jb.GetAttribute("IsOrganization")!=ja.GetAttribute("IsOrganization"))hasSexDiff=true;
            }
        }
        bool sourceDeleted=journal.GetAttribute("sourceDeleted")=="true";
        safety.VerifyRecordedNativeJournal(journal.GetAttribute("requestId"),actualJournalSha256,hasDerivedDiff||hasSexDiff||sourceDeleted||journal.GetAttribute("operation")=="create-person");
    }
    static void VerifyUndoRelationsOrigin(XmlElement journal,CloudWriteSafety safety){
        if(safety==null)return;
        string wpHash=journal.GetAttribute("writePlanSha256");
        if(String.IsNullOrEmpty(wpHash))throw new InvalidOperationException("Relations-Ursprungsjournal hat keinen unabhaengigen Vorwaerts-Plan-Hash (writePlanSha256).");
        var attempt=safety.FindCompletedAttemptByPlanHash(wpHash);
        if(attempt==null)throw new InvalidOperationException("Unabhaengiger Vorwaerts-Schreibplan fuer Relations-Undo fehlt im Safety-Speicher.");
        var wp=attempt["writePlan"];
        var wpCmd=wp==null?null:wp["command"];
        var jPlan=journal["relationPlan"];
        if(wpCmd==null||jPlan==null)throw new InvalidOperationException("Vorwaerts-Schreibplan im Safety-Speicher ist unvollstaendig.");
        string relOp=jPlan.GetAttribute("operation");
        if(attempt.GetAttribute("nativeRequestId")!=journal.GetAttribute("requestId")
            ||wpCmd.GetAttribute("requestId")!=journal.GetAttribute("requestId")
            ||wpCmd.GetAttribute("operation")!=relOp)
            throw new InvalidOperationException("Relations-Ursprungsjournal stimmt nicht mit dem unabhaengig gespeicherten Vorwaertsplan ueberein.");
        var wpRelPlan=wpCmd["relationPlan"];
        if(wpRelPlan==null||CitaviRelations.Hash(wpRelPlan)!=CitaviRelations.Hash(jPlan)||CitaviRelations.Hash(wpRelPlan)!=journal.GetAttribute("planSha256"))
            throw new InvalidOperationException("Relationsplan im Ursprungsjournal weicht vom unabhaengig gespeicherten Vorwaertsplan ab.");
        if(relOp=="convert-commentary"||relOp=="change-reference-type"){
            var wpBeforeRefs=ReferenceElements(SnapshotNode(wp));
            foreach(XmlElement refBefore in journal.SelectNodes("before/state/references/reference")){
                string rid=refBefore.GetAttribute("id");
                XmlElement origSnapRef;
                if(!wpBeforeRefs.TryGetValue(rid,out origSnapRef))
                    throw new InvalidOperationException("Titel aus Kommentar-Undo-Journal fehlt im unabhaengig gespeicherten Vorwaerts-Snapshot: "+rid);
                var rtNodes=origSnapRef.SelectNodes("ReferenceType");
                if(rtNodes.Count!=1||(rtNodes[0].InnerText??"")!=refBefore.GetAttribute("referenceType"))
                    throw new InvalidOperationException("Ausgangs-Dokumenttyp im Kommentar-Undo-Journal weicht vom unabhaengig gespeicherten Vorwaerts-Snapshot ab fuer Titel "+rid);
            }
        }
    }
    static void VerifyAnchoredJournalHash(XmlElement attempt,string actualJournalSha256,string label){
        string anchored=attempt.GetAttribute("nativeJournalSha256");
        string diffVer=attempt.GetAttribute("checkpointDiffVersion");
        bool requireAnchor=diffVer=="10"||!String.IsNullOrEmpty(anchored);
        if(requireAnchor){
            if(String.IsNullOrEmpty(anchored)||!String.Equals(anchored,actualJournalSha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(label+"-Ursprungsjournal-SHA256 stimmt nicht mit dem im Safety-Beleg verankerten Hash ueberein.");
        }
    }
    // Only a preceding create-periodical step can supply a generated identifier.
    static int CreationIndex(XmlElement spec,XmlElement[] steps,int current){
        int n;
        if(spec.GetAttribute("operation")!="set-reference-periodical"||spec.HasChildNodes||
           spec.Attributes.Cast<XmlAttribute>().Any(a=>!new[]{"operation","referenceId","periodicalFromStep"}.Contains(a.Name))||
           !Int32.TryParse(spec.GetAttribute("periodicalFromStep"),System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out n)||
           n<1||n>current||steps[n-1].GetAttribute("operation")!="create-periodical")
            throw new InvalidOperationException("periodical_from_step muss eine frühere Zeitschriftenanlage benennen (ab 1).");
        return n-1;
    }
    static void VerifyUndoCompositeOrigin(Project p,XmlElement journal,string actualJournalSha,string projectPath,string runtimeRoot,CloudWriteSafety safety){
        if(journal==null||journal.Name!="compositeJournal"||journal.GetAttribute("operation")!="composite-plan"||journal.GetAttribute("state")!="applied")
            throw new InvalidOperationException("Gueltiges angewendetes Composite-Ursprungsjournal erwartet.");
        var cSteps=journal.SelectNodes("step").Cast<XmlElement>().ToArray();
        if(cSteps.Length<1||cSteps.Length>15)throw new InvalidOperationException("Composite-Ruecknahme erfordert 1 bis 15 Schritte.");
        // P0.3: Always require independent safety attempt proof with strict non-empty journal hash & step sequence match!
        if(safety==null)throw new InvalidOperationException("Unabhaengiger Sicherheitsbeleg fuer Composite-Undo fehlt.");
        string wpHash=journal.GetAttribute("writePlanSha256");
        if(String.IsNullOrEmpty(wpHash))throw new InvalidOperationException("Composite-Ursprungsjournal hat keinen Vorwaerts-Plan-Hash.");
        var attempt=safety.FindCompletedAttemptByPlanHash(wpHash);
        if(attempt==null)throw new InvalidOperationException("Unabhaengiger Vorwaerts-Schreibplan fuer Composite-Undo fehlt im Safety-Speicher.");
        string anchored=attempt.GetAttribute("nativeJournalSha256");
        if(String.IsNullOrEmpty(anchored)||!String.Equals(anchored,actualJournalSha,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Composite-Ursprungsjournal-SHA256 fehlt oder stimmt nicht mit dem Safety-Beleg ueberein.");
        if(attempt.GetAttribute("projectKey")!=p.Key||!String.Equals(attempt.GetAttribute("projectPath"),projectPath,projectPath.StartsWith("cloud:",StringComparison.Ordinal)?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Composite-Safety-Beleg gehoert zu einem anderen Projekt.");
        var wp=attempt["writePlan"];var wpCmd=wp==null?null:wp["command"];
        if(wpCmd==null||wpCmd.GetAttribute("operation")!="composite-plan"||attempt.GetAttribute("nativeRequestId")!=journal.GetAttribute("requestId")||wpCmd.GetAttribute("requestId")!=journal.GetAttribute("requestId"))
            throw new InvalidOperationException("Composite-Ursprungsjournal stimmt nicht mit dem unabhaengig gespeicherten Vorwaertsplan ueberein.");
        var wpSteps=wpCmd.SelectNodes("step").Cast<XmlElement>().ToArray();
        int fieldCount=wpCmd.SelectNodes("step[@operation='apply-batch']/change|step[@operation='set-publishers']/relations/item").Count;
        if(fieldCount>MaxFieldChanges())throw new InvalidOperationException("Composite-Ruecknahme ueberschreitet MaxFieldChanges ("+MaxFieldChanges()+").");
        if(wpSteps.Length!=cSteps.Length)throw new InvalidOperationException("Schrittanzahl im Composite-Journal weicht vom gespeicherten Vorwaertsplan ab.");
        for(int i=0;i<cSteps.Length;i++){
            var st=cSteps[i];
            string sOp=st.GetAttribute("operation"),sReq=st.GetAttribute("requestId"),sTok=st.GetAttribute("session"),sExpectedSha=st.GetAttribute("nativeJournalSha256");
            if(wpSteps[i].GetAttribute("operation")!=sOp)throw new InvalidOperationException("Schrittfolge im Composite-Journal weicht vom gespeicherten Vorwaertsplan ab bei Schritt "+i);
            string subPath=NativeJournalPathForOp(runtimeRoot,sTok,sOp,sReq);
            if(String.IsNullOrEmpty(subPath)||!File.Exists(subPath)||String.IsNullOrEmpty(sExpectedSha))
                throw new InvalidOperationException("Verankerter Unterjournal-Hash fehlt fuer Composite-Schritt "+i+" ("+sOp+").");
            string actualSubSha;
            var subDoc=ReadAndParseBoundedXml(subPath,out actualSubSha);
            if(!String.Equals(actualSubSha,sExpectedSha,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Composite-Unterjournal wurde veraendert fuer Schritt "+i+" ("+sOp+").");
            if(sOp=="import-record"){
                string cid=st.GetAttribute("createdReferenceId");
                string jNewId=subDoc.GetAttribute("newReferenceId");
                if(String.IsNullOrEmpty(cid)||!String.Equals(cid,jNewId,StringComparison.Ordinal))
                    throw new InvalidOperationException("Import-Referenz-ID im Composite-Schritt stimmt nicht mit dem Import-Unterjournal ueberein bei Schritt "+i);
            }
        }
    }
    static readonly string[] RefRelationSections={"ReferenceAuthors","ReferenceEditors","ReferenceCollaborators","ReferenceOrganizations","ReferenceOthersInvolved","ReferenceTranslators","ReferencePublishers","ReferenceCategories","ReferenceGroups","ReferenceKeywords","ReferenceReferences"};
    static void CaptureImportedEvidenceIntoStep(XmlDocument jDoc,XmlElement jStep,XmlElement stepBefore,XmlElement stepAfter,string createdRefId){
        var aRefs=ReferenceElements(stepAfter);
        XmlElement refEl;
        if(!aRefs.TryGetValue(createdRefId,out refEl))throw new InvalidOperationException("Importierter Titel fehlt im Nachher-Snapshot: "+createdRefId);
        var snapEl=jDoc.CreateElement("importedSnapshot");
        snapEl.AppendChild(CopyElement(jDoc,refEl));
        var relsEl=jDoc.CreateElement("relatedSections");
        foreach(string sec in RefRelationSections){
            var map=ParseOnetoNByLeft(stepAfter,sec);
            List<string> vals;
            if(map.TryGetValue(createdRefId,out vals)&&vals.Count>0){
                var se=jDoc.CreateElement("section");
                se.SetAttribute("name",sec);
                se.SetAttribute("values",String.Join(",",vals.ToArray()));
                relsEl.AppendChild(se);
            }
        }
        snapEl.AppendChild(relsEl);
        // P1.1: Also capture incoming parent->child edges in ReferenceReferences!
        var incomingEl=jDoc.CreateElement("incomingParentEdges");
        var rrAfter=ParseOnetoNByLeft(stepAfter,"ReferenceReferences");
        foreach(var kv in rrAfter){
            if(kv.Value.Contains(createdRefId)){
                var ie=jDoc.CreateElement("parentEdge");
                ie.SetAttribute("parentId",kv.Key);
                incomingEl.AppendChild(ie);
            }
        }
        snapEl.AppendChild(incomingEl);
        // P1.1: Also capture any mirror Locations created by Citavi at import (e.g. Doi/OnlineAddress)!
        var locsEl=jDoc.CreateElement("importedLocations");
        foreach(var kv in EntityElements(stepAfter,"Locations","Location","Locations")){
            if(ExportedScalar(kv.Value,"ReferenceID")==createdRefId){
                locsEl.AppendChild(CopyElement(jDoc,kv.Value));
            }
        }
        snapEl.AppendChild(locsEl);
        var createdEnts=jDoc.CreateElement("createdEntities");
        foreach(var spec in new[]{new[]{"Persons","Person"},new[]{"Publishers","Publisher"},new[]{"Periodicals","Periodical"},new[]{"SeriesTitles","SeriesTitle"}}){
            var bMap=EntityElements(stepBefore,spec[0],spec[1],spec[0]);
            var aMap=EntityElements(stepAfter,spec[0],spec[1],spec[0]);
            foreach(var kv in aMap){
                if(!bMap.ContainsKey(kv.Key)){
                    var ce=jDoc.CreateElement("entity");
                    ce.SetAttribute("section",spec[0]);
                    ce.SetAttribute("id",kv.Key);
                    createdEnts.AppendChild(ce);
                }
            }
        }
        snapEl.AppendChild(createdEnts);
        jStep.AppendChild(snapEl);
    }
    static void VerifyImportedReferenceMatchesSnapshot(XmlElement jStep,XmlElement liveSnap,string cid){
        var snapEl=jStep["importedSnapshot"];
        if(snapEl==null||snapEl["Reference"]==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Vollstaendiger Import-Beleg fehlt im Composite-Journal fuer Titel "+cid);
        var liveRefs=ReferenceElements(liveSnap);
        XmlElement liveRef;
        if(!liveRefs.TryGetValue(cid,out liveRef))throw new InvalidOperationException("ALTWERTKONFLIKT: Zu entfernender importierter Titel fehlt: "+cid);
        // Citavi moves the modification stamp on its own when it saves or synchronizes. Only the content decides.
        Func<XmlElement,string> content=delegate(XmlElement entity){var copy=SnapshotDocument(entity).DocumentElement;CloudWriteSafety.StripModificationFields(copy);return CanonicalXml(copy);};
        if(content(liveRef)!=content(snapEl["Reference"]))
            throw new InvalidOperationException("ALTWERTKONFLIKT: Importierter Titel wurde nach dem Import veraendert (Felder/Notizen/Metadaten weichen ab): "+cid);
        var expectedRels=new Dictionary<string,string>(StringComparer.Ordinal);
        if(snapEl["relatedSections"]!=null){
            foreach(XmlElement se in snapEl["relatedSections"].SelectNodes("section"))
                expectedRels[se.GetAttribute("name")]=se.GetAttribute("values");
        }
        foreach(string sec in RefRelationSections){
            var liveMap=ParseOnetoNByLeft(liveSnap,sec);
            List<string> liveVals;
            string liveCsv=(liveMap.TryGetValue(cid,out liveVals)&&liveVals.Count>0)?String.Join(",",liveVals.ToArray()):"";
            string expCsv;if(!expectedRels.TryGetValue(sec,out expCsv))expCsv="";
            if(liveCsv!=expCsv)
                throw new InvalidOperationException("ALTWERTKONFLIKT: Verknuepfungen ("+sec+") des importierten Titels wurden nach dem Import veraendert: "+cid);
        }
        // P1.1: Also verify incoming parent->child edges in ReferenceReferences!
        var expectedParents=new HashSet<string>(StringComparer.Ordinal);
        if(snapEl["incomingParentEdges"]!=null){
            foreach(XmlElement ie in snapEl["incomingParentEdges"].SelectNodes("parentEdge"))
                expectedParents.Add(ie.GetAttribute("parentId"));
        }
        var liveParents=new HashSet<string>(StringComparer.Ordinal);
        foreach(var kv in ParseOnetoNByLeft(liveSnap,"ReferenceReferences")){
            if(kv.Value.Contains(cid))liveParents.Add(kv.Key);
        }
        if(!liveParents.SetEquals(expectedParents))
            throw new InvalidOperationException("ALTWERTKONFLIKT: Eltern-Kind-Verknuepfung (ReferenceReferences) des importierten Titels wurde nach dem Import veraendert: "+cid);
        // P1.1: Verify live Locations for this reference match exact original mirror locations from import!
        var expectedLocs=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
        if(snapEl["importedLocations"]!=null){
            foreach(XmlElement le in snapEl["importedLocations"].SelectNodes("Location"))
                expectedLocs[le.GetAttribute("id")]=le;
        }
        var liveLocs=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
        foreach(var kv in EntityElements(liveSnap,"Locations","Location","Locations")){
            if(ExportedScalar(kv.Value,"ReferenceID")==cid)liveLocs[kv.Key]=kv.Value;
        }
        if(liveLocs.Count!=expectedLocs.Count)
            throw new InvalidOperationException("ALTWERTKONFLIKT: Standorte (Locations) des importierten Titels wurden nach dem Import veraendert: "+cid);
        foreach(var kv in expectedLocs){
            XmlElement lv;
            if(!liveLocs.TryGetValue(kv.Key,out lv)||content(lv)!=content(kv.Value))
                throw new InvalidOperationException("ALTWERTKONFLIKT: Standort "+kv.Key+" des importierten Titels wurde nach dem Import veraendert: "+cid);
        }
        // Removing the title would also remove everything attached to it since the import, such as links, tasks and quotations.
        foreach(XmlElement section in liveSnap.SelectNodes("*")){
            if(section.Name=="References"||section.Name=="Locations"||RefRelationSections.Contains(section.Name))continue;
            if(section.SelectSingleNode(".//text()[contains(.,'"+cid+"')]|.//@*[contains(.,'"+cid+"')]")!=null)
                throw new InvalidOperationException("ALTWERTKONFLIKT: Importierter Titel ist seit dem Import mit weiteren Eintraegen verbunden ("+section.Name+"): "+cid);
        }
    }
    static void VerifyImportUndoFullSections(XmlElement jStep,XmlElement stepBefore,XmlElement stepAfter,string removedRefId){
        var bRefs=ReferenceElements(stepBefore);
        var aRefs=ReferenceElements(stepAfter);
        if(aRefs.Count!=bRefs.Count-1||aRefs.ContainsKey(removedRefId))
            throw new InvalidOperationException("Import-Undo-Diff fehlgeschlagen fuer Titel "+removedRefId);
        foreach(var kv in aRefs){
            XmlElement bv;if(!bRefs.TryGetValue(kv.Key,out bv)||CanonicalXml(bv)!=CanonicalXml(kv.Value))
                throw new InvalidOperationException("Unbeteiligter Titel bei Import-Undo veraendert: "+kv.Key);
        }
        var allowedRelSections=new HashSet<string>(StringComparer.Ordinal);
        var expectedIncomingParents=new HashSet<string>(StringComparer.Ordinal);
        var expectedRemovedLocs=new HashSet<string>(StringComparer.Ordinal);
        var snapEl=jStep["importedSnapshot"];
        if(snapEl!=null&&snapEl["relatedSections"]!=null){
            foreach(XmlElement se in snapEl["relatedSections"].SelectNodes("section"))
                allowedRelSections.Add(se.GetAttribute("name"));
        }
        if(snapEl!=null&&snapEl["incomingParentEdges"]!=null){
            foreach(XmlElement ie in snapEl["incomingParentEdges"].SelectNodes("parentEdge"))
                expectedIncomingParents.Add(ie.GetAttribute("parentId"));
            if(expectedIncomingParents.Count>0)allowedRelSections.Add("ReferenceReferences");
        }
        if(snapEl!=null&&snapEl["importedLocations"]!=null){
            foreach(XmlElement le in snapEl["importedLocations"].SelectNodes("Location"))
                expectedRemovedLocs.Add(le.GetAttribute("id"));
        }
        var allSections=new HashSet<string>(StringComparer.Ordinal);
        foreach(XmlElement sec in stepBefore.SelectNodes("*"))allSections.Add(sec.Name);
        foreach(XmlElement sec in stepAfter.SelectNodes("*"))allSections.Add(sec.Name);
        foreach(string sec in allSections){
            if(sec=="References")continue;
            if(sec=="Locations"&&expectedRemovedLocs.Count>0){
                var bLocs=EntityElements(stepBefore,"Locations","Location","Locations");
                var aLocs=EntityElements(stepAfter,"Locations","Location","Locations");
                foreach(string rlid in expectedRemovedLocs){
                    if(aLocs.ContainsKey(rlid))throw new InvalidOperationException("Mirror-Location des entfernten Titels blieb erhalten: "+rlid);
                }
                foreach(var kv in aLocs){
                    XmlElement bv;
                    if(!bLocs.TryGetValue(kv.Key,out bv)||CanonicalXml(bv)!=CanonicalXml(kv.Value))
                        throw new InvalidOperationException("Unbeteiligte Location bei Import-Undo veraendert: "+kv.Key);
                }
                foreach(var kv in bLocs){
                    if(!aLocs.ContainsKey(kv.Key)&&!expectedRemovedLocs.Contains(kv.Key))
                        throw new InvalidOperationException("Unbeteiligte Location bei Import-Undo entfernt: "+kv.Key);
                }
                continue;
            }
            if(allowedRelSections.Contains(sec)){
                var bMap=ParseOnetoNByLeft(stepBefore,sec);
                var aMap=ParseOnetoNByLeft(stepAfter,sec);
                if(aMap.ContainsKey(removedRefId))throw new InvalidOperationException("Verknuepfung des entfernten Titels blieb in "+sec+" erhalten: "+removedRefId);
                foreach(var kv in bMap){
                    if(kv.Key==removedRefId)continue;
                    List<string> expectedList=(sec=="ReferenceReferences"&&expectedIncomingParents.Contains(kv.Key))
                        ?kv.Value.Where(x=>x!=removedRefId).ToList()
                        :kv.Value;
                    List<string> av;
                    bool hasAfter=aMap.TryGetValue(kv.Key,out av);
                    if(expectedList.Count==0){
                        if(hasAfter&&av.Count>0)throw new InvalidOperationException("Unbeteiligte Verknuepfung in "+sec+" bei Import-Undo veraendert: "+kv.Key);
                    }else{
                        if(!hasAfter||!expectedList.SequenceEqual(av))
                            throw new InvalidOperationException("Unbeteiligte Verknuepfung in "+sec+" bei Import-Undo veraendert: "+kv.Key);
                    }
                }
                foreach(var kv in aMap){
                    if(!bMap.ContainsKey(kv.Key))throw new InvalidOperationException("Unerwartete neue Verknuepfung in "+sec+" bei Import-Undo: "+kv.Key);
                }
                continue;
            }
            if(CanonicalSection(stepBefore,sec)!=CanonicalSection(stepAfter,sec))
                throw new InvalidOperationException("Ungeplante Aenderung in Sektion "+sec+" bei Import-Undo fuer Titel "+removedRefId);
        }
    }
    static void VerifyApplyBatchChildJournal(XmlElement subDoc,XmlElement childCmd,XmlElement stepBefore=null,XmlElement stepAfter=null){
        var cmdChanges=childCmd.SelectNodes("change").Cast<XmlElement>().ToArray();
        var jChanges=subDoc.SelectNodes("change").Cast<XmlElement>().ToArray();
        if(jChanges.Length!=cmdChanges.Length)
            throw new InvalidOperationException("Unterjournal-Aenderungsanzahl weicht vom Composite-Befehl ab.");
        var bRefs=stepBefore!=null?ReferenceElements(stepBefore):null;
        var aRefs=stepAfter!=null?ReferenceElements(stepAfter):null;
        for(int k=0;k<cmdChanges.Length;k++){
            var cc=cmdChanges[k];var jc=jChanges[k];
            if(jc.GetAttribute("id")!=cc.GetAttribute("id")||jc.GetAttribute("field")!=cc.GetAttribute("field"))
                throw new InvalidOperationException("Unterjournal-Ziel weicht vom Composite-Befehl ab bei Eintrag "+k);
            if(jc.GetAttribute("verified")!="true")
                throw new InvalidOperationException("Unterjournal-Eintrag ist nicht als verified markiert bei Eintrag "+k);
            if(jc.SelectNodes("before").Count!=1||jc.SelectNodes("after").Count!=1||jc.SelectNodes("actual").Count!=1||cc.SelectNodes("expected").Count!=1||cc.SelectNodes("value").Count!=1)
                throw new InvalidOperationException("Unterjournal oder Befehl hat unvollstaendige oder mehrdeutige Skalare bei Eintrag "+k);
            string jBefore=CitaviMacro.ReadScalar(jc["before"]);
            string jAfter=CitaviMacro.ReadScalar(jc["after"]);
            string jActual=CitaviMacro.ReadScalar(jc["actual"]);
            if(jBefore!=CitaviMacro.ReadScalar(cc["expected"])||jAfter!=CitaviMacro.ReadScalar(cc["value"])||jActual!=jAfter)
                throw new InvalidOperationException("Unterjournal-Vorher-/Nachher-/Istwert weicht vom geprueften Composite-Befehl ab bei Eintrag "+k);
            string cf=cc.GetAttribute("field");
            if(cf=="CitationKey"||cf=="ShortTitle"){
                string expMode=cc.GetAttribute("expectedUpdateType");
                if(!String.IsNullOrEmpty(expMode)&&jc.GetAttribute("beforeUpdateType")!=expMode)
                    throw new InvalidOperationException("Unterjournal-"+cf+"-Modus weicht vom Composite-Befehl ab.");
                if(jc.GetAttribute("afterUpdateType")!="Manual")
                    throw new InvalidOperationException("Unterjournal-"+cf+" afterUpdateType muss Manual sein.");
            }
            bool implShort=jc.GetAttribute("implicitShortTitleRefreshed")=="true";
            if(implShort){
                if(cf!="Title"||jc.SelectNodes("beforeShortTitle").Count!=1||jc.SelectNodes("afterShortTitle").Count!=1)
                    throw new InvalidOperationException("Unterjournal enthaelt unvollstaendige oder unzulaessige implizite Kurztitel-Daten bei Eintrag "+k);
                if(bRefs!=null&&aRefs!=null){
                    XmlElement br,ar;
                    if(!bRefs.TryGetValue(cc.GetAttribute("id"),out br)||!aRefs.TryGetValue(cc.GetAttribute("id"),out ar))
                        throw new InvalidOperationException("Snapshot-Referenz fuer implizite Kurztitel-Pruefung fehlt bei Eintrag "+k);
                    if(CitaviMacro.ReadScalar(jc["beforeShortTitle"])!=ExportedScalar(br,"ShortTitle")||CitaviMacro.ReadScalar(jc["afterShortTitle"])!=ExportedScalar(ar,"ShortTitle"))
                        throw new InvalidOperationException("Implizite Kurztitel-Daten im Unterjournal weichen vom Schritt-Snapshot ab bei Eintrag "+k);
                }
            }else if(cf=="Title"&&bRefs!=null&&aRefs!=null){
                XmlElement br,ar;
                if(bRefs.TryGetValue(cc.GetAttribute("id"),out br)&&aRefs.TryGetValue(cc.GetAttribute("id"),out ar)){
                    bool hasExplicitShort=cmdChanges.Any(x=>x.GetAttribute("id")==cc.GetAttribute("id")&&x.GetAttribute("field")=="ShortTitle");
                    if(!hasExplicitShort&&ExportedScalar(br,"ShortTitle")!=ExportedScalar(ar,"ShortTitle"))
                        throw new InvalidOperationException("Unprotokollierte implizite Kurztitel-Aenderung bei Title-Schritt "+k);
                }
            }
        }
    }
    static void VerifyUndoKnowledgeOrigin(XmlElement journal,string actualJournalSha256,CloudWriteSafety safety){
        if(safety==null)return;
        string wpHash=journal.GetAttribute("writePlanSha256");
        if(String.IsNullOrEmpty(wpHash))throw new InvalidOperationException("Wissens-Ursprungsjournal hat keinen unabhaengigen Vorwaerts-Plan-Hash (writePlanSha256).");
        var attempt=safety.FindCompletedAttemptByPlanHash(wpHash);
        if(attempt==null)throw new InvalidOperationException("Unabhaengiger Vorwaerts-Schreibplan fuer Wissens-Undo fehlt im Safety-Speicher.");
        VerifyAnchoredJournalHash(attempt,actualJournalSha256,"Wissens");
        var wp=attempt["writePlan"];var wpCmd=wp==null?null:wp["command"];
        if(wpCmd==null||attempt.GetAttribute("nativeRequestId")!=journal.GetAttribute("requestId")||wpCmd.GetAttribute("requestId")!=journal.GetAttribute("requestId")||wpCmd.GetAttribute("operation")!="update-knowledge-item")
            throw new InvalidOperationException("Wissens-Ursprungsjournal stimmt nicht mit dem unabhaengig gespeicherten Vorwaertsplan ueberein.");
        var jUpdates=journal.SelectNodes("update").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("id"),StringComparer.Ordinal);
        var pUpdates=wpCmd.SelectNodes("update").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("id"),StringComparer.Ordinal);
        if(jUpdates.Count!=pUpdates.Count||!new HashSet<string>(jUpdates.Keys,StringComparer.Ordinal).SetEquals(pUpdates.Keys))
            throw new InvalidOperationException("Wissens-Ursprungsjournal-IDs weichen vom unabhaengig gespeicherten Vorwaertsplan ab.");
        bool hasAnchor=!String.IsNullOrEmpty(attempt.GetAttribute("nativeJournalSha256"));
        Dictionary<string,XmlElement> wpBeforeKis=hasAnchor?null:EntityElements(SnapshotNode(wp),"KnowledgeItems","KnowledgeItem","KnowledgeItems");
        foreach(var kv in pUpdates){
            var ju=jUpdates[kv.Key];var pu=kv.Value;
            if((pu["text"]!=null)!=(ju["afterText"]!=null||ju["beforeText"]!=null))
                throw new InvalidOperationException("Wissens-Ursprungsjournal Text-Feldmenge weicht vom Vorwaertsplan ab: "+kv.Key);
            if(pu["text"]!=null&&(ju["afterText"]==null||CitaviMacro.ReadScalar(ju["afterText"])!=CitaviMacro.ReadScalar(pu["text"])))
                throw new InvalidOperationException("Wissens-Ursprungsjournal afterText weicht vom Vorwaertsplan ab: "+kv.Key);
            if(pu["expectedText"]!=null&&(ju["beforeText"]==null||CitaviMacro.ReadScalar(ju["beforeText"])!=CitaviMacro.ReadScalar(pu["expectedText"])))
                throw new InvalidOperationException("Wissens-Ursprungsjournal beforeText weicht vom Vorwaertsplan ab: "+kv.Key);
            if((pu["coreStatement"]!=null)!=(ju["afterCoreStatement"]!=null||ju["beforeCoreStatement"]!=null))
                throw new InvalidOperationException("Wissens-Ursprungsjournal CoreStatement-Feldmenge weicht vom Vorwaertsplan ab: "+kv.Key);
            if(pu["coreStatement"]!=null&&(ju["afterCoreStatement"]==null||CitaviMacro.ReadScalar(ju["afterCoreStatement"])!=CitaviMacro.ReadScalar(pu["coreStatement"])))
                throw new InvalidOperationException("Wissens-Ursprungsjournal afterCoreStatement weicht vom Vorwaertsplan ab: "+kv.Key);
            if(pu["expectedCoreStatement"]!=null&&(ju["beforeCoreStatement"]==null||CitaviMacro.ReadScalar(ju["beforeCoreStatement"])!=CitaviMacro.ReadScalar(pu["expectedCoreStatement"])))
                throw new InvalidOperationException("Wissens-Ursprungsjournal beforeCoreStatement weicht vom Vorwaertsplan ab: "+kv.Key);
            if((pu["pageRange"]!=null)!=(ju["afterPageRange"]!=null||ju["beforePageRange"]!=null))
                throw new InvalidOperationException("Wissens-Ursprungsjournal PageRange-Feldmenge weicht vom Vorwaertsplan ab: "+kv.Key);
            if(pu["pageRange"]!=null&&(ju["afterPageRange"]==null||CitaviMacro.ReadScalar(ju["afterPageRange"])!=CitaviMacro.ReadScalar(pu["pageRange"])))
                throw new InvalidOperationException("Wissens-Ursprungsjournal afterPageRange weicht vom Vorwaertsplan ab: "+kv.Key);
            if(pu["expectedPageRange"]!=null&&(ju["beforePageRange"]==null||CitaviMacro.ReadScalar(ju["beforePageRange"])!=CitaviMacro.ReadScalar(pu["expectedPageRange"])))
                throw new InvalidOperationException("Wissens-Ursprungsjournal beforePageRange weicht vom Vorwaertsplan ab: "+kv.Key);
            // P1-5 (10.1-rc4): For historical RC2 attempts without nativeJournalSha256, verify EVERY restored value
            // (including beforeCoreStatementUpdateType!) against the independently stored forward before-snapshot.
            if(!hasAnchor){
                XmlElement origKi;
                if(wpBeforeKis==null||!wpBeforeKis.TryGetValue(kv.Key,out origKi))
                    throw new InvalidOperationException("Historisches Wissens-Ursprungsjournal ohne Hash-Anker: Wissenselement fehlt im gespeicherten Vorwaerts-Snapshot: "+kv.Key);
                if(ju["beforeText"]!=null&&CitaviMacro.ReadScalar(ju["beforeText"])!=ExportedScalar(origKi,"Text"))
                    throw new InvalidOperationException("Historisches Wissens-Ursprungsjournal beforeText weicht vom Vorwaerts-Snapshot ab: "+kv.Key);
                if(ju["beforeCoreStatement"]!=null){
                    if(CitaviMacro.ReadScalar(ju["beforeCoreStatement"])!=ExportedScalar(origKi,"CoreStatement"))
                        throw new InvalidOperationException("Historisches Wissens-Ursprungsjournal beforeCoreStatement weicht vom Vorwaerts-Snapshot ab: "+kv.Key);
                    string jBeforeMode=ju.GetAttribute("beforeCoreStatementUpdateType");
                    if(jBeforeMode!="Manual"&&jBeforeMode!="Automatic")
                        throw new InvalidOperationException("Historisches Wissens-Ursprungsjournal hat ungueltigen beforeCoreStatementUpdateType: "+kv.Key);
                    string snapModeRaw=ExportedScalar(origKi,"CoreStatementUpdateType");
                    bool snapManual=snapModeRaw=="1"||String.Equals(snapModeRaw,"Manual",StringComparison.OrdinalIgnoreCase);
                    string snapMode=snapManual?"Manual":"Automatic";
                    if(jBeforeMode!=snapMode)
                        throw new InvalidOperationException("Historisches Wissens-Ursprungsjournal beforeCoreStatementUpdateType ("+jBeforeMode+") weicht vom Vorwaerts-Snapshot ("+snapMode+") ab: "+kv.Key);
                    // P1-5 (10.1-rc5): Forward update-knowledge-item with coreStatement ALWAYS sets CoreStatementUpdateType=Manual.
                    // Derive expected after-mode from the trusted forward plan and reject missing/contradicting journal value!
                    string jAfterMode=ju.GetAttribute("afterCoreStatementUpdateType");
                    if(jAfterMode!="Manual")
                        throw new InvalidOperationException("Historisches Wissens-Ursprungsjournal hat fehlenden oder widerspruechlichen afterCoreStatementUpdateType (erwartet Manual): "+kv.Key);
                }
                if(ju["beforePageRange"]!=null){
                    string expPr=PlannedPageRange(origKi,CitaviMacro.ReadScalar(ju["beforePageRange"]));
                    if(ExportedScalar(origKi,"PageRange").Replace("\r\n","\n")!=expPr)
                        throw new InvalidOperationException("Historisches Wissens-Ursprungsjournal beforePageRange weicht vom Vorwaerts-Snapshot ab: "+kv.Key);
                }
            }
        }
    }
    static void VerifyUndoOrganizeOrigin(XmlElement journal,string actualJournalSha256,CloudWriteSafety safety,int maxAffected,int maxCategoryActions){
        string jOp=journal.GetAttribute("operation");
        if(jOp=="reorder-categories"){
            var rc=journal["reorderCategories"];
            if(rc==null||SplitCsv(rc.GetAttribute("beforeOrder")).Length>maxCategoryActions)throw new InvalidOperationException("Kategorie-Ruecknahme fehlt oder ueberschreitet MaxCategoryActions.");
        }else if(jOp=="reorder-organizer"){
            var ro=journal["reorderOrganizer"];
            if(ro==null||SplitCsv(ro.GetAttribute("beforeOrder")).Length>maxCategoryActions)throw new InvalidOperationException("Organizer-Ruecknahme fehlt oder ueberschreitet MaxCategoryActions.");
        }else if(jOp=="assign-groups"||jOp=="assign-keywords"||jOp=="assign-categories-batch"){
            int cnt=journal.SelectNodes("assignment").Count;
            if(cnt<1||cnt>maxAffected)throw new InvalidOperationException("Tag-Ruecknahme ueberschreitet MaxAffectedReferences.");
        }else if(jOp=="create-categories"){
            int cnt=journal.SelectNodes("created").Count;
            if(cnt>CitaviOrganizeStyle.MaxNewCategoriesPerPlan)throw new InvalidOperationException("Kategorie-Ruecknahme ueberschreitet 100 neue Kategorien je Plan.");
        }else if(jOp=="update-task"){
            int cnt=journal.SelectNodes("task").Count;
            if(cnt<1||cnt>maxAffected)throw new InvalidOperationException("Aufgaben-Ruecknahme ueberschreitet MaxAffectedReferences.");
        }
        if(safety==null)return;
        string wpHash=journal.GetAttribute("writePlanSha256");
        if(String.IsNullOrEmpty(wpHash))throw new InvalidOperationException("Organisations-Ursprungsjournal hat keinen unabhaengigen Vorwaerts-Plan-Hash (writePlanSha256).");
        var attempt=safety.FindCompletedAttemptByPlanHash(wpHash);
        if(attempt==null)throw new InvalidOperationException("Unabhaengiger Vorwaerts-Schreibplan fuer Organisations-Undo fehlt im Safety-Speicher.");
        VerifyAnchoredJournalHash(attempt,actualJournalSha256,"Organisations");
        var wp=attempt["writePlan"];var wpCmd=wp==null?null:wp["command"];
        if(wpCmd==null||attempt.GetAttribute("nativeRequestId")!=journal.GetAttribute("requestId")||wpCmd.GetAttribute("requestId")!=journal.GetAttribute("requestId")||wpCmd.GetAttribute("operation")!=jOp)
            throw new InvalidOperationException("Organisations-Ursprungsjournal stimmt nicht mit dem unabhaengig gespeicherten Vorwaertsplan ueberein.");
        if(jOp=="reorder-categories"){
            var jrc=journal["reorderCategories"];var prc=wpCmd["reorderCategories"];
            if(jrc==null||prc==null||jrc.GetAttribute("parentCategoryId")!=prc.GetAttribute("parentCategoryId")||jrc.GetAttribute("beforeOrder")!=prc.GetAttribute("expectedOrder")||jrc.GetAttribute("afterOrder")!=prc.GetAttribute("targetOrder"))
                throw new InvalidOperationException("Kategorie-Ursprungsjournal weicht vom unabhaengig gespeicherten Vorwaertsplan ab.");
        }else if(jOp=="reorder-organizer"){
            var jro=journal["reorderOrganizer"];var pro=wpCmd["reorderOrganizer"];
            if(jro==null||pro==null||jro.GetAttribute("categoryId")!=pro.GetAttribute("categoryId")||jro.GetAttribute("beforeOrder")!=pro.GetAttribute("expectedOrder")||jro.GetAttribute("beforeAutoSort")!=pro.GetAttribute("expectedAutoSort")||jro.GetAttribute("afterAutoSort")!=pro.GetAttribute("targetAutoSort"))
                throw new InvalidOperationException("Organizer-Ursprungsjournal weicht vom unabhaengig gespeicherten Vorwaertsplan ab.");
        }else if(jOp=="set-citation-style"){
            var jcs=journal["citationStyle"];var pcs=wpCmd["citationStyle"];
            if(jcs==null||pcs==null||jcs.GetAttribute("beforeStyleId")!=pcs.GetAttribute("expectedStyleId")||jcs.GetAttribute("afterStyleId")!=pcs.GetAttribute("targetStyleId"))
                throw new InvalidOperationException("Zitationsstil-Ursprungsjournal weicht vom unabhaengig gespeicherten Vorwaertsplan ab.");
        }else if(jOp=="assign-groups"||jOp=="assign-keywords"||jOp=="assign-categories-batch"){
            var ja=journal.SelectNodes("assignment").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("referenceId"),StringComparer.Ordinal);
            var pa=wpCmd.SelectNodes("assignment").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("referenceId"),StringComparer.Ordinal);
            if(ja.Count!=pa.Count||!new HashSet<string>(ja.Keys,StringComparer.Ordinal).SetEquals(pa.Keys))
                throw new InvalidOperationException("Tag-Ursprungsjournal-Titel weichen vom unabhaengig gespeicherten Vorwaertsplan ab.");
            foreach(var kv in pa){
                if(ja[kv.Key].GetAttribute("beforeIds")!=kv.Value.GetAttribute("expectedIds")||ja[kv.Key].GetAttribute("afterIds")!=kv.Value.GetAttribute("targetIds"))
                    throw new InvalidOperationException("Tag-Ursprungsjournal weicht vom Vorwaertsplan ab fuer Titel "+kv.Key);
            }
        }else if(jOp=="create-categories"){
            if(wpCmd.SelectNodes("path").Count<1)throw new InvalidOperationException("create-categories Vorwaertsplan ist leer.");
        }else if(jOp=="update-task"){
            var jt=journal.SelectNodes("task").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("id"),StringComparer.Ordinal);
            var pt=wpCmd.SelectNodes("task").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("id"),StringComparer.Ordinal);
            if(jt.Count!=pt.Count||!new HashSet<string>(jt.Keys,StringComparer.Ordinal).SetEquals(pt.Keys))
                throw new InvalidOperationException("Task-Ursprungsjournal-IDs weichen vom unabhaengig gespeicherten Vorwaertsplan ab.");
            foreach(var kv in pt){
                var jEl=jt[kv.Key];var pEl=kv.Value;
                if(pEl.HasAttribute("name")!=(jEl.HasAttribute("beforeName")||jEl.HasAttribute("afterName")))
                    throw new InvalidOperationException("Task-Ursprungsjournal Name-Feldmenge weicht vom Vorwaertsplan ab: "+kv.Key);
                if(pEl.HasAttribute("name")&&(jEl.GetAttribute("beforeName")!=pEl.GetAttribute("expectedName")||jEl.GetAttribute("afterName")!=pEl.GetAttribute("name")))
                    throw new InvalidOperationException("Task-Ursprungsjournal Name weicht vom Vorwaertsplan ab: "+kv.Key);
                if(pEl.HasAttribute("state")!=(jEl.HasAttribute("beforeState")||jEl.HasAttribute("afterState")))
                    throw new InvalidOperationException("Task-Ursprungsjournal State-Feldmenge weicht vom Vorwaertsplan ab: "+kv.Key);
                if(pEl.HasAttribute("state")&&(!String.Equals(jEl.GetAttribute("beforeState"),pEl.GetAttribute("expectedState"),StringComparison.OrdinalIgnoreCase)||!String.Equals(jEl.GetAttribute("afterState"),pEl.GetAttribute("state"),StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Task-Ursprungsjournal State weicht vom Vorwaertsplan ab: "+kv.Key);
                if(pEl.HasAttribute("importance")!=(jEl.HasAttribute("beforeImportance")||jEl.HasAttribute("afterImportance")))
                    throw new InvalidOperationException("Task-Ursprungsjournal Importance-Feldmenge weicht vom Vorwaertsplan ab: "+kv.Key);
                if(pEl.HasAttribute("importance")&&(!String.Equals(jEl.GetAttribute("beforeImportance"),pEl.GetAttribute("expectedImportance"),StringComparison.OrdinalIgnoreCase)||!String.Equals(jEl.GetAttribute("afterImportance"),pEl.GetAttribute("importance"),StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Task-Ursprungsjournal Importance weicht vom Vorwaertsplan ab: "+kv.Key);
                if((pEl["notes"]!=null)!=(jEl["beforeNotes"]!=null||jEl["afterNotes"]!=null))
                    throw new InvalidOperationException("Task-Ursprungsjournal Notes-Feldmenge weicht vom Vorwaertsplan ab: "+kv.Key);
                if(pEl["notes"]!=null&&(jEl["beforeNotes"]==null||jEl["afterNotes"]==null||CitaviMacro.ReadScalar(jEl["beforeNotes"])!=CitaviMacro.ReadScalar(pEl["expectedNotes"])||CitaviMacro.ReadScalar(jEl["afterNotes"])!=CitaviMacro.ReadScalar(pEl["notes"])))
                    throw new InvalidOperationException("Task-Ursprungsjournal Notes weicht vom Vorwaertsplan ab: "+kv.Key);
            }
        }
        // P1-5 (10.1-rc4): For historical RC2 attempts without nativeJournalSha256, verify restored values against wp/before snapshot!
        if(String.IsNullOrEmpty(attempt.GetAttribute("nativeJournalSha256"))){
            var wpBefore=SnapshotNode(wp);
            if(jOp=="update-task"){
                var wpTasks=EntityElements(wpBefore,"TaskItems","TaskItem","TaskItems");
                foreach(XmlElement jEl in journal.SelectNodes("task")){
                    string tid=jEl.GetAttribute("id");
                    XmlElement ot;
                    if(!wpTasks.TryGetValue(tid,out ot))throw new InvalidOperationException("Historisches Task-Journal ohne Hash-Anker: Task fehlt im Vorwaerts-Snapshot: "+tid);
                    if(jEl.HasAttribute("beforeName")&&jEl.GetAttribute("beforeName")!=ExportedScalar(ot,"Name"))
                        throw new InvalidOperationException("Historisches Task-Journal beforeName weicht vom Vorwaerts-Snapshot ab: "+tid);
                    if(jEl["beforeNotes"]!=null&&CitaviMacro.ReadScalar(jEl["beforeNotes"])!=ExportedScalar(ot,"Notes"))
                        throw new InvalidOperationException("Historisches Task-Journal beforeNotes weicht vom Vorwaerts-Snapshot ab: "+tid);
                }
            }else if(jOp=="set-citation-style"){
                var pus=wpBefore["ProjectUserSettings"];
                string jBefore=journal["citationStyle"]==null?"":journal["citationStyle"].GetAttribute("beforeStyleId");
                bool proven=pus!=null&&((pus["CitationStyleId"]!=null&&String.Equals(ExportedScalar(pus,"CitationStyleId"),jBefore,StringComparison.OrdinalIgnoreCase))||(pus["CitationStyle"]!=null&&String.Equals(ExportedScalar(pus,"CitationStyle"),jBefore,StringComparison.OrdinalIgnoreCase)));
                if(!proven)throw new InvalidOperationException("Historisches Zitationsstil-Journal ohne Hash-Anker ist im Vorwaerts-Snapshot nicht belegbar; Undo abgelehnt.");
            }
        }
    }
    internal static void ValidateCore(Project p,XmlElement plan,string projectPath,string expectedHash,string runtimeRoot,bool allowExpiredAppliedPlan,CloudWriteSafety safety=null){
        Guid id;DateTime created;
        string planVersion=plan==null?"":plan.GetAttribute("version");
        bool versionMatches=planVersion==Version||(allowExpiredAppliedPlan&&(planVersion=="10.0-rc5"||planVersion=="10.0-rc6"||planVersion=="10.0-rc7"||planVersion=="10.0-rc8"||planVersion=="10.0-rc9"||planVersion=="10.0-rc10"||planVersion=="10.0-rc11"||planVersion=="10.0-rc12"||planVersion=="10.0-rc13"||planVersion=="10.0-rc14"||planVersion=="10.0-rc15"||planVersion=="10.0-rc16"||planVersion=="10.0-rc17"||planVersion=="10.0-rc18"||planVersion=="10.0-rc19"||planVersion=="10.0-rc20"||planVersion=="10.0-rc21"||planVersion=="10.0-rc22"||planVersion=="10.0-rc23"||planVersion=="10.0-rc24"||planVersion=="10.0-rc25"||planVersion=="10.0-rc26"||planVersion=="10.1-rc1"||planVersion=="10.1-rc2"||planVersion=="10.1-rc3"||planVersion=="10.1-rc4"||planVersion=="10.1-rc5"||planVersion=="10.1-rc6"||planVersion=="10.1-rc7"||planVersion=="10.1-rc8"||planVersion=="10.1-rc9"||planVersion=="10.1-rc10"||planVersion=="10.1-rc11"||planVersion=="10.1-rc12"||planVersion=="10.1-rc13"||planVersion=="10.1-rc14"));
        if(plan==null||plan.Name!="writePlan"||plan.GetAttribute("schema")!="1"||!versionMatches||!Guid.TryParseExact(plan.GetAttribute("id"),"N",out id)||plan.GetAttribute("projectKey")!=p.Key||plan.GetAttribute("projectPath")!=projectPath||plan.GetAttribute("projectName")!=(p.Name??"")||Hash(plan)!=expectedHash||plan.SelectNodes("before/CitaviExchangeData").Count!=1||plan.SelectNodes("command").Count!=1)throw new InvalidOperationException("Plan-SHA256, Version oder Projektidentitaet abweichend.");
        DateTime now=UtcNow();
        if(!DateTime.TryParse(plan.GetAttribute("createdUtc"),null,System.Globalization.DateTimeStyles.RoundtripKind,out created)||created.Kind!=DateTimeKind.Utc||created>now||(!allowExpiredAppliedPlan&&now-created>=TimeSpan.FromHours(24)))throw new InvalidOperationException("Plan zukuenftig oder nicht juenger als 24 Stunden.");
        ReferenceIds(SnapshotNode(plan));NativeLimits(p,plan["command"],allowExpiredAppliedPlan);
        Guid session,request;if(!Guid.TryParseExact(plan.GetAttribute("originSession"),"N",out session)||!Guid.TryParseExact(plan.GetAttribute("preparationRequestId"),"N",out request)||plan.GetAttribute("sdkSaveDuringApply")!=(CloudUpload(projectPath,plan["command"])?"true":"false"))throw new InvalidOperationException("Plansitzung, Vorbereitungsauftrag oder interne Save-Angabe fehlt.");
        string op=plan["command"].GetAttribute("operation");
        // P1-3 (10.1-rc4): Every current-version highlight plan MUST bind expectedPdfSha256 before mutation.
        if(planVersion==Version&&(op=="add-pdf-highlight"||op=="create-knowledge-item")){
            foreach(XmlElement hl in plan["command"].SelectNodes(".//highlight")){
                string pSha=(hl.GetAttribute("expectedPdfSha256")??"").Trim();
                if(!System.Text.RegularExpressions.Regex.IsMatch(pSha,@"\A[a-f0-9]{64}\z"))
                    throw new InvalidOperationException("Geplanter PDF-Highlight-Auftrag erfordert ein gebundenes expectedPdfSha256.");
            }
        }
        bool undo=op=="undo"||op=="undo-persons"||op=="undo-relations"||op=="undo-knowledge"||op=="undo-organize"||op=="undo-composite";if(plan.SelectNodes("sourceJournal").Count!=(undo?1:0))throw new InvalidOperationException("Ursprungsjournal fehlt oder gehoert nicht zur Planoperation.");
        foreach(XmlElement e in plan.SelectNodes("*"))if(!new[]{"before","command","sourceJournal"}.Contains(e.Name))throw new InvalidOperationException("Unbekannter Planbereich.");
        int maxAffected=MaxAffectedReferences();
        foreach(XmlElement source in plan.SelectNodes("sourceJournal")){
            string expectedFile=ExpectedSourceJournalPath(runtimeRoot,plan["command"]);
            string actualFile=CloudAttachmentUpload.LocalPath(source.GetAttribute("file"),"source journal");
            if(!String.Equals(actualFile,expectedFile,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Ursprungsjournalpfad weicht vom erwarteten Sitzungspfad ab.");
            if(!File.Exists(actualFile))throw new InvalidOperationException("Ursprungsjournal wurde veraendert.");
            string actualJournalSha;
            var journal=ReadAndParseBoundedXml(actualFile,out actualJournalSha);
            if(actualJournalSha!=source.GetAttribute("sha256"))throw new InvalidOperationException("Ursprungsjournal wurde veraendert.");
            bool pathMatches=String.Equals(journal.GetAttribute("projectPath"),projectPath,projectPath.StartsWith("cloud:",StringComparison.Ordinal)?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase);
            if(journal.GetAttribute("state")!="applied"||journal.GetAttribute("projectKey")!=p.Key||!pathMatches||journal.GetAttribute("requestId")!=plan["command"].GetAttribute("undoRequestId"))throw new InvalidOperationException("Ursprungsjournal passt nicht zum Projekt, ist nicht angewendet oder hat abweichende requestId.");
            if(op=="undo"){
                int maxFields=MaxFieldChanges();var changeNodes=journal.SelectNodes("change").Cast<XmlElement>().ToArray();
                if(journal.Name!="journal"||changeNodes.Length<1||changeNodes.Length>maxFields)throw new InvalidOperationException("Ruecknahme erfordert 1 bis "+maxFields+" Feldaenderungen.");
                var distinctUndoRefs=new HashSet<string>(changeNodes.Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);
                if(distinctUndoRefs.Count<1||distinctUndoRefs.Count>maxAffected)throw new InvalidOperationException("Feld-Ruecknahme ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+") Anzahl "+distinctUndoRefs.Count+", Grenze "+maxAffected+".");
            }else if(op=="undo-persons"){
                if(journal.Name!="personJournal")throw new InvalidOperationException("Personen-Ursprungsjournal erwartet.");
                int personAffected=journal.SelectNodes("before/state/references/reference").Count;
                if(personAffected>maxAffected)throw new InvalidOperationException("Personen-Ruecknahme ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+") Anzahl "+personAffected+", Grenze "+maxAffected+".");
                VerifyUndoPersonsOrigin(journal,actualJournalSha,safety);
            }else if(op=="undo-knowledge"){
                if(journal.Name!="knowledgeJournal"||journal.GetAttribute("operation")!="update-knowledge-item")throw new InvalidOperationException("Nur update-knowledge-item-Journale sind ueber undo-knowledge ruecknehmbar (kein Undo von Undo).");
                var uNodes=journal.SelectNodes("update").Cast<XmlElement>().ToArray();
                if(uNodes.Length<1||uNodes.Length>20||uNodes.Length>maxAffected)throw new InvalidOperationException("Wissens-Ruecknahme ueberschreitet Obergrenze (1 bis "+Math.Min(20,maxAffected)+").");
                VerifyUndoKnowledgeOrigin(journal,actualJournalSha,safety);
            }else if(op=="undo-organize"){
                string jOp=journal.GetAttribute("operation");
                if(journal.Name!="organizeJournal"||jOp=="undo-organize"||!new[]{"reorder-categories","reorder-organizer","set-citation-style","assign-groups","assign-keywords","assign-categories-batch","create-categories","update-task"}.Contains(jOp))throw new InvalidOperationException("Organisationsjournal ist nicht ruecknehmbar: "+jOp);
                VerifyUndoOrganizeOrigin(journal,actualJournalSha,safety,maxAffected,MaxCategoryActions());
            }else if(op=="undo-composite"){
                VerifyUndoCompositeOrigin(p,journal,actualJournalSha,projectPath,runtimeRoot,safety);
            }else{
                if(journal.Name!="relationJournal")throw new InvalidOperationException("Relations-Ursprungsjournal erwartet.");
                string jOp=journal.GetAttribute("operation");
                int relAffected=CitaviRelations.ParticipatingReferenceCount((XmlElement)journal.SelectSingleNode("before/state"));
                if(jOp=="set-publishers"&&relAffected>MaxFieldChanges())throw new InvalidOperationException("MaxFieldChanges überschritten.");if((relAffected<1&&!CitaviRelations.IsCatalogue(jOp))||relAffected>maxAffected)throw new InvalidOperationException("Relations-Ruecknahme ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis "+maxAffected+") Anzahl "+relAffected+", Grenze "+maxAffected+".");
                if(CitaviRelations.IsCatalogue(jOp)){
                if(safety==null)throw new InvalidOperationException("Stammdatenbeleg ohne Sicherheitsbindung.");
                safety.VerifyRecordedNativeJournal(journal.GetAttribute("requestId"),actualJournalSha,true);
                if(jOp=="create-periodical"&&!allowExpiredAppliedPlan)CitaviRelations.VerifyCreatedPeriodical(p,journal);
            }
            VerifyUndoRelationsOrigin(journal,safety);
            }
        }
    }
    static IDisposable SourceJournalLease(XmlElement plan,string runtimeRoot){
        var nodes=plan.SelectNodes("sourceJournal");if(nodes.Count==0)return null;if(nodes.Count!=1)throw new InvalidOperationException("Mehrdeutiges Ursprungsjournal.");var source=(XmlElement)nodes[0];
        string expectedFile=ExpectedSourceJournalPath(runtimeRoot,plan["command"]);
        string actualFile=CloudAttachmentUpload.LocalPath(source.GetAttribute("file"),"source journal");
        if(!String.Equals(actualFile,expectedFile,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Ursprungsjournalpfad weicht vom erwarteten Sitzungspfad ab.");
        var file=new FileStream(actualFile,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{using(var hash=System.Security.Cryptography.SHA256.Create())if(BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant()!=source.GetAttribute("sha256"))throw new InvalidOperationException("Ursprungsjournal wurde geaendert.");return file;}catch{file.Dispose();throw;}
    }
    internal static bool TryParseUtcTimestamp(string raw,out DateTime utc){
        utc=DateTime.MinValue;
        if(String.IsNullOrWhiteSpace(raw))return false;
        string s=raw.Trim();
        bool explicitUtc=s.EndsWith("Z",StringComparison.OrdinalIgnoreCase)||s.EndsWith("+00:00",StringComparison.Ordinal)||s.EndsWith("-00:00",StringComparison.Ordinal);
        if(!explicitUtc)return false;
        DateTimeOffset dto;
        if(!DateTimeOffset.TryParse(s,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out dto))return false;
        if(dto.Offset!=TimeSpan.Zero)return false;
        utc=DateTime.SpecifyKind(dto.UtcDateTime,DateTimeKind.Utc);
        return true;
    }
    internal static void RequireArchiveFreshness(XmlElement proof,DateTime now,bool isBeginSave=false){
        if(proof==null||proof.Name!="archiveEvidence")throw new InvalidOperationException("Gepruefter passender Archivbeleg fehlt.");
        DateTime created,inspected;
        if(!TryParseUtcTimestamp(proof.GetAttribute("archiveCreatedUtc"),out created)||!TryParseUtcTimestamp(proof.GetAttribute("inspectedUtc"),out inspected)||created>now||inspected>now||inspected<created)
            throw new InvalidOperationException("Archiv/Pruefbeleg hat ungueltige oder zukuenftige Zeitstempel.");
        if(now-created>=TimeSpan.FromHours(24)||now-inspected>=TimeSpan.FromHours(24))
            throw new InvalidOperationException(isBeginSave?"Archivbeleg nicht juenger als 24 Stunden; frisches Archiv erstellen und bei save mitliefern.":"Archiv/Pruefbeleg zukuenftig oder nicht juenger als 24 Stunden.");
    }
    internal static void RequireActiveArchiveFreshness(){
        if(activeApplyArchiveEvidence==null)throw new InvalidOperationException("Gepruefter passender Archivbeleg fehlt.");
        RequireArchiveFreshness(activeApplyArchiveEvidence,UtcNow(),false);
    }
    static ushort ReadU16(byte[] b,int o){return (ushort)(b[o]|(b[o+1]<<8));}
    static uint ReadU32(byte[] b,int o){return (uint)(b[o]|(b[o+1]<<8)|(b[o+2]<<16)|(b[o+3]<<24));}
    static ulong ReadU64(byte[] b,int o){return (ulong)ReadU32(b,o)|((ulong)ReadU32(b,o+4)<<32);}
    static void ReadExact(Stream s,byte[] buf,int count){
        int offset=0;
        while(offset<count){int n=s.Read(buf,offset,count-offset);if(n<=0)throw new InvalidOperationException("ZIP-Archiv unerwartet abgeschnitten.");offset+=n;}
    }
    sealed class BoundedReadStream:Stream {
        readonly Stream inner;long remaining;
        public BoundedReadStream(Stream inner,long length){this.inner=inner;this.remaining=length;}
        public override bool CanRead{get{return true;}}
        public override bool CanSeek{get{return false;}}
        public override bool CanWrite{get{return false;}}
        public override long Length{get{throw new NotSupportedException();}}
        public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
        public override void Flush(){}
        public override int Read(byte[] buffer,int offset,int count){
            if(remaining<=0||count<=0)return 0;
            int toRead=(int)Math.Min(count,remaining);
            int n=inner.Read(buffer,offset,toRead);
            if(n>0)remaining-=n;
            return n;
        }
        public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
        public override void SetLength(long value){throw new NotSupportedException();}
        public override void Write(byte[] buffer,int offset,int count){throw new NotSupportedException();}
    }
    static byte[] ReadZipEntryData(Stream stream,long localHeaderOffset,ushort method,long compSize,int maxBytes,bool requireFull){
        if(localHeaderOffset<0||stream.Length<30||localHeaderOffset>stream.Length-30||compSize<0)throw new InvalidOperationException("Ungueltiger ZIP-Eintragsoffset.");
        stream.Position=localHeaderOffset;
        var lfh=new byte[30];ReadExact(stream,lfh,30);
        if(ReadU32(lfh,0)!=0x04034B50u)throw new InvalidOperationException("Ungueltiger ZIP-Local-Header.");
        if((ReadU16(lfh,6)&0x0001)!=0)throw new InvalidOperationException("Verschluesselter ZIP-Eintrag ist nicht zulaessig.");
        int nameLen=ReadU16(lfh,26),extraLen=ReadU16(lfh,28);
        long dataOffset=localHeaderOffset+30L+nameLen+extraLen;
        if(dataOffset<localHeaderOffset+30L||dataOffset>stream.Length||compSize>stream.Length-dataOffset)throw new InvalidOperationException("ZIP-Eintragsdaten ausserhalb der Dateigrenzen.");
        stream.Position=dataOffset;
        var slice=new BoundedReadStream(stream,compSize);
        Stream reader=method==0?(Stream)slice:(method==8?(Stream)new System.IO.Compression.DeflateStream(slice,System.IO.Compression.CompressionMode.Decompress,true):null);
        if(reader==null)throw new InvalidOperationException("Nicht unterstuetzte ZIP-Kompressionsmethode: "+method);
        using(reader){
            using(var ms=new MemoryStream()){
                var buf=new byte[Math.Min(4096,Math.Max(64,maxBytes+1))];
                int total=0;
                while(true){
                    int want=requireFull?Math.Min(buf.Length,(maxBytes+1)-total):Math.Min(buf.Length,maxBytes-total);
                    if(want<=0)break;
                    int n=reader.Read(buf,0,want);
                    if(n<=0)break;
                    total+=n;
                    if(requireFull&&total>maxBytes)throw new InvalidOperationException("ZIP-Eintrag ueberschreitet die zulaessige Groesse.");
                    ms.Write(buf,0,n);
                }
                return ms.ToArray();
            }
        }
    }
    sealed class StrictJsonParser {
        readonly string text;
        int pos;
        public StrictJsonParser(string text){this.text=text??"";this.pos=0;}
        void SkipWs(){while(pos<text.Length&&(text[pos]==' '||text[pos]=='\t'||text[pos]=='\r'||text[pos]=='\n'))pos++;}
        static int HexDigit(char ch){
            if(ch>='0'&&ch<='9')return ch-'0';
            if(ch>='a'&&ch<='f')return ch-'a'+10;
            if(ch>='A'&&ch<='F')return ch-'A'+10;
            throw new InvalidOperationException("Ungueltige Unicode-Escape-Sequenz in ArchiveInfo.json.");
        }
        string ParseString(){
            if(pos>=text.Length||text[pos]!='"')throw new InvalidOperationException("JSON-String in ArchiveInfo.json erwartet.");
            pos++;
            var sb=new StringBuilder();
            while(pos<text.Length){
                char c=text[pos++];
                if(c=='"')return sb.ToString();
                if(c<0x20)throw new InvalidOperationException("Unmaskiertes Steuerzeichen in ArchiveInfo.json.");
                if(c!='\\'){sb.Append(c);continue;}
                if(pos>=text.Length)throw new InvalidOperationException("Abgeschnittene Escape-Sequenz in ArchiveInfo.json.");
                char esc=text[pos++];
                if(esc=='"'||esc=='\\'||esc=='/')sb.Append(esc);
                else if(esc=='b')sb.Append('\b');
                else if(esc=='f')sb.Append('\f');
                else if(esc=='n')sb.Append('\n');
                else if(esc=='r')sb.Append('\r');
                else if(esc=='t')sb.Append('\t');
                else if(esc=='u'){
                    if(pos+4>text.Length)throw new InvalidOperationException("Abgeschnittene \\u-Escape-Sequenz in ArchiveInfo.json.");
                    int code=(HexDigit(text[pos])<<12)|(HexDigit(text[pos+1])<<8)|(HexDigit(text[pos+2])<<4)|HexDigit(text[pos+3]);
                    pos+=4;
                    sb.Append((char)code);
                }else throw new InvalidOperationException("Unbekannte Escape-Sequenz in ArchiveInfo.json.");
            }
            throw new InvalidOperationException("Unvollstaendiger JSON-String in ArchiveInfo.json.");
        }
        void ExpectLiteral(string lit){
            if(pos+lit.Length>text.Length||String.CompareOrdinal(text,pos,lit,0,lit.Length)!=0)throw new InvalidOperationException("Ungueltiges JSON-Literal in ArchiveInfo.json.");
            pos+=lit.Length;
        }
        void ParseNumber(){
            if(pos<text.Length&&text[pos]=='-')pos++;
            if(pos>=text.Length)throw new InvalidOperationException("Ungueltige JSON-Zahl in ArchiveInfo.json.");
            if(text[pos]=='0'){pos++;}
            else if(text[pos]>='1'&&text[pos]<='9'){while(pos<text.Length&&text[pos]>='0'&&text[pos]<='9')pos++;}
            else throw new InvalidOperationException("Ungueltige JSON-Zahl in ArchiveInfo.json.");
            if(pos<text.Length&&text[pos]=='.'){
                pos++;
                if(pos>=text.Length||text[pos]<'0'||text[pos]>'9')throw new InvalidOperationException("Ungueltige Nachkommastelle in ArchiveInfo.json.");
                while(pos<text.Length&&text[pos]>='0'&&text[pos]<='9')pos++;
            }
            if(pos<text.Length&&(text[pos]=='e'||text[pos]=='E')){
                pos++;
                if(pos<text.Length&&(text[pos]=='+'||text[pos]=='-'))pos++;
                if(pos>=text.Length||text[pos]<'0'||text[pos]>'9')throw new InvalidOperationException("Ungueltiger Exponent in ArchiveInfo.json.");
                while(pos<text.Length&&text[pos]>='0'&&text[pos]<='9')pos++;
            }
        }
        void ParseArray(int depth){
            if(depth>32)throw new InvalidOperationException("JSON-Verschachtelung in ArchiveInfo.json zu tief.");
            pos++;SkipWs();
            if(pos<text.Length&&text[pos]==']'){pos++;return;}
            while(true){
                ParseValue(depth+1);SkipWs();
                if(pos<text.Length&&text[pos]==','){pos++;SkipWs();continue;}
                if(pos<text.Length&&text[pos]==']'){pos++;return;}
                throw new InvalidOperationException("Ungueltiges JSON-Array in ArchiveInfo.json.");
            }
        }
        void ParseObject(int depth,Dictionary<string,string> topStrings,Dictionary<string,string> topNumbers=null){
            if(depth>32)throw new InvalidOperationException("JSON-Verschachtelung in ArchiveInfo.json zu tief.");
            if(pos>=text.Length||text[pos]!='{')throw new InvalidOperationException("JSON-Objekt in ArchiveInfo.json erwartet.");
            pos++;SkipWs();
            var seen=new HashSet<string>(StringComparer.Ordinal);
            if(pos<text.Length&&text[pos]=='}'){pos++;return;}
            while(true){
                string k=ParseString();
                if(!seen.Add(k))throw new InvalidOperationException("Doppelter JSON-Schluessel in ArchiveInfo.json: "+k);
                SkipWs();
                if(pos>=text.Length||text[pos]!=':')throw new InvalidOperationException("Doppelpunkt in ArchiveInfo.json erwartet.");
                pos++;SkipWs();
                if(topStrings!=null&&k=="CacheFilePath"&&(pos>=text.Length||(text[pos]!='"'&&text[pos]!='n')))
                    throw new InvalidOperationException("Ungueltiger CacheFilePath-Typ in Location.Address JSON.");
                if(topStrings!=null&&pos<text.Length&&text[pos]=='"'){
                    topStrings[k]=ParseString();
                }else if(topNumbers!=null&&pos<text.Length&&(text[pos]=='-'||(text[pos]>='0'&&text[pos]<='9'))){
                    int start=pos;
                    ParseNumber();
                    topNumbers[k]=text.Substring(start,pos-start);
                }else{
                    ParseValue(depth+1);
                }
                SkipWs();
                if(pos<text.Length&&text[pos]==','){pos++;SkipWs();continue;}
                if(pos<text.Length&&text[pos]=='}'){pos++;return;}
                throw new InvalidOperationException("Ungueltiges JSON-Objekt in ArchiveInfo.json.");
            }
        }
        void ParseValue(int depth){
            SkipWs();
            if(pos>=text.Length)throw new InvalidOperationException("Unerwartetes Ende von ArchiveInfo.json.");
            char c=text[pos];
            if(c=='"')ParseString();
            else if(c=='{')ParseObject(depth,null);
            else if(c=='[')ParseArray(depth);
            else if(c=='t')ExpectLiteral("true");
            else if(c=='f')ExpectLiteral("false");
            else if(c=='n')ExpectLiteral("null");
            else if(c=='-'||(c>='0'&&c<='9'))ParseNumber();
            else throw new InvalidOperationException("Ungueltiges JSON-Zeichen in ArchiveInfo.json.");
        }
        public static Dictionary<string,string> ParseTopLevelStrings(byte[] bytes,Dictionary<string,string> numbers=null){
            if(bytes==null||bytes.Length==0||bytes.Length>65536)throw new InvalidOperationException("ArchiveInfo.json ueberschreitet 64 KiB oder ist leer.");
            int offset=(bytes.Length>=3&&bytes[0]==0xEF&&bytes[1]==0xBB&&bytes[2]==0xBF)?3:0;
            string json=new UTF8Encoding(false,true).GetString(bytes,offset,bytes.Length-offset);
            var parser=new StrictJsonParser(json);
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            parser.SkipWs();
            parser.ParseObject(0,result,numbers);
            parser.SkipWs();
            if(parser.pos!=parser.text.Length)throw new InvalidOperationException("Unerwartete Zeichen nach JSON-Objekt in ArchiveInfo.json.");
            return result;
        }
    }
    static readonly uint[] Crc32Table=BuildCrc32Table();
    static uint[] BuildCrc32Table(){
        var t=new uint[256];
        for(uint i=0;i<256;i++){
            uint c=i;
            for(int k=0;k<8;k++)c=(c&1)!=0?(0xEDB88320u^(c>>1)):(c>>1);
            t[i]=c;
        }
        return t;
    }
    static ushort ReadBeU16(byte[] b,int o){return (ushort)((b[o]<<8)|b[o+1]);}
    static uint ReadBeU32(byte[] b,int o){return ((uint)b[o]<<24)|((uint)b[o+1]<<16)|((uint)b[o+2]<<8)|b[o+3];}
    static byte[] VerifyZipEntryCrcAndRead(Stream stream,long localHeaderOffset,ushort method,long compSize,long expectedUncompSize,uint expectedCrc,int maxCaptureBytes,bool capture,out string sha256Hex){
        sha256Hex="";
        if(localHeaderOffset<0||stream.Length<30||localHeaderOffset>stream.Length-30||compSize<0||expectedUncompSize<0)
            throw new InvalidOperationException("Ungueltiger ZIP-Eintragsoffset oder Groesse.");
        if(capture&&expectedUncompSize>maxCaptureBytes)
            throw new InvalidOperationException("ZIP-Eintrag ueberschreitet die zulassige Groesse ("+maxCaptureBytes+" Bytes).");
        stream.Position=localHeaderOffset;
        var lfh=new byte[30];ReadExact(stream,lfh,30);
        if(ReadU32(lfh,0)!=0x04034B50u)throw new InvalidOperationException("Ungueltiger ZIP-Local-Header.");
        if((ReadU16(lfh,6)&0x0001)!=0)throw new InvalidOperationException("Verschluesselter ZIP-Eintrag ist nicht zulaessig.");
        int nameLen=ReadU16(lfh,26),extraLen=ReadU16(lfh,28);
        long dataOffset=localHeaderOffset+30L+nameLen+extraLen;
        if(dataOffset<localHeaderOffset+30L||dataOffset>stream.Length||compSize>stream.Length-dataOffset)
            throw new InvalidOperationException("ZIP-Eintragsdaten ausserhalb der Dateigrenzen.");
        stream.Position=dataOffset;
        var slice=new BoundedReadStream(stream,compSize);
        Stream src;
        if(method==0)src=slice;
        else if(method==8)src=new System.IO.Compression.DeflateStream(slice,System.IO.Compression.CompressionMode.Decompress,false);
        else throw new InvalidOperationException("Nicht unterstuetzte ZIP-Kompression: "+method);
        using(src)
        using(var sha=System.Security.Cryptography.SHA256.Create()){
            var ms=capture?new MemoryStream((int)Math.Min(expectedUncompSize,65536L)):null;
            try{
                var buf=new byte[65536];
                uint crc=0xFFFFFFFFu;
                long total=0;
                int n;
                while((n=src.Read(buf,0,buf.Length))>0){
                    total+=n;
                    if(total>expectedUncompSize)throw new InvalidOperationException("ZIP-Eintrag ist groesser als im Central Directory deklariert.");
                    if(capture&&total>maxCaptureBytes)throw new InvalidOperationException("ZIP-Eintrag ueberschreitet die zulaessige Groesse.");
                    for(int i=0;i<n;i++)crc=Crc32Table[(crc^buf[i])&0xFF]^(crc>>8);
                    sha.TransformBlock(buf,0,n,null,0);
                    if(ms!=null)ms.Write(buf,0,n);
                }
                if(total!=expectedUncompSize)throw new InvalidOperationException("ZIP-Eintragsgroesse weicht vom Central Directory ab.");
                uint actualCrc=crc^0xFFFFFFFFu;
                if(actualCrc!=expectedCrc)throw new InvalidOperationException("ZIP-CRC32-Pruefung fehlgeschlagen.");
                sha.TransformFinalBlock(new byte[0],0,0);
                sha256Hex=BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
                return ms==null?null:ms.ToArray();
            }finally{if(ms!=null)ms.Dispose();}
        }
    }
    static long ReadSqliteVarint(byte[] b,ref int pos,int end){
        long val=0;
        for(int i=0;i<9;i++){
            if(pos>=end)throw new InvalidOperationException("SQLite-Varint unerwartet abgeschnitten.");
            byte cur=b[pos++];
            if(i==8){val=(val<<8)|cur;return val;}
            val=(val<<7)|(uint)(cur&0x7F);
            if((cur&0x80)==0)return val;
        }
        return val;
    }
    static byte[] ReadSqliteCellPayload(byte[] db,int pageSize,int usableSize,int pageCount,int payloadOff,int payloadLen,int maxLocal,int minLocal){
        if(payloadLen<0||payloadLen>16777216)throw new InvalidOperationException("Ungueltige SQLite-Zellenlaenge.");
        if(payloadLen<=maxLocal){
            if(payloadOff<0||payloadOff+payloadLen>db.Length)throw new InvalidOperationException("SQLite-Zelle ausserhalb der Seite.");
            var res=new byte[payloadLen];Buffer.BlockCopy(db,payloadOff,res,0,payloadLen);return res;
        }
        int k=minLocal+((payloadLen-minLocal)%(usableSize-4));
        int localLen=(k<=maxLocal)?k:minLocal;
        if(localLen<0||payloadOff+localLen+4>db.Length)throw new InvalidOperationException("SQLite-Overflow-Zeiger ausserhalb der Seite.");
        var outBuf=new byte[payloadLen];
        Buffer.BlockCopy(db,payloadOff,outBuf,0,localLen);
        int written=localLen;
        int nextPage=(int)ReadBeU32(db,payloadOff+localLen);
        int hops=0;
        while(written<payloadLen){
            if(nextPage<1||nextPage>pageCount||++hops>pageCount)throw new InvalidOperationException("Ungueltiger oder zyklischer SQLite-Overflow-Verweis.");
            int ovOff=(nextPage-1)*pageSize;
            int chunk=Math.Min(payloadLen-written,usableSize-4);
            Buffer.BlockCopy(db,ovOff+4,outBuf,written,chunk);
            written+=chunk;
            nextPage=(int)ReadBeU32(db,ovOff);
        }
        return outBuf;
    }
    static object[] DecodeSqliteRecord(byte[] payload,int maxCols,Encoding textEnc){
        int pos=0,end=payload.Length;
        int hdrLen=(int)ReadSqliteVarint(payload,ref pos,end);
        if(hdrLen<1||hdrLen>end)throw new InvalidOperationException("Ungueltiger SQLite-Record-Header.");
        var types=new List<long>();
        while(pos<hdrLen)types.Add(ReadSqliteVarint(payload,ref pos,hdrLen));
        int take=maxCols>0?Math.Min(types.Count,maxCols):types.Count;
        var cols=new object[take];
        int dataPos=hdrLen;
        for(int i=0;i<take;i++){
            long st=types[i];
            if(st==0){cols[i]=null;}
            else if(st>=1&&st<=6){
                int len=st==5?6:(st==6?8:(int)st);
                if(dataPos+len>end)throw new InvalidOperationException("SQLite-Integer abgeschnitten.");
                long v=(payload[dataPos]&0x80)!=0?-1L:0L;
                for(int j=0;j<len;j++)v=(v<<8)|payload[dataPos+j];
                cols[i]=v;dataPos+=len;
            }else if(st==7){
                if(dataPos+8>end)throw new InvalidOperationException("SQLite-Float abgeschnitten.");
                var fb=new byte[8];Buffer.BlockCopy(payload,dataPos,fb,0,8);
                if(BitConverter.IsLittleEndian)Array.Reverse(fb);
                cols[i]=BitConverter.ToDouble(fb,0);dataPos+=8;
            }else if(st==8){cols[i]=0L;}
            else if(st==9){cols[i]=1L;}
            else if(st>=12&&(st&1)==0){
                int len=(int)((st-12)/2);
                if(dataPos+len>end)throw new InvalidOperationException("SQLite-Blob abgeschnitten.");
                var blob=new byte[len];Buffer.BlockCopy(payload,dataPos,blob,0,len);
                cols[i]=blob;dataPos+=len;
            }else if(st>=13&&(st&1)==1){
                int len=(int)((st-13)/2);
                if(dataPos+len>end)throw new InvalidOperationException("SQLite-Text abgeschnitten.");
                cols[i]=(textEnc??Encoding.UTF8).GetString(payload,dataPos,len);dataPos+=len;
            }else{
                throw new InvalidOperationException("Unbekannter SQLite-SerialType: "+st);
            }
        }
        return cols;
    }
    static void WalkSqliteTableBTree(byte[] db,int pageSize,int usableSize,int pageCount,int rootPage,int maxCols,Encoding textEnc,Action<object[]> onRow){
        if(rootPage<1||rootPage>pageCount)throw new InvalidOperationException("Ungueltige SQLite-Wurzelseite: "+rootPage);
        var stack=new Stack<int>();
        var visited=new HashSet<int>();
        stack.Push(rootPage);
        int maxLocal=usableSize-35;
        int minLocal=((usableSize-12)*32/255)-23;
        while(stack.Count>0){
            int pageNum=stack.Pop();
            if(pageNum<1||pageNum>pageCount||!visited.Add(pageNum))throw new InvalidOperationException("Ungueltige oder zyklische SQLite-BTree-Seite: "+pageNum);
            int pageOff=(pageNum-1)*pageSize;
            int hdrOff=(pageNum==1)?100:pageOff;
            byte pageType=db[hdrOff];
            int cellCount=ReadBeU16(db,hdrOff+3);
            if(pageType==0x05){
                int rightChild=(int)ReadBeU32(db,hdrOff+8);
                stack.Push(rightChild);
                int ptrBase=hdrOff+12;
                for(int i=cellCount-1;i>=0;i--){
                    int cellPtr=ReadBeU16(db,ptrBase+i*2);
                    int leftChild=(int)ReadBeU32(db,pageOff+cellPtr);
                    stack.Push(leftChild);
                }
            }else if(pageType==0x0D){
                int ptrBase=hdrOff+8;
                for(int i=0;i<cellCount;i++){
                    int cellPtr=ReadBeU16(db,ptrBase+i*2);
                    int pos=pageOff+cellPtr;
                    int pageEnd=pageOff+usableSize;
                    int payloadLen=(int)ReadSqliteVarint(db,ref pos,pageEnd);
                    ReadSqliteVarint(db,ref pos,pageEnd); // rowid
                    var payload=ReadSqliteCellPayload(db,pageSize,usableSize,pageCount,pos,payloadLen,maxLocal,minLocal);
                    onRow(DecodeSqliteRecord(payload,maxCols,textEnc));
                }
            }else{
                throw new InvalidOperationException("Unerwarteter SQLite-Tabellen-Seitentyp: 0x"+pageType.ToString("X2"));
            }
        }
    }
    static int FindSqliteColumnIndex(string createSql,string targetCol){
        if(String.IsNullOrWhiteSpace(createSql))return -1;
        int open=createSql.IndexOf('(');
        int close=createSql.LastIndexOf(')');
        if(open<0||close<=open)return -1;
        string body=createSql.Substring(open+1,close-open-1);
        var parts=new List<string>();
        int depth=0,start=0;bool inSq=false,inDq=false,inBr=false;
        for(int i=0;i<body.Length;i++){
            char c=body[i];
            if(inSq){if(c=='\'')inSq=false;continue;}
            if(inDq){if(c=='"')inDq=false;continue;}
            if(inBr){if(c==']')inBr=false;continue;}
            if(c=='\'')inSq=true;
            else if(c=='"')inDq=true;
            else if(c=='[')inBr=true;
            else if(c=='(')depth++;
            else if(c==')'&&depth>0)depth--;
            else if(c==','&&depth==0){parts.Add(body.Substring(start,i-start));start=i+1;}
        }
        if(start<body.Length)parts.Add(body.Substring(start));
        int colIdx=0;
        foreach(string rawPart in parts){
            string p=rawPart.Trim();
            if(p.Length==0)continue;
            string upper=p.ToUpperInvariant();
            if(upper.StartsWith("PRIMARY ",StringComparison.Ordinal)||upper.StartsWith("CONSTRAINT ",StringComparison.Ordinal)||
               upper.StartsWith("FOREIGN ",StringComparison.Ordinal)||upper.StartsWith("UNIQUE",StringComparison.Ordinal)||
               upper.StartsWith("CHECK",StringComparison.Ordinal))continue;
            string ident;
            if(p[0]=='['&&p.IndexOf(']')>1)ident=p.Substring(1,p.IndexOf(']')-1);
            else if(p[0]=='"'&&p.IndexOf('"',1)>1)ident=p.Substring(1,p.IndexOf('"',1)-1);
            else if(p[0]=='`'&&p.IndexOf('`',1)>1)ident=p.Substring(1,p.IndexOf('`',1)-1);
            else{
                int sp=0;while(sp<p.Length&&!Char.IsWhiteSpace(p[sp])&&p[sp]!='(')sp++;
                ident=p.Substring(0,sp);
            }
            if(String.Equals(ident,targetCol,StringComparison.OrdinalIgnoreCase))return colIdx;
            colIdx++;
        }
        return -1;
    }
    static string ParseSqliteGuid(object val,string label){
        if(val is byte[]){
            var b=(byte[])val;
            if(b.Length!=16)throw new InvalidOperationException("SQLite-GUID-Blob ungueltig in "+label);
            return new Guid(b).ToString("D");
        }
        if(val is string){
            Guid g;
            if(!Guid.TryParseExact(((string)val).Trim(),"D",out g))throw new InvalidOperationException("SQLite-GUID-Text ungueltig in "+label);
            return g.ToString("D");
        }
        throw new InvalidOperationException("SQLite-GUID fehlt oder ungueltiger Typ in "+label);
    }
    static string SqliteColStr(object[] row,int col){
        if(col<0||row==null||col>=row.Length||row[col]==null)return "";
        if(row[col] is string)return (string)row[col];
        return Convert.ToString(row[col],System.Globalization.CultureInfo.InvariantCulture)??"";
    }
    static long SqliteColInt(object[] row,int col,long defVal=0){
        if(col<0||row==null||col>=row.Length||row[col]==null)return defVal;
        if(row[col] is long)return (long)row[col];
        long v;if(Int64.TryParse(Convert.ToString(row[col],System.Globalization.CultureInfo.InvariantCulture),System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out v))return v;
        return defVal;
    }
    // P0 (10.1-rc10): Require an actual stored SQLite INTEGER (serial types 1..6, 8, 9); reject NULL, REAL (double), TEXT and BLOB!
    static long SqliteColStrictInt(object[] row,int col,string label){
        if(col<0||row==null||col>=row.Length||row[col]==null)
            throw new InvalidOperationException(label+" ist NULL (kein gespeicherter SQLite-Integer).");
        if(row[col] is long)return (long)row[col];
        throw new InvalidOperationException(label+" ist kein gespeicherter SQLite-Integer (Typ="+row[col].GetType().Name+").");
    }
    static long ParseSqliteEnumInt(string raw,Type enumType,long defaultVal){
        if(String.IsNullOrWhiteSpace(raw))return defaultVal;
        string t=raw.Trim();
        long v;
        if(Int64.TryParse(t,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out v))return v;
        if(enumType!=null){
            try{return Convert.ToInt64(Enum.Parse(enumType,t,true),System.Globalization.CultureInfo.InvariantCulture);}catch{}
        }
        throw new InvalidOperationException("Unbekannter Enum-Wert im Snapshot fuer Archivabgleich: "+raw);
    }
    static string MapReferenceFieldToSqliteCol(string field){
        if(field=="Doi")return "DOI";
        if(field=="Isbn")return "ISBN";
        if(field=="PubMedId")return "PubMedID";
        if(field=="ArXivId")return "ArXivID";
        return field;
    }
    static string MapReferenceFieldXmlAlias(string field){
        if(field=="Doi")return "DOI";
        if(field=="Isbn")return "ISBN";
        if(field=="PubMedId")return "PubMedID";
        if(field=="ArXivId")return "ArXivID";
        return null;
    }
    static void ParseAddressFields(string raw,out Dictionary<string,string> strs,out Dictionary<string,string> nums){
        strs=new Dictionary<string,string>(StringComparer.Ordinal);
        nums=new Dictionary<string,string>(StringComparer.Ordinal);
        if(String.IsNullOrWhiteSpace(raw))return;
        strs=StrictJsonParser.ParseTopLevelStrings(Encoding.UTF8.GetBytes(raw),nums);
    }
    // Citavi may omit an unset style in XML but persist Guid.Empty in SQLite.
    // Keep non-GUID values distinct from an unset style, including parse failures.
    static string NormalizeArchiveStyleId(string value){
        Guid id;
        if(!Guid.TryParse(value,out id))return value??"";
        return id==Guid.Empty?"":id.ToString("D");
    }

    static void VerifySqliteArchiveContent(byte[] db,XmlElement expectedSnapshot,XmlElement plan,Dictionary<string,Tuple<long,string>> zipAttachments,string runtimeRoot){
        if(db==null||db.Length<512)throw new InvalidOperationException("Archivdatenbank (.ctv6) ist zu klein fuer eine gueltige SQLite-Datenbank.");
        for(int i=0;i<16;i++)if(db[i]!=SqliteHeader[i])throw new InvalidOperationException("Archivdatenbank (.ctv6) hat keinen gueltigen SQLite-Header.");
        int pageSize=ReadBeU16(db,16);if(pageSize==1)pageSize=65536;
        if(pageSize<512||pageSize>65536||(pageSize&(pageSize-1))!=0)throw new InvalidOperationException("Ungueltige SQLite-Seitengroesse: "+pageSize);
        int reserved=db[20];
        int usableSize=pageSize-reserved;
        if(usableSize<480||db.Length%pageSize!=0)throw new InvalidOperationException("Ungueltige SQLite-Dateigeometrie.");
        int pageCount=db.Length/pageSize;
        int hdrPages=(int)ReadBeU32(db,28);
        if(hdrPages!=0&&hdrPages!=pageCount)throw new InvalidOperationException("SQLite-Seitenzahl weicht von Dateigroesse ab.");
        // P1-UTF16LE (10.1-rc5): Read SQLite database text encoding from header bytes 56..59 (1=UTF-8, 2=UTF-16LE, 3=UTF-16BE).
        // Real Citavi 7 .ctv6 databases use UTF-16LE (2).
        uint encCode=ReadBeU32(db,56);
        Encoding textEnc=encCode==1u?Encoding.UTF8:(encCode==2u?Encoding.Unicode:(encCode==3u?Encoding.BigEndianUnicode:null));
        if(textEnc==null)throw new InvalidOperationException("Unbekannte SQLite-Textkodierung im Archivheader: "+encCode);
        // P0 (10.1-rc11): Fail closed on EVERY SQLite row with physically fewer fields than requiredCols (SQLite section 2.1 ALTER TABLE / omitted trailing column); NEVER skip a row!
        Action<string,int,int,Action<object[]>> walkStrictTable=delegate(string tblLabel,int rp,int reqCols,Action<object[]> cb){
            WalkSqliteTableBTree(db,pageSize,usableSize,pageCount,rp,reqCols,textEnc,delegate(object[] row){
                if(row==null||row.Length<reqCols)
                    throw new InvalidOperationException("SQLite-Zeile in "+tblLabel+" hat physisch weniger Felder als benoetigt ("+(row==null?0:row.Length)+" < "+reqCols+"; fehlendes Feld/ALTER TABLE nicht eindeutig auswertbar).");
                cb(row);
            });
        };
        var tables=new Dictionary<string,Tuple<int,string>>(StringComparer.Ordinal);
        walkStrictTable("sqlite_master",1,5,delegate(object[] row){
            string t=row[0] as string,n=row[1] as string,sql=row[4] as string;
            if(!String.Equals(t,"table",StringComparison.OrdinalIgnoreCase)||String.IsNullOrWhiteSpace(sql)||String.IsNullOrEmpty(n))return;
            if(!sql.TrimStart().StartsWith("CREATE TABLE",StringComparison.OrdinalIgnoreCase))return;
            if(!(row[3] is long))return;
            int rp=(int)(long)row[3];
            if(rp>=1)tables[n]=Tuple.Create(rp,sql);
        });
        Func<string,Tuple<int,string>> requireTable=delegate(string name){
            Tuple<int,string> info;
            if(!tables.TryGetValue(name,out info)||info.Item1<1||String.IsNullOrEmpty(info.Item2))
                throw new InvalidOperationException("Archivdatenbank fehlt erforderliche Citavi-Tabelle fuer Wiederherstellbarkeit: "+name);
            return info;
        };
        var refTbl=requireTable("Reference");
        var locTbl=requireTable("Location");
        int refIdCol=FindSqliteColumnIndex(refTbl.Item2,"ID");
        int refTypeCol=FindSqliteColumnIndex(refTbl.Item2,"ReferenceType");
        int locIdCol=FindSqliteColumnIndex(locTbl.Item2,"ID");
        int locRefIdCol=FindSqliteColumnIndex(locTbl.Item2,"ReferenceID");
        int locAddrCol=FindSqliteColumnIndex(locTbl.Item2,"Address");
        if(refIdCol<0||locIdCol<0||locRefIdCol<0||locAddrCol<0)throw new InvalidOperationException("Pflichtspalten (ID/ReferenceID/Address) fehlen im SQLite-Archivschema.");
        var expectedRefIds=ReferenceIds(expectedSnapshot);
        var expectedRefTypes=new Dictionary<string,string>(StringComparer.Ordinal);
        var snapRefsById=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
        foreach(XmlElement rn in expectedSnapshot.SelectNodes("References/Reference")){
            string rid=rn.GetAttribute("id");
            snapRefsById[rid]=rn;
            var rt=rn["ReferenceType"];
            if(rt!=null)expectedRefTypes[rid]=rt.InnerText??"";
        }
        if(expectedRefTypes.Count>0&&refTypeCol<0)throw new InvalidOperationException("Archiv-Referenztabelle enthaelt keine ReferenceType-Spalte fuer Typabgleich.");
        // P0-1 (10.1-rc7): Verify ALL standard Reference scalar columns across EVERY Reference in expectedSnapshot (not only planned fields),
        // PLUS any extra planned Reference columns for apply-batch/undo, so an archive stale from an earlier saved plan is ALWAYS rejected!
        XmlElement planCmd=plan==null?null:plan["command"];
        string planOp=planCmd==null?"":planCmd.GetAttribute("operation");
        string[] globalRefFields={"Title","Subtitle","Year","Date","Edition","Volume","Number","PlaceOfPublication","PageCount","PageRange","OnlineAddress","Doi","Isbn","TitleSupplement","AccessDate","CitationKey",
            "ShortTitle","Abstract","Notes","TableOfContents","Evaluation","CustomField1","CustomField2","CustomField3","CustomField4","CustomField5","CustomField6","CustomField7","CustomField8","CustomField9"};
        var refFieldCheckCols=new Dictionary<string,int>(StringComparer.Ordinal);
        var refFieldChecks=new List<Tuple<string,string,string>>(); // (refId, xmlField, sqliteCol)
        if(expectedRefIds.Count>0){
            foreach(string gf in globalRefFields){
                string scol=MapReferenceFieldToSqliteCol(gf);
                int cIdx=FindSqliteColumnIndex(refTbl.Item2,scol);
                if(cIdx<0)throw new InvalidOperationException("Pflichtspalte Reference."+scol+" fehlt im SQLite-Archiv fuer projektweite Vorwertpruefung.");
                refFieldCheckCols[scol]=cIdx;
            }
        }
        if(planOp=="apply-batch"||planOp=="undo"||planOp=="composite-plan"){
            var changeNodes=new List<XmlElement>();
            if(planOp=="composite-plan"){
                foreach(XmlElement ch in planCmd.SelectNodes("step[@operation='apply-batch']/change"))changeNodes.Add(ch);
            }else{
                XmlElement chSrc=planCmd;
                if(planOp=="undo"&&!String.IsNullOrEmpty(runtimeRoot)){
                    string jp=ExpectedSourceJournalPath(runtimeRoot,planCmd);
                    if(!File.Exists(jp))throw new InvalidOperationException("Ursprungsjournal fuer Feld-Undo fehlt beim Archivabgleich.");
                    chSrc=CitaviMacro.LoadXml(jp).DocumentElement;
                }
                if(chSrc!=null)foreach(XmlElement ch in chSrc.SelectNodes("change"))changeNodes.Add(ch);
            }
            foreach(XmlElement ch in changeNodes){
                string rid=ch.GetAttribute("id"),fld=ch.GetAttribute("field");
                if(String.IsNullOrEmpty(rid)||String.IsNullOrEmpty(fld))continue;
                string scol=MapReferenceFieldToSqliteCol(fld);
                int cIdx=FindSqliteColumnIndex(refTbl.Item2,scol);
                if(cIdx<0)throw new InvalidOperationException("Pflichtspalte Reference."+scol+" fehlt im SQLite-Archiv fuer Vorwertpruefung.");
                refFieldCheckCols[scol]=cIdx;
                refFieldChecks.Add(Tuple.Create(rid,fld,scol));
            }
        }
        int refMaxCol=Math.Max(refIdCol,refTypeCol)+1;
        foreach(var kv in refFieldCheckCols)if(kv.Value+1>refMaxCol)refMaxCol=kv.Value+1;
        var actualRefIds=new HashSet<string>(StringComparer.Ordinal);
        var sqliteRefCols=new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
        walkStrictTable("Reference",refTbl.Item1,refMaxCol,delegate(object[] row){
            string rid=ParseSqliteGuid(row[refIdCol],"Reference.ID");
            if(!actualRefIds.Add(rid))throw new InvalidOperationException("Archivdatenbank enthaelt doppelte Titel-ID: "+rid);
            if(refTypeCol>=0&&expectedRefTypes.Count>0){
                string actRt=(row[refTypeCol] as string)??"";
                string expRt;
                if(!expectedRefTypes.TryGetValue(rid,out expRt)||!String.Equals(actRt,expRt,StringComparison.Ordinal))
                    throw new InvalidOperationException("Archiv-Dokumenttyp weicht vom Snapshot ab fuer Titel "+rid);
            }
            if(refFieldCheckCols.Count>0){
                var d=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var kv in refFieldCheckCols)d[kv.Key]=SqliteColStr(row,kv.Value);
                sqliteRefCols[rid]=d;
            }
        });
        if(actualRefIds.Count!=expectedRefIds.Count||!actualRefIds.SetEquals(expectedRefIds))
            throw new InvalidOperationException("SQLite-Archivdatenbank enthaelt nicht exakt die erwarteten Snapshot-Titel-IDs ("+actualRefIds.Count+" vs "+expectedRefIds.Count+").");
        foreach(var kvRef in snapRefsById){
            Dictionary<string,string> dbCols;
            if(!sqliteRefCols.TryGetValue(kvRef.Key,out dbCols))continue;
            foreach(string gf in globalRefFields){
                string scol=MapReferenceFieldToSqliteCol(gf);
                string alias=MapReferenceFieldXmlAlias(gf);
                string snapVal=ExportedScalar(kvRef.Value,gf,alias);
                string dbVal=dbCols[scol];
                snapVal=snapVal.Replace("\r\n","\n");dbVal=dbVal.Replace("\r\n","\n"); // The export may write other line ends than the database.
                if(!String.Equals(dbVal,snapVal,StringComparison.Ordinal))
                    throw new InvalidOperationException("Archiv-Vorherwert fuer Reference."+gf+" weicht vom Snapshot ab fuer Titel "+kvRef.Key);
            }
        }
        foreach(var chk in refFieldChecks){
            XmlElement snapRef;Dictionary<string,string> dbCols;
            if(!snapRefsById.TryGetValue(chk.Item1,out snapRef)||!sqliteRefCols.TryGetValue(chk.Item1,out dbCols))
                throw new InvalidOperationException("Geplanter Titel fuer Feldpruefung fehlt im Archiv: "+chk.Item1);
            string alias=MapReferenceFieldXmlAlias(chk.Item2);
            string snapVal=ExportedScalar(snapRef,chk.Item2,alias);
            string dbVal=dbCols[chk.Item3];
            if(chk.Item2=="PageRange"){
                snapVal=snapVal.Replace("\r\n","\n");
                dbVal=dbVal.Replace("\r\n","\n");
            }
            if(!String.Equals(dbVal,snapVal,StringComparison.Ordinal))
                throw new InvalidOperationException("Archiv-Vorherwert fuer Reference."+chk.Item2+" weicht vom Snapshot ab fuer Titel "+chk.Item1);
        }

        // P0-2 (10.1-rc5): Strict bidirectional Location <-> Attachment ZIP <-> Local Cache SHA-256 verification directly in macro!
        var actualLocs=new Dictionary<string,Tuple<string,string>>(StringComparer.Ordinal);
        var actualAttLocIds=new HashSet<string>(StringComparer.Ordinal);
        int locMaxCol=Math.Max(Math.Max(locIdCol,locRefIdCol),locAddrCol)+1;
        walkStrictTable("Location",locTbl.Item1,locMaxCol,delegate(object[] row){
            string lid=ParseSqliteGuid(row[locIdCol],"Location.ID");
            if(actualLocs.ContainsKey(lid))throw new InvalidOperationException("Archivdatenbank enthaelt doppelte Location-ID: "+lid);
            string lrid=(row[locRefIdCol]!=null)?ParseSqliteGuid(row[locRefIdCol],"Location.ReferenceID"):"";
            if(!String.IsNullOrEmpty(lrid)&&!actualRefIds.Contains(lrid))throw new InvalidOperationException("Archivdatenbank enthaelt Location mit fremder ReferenceID: "+lid);
            string laddr=SqliteColStr(row,locAddrCol);
            actualLocs[lid]=Tuple.Create(lrid,laddr);
            if(!String.IsNullOrWhiteSpace(laddr)){
                Dictionary<string,string> dStrs,dNums;
                ParseAddressFields(laddr,out dStrs,out dNums);
                string dLrt;dNums.TryGetValue("LinkedResourceType",out dLrt);
                if(dLrt=="1"||dLrt=="2")actualAttLocIds.Add(lid);
            }
        });
        var expectedAttLocs=new Dictionary<string,Tuple<string,string,string,string>>(StringComparer.Ordinal); // lid -> (refId, cachePath, uri, snapLrt)
        var snapLocIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(XmlElement ln in expectedSnapshot.SelectNodes("Locations/Location")){
            string lid=ln.GetAttribute("id");
            snapLocIds.Add(lid);
            string expRid=ln["ReferenceID"]==null?"":(ln["ReferenceID"].InnerText??"");
            Tuple<string,string> dbLoc;
            if(!actualLocs.TryGetValue(lid,out dbLoc)||(!String.IsNullOrEmpty(expRid)&&!String.Equals(dbLoc.Item1,expRid,StringComparison.Ordinal)))
                throw new InvalidOperationException("SQLite-Archivdatenbank fehlt Location oder ReferenceID weicht ab: "+lid);
            string snapAddr=ln["Address"]==null?"":(ln["Address"].InnerText??"");
            if(!String.IsNullOrWhiteSpace(snapAddr)){
                Dictionary<string,string> aStrs,aNums;
                ParseAddressFields(snapAddr,out aStrs,out aNums);
                string lrtNum;aNums.TryGetValue("LinkedResourceType",out lrtNum);
                if(lrtNum=="1"||lrtNum=="2"){
                    string cachePath;aStrs.TryGetValue("CacheFilePath",out cachePath);
                    string uri;aStrs.TryGetValue("UriString",out uri);
                    expectedAttLocs[lid]=Tuple.Create(expRid,cachePath??"",uri??"",lrtNum);
                }
            }
        }
        if(actualLocs.Count!=snapLocIds.Count||!snapLocIds.SetEquals(actualLocs.Keys))
            throw new InvalidOperationException("Archivdatenbank enthaelt abweichende Location-Menge gegenueber dem Snapshot ("+actualLocs.Count+" vs "+snapLocIds.Count+").");
        if(actualAttLocIds.Count!=expectedAttLocs.Count||!actualAttLocIds.SetEquals(expectedAttLocs.Keys))
            throw new InvalidOperationException("Archiv-Anhangs-Locations stimmen nicht bidirektional mit den Snapshot-Anhangs-Locations ueberein ("+actualAttLocIds.Count+" vs "+expectedAttLocs.Count+").");
        var claimedZipMembers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var kv in expectedAttLocs){
            string lid=kv.Key;
            Tuple<string,string> dbLoc=actualLocs[lid];
            if(String.IsNullOrWhiteSpace(dbLoc.Item2))
                throw new InvalidOperationException("Archiv-Anhangs-Location hat keine gespeicherte Address-Metadaten in SQLite: "+lid);
            Dictionary<string,string> dbStrs,dbNums;
            ParseAddressFields(dbLoc.Item2,out dbStrs,out dbNums);
            string dbLrt;dbNums.TryGetValue("LinkedResourceType",out dbLrt);
            string dbUri;dbStrs.TryGetValue("UriString",out dbUri);
            if((dbLrt!="1"&&dbLrt!="2")||String.IsNullOrWhiteSpace(dbUri)||dbUri.IndexOf('/')>=0||dbUri.IndexOf('\\')>=0||dbUri=="."||dbUri==".."||Path.GetFileName(dbUri)!=dbUri)
                throw new InvalidOperationException("Archiv-Anhangs-Location hat ungueltige Address/UriString in SQLite: "+lid);
            string memberKey="Citavi Attachments/"+dbUri;
            Tuple<long,string> zipInfo;
            if(zipAttachments==null||!zipAttachments.TryGetValue(memberKey,out zipInfo)||zipInfo.Item1<=0)
                throw new InvalidOperationException("Archiv-Anhangsdatei fehlt oder ist leer im ZIP fuer Location "+lid+": "+memberKey);
            if(!claimedZipMembers.Add(memberKey))
                throw new InvalidOperationException("Archiv-Anhangsdatei ist doppelt zugeordnet im ZIP: "+memberKey);
            // P0-2 (10.1-rc5): Independent local CacheFilePath SHA-256 verification whenever locally cached.
            // Uncached Citavi Cloud attachments (LinkedResourceType==2 with absent/empty CacheFilePath in XML) still pass
            // strict 1:1 SQLite-to-ZIP presence, non-empty size, and CRC32 checks above.
            string cachePath=kv.Value.Item2;
            string snapLrt=kv.Value.Item4;
            if(plan!=null&&plan.GetAttribute("projectPath").EndsWith(".ctv6",StringComparison.OrdinalIgnoreCase)){
                string localUri=kv.Value.Item3;
                string local=LocalAttachmentPath(plan.GetAttribute("projectPath"),localUri);
                if(snapLrt!="1"||dbLrt!="1"||!String.Equals(localUri,dbUri,StringComparison.OrdinalIgnoreCase)||
                   (!String.IsNullOrEmpty(cachePath)&&!String.Equals(cachePath,local,StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Anhang im lokalen Archiv stimmt nicht mit dem Projekt überein.");
                cachePath=local;
            }
            if(String.IsNullOrWhiteSpace(cachePath)){
                if(snapLrt!="2")
                    throw new InvalidOperationException("Unabhaengiger lokaler CacheFilePath fehlt fuer Archiv-Anhang "+lid+" (Inhalts-Hash kann nicht geprueft werden).");
            }else{
                if(!Path.IsPathRooted(cachePath))
                    throw new InvalidOperationException("Unabhaengiger lokaler CacheFilePath ist relativ fuer Archiv-Anhang "+lid+" (Inhalts-Hash kann nicht geprueft werden).");
                string cacheSha;
                string cacheExt;
                using(var pinnedCache=CitaviReadAndInspect.OpenSafeLocalFileRead(cachePath,null,false)){
                    cacheExt=Path.GetExtension(pinnedCache.FullPath);
                    using(var sha=System.Security.Cryptography.SHA256.Create()){
                        cacheSha=BitConverter.ToString(sha.ComputeHash(pinnedCache.Stream)).Replace("-","").ToLowerInvariant();
                    }
                }
                string archExt=Path.GetExtension(dbUri);
                if(!String.IsNullOrEmpty(cacheExt)&&!String.Equals(cacheExt,archExt,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Archiv-Anhangs-Endung ("+archExt+") weicht vom lokalen Cache ("+cacheExt+") ab fuer Location "+lid);
                if(!String.Equals(cacheSha,zipInfo.Item2,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Archiv-Anhangsinhalt (SHA-256) weicht vom lokalen Cache ab fuer Location "+lid);
            }
        }
        if(zipAttachments==null||zipAttachments.Count!=claimedZipMembers.Count||!claimedZipMembers.SetEquals(zipAttachments.Keys))
            throw new InvalidOperationException("Menge der Archiv-Anhaenge im ZIP ("+(zipAttachments==null?0:zipAttachments.Count)+") stimmt nicht bidirektional mit den Snapshot-Anhangs-Locations ("+claimedZipMembers.Count+") ueberein.");

        // P0-1 (10.1-rc7): Project-wide archive verification against ALL entities in expectedSnapshot (not only the current plan's target table),
        // so reusing a stale archive after an earlier saved plan (e.g., TaskItem changed in Plan 1, KnowledgeItem in Plan 2) ALWAYS fails before any native call!
        Func<string,HashSet<string>> readTableGuidIds=delegate(string tblName){
            var info=requireTable(tblName);
            int idCol=FindSqliteColumnIndex(info.Item2,"ID");
            if(idCol<0)throw new InvalidOperationException("Archiv-Tabelle "+tblName+" hat keine ID-Spalte.");
            var ids=new HashSet<string>(StringComparer.Ordinal);
            walkStrictTable(tblName,info.Item1,idCol+1,delegate(object[] row){
                ids.Add(ParseSqliteGuid(row[idCol],tblName+".ID"));
            });
            return ids;
        };
        Func<string,string,string,Dictionary<string,HashSet<string>>> readJoinTable=delegate(string tblName,string leftColName,string rightColName){
            var info=requireTable(tblName);
            int lc=FindSqliteColumnIndex(info.Item2,leftColName);
            int rc=FindSqliteColumnIndex(info.Item2,rightColName);
            if(lc<0||rc<0)throw new InvalidOperationException("Archiv-Verknuepfungstabelle "+tblName+" fehlen Pflichtspalten "+leftColName+"/"+rightColName+".");
            var map=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            walkStrictTable(tblName,info.Item1,Math.Max(lc,rc)+1,delegate(object[] row){
                string l=ParseSqliteGuid(row[lc],tblName+"."+leftColName);
                string r=ParseSqliteGuid(row[rc],tblName+"."+rightColName);
                HashSet<string> set;if(!map.TryGetValue(l,out set)){set=new HashSet<string>(StringComparer.Ordinal);map[l]=set;}
                set.Add(r);
            });
            return map;
        };
        Action<string,string,string,string> verifyGlobalJoin=delegate(string tblName,string leftCol,string rightCol,string xmlSection){
            var snapMap=ParseOnetoNByLeft(expectedSnapshot,xmlSection);
            if(snapMap.Count==0&&!tables.ContainsKey(tblName))return;
            var dbMap=readJoinTable(tblName,leftCol,rightCol);
            if(dbMap.Count!=snapMap.Count)
                throw new InvalidOperationException("Archiv-Verknuepfungstabelle "+tblName+" hat abweichende Anzahl ("+dbMap.Count+" vs "+snapMap.Count+").");
            foreach(var kv in snapMap){
                HashSet<string> actualSet;
                if(!dbMap.TryGetValue(kv.Key,out actualSet))actualSet=new HashSet<string>(StringComparer.Ordinal);
                if(!actualSet.SetEquals(kv.Value))
                    throw new InvalidOperationException("Archiv-Verknuepfung "+tblName+" weicht vom Snapshot ab fuer "+kv.Key);
            }
        };
        Action<string,string,string> verifyGlobalNamedTable=delegate(string tblName,string xmlParent,string xmlItem){
            var snapItems=EntityElements(expectedSnapshot,xmlParent,xmlItem,xmlParent);
            if(snapItems.Count==0&&!tables.ContainsKey(tblName))return;
            var tbl=requireTable(tblName);
            int idCol=FindSqliteColumnIndex(tbl.Item2,"ID");
            int nameCol=FindSqliteColumnIndex(tbl.Item2,"Name");
            if(idCol<0||nameCol<0)throw new InvalidOperationException("Archiv-Tabelle "+tblName+" fehlen Pflichtspalten ID/Name.");
            var dbRows=new Dictionary<string,string>(StringComparer.Ordinal);
            walkStrictTable(tblName,tbl.Item1,Math.Max(idCol,nameCol)+1,delegate(object[] row){
                dbRows[ParseSqliteGuid(row[idCol],tblName+".ID")]=SqliteColStr(row,nameCol);
            });
            if(dbRows.Count!=snapItems.Count)
                throw new InvalidOperationException("Archiv-Tabelle "+tblName+" hat abweichende Zeilenzahl ("+dbRows.Count+" vs "+snapItems.Count+").");
            foreach(var kv in snapItems){
                string dbName;
                if(!dbRows.TryGetValue(kv.Key,out dbName)||!String.Equals(dbName,ExportedScalar(kv.Value,"Name"),StringComparison.Ordinal))
                    throw new InvalidOperationException("Archiv-Eintrag in "+tblName+" fehlt oder weicht vom Snapshot ab: "+kv.Key);
            }
        };
        // 1. Global TaskItem verification (ALL tasks in snapshot / archive)
        {
            var snapTasks=EntityElements(expectedSnapshot,"TaskItems","TaskItem","TaskItems");
            if(snapTasks.Count>0||tables.ContainsKey("TaskItem")){
                var tkTbl=requireTable("TaskItem");
                int idCol=FindSqliteColumnIndex(tkTbl.Item2,"ID");
                int tkRefIdCol=FindSqliteColumnIndex(tkTbl.Item2,"ReferenceID");
                int nameCol=FindSqliteColumnIndex(tkTbl.Item2,"Name");
                int stCol=FindSqliteColumnIndex(tkTbl.Item2,"State");
                int impCol=FindSqliteColumnIndex(tkTbl.Item2,"Importance");
                int notesCol=FindSqliteColumnIndex(tkTbl.Item2,"Notes");
                if(idCol<0||tkRefIdCol<0||nameCol<0||stCol<0||impCol<0||notesCol<0)
                    throw new InvalidOperationException("Archiv-Tabelle TaskItem fehlen Pflichtspalten (ID/ReferenceID/Name/State/Importance/Notes).");
                int maxC=Math.Max(Math.Max(Math.Max(idCol,tkRefIdCol),Math.Max(nameCol,stCol)),Math.Max(impCol,notesCol))+1;
                var dbTasks=new Dictionary<string,object[]>(StringComparer.Ordinal);
                walkStrictTable("TaskItem",tkTbl.Item1,maxC,delegate(object[] row){
                    dbTasks[ParseSqliteGuid(row[idCol],"TaskItem.ID")]=row;
                });
                if(dbTasks.Count!=snapTasks.Count)
                    throw new InvalidOperationException("Archiv-Tabelle TaskItem hat abweichende Aufgabenanzahl gegenueber dem Snapshot ("+dbTasks.Count+" vs "+snapTasks.Count+").");
                var stateEnumType=typeof(TaskItem).GetProperty("State")==null?null:typeof(TaskItem).GetProperty("State").PropertyType;
                var impEnumType=typeof(TaskItem).GetProperty("Importance")==null?null:typeof(TaskItem).GetProperty("Importance").PropertyType;
                foreach(var kv in snapTasks){
                    string tid=kv.Key;XmlElement st=kv.Value;object[] row;
                    if(!dbTasks.TryGetValue(tid,out row))
                        throw new InvalidOperationException("Aufgabe aus dem Vorher-Snapshot fehlt im SQLite-Archiv: "+tid);
                    string dbRefId=(row.Length>tkRefIdCol&&row[tkRefIdCol]!=null)?ParseSqliteGuid(row[tkRefIdCol],"TaskItem.ReferenceID"):"";
                    string snapRefId=ExportedScalar(st,"ReferenceID");
                    if(!String.Equals(dbRefId,snapRefId,StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-ReferenceID von TaskItem weicht vom Vorher-Snapshot ab: "+tid+" ("+dbRefId+" vs "+snapRefId+")");
                    if(!String.Equals(SqliteColStr(row,nameCol),ExportedScalar(st,"Name"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-Aufgabenname weicht vom Vorher-Snapshot ab: "+tid);
                    if(!String.Equals(SqliteColStr(row,notesCol),ExportedScalar(st,"Notes"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-Aufgabennotiz weicht vom Vorher-Snapshot ab: "+tid);
                    long dbState=SqliteColInt(row,stCol,long.MinValue);
                    long snapState=ParseSqliteEnumInt(ExportedScalar(st,"State","TaskStatus"),stateEnumType,0L);
                    if(dbState!=snapState)
                        throw new InvalidOperationException("Archiv-Aufgabenstatus (State) weicht vom Vorher-Snapshot ab: "+tid+" ("+dbState+" vs "+snapState+")");
                    long dbImp=SqliteColInt(row,impCol,long.MinValue);
                    long snapImp=ParseSqliteEnumInt(ExportedScalar(st,"Importance"),impEnumType,0L);
                    if(dbImp!=snapImp)
                        throw new InvalidOperationException("Archiv-Aufgabenprioritaet (Importance) weicht vom Vorher-Snapshot ab: "+tid+" ("+dbImp+" vs "+snapImp+")");
                }
            }
        }
        // 2. Global KnowledgeItem verification (ALL knowledge items in snapshot / archive)
        {
            var snapKis=EntityElements(expectedSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            if(snapKis.Count>0||tables.ContainsKey("KnowledgeItem")){
                var kiTbl=requireTable("KnowledgeItem");
                int idCol=FindSqliteColumnIndex(kiTbl.Item2,"ID");
                int kiRefIdCol=FindSqliteColumnIndex(kiTbl.Item2,"ReferenceID");
                int txtCol=FindSqliteColumnIndex(kiTbl.Item2,"Text");
                int csCol=FindSqliteColumnIndex(kiTbl.Item2,"CoreStatement");
                int modeCol=FindSqliteColumnIndex(kiTbl.Item2,"CoreStatementUpdateType");
                int prCol=FindSqliteColumnIndex(kiTbl.Item2,"PageRange");
                int fmtCol=FindSqliteColumnIndex(kiTbl.Item2,"TextSourceTextFormat");
                if(idCol<0||kiRefIdCol<0||txtCol<0||csCol<0||modeCol<0||prCol<0||fmtCol<0)
                    throw new InvalidOperationException("Archiv-Tabelle KnowledgeItem fehlen Pflichtspalten fuer vollstaendige Vorwertpruefung.");
                int maxC=Math.Max(idCol,kiRefIdCol)+1;
                foreach(int c in new[]{txtCol,csCol,modeCol,prCol,fmtCol})if(c+1>maxC)maxC=c+1;
                var dbKis=new Dictionary<string,object[]>(StringComparer.Ordinal);
                walkStrictTable("KnowledgeItem",kiTbl.Item1,maxC,delegate(object[] row){
                    dbKis[ParseSqliteGuid(row[idCol],"KnowledgeItem.ID")]=row;
                });
                if(dbKis.Count!=snapKis.Count)
                    throw new InvalidOperationException("Archiv-Tabelle KnowledgeItem hat abweichende Anzahl gegenueber dem Snapshot ("+dbKis.Count+" vs "+snapKis.Count+").");
                foreach(var kv in snapKis){
                    string kid=kv.Key;XmlElement sk=kv.Value;object[] row;
                    if(!dbKis.TryGetValue(kid,out row))
                        throw new InvalidOperationException("Wissenselement aus dem Vorher-Snapshot fehlt im SQLite-Archiv: "+kid);
                    string dbRefId=(row.Length>kiRefIdCol&&row[kiRefIdCol]!=null)?ParseSqliteGuid(row[kiRefIdCol],"KnowledgeItem.ReferenceID"):"";
                    string snapRefId=ExportedScalar(sk,"ReferenceID");
                    if(!String.Equals(dbRefId,snapRefId,StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-ReferenceID von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid+" ("+dbRefId+" vs "+snapRefId+")");
                    if(!String.Equals(SqliteColStr(row,txtCol),ExportedScalar(sk,"Text"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-Ausgangstext von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid);
                    if(!String.Equals(SqliteColStr(row,csCol),ExportedScalar(sk,"CoreStatement"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-CoreStatement von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid);
                    long dbMode=SqliteColInt(row,modeCol,long.MinValue);
                    string sm=ExportedScalar(sk,"CoreStatementUpdateType");
                    long snapMode=(sm=="1"||String.Equals(sm,"Manual",StringComparison.OrdinalIgnoreCase))?1L:0L;
                    if(dbMode!=snapMode)throw new InvalidOperationException("Archiv-CoreStatementUpdateType von KnowledgeItem weicht ab: "+kid);
                    if(!String.Equals(SqliteColStr(row,prCol).Replace("\r\n","\n"),ExportedScalar(sk,"PageRange").Replace("\r\n","\n"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-PageRange von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid);
                    long dbFmt=SqliteColInt(row,fmtCol,long.MinValue);
                    string sf=ExportedScalar(sk,"TextSourceTextFormat");
                    long snapFmt=0L;
                    if(sf=="1"||String.Equals(sf,"Rtf",StringComparison.OrdinalIgnoreCase))snapFmt=1L;
                    else if(sf=="2"||String.Equals(sf,"Html",StringComparison.OrdinalIgnoreCase))snapFmt=2L;
                    if(dbFmt!=snapFmt)throw new InvalidOperationException("Archiv-TextSourceTextFormat von KnowledgeItem weicht ab: "+kid);
                }
            }
        }
        // 3. Global Category, Group, Keyword, Periodical, Person & Join tables verification
        verifyGlobalNamedTable("Category","Categories","Category");
        verifyGlobalNamedTable("Group","Groups","Group");
        verifyGlobalNamedTable("Keyword","Keywords","Keyword");
        verifyGlobalNamedTable("Periodical","Periodicals","Periodical");
        {
            var snapPersons=EntityElements(expectedSnapshot,"Persons","Person","Persons");
            if(snapPersons.Count>0||tables.ContainsKey("Person")){
                var pTbl=requireTable("Person");
                int idCol=FindSqliteColumnIndex(pTbl.Item2,"ID");
                string[] nameFields={"LastName","FirstName","MiddleName","Prefix","Suffix","Title","Abbreviation","LastNameForSorting","Notes","Sex"};
                int[] nameCols=nameFields.Select(n=>FindSqliteColumnIndex(pTbl.Item2,n)).ToArray();
                if(idCol<0||nameCols.Any(c=>c<0))throw new InvalidOperationException("Archiv-Tabelle Person fehlen Pflichtspalten ID/"+String.Join("/",nameFields)+".");
                var dbPersons=new Dictionary<string,string[]>(StringComparer.Ordinal);
                walkStrictTable("Person",pTbl.Item1,Math.Max(idCol,nameCols.Max())+1,delegate(object[] row){
                    dbPersons[ParseSqliteGuid(row[idCol],"Person.ID")]=nameCols.Select((c,i)=>nameFields[i]=="Sex"?SqliteColStrictInt(row,c,"Person.Sex").ToString(System.Globalization.CultureInfo.InvariantCulture):SqliteColStr(row,c)).ToArray();
                });
                if(dbPersons.Count!=snapPersons.Count)
                    throw new InvalidOperationException("Archiv-Tabelle Person hat abweichende Anzahl ("+dbPersons.Count+" vs "+snapPersons.Count+").");
                foreach(var kv in snapPersons){
                    string[] dp;
                    if(!dbPersons.TryGetValue(kv.Key,out dp)||!dp.SequenceEqual(nameFields.Select(n=>ExportedScalar(kv.Value,n)),StringComparer.Ordinal))
                        throw new InvalidOperationException("Archiv-Person fehlt oder weicht vom Snapshot ab: "+kv.Key);
                }
            }
        }
        // Persons of a title, in their order.
        foreach(var role in new[]{new[]{"ReferenceAuthor","ReferenceAuthors"},new[]{"ReferenceEditor","ReferenceEditors"},new[]{"ReferenceCollaborator","ReferenceCollaborators"},new[]{"ReferenceOrganization","ReferenceOrganizations"},new[]{"ReferenceOthersInvolved","ReferenceOthersInvolved"},new[]{"ReferenceTranslator","ReferenceTranslators"}}){
            var snapRole=ParseOnetoNByLeft(expectedSnapshot,role[1]);
            if(snapRole.Count==0&&!tables.ContainsKey(role[0]))continue;
            var roleTbl=requireTable(role[0]);
            int rCol=FindSqliteColumnIndex(roleTbl.Item2,"ReferenceID"),pCol=FindSqliteColumnIndex(roleTbl.Item2,"PersonID"),iCol=FindSqliteColumnIndex(roleTbl.Item2,"Index");
            if(rCol<0||pCol<0||iCol<0)throw new InvalidOperationException("Archiv-Verknuepfungstabelle "+role[0]+" fehlen Pflichtspalten ReferenceID/PersonID/Index.");
            var dbRole=new Dictionary<string,List<KeyValuePair<long,string>>>(StringComparer.Ordinal);
            walkStrictTable(role[0],roleTbl.Item1,Math.Max(Math.Max(rCol,pCol),iCol)+1,delegate(object[] row){
                string rid=ParseSqliteGuid(row[rCol],role[0]+".ReferenceID");
                if(!dbRole.ContainsKey(rid))dbRole[rid]=new List<KeyValuePair<long,string>>();
                dbRole[rid].Add(new KeyValuePair<long,string>(SqliteColStrictInt(row,iCol,role[0]+".Index"),ParseSqliteGuid(row[pCol],role[0]+".PersonID")));
            });
            if(dbRole.Count!=snapRole.Count)throw new InvalidOperationException("Archiv-Verknuepfungstabelle "+role[0]+" hat abweichende Anzahl ("+dbRole.Count+" vs "+snapRole.Count+").");
            foreach(var kv in snapRole){
                List<KeyValuePair<long,string>> links;
                if(!dbRole.TryGetValue(kv.Key,out links)||!links.OrderBy(l=>l.Key).Select(l=>l.Value).SequenceEqual(kv.Value,StringComparer.Ordinal))
                    throw new InvalidOperationException("Archiv-Personen in "+role[0]+" weichen vom Snapshot ab fuer "+kv.Key);
            }
        }
        verifyGlobalJoin("ReferenceCategory","ReferenceID","CategoryID","ReferenceCategories");
        verifyGlobalJoin("ReferenceGroup","ReferenceID","GroupID","ReferenceGroups");
        verifyGlobalJoin("ReferenceKeyword","ReferenceID","KeywordID","ReferenceKeywords");
        verifyGlobalJoin("ReferenceReference","ParentReferenceID","ChildReferenceID","ReferenceReferences");
        // 4. Global KnowledgeItemCategory (including KnowledgeItemIndex ordering whenever present in snapshot)
        {
            var snapKicNodes=expectedSnapshot.SelectNodes("KnowledgeItemCategories/OnetoN");
            if(snapKicNodes.Count>0||tables.ContainsKey("KnowledgeItemCategory")){
                var kicTbl=requireTable("KnowledgeItemCategory");
                int kicKiCol=FindSqliteColumnIndex(kicTbl.Item2,"KnowledgeItemID");
                int kicCatCol=FindSqliteColumnIndex(kicTbl.Item2,"CategoryID");
                int kicIdxCol=FindSqliteColumnIndex(kicTbl.Item2,"KnowledgeItemIndex");
                if(kicKiCol<0||kicCatCol<0||kicIdxCol<0)
                    throw new InvalidOperationException("Archiv-Tabelle KnowledgeItemCategory fehlen Pflichtspalten (KnowledgeItemID/CategoryID/KnowledgeItemIndex).");
                var dbPairs=new Dictionary<string,long?>(StringComparer.Ordinal);
                walkStrictTable("KnowledgeItemCategory",kicTbl.Item1,Math.Max(Math.Max(kicKiCol,kicCatCol),kicIdxCol)+1,delegate(object[] row){
                    string rKi=ParseSqliteGuid(row[kicKiCol],"KnowledgeItemCategory.KnowledgeItemID");
                    string rCat=ParseSqliteGuid(row[kicCatCol],"KnowledgeItemCategory.CategoryID");
                    long? rIdx=row[kicIdxCol]==null?(long?)null:SqliteColStrictInt(row,kicIdxCol,"KnowledgeItemCategory.KnowledgeItemIndex fuer "+rKi);
                    dbPairs[rKi+"|"+rCat]=rIdx;
                });
                var snapPairs=new Dictionary<string,long?>(StringComparer.Ordinal);
                foreach(XmlElement on in snapKicNodes){
                    var parts=(on.InnerText??"").Split(';');
                    if(parts.Length<2)continue;
                    string kiId=parts[0].Trim();
                    for(int i=1;i<parts.Length;i++){
                        string rRaw=parts[i].Trim();if(rRaw.Length==0)continue;
                        int col=rRaw.IndexOf(':');
                        string catId=col>0?rRaw.Substring(0,col):rRaw;
                        long? idx=null;
                        if(col>0){long pv;if(Int64.TryParse(rRaw.Substring(col+1),System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out pv))idx=pv;}
                        snapPairs[kiId+"|"+catId]=idx;
                    }
                }
                if(dbPairs.Count!=snapPairs.Count)
                    throw new InvalidOperationException("Archiv-Tabelle KnowledgeItemCategory hat abweichende Anzahl ("+dbPairs.Count+" vs "+snapPairs.Count+").");
                foreach(var kv in snapPairs){
                    long? dbIdx;
                    if(!dbPairs.TryGetValue(kv.Key,out dbIdx))
                        throw new InvalidOperationException("Archiv-KnowledgeItemCategory-Zuordnung fehlt: "+kv.Key);
                    if(kv.Value.HasValue&&(!dbIdx.HasValue||dbIdx.Value!=kv.Value.Value))
                        throw new InvalidOperationException("Archiv-KnowledgeItemIndex weicht vom Snapshot ab fuer "+kv.Key+" ("+(dbIdx.HasValue?dbIdx.Value.ToString():"NULL")+" vs "+kv.Value.Value+")");
                }
            }
        }
        // 5. P0 (10.1-rc8 & 10.1-rc9): Global EntityLink verification (ID, Indication, SourceID, TargetID, SourceType, TargetType, SourceData, TargetData, Notes, RelationType)
        // Filters out PdfKnowledgeItem rows from SQLite count when SaveAsXml omits them (while still verifying any exported EntityLink 1:1).
        {
            var snapLinks=EntityElements(expectedSnapshot,"EntityLinks","EntityLink","EntityLinks");
            if(snapLinks.Count>0||tables.ContainsKey("EntityLink")||planOp=="add-reference-link"){
                var elTbl=requireTable("EntityLink");
                int idCol=FindSqliteColumnIndex(elTbl.Item2,"ID");
                int indCol=FindSqliteColumnIndex(elTbl.Item2,"Indication");
                int srcIdCol=FindSqliteColumnIndex(elTbl.Item2,"SourceID");
                int tgtIdCol=FindSqliteColumnIndex(elTbl.Item2,"TargetID");
                int srcTypeCol=FindSqliteColumnIndex(elTbl.Item2,"SourceType");
                int tgtTypeCol=FindSqliteColumnIndex(elTbl.Item2,"TargetType");
                int srcDataCol=FindSqliteColumnIndex(elTbl.Item2,"SourceData");
                int tgtDataCol=FindSqliteColumnIndex(elTbl.Item2,"TargetData");
                int notesCol=FindSqliteColumnIndex(elTbl.Item2,"Notes");
                int relTypeCol=FindSqliteColumnIndex(elTbl.Item2,"RelationType");
                if(idCol<0||indCol<0||srcIdCol<0||tgtIdCol<0||srcTypeCol<0||tgtTypeCol<0||srcDataCol<0||tgtDataCol<0||notesCol<0||relTypeCol<0)
                    throw new InvalidOperationException("Archiv-Tabelle EntityLink fehlen Pflichtspalten (ID/Indication/SourceID/TargetID/SourceType/TargetType/SourceData/TargetData/Notes/RelationType).");
                int maxC=0;
                foreach(int c in new[]{idCol,indCol,srcIdCol,tgtIdCol,srcTypeCol,tgtTypeCol,srcDataCol,tgtDataCol,notesCol,relTypeCol})if(c+1>maxC)maxC=c+1;
                var dbLinks=new Dictionary<string,object[]>(StringComparer.Ordinal);
                var dbExportableIds=new HashSet<string>(StringComparer.Ordinal);
                walkStrictTable("EntityLink",elTbl.Item1,maxC,delegate(object[] row){
                    string eid=ParseSqliteGuid(row[idCol],"EntityLink.ID");
                    dbLinks[eid]=row;
                    string ind=SqliteColStr(row,indCol);
                    if(!String.Equals(ind,"PdfKnowledgeItem",StringComparison.Ordinal)||snapLinks.ContainsKey(eid))
                        dbExportableIds.Add(eid);
                });
                if(dbExportableIds.Count!=snapLinks.Count)
                    throw new InvalidOperationException("Archiv-Tabelle EntityLink hat abweichende Verknuepfungsanzahl gegenueber dem Snapshot ("+dbExportableIds.Count+" vs "+snapLinks.Count+").");
                var relEnumType=typeof(EntityLink).GetProperty("RelationType")==null?null:typeof(EntityLink).GetProperty("RelationType").PropertyType;
                foreach(var kv in snapLinks){
                    string eid=kv.Key;XmlElement sl=kv.Value;object[] row;
                    if(!dbLinks.TryGetValue(eid,out row))
                        throw new InvalidOperationException("Verknuepfung (EntityLink) aus dem Vorher-Snapshot fehlt im SQLite-Archiv: "+eid);
                    if(!String.Equals(SqliteColStr(row,indCol),ExportedScalar(sl,"Indication"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-Indication von EntityLink weicht vom Vorher-Snapshot ab: "+eid);
                    string dbSrcId=(row.Length>srcIdCol&&row[srcIdCol]!=null)?ParseSqliteGuid(row[srcIdCol],"EntityLink.SourceID"):"";
                    string snapSrcId=ExportedScalar(sl,"SourceID");
                    if(!String.Equals(dbSrcId,snapSrcId,StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-SourceID von EntityLink weicht vom Vorher-Snapshot ab: "+eid+" ("+dbSrcId+" vs "+snapSrcId+")");
                    string dbTgtId=(row.Length>tgtIdCol&&row[tgtIdCol]!=null)?ParseSqliteGuid(row[tgtIdCol],"EntityLink.TargetID"):"";
                    string snapTgtId=ExportedScalar(sl,"TargetID");
                    if(!String.Equals(dbTgtId,snapTgtId,StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-TargetID von EntityLink weicht vom Vorher-Snapshot ab: "+eid+" ("+dbTgtId+" vs "+snapTgtId+")");
                    if(!String.Equals(SqliteColStr(row,srcTypeCol),ExportedScalar(sl,"SourceType"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-SourceType von EntityLink weicht vom Vorher-Snapshot ab: "+eid);
                    if(!String.Equals(SqliteColStr(row,tgtTypeCol),ExportedScalar(sl,"TargetType"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-TargetType von EntityLink weicht vom Vorher-Snapshot ab: "+eid);
                    if(!String.Equals(SqliteColStr(row,srcDataCol),ExportedScalar(sl,"SourceData"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-SourceData von EntityLink weicht vom Vorher-Snapshot ab: "+eid);
                    if(!String.Equals(SqliteColStr(row,tgtDataCol),ExportedScalar(sl,"TargetData"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-TargetData von EntityLink weicht vom Vorher-Snapshot ab: "+eid);
                    if(!String.Equals(SqliteColStr(row,notesCol),ExportedScalar(sl,"Notes"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-Notes von EntityLink weicht vom Vorher-Snapshot ab: "+eid);
                    long dbRel=SqliteColInt(row,relTypeCol,long.MinValue);
                    long snapRel=ParseSqliteEnumInt(ExportedScalar(sl,"RelationType"),relEnumType,0L);
                    if(dbRel!=snapRel)
                        throw new InvalidOperationException("Archiv-RelationType von EntityLink weicht vom Vorher-Snapshot ab: "+eid+" ("+dbRel+" vs "+snapRel+")");
                }
            }
        }
        // 6. P0 (10.1-rc9 & 10.1-rc10): Global CategoryCategory hierarchy AND unambiguous sibling ordering verification
        // Requires stored SQLite INTEGER in [Index] (no NULL/REAL/TEXT) and REJECTS duplicate positions within any parent BEFORE sequence comparison!
        {
            var snapCc=ParseOnetoNByLeft(expectedSnapshot,"CategoryCategories");
            if(snapCc.Count>0||tables.ContainsKey("CategoryCategory")){
                var ccTbl=requireTable("CategoryCategory");
                int parCol=FindSqliteColumnIndex(ccTbl.Item2,"ParentCategoryID");
                int subCol=FindSqliteColumnIndex(ccTbl.Item2,"SubcategoryID");
                if(subCol<0)subCol=FindSqliteColumnIndex(ccTbl.Item2,"ChildCategoryID");
                int idxCol=FindSqliteColumnIndex(ccTbl.Item2,"Index");
                if(parCol<0||subCol<0||idxCol<0)
                    throw new InvalidOperationException("Archiv-Tabelle CategoryCategory fehlen Pflichtspalten (ParentCategoryID/SubcategoryID/Index).");
                int maxCc=Math.Max(Math.Max(parCol,subCol),idxCol)+1;
                var dbCc=new Dictionary<string,List<Tuple<long,string>>>(StringComparer.Ordinal);
                var dbCcSeenIdx=new Dictionary<string,HashSet<long>>(StringComparer.Ordinal);
                walkStrictTable("CategoryCategory",ccTbl.Item1,maxCc,delegate(object[] row){
                    string par=(row[parCol]==null)?Guid.Empty.ToString("D"):ParseSqliteGuid(row[parCol],"CategoryCategory.ParentCategoryID");
                    string sub=ParseSqliteGuid(row[subCol],"CategoryCategory.SubcategoryID");
                    long idx=SqliteColStrictInt(row,idxCol,"CategoryCategory.Index fuer "+sub);
                    HashSet<long> seen;if(!dbCcSeenIdx.TryGetValue(par,out seen)){seen=new HashSet<long>();dbCcSeenIdx[par]=seen;}
                    if(!seen.Add(idx))
                        throw new InvalidOperationException("Doppelter CategoryCategory.Index ("+idx+") innerhalb Elternkategorie "+par+".");
                    List<Tuple<long,string>> list;if(!dbCc.TryGetValue(par,out list)){list=new List<Tuple<long,string>>();dbCc[par]=list;}
                    list.Add(Tuple.Create(idx,sub));
                });
                if(dbCc.Count!=snapCc.Count)
                    throw new InvalidOperationException("Archiv-Tabelle CategoryCategory hat abweichende Hierarchie-Anzahl ("+dbCc.Count+" vs "+snapCc.Count+").");
                foreach(var kv in snapCc){
                    List<Tuple<long,string>> rows;
                    if(!dbCc.TryGetValue(kv.Key,out rows))
                        throw new InvalidOperationException("Archiv-Kategoriehierarchie (CategoryCategory) fehlt fuer Elternkategorie "+kv.Key);
                    var dbOrdered=rows.OrderBy(t=>t.Item1).Select(t=>t.Item2).ToArray();
                    var expOrdered=kv.Value.Select(s=>{int col=s.IndexOf(':');return col>0?s.Substring(0,col):s;}).ToArray();
                    if(!dbOrdered.SequenceEqual(expOrdered))
                        throw new InvalidOperationException("Archiv-Kategoriereihenfolge (CategoryCategory.Index) weicht vom Snapshot ab fuer Elternkategorie "+kv.Key);
                }
            }
        }
        // 7. P0/P1 (10.1-rc13..10.1-rc15): Project-wide ProjectUserSettings CitationStyleId verification strictly bound to the exact current Windows SID key!
        // Compares ONLY the exact Citavi user key (<currentSID>_ProjectUserSettings_CitationStyleId_1) without trimming (Ordinal); foreign or whitespace-padded keys NEVER match!
        {
            var snapPus=expectedSnapshot["ProjectUserSettings"];
            string snapStyleId=snapPus==null?"":ExportedScalar(snapPus,"CitationStyleId","CitationStyle").Trim();
            string normalizedSnapStyleId=NormalizeArchiveStyleId(snapStyleId);
            if(!String.IsNullOrEmpty(normalizedSnapStyleId)||tables.ContainsKey("ProjectUserSettings")||planOp=="set-citation-style"){
                var pusTbl=requireTable("ProjectUserSettings");
                int keyCol=FindSqliteColumnIndex(pusTbl.Item2,"Key");
                int valCol=FindSqliteColumnIndex(pusTbl.Item2,"Value");
                if(keyCol<0||valCol<0)
                    throw new InvalidOperationException("Archiv-Tabelle ProjectUserSettings fehlen Pflichtspalten (Key/Value).");
                string curSid="";
                try{
                    using(var wi=System.Security.Principal.WindowsIdentity.GetCurrent()){
                        if(wi!=null&&wi.User!=null)curSid=wi.User.Value??"";
                    }
                }catch{}
                string expectedKey=String.IsNullOrEmpty(curSid)?"":(curSid+"_ProjectUserSettings_CitationStyleId_1");
                var curUserStyleVals=new List<string>();
                int anyStyleRowCount=0;
                walkStrictTable("ProjectUserSettings",pusTbl.Item1,Math.Max(keyCol,valCol)+1,delegate(object[] row){
                    string k=SqliteColStr(row,keyCol);
                    if(k.IndexOf("_ProjectUserSettings_CitationStyleId",StringComparison.OrdinalIgnoreCase)>=0||
                       String.Equals(k.Trim(),"CitationStyleId",StringComparison.OrdinalIgnoreCase)||
                       String.Equals(k.Trim(),"CitationStyle",StringComparison.OrdinalIgnoreCase)){
                        anyStyleRowCount++;
                        if(!String.IsNullOrEmpty(expectedKey)&&String.Equals(k,expectedKey,StringComparison.Ordinal)){
                            curUserStyleVals.Add(SqliteColStr(row,valCol));
                        }
                    }
                });
                if(String.IsNullOrEmpty(expectedKey)&&(!String.IsNullOrEmpty(snapStyleId)||anyStyleRowCount>0))
                    throw new InvalidOperationException("Aktuelle Windows-Benutzer-SID fuer ProjectUserSettings-Archivabgleich nicht ermittelbar.");
                if(curUserStyleVals.Count>1)
                    throw new InvalidOperationException("Mehrdeutige CitationStyleId-Eintraege fuer aktuellen Benutzer in Archiv-ProjectUserSettings.");
                string dbStyleId=curUserStyleVals.Count==1?curUserStyleVals[0]:"";
                if(!String.Equals(NormalizeArchiveStyleId(dbStyleId),normalizedSnapStyleId,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer weicht vom Vorher-Snapshot ab ('"+dbStyleId+"' vs '"+snapStyleId+"').");
            }
        }

        // Operation-specific table & target verification
        if(planCmd==null)return;
        string effOp=planOp;
        XmlElement effSource=planCmd;
        if((planOp=="undo-knowledge"||planOp=="undo-organize")&&!String.IsNullOrEmpty(runtimeRoot)){
            string jp=ExpectedSourceJournalPath(runtimeRoot,planCmd);
            if(!File.Exists(jp))throw new InvalidOperationException("Ursprungsjournal fuer Undo-Archivabgleich fehlt: "+jp);
            effSource=CitaviMacro.LoadXml(jp).DocumentElement;
            effOp=effSource.GetAttribute("operation");
        }
        Action<IEnumerable<string>,bool> verifyKnowledgeItems=delegate(IEnumerable<string> targetIds,bool verifyFields){
            var kiTbl=requireTable("KnowledgeItem");
            int idCol=FindSqliteColumnIndex(kiTbl.Item2,"ID");
            int kiRefIdCol=FindSqliteColumnIndex(kiTbl.Item2,"ReferenceID");
            if(idCol<0||kiRefIdCol<0)throw new InvalidOperationException("Archiv-Tabelle KnowledgeItem fehlen Pflichtspalten ID/ReferenceID.");
            int txtCol=FindSqliteColumnIndex(kiTbl.Item2,"Text");
            int csCol=FindSqliteColumnIndex(kiTbl.Item2,"CoreStatement");
            int modeCol=FindSqliteColumnIndex(kiTbl.Item2,"CoreStatementUpdateType");
            int prCol=FindSqliteColumnIndex(kiTbl.Item2,"PageRange");
            int fmtCol=FindSqliteColumnIndex(kiTbl.Item2,"TextSourceTextFormat");
            if(verifyFields&&(txtCol<0||csCol<0||modeCol<0||prCol<0||fmtCol<0))
                throw new InvalidOperationException("Archiv-Tabelle KnowledgeItem fehlen Pflichtspalten fuer vollstaendige Vorwertpruefung.");
            int maxC=Math.Max(idCol,kiRefIdCol)+1;
            if(verifyFields){foreach(int c in new[]{txtCol,csCol,modeCol,prCol,fmtCol})if(c+1>maxC)maxC=c+1;}
            var dbKis=new Dictionary<string,object[]>(StringComparer.Ordinal);
            walkStrictTable("KnowledgeItem",kiTbl.Item1,maxC,delegate(object[] row){
                string kid=ParseSqliteGuid(row[idCol],"KnowledgeItem.ID");
                dbKis[kid]=row;
            });
            var snapKis=EntityElements(expectedSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            foreach(string kid in targetIds){
                if(String.IsNullOrEmpty(kid))continue;
                object[] row;
                if(!dbKis.TryGetValue(kid,out row))
                    throw new InvalidOperationException("Zu aenderndes Wissenselement fehlt im SQLite-Archiv (nicht wiederherstellbar): "+kid);
                XmlElement sk;
                if(!snapKis.TryGetValue(kid,out sk))
                    throw new InvalidOperationException("Wissenselement fehlt im Vorher-Snapshot fuer Archivabgleich: "+kid);
                string dbRefId=(row.Length>kiRefIdCol&&row[kiRefIdCol]!=null)?ParseSqliteGuid(row[kiRefIdCol],"KnowledgeItem.ReferenceID"):"";
                string snapRefId=ExportedScalar(sk,"ReferenceID");
                if(!String.Equals(dbRefId,snapRefId,StringComparison.Ordinal))
                    throw new InvalidOperationException("Archiv-ReferenceID von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid+" ("+dbRefId+" vs "+snapRefId+")");
                if(verifyFields){
                    if(!String.Equals(SqliteColStr(row,txtCol),ExportedScalar(sk,"Text"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-Ausgangstext von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid);
                    if(!String.Equals(SqliteColStr(row,csCol),ExportedScalar(sk,"CoreStatement"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-CoreStatement von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid);
                    long dbMode=SqliteColInt(row,modeCol,long.MinValue);
                    string sm=ExportedScalar(sk,"CoreStatementUpdateType");
                    long snapMode=(sm=="1"||String.Equals(sm,"Manual",StringComparison.OrdinalIgnoreCase))?1L:0L;
                    if(dbMode!=snapMode)throw new InvalidOperationException("Archiv-CoreStatementUpdateType von KnowledgeItem weicht ab: "+kid);
                    if(!String.Equals(SqliteColStr(row,prCol).Replace("\r\n","\n"),ExportedScalar(sk,"PageRange").Replace("\r\n","\n"),StringComparison.Ordinal))
                        throw new InvalidOperationException("Archiv-PageRange von KnowledgeItem weicht vom Vorher-Snapshot ab: "+kid);
                    long dbFmt=SqliteColInt(row,fmtCol,long.MinValue);
                    string sf=ExportedScalar(sk,"TextSourceTextFormat");
                    long snapFmt=0L;
                    if(sf=="1"||String.Equals(sf,"Rtf",StringComparison.OrdinalIgnoreCase))snapFmt=1L;
                    else if(sf=="2"||String.Equals(sf,"Html",StringComparison.OrdinalIgnoreCase))snapFmt=2L;
                    if(dbFmt!=snapFmt)throw new InvalidOperationException("Archiv-TextSourceTextFormat von KnowledgeItem weicht ab: "+kid);
                }
            }
        };

        if(effOp=="update-knowledge-item"){
            var ids=effSource.SelectNodes("update").Cast<XmlElement>().Select(x=>x.GetAttribute("id")).ToArray();
            verifyKnowledgeItems(ids,true);
        }else if(effOp=="add-pdf-highlight"){
            var ids=effSource.SelectNodes("highlight").Cast<XmlElement>().Select(x=>x.GetAttribute("knowledgeItemId")).ToArray();
            verifyKnowledgeItems(ids,false);
        }else if(effOp=="create-knowledge-item"){
            requireTable("KnowledgeItem");
            var catIds=new HashSet<string>(StringComparer.Ordinal);
            var grpIds=new HashSet<string>(StringComparer.Ordinal);
            var kwIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(XmlElement it in effSource.SelectNodes("item")){
                foreach(string x in SplitCsv(it.GetAttribute("categoryIds")))catIds.Add(x);
                foreach(string x in SplitCsv(it.GetAttribute("groupIds")))grpIds.Add(x);
                foreach(string x in SplitCsv(it.GetAttribute("keywordIds")))kwIds.Add(x);
            }
            if(catIds.Count>0){var dbCats=readTableGuidIds("Category");foreach(string id in catIds)if(!dbCats.Contains(id))throw new InvalidOperationException("Referenzierte Kategorie fehlt im Archiv: "+id);}
            if(grpIds.Count>0){var dbGrps=readTableGuidIds("Group");foreach(string id in grpIds)if(!dbGrps.Contains(id))throw new InvalidOperationException("Referenzierte Gruppe fehlt im Archiv: "+id);}
            if(kwIds.Count>0){var dbKws=readTableGuidIds("Keyword");foreach(string id in kwIds)if(!dbKws.Contains(id))throw new InvalidOperationException("Referenziertes Schlagwort fehlt im Archiv: "+id);}
        }else if(effOp=="reorder-categories"){
            var spec=effSource["reorderCategories"];
            if(spec!=null){
                var dbCats=readTableGuidIds("Category");
                string parId=spec.GetAttribute("parentCategoryId");
                if(!String.IsNullOrEmpty(parId)&&!dbCats.Contains(parId))throw new InvalidOperationException("Elternkategorie fehlt im Archiv: "+parId);
                string ordAttr=planOp=="undo-organize"?"afterOrder":"expectedOrder";
                foreach(string cid in SplitCsv(spec.GetAttribute(ordAttr)))if(!dbCats.Contains(cid))throw new InvalidOperationException("Zu sortierende Kategorie fehlt im Archiv: "+cid);
            }
        }else if(effOp=="reorder-organizer"){
            var spec=effSource["reorderOrganizer"];
            if(spec!=null){
                var dbCats=readTableGuidIds("Category");
                string catId=spec.GetAttribute("categoryId");
                if(!dbCats.Contains(catId))throw new InvalidOperationException("Organizer-Kategorie fehlt im Archiv: "+catId);
                string ordAttr=planOp=="undo-organize"?"afterOrder":"expectedOrder";
                string[] ids=SplitCsv(spec.GetAttribute(ordAttr));
                verifyKnowledgeItems(ids,false);
                // P0-1 (10.1-rc5): Verify BOTH membership AND exact KnowledgeItemIndex order in KnowledgeItemCategory!
                var kicTbl=requireTable("KnowledgeItemCategory");
                int kicKiCol=FindSqliteColumnIndex(kicTbl.Item2,"KnowledgeItemID");
                int kicCatCol=FindSqliteColumnIndex(kicTbl.Item2,"CategoryID");
                int kicIdxCol=FindSqliteColumnIndex(kicTbl.Item2,"KnowledgeItemIndex");
                if(kicKiCol<0||kicCatCol<0||kicIdxCol<0)
                    throw new InvalidOperationException("Archiv-Tabelle KnowledgeItemCategory fehlen Pflichtspalten (KnowledgeItemID/CategoryID/KnowledgeItemIndex).");
                var catRows=new List<Tuple<long,string>>();
                var seenKicIdx=new HashSet<long>();
                walkStrictTable("KnowledgeItemCategory",kicTbl.Item1,Math.Max(Math.Max(kicKiCol,kicCatCol),kicIdxCol)+1,delegate(object[] row){
                    string rCat=ParseSqliteGuid(row[kicCatCol],"KnowledgeItemCategory.CategoryID");
                    if(!String.Equals(rCat,catId,StringComparison.Ordinal))return;
                    string rKi=ParseSqliteGuid(row[kicKiCol],"KnowledgeItemCategory.KnowledgeItemID");
                    long rIdx=SqliteColStrictInt(row,kicIdxCol,"KnowledgeItemCategory.KnowledgeItemIndex fuer "+rKi);
                    if(!seenKicIdx.Add(rIdx))
                        throw new InvalidOperationException("Doppelter KnowledgeItemIndex ("+rIdx+") in Kategorie "+catId+".");
                    catRows.Add(Tuple.Create(rIdx,rKi));
                });
                var dbOrdered=catRows.OrderBy(t=>t.Item1).Select(t=>t.Item2).ToArray();
                if(!dbOrdered.SequenceEqual(ids))
                    throw new InvalidOperationException("Archiv-Organizer-Reihenfolge (KnowledgeItemIndex) weicht fuer Kategorie "+catId+" vom Vorherstand ab.");
            }
        }else if(effOp=="add-subheading"){
            var spec=effSource["subheading"];
            if(spec!=null){
                var dbCats=readTableGuidIds("Category");
                string catId=spec.GetAttribute("categoryId");
                if(!dbCats.Contains(catId))throw new InvalidOperationException("Subheading-Zielkategorie fehlt im Archiv: "+catId);
                requireTable("KnowledgeItem");
                requireTable("KnowledgeItemCategory");
                string afterId=spec.GetAttribute("afterId");
                if(!String.IsNullOrEmpty(afterId)){
                    verifyKnowledgeItems(new[]{afterId},false);
                    var kic=readJoinTable("KnowledgeItemCategory","KnowledgeItemID","CategoryID");
                    HashSet<string> cats;if(!kic.TryGetValue(afterId,out cats)||!cats.Contains(catId))throw new InvalidOperationException("Subheading afterId-Zuordnung fehlt im SQLite-Archiv: "+afterId);
                }
            }
        }else if(effOp=="assign-groups"||effOp=="assign-keywords"){
            bool isGrp=effOp=="assign-groups";
            var dbTags=readTableGuidIds(isGrp?"Group":"Keyword");
            var dbLinks=readJoinTable(isGrp?"ReferenceGroup":"ReferenceKeyword","ReferenceID",isGrp?"GroupID":"KeywordID");
            foreach(XmlElement a in effSource.SelectNodes("assignment")){
                string rid=a.GetAttribute("referenceId");
                string expAttr=planOp=="undo-organize"?"afterIds":"expectedIds";
                string tgtAttr=planOp=="undo-organize"?"beforeIds":"targetIds";
                var expSet=new HashSet<string>(SplitCsv(a.GetAttribute(expAttr)),StringComparer.Ordinal);
                foreach(string tid in expSet)if(!dbTags.Contains(tid))throw new InvalidOperationException("Vorher-Tag fehlt im Archiv: "+tid);
                foreach(string tid in SplitCsv(a.GetAttribute(tgtAttr)))if(!dbTags.Contains(tid))throw new InvalidOperationException("Ziel-Tag fehlt im Archiv: "+tid);
                HashSet<string> actualTags;
                if(!dbLinks.TryGetValue(rid,out actualTags))actualTags=new HashSet<string>(StringComparer.Ordinal);
                if(!actualTags.SetEquals(expSet))
                    throw new InvalidOperationException("Archiv-Zuordnungsstand ("+(isGrp?"ReferenceGroup":"ReferenceKeyword")+") weicht fuer Titel "+rid+" vom Vorherstand ab.");
            }
        }else if(effOp=="update-task"){
            var tkTbl=requireTable("TaskItem");
            int idCol=FindSqliteColumnIndex(tkTbl.Item2,"ID");
            int tkRefIdCol=FindSqliteColumnIndex(tkTbl.Item2,"ReferenceID");
            int nameCol=FindSqliteColumnIndex(tkTbl.Item2,"Name");
            int stCol=FindSqliteColumnIndex(tkTbl.Item2,"State");
            int impCol=FindSqliteColumnIndex(tkTbl.Item2,"Importance");
            int notesCol=FindSqliteColumnIndex(tkTbl.Item2,"Notes");
            // P0-1 (10.1-rc6): Require ALL 6 TaskItem columns (incl. ReferenceID) and compare ReferenceID, Name, Notes, State AND Importance!
            if(idCol<0||tkRefIdCol<0||nameCol<0||stCol<0||impCol<0||notesCol<0)
                throw new InvalidOperationException("Archiv-Tabelle TaskItem fehlen Pflichtspalten (ID/ReferenceID/Name/State/Importance/Notes).");
            int maxC=Math.Max(Math.Max(Math.Max(idCol,tkRefIdCol),Math.Max(nameCol,stCol)),Math.Max(impCol,notesCol))+1;
            var dbTasks=new Dictionary<string,object[]>(StringComparer.Ordinal);
            walkStrictTable("TaskItem",tkTbl.Item1,maxC,delegate(object[] row){
                dbTasks[ParseSqliteGuid(row[idCol],"TaskItem.ID")]=row;
            });
            var snapTasks=EntityElements(expectedSnapshot,"TaskItems","TaskItem","TaskItems");
            var stateEnumType=typeof(TaskItem).GetProperty("State")==null?null:typeof(TaskItem).GetProperty("State").PropertyType;
            var impEnumType=typeof(TaskItem).GetProperty("Importance")==null?null:typeof(TaskItem).GetProperty("Importance").PropertyType;
            foreach(XmlElement tEl in effSource.SelectNodes("task")){
                string tid=tEl.GetAttribute("id");
                object[] row;XmlElement st;
                if(!dbTasks.TryGetValue(tid,out row)||!snapTasks.TryGetValue(tid,out st))
                    throw new InvalidOperationException("Zu aendernde Aufgabe fehlt im SQLite-Archiv: "+tid);
                // P0-1 (10.1-rc6): Verify exact ReferenceID binding (including empty/NULL for project-level tasks)!
                string dbRefId=(row.Length>tkRefIdCol&&row[tkRefIdCol]!=null)?ParseSqliteGuid(row[tkRefIdCol],"TaskItem.ReferenceID"):"";
                string snapRefId=ExportedScalar(st,"ReferenceID");
                if(!String.Equals(dbRefId,snapRefId,StringComparison.Ordinal))
                    throw new InvalidOperationException("Archiv-ReferenceID von TaskItem weicht vom Vorher-Snapshot ab: "+tid+" ("+dbRefId+" vs "+snapRefId+")");
                if(!String.Equals(SqliteColStr(row,nameCol),ExportedScalar(st,"Name"),StringComparison.Ordinal))
                    throw new InvalidOperationException("Archiv-Aufgabenname weicht vom Vorher-Snapshot ab: "+tid);
                if(!String.Equals(SqliteColStr(row,notesCol),ExportedScalar(st,"Notes"),StringComparison.Ordinal))
                    throw new InvalidOperationException("Archiv-Aufgabennotiz weicht vom Vorher-Snapshot ab: "+tid);
                long dbState=SqliteColInt(row,stCol,long.MinValue);
                long snapState=ParseSqliteEnumInt(ExportedScalar(st,"State","TaskStatus"),stateEnumType,0L);
                if(dbState!=snapState)
                    throw new InvalidOperationException("Archiv-Aufgabenstatus (State) weicht vom Vorher-Snapshot ab: "+tid+" ("+dbState+" vs "+snapState+")");
                long dbImp=SqliteColInt(row,impCol,long.MinValue);
                long snapImp=ParseSqliteEnumInt(ExportedScalar(st,"Importance"),impEnumType,0L);
                if(dbImp!=snapImp)
                    throw new InvalidOperationException("Archiv-Aufgabenprioritaet (Importance) weicht vom Vorher-Snapshot ab: "+tid+" ("+dbImp+" vs "+snapImp+")");
            }
        }else if(effOp=="add-task"){
            requireTable("TaskItem");
        }else if(effOp=="add-reference-link"){
            requireTable("EntityLink");
        }else if(effOp=="set-citation-style"){
            requireTable("ProjectUserSettings");
        }else if(effOp=="add-saved-search"){
            requireTable("ProjectSettings");
        }else if(effOp=="rename-categories"||effOp=="assign-categories"||effOp=="create-category-paths"||effOp=="create-categories"||effOp=="assign-categories-batch"){
            var catTbl=requireTable("Category");
            if(effOp=="rename-categories"||effOp=="assign-categories"){
                int idCol=FindSqliteColumnIndex(catTbl.Item2,"ID");
                int nameCol=FindSqliteColumnIndex(catTbl.Item2,"Name");
                if(idCol<0||nameCol<0)throw new InvalidOperationException("Archiv-Tabelle Category fehlen Pflichtspalten ID/Name.");
                var dbCats=new Dictionary<string,string>(StringComparer.Ordinal);
                walkStrictTable("Category",catTbl.Item1,Math.Max(idCol,nameCol)+1,delegate(object[] row){
                    dbCats[ParseSqliteGuid(row[idCol],"Category.ID")]=SqliteColStr(row,nameCol);
                });
                if(effOp=="rename-categories"){
                    foreach(XmlElement rn in effSource.SelectNodes("rename")){
                        string cid=rn.GetAttribute("id"),expName=rn.GetAttribute("expectedName");
                        string dbName;if(!dbCats.TryGetValue(cid,out dbName)||dbName!=expName)throw new InvalidOperationException("Umzubenennende Kategorie fehlt oder weicht im Archiv ab: "+cid);
                    }
                }else{
                    foreach(XmlElement cEl in effSource.SelectNodes("assignment/category")){
                        string cid=cEl.GetAttribute("id");
                        if(!dbCats.ContainsKey(cid))throw new InvalidOperationException("Zuzuordnende Kategorie fehlt im Archiv: "+cid);
                    }
                }
            }
        }else if(effOp=="set-person-sex"||effOp=="create-person"||effOp=="rename-person"||effOp=="replace-reference-persons"||effOp=="merge-persons"||effOp=="undo-persons"){
            var dbPersons=readTableGuidIds("Person");
            foreach(XmlElement pe in expectedSnapshot.SelectNodes("Persons/Person")){
                string pid=pe.GetAttribute("id");
                if(!dbPersons.Contains(pid))throw new InvalidOperationException("Person fehlt im SQLite-Archiv: "+pid);
            }
        }else if(effOp=="edit-periodicals"||effOp=="create-periodical"||effOp=="merge-periodicals"||effOp=="set-reference-periodical"){
            var dbPers=readTableGuidIds("Periodical");
            foreach(XmlElement pe in expectedSnapshot.SelectNodes("Periodicals/Periodical")){
                string pid=pe.GetAttribute("id");
                if(!dbPers.Contains(pid))throw new InvalidOperationException("Zeitschrift fehlt im SQLite-Archiv: "+pid);
            }
        }else if(effOp=="set-reference-series"){
            if(expectedSnapshot.SelectNodes("SeriesTitles/SeriesTitle").Count>0||tables.ContainsKey("SeriesTitle")){
                var dbSers=readTableGuidIds("SeriesTitle");
                foreach(XmlElement se in expectedSnapshot.SelectNodes("SeriesTitles/SeriesTitle")){
                    string sid=se.GetAttribute("id");
                    if(!dbSers.Contains(sid))throw new InvalidOperationException("Schriftenreihe fehlt im SQLite-Archiv: "+sid);
                }
            }
        }else if(effOp=="set-parent-reference"||effOp=="convert-commentary"||effOp=="change-reference-type"||effOp=="undo-relations"){
            if(expectedSnapshot.SelectNodes("ReferenceReferences/OnetoN").Count>0||tables.ContainsKey("ReferenceReference")){
                var dbRr=readJoinTable("ReferenceReference","ParentReferenceID","ChildReferenceID");
                var snapRr=ParseOnetoNByLeft(expectedSnapshot,"ReferenceReferences");
                if(dbRr.Count!=snapRr.Count)throw new InvalidOperationException("Anzahl der Eltern-Kind-Zuordnungen im Archiv (ReferenceReference) weicht vom Snapshot ab.");
                foreach(var kv in snapRr){
                    HashSet<string> kids;if(!dbRr.TryGetValue(kv.Key,out kids))kids=new HashSet<string>(StringComparer.Ordinal);
                    if(!kids.SetEquals(kv.Value))throw new InvalidOperationException("Archiv-Eltern-Kind-Zuordnung (ReferenceReference) weicht vom Vorher-Snapshot ab fuer Eltern-ID "+kv.Key);
                }
            }
        }
    }
    static void VerifyArchiveInfoContent(byte[] infoBytes,XmlElement proof,XmlElement plan,DateTime now){
        var fields=StrictJsonParser.ParseTopLevelStrings(infoBytes);
        string origName,archiveDateStr;
        if(!fields.TryGetValue("OriginalProjectName",out origName)||!fields.TryGetValue("ArchiveDateTime",out archiveDateStr))
            throw new InvalidOperationException("ArchiveInfo.json fehlen OriginalProjectName oder ArchiveDateTime.");
        if(!String.Equals(origName,plan.GetAttribute("projectName"),StringComparison.Ordinal))
            throw new InvalidOperationException("ArchiveInfo.json OriginalProjectName stimmt nicht mit dem Planprojekt ueberein.");
        DateTimeOffset archiveDto;
        if(!DateTimeOffset.TryParse(archiveDateStr,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out archiveDto))
            throw new InvalidOperationException("ArchiveInfo.json ArchiveDateTime ist ungueltig.");
        DateTime archiveUtc=archiveDto.UtcDateTime;
        // P2-3: Exclusive < 24h boundary (>= 24h rejected).
        if(archiveUtc>now||now-archiveUtc>=TimeSpan.FromHours(24))
            throw new InvalidOperationException("ArchiveInfo.json ArchiveDateTime ist zukuenftig oder nicht juenger als 24 Stunden.");
        DateTime proofCreatedUtc;
        if(!TryParseUtcTimestamp(proof.GetAttribute("archiveCreatedUtc"),out proofCreatedUtc)||archiveUtc!=proofCreatedUtc)
            throw new InvalidOperationException("ArchiveInfo.json ArchiveDateTime stimmt nicht mit archiveCreatedUtc des Archivbelegs ueberein.");
    }
    static void VerifyArchiveZipSqlite(Stream stream,XmlElement proof,XmlElement plan,XmlElement expectedSnapshot,DateTime now,string runtimeRoot){
        stream.Position=0;
        if(stream.Length<22)throw new InvalidOperationException("Archivdatei ist zu klein fuer ein gueltiges ZIP-Archiv.");
        var sig=new byte[4];
        if(stream.Read(sig,0,4)!=4||sig[0]!=0x50||sig[1]!=0x4B||sig[2]!=0x03||sig[3]!=0x04)
            throw new InvalidOperationException("Archivdatei hat keinen gueltigen ZIP-Kopf.");
        int tailLen=(int)Math.Min(stream.Length,65557L);
        long tailStart=stream.Length-tailLen;
        stream.Position=tailStart;
        var tail=new byte[tailLen];ReadExact(stream,tail,tailLen);
        int eocdPos=-1;
        for(int i=tailLen-22;i>=0;i--){
            if(ReadU32(tail,i)==0x06054B50u&&i+22+ReadU16(tail,i+20)==tailLen){eocdPos=i;break;}
        }
        if(eocdPos<0)throw new InvalidOperationException("ZIP-End-of-Central-Directory fehlt.");
        long eocdFileOffset=tailStart+eocdPos;
        long totalEntries=ReadU16(tail,eocdPos+10);
        long cdSize=ReadU32(tail,eocdPos+12);
        long cdOffset=ReadU32(tail,eocdPos+16);
        if(totalEntries==0xFFFF||cdSize==0xFFFFFFFFu||cdOffset==0xFFFFFFFFu){
            if(eocdFileOffset<20)throw new InvalidOperationException("ZIP64-Locator fehlt.");
            stream.Position=eocdFileOffset-20;
            var loc=new byte[20];ReadExact(stream,loc,20);
            if(ReadU32(loc,0)!=0x07064B50u)throw new InvalidOperationException("Ungueltiger ZIP64-Locator.");
            long zip64EocdOffset=(long)ReadU64(loc,8);
            if(zip64EocdOffset<0||stream.Length<56||zip64EocdOffset>stream.Length-56)throw new InvalidOperationException("Ungueltiger ZIP64-EOCD-Offset.");
            stream.Position=zip64EocdOffset;
            var z64=new byte[56];ReadExact(stream,z64,56);
            if(ReadU32(z64,0)!=0x06064B50u)throw new InvalidOperationException("Ungueltiger ZIP64-EOCD.");
            totalEntries=(long)ReadU64(z64,32);
            cdSize=(long)ReadU64(z64,40);
            cdOffset=(long)ReadU64(z64,48);
        }
        if(totalEntries<2||totalEntries>100000||cdOffset<0||cdSize<0||cdOffset>stream.Length||cdSize>stream.Length-cdOffset||cdSize>67108864L)
            throw new InvalidOperationException("ZIP-Central-Directory ungueltig oder zu gross.");
        stream.Position=cdOffset;
        var cd=new byte[(int)cdSize];ReadExact(stream,cd,(int)cdSize);
        int pos=0,archiveInfoCount=0,ctv6Count=0;
        byte[] archiveInfoBytes=null;
        byte[] ctv6Bytes=null;
        var zipAttachments=new Dictionary<string,Tuple<long,string>>(StringComparer.OrdinalIgnoreCase);
        for(long idx=0;idx<totalEntries;idx++){
            if(pos+46>cd.Length||ReadU32(cd,pos)!=0x02014B50u)throw new InvalidOperationException("Ungueltiger ZIP-Central-Directory-Eintrag.");
            ushort flags=ReadU16(cd,pos+8),method=ReadU16(cd,pos+10);
            if((flags&0x0001)!=0)throw new InvalidOperationException("Verschluesselte ZIP-Archive sind nicht zulaessig.");
            uint expectedCrc=ReadU32(cd,pos+16);
            long compSize=ReadU32(cd,pos+20),uncompSize=ReadU32(cd,pos+24);
            int nameLen=ReadU16(cd,pos+28),extraLen=ReadU16(cd,pos+30),commentLen=ReadU16(cd,pos+32);
            long localOffset=ReadU32(cd,pos+42);
            int entryEnd=pos+46+nameLen+extraLen+commentLen;
            if(entryEnd>cd.Length)throw new InvalidOperationException("ZIP-Central-Directory-Eintrag abgeschnitten.");
            var enc=(flags&0x0800)!=0?(Encoding)new UTF8Encoding(false,false):Encoding.GetEncoding(437);
            string fullName=enc.GetString(cd,pos+46,nameLen);
            if(uncompSize==0xFFFFFFFFu||compSize==0xFFFFFFFFu||localOffset==0xFFFFFFFFu){
                int ep=pos+46+nameLen,epEnd=ep+extraLen;
                while(ep+4<=epEnd){
                    ushort tag=ReadU16(cd,ep),sz=ReadU16(cd,ep+2);ep+=4;
                    if(ep+sz>epEnd)break;
                    if(tag==0x0001){
                        int zp=ep;
                        if(uncompSize==0xFFFFFFFFu&&zp+8<=ep+sz){uncompSize=(long)ReadU64(cd,zp);zp+=8;}
                        if(compSize==0xFFFFFFFFu&&zp+8<=ep+sz){compSize=(long)ReadU64(cd,zp);zp+=8;}
                        if(localOffset==0xFFFFFFFFu&&zp+8<=ep+sz){localOffset=(long)ReadU64(cd,zp);}
                        break;
                    }
                    ep+=sz;
                }
            }
            pos=entryEnd;
            string normalized=(fullName??"").Replace('\\','/');
            bool isDir=normalized.EndsWith("/",StringComparison.Ordinal);
            string entrySha;
            if(String.Equals(normalized,"ArchiveInfo.json",StringComparison.Ordinal)){
                archiveInfoCount++;
                if(uncompSize<=0||uncompSize>65536)throw new InvalidOperationException("ArchiveInfo.json ueberschreitet 64 KiB oder ist leer.");
                archiveInfoBytes=VerifyZipEntryCrcAndRead(stream,localOffset,method,compSize,uncompSize,expectedCrc,65536,true,out entrySha);
            }else if(normalized.EndsWith(".ctv6",StringComparison.OrdinalIgnoreCase)&&!isDir){
                ctv6Count++;
                if(uncompSize<512||uncompSize>67108864L)throw new InvalidOperationException("Archivdatenbank (.ctv6) zu klein oder ueberschreitet 64 MiB.");
                ctv6Bytes=VerifyZipEntryCrcAndRead(stream,localOffset,method,compSize,uncompSize,expectedCrc,67108864,true,out entrySha);
            }else if(!isDir){
                // P0 (10.1-rc4): Verify CRC-32 + stream SHA-256 of every entry in the locked archive stream!
                VerifyZipEntryCrcAndRead(stream,localOffset,method,compSize,uncompSize,expectedCrc,0,false,out entrySha);
                if(normalized.StartsWith("Citavi Attachments/",StringComparison.OrdinalIgnoreCase)){
                    string sub=normalized.Substring("Citavi Attachments/".Length);
                    if(!sub.StartsWith("Covers/",StringComparison.OrdinalIgnoreCase)&&!sub.StartsWith("RecycleBin/",StringComparison.OrdinalIgnoreCase)){
                        if(sub.IndexOf('/')>=0||String.IsNullOrEmpty(sub))
                            throw new InvalidOperationException("Unerwarteter Unterpfad in Citavi Attachments: "+normalized);
                        if(zipAttachments.ContainsKey(normalized))
                            throw new InvalidOperationException("Doppelter Archiv-Anhangseintrag im ZIP: "+normalized);
                        zipAttachments[normalized]=Tuple.Create(uncompSize,entrySha);
                    }
                }
            }
        }
        if(archiveInfoCount!=1||ctv6Count!=1||archiveInfoBytes==null||ctv6Bytes==null)
            throw new InvalidOperationException("Archivdatei ist kein gueltiges Citavi-ZIP+SQLite-Archiv (eindeutige ArchiveInfo.json <= 64 KiB und genau eine gueltige .ctv6-Datenbank erforderlich).");
        VerifyArchiveInfoContent(archiveInfoBytes,proof,plan,now);
        // P0 (10.1-rc4): Verify real SQLite Reference, Location, 1:1 ZIP attachment mapping AND affected before-state!
        VerifySqliteArchiveContent(ctv6Bytes,expectedSnapshot,plan,zipAttachments,runtimeRoot);
    }
    internal static IDisposable ArchiveAnchorLease(XmlElement proof,XmlElement plan,DateTime now,bool isBeginSave){
        if(proof==null||proof.Name!="archiveEvidence"||proof.GetAttribute("schema")!="1"||proof.GetAttribute("projectKey")!=plan.GetAttribute("projectKey")||proof.GetAttribute("projectPath")!=plan.GetAttribute("projectPath")||proof.GetAttribute("projectName")!=plan.GetAttribute("projectName")||proof.GetAttribute("referenceIdsVerified")!="true"||proof.GetAttribute("attachmentMappingVerified")!="true"||proof.GetAttribute("crcVerified")!="true")
            throw new InvalidOperationException("Gepruefter passender Archivbeleg fehlt.");
        RequireArchiveFreshness(proof,now,isBeginSave);
        string path=CloudAttachmentUpload.LocalPath(proof.GetAttribute("archivePath"),"archive");
        var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,CitaviPdfImport.HashBuffer);
        try{
            using(var hash=System.Security.Cryptography.SHA256.Create())if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant()!=proof.GetAttribute("archiveSha256"))throw new InvalidOperationException("Archivdatei stimmt nicht mit Pruefbeleg ueberein.");
            return stream;
        }catch{stream.Dispose();throw;}
    }
    public static IDisposable ArchiveLease(XmlElement proof,XmlElement plan,DateTime now,string runtimeRoot=null){
        return ArchiveLeaseForSnapshot(proof,plan,SnapshotNode(plan),now,false,null,null,runtimeRoot);
    }
    internal static IDisposable ArchiveLeaseForSnapshot(XmlElement proof,XmlElement plan,XmlElement expectedSnapshot,DateTime now,bool isBeginSave,XmlElement alternateExpectedSnapshot=null,XmlElement archiveContentSnapshot=null,string runtimeRoot=null){
        bool snapshotMatch=proof!=null&&(proof.GetAttribute("snapshotSha256")==Hash(expectedSnapshot)||(alternateExpectedSnapshot!=null&&proof.GetAttribute("snapshotSha256")==Hash(alternateExpectedSnapshot)));
        if(proof==null||proof.Name!="archiveEvidence"||proof.GetAttribute("schema")!="1"||proof.GetAttribute("projectKey")!=plan.GetAttribute("projectKey")||proof.GetAttribute("projectPath")!=plan.GetAttribute("projectPath")||proof.GetAttribute("projectName")!=plan.GetAttribute("projectName")||!snapshotMatch||proof.GetAttribute("referenceIdsVerified")!="true"||proof.GetAttribute("attachmentMappingVerified")!="true"||proof.GetAttribute("crcVerified")!="true")throw new InvalidOperationException("Gepruefter passender Archivbeleg fehlt.");
        RequireArchiveFreshness(proof,now,isBeginSave);
        XmlElement contentSnap=archiveContentSnapshot??expectedSnapshot;
        var expected=ReferenceIds(contentSnap);var actual=new HashSet<string>(proof.SelectNodes("references/reference").Cast<XmlElement>().Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);int count;if(!Int32.TryParse(proof.GetAttribute("referenceCount"),System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out count)||count!=expected.Count||actual.Count!=count||proof.SelectNodes("references/reference").Count!=count||!actual.SetEquals(expected))throw new InvalidOperationException("Archiv-Titelzahl oder IDs abweichend.");
        string path=CloudAttachmentUpload.LocalPath(proof.GetAttribute("archivePath"),"archive");var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,CitaviPdfImport.HashBuffer);
        try{
            using(var hash=System.Security.Cryptography.SHA256.Create())if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant()!=proof.GetAttribute("archiveSha256"))throw new InvalidOperationException("Archivdatei stimmt nicht mit Pruefbeleg ueberein.");
            VerifyArchiveZipSqlite(stream,proof,plan,contentSnap,now,runtimeRoot);
            return stream;
        }catch{stream.Dispose();throw;}
    }
    static readonly HashSet<string> UiOnlyUserSettingsFields=new HashSet<string>(StringComparer.Ordinal){
        "LastReferenceId","ActiveCategoryId","ShowCategoryClassification","SearchMruQueries","SortOrder","SortOrderImport"
    };
    static bool TryFindUserSettingsDiff(XmlElement beforeSnapshot,XmlElement afterSnapshot,out string diffDetail){
        diffDetail="";
        XmlElement bPus=beforeSnapshot==null?null:beforeSnapshot["ProjectUserSettings"];
        XmlElement aPus=afterSnapshot==null?null:afterSnapshot["ProjectUserSettings"];
        var bMap=new SortedDictionary<string,string>(StringComparer.Ordinal);
        var aMap=new SortedDictionary<string,string>(StringComparer.Ordinal);
        var bRaw=new Dictionary<string,string>(StringComparer.Ordinal);
        var aRaw=new Dictionary<string,string>(StringComparer.Ordinal);
        if(bPus!=null){
            foreach(XmlAttribute attr in bPus.Attributes){if(!UiOnlyUserSettingsFields.Contains(attr.Name)){bMap["@"+attr.Name]=attr.Value;bRaw["@"+attr.Name]=attr.Value;}}
            foreach(XmlNode n in bPus.ChildNodes){
                var el=n as XmlElement;
                if(el==null||UiOnlyUserSettingsFields.Contains(el.Name))continue;
                bMap[el.Name]=CanonicalXml(el);bRaw[el.Name]=el.InnerText;
            }
        }
        if(aPus!=null){
            foreach(XmlAttribute attr in aPus.Attributes){if(!UiOnlyUserSettingsFields.Contains(attr.Name)){aMap["@"+attr.Name]=attr.Value;aRaw["@"+attr.Name]=attr.Value;}}
            foreach(XmlNode n in aPus.ChildNodes){
                var el=n as XmlElement;
                if(el==null||UiOnlyUserSettingsFields.Contains(el.Name))continue;
                aMap[el.Name]=CanonicalXml(el);aRaw[el.Name]=el.InnerText;
            }
        }
        foreach(string k in bMap.Keys.Union(aMap.Keys).OrderBy(x=>x,StringComparer.Ordinal)){
            string bv,av;
            bool hasB=bMap.TryGetValue(k,out bv),hasA=aMap.TryGetValue(k,out av);
            if(!hasB||!hasA||bv!=av){
                string bText=hasB?bRaw[k]:"<fehlt>";
                string aText=hasA?aRaw[k]:"<fehlt>";
                diffDetail=k+" (vorher='"+bText+"', nachher='"+aText+"')";
                return true;
            }
        }
        return false;
    }
    static void VerifyUserSettingsUnchanged(XmlElement beforeSnapshot,XmlElement afterSnapshot,string op){
        string diff;
        if(TryFindUserSettingsDiff(beforeSnapshot,afterSnapshot,out diff))
            throw new InvalidOperationException("Ungeplante Aenderung in ProjectUserSettings waehrend "+op+": "+diff);
    }
    // P1-2 (10.1-rc5): Shared helper to extract ordered KnowledgeItem IDs for a category with strict :position checking.
    static string[] ReadStrictOrganizerPositions(XmlElement snapshot,string categoryId,out bool allHavePos){
        var map=ParseOnetoNByLeft(snapshot,"KnowledgeItemCategories");
        var posItems=new List<Tuple<double,string>>();
        allHavePos=true;
        foreach(var kv in map){
            foreach(string val in kv.Value){
                if(val==categoryId){allHavePos=false;}
                else if(val.StartsWith(categoryId+":",StringComparison.Ordinal)){
                    string rawPos=val.Substring(categoryId.Length+1);
                    double pNum;
                    if(Double.TryParse(rawPos,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out pNum)&&!Double.IsNaN(pNum)&&!Double.IsInfinity(pNum))
                        posItems.Add(Tuple.Create(pNum,kv.Key));
                    else allHavePos=false;
                }
            }
        }
        return posItems.OrderBy(t=>t.Item1).ThenBy(t=>t.Item2,StringComparer.Ordinal).Select(t=>t.Item2).ToArray();
    }
    static void VerifyOrganizerKnowledgeItemCategories(XmlElement beforeSnapshot,XmlElement afterSnapshot,string categoryId,string allowedNewKiId,string[] expectedOrder=null,string expectedNewPos=null){
        var b=ParseOnetoNByLeft(beforeSnapshot,"KnowledgeItemCategories");
        var a=ParseOnetoNByLeft(afterSnapshot,"KnowledgeItemCategories");
        Func<List<string>,string[]> otherEntries=delegate(List<string> vals){
            return vals.Where(v=>!(v==categoryId||v.StartsWith(categoryId+":",StringComparison.Ordinal))).ToArray();
        };
        Func<List<string>,bool> hasTargetCat=delegate(List<string> vals){
            return vals.Any(v=>v==categoryId||v.StartsWith(categoryId+":",StringComparison.Ordinal));
        };
        foreach(var kv in b){
            List<string> av;
            if(!a.TryGetValue(kv.Key,out av))throw new InvalidOperationException("KnowledgeItemCategories-Eintrag unerwartet entfernt: "+kv.Key);
            if(!otherEntries(kv.Value).SequenceEqual(otherEntries(av)))
                throw new InvalidOperationException("Unbeteiligte Kategorie-Zuordnung in KnowledgeItemCategories veraendert fuer KI "+kv.Key);
            if(hasTargetCat(kv.Value)!=hasTargetCat(av))
                throw new InvalidOperationException("Zugehoerigkeit zu Kategorie "+categoryId+" unerwartet geaendert fuer KI "+kv.Key);
        }
        foreach(var kv in a){
            if(b.ContainsKey(kv.Key))continue;
            if(String.IsNullOrEmpty(allowedNewKiId)||kv.Key!=allowedNewKiId)
                throw new InvalidOperationException("Ungeplanter neuer Eintrag in KnowledgeItemCategories: "+kv.Key);
            if(otherEntries(kv.Value).Length!=0||!hasTargetCat(kv.Value))
                throw new InvalidOperationException("Neues Subheading wurde unerwarteten Kategorien zugeordnet.");
        }
        // P1-6: Require allowedNewKiId to actually appear in afterSnapshot for categoryId!
        if(!String.IsNullOrEmpty(allowedNewKiId)){
            List<string> newAv;
            if(!a.TryGetValue(allowedNewKiId,out newAv)||!hasTargetCat(newAv))
                throw new InvalidOperationException("Neues Subheading fehlt in KnowledgeItemCategories fuer Kategorie "+categoryId);
        }
        // P1-6 & P1-2 (10.1-rc5): Fail closed when expectedOrder or expectedNewPos is required and ANY :position is missing!
        bool allHavePos;
        var orderedIds=ReadStrictOrganizerPositions(afterSnapshot,categoryId,out allHavePos);
        bool orderRequired=(expectedOrder!=null&&expectedOrder.Length>0)||!String.IsNullOrEmpty(expectedNewPos);
        if(orderRequired&&(!allHavePos||orderedIds.Length==0))
            throw new InvalidOperationException("Exportierte KnowledgeItemCategories enthalten unvollstaendige Positionsdaten fuer Kategorie "+categoryId+".");
        if(allHavePos&&orderedIds.Length>0){
            if(expectedOrder!=null&&expectedOrder.Length>0&&!orderedIds.SequenceEqual(expectedOrder))
                throw new InvalidOperationException("Exportierte Organizer-Positionsfolge in KnowledgeItemCategories weicht vom Planziel ab.");
            if(!String.IsNullOrEmpty(allowedNewKiId)&&!String.IsNullOrEmpty(expectedNewPos)){
                if(expectedNewPos=="first"&&orderedIds[0]!=allowedNewKiId)
                    throw new InvalidOperationException("Neues Subheading steht in KnowledgeItemCategories nicht an Position 0.");
                if(expectedNewPos=="end"&&orderedIds[orderedIds.Length-1]!=allowedNewKiId)
                    throw new InvalidOperationException("Neues Subheading steht in KnowledgeItemCategories nicht am Ende.");
            }
        }
    }
    static void VerifyLiveHighlight(Project p,string lid,string aid,string plannedKiId,string plannedLocId,XmlElement hlSpec){
        if(p==null)return;
        var liveLink=p.EntityLinks.FirstOrDefault(l=>l.Id.ToString()==lid&&l.Indication==EntityLink.PdfKnowledgeItemIndication);
        if(liveLink==null||liveLink.Target==null||CitaviReadAndInspect.GetGuidStr(liveLink.Target)!=aid)
            throw new InvalidOperationException("Live-SDK PdfKnowledgeItem-Link oder Annotation fehlt: "+lid);
        // P1-10: Verify Source KI, Target Location, OriginalColor, and Quads on live SDK objects!
        if(!String.IsNullOrEmpty(plannedKiId)&&CitaviReadAndInspect.GetGuidStr(liveLink.Source)!=plannedKiId)
            throw new InvalidOperationException("Live-SDK Highlight-Quelle stimmt nicht mit geplantem Wissenselement ueberein: "+lid);
        object liveAnn=liveLink.Target;
        object liveLoc=CitaviReadAndInspect.GetProp(liveAnn,"Location");
        if(!String.IsNullOrEmpty(plannedLocId)&&CitaviReadAndInspect.GetGuidStr(liveLoc)!=plannedLocId)
            throw new InvalidOperationException("Live-SDK Annotation-Location stimmt nicht mit geplanter Location ueberein: "+aid);
        if(hlSpec!=null){
            var expColor=CitaviKnowledgePdf.ParseHighlightColor(hlSpec.GetAttribute("color"));
            object actColorObj=CitaviReadAndInspect.GetProp(liveAnn,"OriginalColor");
            if(actColorObj is System.Drawing.Color&&((System.Drawing.Color)actColorObj).ToArgb()!=expColor.ToArgb())
                throw new InvalidOperationException("Live-SDK Annotation-Farbe weicht vom Planziel ab: "+aid);
            string qRaw=hlSpec.GetAttribute("quads");
            if(!String.IsNullOrWhiteSpace(qRaw)){
                int defPage=0;Int32.TryParse(hlSpec.GetAttribute("page"),System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out defPage);
                var expQuads=CitaviKnowledgePdf.ParseQuads(qRaw,defPage);
                var actQuadsEnum=CitaviReadAndInspect.GetProp(liveAnn,"Quads") as System.Collections.IEnumerable;
                var actList=new List<object>();
                if(actQuadsEnum!=null)foreach(object q in actQuadsEnum)actList.Add(q);
                if(actList.Count!=expQuads.Count)
                    throw new InvalidOperationException("Live-SDK Annotation-Quad-Anzahl weicht vom Planziel ab: "+aid);
                for(int qi=0;qi<expQuads.Count;qi++){
                    var eq=expQuads[qi];var aq=actList[qi];
                    int ap=Convert.ToInt32(CitaviReadAndInspect.GetProp(aq,"PageIndex"),System.Globalization.CultureInfo.InvariantCulture);
                    double ax1=Convert.ToDouble(CitaviReadAndInspect.GetProp(aq,"X1"),System.Globalization.CultureInfo.InvariantCulture);
                    double ay1=Convert.ToDouble(CitaviReadAndInspect.GetProp(aq,"Y1"),System.Globalization.CultureInfo.InvariantCulture);
                    double ax2=Convert.ToDouble(CitaviReadAndInspect.GetProp(aq,"X2"),System.Globalization.CultureInfo.InvariantCulture);
                    double ay2=Convert.ToDouble(CitaviReadAndInspect.GetProp(aq,"Y2"),System.Globalization.CultureInfo.InvariantCulture);
                    if(ap!=eq.Page||Math.Abs(ax1-eq.X1)>0.05||Math.Abs(ay1-eq.Y1)>0.05||Math.Abs(ax2-eq.X2)>0.05||Math.Abs(ay2-eq.Y2)>0.05)
                        throw new InvalidOperationException("Live-SDK Annotation-Quad-Koordinaten weichen vom Planziel ab: "+aid);
                }
            }
        }
    }
    static bool ExportedEnumMatches(string exportedVal,Type enumType,string expectedName){
        if(String.Equals(exportedVal,expectedName,StringComparison.OrdinalIgnoreCase))return true;
        try{
            object parsed=Enum.Parse(enumType,expectedName,true);
            string num=Convert.ToInt64(parsed,System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return String.Equals(exportedVal,num,StringComparison.Ordinal);
        }catch{return false;}
    }
    static void VerifyOrganizeCheckpointDiff(Project p,string op,XmlElement cmd,XmlElement beforeSnapshot,XmlElement afterSnapshot,XmlElement reply,string runtimeRoot,HashSet<string> allowedSections,Action<string,IEnumerable<string>> allowRefFields){
        bool isUndo=op=="undo-organize";
        XmlElement source=isUndo?CitaviMacro.LoadXml(ExpectedSourceJournalPath(runtimeRoot,cmd)).DocumentElement:cmd;
        string effOp=isUndo?source.GetAttribute("operation"):op;
        if(effOp=="reorder-categories"){
            var spec=source["reorderCategories"];
            string parentId=spec.GetAttribute("parentCategoryId");
            string leftKey=String.IsNullOrEmpty(parentId)?Guid.Empty.ToString():parentId;
            string[] targetOrder=SplitCsv(spec.GetAttribute(isUndo?"beforeOrder":"targetOrder"));
            allowedSections.Add("Categories");allowedSections.Add("CategoryCategories");
            var bCats=EntityElements(beforeSnapshot,"Categories","Category","Categories");
            var aCats=EntityElements(afterSnapshot,"Categories","Category","Categories");
            if(bCats.Count!=aCats.Count)throw new InvalidOperationException("Kategorieanzahl bei reorder-categories unerwartet veraendert.");
            var catSortTags=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"};
            foreach(var kv in bCats){
                XmlElement av;
                if(!aCats.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Kategorie verloren: "+kv.Key);
                CompareEntityFields(kv.Value,av,catSortTags,"Category["+kv.Key+"]");
            }
            VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,"CategoryCategories",new Dictionary<string,string[]>(StringComparer.Ordinal){{leftKey,targetOrder}},"CategoryCategories");
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="reorder-organizer"){
            var spec=source["reorderOrganizer"];
            string catId=spec.GetAttribute("categoryId");
            bool targetAuto=String.Equals(spec.GetAttribute(isUndo?"beforeAutoSort":"targetAutoSort"),"true",StringComparison.OrdinalIgnoreCase);
            string[] expectedOrder=targetAuto?null:SplitCsv(spec.GetAttribute(isUndo?"beforeOrder":"targetOrder"));
            allowedSections.Add("KnowledgeItemCategories");allowedSections.Add("Categories");
            var bCats=EntityElements(beforeSnapshot,"Categories","Category","Categories");
            var aCats=EntityElements(afterSnapshot,"Categories","Category","Categories");
            if(bCats.Count!=aCats.Count)throw new InvalidOperationException("Kategorieanzahl bei reorder-organizer unerwartet veraendert.");
            var catAllowed=new HashSet<string>(StringComparer.Ordinal){"KnowledgeItemAutoSort","AutoSort","ModifiedOn","ModifiedBy"};
            foreach(var kv in bCats){
                XmlElement av;if(!aCats.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Kategorie verloren: "+kv.Key);
                if(kv.Key==catId)CompareEntityFields(kv.Value,av,catAllowed,"Category["+kv.Key+"]");
                else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligte Kategorie bei reorder-organizer veraendert: "+kv.Key);
            }
            var roKiIds=new HashSet<string>(SplitCsv(spec.GetAttribute(isUndo?"afterOrder":"expectedOrder")),StringComparer.Ordinal);
            foreach(string id in SplitCsv(spec.GetAttribute(isUndo?"beforeOrder":"targetOrder")))roKiIds.Add(id);
            if(roKiIds.Count>0&&(beforeSnapshot["KnowledgeItems"]!=null||afterSnapshot["KnowledgeItems"]!=null)){
                allowedSections.Add("KnowledgeItems");
                VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,"KnowledgeItems","KnowledgeItem",roKiIds,"KnowledgeItems");
            }
            VerifyOrganizerKnowledgeItemCategories(beforeSnapshot,afterSnapshot,catId,null,expectedOrder,null);
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="add-subheading"){
            if(isUndo)throw new InvalidOperationException("add-subheading unterstuetzt kein undo-organize.");
            if(reply==null)throw new InvalidOperationException("Antwort fuer add-subheading fehlt.");
            string newKiId=reply.GetAttribute("knowledgeItemId");Guid g;
            if(!Guid.TryParseExact(newKiId,"D",out g))throw new InvalidOperationException("Ungueltige knowledgeItemId fuer add-subheading.");
            var spec=source["subheading"];
            string catId=spec.GetAttribute("categoryId");
            string subPos=(spec.GetAttribute("position")??"end").Trim().ToLowerInvariant();
            if(subPos=="")subPos="end";
            string subAfterId=(spec.GetAttribute("afterId")??"").Trim();
            string title=spec["title"]!=null?CitaviMacro.ReadScalar(spec["title"]):spec.GetAttribute("title");
            allowedSections.Add("KnowledgeItems");allowedSections.Add("KnowledgeItemCategories");allowedSections.Add("Categories");
            var addedKis=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"KnowledgeItems","KnowledgeItem",new HashSet<string>(StringComparer.Ordinal){newKiId},null,"KnowledgeItems");
            if(!addedKis.SetEquals(new[]{newKiId}))throw new InvalidOperationException("Subheading fehlt im Nachherstand.");
            var aKis=EntityElements(afterSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            var expSub=aKis[newKiId];
            if(ExportedScalar(expSub,"CoreStatement")!=title)throw new InvalidOperationException("Exportierter Subheading-Titel weicht vom Planziel ab.");
            string subMode=ExportedScalar(expSub,"CoreStatementUpdateType");
            if(subMode!="1"&&subMode!="Manual")throw new InvalidOperationException("Exportierter Subheading-Modus ist nicht Manual.");
            var bCats=EntityElements(beforeSnapshot,"Categories","Category","Categories");
            var aCats=EntityElements(afterSnapshot,"Categories","Category","Categories");
            if(bCats.Count!=aCats.Count)throw new InvalidOperationException("Kategorieanzahl bei add-subheading unerwartet veraendert.");
            var catAllowed=new HashSet<string>(StringComparer.Ordinal){"KnowledgeItemAutoSort","AutoSort","ModifiedOn","ModifiedBy"};
            foreach(var kv in bCats){
                XmlElement av;if(!aCats.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Kategorie verloren: "+kv.Key);
                if(kv.Key==catId)CompareEntityFields(kv.Value,av,catAllowed,"Category["+kv.Key+"]");
                else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligte Kategorie bei add-subheading veraendert: "+kv.Key);
            }
            // P1-2 (10.1-rc5): Derive exact expected order (including afterId!) once from beforeSnapshot + plan; fail closed on incomplete positions!
            string[] expectedSubOrder=null;
            string beforeAutoRaw=bCats.ContainsKey(catId)?ExportedScalar(bCats[catId],"KnowledgeItemAutoSort"):"";
            bool beforeAuto=String.Equals(beforeAutoRaw,"true",StringComparison.OrdinalIgnoreCase)||beforeAutoRaw=="1";
            if(!beforeAuto||subPos=="first"||!String.IsNullOrEmpty(subAfterId)){
                bool bAllPos;
                var bOrdered=ReadStrictOrganizerPositions(beforeSnapshot,catId,out bAllPos);
                if(!bAllPos)throw new InvalidOperationException("Vorher-Snapshot enthaelt unvollstaendige Organizer-Positionsdaten fuer add-subheading in Kategorie "+catId+".");
                expectedSubOrder=CitaviOrganizeStyle.ComputeExpectedSubheadingOrder(bOrdered,newKiId,subPos,subAfterId);
            }
            VerifyOrganizerKnowledgeItemCategories(beforeSnapshot,afterSnapshot,catId,newKiId,expectedSubOrder,null);
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="set-citation-style"){
            var spec=source["citationStyle"];
            string targetStyleId=spec.GetAttribute(isUndo?"beforeStyleId":"targetStyleId");
            allowedSections.Add("ProjectUserSettings");
            // P1-2 & P1-7: Never open ProjectSettings; verify ProjectUserSettings allowing ONLY CitationStyle/CitationStyleId matching targetStyleId!
            var bPus=beforeSnapshot["ProjectUserSettings"];
            var aPus=afterSnapshot["ProjectUserSettings"];
            if(bPus!=null&&aPus!=null){
                var allowedPus=new HashSet<string>(UiOnlyUserSettingsFields,StringComparer.Ordinal){"CitationStyle","CitationStyleId","ModifiedOn","ModifiedBy"};
                CompareEntityFields(bPus,aPus,allowedPus,"ProjectUserSettings");
            }else if((bPus==null)!=(aPus==null)){
                throw new InvalidOperationException("ProjectUserSettings unerwartet hinzugefuegt oder entfernt.");
            }
            if(aPus!=null){
                if(aPus["CitationStyleId"]!=null&&!String.Equals(ExportedScalar(aPus,"CitationStyleId"),targetStyleId,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Exportierte CitationStyleId in ProjectUserSettings weicht vom Planziel ab.");
                if(aPus["CitationStyle"]!=null&&!String.Equals(ExportedScalar(aPus,"CitationStyle"),targetStyleId,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Exportierter CitationStyle in ProjectUserSettings weicht vom Planziel ab.");
            }
            string liveStyle=CitaviReadAndInspect.ActiveCitationStyleId(p);
            if(!String.Equals(liveStyle,targetStyleId,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("SDK-Zitationsstil stimmt nach Apply nicht mit dem Planziel ueberein: "+liveStyle);
            bool exportedStylePresent=aPus!=null&&(aPus["CitationStyle"]!=null||aPus["CitationStyleId"]!=null);
            if(!exportedStylePresent&&reply!=null)reply.SetAttribute("diffVerified","false");
        }else if(effOp=="assign-groups"||effOp=="assign-keywords"||effOp=="assign-categories-batch"){
            string secName=effOp=="assign-groups"?"ReferenceGroups":(effOp=="assign-keywords"?"ReferenceKeywords":"ReferenceCategories");
            string entSec=effOp=="assign-groups"?"Groups":(effOp=="assign-keywords"?"Keywords":"Categories");
            string entTag=effOp=="assign-groups"?"Group":(effOp=="assign-keywords"?"Keyword":"Category");
            allowedSections.Add(secName);allowedSections.Add("References");
            var expectedByRef=new Dictionary<string,string[]>(StringComparer.Ordinal);
            var touchedEntIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(XmlElement a in source.SelectNodes("assignment")){
                string attrName=isUndo?"beforeIds":"targetIds";
                if(!a.HasAttribute(attrName))throw new InvalidOperationException("Pflichtattribut "+attrName+" fehlt in "+op+" beim Diff-Abgleich.");
                string rid=a.GetAttribute("referenceId");
                allowRefFields(rid,null);
                string[] ids=SplitCsv(a.GetAttribute(attrName));
                expectedByRef[rid]=ids;
                foreach(string id in ids)touchedEntIds.Add(id);
                foreach(string id in SplitCsv(a.GetAttribute(isUndo?"afterIds":"expectedIds")))touchedEntIds.Add(id);
            }
            if(touchedEntIds.Count>0&&(beforeSnapshot[entSec]!=null||afterSnapshot[entSec]!=null)){
                allowedSections.Add(entSec);
                VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,entSec,entTag,touchedEntIds,entSec);
            }
            VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,secName,expectedByRef,secName);
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="create-categories"){
            allowedSections.Add("Categories");allowedSections.Add("CategoryCategories");
            var bCats=EntityElements(beforeSnapshot,"Categories","Category","Categories");
            var aCats=EntityElements(afterSnapshot,"Categories","Category","Categories");
            var bEdges=ParseOnetoNByLeft(beforeSnapshot,"CategoryCategories");
            var aEdges=ParseOnetoNByLeft(afterSnapshot,"CategoryCategories");
            string emptyGuid=Guid.Empty.ToString();
            if(!isUndo){
                var newIds=new HashSet<string>(StringComparer.Ordinal);
                var expectedAddByParent=new Dictionary<string,List<string>>(StringComparer.Ordinal);
                if(reply!=null)foreach(XmlElement cr in reply.SelectNodes("created")){
                    string cid=cr.GetAttribute("id");
                    string par=cr.GetAttribute("parentId");
                    if(!String.IsNullOrEmpty(cid)){
                        newIds.Add(cid);
                        string pKey=String.IsNullOrEmpty(par)?emptyGuid:par;
                        List<string> lst;if(!expectedAddByParent.TryGetValue(pKey,out lst)){lst=new List<string>();expectedAddByParent[pKey]=lst;}
                        lst.Add(cid);
                    }
                }
                var added=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"Categories","Category",newIds,new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"},"Categories");
                if(!added.SetEquals(newIds))throw new InvalidOperationException("Exportierte neue Kategorien stimmen nicht mit der Antwort ueberein.");
                var allParents=new HashSet<string>(bEdges.Keys,StringComparer.Ordinal);
                foreach(string k in aEdges.Keys)allParents.Add(k);
                foreach(string k in expectedAddByParent.Keys)allParents.Add(k);
                foreach(string par in allParents){
                    List<string> bList;if(!bEdges.TryGetValue(par,out bList))bList=new List<string>();
                    List<string> aList;if(!aEdges.TryGetValue(par,out aList))aList=new List<string>();
                    var expectedList=new List<string>(bList);
                    List<string> toAdd;if(expectedAddByParent.TryGetValue(par,out toAdd))expectedList.AddRange(toAdd);
                    if(!aList.SequenceEqual(expectedList))
                        throw new InvalidOperationException("Kategorie-Hierarchie oder Geschwisterreihenfolge weicht ab bei create-categories fuer Elternkategorie "+par);
                }
            }else{
                var remIds=new HashSet<string>(StringComparer.Ordinal);
                var expectedRemByParent=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
                foreach(XmlElement cr in source.SelectNodes("created")){
                    string cid=cr.GetAttribute("id");
                    string par=cr.GetAttribute("parentId");
                    if(!String.IsNullOrEmpty(cid)){
                        remIds.Add(cid);
                        string pKey=String.IsNullOrEmpty(par)?emptyGuid:par;
                        HashSet<string> set;if(!expectedRemByParent.TryGetValue(pKey,out set)){set=new HashSet<string>(StringComparer.Ordinal);expectedRemByParent[pKey]=set;}
                        set.Add(cid);
                    }
                }
                foreach(var kv in aCats){
                    if(remIds.Contains(kv.Key))throw new InvalidOperationException("Geloeschte Kategorie noch vorhanden nach undo-organize: "+kv.Key);
                    XmlElement bv;
                    if(!bCats.TryGetValue(kv.Key,out bv))throw new InvalidOperationException("Unerwartete neue Kategorie bei undo-organize: "+kv.Key);
                    CompareEntityFields(bv,kv.Value,new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"},"Category["+kv.Key+"]");
                }
                foreach(var kv in bCats){
                    if(!aCats.ContainsKey(kv.Key)&&!remIds.Contains(kv.Key))throw new InvalidOperationException("Bestehende Kategorie unerwartet entfernt bei undo-organize: "+kv.Key);
                }
                var allParents=new HashSet<string>(bEdges.Keys,StringComparer.Ordinal);
                foreach(string k in aEdges.Keys)allParents.Add(k);
                foreach(string k in expectedRemByParent.Keys)allParents.Add(k);
                foreach(string par in allParents){
                    List<string> bList;if(!bEdges.TryGetValue(par,out bList))bList=new List<string>();
                    List<string> aList;if(!aEdges.TryGetValue(par,out aList))aList=new List<string>();
                    HashSet<string> toRem;
                    if(expectedRemByParent.TryGetValue(par,out toRem)){
                        foreach(string rid in toRem)if(!bList.Contains(rid))throw new InvalidOperationException("Erwartete Kategorie-Kante fehlte vor undo-organize: "+par+";"+rid);
                    }
                    var expectedList=toRem==null?bList:bList.Where(id=>!toRem.Contains(id)).ToList();
                    if(!aList.SequenceEqual(expectedList))
                        throw new InvalidOperationException("Kategorie-Hierarchie oder Geschwisterreihenfolge weicht ab bei undo-organize fuer Elternkategorie "+par);
                }
            }
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="add-reference-link"){
            if(isUndo)throw new InvalidOperationException("add-reference-link unterstuetzt kein undo-organize.");
            if(reply==null)throw new InvalidOperationException("Antwort fuer add-reference-link fehlt.");
            var lNodes=source.SelectNodes("link").Cast<XmlElement>().ToArray();
            var rNodes=reply.SelectNodes("createdLink").Cast<XmlElement>().ToArray();
            if(rNodes.Length!=lNodes.Length)throw new InvalidOperationException("Anzahl neuer Querverweise weicht vom Plan ab.");
            var newIds=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<lNodes.Length;i++){
                Guid g;string lid=rNodes[i].GetAttribute("id");
                if(!Guid.TryParseExact(lid,"D",out g)||!newIds.Add(lid))throw new InvalidOperationException("Ungueltige Querverweis-ID.");
                allowRefFields(lNodes[i].GetAttribute("sourceReferenceId"),null);
                allowRefFields(lNodes[i].GetAttribute("targetReferenceId"),null);
            }
            allowedSections.Add("EntityLinks");allowedSections.Add("References");
            var added=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"EntityLinks","EntityLink",newIds,null,"EntityLinks");
            if(!added.SetEquals(newIds))throw new InvalidOperationException("Exportierte neue EntityLinks stimmen nicht mit der Antwort ueberein.");
            var aLinks=EntityElements(afterSnapshot,"EntityLinks","EntityLink","EntityLinks");
            for(int i=0;i<lNodes.Length;i++){
                var el=aLinks[rNodes[i].GetAttribute("id")];
                if(ExportedScalar(el,"Indication")!=EntityLink.ReferenceLinkIndication||ExportedScalar(el,"SourceID")!=lNodes[i].GetAttribute("sourceReferenceId")||ExportedScalar(el,"TargetID")!=lNodes[i].GetAttribute("targetReferenceId"))
                    throw new InvalidOperationException("Exportierter Querverweis weicht vom Planziel ab.");
            }
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="add-task"){
            if(isUndo)throw new InvalidOperationException("add-task unterstuetzt kein undo-organize.");
            if(reply==null)throw new InvalidOperationException("Antwort fuer add-task fehlt.");
            var tNodes=source.SelectNodes("task").Cast<XmlElement>().ToArray();
            var rNodes=reply.SelectNodes("createdTask").Cast<XmlElement>().ToArray();
            if(rNodes.Length!=tNodes.Length)throw new InvalidOperationException("Anzahl neuer Aufgaben weicht vom Plan ab.");
            var newIds=new HashSet<string>(StringComparer.Ordinal);
            bool anyRef=false;
            for(int i=0;i<tNodes.Length;i++){
                Guid g;string tid=rNodes[i].GetAttribute("id");
                if(!Guid.TryParseExact(tid,"D",out g)||!newIds.Add(tid))throw new InvalidOperationException("Ungueltige Task-ID.");
                string rid=tNodes[i].GetAttribute("referenceId");
                if(!String.IsNullOrEmpty(rid)){allowRefFields(rid,null);anyRef=true;}
            }
            allowedSections.Add("TaskItems");
            if(anyRef)allowedSections.Add("References");
            var added=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"TaskItems","TaskItem",newIds,null,"TaskItems");
            if(!added.SetEquals(newIds))throw new InvalidOperationException("Exportierte neue Aufgaben stimmen nicht mit der Antwort ueberein.");
            var aTasks=EntityElements(afterSnapshot,"TaskItems","TaskItem","TaskItems");
            for(int i=0;i<tNodes.Length;i++){
                var el=aTasks[rNodes[i].GetAttribute("id")];
                if(ExportedScalar(el,"Name")!=tNodes[i].GetAttribute("name").Trim())
                    throw new InvalidOperationException("Exportierter Aufgabenname weicht vom Planziel ab.");
                string due=tNodes[i].GetAttribute("dueDate");
                if(ExportedScalar(el,"DueDate")!=(String.IsNullOrWhiteSpace(due)?"":CitaviOrganizeStyle.ParseStrictDueDate(due).ToString("s",System.Globalization.CultureInfo.InvariantCulture)))
                    throw new InvalidOperationException("Exportierte Faelligkeit der Aufgabe weicht vom Planziel ab.");
                string rid=tNodes[i].GetAttribute("referenceId");
                if(!String.IsNullOrEmpty(rid)&&ExportedScalar(el,"ReferenceID")!=rid)
                    throw new InvalidOperationException("Exportierte ReferenceID der Aufgabe weicht vom Planziel ab.");
                if(tNodes[i]["notes"]!=null&&ExportedScalar(el,"Notes")!=CitaviMacro.ReadScalar(tNodes[i]["notes"]))
                    throw new InvalidOperationException("Exportierte Aufgabennotiz weicht vom Planziel ab.");
            }
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="update-task"){
            allowedSections.Add("TaskItems");
            var bTasks=EntityElements(beforeSnapshot,"TaskItems","TaskItem","TaskItems");
            var aTasks=EntityElements(afterSnapshot,"TaskItems","TaskItem","TaskItems");
            if(bTasks.Count!=aTasks.Count)throw new InvalidOperationException("Anzahl der Aufgaben bei "+op+" unerwartet veraendert.");
            var planned=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
            foreach(XmlElement t in source.SelectNodes("task"))planned[t.GetAttribute("id")]=t;
            var stateProp=typeof(TaskItem).GetProperty("State");
            var impProp=typeof(TaskItem).GetProperty("Importance");
            foreach(var kv in bTasks){
                XmlElement av;if(!aTasks.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Aufgabe verloren: "+kv.Key);
                XmlElement t;
                if(planned.TryGetValue(kv.Key,out t)){
                    // P1-5: Derive allowed tags STRICTLY per planned task row!
                    var itemAllowed=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"};
                    string expName=isUndo?(t.HasAttribute("beforeName")?t.GetAttribute("beforeName"):null):(t.HasAttribute("name")?t.GetAttribute("name"):null);
                    if(expName!=null){itemAllowed.Add("Name");itemAllowed.Add("NameId");}
                    string expState=isUndo?(t.HasAttribute("beforeState")?t.GetAttribute("beforeState"):null):(t.HasAttribute("state")?t.GetAttribute("state"):null);
                    if(expState!=null){itemAllowed.Add("State");itemAllowed.Add("TaskStatus");}
                    string expImp=isUndo?(t.HasAttribute("beforeImportance")?t.GetAttribute("beforeImportance"):null):(t.HasAttribute("importance")?t.GetAttribute("importance"):null);
                    if(expImp!=null){itemAllowed.Add("Importance");}
                    XmlElement expNotesEl=isUndo?t["beforeNotes"]:t["notes"];
                    if(expNotesEl!=null){itemAllowed.Add("Notes");}
                    CompareEntityFields(kv.Value,av,itemAllowed,"TaskItem["+kv.Key+"]");
                    string refId=ExportedScalar(kv.Value,"ReferenceID");
                    if(!String.IsNullOrEmpty(refId)){allowedSections.Add("References");allowRefFields(refId,null);}
                    if(expName!=null&&ExportedScalar(av,"Name")!=expName)throw new InvalidOperationException("Exportierter Aufgabenname weicht vom Planziel ab: "+kv.Key);
                    if(expState!=null&&stateProp!=null&&!ExportedEnumMatches(ExportedScalar(av,"State"),stateProp.PropertyType,expState))
                        throw new InvalidOperationException("Exportierter Aufgabenstatus weicht vom Planziel ab: "+kv.Key);
                    if(expImp!=null&&impProp!=null&&!ExportedEnumMatches(ExportedScalar(av,"Importance"),impProp.PropertyType,expImp))
                        throw new InvalidOperationException("Exportierte Aufgabenprioritaet weicht vom Planziel ab: "+kv.Key);
                    if(expNotesEl!=null&&ExportedScalar(av,"Notes")!=CitaviMacro.ReadScalar(expNotesEl))throw new InvalidOperationException("Exportierte Aufgabennotiz weicht vom Planziel ab: "+kv.Key);
                }else if(CanonicalXml(kv.Value)!=CanonicalXml(av)){
                    throw new InvalidOperationException("Unbeteiligte Aufgabe waehrend "+op+" veraendert: "+kv.Key);
                }
            }
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(effOp=="add-saved-search"){
            if(isUndo)throw new InvalidOperationException("add-saved-search unterstuetzt kein undo-organize.");
            var spec=source["savedSearch"];
            string name=spec.GetAttribute("name").Trim();
            string query=spec["query"]!=null?CitaviMacro.ReadScalar(spec["query"]):spec.GetAttribute("query");
            allowedSections.Add("ProjectSettings");
            var bPs=beforeSnapshot["ProjectSettings"];var aPs=afterSnapshot["ProjectSettings"];
            if(bPs==null||aPs==null)throw new InvalidOperationException("ProjectSettings fehlen im Snapshot.");
            CompareEntityFields(bPs,aPs,new HashSet<string>(StringComparer.Ordinal){"SavedSearches"},"ProjectSettings");
            var bList=bPs["SavedSearches"]==null?new XmlElement[0]:bPs["SavedSearches"].SelectNodes("SavedSearch").Cast<XmlElement>().ToArray();
            var aList=aPs["SavedSearches"]==null?new XmlElement[0]:aPs["SavedSearches"].SelectNodes("SavedSearch").Cast<XmlElement>().ToArray();
            if(aList.Length!=bList.Length+1)throw new InvalidOperationException("SavedSearches enthaelt nach add-saved-search nicht exakt N+1 Eintraege.");
            // P1-6: Exact multiset frequency comparison so missing + duplicated old search is rejected!
            var bCounts=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var be in bList){string k=CanonicalXml(be);bCounts[k]=bCounts.ContainsKey(k)?bCounts[k]+1:1;}
            var addedSs=new List<XmlElement>();
            foreach(var ae in aList){
                string k=CanonicalXml(ae);
                int c;
                if(bCounts.TryGetValue(k,out c)&&c>0){bCounts[k]=c-1;}
                else{addedSs.Add(ae);}
            }
            if(bCounts.Values.Any(v=>v!=0)||addedSs.Count!=1||ExportedScalar(addedSs[0],"Name")!=name||ExportedScalar(addedSs[0],"Query")!=query)
                throw new InvalidOperationException("SavedSearches nach add-saved-search weicht vom Altbestand + genau einer geplanten Suche ab.");
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else throw new InvalidOperationException("Unbekannte Organisationsoperation im Diff-Abgleich: "+effOp);
    }
    static void VerifyPublisherDiff(XmlElement before,XmlElement after,XmlElement plan,bool undo){
        var start=undo?after:before;
        var end=undo?before:after;
        var original=EntityElements(start,"Publishers","Publisher","Publishers");
        var current=EntityElements(end,"Publishers","Publisher","Publishers");
        var added=current.Keys.Except(original.Keys).ToArray();
        foreach(var pair in original){
            if(!current.ContainsKey(pair.Key)||CanonicalXml(pair.Value)!=CanonicalXml(current[pair.Key]))
                throw new InvalidOperationException("Verlag unerwartet verändert: "+pair.Key);
        }
        var rows=plan.SelectNodes("after/state/entry").Cast<XmlElement>().ToArray();
        var names=rows.Where(r=>r.HasAttribute("create")).Select(r=>r.GetAttribute("name")).Distinct().ToArray();
        if(added.Length!=names.Length)throw new InvalidOperationException("Unerwartete Verlagsanlage.");
        var created=new Dictionary<string,string>();
        foreach(string id in added){
            var publisher=current[id];
            VerifyOnlyAllowedChildTags(publisher,ImportAllowedNewPublisherTags,null,null,"Publisher["+id+"]");
            string name=ExportedScalar(publisher,"Name");
            if(!names.Contains(name)||ExportedScalar(publisher,"Protected")!="false")throw new InvalidOperationException("Ungeplanter Verlag.");
            created.Add(name,id);
        }
        var refs=new HashSet<string>(rows.Select(x=>x.GetAttribute("id")));
        VerifyOnetoNByLeft(start,end,"ReferencePublishers",refs,"Verlagswechsel");
        foreach(string side in new[]{"before","after"}){
            var map=ParseOnetoNByLeft(side=="before"?start:end,"ReferencePublishers");
            foreach(XmlElement row in plan.SelectNodes(side+"/state/entry")){
                List<string> linked;
                string actual=map.TryGetValue(row.GetAttribute("id"),out linked)?String.Join(",",linked.ToArray()):"";
                string expected=row.HasAttribute("create")?created[row.GetAttribute("name")]:row.GetAttribute("publisherIds");
                if(actual!=expected)throw new InvalidOperationException("Verlagsliste weicht vom Plan ab: "+row.GetAttribute("id"));
            }
        }
    }
    static void VerifyCatalogueDiff(XmlElement before,XmlElement after,XmlElement plan,XmlElement reply,bool undo) {
        string op=plan.GetAttribute("operation");
        bool sex=op=="set-person-sex",create=op=="create-periodical";
        string section=sex?"Persons":"Periodicals",kind=sex?"Person":"Periodical";
        var old=EntityElements(before,section,kind,section);
        var now=EntityElements(after,section,kind,section);
        string added=create?reply.GetAttribute(undo?"removedPeriodicalId":"createdPeriodicalId"):"";
        var src=plan[undo?"after":"before"]["state"];
        var dst=plan[undo?"before":"after"]["state"];
        if(create){
            Guid parsed;
            var more=undo?old:now;
            var fewer=undo?now:old;
            if(!Guid.TryParseExact(added,"D",out parsed)||!more.ContainsKey(added)||fewer.ContainsKey(added)||more.Count!=fewer.Count+1)
                throw new InvalidOperationException("Zeitschriftenanlage nicht eindeutig bestätigt.");
        }else if(old.Count!=now.Count)throw new InvalidOperationException("Unerwartete Änderung der Stammdatenanzahl.");
        var ids=new HashSet<string>(dst.SelectNodes("entry").Cast<XmlElement>().Select(x=>x.GetAttribute("id")));
        foreach(var item in old){
            if(create&&undo&&item.Key==added)continue;
            if(!now.ContainsKey(item.Key)||(!ids.Contains(item.Key)&&CanonicalXml(item.Value)!=CanonicalXml(now[item.Key])))
                throw new InvalidOperationException("Fremdänderung an "+kind+" "+item.Key);
        }
        foreach(XmlElement entry in (create&&undo?src:dst).SelectNodes("entry")){
            string id=create?added:entry.GetAttribute("id");
            var actual=(create&&undo?old:now)[id];
            var original=create?null:(XmlElement)src.SelectSingleNode("entry[@id='"+id+"']");
            var allowed=new HashSet<string>{"ModifiedOn","ModifiedBy"};
            if(!sex)allowed.UnionWith(new[]{"UniqueFullName","SortFullName"});
            foreach(var field in sex?new[]{"Sex"}:CitaviRelations.PeriodicalFields){
                string tag=field=="Eissn"?"eISSN":field=="Issn"?"ISSN":field;
                string expected=entry.GetAttribute(field);
                string value=ExportedScalar(actual,tag);
                if(field=="Sex"||field=="Pagination"){
                    if(!ExportedEnumMatches(String.IsNullOrEmpty(value)?"Unknown":value,field=="Sex"?typeof(SwissAcademic.Sex):typeof(Pagination),expected))
                        throw new InvalidOperationException("Unerwarteter "+tag+"-Wert für "+id);
                }else if((value??"")!=expected)throw new InvalidOperationException("Unerwarteter Wert für "+tag+" bei "+id);
                if(create||original.GetAttribute(field)!=expected)allowed.Add(tag);
            }
            if(create){
                allowed.UnionWith(new[]{"CreatedBy","CreatedOn","Protected"});
                var names=new HashSet<string>();
                foreach(XmlElement el in actual.SelectNodes("*"))
                    if(!names.Add(el.Name)||!allowed.Contains(el.Name)||el.SelectNodes("*").Count!=0)
                        throw new InvalidOperationException("Unerwartetes Feld an neuer Zeitschrift: "+el.Name);
                if(ExportedScalar(actual,"Protected")!="false")throw new InvalidOperationException("Zeitschrift ist geschützt.");
            }else CompareEntityFields(old[id],now[id],allowed,kind+"["+id+"]");
        }
    }

    internal static string VerifyCheckpointDiff(Project p,XmlElement plan,XmlElement beforeSnapshot,XmlElement afterSnapshot,XmlElement reply,string runtimeRoot,bool allowLegacyEmptyAutoCitationKey=false,string executionSession=null,Action reorderedLinks=null){
        if(beforeSnapshot==null||beforeSnapshot.Name!="CitaviExchangeData"||afterSnapshot==null||afterSnapshot.Name!="CitaviExchangeData")
            throw new InvalidOperationException("Gueltiger Vorher- und Nachher-Snapshot erforderlich.");
        string activeSession=!String.IsNullOrEmpty(executionSession)?executionSession:plan.GetAttribute("originSession");
        CompareRootAttributes(beforeSnapshot,afterSnapshot);
        var cmd=plan["command"];string op=cmd.GetAttribute("operation");
        var allowedSections=new HashSet<string>(StringComparer.Ordinal);
        var allowedRefTags=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        Action<string,IEnumerable<string>> allowRefFields=delegate(string refId,IEnumerable<string> fields){
            HashSet<string> set;
            if(!allowedRefTags.TryGetValue(refId,out set)){set=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"};allowedRefTags[refId]=set;}
            if(fields!=null)foreach(string f in fields)set.Add(f);
        };
        string expectedNewRefId=null;
        var beforeRefs=ReferenceElements(beforeSnapshot);
        var afterRefs=ReferenceElements(afterSnapshot);

        if(op=="apply-batch"||op=="undo"){
            XmlElement source=cmd;
            if(op=="undo")source=CitaviMacro.LoadXml(ExpectedSourceJournalPath(runtimeRoot,cmd)).DocumentElement;
            allowedSections.Add("References");
            var allowedMirrorByRef=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            var changedParents=new HashSet<string>(StringComparer.Ordinal);
            var refsWithExplicitShort=new HashSet<string>(source.SelectNodes("change").Cast<XmlElement>().Where(x=>x.GetAttribute("field")=="ShortTitle").Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);
            foreach(XmlElement ch in source.SelectNodes("change")){
                string rid=ch.GetAttribute("id"),field=ch.GetAttribute("field");
                HashSet<string> set;
                if(!allowedRefTags.TryGetValue(rid,out set)){set=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"};allowedRefTags[rid]=set;}
                XmlElement bRefEl;beforeRefs.TryGetValue(rid,out bRefEl);
                AddEditableFieldXmlTags(set,field,bRefEl);
                XmlElement exported;
                if(!afterRefs.TryGetValue(rid,out exported))throw new InvalidOperationException("Geplanter Titel fehlt im Nachherstand: "+rid);
                VerifyExportedField(exported,bRefEl,ch,op=="undo",reply);
                if(IsInheritedField(field)&&ExportedScalar(bRefEl,field)!=ExportedScalar(exported,field))
                    changedParents.Add(rid);
                if(field=="Title"&&!refsWithExplicitShort.Contains(rid)&&IsAutomaticKeyMode(bRefEl,"ShortTitleUpdateType")){
                    string actualShort=ExportedScalar(exported,"ShortTitle");
                    if(op=="undo"&&ch.GetAttribute("implicitShortTitleRefreshed")=="true"&&ch["beforeShortTitle"]!=null){
                        string expUndoShort=CitaviMacro.ReadScalar(ch["beforeShortTitle"]);
                        if(actualShort!=expUndoShort)throw new InvalidOperationException("Wiederhergestellter Kurztitel (ShortTitle) weicht vom Undo-Journal ab fuer Titel "+rid);
                    }else if(p!=null){
                        var liveRef=p.References.FirstOrDefault(x=>x.Id.ToString()==rid);
                        if(liveRef!=null&&liveRef.ShortTitleUpdateType==UpdateType.Automatic){
                            string expAutoShort=liveRef.BuildAutoShortTitle()??"";
                            if(actualShort!=expAutoShort)throw new InvalidOperationException("Automatischer Kurztitel (ShortTitle) weicht vom Sollwert ab fuer Titel "+rid);
                        }
                    }
                }
                if(field=="OnlineAddress"||field=="Doi"){
                    allowedSections.Add("Locations");
                    HashSet<string> mset;
                    if(!allowedMirrorByRef.TryGetValue(rid,out mset)){mset=new HashSet<string>(StringComparer.Ordinal);allowedMirrorByRef[rid]=mset;}
                    mset.Add(field);
                }
            }
            AllowInheritedChanges(p,beforeSnapshot,afterSnapshot,beforeRefs,afterRefs,changedParents,allowedRefTags);
            if(allowedSections.Contains("Locations"))VerifyLocations(beforeSnapshot,afterSnapshot,allowedMirrorByRef);
        }else if(op=="assign-categories"){
            allowedSections.Add("References");
            allowedSections.Add("ReferenceCategories");
            var plannedCatsByRef=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            foreach(XmlElement asgn in cmd.SelectNodes("assignment")){
                string rid=asgn.GetAttribute("id");
                allowRefFields(rid,null);
                HashSet<string> cset;
                if(!plannedCatsByRef.TryGetValue(rid,out cset)){cset=new HashSet<string>(StringComparer.Ordinal);plannedCatsByRef[rid]=cset;}
                foreach(XmlElement catEl in asgn.SelectNodes("category"))cset.Add(catEl.GetAttribute("id"));
            }
            VerifyAssignCategories(beforeSnapshot,afterSnapshot,plannedCatsByRef);
        }else if(op=="create-category-paths"){
            allowedSections.Add("Categories");
            allowedSections.Add("CategoryCategories");
            var newCatIds=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"Categories","Category",null,new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"},"Categories");
            var aCats=EntityElements(afterSnapshot,"Categories","Category","Categories");
            var bEdges=ParseOnetoNByLeft(beforeSnapshot,"CategoryCategories");
            var aEdges=ParseOnetoNByLeft(afterSnapshot,"CategoryCategories");
            var bPairs=new HashSet<string>(StringComparer.Ordinal);
            foreach(var kv in bEdges)foreach(string cid in kv.Value)bPairs.Add(kv.Key+";"+cid);
            var aPairs=new HashSet<string>(StringComparer.Ordinal);
            var childToParent=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var kv in aEdges)foreach(string cid in kv.Value){
                aPairs.Add(kv.Key+";"+cid);
                if(childToParent.ContainsKey(cid))throw new InvalidOperationException("Mehrdeutige Elternkategorie in CategoryCategories: "+cid);
                childToParent[cid]=kv.Key;
            }
            if(!bPairs.IsSubsetOf(aPairs))throw new InvalidOperationException("Bestehende Kategorie-Hierarchie waehrend create-category-paths veraendert.");
            foreach(var kv in aEdges)foreach(string cid in kv.Value){
                if(!bPairs.Contains(kv.Key+";"+cid)&&!newCatIds.Contains(cid))
                    throw new InvalidOperationException("Ungeplante Umhaengung einer bestehenden Kategorie in CategoryCategories: "+cid);
            }
            // Verify every newly created category and parent-child edge matches the requested <path><segment> tree under RootName!
            string emptyGuid=Guid.Empty.ToString();
            var rootCandidates=aCats.Where(kv=>(!childToParent.ContainsKey(kv.Key)||childToParent[kv.Key]==emptyGuid)&&(kv.Value["Name"]==null?"":kv.Value["Name"].InnerText)==CitaviChapterCategories.RootName).Select(kv=>kv.Key).ToArray();
            if(rootCandidates.Length!=1)throw new InvalidOperationException("Kapitel-Kategorienwurzel fehlt oder ist im Nachherstand mehrdeutig.");
            string rootCatId=rootCandidates[0];
            var allowedNewCats=new HashSet<string>(StringComparer.Ordinal);
            var allowedNewEdges=new HashSet<string>(StringComparer.Ordinal);
            if(newCatIds.Contains(rootCatId)){allowedNewCats.Add(rootCatId);allowedNewEdges.Add(emptyGuid+";"+rootCatId);}
            foreach(XmlElement pathEl in cmd.SelectNodes("path")){
                string cur=rootCatId;
                foreach(XmlElement seg in pathEl.SelectNodes("segment")){
                    string segName=seg.InnerText;
                    List<string> kids;
                    if(!aEdges.TryGetValue(cur,out kids))kids=new List<string>();
                    var matches=kids.Where(cid=>aCats.ContainsKey(cid)&&(aCats[cid]["Name"]==null?"":aCats[cid]["Name"].InnerText)==segName).ToArray();
                    if(matches.Length!=1)throw new InvalidOperationException("Angeforderter Kategoriepfad im Nachherstand unvollstaendig oder mehrdeutig: "+segName);
                    string nextId=matches[0];
                    if(newCatIds.Contains(nextId)){allowedNewCats.Add(nextId);allowedNewEdges.Add(cur+";"+nextId);}
                    cur=nextId;
                }
            }
            if(!newCatIds.SetEquals(allowedNewCats))
                throw new InvalidOperationException("Ungeplante zusaetzliche Kategorie im Nachherstand von create-category-paths gefunden.");
            foreach(string pair in aPairs){
                if(!bPairs.Contains(pair)&&!allowedNewEdges.Contains(pair))
                    throw new InvalidOperationException("Ungeplante Kategorie-Verknuepfung im Nachherstand: "+pair);
            }
            // Cross-check against the native .categories.xml journal when present!
            string nativeCatReqId=cmd.GetAttribute("requestId");
            if(!String.IsNullOrEmpty(runtimeRoot)&&!String.IsNullOrEmpty(nativeCatReqId)){
                string catJournal=Path.Combine(CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root"),activeSession,nativeCatReqId+".categories.xml");
                if(File.Exists(catJournal)){
                    var cj=CitaviMacro.LoadXml(catJournal).DocumentElement;
                    if(cj.Name!="categoryJournal"||cj.GetAttribute("kind")!="create-paths"||cj.GetAttribute("state")!="applied")
                        throw new InvalidOperationException("Kategoriejournal stimmt nicht mit create-category-paths ueberein.");
                    if(cj.HasAttribute("writePlanSha256")&&cj.GetAttribute("writePlanSha256")!=Hash(plan))
                        throw new InvalidOperationException("Kategoriejournal-Planhash weicht ab.");
                    var journalIds=new HashSet<string>(StringComparer.Ordinal);
                    foreach(XmlElement cr in cj.SelectNodes("created")){
                        string cid=cr.GetAttribute("id"),cname=cr.GetAttribute("name"),cpar=cr.GetAttribute("parentId");
                        if(!journalIds.Add(cid)||!aCats.ContainsKey(cid))throw new InvalidOperationException("Kategoriejournal-ID fehlt oder ist doppelt im Nachherstand: "+cid);
                        string actualName=aCats[cid]["Name"]==null?"":aCats[cid]["Name"].InnerText;
                        string actualPar;childToParent.TryGetValue(cid,out actualPar);actualPar=actualPar??"";
                        if(actualPar==emptyGuid)actualPar="";
                        if(actualName!=cname||actualPar!=cpar)throw new InvalidOperationException("Kategoriejournal weicht bei Name oder Eltern-ID vom Nachherstand ab: "+cid);
                    }
                    if(!journalIds.SetEquals(newCatIds))throw new InvalidOperationException("Neu exportierte Kategorien weichen vom Kategoriejournal ab.");
                }
            }
        }else if(op=="rename-categories"){
            allowedSections.Add("Categories");
            var expectedCatNames=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(XmlElement ren in cmd.SelectNodes("rename"))expectedCatNames[ren.GetAttribute("id")]=ren.GetAttribute("newName");
            var bCats=EntityElements(beforeSnapshot,"Categories","Category","Categories");
            var aCats=EntityElements(afterSnapshot,"Categories","Category","Categories");
            if(bCats.Count!=aCats.Count)throw new InvalidOperationException("Kategorieanzahl bei rename-categories unerwartet veraendert.");
            var catAllowedTags=new HashSet<string>(StringComparer.Ordinal){"Name","ModifiedOn","ModifiedBy"};
            foreach(var kv in bCats){
                XmlElement av;
                if(!aCats.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Kategorie bei rename-categories verloren: "+kv.Key);
                string expectedName;
                if(expectedCatNames.TryGetValue(kv.Key,out expectedName)){
                    CompareEntityFields(kv.Value,av,catAllowedTags,"Category["+kv.Key+"]");
                    string actualName=av["Name"]==null?"":av["Name"].InnerText;
                    if(actualName!=expectedName)throw new InvalidOperationException("Exportierter Kategoriename weicht vom Planziel ab fuer ID "+kv.Key);
                }else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligte Kategorie bei rename-categories veraendert: "+kv.Key);
            }
        }else if(op=="create-person"||op=="rename-person"||op=="replace-reference-persons"||op=="merge-persons"||op=="undo-persons"){
            XmlElement pPlan=op=="undo-persons"?CitaviMacro.LoadXml(ExpectedSourceJournalPath(runtimeRoot,cmd)).DocumentElement["personPlan"]:cmd["personPlan"];
            if(pPlan==null)throw new InvalidOperationException("Personenplan fuer Diff-Abgleich fehlt.");
            string pOp=pPlan.GetAttribute("operation");
            XmlElement targetState=(XmlElement)pPlan.SelectSingleNode(op=="undo-persons"?"before/state":"after/state");
            if(targetState==null)throw new InvalidOperationException("Personenplan-Zielzustand fuer Diff-Abgleich fehlt.");
            var affRefs=new HashSet<string>(pPlan.SelectNodes("before/state/references/reference").Cast<XmlElement>().Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);
            var affSeries=new HashSet<string>(pPlan.SelectNodes("before/state/series/series").Cast<XmlElement>().Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);
            allowedSections.Add("References");
            bool deletionOnly=pOp=="merge-persons"&&pPlan.GetAttribute("deleteEmptySource")=="true"&&
                pPlan.SelectSingleNode("before/state").OuterXml==pPlan.SelectSingleNode("after/state").OuterXml;
            foreach(string rid in affRefs){
                if(deletionOnly)continue;
                allowRefFields(rid,null);
                XmlElement bRefEl;if(beforeRefs.TryGetValue(rid,out bRefEl))AllowDerivedKeysIfAutomatic(bRefEl,allowedRefTags[rid]);
            }
            if(pOp=="create-person"){
                allowedSections.Add("Persons");
                bool undo=op=="undo-persons";
                var fewer=EntityElements(undo?afterSnapshot:beforeSnapshot,"Persons","Person","Persons");
                var more=EntityElements(undo?beforeSnapshot:afterSnapshot,"Persons","Person","Persons");
                string id=reply.GetAttribute(undo?"removedPersonId":"createdPersonId");
                Guid parsed;
                if(!Guid.TryParseExact(id,"D",out parsed)||more.Count!=fewer.Count+1||fewer.ContainsKey(id)||!more.ContainsKey(id))
                    throw new InvalidOperationException("Genau eine angelegte Person erwartet.");
                foreach(var pair in fewer){
                    if(!more.ContainsKey(pair.Key)||CanonicalXml(pair.Value)!=CanonicalXml(more[pair.Key]))
                        throw new InvalidOperationException("Unbeteiligte Person veraendert: "+pair.Key);
                }
                var person=more[id];
                var tags=new HashSet<string>(StringComparer.Ordinal);
                foreach(XmlElement field in person.SelectNodes("*")){
                    if(!tags.Add(field.Name)||!new[]{"FirstName","LastName","CreatedOn","ModifiedOn","CreatedBy","ModifiedBy",
                        "Protected","Sex","SortFullName","UniqueFullName","IsOrganization","Abbreviation"}.Contains(field.Name)||
                        field.SelectSingleNode("*")!=null||(field.Name=="Protected"&&field.InnerText!="false")||
                     (field.Name=="IsOrganization"&&field.InnerText!=(pPlan.GetAttribute("IsOrganization")=="true"?"true":"false")))
                        throw new InvalidOperationException("Ungeplantes Feld an neuer Person: "+field.Name);
                }
                foreach(string field in new[]{"LastName","FirstName","Abbreviation"})
                    if((ExportedScalar(person,field)??"")!=pPlan.GetAttribute(field))
                        throw new InvalidOperationException("Personenname weicht vom Plan ab.");
                if(undo){
                    var original=CitaviMacro.LoadXml(ExpectedSourceJournalPath(runtimeRoot,cmd)).DocumentElement;
                    if(original.GetAttribute("createdPersonId")!=id)throw new InvalidOperationException("Falsche Person entfernt.");
                }else{
                    var receipt=CitaviMacro.LoadXml(NativeJournalPathForOp(runtimeRoot,activeSession,op,cmd.GetAttribute("requestId"))).DocumentElement;
                    if(receipt.GetAttribute("requestId")!=cmd.GetAttribute("requestId")||receipt.GetAttribute("writePlanSha256")!=Hash(plan)||
                       receipt.GetAttribute("planSha256")!=CitaviPeople.Hash(pPlan)||CitaviPeople.VerifyCreatedPerson(p,receipt).Id!=parsed)
                        throw new InvalidOperationException("Personenbeleg weicht vom Plan ab.");
                }
            }else if(pOp=="rename-person"){
                allowedSections.Add("Persons");
                string pid=pPlan.GetAttribute("personId");
                var targetPerson=(XmlElement)targetState.SelectSingleNode("persons/person[@id='"+pid+"']");
                if(targetPerson==null)throw new InvalidOperationException("Zielperson im Personenplan fehlt.");
                var bPers=EntityElements(beforeSnapshot,"Persons","Person","Persons");
                var aPers=EntityElements(afterSnapshot,"Persons","Person","Persons");
                if(bPers.Count!=aPers.Count)throw new InvalidOperationException("Personenanzahl bei rename-person unerwartet veraendert.");
                var personAllowed=new HashSet<string>(StringComparer.Ordinal){"FirstName","LastName","SortFullName","UniqueFullName","ModifiedOn","ModifiedBy"};
                if(pPlan.HasAttribute("MiddleName"))personAllowed.Add("MiddleName");
                if(pPlan.HasAttribute("Prefix"))personAllowed.Add("Prefix");
                if(pPlan.HasAttribute("Suffix"))personAllowed.Add("Suffix");
                if(pPlan.HasAttribute("Abbreviation"))personAllowed.Add("Abbreviation");
                foreach(var kv in bPers){
                    XmlElement av;
                    if(!aPers.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Person bei rename-person verloren: "+kv.Key);
                    if(kv.Key==pid){
                        string beforeFirst=kv.Value["FirstName"]==null?"":kv.Value["FirstName"].InnerText;
                        string actualFirst=av["FirstName"]==null?"":av["FirstName"].InnerText;
                        var targetAllowed=new HashSet<string>(personAllowed,StringComparer.Ordinal);
                        if(pPlan.HasAttribute("Sex")||pPlan.HasAttribute("IsOrganization")||actualFirst!=beforeFirst)targetAllowed.Add("Sex");
                        CompareEntityFields(kv.Value,av,targetAllowed,"Person["+kv.Key+"]");
                        string actualLast=av["LastName"]==null?"":av["LastName"].InnerText;
                        string actualMid=av["MiddleName"]==null?"":av["MiddleName"].InnerText;
                        string actualPre=av["Prefix"]==null?"":av["Prefix"].InnerText;
                        string actualSuf=av["Suffix"]==null?"":av["Suffix"].InnerText;
                        string actualAbbr=av["Abbreviation"]==null?"":av["Abbreviation"].InnerText;
                        string actualSex=av["Sex"]==null?"":av["Sex"].InnerText;
                        string normActualSex=String.IsNullOrEmpty(actualSex)?"Unknown":actualSex;
                        bool orgSexOk=true;
                        if(op=="undo-persons"||pPlan.HasAttribute("Sex")){
                            if(targetPerson.HasAttribute("Sex"))orgSexOk=ExportedEnumMatches(normActualSex,typeof(SwissAcademic.Sex),targetPerson.GetAttribute("Sex"));
                        }else if(pPlan.HasAttribute("IsOrganization")){
                            bool wantOrg=targetPerson.GetAttribute("IsOrganization")=="True";
                            bool isNeutral=ExportedEnumMatches(normActualSex,typeof(SwissAcademic.Sex),"Neutral");
                            orgSexOk=wantOrg?isNeutral:!isNeutral;
                        }
                        if(actualFirst!=targetPerson.GetAttribute("FirstName")
                            ||actualLast!=targetPerson.GetAttribute("LastName")
                            ||actualMid!=targetPerson.GetAttribute("MiddleName")
                            ||actualPre!=targetPerson.GetAttribute("Prefix")
                            ||actualSuf!=targetPerson.GetAttribute("Suffix")
                            ||actualAbbr!=targetPerson.GetAttribute("Abbreviation")
                            ||!orgSexOk)
                            throw new InvalidOperationException("Exportierter Personenname weicht vom Personenplan ab fuer ID "+pid);
                    }else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligte Person bei rename-person veraendert: "+kv.Key);
                }
            }else if(pOp=="replace-reference-persons"){
                string targetRef=pPlan.GetAttribute("referenceId"),role=pPlan.GetAttribute("role");
                string joinTable="Reference"+role;
                allowedSections.Add(joinTable);
                var targetRefNode=(XmlElement)targetState.SelectSingleNode("references/reference[@id='"+targetRef+"']");
                if(targetRefNode==null)throw new InvalidOperationException("Zieltitel im Personenplan fehlt.");
                var expectedRoleMap=new Dictionary<string,string[]>(StringComparer.Ordinal);
                expectedRoleMap[targetRef]=SplitCsv(targetRefNode.GetAttribute(role));
                VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,joinTable,expectedRoleMap,joinTable);
            }else if(pOp=="merge-persons"){
                foreach(string role in new[]{"Authors","Editors","Collaborators","Organizations","OthersInvolved","Translators"}){
                    string joinTable="Reference"+role;
                    allowedSections.Add(joinTable);
                    var expectedRoleMap=new Dictionary<string,string[]>(StringComparer.Ordinal);
                    foreach(XmlElement tr in targetState.SelectNodes("references/reference"))expectedRoleMap[tr.GetAttribute("id")]=SplitCsv(tr.GetAttribute(role));
                    VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,joinTable,expectedRoleMap,joinTable);
                }
                if(affSeries.Count>0){
                    allowedSections.Add("SeriesTitleEditors");
                    var expectedSerMap=new Dictionary<string,string[]>(StringComparer.Ordinal);
                    foreach(XmlElement ts in targetState.SelectNodes("series/series"))expectedSerMap[ts.GetAttribute("id")]=SplitCsv(ts.GetAttribute("Editors"));
                    VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,"SeriesTitleEditors",expectedSerMap,"SeriesTitleEditors");
                    allowedSections.Add("SeriesTitles");
                    var bSer=EntityElements(beforeSnapshot,"SeriesTitles","SeriesTitle","SeriesTitles");
                    var aSer=EntityElements(afterSnapshot,"SeriesTitles","SeriesTitle","SeriesTitles");
                    if(bSer.Count!=aSer.Count)throw new InvalidOperationException("Reihenanzahl bei merge-persons unerwartet veraendert.");
                    var serAllowed=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"};
                    foreach(var kv in bSer){
                        XmlElement av;
                        if(!aSer.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Reihe bei merge-persons verloren: "+kv.Key);
                        if(affSeries.Contains(kv.Key))CompareEntityFields(kv.Value,av,serAllowed,"SeriesTitle["+kv.Key+"]");
                        else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligte Reihe bei merge-persons veraendert: "+kv.Key);
                    }
                }
                if(pPlan.GetAttribute("deleteEmptySource")=="true"){
                    string srcId=pPlan.GetAttribute("sourceId");
                    allowedSections.Add("Persons");
                    var bPers=EntityElements(beforeSnapshot,"Persons","Person","Persons");
                    var aPers=EntityElements(afterSnapshot,"Persons","Person","Persons");
                    if(deletionOnly){
                        foreach(string section in new[]{"References","ReferenceAuthors","ReferenceEditors","ReferenceCollaborators","ReferenceOrganizations","ReferenceOthersInvolved","ReferenceTranslators","SeriesTitleEditors","SeriesTitles"})
                            if(CanonicalSection(beforeSnapshot,section)!=CanonicalSection(afterSnapshot,section))
                                throw new InvalidOperationException("Ungeplante Aenderung bei verwaister Quellperson: "+section);
                    }
                    if(op!="undo-persons"){
                        if(!bPers.ContainsKey(srcId)||aPers.Count!=bPers.Count-1||aPers.ContainsKey(srcId))throw new InvalidOperationException("Quellperson wurde bei merge-persons(deleteEmptySource) nicht exakt entfernt: "+srcId);
                        foreach(var kv in aPers){
                            XmlElement bv;if(!bPers.TryGetValue(kv.Key,out bv)||CanonicalXml(bv)!=CanonicalXml(kv.Value))throw new InvalidOperationException("Unbeteiligte Person bei merge-persons veraendert: "+kv.Key);
                        }
                    }else{
                        if(bPers.ContainsKey(srcId)||aPers.Count!=bPers.Count+1||!aPers.ContainsKey(srcId))throw new InvalidOperationException("Geloeschte Quellperson wurde bei undo-persons nicht exakt wiederhergestellt: "+srcId);
                        var targetSrc=(XmlElement)targetState.SelectSingleNode("persons/person[@id='"+srcId+"']");
                        if(targetSrc!=null){
                            var restoredEl=aPers[srcId];
                            foreach(string pf in new[]{"FirstName","LastName","MiddleName","Prefix","Suffix","Title","Abbreviation","Notes","LastNameForSorting"}){
                                if(targetSrc.HasAttribute(pf)&&ExportedScalar(restoredEl,pf)!=targetSrc.GetAttribute(pf))
                                    throw new InvalidOperationException("Wiederhergestellte Person weicht im Feld "+pf+" vom Ursprungszustand ab: "+srcId);
                            }
                        }
                        foreach(var kv in bPers){
                            XmlElement av;if(!aPers.TryGetValue(kv.Key,out av)||CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligte Person bei undo-persons veraendert: "+kv.Key);
                        }
                    }
                }
            }else throw new InvalidOperationException("Unbekannte Personenoperation im Diff-Abgleich: "+pOp);
        }else if(op=="remove-attachment"){
            var att=cmd["attachment"];
            if(att==null)throw new InvalidOperationException("attachment-Element fuer Diff-Abgleich fehlt.");
            string rid=att.GetAttribute("referenceId"),lid=att.GetAttribute("locationId");
            allowedSections.Add("References");
            allowedSections.Add("Locations");
            allowRefFields(rid,null);
            var bLocs=EntityElements(beforeSnapshot,"Locations","Location","Locations");
            var aLocs=EntityElements(afterSnapshot,"Locations","Location","Locations");
            if(!bLocs.ContainsKey(lid)||aLocs.ContainsKey(lid)||aLocs.Count!=bLocs.Count-1)
                throw new InvalidOperationException("Anhang (Location) wurde bei remove-attachment nicht exakt einmal entfernt: "+lid);
            foreach(var kv in aLocs){
                XmlElement bv;
                if(!bLocs.TryGetValue(kv.Key,out bv)||CanonicalXml(bv)!=CanonicalXml(kv.Value))
                    throw new InvalidOperationException("Unbeteiligter Anhang (Location) bei remove-attachment veraendert: "+kv.Key);
            }
        }else if(CitaviRelations.IsCatalogue(op)||op=="merge-periodicals"||op=="set-reference-periodical"||op=="set-reference-series"||op=="set-parent-reference"||op=="convert-commentary"||op=="change-reference-type"||op=="undo-relations"){
            XmlElement rPlan=op=="undo-relations"?CitaviMacro.LoadXml(ExpectedSourceJournalPath(runtimeRoot,cmd)).DocumentElement["relationPlan"]:cmd["relationPlan"];
            if(rPlan==null)throw new InvalidOperationException("Relationsplan fuer Diff-Abgleich fehlt.");
            string rOp=rPlan.GetAttribute("operation");
            XmlElement rTargetState=(XmlElement)rPlan.SelectSingleNode(op=="undo-relations"?"before/state":"after/state");
            if(rTargetState==null)throw new InvalidOperationException("Relationsplan-Zielzustand fuer Diff-Abgleich fehlt.");
            allowedSections.Add("References");
            if(CitaviRelations.IsCatalogue(rOp)){
                if(rOp=="set-publishers"){
                    allowedSections.Add("Publishers");allowedSections.Add("ReferencePublishers");
                    VerifyPublisherDiff(beforeSnapshot,afterSnapshot,rPlan,op=="undo-relations");
                }else{
                    allowedSections.Add(rOp=="set-person-sex"?"Persons":"Periodicals");
                    VerifyCatalogueDiff(beforeSnapshot,afterSnapshot,rPlan,reply,op=="undo-relations");
                }
                foreach(XmlElement row in rPlan.SelectNodes("before/state/references/reference"))allowRefFields(row.GetAttribute("id"),null);
            }else if(rOp=="merge-periodicals"||rOp=="set-reference-periodical"){
                var perTags=new[]{"PeriodicalID"};
                foreach(XmlElement r in rTargetState.SelectNodes("references/reference")){
                    string rid=r.GetAttribute("id");
                    string expectedPerId=r.GetAttribute("periodicalId");
                    allowRefFields(rid,perTags);
                    XmlElement aRefEl;
                    if(!afterRefs.TryGetValue(rid,out aRefEl))throw new InvalidOperationException("Geplanter Titel im Nachherstand verloren: "+rid);
                    string actualPerId=aRefEl["PeriodicalID"]==null?"":(aRefEl["PeriodicalID"].InnerText??"");
                    if(actualPerId!=expectedPerId)throw new InvalidOperationException("Exportierte PeriodicalID weicht vom Relationsplan ab fuer Titel "+rid);
                }
            }else if(rOp=="set-reference-series"){
                var serTags=new[]{"SeriesTitleID"};
                bool createdNew=op!="undo-relations"&&rPlan.HasAttribute("createSeriesTitleName");
                string createdSerId=createdNew&&reply!=null?(reply.GetAttribute("createdSeriesTitleId")??""):"";
                if(createdNew){
                    Guid parsedSid;
                    if(!Guid.TryParseExact(createdSerId,"D",out parsedSid))throw new InvalidOperationException("Antwort fuer set-reference-series fehlt createdSeriesTitleId.");
                    allowedSections.Add("SeriesTitles");
                    VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"SeriesTitles","SeriesTitle",new HashSet<string>(StringComparer.Ordinal){createdSerId},null,"SeriesTitles");
                    var aSers=EntityElements(afterSnapshot,"SeriesTitles","SeriesTitle","SeriesTitles");
                    XmlElement newSerEl;
                    if(!aSers.TryGetValue(createdSerId,out newSerEl)||NormalizeImportName(ExportedScalar(newSerEl,"Name"))!=NormalizeImportName(rPlan.GetAttribute("createSeriesTitleName")))
                        throw new InvalidOperationException("Neu erzeugte Schriftenreihe weicht vom Relationsplan ab.");
                }
                string removedSerId=op=="undo-relations"&&reply!=null?reply.GetAttribute("removedSeriesTitleId"):"";
                if(removedSerId!=""){
                    // Only the series that the reversed step created may disappear, everything else in the section stays identical.
                    if(!rPlan.HasAttribute("createSeriesTitleName")||removedSerId!=((XmlElement)rPlan.ParentNode).GetAttribute("createdSeriesTitleId"))
                        throw new InvalidOperationException("Entfernte Schriftenreihe stammt nicht aus dem Ursprungsjournal: "+removedSerId);
                    allowedSections.Add("SeriesTitles");
                    var removedSers=VerifyAddOnlyEntities(afterSnapshot,beforeSnapshot,"SeriesTitles","SeriesTitle",new HashSet<string>(StringComparer.Ordinal){removedSerId},null,"SeriesTitles");
                    if(!removedSers.Contains(removedSerId))throw new InvalidOperationException("Schriftenreihe ist im Nachherstand noch vorhanden: "+removedSerId);
                }
                foreach(XmlElement r in rTargetState.SelectNodes("references/reference")){
                    string rid=r.GetAttribute("id");
                    string expectedSerId=createdNew?createdSerId:r.GetAttribute("seriesTitleId");
                    allowRefFields(rid,serTags);
                    XmlElement aRefEl;
                    if(!afterRefs.TryGetValue(rid,out aRefEl))throw new InvalidOperationException("Geplanter Titel im Nachherstand verloren: "+rid);
                    string actualSerId=aRefEl["SeriesTitleID"]==null?"":(aRefEl["SeriesTitleID"].InnerText??"");
                    if(actualSerId!=expectedSerId)throw new InvalidOperationException("Exportierte SeriesTitleID weicht vom Relationsplan ab fuer Titel "+rid);
                }
            }else if(rOp=="set-parent-reference"){
                allowedSections.Add("ReferenceReferences");
                string childRefId=rPlan.GetAttribute("referenceId");
                allowRefFields(childRefId,new[]{"ParentReferenceID","DateForSorting"});
                XmlElement bChildEl;if(beforeRefs.TryGetValue(childRefId,out bChildEl))AllowDerivedKeysIfAutomatic(bChildEl,allowedRefTags[childRefId]);
                foreach(XmlElement par in rPlan.SelectNodes("before/state/parents/parent"))allowRefFields(par.GetAttribute("id"),null);
                string expectedParentId=op=="undo-relations"
                    ?((XmlElement)rPlan.SelectSingleNode("before/state/references/reference[@id='"+childRefId+"']")).GetAttribute("parentReferenceId")
                    :rPlan.GetAttribute("parentReferenceId");
                VerifyReferenceReferences(beforeSnapshot,afterSnapshot,childRefId,expectedParentId);
                XmlElement aChildEl;
                if(afterRefs.TryGetValue(childRefId,out aChildEl)&&aChildEl["ParentReferenceID"]!=null){
                    string actualParentTag=aChildEl["ParentReferenceID"].InnerText??"";
                    if(actualParentTag!=expectedParentId)throw new InvalidOperationException("Exportierte ParentReferenceID weicht vom Relationsplan ab fuer Titel "+childRefId);
                }
            }else if(rOp=="convert-commentary"||rOp=="change-reference-type"){
                // When no orphan attachChildIds are present, ReferenceReferences stays OUT of allowedSections
                // so the full canonical section check verifies exact parent-child links, ordering, and attributes unchanged.
                // When orphan attachChildIds change parentReferenceId, VerifyReferenceReferencesMap verifies the exact child->parent map.
                XmlElement rSourceState=(XmlElement)rPlan.SelectSingleNode(op=="undo-relations"?"after/state":"before/state");
                var expectedParentByChild=new Dictionary<string,string>(StringComparer.Ordinal);
                if(rOp=="change-reference-type"){
                    // A loaded ChildReferences collection can stamp the parent on attach or detach.
                    // Only ModifiedOn/ModifiedBy are permitted, including on undo.
                    foreach(string parentId in TypeChangeParentIds(rPlan))allowRefFields(parentId,null);
                    foreach(string role in new[]{"Authors","Editors","Collaborators"}){
                        var roles=new Dictionary<string,string[]>(StringComparer.Ordinal);
                        foreach(XmlElement item in rTargetState.SelectNodes("references/reference")){
                            string id=item.GetAttribute("id");
                            var original=(XmlElement)rSourceState.SelectSingleNode("references/reference[@id='"+id+"']");
                            if(original.GetAttribute(role)!=item.GetAttribute(role))
                                roles[id]=SplitCsv(item.GetAttribute(role));
                        }
                        if(roles.Count>0){
                            allowedSections.Add("Reference"+role);
                            VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,"Reference"+role,roles,"Reference"+role);
                        }
                    }
                }
                var rtTags=new[]{"ReferenceType"};
                foreach(XmlElement r in rTargetState.SelectNodes("references/reference")){
                    string rid=r.GetAttribute("id");
                    string expectedType=r.GetAttribute("referenceType");
                    string expectedParent=r.GetAttribute("parentReferenceId");
                    var sRef=rSourceState==null?null:(XmlElement)rSourceState.SelectSingleNode("references/reference[@id='"+rid+"']");
                    string sourceParent=sRef==null?expectedParent:sRef.GetAttribute("parentReferenceId");
                    allowRefFields(rid,rtTags);
                    if(rOp=="change-reference-type")allowRefFields(rid,new[]{"DateForSorting"});
                    XmlElement bRefEl;beforeRefs.TryGetValue(rid,out bRefEl);
                    if(sourceParent!=expectedParent){
                        expectedParentByChild[rid]=expectedParent;
                        allowRefFields(rid,new[]{"ParentReferenceID","DateForSorting"});
                        if(rOp!="change-reference-type"&&bRefEl!=null)AllowDerivedKeysIfAutomatic(bRefEl,allowedRefTags[rid]);
                    }
                    XmlElement aRefEl;
                    if(!afterRefs.TryGetValue(rid,out aRefEl))throw new InvalidOperationException("Geplanter Titel im Nachherstand verloren: "+rid);
                    if(bRefEl!=null&&IsAutomaticKeyMode(bRefEl,"ShortTitleUpdateType")&&p!=null){
                        string bShort=ExportedScalar(bRefEl,"ShortTitle"),aShort=ExportedScalar(aRefEl,"ShortTitle");
                        if(bShort!=aShort){
                            var liveRef=p.References.FirstOrDefault(x=>x.Id.ToString()==rid);
                            if(liveRef!=null&&String.Equals(aShort,liveRef.BuildAutoShortTitle()??"",StringComparison.Ordinal))allowedRefTags[rid].Add("ShortTitle");
                        }
                    }
                    var rtNodes=aRefEl.SelectNodes("ReferenceType");
                    if(rtNodes.Count!=1||(rtNodes[0].InnerText??"")!=expectedType)throw new InvalidOperationException("Exportierter ReferenceType fehlt, ist mehrdeutig oder weicht vom Kommentar-Umstellungsplan ab fuer Titel "+rid);
                    if(sourceParent!=expectedParent&&aRefEl["ParentReferenceID"]!=null){
                        string actualParentTag=aRefEl["ParentReferenceID"].InnerText??"";
                        if(actualParentTag!=expectedParent)throw new InvalidOperationException("Exportierte ParentReferenceID weicht vom Kommentar-Umstellungsplan ab fuer Titel "+rid);
                    }
                }
                if(expectedParentByChild.Count>0){
                    allowedSections.Add("ReferenceReferences");
                    VerifyReferenceReferencesMap(beforeSnapshot,afterSnapshot,expectedParentByChild);
                }
            }else throw new InvalidOperationException("Unbekannte Relationsoperation im Diff-Abgleich: "+rOp);
        }else if(op=="import-record"){
            var record=cmd["record"];string existingId=record==null?"":record.GetAttribute("existingId");
            string replyRefId=reply==null?"":reply.GetAttribute("referenceId");
            Guid parsedRef;
            if(!Guid.TryParseExact(replyRefId,"D",out parsedRef))throw new InvalidOperationException("Importantwort enthaelt keine gueltige Titel-ID.");
            allowedSections.Add("References");
            allowedSections.Add("Locations");
            XmlElement importReceipt=null;
            if(!String.IsNullOrEmpty(runtimeRoot)){
                string path=Path.Combine(CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root"),activeSession,cmd.GetAttribute("requestId")+".import.xml");
                if(File.Exists(path))importReceipt=CitaviMacro.LoadXml(path).DocumentElement;
            }
            string attachmentId=VerifiedImportAttachment(plan,importReceipt,reply,parsedRef.ToString());
            string attachmentNotes=record==null||record["file"]==null?null:record["file"].GetAttribute("notes");
            var importMirrors=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
            if(String.IsNullOrEmpty(existingId)){
                expectedNewRefId=parsedRef.ToString();
                var newRefSet=new HashSet<string>(StringComparer.Ordinal){expectedNewRefId};
                var createdPersons=new HashSet<string>(StringComparer.Ordinal);
                var createdPublishers=new HashSet<string>(StringComparer.Ordinal);
                var createdPeriodicals=new HashSet<string>(StringComparer.Ordinal);
                var createdSeriesTitles=new HashSet<string>(StringComparer.Ordinal);
                if(importReceipt!=null){
                    if(importReceipt.GetAttribute("state")!="applied"||importReceipt.GetAttribute("newReferenceId")!=expectedNewRefId)
                        throw new InvalidOperationException("Importjournal stimmt nicht mit neuem Titel im Diff-Abgleich ueberein.");
                    foreach(XmlElement co in importReceipt.SelectNodes("createdObject")){
                        string kind=co.GetAttribute("kind"),cid=co.GetAttribute("id");
                        if(kind=="person")createdPersons.Add(cid);
                        else if(kind=="publisher")createdPublishers.Add(cid);
                        else if(kind=="periodical")createdPeriodicals.Add(cid);
                        else if(kind=="seriesTitle")createdSeriesTitles.Add(cid);
                    }
                }
                foreach(string jt in new[]{"ReferenceAuthors","ReferenceEditors","ReferencePublishers"}){
                    allowedSections.Add(jt);
                    VerifyOnetoNByLeft(beforeSnapshot,afterSnapshot,jt,newRefSet,jt);
                }
                if(record!=null&&record["parent"]!=null){
                    string importParentId=record["parent"].GetAttribute("id");
                    allowRefFields(importParentId,null);
                    allowedSections.Add("ReferenceReferences");
                    VerifyReferenceReferences(beforeSnapshot,afterSnapshot,expectedNewRefId,importParentId);
                }
                importMirrors[expectedNewRefId]=new HashSet<string>(record.SelectNodes("field").Cast<XmlElement>()
                    .Select(x=>x.GetAttribute("name")).Where(x=>x=="Doi"||x=="OnlineAddress"),StringComparer.Ordinal);
                if(createdPersons.Count>0){allowedSections.Add("Persons");VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"Persons","Person",createdPersons,null,"Persons");}
                if(createdPublishers.Count>0){allowedSections.Add("Publishers");VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"Publishers","Publisher",createdPublishers,null,"Publishers");}
                if(createdPeriodicals.Count>0){allowedSections.Add("Periodicals");VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"Periodicals","Periodical",createdPeriodicals,null,"Periodicals");}
                if(createdSeriesTitles.Count>0){allowedSections.Add("SeriesTitles");VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"SeriesTitles","SeriesTitle",createdSeriesTitles,null,"SeriesTitles");}
                XmlElement exportedNewRef;
                if(!afterRefs.TryGetValue(expectedNewRefId,out exportedNewRef))
                    throw new InvalidOperationException("Neu erzeugter Importtitel fehlt im Nachherstand: "+expectedNewRefId);
                VerifyImportedReference(p,record,beforeSnapshot,afterSnapshot,exportedNewRef,expectedNewRefId,createdPersons,createdPublishers,createdPeriodicals,allowLegacyEmptyAutoCitationKey,createdSeriesTitles);
            }else{
                if(!String.Equals(parsedRef.ToString(),existingId,StringComparison.Ordinal)||!beforeRefs.ContainsKey(existingId))throw new InvalidOperationException("Importantwort passt nicht zum vorhandenen Zieltitel.");
                allowRefFields(existingId,null);
            }
            VerifyLocations(beforeSnapshot,afterSnapshot,importMirrors,attachmentId,parsedRef.ToString(),attachmentNotes,
                attachmentId==null?".pdf":Path.GetExtension(record["file"].GetAttribute("source")).ToLowerInvariant(),
                attachmentId!=null&&!plan.GetAttribute("projectPath").StartsWith("cloud:",StringComparison.Ordinal)?importReceipt["attachment"].GetAttribute("path"):null);
        }else if(op=="create-knowledge-item"){
            if(reply==null)throw new InvalidOperationException("Antwort fuer create-knowledge-item fehlt im Diff-Abgleich.");
            var itemNodes=cmd.SelectNodes("item").Cast<XmlElement>().ToArray();
            var createdNodes=reply.SelectNodes("created").Cast<XmlElement>().ToArray();
            if(createdNodes.Length!=itemNodes.Length)throw new InvalidOperationException("Anzahl erzeugter Wissenselemente weicht vom Plan ab.");
            var newKiIds=new HashSet<string>(StringComparer.Ordinal);
            var newAnnIds=new HashSet<string>(StringComparer.Ordinal);
            var newLinkIds=new HashSet<string>(StringComparer.Ordinal);
            var plannedCatIds=new HashSet<string>(StringComparer.Ordinal);
            var plannedGrpIds=new HashSet<string>(StringComparer.Ordinal);
            var plannedKwIds=new HashSet<string>(StringComparer.Ordinal);
            var plannedLocIds=new HashSet<string>(StringComparer.Ordinal);
            bool anyCat=false,anyGrp=false,anyKw=false;
            for(int i=0;i<itemNodes.Length;i++){
                string kid=createdNodes[i].GetAttribute("knowledgeItemId");Guid g;
                if(!Guid.TryParseExact(kid,"D",out g)||!newKiIds.Add(kid))throw new InvalidOperationException("Ungueltige oder doppelte neue Wissenselement-ID.");
                string rid=itemNodes[i].GetAttribute("referenceId");
                if(!String.IsNullOrEmpty(rid))allowRefFields(rid,null);
                string[] cids=SplitCsv(itemNodes[i].GetAttribute("categoryIds"));
                if(cids.Length>0){anyCat=true;foreach(string cid in cids)plannedCatIds.Add(cid);}
                string[] gids=SplitCsv(itemNodes[i].GetAttribute("groupIds"));
                if(gids.Length>0){anyGrp=true;foreach(string gid in gids)plannedGrpIds.Add(gid);}
                string[] kids=SplitCsv(itemNodes[i].GetAttribute("keywordIds"));
                if(kids.Length>0){anyKw=true;foreach(string kwid in kids)plannedKwIds.Add(kwid);}
                if(itemNodes[i]["highlight"]!=null){
                    string aid=createdNodes[i].GetAttribute("annotationId"),lid=createdNodes[i].GetAttribute("entityLinkId");
                    if(!Guid.TryParseExact(aid,"D",out g)||!Guid.TryParseExact(lid,"D",out g))throw new InvalidOperationException("Highlight-IDs fehlen in create-knowledge-item-Antwort.");
                    newAnnIds.Add(aid);newLinkIds.Add(lid);
                    string hLocId=itemNodes[i]["highlight"].GetAttribute("locationId");
                    if(!String.IsNullOrEmpty(hLocId))plannedLocIds.Add(hLocId);
                }
            }
            allowedSections.Add("KnowledgeItems");
            if(allowedRefTags.Count>0)allowedSections.Add("References");
            // Sibling quotations on the SAME planned reference may get renumbered in QuotationIndex by Citavi when a new quotation is inserted.
            var bKis=EntityElements(beforeSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            var aKis=EntityElements(afterSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            var qIdxOnly=new HashSet<string>(StringComparer.Ordinal){"QuotationIndex"};
            foreach(var kv in bKis){
                XmlElement av;
                if(!aKis.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Bestehendes Wissenselement bei create-knowledge-item entfernt: "+kv.Key);
                string kiRef=ExportedScalar(kv.Value,"ReferenceID");
                if(!String.IsNullOrEmpty(kiRef)&&allowedRefTags.ContainsKey(kiRef))CompareEntityFields(kv.Value,av,qIdxOnly,"KnowledgeItem["+kv.Key+"]");
                else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligtes Wissenselement bei create-knowledge-item veraendert: "+kv.Key);
            }
            var addedKis=new HashSet<string>(StringComparer.Ordinal);
            foreach(var kv in aKis)if(!bKis.ContainsKey(kv.Key))addedKis.Add(kv.Key);
            if(!addedKis.SetEquals(newKiIds))throw new InvalidOperationException("Exportierte neue Wissenselemente stimmen nicht exakt mit der Antwort ueberein.");
            for(int i=0;i<itemNodes.Length;i++){
                var it=itemNodes[i];var expKi=aKis[createdNodes[i].GetAttribute("knowledgeItemId")];
                if(it["coreStatement"]!=null){
                    string expCs=CitaviMacro.ReadScalar(it["coreStatement"]);
                    if(ExportedScalar(expKi,"CoreStatement")!=expCs)throw new InvalidOperationException("Exportierte CoreStatement weicht vom Planziel ab.");
                    string expMode=ExportedScalar(expKi,"CoreStatementUpdateType");
                    if(expMode!="1"&&expMode!="Manual")throw new InvalidOperationException("Exportierter CoreStatementUpdateType ist nicht Manual.");
                }
                if(it["text"]!=null&&ExportedScalar(expKi,"Text")!=CitaviMacro.ReadScalar(it["text"]))throw new InvalidOperationException("Exportierter Text des Wissenselements weicht vom Planziel ab.");
                string pr=it.GetAttribute("pageRange");
                if(!String.IsNullOrEmpty(pr)){
                    string expPr=(((SwissAcademic.PageRange)pr).ToXml()??"").Replace("\r\n","\n");
                    if(ExportedScalar(expKi,"PageRange").Replace("\r\n","\n")!=expPr)throw new InvalidOperationException("Exportierte PageRange des Wissenselements weicht vom Planziel ab.");
                }
                if(it.GetAttribute("kind")!="thought"&&ExportedScalar(expKi,"ReferenceID")!=it.GetAttribute("referenceId"))
                    throw new InvalidOperationException("Exportierte ReferenceID des Wissenselements weicht vom Planziel ab.");
            }
            if(anyCat){
                allowedSections.Add("Categories");
                VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,"Categories","Category",plannedCatIds,"Categories");
                allowedSections.Add("KnowledgeItemCategories");
                var bKic=ParseOnetoNByLeft(beforeSnapshot,"KnowledgeItemCategories");
                var aKic=ParseOnetoNByLeft(afterSnapshot,"KnowledgeItemCategories");
                foreach(var kv in bKic){List<string> av;if(!aKic.TryGetValue(kv.Key,out av)||!kv.Value.SequenceEqual(av))throw new InvalidOperationException("Unbeteiligte KnowledgeItemCategories veraendert fuer "+kv.Key);}
                var expCatByKi=new Dictionary<string,string[]>(StringComparer.Ordinal);
                for(int i=0;i<itemNodes.Length;i++)expCatByKi[createdNodes[i].GetAttribute("knowledgeItemId")]=SplitCsv(itemNodes[i].GetAttribute("categoryIds"));
                foreach(var kv in aKic){if(!bKic.ContainsKey(kv.Key)&&!expCatByKi.ContainsKey(kv.Key))throw new InvalidOperationException("Ungeplanter neuer KnowledgeItemCategories-Eintrag: "+kv.Key);}
                foreach(var kv in expCatByKi){
                    List<string> av;if(!aKic.TryGetValue(kv.Key,out av))av=new List<string>();
                    var actualCatIds=av.Select(v=>{int c=v.IndexOf(':');return c>0?v.Substring(0,c):v;}).ToArray();
                    if(actualCatIds.Length!=kv.Value.Length||!new HashSet<string>(actualCatIds,StringComparer.Ordinal).SetEquals(kv.Value))
                        throw new InvalidOperationException("Exportierte KnowledgeItemCategories weichen vom Planziel ab fuer "+kv.Key);
                }
            }
            if(anyGrp){
                allowedSections.Add("Groups");
                VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,"Groups","Group",plannedGrpIds,"Groups");
                allowedSections.Add("KnowledgeItemGroups");
                var expGrpByKi=new Dictionary<string,string[]>(StringComparer.Ordinal);
                for(int i=0;i<itemNodes.Length;i++)expGrpByKi[createdNodes[i].GetAttribute("knowledgeItemId")]=SplitCsv(itemNodes[i].GetAttribute("groupIds"));
                VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,"KnowledgeItemGroups",expGrpByKi,"KnowledgeItemGroups");
            }
            if(anyKw){
                allowedSections.Add("Keywords");
                VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,"Keywords","Keyword",plannedKwIds,"Keywords");
                allowedSections.Add("KnowledgeItemKeywords");
                var expKwByKi=new Dictionary<string,string[]>(StringComparer.Ordinal);
                for(int i=0;i<itemNodes.Length;i++)expKwByKi[createdNodes[i].GetAttribute("knowledgeItemId")]=SplitCsv(itemNodes[i].GetAttribute("keywordIds"));
                VerifyOnetoNExactByLeft(beforeSnapshot,afterSnapshot,"KnowledgeItemKeywords",expKwByKi,"KnowledgeItemKeywords");
            }
            if(newAnnIds.Count>0){
                if(plannedLocIds.Count>0){
                    allowedSections.Add("Locations");
                    VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,"Locations","Location",plannedLocIds,"Locations");
                }
                bool annExported=false,linkExported=false;
                if(beforeSnapshot["Annotations"]!=null||afterSnapshot["Annotations"]!=null){
                    allowedSections.Add("Annotations");
                    var addedAnns=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"Annotations","Annotation",newAnnIds,null,"Annotations");
                    if(addedAnns.Count>0){
                        if(!addedAnns.SetEquals(newAnnIds))throw new InvalidOperationException("Exportierte neue Annotations stimmen nicht exakt mit der Antwort ueberein.");
                        annExported=true;
                    }
                }
                if(beforeSnapshot["EntityLinks"]!=null||afterSnapshot["EntityLinks"]!=null){
                    allowedSections.Add("EntityLinks");
                    var addedLinks=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"EntityLinks","EntityLink",newLinkIds,null,"EntityLinks");
                    if(addedLinks.Count>0){
                        if(!addedLinks.SetEquals(newLinkIds))throw new InvalidOperationException("Exportierte neue PdfKnowledgeItem-Links stimmen nicht exakt mit der Antwort ueberein.");
                        linkExported=true;
                    }
                }
                if(p!=null){
                    for(int i=0;i<itemNodes.Length;i++){
                        var hlSpec=itemNodes[i]["highlight"];
                        if(hlSpec==null)continue;
                        string kid=createdNodes[i].GetAttribute("knowledgeItemId");
                        string aid=createdNodes[i].GetAttribute("annotationId"),lid=createdNodes[i].GetAttribute("entityLinkId");
                        VerifyLiveHighlight(p,lid,aid,kid,hlSpec.GetAttribute("locationId"),hlSpec);
                    }
                }
                if((!annExported||!linkExported)&&reply!=null)reply.SetAttribute("highlightDiffVerified","false");
            }
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(op=="update-knowledge-item"||op=="undo-knowledge"){
            XmlElement source=op=="undo-knowledge"?CitaviMacro.LoadXml(ExpectedSourceJournalPath(runtimeRoot,cmd)).DocumentElement:cmd;
            bool isUndo=op=="undo-knowledge";
            allowedSections.Add("KnowledgeItems");
            var bKis=EntityElements(beforeSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            var aKis=EntityElements(afterSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            if(bKis.Count!=aKis.Count)throw new InvalidOperationException("Anzahl der Wissenselemente bei "+op+" unerwartet veraendert.");
            var planned=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
            var touchedKiRefs=new HashSet<string>(StringComparer.Ordinal);
            foreach(XmlElement u in source.SelectNodes("update")){
                string kid=u.GetAttribute("id");
                planned[kid]=u;
                XmlElement bk;if(bKis.TryGetValue(kid,out bk)){string r=ExportedScalar(bk,"ReferenceID");if(!String.IsNullOrEmpty(r))touchedKiRefs.Add(r);}
            }
            var kiSiblingAllowed=new HashSet<string>(StringComparer.Ordinal){"QuotationIndex"};
            foreach(var kv in bKis){
                XmlElement av;
                if(!aKis.TryGetValue(kv.Key,out av))throw new InvalidOperationException("Wissenselement verloren: "+kv.Key);
                XmlElement u;
                if(planned.TryGetValue(kv.Key,out u)){
                    // P1-5: Derive allowed tags STRICTLY per planned update row!
                    var itemAllowed=new HashSet<string>(StringComparer.Ordinal){"ModifiedOn","ModifiedBy"};
                    XmlElement targetTextEl=isUndo?u["beforeText"]:u["text"];
                    XmlElement targetCsEl=isUndo?u["beforeCoreStatement"]:u["coreStatement"];
                    XmlElement targetPrEl=isUndo?u["beforePageRange"]:u["pageRange"];
                    if(targetTextEl!=null){
                        itemAllowed.Add("Text");itemAllowed.Add("TextComplexity");itemAllowed.Add("TextSourceTextFormat");
                        string beforeMode=ExportedScalar(kv.Value,"CoreStatementUpdateType");
                        if(beforeMode!="1"&&beforeMode!="Manual"){itemAllowed.Add("CoreStatement");itemAllowed.Add("SortFullName");}
                    }
                    if(targetCsEl!=null){itemAllowed.Add("CoreStatement");itemAllowed.Add("CoreStatementUpdateType");itemAllowed.Add("SortFullName");}
                    if(targetPrEl!=null){itemAllowed.Add("PageRange");itemAllowed.Add("PageRangeNumber");itemAllowed.Add("PageRangeNumeralSystem");itemAllowed.Add("QuotationIndex");}
                    CompareEntityFields(kv.Value,av,itemAllowed,"KnowledgeItem["+kv.Key+"]");
                    string refId=ExportedScalar(kv.Value,"ReferenceID");
                    if(!String.IsNullOrEmpty(refId)){allowedSections.Add("References");allowRefFields(refId,null);}
                    if(targetTextEl!=null&&ExportedScalar(av,"Text")!=CitaviMacro.ReadScalar(targetTextEl))
                        throw new InvalidOperationException("Exportierter Text nach "+op+" weicht vom Ziel ab: "+kv.Key);
                    if(targetCsEl!=null){
                        if(ExportedScalar(av,"CoreStatement")!=CitaviMacro.ReadScalar(targetCsEl))
                            throw new InvalidOperationException("Exportierte CoreStatement nach "+op+" weicht vom Ziel ab: "+kv.Key);
                        string expMode=isUndo?u.GetAttribute("beforeCoreStatementUpdateType"):"Manual";
                        string actMode=ExportedScalar(av,"CoreStatementUpdateType");
                        bool modeOk=expMode=="Manual"?(actMode=="1"||actMode=="Manual"):(actMode=="0"||actMode=="Automatic"||av["CoreStatementUpdateType"]==null);
                        if(!modeOk)throw new InvalidOperationException("Exportierter CoreStatementUpdateType nach "+op+" weicht ab: "+kv.Key);
                    }
                    if(targetPrEl!=null){
                        string expPr=PlannedPageRange(kv.Value,CitaviMacro.ReadScalar(targetPrEl));
                        if(ExportedScalar(av,"PageRange").Replace("\r\n","\n")!=expPr)
                            throw new InvalidOperationException("Exportierte PageRange nach "+op+" weicht vom Ziel ab: "+kv.Key);
                    }
                }else{
                    string sibRef=ExportedScalar(kv.Value,"ReferenceID");
                    if(!String.IsNullOrEmpty(sibRef)&&touchedKiRefs.Contains(sibRef))CompareEntityFields(kv.Value,av,kiSiblingAllowed,"KnowledgeItem["+kv.Key+"]");
                    else if(CanonicalXml(kv.Value)!=CanonicalXml(av))throw new InvalidOperationException("Unbeteiligtes Wissenselement waehrend "+op+" veraendert: "+kv.Key);
                }
            }
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(op=="add-pdf-highlight"){
            if(reply==null)throw new InvalidOperationException("Antwort fuer add-pdf-highlight fehlt.");
            var hNodes=cmd.SelectNodes("highlight").Cast<XmlElement>().ToArray();
            var rNodes=reply.SelectNodes("highlight").Cast<XmlElement>().ToArray();
            if(rNodes.Length!=hNodes.Length)throw new InvalidOperationException("Anzahl erzeugter PDF-Markierungen weicht vom Plan ab.");
            var newAnnIds=new HashSet<string>(StringComparer.Ordinal);
            var newLinkIds=new HashSet<string>(StringComparer.Ordinal);
            var hlKiIds=new HashSet<string>(StringComparer.Ordinal);
            var hlLocIds=new HashSet<string>(StringComparer.Ordinal);
            var bKisHl=EntityElements(beforeSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            var bLocsHl=EntityElements(beforeSnapshot,"Locations","Location","Locations");
            for(int i=0;i<hNodes.Length;i++){
                string kid=hNodes[i].GetAttribute("knowledgeItemId"),lid=hNodes[i].GetAttribute("locationId");
                if(!String.IsNullOrEmpty(kid)){
                    hlKiIds.Add(kid);
                    XmlElement bk;if(bKisHl.TryGetValue(kid,out bk)){string rid=ExportedScalar(bk,"ReferenceID");if(!String.IsNullOrEmpty(rid)){allowedSections.Add("References");allowRefFields(rid,null);}}
                }
                if(!String.IsNullOrEmpty(lid)){
                    hlLocIds.Add(lid);
                    XmlElement bl;if(bLocsHl.TryGetValue(lid,out bl)){string rid=ExportedScalar(bl,"ReferenceID");if(!String.IsNullOrEmpty(rid)){allowedSections.Add("References");allowRefFields(rid,null);}}
                }
            }
            if(hlKiIds.Count>0){allowedSections.Add("KnowledgeItems");VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,"KnowledgeItems","KnowledgeItem",hlKiIds,"KnowledgeItems");}
            if(hlLocIds.Count>0){allowedSections.Add("Locations");VerifyModifiedMetaOnlyEntities(beforeSnapshot,afterSnapshot,"Locations","Location",hlLocIds,"Locations");}
            foreach(var rn in rNodes){
                Guid g;string aid=rn.GetAttribute("annotationId"),lid=rn.GetAttribute("entityLinkId");
                if(!Guid.TryParseExact(aid,"D",out g)||!Guid.TryParseExact(lid,"D",out g))throw new InvalidOperationException("Ungueltige Highlight-IDs in Antwort.");
                newAnnIds.Add(aid);newLinkIds.Add(lid);
            }
            bool annExported=false,linkExported=false;
            if(beforeSnapshot["Annotations"]!=null||afterSnapshot["Annotations"]!=null){
                allowedSections.Add("Annotations");
                var addedAnns=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"Annotations","Annotation",newAnnIds,null,"Annotations");
                if(addedAnns.Count>0){
                    if(!addedAnns.SetEquals(newAnnIds))throw new InvalidOperationException("Exportierte neue Annotations stimmen nicht mit der Antwort ueberein.");
                    annExported=true;
                }
            }
            if(beforeSnapshot["EntityLinks"]!=null||afterSnapshot["EntityLinks"]!=null){
                allowedSections.Add("EntityLinks");
                var addedLinks=VerifyAddOnlyEntities(beforeSnapshot,afterSnapshot,"EntityLinks","EntityLink",newLinkIds,null,"EntityLinks");
                if(addedLinks.Count>0){
                    if(!addedLinks.SetEquals(newLinkIds))throw new InvalidOperationException("Exportierte neue PdfKnowledgeItem-Links stimmen nicht mit der Antwort ueberein.");
                    linkExported=true;
                }
            }
            if(p!=null){
                for(int i=0;i<rNodes.Length;i++){
                    string lid=rNodes[i].GetAttribute("entityLinkId"),aid=rNodes[i].GetAttribute("annotationId");
                    VerifyLiveHighlight(p,lid,aid,hNodes[i].GetAttribute("knowledgeItemId"),hNodes[i].GetAttribute("locationId"),hNodes[i]);
                }
            }
            if((!annExported||!linkExported)&&reply!=null)reply.SetAttribute("diffVerified","false");
            VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);
        }else if(op=="reorder-categories"||op=="reorder-organizer"||op=="add-subheading"||op=="set-citation-style"||op=="assign-groups"||op=="assign-keywords"||op=="assign-categories-batch"||op=="create-categories"||op=="add-reference-link"||op=="add-task"||op=="update-task"||op=="add-saved-search"||op=="undo-organize"){
            VerifyOrganizeCheckpointDiff(p,op,cmd,beforeSnapshot,afterSnapshot,reply,runtimeRoot,allowedSections,allowRefFields);
        }else if(op=="composite-plan"||op=="undo-composite"){
            if(reply==null)throw new InvalidOperationException("Antwort fuer "+op+" fehlt.");
            var stepNodes=reply.SelectNodes("step").Cast<XmlElement>().ToArray();
            if(stepNodes.Length<1)throw new InvalidOperationException("Keine ausgefuehrten Schritte in "+op+"-Antwort.");
            string prevAfterHash=CloudWriteSafety.SnapshotHash(beforeSnapshot);
            var createdIds=new List<string>();
            var removedIds=new List<string>();
            foreach(var st in stepNodes){
                if(st.GetAttribute("state")!="applied"||st.GetAttribute("stepDiffVerified")!="true")
                    throw new InvalidOperationException("Composite-Schritt nicht verifiziert: "+st.GetAttribute("index"));
                if(st.GetAttribute("beforeSnapshotHash")!=prevAfterHash)
                    throw new InvalidOperationException("Composite-Snapshot-Kette unterbrochen vor Schritt "+st.GetAttribute("index"));
                prevAfterHash=st.GetAttribute("afterSnapshotHash");
                string cid=st.GetAttribute("createdReferenceId");
                if(!String.IsNullOrEmpty(cid))createdIds.Add(cid);
                string rid=st.GetAttribute("removedReferenceId");
                if(!String.IsNullOrEmpty(rid))removedIds.Add(rid);
            }
            if(prevAfterHash!=CloudWriteSafety.SnapshotHash(afterSnapshot))
                throw new InvalidOperationException("Composite-Endstand weicht vom letzten verifizierten Schritt ab.");
            if(op=="composite-plan"){
                var expectedIds=new HashSet<string>(beforeRefs.Keys,StringComparer.Ordinal);
                foreach(string cid in createdIds){if(!expectedIds.Add(cid))throw new InvalidOperationException("Doppelte oder bereits vorhandene Import-ID in composite-plan: "+cid);}
                if(!expectedIds.SetEquals(afterRefs.Keys))throw new InvalidOperationException("Titelmenge nach composite-plan weicht vom Plan ab.");
                return String.Join(",",createdIds.ToArray());
            }else{
                var expectedIds=new HashSet<string>(beforeRefs.Keys,StringComparer.Ordinal);
                foreach(string rid in removedIds){if(!expectedIds.Remove(rid))throw new InvalidOperationException("Entfernte Import-ID fehlte im Vorherstand bei undo-composite: "+rid);}
                if(!expectedIds.SetEquals(afterRefs.Keys))throw new InvalidOperationException("Titelmenge nach undo-composite weicht vom Plan ab.");
                return "";
            }
        }else throw new InvalidOperationException("Unbekannte Planoperation im Diff-Abgleich: "+op);

        // P1-7: Fail-closed over ALL top-level sections under <CitaviExchangeData>, INCLUDING ProjectUserSettings!
        var allSections=new HashSet<string>(StringComparer.Ordinal);
        foreach(XmlElement sec in beforeSnapshot.SelectNodes("*"))allSections.Add(sec.Name);
        foreach(XmlElement sec in afterSnapshot.SelectNodes("*"))allSections.Add(sec.Name);
        foreach(string sec in allSections){
            if(allowedSections.Contains(sec))continue;
            if(sec=="ProjectUserSettings"){VerifyUserSettingsUnchanged(beforeSnapshot,afterSnapshot,op);continue;}
            if(CanonicalSection(beforeSnapshot,sec)!=CanonicalSection(afterSnapshot,sec))
                throw new InvalidOperationException("Ungeplante Aenderung in Sektion "+sec+" waehrend "+op+".");
            if(reorderedLinks!=null&&beforeSnapshot[sec]!=null&&afterSnapshot[sec]!=null&&beforeSnapshot[sec]["OnetoN"]!=null&&
               !beforeSnapshot[sec].SelectNodes("OnetoN").Cast<XmlElement>().Select(x=>x.InnerText)
               .SequenceEqual(afterSnapshot[sec].SelectNodes("OnetoN").Cast<XmlElement>().Select(x=>x.InnerText)))
                reorderedLinks();
        }

        // Strict Reference ID and per-field verification.
        var unexpectedReferences=new List<string>();
        foreach(var kv in beforeRefs){
            XmlElement afterRef;
            if(!afterRefs.TryGetValue(kv.Key,out afterRef))throw new InvalidOperationException("Unerwarteter Verlust eines Titels im Nachherstand: "+kv.Key);
            HashSet<string> allowedTags;
            if(allowedRefTags.TryGetValue(kv.Key,out allowedTags)){
                try{CompareEntityFields(kv.Value,afterRef,allowedTags,"Reference["+kv.Key+"]");}
                catch(InvalidOperationException mismatch){unexpectedReferences.Add(kv.Key+" ("+mismatch.Message+")");}
            }else{
                if(CanonicalXml(kv.Value)!=CanonicalXml(afterRef))unexpectedReferences.Add("Unbeteiligter Titel wurde waehrend Apply veraendert: "+kv.Key);
            }
        }
        if(unexpectedReferences.Count>0)throw new InvalidOperationException(String.Join(" | ",unexpectedReferences));
        foreach(var kv in afterRefs){
            if(!beforeRefs.ContainsKey(kv.Key)){
                if(expectedNewRefId==null||kv.Key!=expectedNewRefId)throw new InvalidOperationException("Unerwarteter neuer Titel im Nachherstand: "+kv.Key);
            }
        }
        if(expectedNewRefId!=null){
            if(beforeRefs.ContainsKey(expectedNewRefId)||!afterRefs.ContainsKey(expectedNewRefId)||afterRefs.Count!=beforeRefs.Count+1)
                throw new InvalidOperationException("Import-Nachherstand enthaelt nicht exakt N+1 Titel mit dem neu erzeugten Titel.");
        }else{
            if(afterRefs.Count!=beforeRefs.Count)throw new InvalidOperationException("Titelanzahl hat sich bei Nicht-Neuanlage unerwartet geaendert.");
        }
        return expectedNewRefId??"";
    }
    // Older runtimes could complete a plan without checking its field values or uploaded location.
    static void VerifyLegacySaveCheckpoint(Project p,XmlElement attempt,string runtimeRoot,XmlElement current){
        var plan=attempt["writePlan"];
        var command=plan["command"];
        string operation=command.GetAttribute("operation");
        string diffVersion=attempt.GetAttribute("checkpointDiffVersion");
        // P1-8: Only diffVersion=="10" (RC3+) is current; legacy RC1/RC2 diffVersion=="9" MUST be re-verified!
        if(diffVersion=="10")return;
        bool is101Op=new[]{"create-knowledge-item","update-knowledge-item","add-pdf-highlight","undo-knowledge","reorder-categories","reorder-organizer","add-subheading","set-citation-style","assign-groups","assign-keywords","add-reference-link","add-task","update-task","add-saved-search","undo-organize"}.Contains(operation);
        if(is101Op||operation=="convert-commentary"||operation=="change-reference-type"||operation=="undo-relations"){
            // Legacy RC1/RC2 (diffVersion=9) or RC21/RC22 pending plans MUST be re-verified under strict RC3 VerifyCheckpointDiff.
        }else if(diffVersion=="9"||diffVersion=="8"||((diffVersion=="2"||diffVersion=="3"||diffVersion=="4"||diffVersion=="5"||diffVersion=="6"||diffVersion=="7")&&operation!="import-record")||(operation!="apply-batch"&&operation!="undo"&&operation!="import-record"))return;
        string session=plan.GetAttribute("originSession"),requestId=command.GetAttribute("requestId");
        if(String.IsNullOrEmpty(runtimeRoot)||attempt.GetAttribute("nativeRequestId")!=requestId)
            throw new InvalidOperationException("Ursprungsbeleg zum aelteren Checkpoint fehlt.");
        string path=Path.Combine(CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root"),session,requestId);
        var claimed=CitaviMacro.LoadXml(path+".claimed.xml").DocumentElement;
        var reply=CitaviMacro.LoadXml(path+".response.xml").DocumentElement;
        string attemptId=claimed.GetAttribute("attemptId");
        Guid parsed;
        if(claimed.Name!="command"||claimed.GetAttribute("writePlanSha256")!=attempt.GetAttribute("planSha256")||
           claimed.GetAttribute("requestId")!=requestId||claimed.GetAttribute("operation")!=operation||claimed.GetAttribute("session")!=session||
           claimed.GetAttribute("projectKey")!=plan.GetAttribute("projectKey")||claimed.GetAttribute("projectPath")!=plan.GetAttribute("projectPath")||
           !Guid.TryParseExact(attemptId,"N",out parsed))
            throw new InvalidOperationException("Unterauftrag gehoert nicht zum aelteren Checkpoint.");
        CitaviMacro.VerifyChildReplyIdentity(reply,requestId,attemptId,session,plan.GetAttribute("projectKey"),plan.GetAttribute("projectPath"));
        if(reply.GetAttribute("ok")!="true"||(CloudUpload(plan.GetAttribute("projectPath"),command)&&reply.GetAttribute("sdkUploadSaveCount")!="1"))
            throw new InvalidOperationException("Unterauftrag des aelteren Checkpoints ist nicht bestaetigt.");
        using(SourceJournalLease(plan,runtimeRoot)){
            string planVer=plan.GetAttribute("version");
            bool allowLegacyEmptyKey=planVer=="10.0-rc5"||planVer=="10.0-rc6"||planVer=="10.0-rc7"||planVer=="10.0-rc8"||planVer=="10.0-rc9"||planVer=="10.0-rc10";
            string createdId=VerifyCheckpointDiff(p,plan,SnapshotNode(plan),current,reply,runtimeRoot,allowLegacyEmptyKey);
            if(createdId!=attempt.GetAttribute("createdReferenceId"))throw new InvalidOperationException("Importziel des aelteren Checkpoints stimmt nicht.");
        }
    }
    static void VerifySaveReferenceIds(XmlElement plan,XmlElement attemptRoot,XmlElement currentSnapshot,string runtimeRoot){
        var preIds=ReferenceIds(SnapshotNode(plan));
        var curIds=ReferenceIds(currentSnapshot);
        var cmd=plan["command"];string op=cmd.GetAttribute("operation");
        if(op=="import-record"){
            var record=cmd["record"];string existingId=record==null?"":record.GetAttribute("existingId");
            if(String.IsNullOrEmpty(existingId)){
                string createdRefId=attemptRoot.GetAttribute("createdReferenceId");Guid parsed;
                if(!Guid.TryParseExact(createdRefId,"D",out parsed)||preIds.Contains(createdRefId)||curIds.Count!=preIds.Count+1||!preIds.IsSubsetOf(curIds)||!curIds.Contains(createdRefId))
                    throw new InvalidOperationException("Import-Speicherstand entspricht nicht exakt preCount+1 mit dem neu erzeugten Titel.");
                string nativeReqId=attemptRoot.GetAttribute("nativeRequestId");
                string recordedJFile=attemptRoot.GetAttribute("nativeJournalFile");
                if(!String.IsNullOrEmpty(runtimeRoot)&&!String.IsNullOrEmpty(nativeReqId)){
                    string importJournal=!String.IsNullOrEmpty(recordedJFile)&&File.Exists(recordedJFile)
                        ?recordedJFile
                        :Path.Combine(CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root"),plan.GetAttribute("originSession"),nativeReqId+".import.xml");
                    if(File.Exists(importJournal)){
                        var ij=CitaviMacro.LoadXml(importJournal).DocumentElement;
                        if(ij.GetAttribute("state")!="applied"||ij.GetAttribute("newReferenceId")!=createdRefId)
                            throw new InvalidOperationException("Importjournal stimmt nicht mit der gespeicherten Import-Titel-ID ueberein.");
                    }
                }
            }else{
                if(!preIds.Contains(existingId)||curIds.Count!=preIds.Count||!curIds.SetEquals(preIds))
                    throw new InvalidOperationException("Speicherstand fuer vorhandenen Import-Titel hat abweichende Titel-IDs.");
            }
        }else if(op=="composite-plan"){
            var created=new HashSet<string>(SplitCsv(attemptRoot.GetAttribute("createdReferenceId")),StringComparer.Ordinal);
            var expected=new HashSet<string>(preIds,StringComparer.Ordinal);
            foreach(string cid in created){Guid parsed;if(!Guid.TryParseExact(cid,"D",out parsed)||!expected.Add(cid))throw new InvalidOperationException("Ungueltige oder doppelte createdReferenceId bei composite-plan.");}
            if(!curIds.SetEquals(expected))throw new InvalidOperationException("Speicherstand fuer composite-plan hat abweichende Titel-IDs.");
        }else if(op=="undo-composite"){
            var srcJournal=CitaviMacro.LoadXml(ExpectedSourceJournalPath(runtimeRoot,cmd)).DocumentElement;
            var removed=new HashSet<string>(SplitCsv(srcJournal.GetAttribute("createdReferenceIds")),StringComparer.Ordinal);
            var expected=new HashSet<string>(preIds,StringComparer.Ordinal);
            foreach(string rid in removed){if(!expected.Remove(rid))throw new InvalidOperationException("Entfernte Composite-Import-ID fehlte vor undo-composite: "+rid);}
            if(!curIds.SetEquals(expected))throw new InvalidOperationException("Speicherstand fuer undo-composite hat abweichende Titel-IDs.");
        }else{
            if(curIds.Count!=preIds.Count||!curIds.SetEquals(preIds))
                throw new InvalidOperationException("Speicherstand hat gegenueber Pre-Apply unerwartet veraenderte Titel-IDs.");
        }
    }
    static XmlDocument Comparison(Project p,string path,string id,XmlDocument snapshot){var d=Doc("<comparisonPlan/>");d.DocumentElement.SetAttribute("id",id);d.DocumentElement.SetAttribute("projectKey",p.Key);d.DocumentElement.SetAttribute("projectPath",path);d.DocumentElement.AppendChild(CopyElement(d,snapshot.DocumentElement));return d;}
    static string NativeJournalPathForOp(string runtimeRoot,string sessionToken,string op,string nativeReqId){
        if(String.IsNullOrEmpty(runtimeRoot)||String.IsNullOrEmpty(sessionToken)||String.IsNullOrEmpty(nativeReqId))return "";
        string suffix="";
        if(op=="create-knowledge-item"||op=="update-knowledge-item"||op=="add-pdf-highlight"||op=="undo-knowledge")suffix=".knowledge.xml";
        else if(op=="reorder-categories"||op=="reorder-organizer"||op=="add-subheading"||op=="set-citation-style"||op=="assign-groups"||op=="assign-keywords"||op=="assign-categories-batch"||op=="create-categories"||op=="add-reference-link"||op=="add-task"||op=="update-task"||op=="add-saved-search"||op=="undo-organize")suffix=".organize.xml";
        else if(op=="composite-plan"||op=="undo-composite")suffix=".composite.xml";
        else if(op=="import-record")suffix=".import.xml";
        else if(op=="remove-attachment")suffix=".attachment.xml";
        else if(op=="apply-batch"||op=="undo")suffix=".journal.xml";
        else if(op=="create-person"||op=="rename-person"||op=="replace-reference-persons"||op=="merge-persons"||op=="undo-persons")suffix=".persons.xml";
        else if(CitaviRelations.IsCatalogue(op)||op=="merge-periodicals"||op=="set-reference-periodical"||op=="set-reference-series"||op=="set-parent-reference"||op=="convert-commentary"||op=="change-reference-type"||op=="undo-relations")suffix=".relations.xml";
        if(String.IsNullOrEmpty(suffix))return "";
        string full=Path.Combine(CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root"),sessionToken,nativeReqId+suffix);
        return File.Exists(full)?full:"";
    }
    static string CanonicalWithoutModifiedMeta(XmlElement snap){
        if(snap==null)return "";
        var copy=Doc(snap.OuterXml);
        var toRemove=new List<XmlNode>();
        foreach(XmlNode n in copy.SelectNodes("//*[local-name()='ModifiedOn' or local-name()='ModifiedBy']"))toRemove.Add(n);
        foreach(var n in toRemove)if(n.ParentNode!=null)n.ParentNode.RemoveChild(n);
        return CloudWriteSafety.SnapshotHash(copy.DocumentElement);
    }
    // P0-2 (10.1-rc6) & P1/P2 (10.1-rc7): Verify untrusted disk journal against trusted in-memory planCmd + beforeSnapshot + nativeReply BEFORE ANY compensating write!
    // Every pre-mutation journal contradiction throws CompensationJournalMismatchException so Apply reports distinct postDiffCompensation="compensation-rejected-journal-mismatch".
    static void VerifyJournalMatchesPlanForCompensation(XmlElement journal,XmlElement planCmd,XmlElement beforeSnapshot,XmlElement nativeReply,Project p){
        if(journal==null||planCmd==null||beforeSnapshot==null)
            throw new CompensationJournalMismatchException("Kompensationspruefung abgebrochen: Journal, Plan oder Vorher-Snapshot fehlt.");
        string op=planCmd.GetAttribute("operation");
        if(journal.GetAttribute("operation")!=op||journal.GetAttribute("requestId")!=planCmd.GetAttribute("requestId")||
           journal.GetAttribute("projectKey")!=(p.Key??"")||journal.GetAttribute("state")!="applied")
            throw new CompensationJournalMismatchException("Kompensationsjournal widerspricht Planoperation, Request-ID, Projekt-Key oder Zustand.");
        if(op=="update-knowledge-item"){
            if(journal.Name!="knowledgeJournal")throw new CompensationJournalMismatchException("Ungueltiger Journaltyp fuer Wissens-Kompensation.");
            var jUpdates=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
            foreach(XmlElement ju in journal.SelectNodes("update")){
                string id=ju.GetAttribute("id");
                if(String.IsNullOrEmpty(id)||jUpdates.ContainsKey(id))throw new CompensationJournalMismatchException("Ungueltige oder doppelte ID im Wissens-Kompensationsjournal.");
                jUpdates[id]=ju;
            }
            var pUpdates=planCmd.SelectNodes("update").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("id"),StringComparer.Ordinal);
            if(jUpdates.Count!=pUpdates.Count||!new HashSet<string>(jUpdates.Keys,StringComparer.Ordinal).SetEquals(pUpdates.Keys))
                throw new CompensationJournalMismatchException("Ziel-IDs im Wissens-Kompensationsjournal weichen vom gespeicherten Plan ab.");
            var snapKis=EntityElements(beforeSnapshot,"KnowledgeItems","KnowledgeItem","KnowledgeItems");
            foreach(var kv in pUpdates){
                var pu=kv.Value;var ju=jUpdates[kv.Key];
                XmlElement origKi;
                if(!snapKis.TryGetValue(kv.Key,out origKi))
                    throw new CompensationJournalMismatchException("Wissenselement fuer Kompensation fehlt im Vorher-Snapshot: "+kv.Key);
                if((pu["text"]!=null)!=(ju["afterText"]!=null||ju["beforeText"]!=null))
                    throw new CompensationJournalMismatchException("Text-Feldmenge im Wissens-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                if(pu["text"]!=null){
                    if(ju["afterText"]==null||ju["beforeText"]==null||
                       CitaviMacro.ReadScalar(ju["afterText"])!=CitaviMacro.ReadScalar(pu["text"])||
                       CitaviMacro.ReadScalar(ju["beforeText"])!=CitaviMacro.ReadScalar(pu["expectedText"])||
                       CitaviMacro.ReadScalar(ju["beforeText"])!=ExportedScalar(origKi,"Text"))
                        throw new CompensationJournalMismatchException("Text-Vor-/Nachwert im Wissens-Kompensationsjournal weicht von Plan/Snapshot ab: "+kv.Key);
                }
                if((pu["coreStatement"]!=null)!=(ju["afterCoreStatement"]!=null||ju["beforeCoreStatement"]!=null))
                    throw new CompensationJournalMismatchException("CoreStatement-Feldmenge im Wissens-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                if(pu["coreStatement"]!=null){
                    if(ju["afterCoreStatement"]==null||ju["beforeCoreStatement"]==null||
                       CitaviMacro.ReadScalar(ju["afterCoreStatement"])!=CitaviMacro.ReadScalar(pu["coreStatement"])||
                       CitaviMacro.ReadScalar(ju["beforeCoreStatement"])!=CitaviMacro.ReadScalar(pu["expectedCoreStatement"])||
                       CitaviMacro.ReadScalar(ju["beforeCoreStatement"])!=ExportedScalar(origKi,"CoreStatement"))
                        throw new CompensationJournalMismatchException("CoreStatement-Vor-/Nachwert im Wissens-Kompensationsjournal weicht von Plan/Snapshot ab: "+kv.Key);
                    string snapModeRaw=ExportedScalar(origKi,"CoreStatementUpdateType");
                    string snapMode=(snapModeRaw=="1"||String.Equals(snapModeRaw,"Manual",StringComparison.OrdinalIgnoreCase))?"Manual":"Automatic";
                    if(ju.GetAttribute("beforeCoreStatementUpdateType")!=snapMode||ju.GetAttribute("afterCoreStatementUpdateType")!="Manual")
                        throw new CompensationJournalMismatchException("CoreStatementUpdateType im Wissens-Kompensationsjournal weicht von Plan/Snapshot ab: "+kv.Key);
                }
                if((pu["pageRange"]!=null)!=(ju["afterPageRange"]!=null||ju["beforePageRange"]!=null))
                    throw new CompensationJournalMismatchException("PageRange-Feldmenge im Wissens-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                if(pu["pageRange"]!=null){
                    if(ju["afterPageRange"]==null||ju["beforePageRange"]==null||
                       CitaviMacro.ReadScalar(ju["afterPageRange"])!=CitaviMacro.ReadScalar(pu["pageRange"])||
                       CitaviMacro.ReadScalar(ju["beforePageRange"])!=CitaviMacro.ReadScalar(pu["expectedPageRange"]))
                        throw new CompensationJournalMismatchException("PageRange im Wissens-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                    string expPr=PlannedPageRange(origKi,CitaviMacro.ReadScalar(ju["beforePageRange"]));
                    if(ExportedScalar(origKi,"PageRange").Replace("\r\n","\n")!=expPr)
                        throw new CompensationJournalMismatchException("PageRange-Vorwert im Wissens-Kompensationsjournal weicht vom Snapshot ab: "+kv.Key);
                }
            }
            return;
        }
        if(journal.Name!="organizeJournal")throw new CompensationJournalMismatchException("Ungueltiger Journaltyp fuer Organisations-Kompensation.");
        if(op=="update-task"){
            var jTasks=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
            foreach(XmlElement jt in journal.SelectNodes("task")){
                string id=jt.GetAttribute("id");
                if(String.IsNullOrEmpty(id)||jTasks.ContainsKey(id))throw new CompensationJournalMismatchException("Ungueltige oder doppelte ID im Aufgaben-Kompensationsjournal.");
                jTasks[id]=jt;
            }
            var pTasks=planCmd.SelectNodes("task").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("id"),StringComparer.Ordinal);
            if(jTasks.Count!=pTasks.Count||!new HashSet<string>(jTasks.Keys,StringComparer.Ordinal).SetEquals(pTasks.Keys))
                throw new CompensationJournalMismatchException("Ziel-IDs im Aufgaben-Kompensationsjournal weichen vom gespeicherten Plan ab.");
            var snapTasks=EntityElements(beforeSnapshot,"TaskItems","TaskItem","TaskItems");
            var stateProp=typeof(TaskItem).GetProperty("State");
            var impProp=typeof(TaskItem).GetProperty("Importance");
            foreach(var kv in pTasks){
                var pe=kv.Value;var je=jTasks[kv.Key];
                XmlElement origTask;
                if(!snapTasks.TryGetValue(kv.Key,out origTask))
                    throw new CompensationJournalMismatchException("Aufgabe fuer Kompensation fehlt im Vorher-Snapshot: "+kv.Key);
                if(pe.HasAttribute("name")!=(je.HasAttribute("beforeName")||je.HasAttribute("afterName")))
                    throw new CompensationJournalMismatchException("Name-Feldmenge im Aufgaben-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                if(pe.HasAttribute("name")&&(je.GetAttribute("beforeName")!=pe.GetAttribute("expectedName")||je.GetAttribute("afterName")!=pe.GetAttribute("name")||je.GetAttribute("beforeName")!=ExportedScalar(origTask,"Name")))
                    throw new CompensationJournalMismatchException("Aufgabenname im Kompensationsjournal weicht von Plan/Snapshot ab: "+kv.Key);
                if(pe.HasAttribute("state")!=(je.HasAttribute("beforeState")||je.HasAttribute("afterState")))
                    throw new CompensationJournalMismatchException("State-Feldmenge im Aufgaben-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                if(pe.HasAttribute("state")){
                    if(!String.Equals(je.GetAttribute("beforeState"),pe.GetAttribute("expectedState"),StringComparison.OrdinalIgnoreCase)||
                       !String.Equals(je.GetAttribute("afterState"),pe.GetAttribute("state"),StringComparison.OrdinalIgnoreCase))
                        throw new CompensationJournalMismatchException("Aufgabenstatus im Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                    if(stateProp!=null&&!ExportedEnumMatches(ExportedScalar(origTask,"State","TaskStatus"),stateProp.PropertyType,je.GetAttribute("beforeState")))
                        throw new CompensationJournalMismatchException("Aufgabenstatus-Vorwert im Kompensationsjournal weicht vom Snapshot ab: "+kv.Key);
                }
                if(pe.HasAttribute("importance")!=(je.HasAttribute("beforeImportance")||je.HasAttribute("afterImportance")))
                    throw new CompensationJournalMismatchException("Importance-Feldmenge im Aufgaben-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                if(pe.HasAttribute("importance")){
                    if(!String.Equals(je.GetAttribute("beforeImportance"),pe.GetAttribute("expectedImportance"),StringComparison.OrdinalIgnoreCase)||
                       !String.Equals(je.GetAttribute("afterImportance"),pe.GetAttribute("importance"),StringComparison.OrdinalIgnoreCase))
                        throw new CompensationJournalMismatchException("Aufgabenprioritaet im Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                    if(impProp!=null&&!ExportedEnumMatches(ExportedScalar(origTask,"Importance"),impProp.PropertyType,je.GetAttribute("beforeImportance")))
                        throw new CompensationJournalMismatchException("Aufgabenprioritaet-Vorwert im Kompensationsjournal weicht vom Snapshot ab: "+kv.Key);
                }
                if((pe["notes"]!=null)!=(je["beforeNotes"]!=null||je["afterNotes"]!=null))
                    throw new CompensationJournalMismatchException("Notes-Feldmenge im Aufgaben-Kompensationsjournal weicht vom Plan ab: "+kv.Key);
                if(pe["notes"]!=null){
                    if(je["beforeNotes"]==null||je["afterNotes"]==null||
                       CitaviMacro.ReadScalar(je["beforeNotes"])!=CitaviMacro.ReadScalar(pe["expectedNotes"])||
                       CitaviMacro.ReadScalar(je["afterNotes"])!=CitaviMacro.ReadScalar(pe["notes"])||
                       CitaviMacro.ReadScalar(je["beforeNotes"])!=ExportedScalar(origTask,"Notes"))
                        throw new CompensationJournalMismatchException("Aufgabennotiz im Kompensationsjournal weicht von Plan/Snapshot ab: "+kv.Key);
                }
            }
        }else if(op=="assign-groups"||op=="assign-keywords"){
            var jRows=new Dictionary<string,XmlElement>(StringComparer.Ordinal);
            foreach(XmlElement jr in journal.SelectNodes("assignment")){
                string rid=jr.GetAttribute("referenceId");
                if(String.IsNullOrEmpty(rid)||jRows.ContainsKey(rid))throw new CompensationJournalMismatchException("Ungueltige oder doppelte referenceId im Tag-Kompensationsjournal.");
                jRows[rid]=jr;
            }
            var pRows=planCmd.SelectNodes("assignment").Cast<XmlElement>().ToDictionary(x=>x.GetAttribute("referenceId"),StringComparer.Ordinal);
            if(jRows.Count!=pRows.Count||!new HashSet<string>(jRows.Keys,StringComparer.Ordinal).SetEquals(pRows.Keys))
                throw new CompensationJournalMismatchException("referenceIds im Tag-Kompensationsjournal weichen vom Plan ab.");
            var snapLinks=ParseOnetoNByLeft(beforeSnapshot,op=="assign-groups"?"ReferenceGroups":"ReferenceKeywords");
            foreach(var kv in pRows){
                var pe=kv.Value;var je=jRows[kv.Key];
                string[] jBefore=SplitCsv(je.GetAttribute("beforeIds")),jAfter=SplitCsv(je.GetAttribute("afterIds"));
                if(!jBefore.SequenceEqual(SplitCsv(pe.GetAttribute("expectedIds")))||!jAfter.SequenceEqual(SplitCsv(pe.GetAttribute("targetIds"))))
                    throw new CompensationJournalMismatchException("Tag-IDs im Kompensationsjournal weichen vom Plan ab fuer Titel "+kv.Key);
                List<string> snapVal;
                var snapSet=snapLinks.TryGetValue(kv.Key,out snapVal)?new HashSet<string>(snapVal,StringComparer.Ordinal):new HashSet<string>(StringComparer.Ordinal);
                if(!snapSet.SetEquals(jBefore))
                    throw new CompensationJournalMismatchException("Tag-Vorwerte im Kompensationsjournal weichen vom Vorher-Snapshot ab fuer Titel "+kv.Key);
            }
        }else if(op=="reorder-categories"){
            var jr=journal["reorderCategories"];var pr=planCmd["reorderCategories"];
            if(jr==null||pr==null||jr.GetAttribute("parentCategoryId")!=pr.GetAttribute("parentCategoryId")||
               !SplitCsv(jr.GetAttribute("beforeOrder")).SequenceEqual(SplitCsv(pr.GetAttribute("expectedOrder")))||
               !SplitCsv(jr.GetAttribute("afterOrder")).SequenceEqual(SplitCsv(pr.GetAttribute("targetOrder"))))
                throw new CompensationJournalMismatchException("Kategorie-Reihenfolge im Kompensationsjournal weicht vom Plan ab.");
        }else if(op=="reorder-organizer"){
            var jr=journal["reorderOrganizer"];var pr=planCmd["reorderOrganizer"];
            if(jr==null||pr==null||jr.GetAttribute("categoryId")!=pr.GetAttribute("categoryId")||
               jr.GetAttribute("beforeAutoSort")!=pr.GetAttribute("expectedAutoSort")||
               jr.GetAttribute("afterAutoSort")!=pr.GetAttribute("targetAutoSort"))
                throw new CompensationJournalMismatchException("Organizer-Metadaten im Kompensationsjournal weichen vom Plan ab.");
            string roCatId=pr.GetAttribute("categoryId");
            string[] jBefore=SplitCsv(jr.GetAttribute("beforeOrder"));
            string[] pExpected=SplitCsv(pr.GetAttribute("expectedOrder"));
            if(!jBefore.SequenceEqual(pExpected))
                throw new CompensationJournalMismatchException("Organizer-Vorherreihenfolge im Kompensationsjournal weicht vom Plan ab.");
            // P1 (10.1-rc7): Derive beforeOrder directly from beforeSnapshot and bind afterOrder to trusted nativeReply.actualOrder!
            bool bAllPos;
            string[] snapBeforeOrder=ReadStrictOrganizerPositions(beforeSnapshot,roCatId,out bAllPos);
            bool bAuto=String.Equals(pr.GetAttribute("expectedAutoSort"),"true",StringComparison.OrdinalIgnoreCase);
            if(bAllPos&&!jBefore.SequenceEqual(snapBeforeOrder))
                throw new CompensationJournalMismatchException("Organizer-Vorherreihenfolge im Kompensationsjournal weicht vom vertrauenswuerdigen Vorher-Snapshot ab.");
            if(!bAuto&&!bAllPos)
                throw new CompensationJournalMismatchException("Vorher-Snapshot enthaelt unvollstaendige Organizer-Positionsdaten fuer Kompensation.");
            if(nativeReply==null||!nativeReply.HasAttribute("actualOrder"))
                throw new CompensationJournalMismatchException("Vertrauenswuerdige nativeReply.actualOrder fuer Organizer-Kompensation fehlt.");
            string[] trustedActual=SplitCsv(nativeReply.GetAttribute("actualOrder"));
            string[] jAfter=SplitCsv(jr.GetAttribute("afterOrder"));
            if(!jAfter.SequenceEqual(trustedActual))
                throw new CompensationJournalMismatchException("Organizer-Nachherreihenfolge (afterOrder) im Kompensationsjournal widerspricht nativer actualOrder.");
            if(!String.Equals(pr.GetAttribute("targetAutoSort"),"true",StringComparison.OrdinalIgnoreCase)&&!jAfter.SequenceEqual(SplitCsv(pr.GetAttribute("targetOrder"))))
                throw new CompensationJournalMismatchException("Organizer-Nachherreihenfolge (afterOrder) im Kompensationsjournal weicht von targetOrder ab.");
        }else if(op=="set-citation-style"){
            var js=journal["citationStyle"];var ps=planCmd["citationStyle"];
            if(js==null||ps==null||js.GetAttribute("beforeStyleId")!=ps.GetAttribute("expectedStyleId")||js.GetAttribute("afterStyleId")!=ps.GetAttribute("targetStyleId"))
                throw new CompensationJournalMismatchException("Zitationsstil im Kompensationsjournal weicht vom Plan ab.");
        }
    }
    static async System.Threading.Tasks.Task<string> TryCompensateAfterDiffFailureAsync(Project p,string op,string nativeJournalPath,string sessionDir,string projectPath,XmlElement beforeSnapshot,XmlElement planCmd,XmlElement nativeReply,Func<XmlDocument> snapshot,Action guard){
        if(String.IsNullOrEmpty(nativeJournalPath)||!File.Exists(nativeJournalPath)||String.IsNullOrEmpty(sessionDir))return "not-available";
        // P1-1 (10.1-rc5): NEVER run compensating writes if live project binding or write permission was revoked!
        if(guard==null)return "compensation-blocked-by-guard";
        try{guard();}catch{return "compensation-blocked-by-guard";}
        try{
            string compReqId=Guid.NewGuid().ToString("N");
            var compCmd=Doc("<command/>").DocumentElement;
            compCmd.SetAttribute("requestId",compReqId);
            compCmd.SetAttribute("projectPath",projectPath);
            var compRes=Doc("<result/>").DocumentElement;
            if(op=="add-subheading"){
                // P0-3 (10.1-rc5), P1 (10.1-rc7) & P1 (10.1-rc8): Derive beforeOrder from trusted beforeSnapshot and beforeAutoSort/afterAutoSort/actualOrder
                // from trusted in-memory nativeReply/snapshot (NEVER trust disk journal for target ID, beforeOrder or beforeAutoSort!).
                string expectedKiId=nativeReply==null?"":nativeReply.GetAttribute("knowledgeItemId");
                string expectedCatId=(planCmd==null||planCmd["subheading"]==null)?"":planCmd["subheading"].GetAttribute("categoryId");
                if(nativeReply==null||!nativeReply.HasAttribute("beforeAutoSort")||!nativeReply.HasAttribute("afterAutoSort")||!nativeReply.HasAttribute("actualOrder"))
                    throw new CompensationJournalMismatchException("Vertrauenswuerdige nativeReply-Metadaten (beforeAutoSort/afterAutoSort/actualOrder) fuer Subheading-Kompensation fehlen.");
                string nativeAutoRaw=nativeReply.GetAttribute("beforeAutoSort");
                string nativeAfterAutoRaw=nativeReply.GetAttribute("afterAutoSort");
                if((nativeAutoRaw!="true"&&nativeAutoRaw!="false")||(nativeAfterAutoRaw!="true"&&nativeAfterAutoRaw!="false"))
                    throw new CompensationJournalMismatchException("Ungueltiges beforeAutoSort/afterAutoSort in nativeReply: "+nativeAutoRaw+"/"+nativeAfterAutoRaw);
                bool trustedBeforeAuto=nativeAutoRaw=="true";
                bool trustedAfterAuto=nativeAfterAutoRaw=="true";
                var snapCats=EntityElements(beforeSnapshot,"Categories","Category","Categories");
                string snapAutoRaw=snapCats.ContainsKey(expectedCatId)?ExportedScalar(snapCats[expectedCatId],"KnowledgeItemAutoSort"):"";
                if(!String.IsNullOrEmpty(snapAutoRaw)){
                    bool snapAuto=String.Equals(snapAutoRaw,"true",StringComparison.OrdinalIgnoreCase)||snapAutoRaw=="1";
                    if(snapAuto!=trustedBeforeAuto)
                        throw new CompensationJournalMismatchException("beforeAutoSort in nativeReply widerspricht Vorher-Snapshot.");
                }
                bool bAllPos;
                string[] trustedBeforeOrder=ReadStrictOrganizerPositions(beforeSnapshot,expectedCatId,out bAllPos);
                if(!trustedBeforeAuto&&!bAllPos)
                    throw new CompensationJournalMismatchException("Vorher-Snapshot enthaelt unvollstaendige Organizer-Positionsdaten fuer Subheading-Kompensation.");
                string[] trustedActualOrder=SplitCsv(nativeReply.GetAttribute("actualOrder"));
                CitaviOrganizeStyle.CompensateAddSubheading(p,nativeJournalPath,expectedKiId,expectedCatId,beforeSnapshot,trustedBeforeAuto,trustedAfterAuto,bAllPos?trustedBeforeOrder:null,trustedActualOrder,guard);
            }else if(op=="update-knowledge-item"||op=="reorder-categories"||op=="reorder-organizer"||op=="set-citation-style"||op=="assign-groups"||op=="assign-keywords"||op=="update-task"){
                // P0-2 (10.1-rc6) & P1 (10.1-rc7): Lock the disk journal with FileShare.Read (NO Write/Delete) and verify EVERY target ID, field,
                // before/after value and nativeReply.actualOrder against trusted in-memory planCmd + beforeSnapshot + nativeReply BEFORE any compensating write!
                using(var jLease=new FileStream(nativeJournalPath,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    var jDoc=CitaviMacro.LoadXml(nativeJournalPath).DocumentElement;
                    VerifyJournalMatchesPlanForCompensation(jDoc,planCmd,beforeSnapshot,nativeReply,p);
                    if(op=="update-knowledge-item"){
                        CitaviKnowledgePdf.UndoKnowledgeAtPath(p,compCmd,compRes,true,nativeJournalPath,Path.Combine(sessionDir,compReqId+".comp.knowledge.xml"),guard,MaxAffectedReferences());
                    }else{
                        await CitaviOrganizeStyle.UndoOrganizeAtPathAsync(p,compCmd,compRes,true,nativeJournalPath,Path.Combine(sessionDir,compReqId+".comp.organize.xml"),guard,MaxAffectedReferences(),MaxCategoryActions());
                    }
                    GC.KeepAlive(jLease);
                }
            }else{
                return "not-reversible";
            }
            var restoredSnap=snapshot();
            if(CanonicalWithoutModifiedMeta(restoredSnap.DocumentElement)==CanonicalWithoutModifiedMeta(beforeSnapshot)&&
               CanonicalSection(restoredSnap.DocumentElement,"ProjectUserSettings")==CanonicalSection(beforeSnapshot,"ProjectUserSettings"))
                return "compensated-verified";
            return "compensated-unverified";
        }catch(CompensationJournalMismatchException){
            // P2 (10.1-rc7): Distinct status for safe pre-mutation rejection of contradicting journal (0 compensating writes performed).
            return "compensation-rejected-journal-mismatch";
        }catch{
            // P1-1 (10.1-rc5): If guard was revoked mid-compensation, report compensation-blocked-by-guard accurately!
            try{guard();}catch{return "compensation-blocked-by-guard";}
            return "compensation-failed";
        }
    }
    // A later person step can refresh a Title step's implicit automatic ShortTitle again.
    // Anchor the exact transition in the hashed composite journal, leaving the field journal immutable.
    static void CapturePersonShortTitles(Project p,XmlElement receipt,XmlElement people,HashSet<string> implicitTitles,XmlElement before,XmlElement after){
        if(people==null||implicitTitles.Count==0)return;
        var b=ReferenceElements(before);var a=ReferenceElements(after);
        foreach(XmlElement reference in people.SelectNodes("before/state/references/reference")){
            string id=reference.GetAttribute("id");
            if(!implicitTitles.Contains(id))continue;
            string oldValue=ExportedScalar(b[id],"ShortTitle"),newValue=ExportedScalar(a[id],"ShortTitle");
            if(oldValue==newValue)continue;
            var live=p.References.First(x=>x.Id.ToString()==id);
            if(!IsAutomaticKeyMode(b[id],"ShortTitleUpdateType")||!IsAutomaticKeyMode(a[id],"ShortTitleUpdateType")||
               live.ShortTitleUpdateType!=UpdateType.Automatic||CitaviMacro.Read(live,"ShortTitle")!=newValue||(live.BuildAutoShortTitle()??"")!=newValue)
                throw new InvalidOperationException("Automatische Kurztitelaenderung nicht belegt: "+id);
            var transition=receipt.OwnerDocument.CreateElement("autoShortTitle");
            transition.SetAttribute("id",id);
            transition.SetAttribute("before",oldValue);
            transition.SetAttribute("after",newValue);
            receipt.AppendChild(transition);
        }
    }
    static void VerifyPersonShortTitles(Project p,XmlElement step,string side,Dictionary<string,string> reverseChain=null){
        foreach(XmlElement row in step.SelectNodes("autoShortTitle")){
            string id=row.GetAttribute("id"),actual;
            var live=p.References.FirstOrDefault(x=>x.Id.ToString()==id);
            if(live==null||live.ShortTitleUpdateType!=UpdateType.Automatic||!row.HasAttribute("before")||!row.HasAttribute("after"))
                throw new InvalidOperationException("ALTWERTKONFLIKT: Automatischer Kurztitel fehlt: "+id);
            if(reverseChain==null||!reverseChain.TryGetValue(id,out actual))actual=CitaviMacro.Read(live,"ShortTitle");
            if(actual!=row.GetAttribute(side))throw new InvalidOperationException("ALTWERTKONFLIKT: Automatischer Kurztitel weicht vom Personenschritt ab: "+id);
            if(reverseChain!=null)reverseChain[id]=row.GetAttribute("before");
        }
    }
    // Derive this scope from the executed, validated live command, never from the remaining proposal.
    static bool IsInheritedField(string field){
        return field=="Title"||field=="Subtitle"||field=="Year"||field=="Edition"||field=="Date";
    }
    static IEnumerable<string> TypeChangeParentIds(XmlElement relationPlan){
        // The validated before-state captures both the old and the destination parents.
        return relationPlan.SelectNodes("before/state/parents/parent").Cast<XmlElement>().Select(x=>x.GetAttribute("id"));
    }
    static HashSet<string> TypeChangeRollbackIds(XmlElement command){
        var plan=command["relationPlan"];
        var ids=new HashSet<string>(plan.SelectNodes("typeChange").Cast<XmlElement>().Select(x=>x.GetAttribute("referenceId")),StringComparer.Ordinal);
        if(ids.Count>0)ids.UnionWith(TypeChangeParentIds(plan));
        return ids;
    }
    static void RecordRollbackTargets(XmlElement receipt,XmlElement command,XmlElement before){
        Action<string,string> record=delegate(string section,string id){
            var target=receipt.OwnerDocument.CreateElement("rollbackTarget");
            target.SetAttribute("section",section);target.SetAttribute("id",id);receipt.AppendChild(target);
        };
        string op=command.GetAttribute("operation");
        if(op=="apply-batch"){
            foreach(XmlElement ch in command.SelectNodes("change"))record("References",ch.GetAttribute("id"));
            var parents=new HashSet<string>(command.SelectNodes("change").Cast<XmlElement>().Where(x=>IsInheritedField(x.GetAttribute("field"))).Select(x=>x.GetAttribute("id")));
            foreach(var link in ParseChildToParentMap(before)){
                if(!parents.Contains(link.Value))continue;
                var child=(XmlElement)before.SelectSingleNode("References/Reference[@id='"+link.Key+"']");
                if(child!=null&&new[]{"Contribution","ContributionInLegalCommentary"}.Contains(ExportedScalar(child,"ReferenceType")))
                    record("References",link.Key);
            }
        }else if(op=="assign-categories-batch"||op=="assign-groups"||op=="assign-keywords"){
            foreach(XmlElement a in command.SelectNodes("assignment"))record("References",a.GetAttribute("referenceId"));
        }else if(op=="change-reference-type"){
            foreach(string id in TypeChangeRollbackIds(command))record("References",id);
        }else if(CitaviRelations.IsCatalogue(op)){
            if(op!="set-publishers")foreach(XmlElement row in command.SelectNodes("relationPlan/before/state/entry"))
                record(op=="set-person-sex"?"Persons":"Periodicals",row.GetAttribute("id"));
            foreach(XmlElement r in command.SelectNodes("relationPlan/before/state/references/reference"))
                record("References",r.GetAttribute("id"));
        }else if(op=="set-reference-series"||op=="set-reference-periodical"){
            record("References",command["relationPlan"].GetAttribute("referenceId"));
        }else if(op=="replace-reference-persons"||op=="rename-person"){
            foreach(XmlElement r in command.SelectNodes("personPlan/before/state/references/reference"))record("References",r.GetAttribute("id"));
            if(op=="rename-person")
            record("Persons",command["personPlan"].GetAttribute("personId"));
        }else if(op=="merge-persons"){
            var people=command["personPlan"];
            string source=people.GetAttribute("sourceId");
            if(people.GetAttribute("deleteEmptySource")=="true")record("Persons",source);
            // The planning scope includes target-only participants and descendants. Only moved edges count.
            foreach(XmlElement edge in people.SelectNodes("before/state/references/reference|before/state/series/series")){
                if(new[]{"Authors","Editors","Collaborators","Organizations","OthersInvolved","Translators"}.Any(role=>SplitCsv(edge.GetAttribute(role)).Contains(source)))
                    record(edge.Name=="series"?"SeriesTitles":"References",edge.GetAttribute("id"));
            }
        }
    }
    internal static bool MatchesRollbackCheckpoint(XmlElement before,XmlElement after,XmlElement journal){
        if(journal==null||journal.Name!="compositeJournal"||journal.GetAttribute("state")!="rolled-back")return false;
        var touched=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        foreach(XmlElement step in journal.SelectNodes("step")){
            bool compensatedBatch=step.GetAttribute("operation")=="apply-batch"&&step.GetAttribute("state")=="native-applied"&&
                step.GetAttribute("inverseVerified")=="true"&&step.GetAttribute("nativeJournalSha256").Length==64;
            if(step.GetAttribute("rollback")!="verified"||(!compensatedBatch&&(step.GetAttribute("state")!="applied"||step.GetAttribute("stepDiffVerified")!="true")))return false;
            foreach(XmlElement target in step.SelectNodes("rollbackTarget")){
                string section=target.GetAttribute("section"),id=target.GetAttribute("id");
                Guid guid;
                if(!new[]{"References","Persons","SeriesTitles","Periodicals"}.Contains(section)||!Guid.TryParseExact(id,"D",out guid))return false;
                if(!touched.ContainsKey(section))touched.Add(section,new HashSet<string>(StringComparer.Ordinal));
                touched[section].Add(id);
            }
        }
        return MatchesTouchedRollback(before,after,touched);
    }
    static bool MatchesTouchedRollback(XmlElement before,XmlElement after,Dictionary<string,HashSet<string>> touched){
        // SnapshotHash intentionally omits user settings and normalizes Version. Neither exception applies here.
        Func<XmlElement,string> canonical=delegate(XmlElement snapshot){
            var copy=SnapshotDocument(snapshot).DocumentElement;
            foreach(var group in touched){
                string tag=group.Key=="References"?"Reference":group.Key=="Persons"?"Person":group.Key=="Periodicals"?"Periodical":"SeriesTitle";
                var entities=EntityElements(copy,group.Key,tag,group.Key);
                foreach(string id in group.Value){
                    XmlElement entity;
                    if(!entities.TryGetValue(id,out entity))throw new InvalidOperationException("Ruecknahmeziel fehlt: "+id);
                    CloudWriteSafety.StripModificationFields(entity);
                }
            }
            return CanonicalXml(copy);
        };
        return canonical(before)==canonical(after);
    }
    static bool VerifyTypeRollback(XmlElement plan,XmlElement reply,string runtimeRoot,string sessionToken,XmlElement after){
        var command=plan["command"];
        string id=command.GetAttribute("requestId");
        if(reply==null||reply.GetAttribute("ok")!="false"||reply.GetAttribute("requestId")!=id||
           reply.GetAttribute("relationOutcome")!="rolled-back"||reply.GetAttribute("sdkSaveDuringApply")=="true")return false;
        string path=NativeJournalPathForOp(runtimeRoot,sessionToken,"change-reference-type",id);
        var journal=CitaviMacro.LoadXml(path).DocumentElement;
        if(journal.Name!="relationJournal"||journal.GetAttribute("state")!="rolled-back"||
           journal.GetAttribute("requestId")!=id||journal.GetAttribute("operation")!="change-reference-type"||
           journal.GetAttribute("writePlanSha256")!=Hash(plan)||journal.GetAttribute("planSha256")!=command.GetAttribute("planSha256")||
           CitaviRelations.Hash(journal)!=reply.GetAttribute("rollbackJournalSha256")||
           journal.SelectNodes("steps/step[not(@rollback='verified' or @rollback='not-mutated')]").Count!=0)return false;
        var ids=TypeChangeRollbackIds(command);
        return ids.Count>0&&MatchesTouchedRollback(SnapshotNode(plan),after,new Dictionary<string,HashSet<string>>{{"References",ids}});
    }
    static bool VerifyCompositeRollback(XmlElement plan,XmlElement reply,string runtimeRoot,string sessionToken,XmlElement after){
        var command=plan["command"];
        string requestId=command.GetAttribute("requestId");
        if(reply==null||reply.GetAttribute("ok")!="false"||reply.GetAttribute("compositeRollback")!="verified"||
           reply.GetAttribute("requestId")!=requestId||reply.GetAttribute("sdkSaveDuringApply")=="true")return false;
        string path=NativeJournalPathForOp(runtimeRoot,sessionToken,"composite-plan",requestId);
        if(String.IsNullOrEmpty(path))return false;
        string sha;
        var journal=ReadAndParseBoundedXml(path,out sha);
        if(sha!=reply.GetAttribute("rollbackJournalSha256")||journal.GetAttribute("writePlanSha256")!=Hash(plan)||
           journal.GetAttribute("operation")!="composite-plan"||journal.GetAttribute("requestId")!=requestId||
           journal.GetAttribute("projectKey")!=plan.GetAttribute("projectKey")||journal.GetAttribute("projectPath")!=plan.GetAttribute("projectPath"))return false;
        var proposed=command.SelectNodes("step");
        var executed=journal.SelectNodes("step");
        if(executed.Count>proposed.Count||executed.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)!=reply.GetAttribute("stepsCompleted"))return false;
        string previous=CloudWriteSafety.SnapshotHash(SnapshotNode(plan));
        for(int i=0;i<executed.Count;i++){
            var step=(XmlElement)executed[i];
            if(step.GetAttribute("index")!=i.ToString(System.Globalization.CultureInfo.InvariantCulture)||step.GetAttribute("session")!=sessionToken||
               step.GetAttribute("operation")!=((XmlElement)proposed[i]).GetAttribute("operation")||step.GetAttribute("beforeSnapshotHash")!=previous)return false;
            previous=step.GetAttribute("afterSnapshotHash");
        }
        return MatchesRollbackCheckpoint(SnapshotNode(plan),after,journal);
    }
    internal static async System.Threading.Tasks.Task ExecuteCompositeAsync(Project p,XmlElement c,XmlElement result,bool writes,string session,string token,string projectPath,string runtimeRoot,string journalPath,Func<XmlDocument> stepCapture,Func<XmlElement,System.Threading.Tasks.Task<XmlElement>> dispatchStep,Action guard){
        if(!writes)throw new InvalidOperationException("Schreibfreigabe fehlt.");
        guard();
        // P1.11 + P1.6: Validate complete composite batch & aggregate limits BEFORE any file write!
        var limitCmd=Doc("<command/>").DocumentElement;
        limitCmd.SetAttribute("operation","composite-plan");
        limitCmd.SetAttribute("requestId",c.GetAttribute("requestId"));
        foreach(XmlElement st in c.SelectNodes("step"))limitCmd.AppendChild(CopyElement(limitCmd.OwnerDocument,st));
        NativeLimits(p,limitCmd);
        var steps=c.SelectNodes("step").Cast<XmlElement>().ToArray();
        if(steps.Length<1||steps.Length>15)throw new InvalidOperationException("composite-plan erfordert 1 bis 15 Schritte.");
        foreach(var st in steps){
            string sOpCheck=st.GetAttribute("operation");
            if(!CompositeAllowedOps.Contains(sOpCheck))throw new InvalidOperationException("Composite-Schrittoperation nicht freigegeben: "+sOpCheck);
            if(sOpCheck=="import-record"&&(st.SelectNodes("record/file").Count>0||!String.IsNullOrEmpty(st["record"]==null?"":st["record"].GetAttribute("existingId"))))
                throw new InvalidOperationException("Nur neue Metadaten-Importe ohne PDF/existingId in composite-plan erlaubt.");
        }
        var jDoc=Doc("<compositeJournal schema='1'/>");
        var jRoot=jDoc.DocumentElement;
        jRoot.SetAttribute("operation","composite-plan");
        jRoot.SetAttribute("requestId",c.GetAttribute("requestId"));
        jRoot.SetAttribute("projectKey",p.Key??"");
        jRoot.SetAttribute("projectPath",projectPath);
        jRoot.SetAttribute("writePlanSha256",c.GetAttribute("writePlanSha256"));
        jRoot.SetAttribute("state","started");
        CitaviMacro.AtomicSave(jDoc,journalPath);
        var completed=new List<XmlElement>();
        var stepBeforeDocs=new Dictionary<int,XmlDocument>();
        var stepCommands=new Dictionary<int,XmlElement>();
        var implicitTitles=new HashSet<string>(StringComparer.Ordinal);
        bool unconfirmedDispatch=false;
        var stepStatus=Enumerable.Repeat("not-started",steps.Length).ToArray();
        var createdRefIds=new List<string>();
        Exception caught=null;
        try{
            for(int i=0;i<steps.Length;i++){
                guard();
                var step=steps[i];
                string sOp=step.GetAttribute("operation");
                // P1.11: Always generate fresh macro-controlled child requestId (never trust external child requestId).
                string sReqId=Guid.NewGuid().ToString("N");
                var stepBefore=stepCapture();
                stepBeforeDocs[i]=stepBefore;
                string beforeHash=CloudWriteSafety.SnapshotHash(stepBefore.DocumentElement);
                var childCmd=Doc("<command/>").DocumentElement;
                foreach(XmlAttribute a in step.Attributes)childCmd.SetAttribute(a.Name,a.Value);
                childCmd.SetAttribute("requestId",sReqId);
                if(new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(sOp)&&step["people"]!=null){
                    var livePersonPlan=CitaviPeople.Prepare(p,step["people"],projectPath);
                    childCmd.SetAttribute("planSha256",CitaviPeople.Hash(livePersonPlan.DocumentElement));
                    childCmd.AppendChild(CopyElement(childCmd.OwnerDocument,livePersonPlan.DocumentElement));
                }else if((CitaviRelations.IsCatalogue(sOp)||new[]{"set-reference-periodical","set-reference-series","change-reference-type"}.Contains(sOp))&&step["relations"]!=null){
                    var specification=(XmlElement)step["relations"].CloneNode(true);
                    if(sOp=="set-reference-periodical"&&specification.HasAttribute("periodicalFromStep")){
                        int index=CreationIndex(specification,steps,i);
                        var receipt=completed[index];
                        var r=p.References.Single(x=>x.Id.ToString()==specification.GetAttribute("referenceId"));
                        if(receipt.GetAttribute("stepDiffVerified")!="true"||receipt.GetAttribute("createdPeriodicalId")==""||
                           step["periodicalSource"].GetAttribute("creation")!=steps[index].GetAttribute("requestId")||
                           step["periodicalSource"].GetAttribute("previous")!=(r.Periodical==null?"":r.Periodical.Id.ToString()))
                            throw new InvalidOperationException("Zeitschriftenzuordnung weicht vom Plan ab.");
                        specification.RemoveAttribute("periodicalFromStep");
                        specification.SetAttribute("periodicalId",receipt.GetAttribute("createdPeriodicalId"));
                    }
                    var liveRelPlan=CitaviRelations.Prepare(p,specification,projectPath,MaxAffectedReferences());
                    if(CitaviRelations.IsCatalogue(sOp)&&CitaviRelations.Hash(step["cataloguePreview"]["relationPlan"])!=CitaviRelations.Hash(liveRelPlan.DocumentElement))
                        throw new InvalidOperationException("Stammdatenvorschau weicht vom aktuellen Zustand ab.");
                    if(sOp=="change-reference-type"&&!step.SelectNodes("typePreview/typeChange").Cast<XmlElement>().Select(x=>x.OuterXml)
                        .SequenceEqual(liveRelPlan.DocumentElement.SelectNodes("typeChange").Cast<XmlElement>().Select(x=>x.OuterXml)))
                        throw new InvalidOperationException("Typwechsel-Vorschau hat sich seit Prepare geaendert.");
                    childCmd.SetAttribute("planSha256",CitaviRelations.Hash(liveRelPlan.DocumentElement));
                    childCmd.AppendChild(CopyElement(childCmd.OwnerDocument,liveRelPlan.DocumentElement));
                }else{
                    foreach(XmlElement ch in step.SelectNodes("*"))childCmd.AppendChild(CopyElement(childCmd.OwnerDocument,ch));
                }
                childCmd.SetAttribute("writePlanSha256",c.GetAttribute("writePlanSha256"));
                stepCommands[i]=childCmd;
                unconfirmedDispatch=true;
                stepStatus[i]="open";
                var stepReply=await dispatchStep(childCmd);
                if(stepReply==null||stepReply.GetAttribute("ok")!="true"){
                    if(stepReply!=null&&stepReply.GetAttribute("ok")=="false"&&stepReply.GetAttribute("mutationAttempted")=="false"&&stepReply.GetAttribute("failurePhase")=="before-mutation")
                        {unconfirmedDispatch=false;stepStatus[i]="rejected";}
                    else if(stepReply!=null&&stepReply.GetAttribute("ok")=="false"){
                        // The step may have written. Only an unchanged project proves that it left nothing behind.
                        try{
                            guard();
                            if(CanonicalWithoutModifiedMeta(stepCapture().DocumentElement)==CanonicalWithoutModifiedMeta(stepBefore.DocumentElement)){unconfirmedDispatch=false;stepStatus[i]="rejected";}
                        }catch{ /* The outcome stays unconfirmed. */ }
                    }
                    string errText=stepReply!=null&&stepReply["error"]!=null?stepReply["error"].InnerText:"Composite-Schritt fehlgeschlagen.";
                    throw new InvalidOperationException("Composite-Schritt "+i+" ("+sOp+") fehlgeschlagen: "+errText);
                }
                // P1.3: Record step in completed IMMEDIATELY after native ok=true (BEFORE VerifyCheckpointDiff) so a post-mutation diff failure rolls back this step too!
                var jStep=jDoc.CreateElement("step");
                jStep.SetAttribute("index",i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                jStep.SetAttribute("operation",sOp);
                jStep.SetAttribute("requestId",sReqId);
                jStep.SetAttribute("session",token);
                jStep.SetAttribute("beforeSnapshotHash",beforeHash);
                jStep.SetAttribute("state","native-applied");
                if(sOp=="import-record"){
                    string repRefId=stepReply.GetAttribute("referenceId");
                    if(!String.IsNullOrEmpty(repRefId))jStep.SetAttribute("createdReferenceId",repRefId);
                }
                jRoot.AppendChild(jStep);
                completed.Add(jStep);
                unconfirmedDispatch=false;
                stepStatus[i]="applied";
                CitaviMacro.AtomicSave(jDoc,journalPath);

                guard();
                var stepAfter=stepCapture();
                string afterHash=CloudWriteSafety.SnapshotHash(stepAfter.DocumentElement);
                var synthPlan=Doc("<writePlan schema='1'><before/><command/></writePlan>").DocumentElement;
                synthPlan.SetAttribute("projectKey",p.Key??"");
                synthPlan.SetAttribute("projectPath",projectPath);
                synthPlan.SetAttribute("projectName",p.Name??"");
                synthPlan.SetAttribute("originSession",token);
                synthPlan["before"].AppendChild(CopyElement(synthPlan.OwnerDocument,stepBefore.DocumentElement));
                foreach(XmlAttribute a in childCmd.Attributes)synthPlan["command"].SetAttribute(a.Name,a.Value);
                foreach(XmlElement ch in childCmd.SelectNodes("*"))synthPlan["command"].AppendChild(CopyElement(synthPlan.OwnerDocument,ch));
                if(CitaviRelations.IsCatalogue(sOp)){
                    string sha;
                    var receipt=ReadAndParseBoundedXml(NativeJournalPathForOp(runtimeRoot,token,sOp,sReqId),out sha);
                    if(receipt.GetAttribute("operation")!=sOp||receipt.GetAttribute("requestId")!=sReqId||receipt.GetAttribute("state")!="applied"||
                       receipt.GetAttribute("planSha256")!=childCmd.GetAttribute("planSha256")||CitaviRelations.Hash(receipt["relationPlan"])!=childCmd.GetAttribute("planSha256")||
                       receipt.GetAttribute("writePlanSha256")!=childCmd.GetAttribute("writePlanSha256"))
                        throw new InvalidOperationException("Stammdatenbeleg passt nicht zum Schritt.");
                    if(sOp=="create-periodical"){
                        var created=CitaviRelations.VerifyCreatedPeriodical(p,receipt);
                        if(created.Id.ToString()!=stepReply.GetAttribute("createdPeriodicalId"))throw new InvalidOperationException("Falsche Zeitschriften-ID.");
                        jStep.SetAttribute("createdPeriodicalId",created.Id.ToString());
                    }
                    jStep.SetAttribute("nativeJournalSha256",sha);
                    CitaviMacro.AtomicSave(jDoc,journalPath);
                }
                // Bind the exact inverse before the global diff can fail on a different reference.
                if(sOp=="apply-batch"){
                    string abPath=NativeJournalPathForOp(runtimeRoot,token,sOp,sReqId),abHash;
                    var abJournal=ReadAndParseBoundedXml(abPath,out abHash);
                    if(abJournal.Name!="journal"||abJournal.GetAttribute("requestId")!=sReqId||abJournal.GetAttribute("state")!="applied")
                        throw new InvalidOperationException("Identitaet des Feldjournals stimmt nicht.");
                    VerifyApplyBatchChildJournal(abJournal,childCmd,stepBefore.DocumentElement,stepAfter.DocumentElement);
                    jStep.SetAttribute("nativeJournalSha256",abHash);
                    jStep.SetAttribute("inverseVerified","true");
                    jStep.SetAttribute("afterSnapshotHash",afterHash);
                    CitaviMacro.AtomicSave(jDoc,journalPath);
                }
                string createdRefId=VerifyCheckpointDiff(p,synthPlan,stepBefore.DocumentElement,stepAfter.DocumentElement,stepReply,runtimeRoot,false,token);
                if(!String.IsNullOrEmpty(createdRefId)){
                    createdRefIds.Add(createdRefId);
                    jStep.SetAttribute("createdReferenceId",createdRefId);
                    // P0.1 + P1.3: Anchor complete imported reference snapshot, relations, and any newly created entities!
                    CaptureImportedEvidenceIntoStep(jDoc,jStep,stepBefore.DocumentElement,stepAfter.DocumentElement,createdRefId);
                }
                // P0.1 + P0.2: Verify and anchor EVERY sub-step's disk journal SHA-256 AND inverse values bound to command & checkpoints!
                string subJPath=NativeJournalPathForOp(runtimeRoot,token,sOp,sReqId);
                if(String.IsNullOrEmpty(subJPath)||!File.Exists(subJPath))
                    throw new InvalidOperationException("Unterjournal fuer Composite-Schritt "+i+" ("+sOp+") fehlt.");
                string subSha;
                var subDoc=ReadAndParseBoundedXml(subJPath,out subSha);
                if(sOp=="import-record"){
                    if(!String.Equals(subDoc.GetAttribute("newReferenceId"),createdRefId,StringComparison.Ordinal))
                        throw new InvalidOperationException("Import-Unterjournal newReferenceId weicht ab fuer Schritt "+i);
                }else{
                    if(subDoc.GetAttribute("requestId")!=sReqId||subDoc.GetAttribute("state")!="applied")
                        throw new InvalidOperationException("Unterjournal-Identitaet oder Zustand ungueltig fuer Schritt "+i+" ("+sOp+").");
                    if(sOp=="apply-batch"){
                        if(subSha!=jStep.GetAttribute("nativeJournalSha256"))throw new InvalidOperationException("Feldjournal waehrend Schrittpruefung geaendert.");
                        VerifyApplyBatchChildJournal(subDoc,childCmd,stepBefore.DocumentElement,stepAfter.DocumentElement);
                        foreach(XmlElement title in subDoc.SelectNodes("change[@field='Title' and @implicitShortTitleRefreshed='true']"))
                            implicitTitles.Add(title.GetAttribute("id"));
                    }
                    CapturePersonShortTitles(p,jStep,childCmd["personPlan"],implicitTitles,stepBefore.DocumentElement,stepAfter.DocumentElement);
                }
                if(CitaviRelations.IsCatalogue(sOp)&&jStep.GetAttribute("nativeJournalSha256")!=subSha)
                    throw new InvalidOperationException("Stammdatenjournal wurde während der Schrittprüfung geändert.");
                jStep.SetAttribute("nativeJournalFile",subJPath);
                jStep.SetAttribute("nativeJournalSha256",subSha);
                jStep.SetAttribute("afterSnapshotHash",afterHash);
                jStep.SetAttribute("stepDiffVerified","true");
                jStep.SetAttribute("state","applied");
                CitaviMacro.AtomicSave(jDoc,journalPath);
            }
            foreach(var jStep in completed)if(jStep.GetAttribute("operation")=="import-record")CitaviPdfImport.TakeTrustedCreatedEntities(jStep.GetAttribute("requestId"));
            jRoot.SetAttribute("state","applied");
            if(createdRefIds.Count>0)jRoot.SetAttribute("createdReferenceIds",String.Join(",",createdRefIds.ToArray()));
            CitaviMacro.AtomicSave(jDoc,journalPath);
            result.SetAttribute("journal",journalPath);
            result.SetAttribute("stepsCompleted",completed.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if(createdRefIds.Count>0)result.SetAttribute("createdReferenceIds",String.Join(",",createdRefIds.ToArray()));
            var made=completed.Where(x=>x.HasAttribute("createdPeriodicalId")).Select(x=>x.GetAttribute("createdPeriodicalId")).ToArray();
            if(made.Length>0)result.SetAttribute("createdPeriodicalIds",String.Join(",",made));
            foreach(var jStep in completed)result.AppendChild(result.OwnerDocument.ImportNode(jStep,true));
        }catch(Exception ex){
            caught=ex;
        }
        if(caught!=null){
            var rbFailures=new List<string>();
            if(unconfirmedDispatch)rbFailures.Add("Ausgang des fehlgeschlagenen Schritts ungeklaert.");
            for(int i=completed.Count-1;i>=0;i--){
                var jStep=completed[i];
                string sOp=jStep.GetAttribute("operation");
                string sReqId=jStep.GetAttribute("requestId");
                string sTok=jStep.GetAttribute("session");
                int stepIdx=Int32.Parse(jStep.GetAttribute("index"),System.Globalization.CultureInfo.InvariantCulture);
                try{
                    guard();
                    if(sOp=="import-record"){
                        // P0.1: Derive rollback target strictly from independently observed addition to pre-step reference set + native import journal!
                        XmlDocument expectedBefore;
                        if(!stepBeforeDocs.TryGetValue(stepIdx,out expectedBefore))
                            throw new InvalidOperationException("Vorher-Snapshot fehlt fuer sicheres Import-Rollback.");
                        var curSnapBeforeRb=stepCapture();
                        var bRefs=ReferenceElements(expectedBefore.DocumentElement);
                        var cRefs=ReferenceElements(curSnapBeforeRb.DocumentElement);
                        var newlyAdded=cRefs.Keys.Where(k=>!bRefs.ContainsKey(k)).ToArray();
                        string cid=jStep.GetAttribute("createdReferenceId");
                        string impJPath=NativeJournalPathForOp(runtimeRoot,sTok,"import-record",sReqId);
                        string anchoredImpSha=jStep.GetAttribute("nativeJournalSha256");
                        string journalNewId="";
                        if(!String.IsNullOrEmpty(impJPath)&&File.Exists(impJPath)){
                            string impSha;
                            var impJournalEl=ReadAndParseBoundedXml(impJPath,out impSha);
                            if(!String.IsNullOrEmpty(anchoredImpSha)&&!String.Equals(impSha,anchoredImpSha,StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException("Import-Rollback gestoppt: Unterjournal-Hash weicht vom verankerten Wert ab.");
                            journalNewId=impJournalEl.GetAttribute("newReferenceId");
                        }
                        if(newlyAdded.Length!=1||String.IsNullOrEmpty(cid)||bRefs.ContainsKey(cid)||newlyAdded[0]!=cid||String.IsNullOrEmpty(journalNewId)||journalNewId!=cid)
                            throw new InvalidOperationException("Import-Rollback gestoppt: Ziel-ID nicht eindeutig als neu importiert nachgewiesen.");
                        var refObj=p.References.FirstOrDefault(r=>r.Id.ToString()==cid);
                        if(refObj!=null)p.References.Remove(refObj);
                        // P1.3: Remove any newly created entities (persons/publishers/periodicals/series) that have 0 remaining references.
                        // Collect ONLY from trusted in-memory sources: jStep/importedSnapshot/createdEntities AND
                        // CitaviPdfImport.TakeTrustedCreatedEntities(sReqId) populated directly by CitaviPdfImport.Track()
                        // (never from untrusted disk XML, and strictly guarded against expectedBefore).
                        var toClean=new List<Tuple<string,string>>();
                        var seenClean=new HashSet<string>(StringComparer.Ordinal);
                        var snapEl=jStep["importedSnapshot"];
                        if(snapEl!=null&&snapEl["createdEntities"]!=null){
                            foreach(XmlElement ce in snapEl["createdEntities"].SelectNodes("entity")){
                                string sec=ce.GetAttribute("section"),eid=ce.GetAttribute("id");
                                if(!String.IsNullOrEmpty(sec)&&!String.IsNullOrEmpty(eid)&&seenClean.Add(sec+":"+eid))
                                    toClean.Add(Tuple.Create(sec,eid));
                            }
                        }
                        foreach(var tc in CitaviPdfImport.TakeTrustedCreatedEntities(sReqId)){
                            string kind=tc.Item1,eid=tc.Item2;
                            string sec=kind=="person"?"Persons":(kind=="publisher"?"Publishers":(kind=="periodical"?"Periodicals":(kind=="seriesTitle"?"SeriesTitles":"")));
                            if(!String.IsNullOrEmpty(sec)&&!String.IsNullOrEmpty(eid)&&seenClean.Add(sec+":"+eid))
                                toClean.Add(Tuple.Create(sec,eid));
                        }
                        // Guard: never remove any entity that already existed in expectedBefore.
                        var beforeEntityIds=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
                        foreach(string secName in new[]{"Persons","Publishers","Periodicals","SeriesTitles"}){
                            var set=new HashSet<string>(StringComparer.Ordinal);
                            var secNode=expectedBefore.DocumentElement[secName];
                            if(secNode!=null)foreach(XmlElement el in secNode.SelectNodes("*")){string idAttr=el.GetAttribute("id");if(!String.IsNullOrEmpty(idAttr))set.Add(idAttr);}
                            beforeEntityIds[secName]=set;
                        }
                        foreach(var item in toClean){
                            string sec=item.Item1,eid=item.Item2;
                            if(beforeEntityIds.ContainsKey(sec)&&beforeEntityIds[sec].Contains(eid))continue;
                            if(sec=="Persons"){
                                var per=p.Persons.FirstOrDefault(x=>x.Id.ToString()==eid);
                                if(per!=null&&!per.Protected&&!per.EntityLinks.Any()&&!p.SeriesTitles.Any(s=>s.Editors.Any(y=>y.Id==per.Id))&&!p.References.Any(r=>r.Authors.Contains(per)||r.Editors.Contains(per)||r.Collaborators.Contains(per)||r.Organizations.Contains(per)||r.OthersInvolved.Contains(per)||r.Translators.Contains(per)))
                                    p.Persons.Remove(per);
                            }else if(sec=="Publishers"){
                                var pub=p.Publishers.FirstOrDefault(x=>x.Id.ToString()==eid);
                                if(pub!=null&&!p.References.Any(r=>r.Publishers.Contains(pub)))p.Publishers.Remove(pub);
                            }else if(sec=="Periodicals"){
                                var per=p.Periodicals.FirstOrDefault(x=>x.Id.ToString()==eid);
                                if(per!=null&&!p.References.Any(r=>r.Periodical!=null&&r.Periodical.Id==per.Id))p.Periodicals.Remove(per);
                            }else if(sec=="SeriesTitles"){
                                var st=p.SeriesTitles.FirstOrDefault(x=>x.Id.ToString()==eid);
                                if(st!=null&&!p.References.Any(r=>r.SeriesTitle!=null&&r.SeriesTitle.Id==st.Id))p.SeriesTitles.Remove(st);
                            }
                        }
                        // P1.3: Verify full pre-step snapshot matches after import rollback before marking verified!
                        var rbSnap=stepCapture();
                        if(CanonicalWithoutModifiedMeta(rbSnap.DocumentElement)!=CanonicalWithoutModifiedMeta(expectedBefore.DocumentElement))
                            throw new InvalidOperationException("Import-Rollback liess Restspuren im Projekt zurueck.");
                    }else{
                        // P0.2: Verify apply-batch child journal AND hold its read lease through dispatch and completion!
                        FileStream abLease=null;
                        try{
                            if(CitaviRelations.IsCatalogue(sOp)){
                                string sha;
                                ReadAndParseBoundedXmlWithLease(NativeJournalPathForOp(runtimeRoot,sTok,sOp,sReqId),out sha,out abLease);
                                if(sha!=jStep.GetAttribute("nativeJournalSha256"))throw new InvalidOperationException("Stammdatenjournal für Rollback verändert.");
                            }else if(sOp=="apply-batch"){
                                string abPath=NativeJournalPathForOp(runtimeRoot,sTok,sOp,sReqId);
                                XmlElement abCmd;
                                if(String.IsNullOrEmpty(abPath)||!File.Exists(abPath)||!stepCommands.TryGetValue(stepIdx,out abCmd))
                                    throw new InvalidOperationException("Unterjournal oder Befehl fuer apply-batch-Rollback fehlt.");
                                string abSha;
                                var abDoc=ReadAndParseBoundedXmlWithLease(abPath,out abSha,out abLease);
                                string anchoredAbSha=jStep.GetAttribute("nativeJournalSha256");
                                if(String.IsNullOrEmpty(anchoredAbSha)||abSha!=anchoredAbSha)
                                    throw new InvalidOperationException("Unterjournal-Hash fuer apply-batch-Rollback fehlt oder weicht vom verankerten Schritt-Hash ab.");
                                VerifyApplyBatchChildJournal(abDoc,abCmd);
                            }
                            string undoOp=sOp=="apply-batch"?"undo":(new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(sOp)?"undo-persons":((CitaviRelations.IsCatalogue(sOp)||new[]{"set-reference-periodical","set-reference-series","change-reference-type"}.Contains(sOp))?"undo-relations":"undo-organize"));
                            var uCmd=Doc("<command/>").DocumentElement;
                            uCmd.SetAttribute("operation",undoOp);
                            uCmd.SetAttribute("requestId",Guid.NewGuid().ToString("N"));
                            uCmd.SetAttribute("originalSessionToken",sTok);
                            uCmd.SetAttribute("undoRequestId",sReqId);
                            VerifyPersonShortTitles(p,jStep,"after");
                            var uReply=await dispatchStep(uCmd);
                            if(uReply==null||uReply.GetAttribute("ok")!="true")throw new InvalidOperationException("Undo-Schritt fehlgeschlagen.");
                        }finally{
                            if(abLease!=null)abLease.Dispose();
                        }
                    }
                    VerifyPersonShortTitles(p,jStep,"before");
                    RecordRollbackTargets(jStep,stepCommands[stepIdx],stepBeforeDocs[stepIdx].DocumentElement);
                    stepStatus[stepIdx]="rolled-back";
                    jStep.SetAttribute("rollback","verified");
                }catch(Exception rbEx){
                    jStep.SetAttribute("rollback","failed");
                    stepStatus[stepIdx]="open";
                    jStep.SetAttribute("rollbackError",rbEx.Message);
                    rbFailures.Add("Schritt "+i+" ("+sOp+"): "+rbEx.Message);
                }
            }
            jRoot.SetAttribute("state",rbFailures.Count==0?"rolled-back":"rollback-failed");
            jRoot.SetAttribute("error",caught.Message);
            string summary=String.Join(",",steps.Select((step,index)=>step.GetAttribute("operation")+":"+stepStatus[index]));
            jRoot.SetAttribute("compositeSteps",summary);result.SetAttribute("compositeSteps",summary);
            result.SetAttribute("innerError",caught.Message);
            var journalBytes=CitaviMacro.SerializeXmlBytes(jDoc);
            CitaviMacro.AtomicSaveBytes(journalBytes,journalPath);
            result.SetAttribute("stepsCompleted",completed.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("rollbackJournalSha256",CitaviMacro.BytesSha256(journalBytes));
            result.SetAttribute("compositeRollback",rbFailures.Count==0?"verified":"rollback-failed");
            throw new InvalidOperationException(caught.Message+"; Composite-Ruecknahme: "+(rbFailures.Count==0?"verifiziert":String.Join(" | ",rbFailures.ToArray())),caught);
        }
    }
    internal static async System.Threading.Tasks.Task UndoCompositeAsync(Project p,XmlElement c,XmlElement result,bool writes,string oldJournalPath,string session,string token,string projectPath,string runtimeRoot,string newJournalPath,Func<XmlDocument> stepCapture,Func<XmlElement,System.Threading.Tasks.Task<XmlElement>> dispatchStep,Action guard,CloudWriteSafety safety=null){
        if(!writes)throw new InvalidOperationException("Schreibfreigabe fehlt.");
        guard();
        var heldLeases=new List<FileStream>();
        try{
            // P0.2: Lease the outer composite journal AND every child journal BEFORE preflight and hold all leases through final verification!
            string outerSha;FileStream outerLease;
            var oldRoot=ReadAndParseBoundedXmlWithLease(oldJournalPath,out outerSha,out outerLease);
            heldLeases.Add(outerLease);
            if(oldRoot.Name!="compositeJournal"||oldRoot.GetAttribute("state")!="applied"||oldRoot.GetAttribute("operation")!="composite-plan")
                throw new InvalidOperationException("Gueltiges angewendetes Composite-Journal erforderlich.");
            // P0.3: Require independent safety origin proof in UndoCompositeAsync as well!
            VerifyUndoCompositeOrigin(p,oldRoot,outerSha,projectPath,runtimeRoot,safety);
            var oldSteps=oldRoot.SelectNodes("step").Cast<XmlElement>().ToArray();
            if(oldSteps.Length<1)throw new InvalidOperationException("Composite-Journal enthaelt keine Schritte.");

            // P0.1 + P0.2 + P1.4: Lease & hash-verify ALL child journals and preflight EVERY step against live state BEFORE ANY mutation!
            var preUndoSnap=stepCapture();
            var preUndoCatIds=new HashSet<string>(EntityElements(preUndoSnap.DocumentElement,"Categories","Category","Categories").Keys,StringComparer.Ordinal);
            var childDocs=new Dictionary<int,XmlElement>();
            var childPaths=new Dictionary<int,string>();
            var touchedRefFullByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var touchedRefFieldsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var reverseShortTitles=new Dictionary<string,string>(StringComparer.Ordinal);
            var touchedRefPersonsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var laterChildDelta=new Dictionary<string,int>(StringComparer.Ordinal);
            var touchedPersonIdsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var touchedSeriesEditorIdsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var touchedRefRelsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var touchedSeriesRefsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var laterTypeRefs=new HashSet<string>(StringComparer.Ordinal);
            var laterTypeRoles=new HashSet<string>(StringComparer.Ordinal);
            var touchedRefTagsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            var touchedCatsByLaterStep=new HashSet<string>(StringComparer.Ordinal);
            for(int i=oldSteps.Length-1;i>=0;i--){
                var orig=oldSteps[i];
                string sOp=orig.GetAttribute("operation"),sReqId=orig.GetAttribute("requestId"),sTok=orig.GetAttribute("session"),sExpectedSha=orig.GetAttribute("nativeJournalSha256");
                string subPath=NativeJournalPathForOp(runtimeRoot,sTok,sOp,sReqId);
                if(String.IsNullOrEmpty(subPath)||!File.Exists(subPath)||String.IsNullOrEmpty(sExpectedSha))
                    throw new InvalidOperationException("Unterjournal oder Hash fehlt vor Composite-Undo fuer Schritt "+i+" ("+sOp+").");
                string actualSubSha;FileStream subLease;
                var subDoc=ReadAndParseBoundedXmlWithLease(subPath,out actualSubSha,out subLease);
                heldLeases.Add(subLease);
                if(!String.Equals(actualSubSha,sExpectedSha,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Unterjournal-Hash weicht ab vor Composite-Undo fuer Schritt "+i+" ("+sOp+").");
                childDocs[i]=subDoc;
                childPaths[i]=subPath;

                if(sOp=="import-record"){
                    string cid=orig.GetAttribute("createdReferenceId");
                    string jNewId=subDoc.GetAttribute("newReferenceId");
                    if(String.IsNullOrEmpty(cid)||!String.Equals(cid,jNewId,StringComparison.Ordinal))
                        throw new InvalidOperationException("ALTWERTKONFLIKT: Import-Referenz-ID im Composite-Journal stimmt nicht mit dem Import-Journal ueberein: "+cid);
                    bool anyLaterTouchedCid=touchedRefFullByLaterStep.Contains(cid)
                        ||touchedRefPersonsByLaterStep.Contains(cid)
                        ||touchedRefFieldsByLaterStep.Any(k=>k.StartsWith(cid+"|",StringComparison.Ordinal))
                        ||touchedRefRelsByLaterStep.Any(k=>k.StartsWith(cid+"|",StringComparison.Ordinal))
                        ||touchedRefTagsByLaterStep.Any(k=>k.StartsWith(cid+"|",StringComparison.Ordinal));
                    if(!anyLaterTouchedCid){
                        var refObj=p.References.FirstOrDefault(r=>r.Id.ToString()==cid);
                        if(refObj==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Zu entfernender importierter Titel fehlt: "+cid);
                        if(refObj.Quotations.Any()||refObj.Categories.Any()||refObj.Groups.Any()||refObj.Keywords.Any())
                            throw new InvalidOperationException("ALTWERTKONFLIKT: Importierter Titel wurde inzwischen ergaenzt (Zitate/Kategorien/Tags): "+cid);
                        VerifyImportedReferenceMatchesSnapshot(orig,preUndoSnap.DocumentElement,cid);
                    }
                    touchedRefFullByLaterStep.Add(cid);
                }else if(sOp=="apply-batch"){
                    // P1.2: Only a later full-ref removal or later edit to the SAME (refId, field) suppresses this field check (never a group/tag/relation step)!
                    foreach(XmlElement ch in subDoc.SelectNodes("change")){
                        string rid=ch.GetAttribute("id");
                        string fld=ch.GetAttribute("field");
                        string rfKey=rid+"|"+fld;
                        if(fld=="Title"&&ch.GetAttribute("implicitShortTitleRefreshed")=="true"&&(ch["beforeShortTitle"]==null||ch["afterShortTitle"]==null))
                            throw new InvalidOperationException("ALTWERTKONFLIKT: Unvollstaendige implizite Kurztitel-Belege im Composite-Journal fuer Titel "+rid);
                        if(!touchedRefFullByLaterStep.Contains(rid)&&!touchedRefFieldsByLaterStep.Contains(rfKey)){
                            var rObj=p.References.FirstOrDefault(x=>x.Id.ToString()==rid);
                            if(rObj==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Titel fuer Composite-Undo fehlt: "+rid);
                            if(CitaviMacro.Read(rObj,fld)!=CitaviMacro.ReadScalar(ch["after"]))
                                throw new InvalidOperationException("ALTWERTKONFLIKT: Feld "+fld+" an Titel "+rid+" wurde inzwischen geaendert.");
                            if(fld=="CitationKey"||fld=="ShortTitle"){
                                string expMode=ch.GetAttribute("afterUpdateType");
                                string curMode=fld=="CitationKey"?rObj.CitationKeyUpdateType.ToString():rObj.ShortTitleUpdateType.ToString();
                                if(!String.IsNullOrEmpty(expMode)&&curMode!=expMode)
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: "+fld+"-Modus an Titel "+rid+" wurde inzwischen geaendert.");
                            }
                            if(fld=="Title"&&ch.GetAttribute("implicitShortTitleRefreshed")=="true"&&!touchedRefFieldsByLaterStep.Contains(rid+"|ShortTitle")){
                                string expectedAtStep;
                                if(!reverseShortTitles.TryGetValue(rid,out expectedAtStep))expectedAtStep=CitaviMacro.Read(rObj,"ShortTitle");
                                if(rObj.ShortTitleUpdateType!=UpdateType.Automatic||expectedAtStep!=CitaviMacro.ReadScalar(ch["afterShortTitle"]))
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: Implizit aktualisierter Kurztitel (ShortTitle) an Titel "+rid+" wurde inzwischen geaendert.");
                            }
                        }
                        touchedRefFieldsByLaterStep.Add(rfKey);
                    }
                }else if(new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(sOp)){
                    var stepRefs=subDoc.SelectNodes("after/state/references/reference").Cast<XmlElement>().Select(x=>x.GetAttribute("id")).ToArray();
                    var ignTitles=new HashSet<string>(stepRefs.Where(rid=>touchedRefFieldsByLaterStep.Contains(rid+"|Title")),StringComparer.Ordinal);
                    VerifyPersonShortTitles(p,orig,"after",reverseShortTitles);
                    CitaviPeople.ValidateUndoPrecheck(p,subDoc,projectPath,sReqId,ignTitles,touchedSeriesRefsByLaterStep,touchedRefPersonsByLaterStep,touchedRefFullByLaterStep,touchedPersonIdsByLaterStep,touchedSeriesEditorIdsByLaterStep,laterTypeRefs,laterTypeRoles);
                    foreach(string rid in stepRefs)touchedRefPersonsByLaterStep.Add(rid);
                    foreach(XmlElement pn in subDoc.SelectNodes("after/state/persons/person"))touchedPersonIdsByLaterStep.Add(pn.GetAttribute("id"));
                    if(sOp=="merge-persons"){
                        foreach(XmlElement sn in subDoc.SelectNodes("after/state/series/series"))touchedSeriesEditorIdsByLaterStep.Add(sn.GetAttribute("id"));
                    }
                }else if((CitaviRelations.IsCatalogue(sOp)||new[]{"set-reference-periodical","set-reference-series","change-reference-type"}.Contains(sOp))){
                    var stepRefs=subDoc.SelectNodes("after/state/references/reference").Cast<XmlElement>().Select(x=>x.GetAttribute("id")).ToArray();
                    var rAfter=subDoc.SelectSingleNode("after/state") as XmlElement;
                    if(rAfter!=null){
                        foreach(XmlElement pNode in rAfter.SelectNodes("periodicals/periodical")){
                            string pid=pNode.GetAttribute("id");
                            var per=p.Periodicals.FirstOrDefault(x=>x.Id.ToString()==pid);
                            if(per==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Zeitschrift "+pid+" fehlt vor Relations-Undo.");
                            if((per.Name??"")!=pNode.GetAttribute("name")||(Convert.ToString(per.Issn,System.Globalization.CultureInfo.InvariantCulture)??"")!=pNode.GetAttribute("issn"))
                                throw new InvalidOperationException("ALTWERTKONFLIKT: Zeitschrift "+pid+" (Name/ISSN) wurde seit Relationsoperation veraendert.");
                        }
                        foreach(XmlElement sNode in rAfter.SelectNodes("seriesTitles/seriesTitle")){
                            string sid=sNode.GetAttribute("id");
                            var ser=p.SeriesTitles.FirstOrDefault(x=>x.Id.ToString()==sid);
                            if(ser==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Reihe "+sid+" fehlt vor Relations-Undo.");
                            if((ser.Name??"")!=sNode.GetAttribute("name"))
                                throw new InvalidOperationException("ALTWERTKONFLIKT: Reihe "+sid+" (Name) wurde seit Relationsoperation veraendert.");
                        }
                        foreach(XmlElement afterRef in rAfter.SelectNodes("references/reference")){
                            string targetId=afterRef.GetAttribute("id");
                            if(touchedRefFullByLaterStep.Contains(targetId))continue;
                            var rObj=p.References.FirstOrDefault(x=>x.Id.ToString()==targetId);
                            if(rObj==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Titel fuer Relations-Undo fehlt: "+targetId);
                            if(afterRef.HasAttribute("title")&&!touchedRefFieldsByLaterStep.Contains(targetId+"|Title")){
                                if((rObj.Title??"")!=afterRef.GetAttribute("title"))
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: Titeltext an Titel "+targetId+" wurde seit Relationsoperation veraendert.");
                            }
                            // A later type change of the same plan has set type and parent. It checks them itself.
                            bool laterTypeChange=touchedRefRelsByLaterStep.Contains(targetId+"|change-reference-type");
                            if(afterRef.HasAttribute("referenceType")&&!laterTypeChange){
                                string curRt=rObj.ReferenceType==null?"":rObj.ReferenceType.ReferenceTypeId.ToString();
                                if(curRt!=afterRef.GetAttribute("referenceType"))
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: Dokumenttyp an Titel "+targetId+" wurde seit Relationsoperation veraendert.");
                            }
                            if(afterRef.HasAttribute("parentReferenceId")&&!laterTypeChange){
                                string curPar=rObj.ParentReference==null?"":rObj.ParentReference.Id.ToString();
                                if(curPar!=afterRef.GetAttribute("parentReferenceId"))
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: Elterntitel an Titel "+targetId+" wurde seit Relationsoperation veraendert.");
                            }
                            if(afterRef.HasAttribute("periodicalId")&&!touchedRefRelsByLaterStep.Contains(targetId+"|set-reference-periodical")){
                                string curPer=rObj.Periodical==null?"":rObj.Periodical.Id.ToString();
                                string expPer=afterRef.GetAttribute("periodicalId");
                                if(String.IsNullOrEmpty(expPer)&&subDoc.HasAttribute("createdPeriodicalId"))expPer=subDoc.GetAttribute("createdPeriodicalId");
                                if(curPer!=expPer)throw new InvalidOperationException("ALTWERTKONFLIKT: Zeitschrift an Titel "+targetId+" wurde inzwischen geaendert.");
                            }
                            if(sOp=="set-reference-series"&&!touchedRefRelsByLaterStep.Contains(targetId+"|set-reference-series")){
                                string curSer=rObj.SeriesTitle==null?"":rObj.SeriesTitle.Id.ToString();
                                string expSer=afterRef.HasAttribute("seriesTitleId")?afterRef.GetAttribute("seriesTitleId"):afterRef.GetAttribute("seriesId");
                                if(String.IsNullOrEmpty(expSer)&&subDoc.HasAttribute("createdSeriesTitleId"))expSer=subDoc.GetAttribute("createdSeriesTitleId");
                                if(curSer!=expSer)throw new InvalidOperationException("ALTWERTKONFLIKT: Reihe an Titel "+targetId+" wurde inzwischen geaendert.");
                                if(afterRef.HasAttribute("seriesTitleName")){
                                    string curSerName=rObj.SeriesTitle==null?"":(rObj.SeriesTitle.Name??"");
                                    if(curSerName!=afterRef.GetAttribute("seriesTitleName"))
                                        throw new InvalidOperationException("ALTWERTKONFLIKT: Reihenname an Titel "+targetId+" wurde inzwischen geaendert.");
                                }
                            }
                            if(afterRef.HasAttribute("childCount")){
                                // Subtract what later steps of this same composite changed (they are undone before this step): imported contributions and type changes.
                                int laterChildren;laterChildDelta.TryGetValue(targetId,out laterChildren);
                                string liveChildCount=(p.References.Count(x=>x.ParentReference!=null&&x.ParentReference.Id==rObj.Id&&!touchedRefFullByLaterStep.Contains(x.Id.ToString()))-laterChildren).ToString(System.Globalization.CultureInfo.InvariantCulture);
                                if(liveChildCount!=afterRef.GetAttribute("childCount"))
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: Anzahl der Beitraege (childCount) an Titel "+targetId+" wurde inzwischen geaendert.");
                            }
                        }
                    }
                    if(sOp=="change-reference-type")foreach(XmlElement r in subDoc.SelectNodes("after/state/references/reference")){
                        string changedId=r.GetAttribute("id");
                        var old=(XmlElement)subDoc.SelectSingleNode("before/state/references/reference[@id='"+changedId+"']");
                        var live=touchedRefFullByLaterStep.Contains(changedId)?null:p.References.First(x=>x.Id.ToString()==changedId);
                        foreach(string role in new[]{"Authors","Editors","Collaborators"}){
                            if(!r.HasAttribute(role))continue;
                            if(live!=null&&!touchedRefPersonsByLaterStep.Contains(changedId)&&!laterTypeRoles.Contains(changedId+"|"+role)){
                                var people=role=="Authors"?live.Authors:role=="Editors"?live.Editors:live.Collaborators;
                                if(String.Join(",",people.Select(x=>x.Id.ToString()))!=r.GetAttribute(role))
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: Personenrolle "+role+" an Titel "+changedId+" wurde seit dem Typwechsel geaendert.");
                            }
                            if(old==null||old.GetAttribute(role)!=r.GetAttribute(role))laterTypeRoles.Add(changedId+"|"+role);
                        }
                        laterTypeRefs.Add(changedId);
                    }
                    if(sOp=="change-reference-type")foreach(string side in new[]{"before","after"})foreach(XmlElement r in subDoc.SelectNodes(side+"/state/references/reference[@parentReferenceId!='']")){
                        string parentId=r.GetAttribute("parentReferenceId");int count;
                        laterChildDelta.TryGetValue(parentId,out count);laterChildDelta[parentId]=count+(side=="after"?1:-1);
                    }
                    foreach(string rid in stepRefs){
                        touchedRefRelsByLaterStep.Add(rid+"|"+sOp);
                        if(sOp=="set-reference-series")touchedSeriesRefsByLaterStep.Add(rid);
                    }
                    if(sOp=="set-reference-series"){
                        bool childAdded;
                        do{childAdded=false;foreach(var r in p.References)if(r.ParentReference!=null&&touchedSeriesRefsByLaterStep.Contains(r.ParentReference.Id.ToString()))childAdded=touchedSeriesRefsByLaterStep.Add(r.Id.ToString())||childAdded;}while(childAdded);
                    }
                }else if(new[]{"create-categories","assign-categories-batch","assign-groups","assign-keywords"}.Contains(sOp)){
                    if(sOp=="create-categories"){
                        var createdIds=subDoc.SelectNodes("created").Cast<XmlElement>().Select(x=>x.GetAttribute("id")).ToArray();
                        if(!createdIds.Any(cid=>touchedCatsByLaterStep.Contains(cid))){
                            CitaviOrganizeStyle.ValidateUndoOrganize(p,subPath,MaxCategoryActions(),MaxAffectedReferences());
                        }
                        foreach(string cid in createdIds)touchedCatsByLaterStep.Add(cid);
                    }else{
                        // P1: Validate each assignment row independently using journal's exact afterIds/beforeIds in exact order + verify restore targets exist!
                        var asgnRows=subDoc.SelectNodes("assignment").Cast<XmlElement>().ToArray();
                        foreach(var asgn in asgnRows){
                            string rid=asgn.GetAttribute("referenceId");
                            foreach(string bid in SplitCsv(asgn.GetAttribute("beforeIds"))){
                                bool exists=sOp=="assign-groups"
                                    ?p.Groups.Any(g=>g.Id.ToString()==bid)
                                    :(sOp=="assign-categories-batch"
                                        ?preUndoCatIds.Contains(bid)
                                        :p.Keywords.Any(k=>k.Id.ToString()==bid));
                                if(!exists)throw new InvalidOperationException("ALTWERTKONFLIKT: Ziel-Entitaet "+bid+" fuer "+sOp+"-Undo existiert nicht mehr.");
                            }
                            if(!touchedRefFullByLaterStep.Contains(rid)&&!touchedRefTagsByLaterStep.Contains(rid+"|"+sOp)){
                                var rObj=p.References.FirstOrDefault(x=>x.Id.ToString()==rid);
                                if(rObj==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Titel fuer "+sOp+"-Undo fehlt: "+rid);
                                string[] curIds=sOp=="assign-groups"
                                    ?rObj.Groups.Select(g=>g.Id.ToString()).ToArray()
                                    :(sOp=="assign-categories-batch"
                                        ?rObj.Categories.Select(ct=>ct.Id.ToString()).ToArray()
                                        :rObj.Keywords.Select(k=>k.Id.ToString()).ToArray());
                                string[] expIds=SplitCsv(asgn.GetAttribute("afterIds"));
                                if(!curIds.SequenceEqual(expIds))
                                    throw new InvalidOperationException("ALTWERTKONFLIKT: Zuordnung ("+sOp+") an Titel "+rid+" wurde inzwischen geaendert.");
                            }
                            touchedRefTagsByLaterStep.Add(rid+"|"+sOp);
                            if(sOp=="assign-categories-batch"){
                                foreach(string cid in SplitCsv(asgn.GetAttribute("afterIds")))touchedCatsByLaterStep.Add(cid);
                                foreach(string cid in SplitCsv(asgn.GetAttribute("beforeIds")))touchedCatsByLaterStep.Add(cid);
                            }
                        }
                    }
                }
            }

            var jDoc=Doc("<compositeJournal schema='1'/>");
            var jRoot=jDoc.DocumentElement;
            jRoot.SetAttribute("operation","undo-composite");
            jRoot.SetAttribute("requestId",c.GetAttribute("requestId"));
            jRoot.SetAttribute("undoRequestId",c.GetAttribute("undoRequestId"));
            jRoot.SetAttribute("projectKey",p.Key??"");
            jRoot.SetAttribute("projectPath",projectPath);
            jRoot.SetAttribute("state","started");
            CitaviMacro.AtomicSave(jDoc,newJournalPath);
            var doneSteps=new List<XmlElement>();
            try{
                for(int i=oldSteps.Length-1;i>=0;i--){
                    guard();
                    var orig=oldSteps[i];
                    string sOp=orig.GetAttribute("operation");
                    string sReqId=orig.GetAttribute("requestId");
                    string sTok=orig.GetAttribute("session");
                    var stepBefore=stepCapture();
                    string beforeHash=CloudWriteSafety.SnapshotHash(stepBefore.DocumentElement);
                    string removedRefId="";
                    XmlElement uCmd=null,uReply=null;
                    // P1.1: Durably record current undo step as started BEFORE mutating SDK!
                    var jStep=jDoc.CreateElement("step");
                    jStep.SetAttribute("index",i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    jStep.SetAttribute("operation","undo-"+sOp);
                    jStep.SetAttribute("origRequestId",sReqId);
                    jStep.SetAttribute("beforeSnapshotHash",beforeHash);
                    jStep.SetAttribute("state","started");
                    jRoot.AppendChild(jStep);
                    CitaviMacro.AtomicSave(jDoc,newJournalPath);

                    if(sOp=="import-record"){
                        string cid=orig.GetAttribute("createdReferenceId");
                        var refObj=p.References.FirstOrDefault(r=>r.Id.ToString()==cid);
                        if(refObj==null)throw new InvalidOperationException("Zu entfernender importierter Titel fehlt: "+cid);
                        // Re-verify right before removal (in case an earlier reverse step touched it)
                        VerifyImportedReferenceMatchesSnapshot(orig,stepBefore.DocumentElement,cid);
                        jStep.SetAttribute("removedReferenceId",cid);
                        CitaviMacro.AtomicSave(jDoc,newJournalPath);
                        p.References.Remove(refObj);
                        removedRefId=cid;
                    }else{
                        string undoOp=sOp=="apply-batch"?"undo":(new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(sOp)?"undo-persons":((CitaviRelations.IsCatalogue(sOp)||new[]{"set-reference-periodical","set-reference-series","change-reference-type"}.Contains(sOp))?"undo-relations":"undo-organize"));
                        uCmd=Doc("<command/>").DocumentElement;
                        uCmd.SetAttribute("operation",undoOp);
                        uCmd.SetAttribute("requestId",Guid.NewGuid().ToString("N"));
                        uCmd.SetAttribute("originalSessionToken",sTok);
                        uCmd.SetAttribute("undoRequestId",sReqId);
                        VerifyPersonShortTitles(p,orig,"after");
                        uReply=await dispatchStep(uCmd);
                        if(uReply==null||uReply.GetAttribute("ok")!="true"){
                            string errText=uReply!=null&&uReply["error"]!=null?uReply["error"].InnerText:"Composite-Undo-Schritt fehlgeschlagen.";
                            throw new InvalidOperationException("Composite-Undo Schritt "+i+" ("+sOp+") fehlgeschlagen: "+errText);
                        }
                    }
                    guard();
                    var stepAfter=stepCapture();
                    string afterHash=CloudWriteSafety.SnapshotHash(stepAfter.DocumentElement);
                    // P0.1: Run full-section VerifyCheckpointDiff for EVERY undo step BEFORE setting stepDiffVerified="true"!
                    if(sOp=="import-record"){
                        VerifyImportUndoFullSections(orig,stepBefore.DocumentElement,stepAfter.DocumentElement,removedRefId);
                    }else{
                        var synthUndo=Doc("<writePlan schema='1'><before/><command/></writePlan>").DocumentElement;
                        synthUndo.SetAttribute("projectKey",p.Key??"");
                        synthUndo.SetAttribute("projectPath",projectPath);
                        synthUndo.SetAttribute("projectName",p.Name??"");
                        synthUndo.SetAttribute("originSession",token);
                        synthUndo["before"].AppendChild(CopyElement(synthUndo.OwnerDocument,stepBefore.DocumentElement));
                        foreach(XmlAttribute a in uCmd.Attributes)synthUndo["command"].SetAttribute(a.Name,a.Value);
                        VerifyCheckpointDiff(p,synthUndo,stepBefore.DocumentElement,stepAfter.DocumentElement,uReply,runtimeRoot,false,token);
                        VerifyPersonShortTitles(p,orig,"before");
                    }
                    if(uReply!=null&&uReply.GetAttribute("remainingSeriesTitleId")!=""){
                        string named=result.GetAttribute("remainingSeriesTitleIds");
                        result.SetAttribute("remainingSeriesTitleIds",(named==""?"":named+",")+uReply.GetAttribute("remainingSeriesTitleId"));
                    }
                    if(uReply!=null&&uReply.GetAttribute("removedSeriesTitleId")!=""){
                        string named=result.GetAttribute("removedSeriesTitleIds");
                        result.SetAttribute("removedSeriesTitleIds",(named==""?"":named+",")+uReply.GetAttribute("removedSeriesTitleId"));
                    }
                    jStep.SetAttribute("afterSnapshotHash",afterHash);
                    jStep.SetAttribute("stepDiffVerified","true");
                    jStep.SetAttribute("state","applied");
                    if(!String.IsNullOrEmpty(removedRefId))jStep.SetAttribute("removedReferenceId",removedRefId);
                    doneSteps.Add(jStep);
                    CitaviMacro.AtomicSave(jDoc,newJournalPath);
                }
                jRoot.SetAttribute("state","applied");
                CitaviMacro.AtomicSave(jDoc,newJournalPath);
                result.SetAttribute("journal",newJournalPath);
                result.SetAttribute("stepsUndone",doneSteps.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                // Persons, publishers, periodicals and series the import created stay. They may be in use elsewhere, so name them.
                var last=stepCapture().DocumentElement;
                var remaining=oldSteps.SelectMany(x=>x.SelectNodes("importedSnapshot/createdEntities/entity").Cast<XmlElement>())
                    .Where(x=>EntityElements(last,x.GetAttribute("section"),x.GetAttribute("section")=="SeriesTitles"?"SeriesTitle":x.GetAttribute("section").TrimEnd('s'),x.GetAttribute("section")).ContainsKey(x.GetAttribute("id")))
                    .Select(x=>x.GetAttribute("section")+":"+x.GetAttribute("id")).ToArray();
                if(remaining.Length!=0)result.SetAttribute("remainingImportedEntities",String.Join(",",remaining));
                foreach(var jStep in doneSteps)result.AppendChild(result.OwnerDocument.ImportNode(jStep,true));
            }catch(Exception undoEx){
                jRoot.SetAttribute("state","partial-failure");
                jRoot.SetAttribute("stepsUndone",doneSteps.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                jRoot.SetAttribute("error",undoEx.GetBaseException().Message);
                CitaviMacro.AtomicSave(jDoc,newJournalPath);
                throw;
            }
        }finally{
            foreach(var fs in heldLeases){try{fs.Dispose();}catch{}}
        }
    }
    static void ValidateBeforeApply(Project p,XmlElement plan,string runtimeRoot,string projectPath){
        string op=plan["command"].GetAttribute("operation");
        if(op=="import-record")CitaviPdfImport.ValidateBeforeMutation(p,plan["command"],CitaviMacro.ImportSourceRoot,runtimeRoot,projectPath);
        else if(op=="composite-plan"){
            foreach(XmlElement st in plan["command"].SelectNodes("step"))
                if(st.GetAttribute("operation")=="import-record")CitaviPdfImport.ValidateBeforeMutation(p,st,null,runtimeRoot,projectPath);
        }
        else if(op=="remove-attachment"){Reference r;Location l;string uri;CitaviMacro.ValidateRemoveAttachment(p,plan["command"]["attachment"],out r,out l,out uri);}
    }
    internal const int MaxImportBatch=10;
    // The order without its own number. Two orders with the same value do exactly the same.
    static string OrderHash(XmlElement order){
        var x=Doc("<order/>").DocumentElement;x.SetAttribute("operation",order.GetAttribute("operation"));
        foreach(XmlElement e in order.SelectNodes("*"))x.AppendChild(CopyElement(x.OwnerDocument,e));
        return Hash(x);
    }
    // Shows the plan that runs next and waits for the answer, if the person wants to be asked. An import from a batch that was already announced needs no second answer.
    static async System.Threading.Tasks.Task<string> Confirm(Project p,XmlElement command,XmlElement plan,string hash,string projectPath,string runtimeRoot,CloudWriteSafety safety,WriteApproval approval){
        int seconds=WriteApproval.Seconds(command);var order=plan["command"];bool ask=approval.Asks(order);
        if(command.SelectNodes("importBatch").Count>1)throw new InvalidOperationException("Mehrdeutiger Importstapel.");
        var following=command["importBatch"]==null?new XmlElement[0]:command["importBatch"].SelectNodes("*").Cast<XmlElement>().ToArray();
        if(following.Length==0&&order.GetAttribute("operation")=="import-record"&&approval.Covers(OrderHash(order),safety.PlanId)){
            approval.Applied(plan.GetAttribute("id"));return ask?"batch":"";
        }
        if(!ask)approval.RequireOpen();
        if(following.Length>0){
            if(order.GetAttribute("operation")!="import-record"||following.Length>=MaxImportBatch||following.Any(x=>x.Name!="proposal"||x.GetAttribute("operation")!="import-record"))
                throw new InvalidOperationException("Ein Stapel besteht aus 2 bis "+MaxImportBatch+" Importen.");
            foreach(var x in following)CitaviPdfImport.ValidateBeforeMutation(p,x,CitaviMacro.ImportSourceRoot,runtimeRoot,projectPath);
        }
        if(ask)using(var view=ViewPlan(p,plan,hash,projectPath,runtimeRoot,following))await approval.Require(view,seconds);
        else approval.End();
        approval.Start(following.Select(OrderHash));approval.Applied(plan.GetAttribute("id"));
        return ask?"user":"";
    }
    public static async System.Threading.Tasks.Task Apply(Project p,XmlElement command,XmlElement result,CloudWriteSafety safety,bool writes,string projectPath,Func<XmlDocument> snapshot,Func<XmlElement,System.Threading.Tasks.Task<XmlElement>> native,Action guard,string sessionToken,string runtimeRoot=null,Func<string> lastSnapshotPath=null,Action onMutationAttempted=null,WriteApproval approval=null){
        if(!writes||safety==null||guard==null||snapshot==null||native==null)throw new InvalidOperationException("Schreibfreigabe oder Sicherheitsbindung fehlt.");guard();
        if(command.SelectNodes("writePlan").Count!=1||command.SelectNodes("archiveEvidence").Count>1)throw new InvalidOperationException("Genau ein Plan und hoechstens ein Archivbeleg erforderlich.");var plan=command["writePlan"];string hash=command.GetAttribute("planSha256");ValidateCore(p,plan,projectPath,hash,runtimeRoot,false,safety);safety.RequirePreparedPlan(plan.GetAttribute("originSession"),plan.GetAttribute("preparationRequestId"),hash);safety.ScanReceipts();
        DateTime applyNow=UtcNow();
        XmlElement applyProof=command["archiveEvidence"];
        bool exactBeforeArchive=applyProof!=null&&applyProof.GetAttribute("snapshotSha256")==Hash(SnapshotNode(plan));
        bool requireExactArchive=plan["command"].GetAttribute("operation")=="remove-attachment";
        bool useAnchorLease=false;
        if(requireExactArchive){
            if(!exactBeforeArchive)throw new InvalidOperationException("remove-attachment erfordert einen frischen, exakten Archivbeleg des aktuellen Standes.");
        }else if(applyProof==null){
            if(!safety.HasValidArchiveAnchor(applyNow,false))throw new InvalidOperationException("Gepruefter passender Archivbeleg fehlt.");
            applyProof=safety.BuildAnchoredArchiveEvidenceElement(command.OwnerDocument,p.Name??"");
            useAnchorLease=true;
        }else if(!exactBeforeArchive){
            useAnchorLease=safety.MatchesValidArchiveAnchor(applyProof,applyNow,false);
        }
        using(SourceJournalLease(plan,runtimeRoot))
        using(useAnchorLease?ArchiveAnchorLease(applyProof,plan,applyNow,false):ArchiveLease(applyProof,plan,applyNow,runtimeRoot)){
            var current=snapshot();if(CloudWriteSafety.SnapshotHash(current.DocumentElement)!=CloudWriteSafety.SnapshotHash(SnapshotNode(plan)))throw new InvalidOperationException("Plan-Ausgangsstand ist veraltet; kein Auftrag versandt.");
            string confirmation="";
            if(approval!=null){
                // Everything that can refuse the plan without a change runs before the question, so that nobody confirms a plan that cannot run.
                if(!safety.InitialPlanBinding){safety.RequireMutation();if(!safety.StandsAtCheckpoint(current))safety.RequireSnapshot(current);}
                safety.RequireUntried(plan.GetAttribute("id"));guard();ValidateBeforeApply(p,plan,runtimeRoot,projectPath);
                confirmation=await Confirm(p,command,plan,hash,projectPath,runtimeRoot,safety,approval);
                if(confirmation=="user"){
                    // Time has passed. Permission, archive and project must still be the ones the answer was given for.
                    guard();RequireArchiveFreshness(applyProof,UtcNow(),false);
                    current=snapshot();if(CloudWriteSafety.SnapshotHash(current.DocumentElement)!=CloudWriteSafety.SnapshotHash(SnapshotNode(plan)))throw new InvalidOperationException("Das Projekt hat sich während der Bestätigung geändert. Nichts geändert; neuen Plan vorbereiten.");
                }
            }
            if(safety.InitialPlanBinding){var first=Comparison(p,projectPath,plan.GetAttribute("id"),SnapshotDocument(SnapshotNode(plan)));safety.BindPlan(first,Hash(first.DocumentElement));safety.Compare(current);}
            safety.RequireMutation();safety.RequireSnapshot(current);guard();
            // v0.6.9: Run side-effect-free pre-mutation validation BEFORE recording any mutation attempt!
            ValidateBeforeApply(p,plan,runtimeRoot,projectPath);
            if(exactBeforeArchive)safety.RecordArchiveAnchor(applyProof,Hash(SnapshotNode(plan)));
            if(onMutationAttempted!=null)onMutationAttempted();
            string stored=safety.StoreAttempt(plan,applyProof,hash);result.SetAttribute("planJournal",stored);result.SetAttribute("planSha256",hash);
            if(confirmation!="")result.SetAttribute("confirmation",confirmation);
            string opName=plan["command"].GetAttribute("operation");
            string nativeReqId=plan["command"].GetAttribute("requestId");
            bool nativeSucceeded=false;
            XmlElement nativeReply=null;
            Exception caught=null;
            try{
                var c=Doc("<command/>").DocumentElement;foreach(XmlAttribute a in plan["command"].Attributes)c.SetAttribute(a.Name,a.Value);foreach(XmlElement e in plan["command"].SelectNodes("*"))c.AppendChild(CopyElement(c.OwnerDocument,e));c.SetAttribute("writePlanSha256",hash);
                XmlElement reply;
                activeApplyArchiveEvidence=applyProof;
                try{reply=await native(c);}finally{activeApplyArchiveEvidence=null;}
                nativeReply=reply;
                if((opName=="change-reference-type"||opName=="composite-plan"||opName=="undo-composite")&&reply!=null&&reply.GetAttribute("ok")=="false"){
                    string inner=reply.GetAttribute("innerError");
                    if(String.IsNullOrEmpty(inner)&&reply["error"]!=null)inner=reply["error"].InnerText;
                    string rollback=reply.GetAttribute("compositeRollback");
                    result.SetAttribute("nativeRequestId",nativeReqId);
                    if(opName=="composite-plan"&&(rollback=="verified"||rollback=="rollback-failed"))result.SetAttribute("compositeRollback",rollback);
                    if(opName=="composite-plan"&&reply.HasAttribute("compositeSteps"))result.SetAttribute("compositeSteps",reply.GetAttribute("compositeSteps"));
                    if(!String.IsNullOrEmpty(inner)){
                        result.SetAttribute("innerError",inner);
                        throw new InvalidOperationException(inner);
                    }
                }
                if(CloudUpload(projectPath,c)&&reply!=null){result.SetAttribute("sdkUploadSaveCount",reply.GetAttribute("sdkUploadSaveCount"));result.SetAttribute("uploadOutcome",reply.GetAttribute("ok")=="true"?"sdk-reported":"unknown-after-plan-attempt");}
                if(reply==null||reply.GetAttribute("ok")!="true")throw new InvalidOperationException("Planauftrag fehlgeschlagen oder Ausgang unbekannt; nicht wiederholen. Einzelantwort/Journale pruefen.");
                nativeSucceeded=true;
                bool upload=CloudUpload(projectPath,c);string expectedSaves=c.SelectNodes("record/file").Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if(upload&&reply.GetAttribute("sdkUploadSaveCount")!=expectedSaves)throw new InvalidOperationException("Upload-Save-Nachweis fehlt; kein weiterer Schreibauftrag.");
                if(upload)result.SetAttribute("uploadOutcome","completed-sdk-observed");
                guard();var after=snapshot();
                string afterFile=lastSnapshotPath==null?null:lastSnapshotPath();
                bool reordered=false;
            string createdRefId=VerifyCheckpointDiff(p,plan,SnapshotNode(plan),after.DocumentElement,reply,runtimeRoot,false,sessionToken,delegate{reordered=true;});
                // P1-1: Anchor finished native journal SHA-256 in independent CloudWriteSafety attempt record!
                string jPath=NativeJournalPathForOp(runtimeRoot,sessionToken,opName,nativeReqId);
                string jSha=String.IsNullOrEmpty(jPath)?"":CitaviPdfImport.Hash(jPath);
                // P2-5: Propagate diffVerified / highlightDiffVerified to BOTH outer result and durable safety attempt!
                string diffVer="";
                if(reply.GetAttribute("diffVerified")=="false")diffVer="false";
                if(reply.GetAttribute("highlightDiffVerified")=="false"&&diffVer=="")diffVer="partial-highlight-unexported";
                // Both values are always sent. A missing value means unknown, never confirmed.
                foreach(string name in new[]{"diffVerified","highlightDiffVerified"})result.SetAttribute(name,reply.GetAttribute(name)=="false"?"false":"true");
                var checkpoint=Comparison(p,projectPath,plan.GetAttribute("id"),after);
                safety.CompleteAttempt(plan.GetAttribute("id"),hash,checkpoint,after,upload?expectedSaves:"",createdRefId,nativeReqId,jPath,jSha,diffVer);
                if(String.IsNullOrEmpty(afterFile)&&!String.IsNullOrEmpty(runtimeRoot)&&!String.IsNullOrEmpty(sessionToken)){
                    string sessionDir=Path.Combine(CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root"),sessionToken);
                    if(Directory.Exists(sessionDir)){afterFile=Path.Combine(sessionDir,plan.GetAttribute("id")+".plan-checkpoint.xml");CitaviMacro.AtomicSave(after,afterFile);}
                }
                if(!String.IsNullOrEmpty(afterFile))result.SetAttribute("checkpointFile",afterFile);
                if(!String.IsNullOrEmpty(createdRefId))result.SetAttribute("createdReferenceIds",createdRefId);
                if(HasPdfUpload(c)&&reply["attachment"]!=null){
                var detail=result.OwnerDocument.CreateElement("attachment");
                foreach(string key in new[]{"locationId","sourceBytes","citaviBytes","sizeCheck"})
                    if(reply["attachment"].HasAttribute(key))detail.SetAttribute(key,reply["attachment"].GetAttribute(key));
                detail.SetAttribute("fileName",Path.GetFileName(c["record"]["file"].GetAttribute("source")));
                result.AppendChild(detail);
            }
            if(opName=="composite-plan"&&reply.HasAttribute("createdPeriodicalIds"))result.SetAttribute("createdPeriodicalIds",reply.GetAttribute("createdPeriodicalIds"));
            if(opName=="create-periodical")result.SetAttribute("createdPeriodicalId",reply.GetAttribute("createdPeriodicalId"));
            foreach(string name in new[]{"removedSeriesTitleId","removedSeriesTitleIds","remainingSeriesTitleId","remainingSeriesTitleIds","remainingImportedEntities"})if(reply.HasAttribute(name))result.SetAttribute(name,reply.GetAttribute(name));
            if(opName=="create-person")result.SetAttribute("createdPersonId",reply.GetAttribute("createdPersonId"));
            if(reply!=null&&reply.HasAttribute("seriesTitleId"))result.SetAttribute("seriesTitleId",reply.GetAttribute("seriesTitleId"));
                if(reply!=null&&reply.HasAttribute("seriesCreated"))result.SetAttribute("seriesCreated",reply.GetAttribute("seriesCreated"));
                result.SetAttribute("state",upload?"plan-completed-sdk-upload-saved-final-save-required":
                (reordered&&diffVer==""?"plan-target-verified-save-required":"plan-completed-sdk-not-saved"));result.SetAttribute("nativeRequestId",nativeReqId);result.SetAttribute("saveRequired","true");result.SetAttribute("remoteVerified","false");
            }catch(Exception ex){
                caught=ex;
            }
            if(caught!=null){
                bool rolledBackCleanly=false;
                XmlDocument verifiedPostRb=null;
                // P1-2, P0-3 & P1-1 (10.1-rc5): Compensate ONLY while live guard holds and with trusted in-memory nativeReply!
                if(nativeSucceeded&&!String.IsNullOrEmpty(runtimeRoot)&&!String.IsNullOrEmpty(sessionToken)){
                    string jPath=NativeJournalPathForOp(runtimeRoot,sessionToken,opName,nativeReqId);
                    string sDir=Path.Combine(CloudAttachmentUpload.LocalPath(runtimeRoot,"runtime root"),sessionToken);
                    string compState=await TryCompensateAfterDiffFailureAsync(p,opName,jPath,sDir,projectPath,SnapshotNode(plan),plan["command"],nativeReply,snapshot,guard);
                    result.SetAttribute("postDiffCompensation",compState);
                    if(compState=="compensated-verified"&&!safety.PermanentSaveBlocked&&plan.GetAttribute("sdkSaveDuringApply")!="true"){
                        try{
                            guard();
                            var postRb=snapshot();
                            if(CloudWriteSafety.SnapshotHash(postRb.DocumentElement)==CloudWriteSafety.SnapshotHash(SnapshotNode(plan))&&
                               CanonicalSection(postRb.DocumentElement,"ProjectUserSettings")==CanonicalSection(SnapshotNode(plan),"ProjectUserSettings")){
                                verifiedPostRb=postRb;
                                rolledBackCleanly=true;
                            }
                        }catch{}
                    }
                }else if(!nativeSucceeded&&(opName=="composite-plan"||opName=="change-reference-type")){
                    // Neither operation may fall through to generic rollback without its own verified receipt.
                    if(nativeReply!=null&&(opName=="change-reference-type"||nativeReply.GetAttribute("compositeRollback")=="verified")&&
                       !safety.PermanentSaveBlocked&&!safety.ComparisonRequired&&plan.GetAttribute("sdkSaveDuringApply")=="false"){
                        try{
                            guard();safety.RequireMutation();
                            var postRb=snapshot();
                            if(opName=="change-reference-type"?VerifyTypeRollback(plan,nativeReply,runtimeRoot,sessionToken,postRb.DocumentElement):VerifyCompositeRollback(plan,nativeReply,runtimeRoot,sessionToken,postRb.DocumentElement)){
                                guard();
                                RequireArchiveFreshness(applyProof,UtcNow(),false);
                                var checkpoint=Comparison(p,projectPath,plan.GetAttribute("id"),postRb);
                                safety.AdvanceRollbackCheckpoint(plan.GetAttribute("id"),hash,checkpoint,postRb);
                                verifiedPostRb=postRb;
                                rolledBackCleanly=true;
                            }
                        }catch{ /* Missing evidence, guard loss or persistence failure requires FailAttempt below. */ }
                    }
                }else if(!nativeSucceeded&&!safety.PermanentSaveBlocked&&plan.GetAttribute("sdkSaveDuringApply")!="true"&&opName!="add-pdf-highlight"&&opName!="undo-composite"){
                    try{
                        guard();
                        bool nativeJournalClean=true;
                        string failedJPath=NativeJournalPathForOp(runtimeRoot,sessionToken,opName,nativeReqId);
                        if(!String.IsNullOrEmpty(failedJPath)&&File.Exists(failedJPath)){
                            var fj=CitaviMacro.LoadXml(failedJPath).DocumentElement;
                            string fState=fj.GetAttribute("state");
                            nativeJournalClean=fState=="rolled-back"||fState=="prepared";
                        }
                        if(nativeJournalClean){
                            var postRb=snapshot();
                            if(CloudWriteSafety.SnapshotHash(postRb.DocumentElement)==CloudWriteSafety.SnapshotHash(SnapshotNode(plan))&&
                               CanonicalSection(postRb.DocumentElement,"ProjectUserSettings")==CanonicalSection(SnapshotNode(plan),"ProjectUserSettings")){
                                verifiedPostRb=postRb;
                                rolledBackCleanly=true;
                            }
                        }
                    }catch{}
                }
                if(rolledBackCleanly&&verifiedPostRb!=null){
                    // Verified rollback checkpoints have already been bound and compared.
                    safety.RollbackPreservingBaseline(plan.GetAttribute("id"),hash);
                    result.SetAttribute("rolledBackCleanly","true");
                    result.SetAttribute("state","plan-rolled-back-clean");
                }else{
                    safety.FailAttempt(plan.GetAttribute("id"),hash);
                    result.SetAttribute("state","plan-failed-or-unknown");
                }
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(caught).Throw();
            }
        }
    }
    public static IDisposable BeginSave(Project p,CloudWriteSafety safety,string hash,Func<XmlDocument> snapshot,string runtimeRoot=null,XmlElement renewedArchiveEvidence=null){
        if(safety==null)throw new InvalidOperationException("Sicherheitsbindung fehlt.");safety.RequireMutation();var stored=safety.PendingSave(hash);var root=stored.DocumentElement;var plan=root["writePlan"];ValidateCore(p,plan,plan.GetAttribute("projectPath"),hash,runtimeRoot,true,safety);var currentSnapshot=snapshot();
        try{
            safety.RequireSaveSnapshot(currentSnapshot);
        }
        catch{safety.FailAttempt(plan.GetAttribute("id"),hash);throw;}
        // P1-7 (1.0.0): Project content matches the applied checkpoint. A non-UI ProjectUserSettings drift
        // (e.g. CitationStyleId) rejects BEFORE mutation without calling FailAttempt so save_pending and the archive anchor stay intact.
        XmlElement cpSnap=safety.StoredCheckpointSnapshot();
        string pusDiff;
        if(cpSnap!=null&&TryFindUserSettingsDiff(cpSnap,currentSnapshot.DocumentElement,out pusDiff))
            throw new InvalidOperationException("ProjectUserSettings wurden zwischen Apply und Save unerwartet veraendert: "+pusDiff);
        try{
            VerifyLegacySaveCheckpoint(p,root,runtimeRoot,currentSnapshot.DocumentElement);
            VerifySaveReferenceIds(plan,root,currentSnapshot.DocumentElement,runtimeRoot);
        }
        catch{safety.FailAttempt(plan.GetAttribute("id"),hash);throw;}
        bool referenceSetChanged=!ReferenceIds(currentSnapshot.DocumentElement).SetEquals(ReferenceIds(SnapshotNode(plan)));
        DateTime now=UtcNow();
        bool useAnchorForSave=renewedArchiveEvidence==null&&safety.MatchesValidArchiveAnchor(root["archiveEvidence"],now,true);
        if(referenceSetChanged&&renewedArchiveEvidence==null&&!useAnchorForSave)
            throw new InvalidOperationException("Titelmenge wurde geaendert; vor dem finalen Save ist ein frisch gepruefter Archivbeleg fuer den aktuellen Nachherstand erforderlich.");
        XmlElement storedCheckpoint=renewedArchiveEvidence!=null?safety.StoredCheckpointSnapshot():null;
        // P2-1 (10.1-rc4): For RAM-only plans (sdkSaveDuringApply="false") with identical reference IDs (e.g. convert-commentary),
        // the pre-save Cloud archive still contains plan/before types/links while archiveEvidence/@snapshotSha256 binds to the checkpoint (matching Pruefe-Planarchiv.ps1:91-95).
        bool ramOnlySameRefs=plan.GetAttribute("sdkSaveDuringApply")=="false"&&!referenceSetChanged;
        XmlElement archiveContentSnap=ramOnlySameRefs?SnapshotNode(plan):currentSnapshot.DocumentElement;
        IDisposable lease=renewedArchiveEvidence!=null
            ?ArchiveLeaseForSnapshot(renewedArchiveEvidence,plan,currentSnapshot.DocumentElement,now,true,storedCheckpoint,archiveContentSnap,runtimeRoot)
            :(useAnchorForSave
                ?ArchiveAnchorLease(root["archiveEvidence"],plan,now,true)
                :ArchiveLeaseForSnapshot(root["archiveEvidence"],plan,SnapshotNode(plan),now,true,null,SnapshotNode(plan),runtimeRoot));
        if(renewedArchiveEvidence!=null)safety.RecordArchiveAnchor(renewedArchiveEvidence,renewedArchiveEvidence.GetAttribute("snapshotSha256"));
        try{safety.MarkSaveAttempt(hash,renewedArchiveEvidence,currentSnapshot.DocumentElement.GetAttribute("Changeset"));return lease;}catch{lease.Dispose();throw;}
    }
    public static void FinishSave(Project p,CloudWriteSafety safety,string projectPath,string hash,XmlDocument snapshot){var checkpoint=Comparison(p,projectPath,safety.PlanId,snapshot);safety.SaveCompleted(hash,checkpoint,snapshot);}
    static string NormalizeImportDoi(string value){
        string s=NormalizeImportName(value).ToLowerInvariant();
        foreach(string pfx in new[]{"https://doi.org/","http://doi.org/","https://dx.doi.org/","http://dx.doi.org/","doi:"}){
            if(s.StartsWith(pfx,StringComparison.Ordinal)){s=s.Substring(pfx.Length).Trim();break;}
        }
        return s;
    }
    static string NormalizeImportTitleKey(string value){
        string s=NormalizeImportName(value).ToLowerInvariant();
        return System.Text.RegularExpressions.Regex.Replace(s,@"\s+"," ");
    }
    static string NormalizeImportDate(string value){
        string s=(value??"").Trim();
        if(s.Length==0)return "";
        DateTime dt;
        string[] formats={"yyyy-MM-dd","dd.MM.yyyy","d.M.yyyy","dd.MM.yy","d.M.yy"};
        if(DateTime.TryParseExact(s,formats,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out dt))
            return dt.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        return s;
    }
    static string VerifyBlockedImportStateInSnapshot(CloudWriteSafety safety,XmlElement currentSnapshot){
        XmlDocument attempt=safety.TryGetActiveAttempt();
        if(attempt==null||attempt.DocumentElement==null)return "no-active-attempt";
        var wp=attempt.DocumentElement["writePlan"];
        string attemptPlanId=(wp!=null?wp.GetAttribute("id"):"")??"";
        if(String.IsNullOrEmpty(attemptPlanId))attemptPlanId=attempt.DocumentElement.GetAttribute("planId")??"";
        var cmd=wp==null?null:wp["command"];
        if(cmd==null||(!HasImportRecord(cmd)))return "not-import-record";
        var records=cmd.GetAttribute("operation")=="composite-plan"
            ?cmd.SelectNodes("step[@operation='import-record']/record").Cast<XmlElement>().ToArray()
            :cmd.SelectNodes("record").Cast<XmlElement>().ToArray();
        if(records.Length==0)return "not-import-record";
        var snapRefs=ReferenceElements(currentSnapshot);
        var beforeSnapNode=wp==null?null:wp.SelectSingleNode("before/CitaviExchangeData") as XmlElement;
        var beforeRefIds=beforeSnapNode==null?new HashSet<string>(StringComparer.Ordinal):ReferenceIds(beforeSnapNode);
        string createdRefIdCsv=attempt.DocumentElement.GetAttribute("createdReferenceId")??"";
        string[] createdRefIdsArr=SplitCsv(createdRefIdCsv);
        var claimedMatchedIds=new HashSet<string>(StringComparer.Ordinal);
        bool anyPresent=false,anyAbsent=false,anyMetadataDiff=false;
        for(int ri=0;ri<records.Length;ri++){
            var record=records[ri];
            string existingId=record.GetAttribute("existingId");
            string plannedType=record.GetAttribute("type");
            var plannedFields=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(XmlElement field in record.SelectNodes("field")){
                string fname=field.GetAttribute("name");
                if(!String.IsNullOrEmpty(fname))plannedFields[fname]=field.InnerText;
            }
            string matchedId;
            if(!String.IsNullOrEmpty(existingId)){
                if(!snapRefs.ContainsKey(existingId))
                    throw new InvalidOperationException("Dauersperre bleibt aktiv: Zieltitel ("+existingId+") des blockierten Imports fehlt im aktuellen Stand (Plan "+attemptPlanId+").");
                matchedId=existingId;
                anyPresent=true;
            }else{
                var allowDespiteIds=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string rawDespite=record.GetAttribute("allowNewDespite")??"";
                foreach(string tok in rawDespite.Split(new[]{',',';',' ','\t','\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                    allowDespiteIds.Add(tok.Trim());
                string wantTitle;plannedFields.TryGetValue("Title",out wantTitle);wantTitle=NormalizeImportTitleKey(wantTitle??"");
                string wantIsbnRaw;plannedFields.TryGetValue("Isbn",out wantIsbnRaw);
                string wantIsbn=NormalizeImportIsbn(wantIsbnRaw??"");
                var wantIsbnKeys=CitaviPdfImport.IsbnKeys(wantIsbnRaw??"");
                string wantDoi;plannedFields.TryGetValue("Doi",out wantDoi);wantDoi=NormalizeImportDoi(wantDoi??"");
                string createdRefId=ri<createdRefIdsArr.Length?createdRefIdsArr[ri]:"";
                var matchedIds=new HashSet<string>(StringComparer.Ordinal);
                foreach(var kv in snapRefs){
                    if(allowDespiteIds.Contains(kv.Key))continue;
                    bool matchById=!String.IsNullOrEmpty(createdRefId)&&kv.Key==createdRefId;
                    if(!matchById&&beforeRefIds.Contains(kv.Key))continue;
                    XmlElement rEl=kv.Value;
                    string rTitle=NormalizeImportTitleKey(ExportedScalar(rEl,"Title"));
                    string rIsbnRaw=ExportedScalar(rEl,"Isbn","ISBN");
                    string rIsbn=NormalizeImportIsbn(rIsbnRaw);
                    var rIsbnKeys=CitaviPdfImport.IsbnKeys(rIsbnRaw);
                    string rDoi=NormalizeImportDoi(ExportedScalar(rEl,"Doi","DOI"));
                    bool matchByIsbn=(wantIsbnKeys.Count>0&&rIsbnKeys.Count>0&&wantIsbnKeys.Overlaps(rIsbnKeys))||(!String.IsNullOrEmpty(wantIsbn)&&!String.IsNullOrEmpty(rIsbn)&&rIsbn==wantIsbn);
                    bool matchByDoi=!String.IsNullOrEmpty(wantDoi)&&!String.IsNullOrEmpty(rDoi)&&rDoi==wantDoi;
                    bool isbnConflict=!String.IsNullOrEmpty(wantIsbn)&&!String.IsNullOrEmpty(rIsbn)&&!matchByIsbn;
                    bool doiConflict=!String.IsNullOrEmpty(wantDoi)&&!String.IsNullOrEmpty(rDoi)&&!matchByDoi;
                    bool matchByTitle=!isbnConflict&&!doiConflict&&!String.IsNullOrEmpty(wantTitle)&&rTitle==wantTitle;
                    if(matchById||matchByTitle||matchByIsbn||matchByDoi)matchedIds.Add(kv.Key);
                }
                if(matchedIds.Count>1)
                    throw new InvalidOperationException("Dauersperre bleibt aktiv: Importierter Titel ist mehrfach im Projekt vorhanden ("+matchedIds.Count+" Treffer / moegliche Dublette, Plan "+attemptPlanId+"); zuerst in Citavi bereinigen.");
                if(matchedIds.Count==0){anyAbsent=true;continue;}
                anyPresent=true;
                matchedId=matchedIds.First();
            }
            if(!claimedMatchedIds.Add(matchedId))
                throw new InvalidOperationException("Dauersperre bleibt aktiv: Mehrere Import-Datensaetze zeigen auf denselben Titel ("+matchedId+", Plan "+attemptPlanId+").");
            XmlElement matchedRef=snapRefs[matchedId];
            if(!String.IsNullOrEmpty(plannedType)&&ExportedScalar(matchedRef,"ReferenceType")!=plannedType)
                throw new InvalidOperationException("Dauersperre bleibt aktiv: Vorhandener Importtitel hat abweichenden Dokumenttyp (Plan "+attemptPlanId+", Titel "+matchedId+").");
            foreach(var kvf in plannedFields){
                string name=kvf.Key,expected=kvf.Value;
                string alias=name=="Doi"?"DOI":name=="Isbn"?"ISBN":null;
                string actual=ExportedScalar(matchedRef,name,alias);
                bool ok;
                if(name=="PageRange"&&(actual!=""||expected!="")){
                    string normExpected=(((SwissAcademic.PageRange)expected).ToXml()??"").Replace("\r\n","\n");
                    ok=String.Equals(actual.Replace("\r\n","\n"),normExpected,StringComparison.Ordinal);
                }else if(name=="PageCount"&&(actual!=""||expected!="")){
                    string normExpected=(((SwissAcademic.PageCount)expected).ToXml()??"").Replace("\r\n","\n");
                    ok=String.Equals(actual.Replace("\r\n","\n"),normExpected,StringComparison.Ordinal);
                }else if(name=="Isbn"){
                    var expKeys=CitaviPdfImport.IsbnKeys(expected);
                    var actKeys=CitaviPdfImport.IsbnKeys(actual);
                    ok=(expKeys.Count>0&&actKeys.Count>0&&expKeys.Overlaps(actKeys))||String.Equals(NormalizeImportIsbn(actual),NormalizeImportIsbn(expected),StringComparison.Ordinal);
                }else if(name=="Doi"){
                    ok=String.Equals(NormalizeImportDoi(actual),NormalizeImportDoi(expected),StringComparison.Ordinal);
                }else if(name=="Title"){
                    ok=String.Equals(NormalizeImportTitleKey(actual),NormalizeImportTitleKey(expected),StringComparison.Ordinal);
                }else if(name=="AccessDate"||name=="Date"||name=="Date2"){
                    ok=String.Equals(NormalizeImportDate(actual),NormalizeImportDate(expected),StringComparison.Ordinal);
                }else{
                    ok=String.Equals(actual,expected,StringComparison.Ordinal);
                }
                if(!ok){
                    // Identity fields (Title, Isbn, Doi) must still match strictly; non-identity metadata fields
                    // (e.g. AccessDate, Notes, LanguageCode after a manual BibTeX import) are tolerated when
                    // uniqueness (exact once), ReferenceType, 0 upload tasks, and a fresh <24h archive are verified.
                    if(name=="Title"||name=="Isbn"||name=="Doi")
                        throw new InvalidOperationException("Dauersperre bleibt aktiv: Vorhandener Importtitel weicht beim Feld "+name+" vom geplanten Inhalt ab (Plan "+attemptPlanId+", Titel "+matchedId+").");
                    anyMetadataDiff=true;
                }
            }
        }
        if(!anyPresent)return "absent-clean";
        if(anyAbsent)return anyMetadataDiff?"partial-present-exact-once-metadata-diff":"partial-present-exact-once";
        return anyMetadataDiff?"present-exact-once-metadata-diff":"present-exact-once";
    }
    public static void Rebaseline(Project p,XmlElement command,XmlElement result,CloudWriteSafety safety,bool writes,string projectPath,XmlDocument currentSnapshot,string runtimeRoot=null,Action onSafetyMutated=null){
        // Without a question nothing is awaited, so the call has ended when it returns.
        RebaselineAsync(p,command,result,safety,writes,projectPath,currentSnapshot,runtimeRoot,onSafetyMutated,null,null,null).GetAwaiter().GetResult();
    }
    static void RequireIdleUploads(Project p){
        foreach(var r in p.References)foreach(var loc in r.Locations){
            var t=loc.Address.GetAttachingTask();
            if(t!=null&&(t.IsRunningOrPending||t.ErrorInfo!=null||!new[]{"none","Completed","CompletedAndHold"}.Contains(t.Status.ToString())))
                throw new InvalidOperationException("Offener oder fehlgeschlagener Citavi-Upload-Task aktiv; Dauersperre darf nicht aufgehoben werden.");
        }
    }
    internal static async System.Threading.Tasks.Task RebaselineAsync(Project p,XmlElement command,XmlElement result,CloudWriteSafety safety,bool writes,string projectPath,XmlDocument currentSnapshot,string runtimeRoot,Action onSafetyMutated,WriteApproval approval,Func<XmlDocument> snapshot,Action guard){
        if(!writes||safety==null)throw new InvalidOperationException("Schreibfreigabe oder Sicherheitsbindung fehlt.");
        if(command==null||command.SelectNodes("archiveEvidence").Count!=1)throw new InvalidOperationException("Genau ein gepruefter Archivbeleg fuer Neuabgleich erforderlich.");
        if(currentSnapshot==null||currentSnapshot.DocumentElement==null||currentSnapshot.DocumentElement.Name!="CitaviExchangeData")throw new InvalidOperationException("Gueltiger aktueller Snapshot fuer Neuabgleich erforderlich.");
        bool clearBlock=command.GetAttribute("clearPermanentSaveBlock")=="true";
        bool clearing=clearBlock&&safety.PermanentSaveBlocked;
        if(clearing)safety.RequireClearanceAllowed();else safety.RequireRebaselineAllowed();
        if(clearing&&p.ProjectType==ProjectType.DesktopCloud)RequireIdleUploads(p);
        var proof=command["archiveEvidence"];
        var synthPlan=Doc("<writePlan/>").DocumentElement;
        synthPlan.SetAttribute("projectKey",p.Key??"");
        synthPlan.SetAttribute("projectPath",projectPath);
        synthPlan.SetAttribute("projectName",p.Name??"");
        using(ArchiveLeaseForSnapshot(proof,synthPlan,currentSnapshot.DocumentElement,UtcNow(),false)){
            string newPlanId=Guid.NewGuid().ToString("N");
            var comparison=Comparison(p,projectPath,newPlanId,currentSnapshot);
            string importStatus=clearing?VerifyBlockedImportStateInSnapshot(safety,currentSnapshot.DocumentElement):"";
            XmlElement drift;
            bool differs=safety.DiffersFromCheckpoint(currentSnapshot.DocumentElement,out drift);
            if(approval!=null){
                approval.End();
                if(!clearing)approval.RequireOpen();
                if(clearing||differs&&approval.Each){
                    int seconds=WriteApproval.Seconds(command);
                    using(var view=ViewRebaseline(p,differs,drift,clearing,projectPath))await approval.Require(view,seconds);
                    // The answer belongs to the state that was shown.
                    guard();RequireArchiveFreshness(proof,UtcNow(),false);
                    if(clearing&&p.ProjectType==ProjectType.DesktopCloud)RequireIdleUploads(p);
                    if(CloudWriteSafety.SnapshotHash(snapshot().DocumentElement)!=CloudWriteSafety.SnapshotHash(currentSnapshot.DocumentElement))
                        throw new InvalidOperationException("Das Projekt hat sich während der Bestätigung geändert. Nichts geändert; Neuabgleich neu starten.");
                    result.SetAttribute("confirmation","user");
                }
            }
            if(clearing){
                if(onSafetyMutated!=null)onSafetyMutated();
                safety.ClearPermanentSaveBlockAndRebaseline(comparison,Hash(comparison.DocumentElement),runtimeRoot);
                safety.RecordArchiveAnchor(proof,Hash(currentSnapshot.DocumentElement));
                result.SetAttribute("state","permanent-block-cleared-and-rebaselined");
                result.SetAttribute("permanentBlockCleared","true");
                result.SetAttribute("importedReferenceStatus",importStatus);
            }else{
                if(onSafetyMutated!=null)onSafetyMutated();
                safety.RebaselineAfterExternalEdits(comparison,Hash(comparison.DocumentElement));
                safety.RecordArchiveAnchor(proof,Hash(currentSnapshot.DocumentElement));
                result.SetAttribute("state","rebaselined-from-verified-archive");
            }
            result.SetAttribute("comparisonKind",safety.ComparisonKind);
            result.SetAttribute("safetyPlanId",safety.PlanId);
            result.SetAttribute("remoteVerified","false");
            // Without a question the person learns from the answer that something else had changed the project.
            result.SetAttribute("adoptedChanges",differs?"true":"false");
            if(differs&&drift!=null)result.AppendChild(result.OwnerDocument.ImportNode(drift,true));
        }
    }

    // ---- What the window shows before a change ----
    static readonly Dictionary<string,string> OperationNames=Names(
        "apply-batch|Felder ändern|create-person|Person anlegen|rename-person|Person umbenennen|replace-reference-persons|Personen eines Titels ersetzen|"+
        "merge-persons|Personen zusammenführen|set-publishers|Verlage setzen|edit-periodicals|Zeitschriften bearbeiten|create-periodical|Zeitschrift anlegen|"+
        "set-person-sex|Geschlecht von Personen setzen|merge-periodicals|Zeitschriften zusammenführen|set-reference-periodical|Zeitschrift zuordnen|"+
        "set-reference-series|Reihe zuordnen|set-parent-reference|Übergeordneten Titel setzen|convert-commentary|In Gesetzeskommentar umwandeln|"+
        "change-reference-type|Dokumenttyp ändern|create-knowledge-item|Wissenselement anlegen|update-knowledge-item|Wissenselement ändern|"+
        "add-pdf-highlight|Stelle im PDF markieren|reorder-categories|Kategorien ordnen|reorder-organizer|Wissenselemente ordnen|add-subheading|Zwischentitel einfügen|"+
        "set-citation-style|Zitationsstil wechseln|assign-groups|Gruppen zuordnen|assign-keywords|Schlagwörter zuordnen|assign-categories|Kategorien zuordnen|"+
        "assign-categories-batch|Kategorien zuordnen|create-categories|Kategorien anlegen|create-category-paths|Kategorien anlegen|rename-categories|Kategorien umbenennen|"+
        "add-reference-link|Titel verknüpfen|add-task|Aufgabe anlegen|update-task|Aufgabe ändern|add-saved-search|Suche speichern|import-record|Titel importieren|"+
        "remove-attachment|Anhang löschen|composite-plan|Sammelplan|undo|Felder zurücksetzen|undo-persons|Personen zurücksetzen|undo-relations|Zuordnungen zurücksetzen|"+
        "undo-knowledge|Wissenselemente zurücksetzen|undo-organize|Ordnung zurücksetzen|undo-composite|Sammelplan zurücknehmen");
    static readonly Dictionary<string,string> LabelNames=Names(
        "Title|Titel|Subtitle|Untertitel|ShortTitle|Kurztitel|PlaceOfPublication|Erscheinungsort|Year|Jahr|Date|Datum|Date2|Datum 2|Edition|Auflage|"+
        "SpecificField1|Zusatzfeld 1|CustomField2|Freies Feld 2|PageRange|Seiten|PageCount|Seitenzahl|Volume|Band|Number|Nummer|OnlineAddress|Internetadresse|"+
        "CitationKey|Citation-Key|TitleSupplement|Titelzusatz|Doi|DOI|Isbn|ISBN|AccessDate|Zugriffsdatum|Notes|Notizen|Abstract|Abstract|LanguageCode|Sprache|"+
        "FirstName|Vorname|LastName|Nachname|MiddleName|Weitere Vornamen|Prefix|Namenszusatz|Suffix|Namenssuffix|Abbreviation|Kürzel|LastNameForSorting|Sortiername|"+
        "IsOrganization|Organisation|Sex|Geschlecht|Protected|Geschützt|Authors|Autoren|Editors|Herausgeber|Collaborators|Mitarbeiter|Organizations|Institutionen|"+
        "OthersInvolved|Weitere Beteiligte|Translators|Übersetzer|referenceType|Dokumenttyp|type|Dokumenttyp|periodicalId|Zeitschrift|parentReferenceId|Übergeordneter Titel|"+
        "parentId|Übergeordneter Titel|seriesId|Reihe|seriesTitleId|Reihe|seriesTitleName|Reihe|name|Name|issn|ISSN|eissn|E-ISSN|StandardAbbreviation|Abkürzung|"+
        "UserAbbreviation1|Eigene Abkürzung 1|UserAbbreviation2|Eigene Abkürzung 2|Pagination|Paginierung|publisherIds|Verlage|publisher|Verlag|periodical|Zeitschrift|series|Reihe|"+
        "parent|Übergeordneter Titel|author|Autor|editor|Herausgeber|file|Datei|source|Datei|"+
        "referenceId|Titel|categoryId|Kategorie|category|Kategorie|parentCategoryId|Oberkategorie|knowledgeItemId|Wissenselement|locationId|Anhang|"+
        "sourceReferenceId|Von|targetReferenceId|Zu|sourceData|Fundstelle|relationType|Art der Verknüpfung|color|Farbe|quads|Seite und Lage|text|Text|coreStatement|Kernaussage|"+
        "coreStatementUpdateType|Art der Kernaussage|"+
        "quotationType|Zitattyp|kind|Art|position|Position|afterId|Nach|dueDate|Fällig|importance|Wichtigkeit|state|Stand|query|Suchabfrage|order|Reihenfolge|autoSort|Automatische Sortierung|"+
        "ids|Zuordnung|categoryIds|Kategorien|keywordIds|Schlagwörter|groupIds|Gruppen|assignedTo|Zuständig|matchCase|Gross- und Kleinschreibung|matchWholeWord|Ganze Wörter|categories|Kategorien|styleId|Zitationsstil|style|Zitationsstil|styleName|Zitationsstil|uri|Datei");
    static readonly Dictionary<string,string> TypeNames=Names(
        "Book|Buch|BookEdited|Sammelwerk|CollectedWorks|Gesammelte Werke|Contribution|Beitrag im Sammelwerk|JournalArticle|Zeitschriftenaufsatz|NewspaperArticle|Zeitungsartikel|"+
        "InternetDocument|Internetdokument|LegalCommentary|Gesetzeskommentar|ContributionInLegalCommentary|Beitrag im Gesetzeskommentar|CourtDecision|Gerichtsentscheidung|"+
        "StatuteOrRegulation|Gesetz oder Verordnung|Thesis|Hochschulschrift|ConferenceProceedings|Tagungsband|UnpublishedWork|Graue Literatur|SpecialIssue|Sonderheft|SeriesTitle|Reihentitel|"+
        "Lecture|Vortrag|Patent|Patent|Standard|Norm");
    static readonly Dictionary<string,string> ValueNames=Names("Automatic|automatisch|Manual|fest|Low|niedrig|Middle|mittel|High|hoch|NotStarted|offen|Started|begonnen|Advanced|fortgeschritten|Done|erledigt|"+
        "Male|männlich|Female|weiblich|Neutral|neutral|Unknown|unbekannt|Negative|negativ|SomewhatNegative|eher negativ|SomewhatPositive|eher positiv|Positive|positiv|"+
        "DirectQuotation|wörtliches Zitat|IndirectQuotation|indirektes Zitat|Summary|Zusammenfassung|Comment|Kommentar|Highlight|Markierung|QuickReference|Schnellverweis");
    static readonly string[] CodedNames={"coreStatementUpdateType","state","importance","Sex","relationType","quotationType"};
    // Only these names carry IDs or yes and no. Everywhere else such a value is text and is shown as it will be written.
    static bool IdName(string n){
        return n.EndsWith("Id",StringComparison.Ordinal)||n.EndsWith("Ids",StringComparison.Ordinal)||new[]{"id","ids","order","categories","Authors","Collaborators","Editors","Organizations","OthersInvolved","Translators"}.Contains(n);
    }
    static readonly string[] SwitchNames={"IsOrganization","Protected","autoSort","matchCase","matchWholeWord","deleteEmptySource","allowLinked"};
    // Limits, hashes and preconditions. They change nothing in the project.
    static readonly HashSet<string> SilentNames=new HashSet<string>("operation requestId planSha256 writePlanSha256 schema moduleVersion projectKey projectPath maximumAffectedReferences affectedReferences sha256 protectedSha256 applied allowLinked allowMultiple allowDuplicate encoding allowClear anywhere confirmDelete childCount key utc rollback mutation verified xml:space annotationId entityLinkId".Split(' '),StringComparer.Ordinal);
    static readonly string[] AutoTitleFields={"Title","Subtitle","Year","Date","Authors","Editors","Organizations","LastName","FirstName","Abbreviation","periodicalId"};
    static Dictionary<string,string> Names(string pairs){
        var x=pairs.Split('|');var d=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i+1<x.Length;i+=2)d.Add(x[i],x[i+1]);return d;
    }
    internal static string OperationName(string op){string s;return OperationNames.TryGetValue(op,out s)?s:op;}
    internal static bool SilentInView(string name){return SilentNames.Contains(name)||name.StartsWith("expected",StringComparison.Ordinal);}

    internal static PlanView ViewPlan(Project p,XmlElement plan,string hash,string projectPath,string runtimeRoot,IEnumerable<XmlElement> following){
        var b=new ViewBuilder(p,projectPath,runtimeRoot);
        try{
            var c=plan["command"];b.V.Id=hash.Substring(0,8);
            var rest=following==null?new XmlElement[0]:following.ToArray();
            if(plan.GetAttribute("sdkSaveDuringApply")=="true")b.V.Notes.Add("Citavi speichert den Anhang sofort in die Cloud.");
            if(rest.Length>0){
                int n=0,all=rest.Length+1;
                b.V.Title="Diese "+all+" Importe anwenden?";b.V.Accept="Alle anwenden";
                b.V.Notes.Add("Jeder Import wird danach gespeichert. Beim ersten Fehler endet der Stapel.");
                foreach(var x in new[]{c}.Concat(rest)){n++;b.Step(x,n+" von "+all,"Import "+n+": ");}
                b.Finish("Stapel · "+all+" Importe");
            }else if(c.GetAttribute("operation")=="composite-plan"){
                int n=0;var steps=c.SelectNodes("step").Cast<XmlElement>().ToArray();
                foreach(var x in steps){n++;b.Step(x,n.ToString(System.Globalization.CultureInfo.InvariantCulture),"Schritt "+n+": ");}
                b.Finish("Sammelplan · "+(steps.Length==1?"1 Schritt":steps.Length+" Schritte"));
            }else if(plan["sourceJournal"]!=null){
                b.Undo(plan);b.Finish("Rücknahme");
            }else{b.Step(c,"","");b.Finish(OperationName(c.GetAttribute("operation")));}
            return b.V;
        }catch{b.V.Dispose();throw;}
    }
    internal static PlanView ViewDirect(Project p,XmlElement command,string projectPath,string runtimeRoot,string sessionToken){
        var b=new ViewBuilder(p,projectPath,runtimeRoot);
        b.V.Title="Diesen Direktauftrag ausführen?";b.V.Accept="Ausführen";
        b.V.Notes.Add("Direktauftrag in der Testkopie, ohne geprüften Plan.");
        b.Direct(command,sessionToken);b.Finish(OperationName(command.GetAttribute("operation")));
        return b.V;
    }
    static string JournalSuffix(string op){
        return op=="undo"?".journal.xml":op=="undo-persons"?".persons.xml":op=="undo-relations"?".relations.xml":op=="undo-knowledge"?".knowledge.xml":op=="undo-composite"?".composite.xml":".organize.xml";
    }
    internal static PlanView ViewRebaseline(Project p,bool differs,XmlElement drift,bool clearBlock,string projectPath){
        var b=new ViewBuilder(p,projectPath,null);
        b.V.Title=clearBlock?"Speichersperre aufheben?":"Neuen Projektstand übernehmen?";
        b.V.Accept=clearBlock?"Aufheben":"Übernehmen";
        b.V.Subject=clearBlock?"Neuabgleich nach ungeklärtem Ausgang":"Neuabgleich mit Abweichungen";
        if(clearBlock)b.V.Warnings.Add("Ein Upload oder ein Speichern blieb ungeklärt. Prüfe die betroffenen Titel und Anhänge in Citavi, bevor du die Sperre aufhebst.");
        b.V.Notes.Add("Die Brücke nimmt den Stand der neuen Sicherung als Ausgangspunkt. Am Projekt ändert das nichts.");
        if(differs)b.Drift(drift);else b.V.Body.Add("Keine Abweichungen vom letzten geprüften Stand");return b.V;
    }

    sealed class ViewBuilder {
        internal readonly PlanView V=new PlanView();
        readonly Project p;readonly string projectPath,runtimeRoot;
        readonly HashSet<Guid> titles=new HashSet<Guid>(),autoTitles=new HashSet<Guid>();
        readonly Dictionary<string,string> found=new Dictionary<string,string>(StringComparer.Ordinal);
        int fields,created;string prefix="";
        static readonly System.Text.RegularExpressions.Regex Ids=new System.Text.RegularExpressions.Regex("^[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}([,; |]+[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})*$",System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        internal ViewBuilder(Project p,string projectPath,string runtimeRoot){this.p=p;this.projectPath=projectPath;this.runtimeRoot=runtimeRoot;}

        void Head(string s){V.Body.Add(s);}
        void Line(string s){V.Body.Add("    "+s);}
        void Detail(string s){V.Body.Add("        "+s);}
        void Warn(string s){V.Warnings.Add(prefix+s);}
        static string Label(string name){string s;return LabelNames.TryGetValue(name,out s)?s:name;}
        static string TypeName(string raw){string s;return TypeNames.TryGetValue(raw,out s)?s:PlanView.Shown(raw);}
        internal void Finish(string subject){
            int auto=autoTitles.Count(id=>{var r=p.References.FirstOrDefault(x=>x.Id==id);return r!=null&&r.ShortTitleUpdateType==UpdateType.Automatic;});
            if(auto>0)V.Notes.Add("Citavi passt automatische Kurztitel an: "+Count(auto,"Titel","Titel")+".");
            V.Subject=subject+(created==0?"":" · "+Count(created,"neuer Titel","neue Titel"))+(titles.Count==0?"":" · "+Count(titles.Count,"Titel","Titel"))+(fields==0?"":" · "+Count(fields,"Änderung","Änderungen"));
        }
        static string Count(int n,string one,string many){return n+" "+(n==1?one:many);}

        // ---- Names from the open project ----
        string Name(string id){
            Guid g;if(!Guid.TryParse(id,out g))return PlanView.QuoteOld(id);
            string s;if(found.TryGetValue(id,out s))return s;
            return found[id]=Find(g)??"unbekannter Eintrag "+id;
        }
        // The entry a change applies to. Only these titles are counted.
        string Subject(string id){Guid g;if(Guid.TryParse(id,out g)&&p.References.Any(r=>r.Id==g))titles.Add(g);return Name(id);}
        // Entries that are already gone from the project keep the name they have in the plan or journal.
        void Learn(XmlElement plan){
            foreach(XmlElement x in plan.SelectNodes("(before|after)/state//*[@id]")){
                string id=x.GetAttribute("id"),name=x.HasAttribute("LastName")?x.GetAttribute("LastName")+(x.GetAttribute("FirstName")==""?"":", "+x.GetAttribute("FirstName")):x.GetAttribute("name")+x.GetAttribute("Name")+x.GetAttribute("title");
                Guid g;if(name!=""&&!found.ContainsKey(id)&&Guid.TryParse(id,out g)&&Find(g)==null)found[id]=PlanView.QuoteOld(name);
            }
        }
        static string Titled(Reference r){return PlanView.QuoteOld(r.Title)+(String.IsNullOrEmpty(r.Year)?"":" ("+PlanView.Shown(r.Year)+")");}
        string Find(Guid g){
            var r=p.References.FirstOrDefault(x=>x.Id==g);if(r!=null)return Titled(r);
            var person=p.Persons.FirstOrDefault(x=>x.Id==g);if(person!=null)return PlanView.QuoteOld(person.FullName);
            var journal=p.Periodicals.FirstOrDefault(x=>x.Id==g);if(journal!=null)return PlanView.QuoteOld(journal.Name);
            var publisher=p.Publishers.FirstOrDefault(x=>x.Id==g);if(publisher!=null)return PlanView.QuoteOld(publisher.Name);
            var series=p.SeriesTitles.FirstOrDefault(x=>x.Id==g);if(series!=null)return PlanView.QuoteOld(series.Name);
            var category=p.AllCategories.FirstOrDefault(x=>x.Id==g);
            if(category!=null){string path=PlanView.QuoteOld(category.Name);for(var up=category.ParentCategory;up!=null;up=up.ParentCategory)path=PlanView.QuoteOld(up.Name)+" › "+path;return path;}
            var keyword=p.Keywords.FirstOrDefault(x=>x.Id==g);if(keyword!=null)return PlanView.QuoteOld(keyword.Name);
            var group=p.Groups.FirstOrDefault(x=>x.Id==g);if(group!=null)return PlanView.QuoteOld(group.Name);
            var task=p.AllTaskItems.FirstOrDefault(x=>x.Id==g);if(task!=null)return PlanView.QuoteOld(task.Name)+(task.Reference==null?"":" bei "+Titled(task.Reference));
            foreach(var x in p.References){
                var item=x.Quotations.FirstOrDefault(q=>q.Id==g);if(item!=null)return Item(item)+" in "+Name(x.Id.ToString());
                var place=x.Locations.FirstOrDefault(q=>q.Id==g);if(place!=null)return Place(place)+" bei "+Name(x.Id.ToString());
            }
            var thought=p.Thoughts.FirstOrDefault(x=>x.Id==g);if(thought!=null)return Item(thought);
            return Style(g);
        }
        string Style(Guid g){
            var manager=p.Engine==null?null:CitaviReadAndInspect.GetProp(p.Engine,"CitationStyleManager");
            var known=manager==null?null:CitaviReadAndInspect.GetProp(manager,"KnownCitationStyles") as System.Collections.IEnumerable;
            if(known!=null)foreach(object x in known)
                if(String.Equals(CitaviReadAndInspect.GetGuidStr(x),g.ToString(),StringComparison.OrdinalIgnoreCase))return PlanView.QuoteOld(CitaviReadAndInspect.GetStr(x,"Name"));
            return null;
        }
        static string Item(KnowledgeItem x){return PlanView.QuoteOld(String.IsNullOrEmpty(x.CoreStatement)?x.Text:x.CoreStatement);}
        static string Place(Location x){return FileName(x.Address==null?"":x.Address.UriString??x.Address.OriginalString??"");}
        static string FileName(string path){
            path=path??"";int cut=path.LastIndexOfAny(new[]{'\\','/'});return PlanView.QuoteOld(cut>=0&&cut+1<path.Length?path.Substring(cut+1):path);
        }
        string[] NamesOf(string value){return value.Split(new[]{',',';',' ','|'},StringSplitOptions.RemoveEmptyEntries).Select(Name).ToArray();}
        string Value(string name,string value,bool old){
            if(value=="")return "leer";
            if(IdName(name)&&Ids.IsMatch(value))return String.Join("; ",NamesOf(value));
            string known;if(CodedNames.Contains(name)&&ValueNames.TryGetValue(value,out known))return known;
            if(name.EndsWith("Type",StringComparison.Ordinal)||name=="type"){string t=TypeName(value);if(t!=PlanView.Shown(value))return PlanView.Quote(t);}
            if(SwitchNames.Contains(name)){
                if(value.Equals("true",StringComparison.OrdinalIgnoreCase))return "ja";
                if(value.Equals("false",StringComparison.OrdinalIgnoreCase))return "nein";
            }
            return old?PlanView.QuoteOld(value):PlanView.Quote(value);
        }
        // One changed value. Emptying it also goes to the top of the list.
        void Change(string subject,string name,string before,string after,string remark){
            before=before??"";after=after??"";if(before==after)return;
            fields++;string label=Label(name);
            bool ids=IdName(name)&&(before==""||Ids.IsMatch(before))&&(after==""||Ids.IsMatch(after));
            bool set=ids&&(name.Equals("ids",StringComparison.OrdinalIgnoreCase)||name.Equals("categories",StringComparison.OrdinalIgnoreCase));
            if(after=="")Warn("Leert "+label+(subject==""?"":" bei "+subject));
            if(set){
                var old=NamesOf(before);var now=NamesOf(after);
                var plus=now.Except(old).ToArray();var minus=old.Except(now).ToArray();
                if(plus.Length+minus.Length==0)Detail(label+", neue Reihenfolge: "+String.Join("; ",now));
                else Detail(label+": "+String.Join(" · ",new[]{plus.Length==0?"":"neu "+String.Join("; ",plus),minus.Length==0?"":"entfernt "+String.Join("; ",minus)}.Where(x=>x!="").ToArray()));
            }else if(ids&&name.Equals("order",StringComparison.OrdinalIgnoreCase))Detail("Neue Reihenfolge: "+String.Join("; ",NamesOf(after)));
            else Detail(label+": "+Value(name,before,true)+" → "+Value(name,after,false)+remark);
        }

        // ---- Plans ----
        internal void Step(XmlElement c,string number,string warnPrefix){
            prefix=warnPrefix;string op=c.GetAttribute("operation");
            bool chapters=op=="create-category-paths";
            if(chapters||op=="assign-categories"||op=="rename-categories")CitaviChapterCategories.CheckShape(c);
            Head((number==""?"":number+"  ")+OperationName(op));
            var kids=c.SelectNodes("*").Cast<XmlElement>().ToArray();
            if(op=="apply-batch"){Fields(kids);return;}
            if(op=="import-record"){foreach(var k in kids)Record(k);return;}
            foreach(var k in kids){
                if(k.Name=="personPlan")Persons(k);
                else if(k.Name=="relationPlan")Relations(k);
                else if(k.Name=="people")Persons(CitaviPeople.Prepare(p,k,projectPath).DocumentElement);
                else if(k.Name=="relations"){
                    if(k.HasAttribute("periodicalFromStep")){
                        Line(Subject(k.GetAttribute("referenceId")));fields++;
                        Detail("Zeitschrift: die neue Zeitschrift aus Schritt "+PlanView.Shown(k.GetAttribute("periodicalFromStep")));
                    }else Relations(CitaviRelations.Prepare(p,k,projectPath,MaxAffectedReferences()).DocumentElement);
                }
                // Previews repeat what the relation plan above already shows.
                else if(k.Name=="cataloguePreview"||k.Name=="typePreview"||k.Name=="periodicalSource")continue;
                else if(k.Name=="path"){fields++;Line((chapters?PlanView.Quote(CitaviChapterCategories.RootName)+" › ":"")+String.Join(" › ",k.SelectNodes("segment").Cast<XmlElement>().Select(x=>PlanView.Quote(x.InnerText)).ToArray()));}
                else Entry(k,op);
            }
            if(chapters&&!p.Categories.Any(x=>x.Name==CitaviChapterCategories.RootName))Line("Die Oberkategorie "+PlanView.Quote(CitaviChapterCategories.RootName)+" entsteht neu.");
            if(op=="remove-attachment")Warn("Löscht einen Anhang. Citavi stellt ihn nicht wieder her.");
            if(op=="reorder-categories"||op=="rename-categories"||op=="set-citation-style")Whole(0);
        }
        internal void Direct(XmlElement c,string sessionToken){
            string op=c.GetAttribute("operation");
            if(op.StartsWith("undo",StringComparison.Ordinal)){
                string sha;var j=ReadAndParseBoundedXml(CitaviWritePlans.Journal(runtimeRoot,c,JournalSuffix(op),sessionToken),out sha);
                V.Recheck=delegate{
                    string now;ReadAndParseBoundedXml(CitaviWritePlans.Journal(runtimeRoot,c,JournalSuffix(op),sessionToken),out now);
                    if(now!=sha)throw new InvalidOperationException("Das Ursprungsjournal hat sich während der Bestätigung geändert. Nichts geändert.");
                };
                UndoJournal(j,op=="undo"?"apply-batch":j.GetAttribute("operation"),"");return;
            }
            Step(c,"","");
        }
        void Whole(int affected){
            string s="Wirkt im ganzen Projekt"+(affected>0?", betroffene Titel: "+affected:"")+".";
            if(!V.Notes.Contains(s))V.Notes.Add(s);
        }
        void Fields(IEnumerable<XmlElement> changes){
            string last="";
            foreach(var x in changes){
                string id=x.GetAttribute("id"),field=x.GetAttribute("field"),subject=Subject(id);
                if(id!=last)Line(subject);last=id;
                string before=Scalar(x["expected"]),after=Scalar(x["value"]);
                bool auto=x.GetAttribute("expectedUpdateType")=="Automatic";
                if(before==after&&auto){fields++;Detail(Label(field)+": "+Value(field,after,false)+" (bisher automatisch, danach fest)");}
                else Change(subject,field,before,after,auto?" (bisher automatisch, danach fest)":"");
                Automatic(id,field);
            }
        }
        void Automatic(string id,string field){Guid g;if(AutoTitleFields.Contains(field)&&Guid.TryParse(id,out g))autoTitles.Add(g);}
        void Record(XmlElement r){
            string existing=r.GetAttribute("existingId"),type=r.GetAttribute("type");
            if(existing!=""){
                fields++;Line("Anhang für "+Subject(existing));
            }else{
                created++;var title=r.SelectSingleNode("field[@name='Title']");
                Line("Neuer Titel "+PlanView.Quote(title==null?"":title.InnerText)+", "+TypeName(type));
                foreach(XmlElement f in r.SelectNodes("field"))if(f.GetAttribute("name")!="Title")Detail(Label(f.GetAttribute("name"))+": "+PlanView.Quote(f.InnerText));
                foreach(string role in new[]{"author","editor"}){
                    var people=r.SelectNodes(role).Cast<XmlElement>().Select(x=>PlanView.Quote(x.GetAttribute("last")+(x.GetAttribute("first")==""?"":", "+x.GetAttribute("first")))).ToArray();
                    if(people.Length>0)Detail(Label(role+"s")+": "+String.Join("; ",people));
                }
                foreach(XmlElement x in r.SelectNodes("publisher|series"))Detail(Label(x.Name)+": "+PlanView.Quote(x.InnerText));
                foreach(XmlElement x in r.SelectNodes("periodical"))Detail("Zeitschrift: "+PlanView.Quote(x.InnerText)+(x.GetAttribute("issn")==""?"":", ISSN "+PlanView.Quote(x.GetAttribute("issn"))));
                foreach(XmlElement x in r.SelectNodes("parent"))Detail(Label("parent")+": "+Name(x.GetAttribute("id")));
            }
            foreach(XmlElement x in r.SelectNodes("file"))Detail("Datei: "+FileName(x.GetAttribute("source"))+(x.GetAttribute("notes")==""?"":", Notiz "+PlanView.Quote(x.GetAttribute("notes"))));
            foreach(XmlElement x in r.SelectNodes("*"))if(!new[]{"field","author","editor","publisher","series","periodical","parent","file"}.Contains(x.Name))Entry(x,"");
            if(r.HasAttribute("allowNewDespite"))
                Warn("Legt trotz möglicher Dublette neu an. Vorhanden: "+String.Join("; ",NamesOf(r.GetAttribute("allowNewDespite")))+". Begründung: "+PlanView.Quote(r.GetAttribute("allowNewReason")));
        }
        void Persons(XmlElement plan){
            Learn(plan);
            string op=plan.GetAttribute("operation");
            if(op=="create-person"){NewEntry("Neue Person",plan,new[]{"FirstName","LastName","Abbreviation","IsOrganization"});return;}
            if(op=="merge-persons"){
                fields++;Line(Name(plan.GetAttribute("sourceId"))+" → "+Name(plan.GetAttribute("targetId")));
                Warn("Person "+Name(plan.GetAttribute("sourceId"))+" geht in "+Name(plan.GetAttribute("targetId"))+" auf"+(plan.GetAttribute("deleteEmptySource")=="true"?" und wird danach gelöscht.":"."));
            }
            States(plan["before"],plan["after"]);
            foreach(XmlElement r in plan.SelectNodes("before/state/references/reference"))Automatic(r.GetAttribute("id"),"Authors");
            if(op!="replace-reference-persons")Whole(plan.SelectNodes("before/state/references/reference").Count);
        }
        void Relations(XmlElement plan){
            Learn(plan);
            string op=plan.GetAttribute("operation");
            if(op=="merge-periodicals")Warn("Zeitschrift "+Name(plan.GetAttribute("sourceId"))+" geht in "+Name(plan.GetAttribute("targetId"))+" auf.");
            if(op=="convert-commentary")Warn("Wandelt "+(plan.GetAttribute("parentReferenceId")==""?"mehrere Titel":Name(plan.GetAttribute("parentReferenceId")))+" samt Beiträgen in Gesetzeskommentare um.");
            foreach(XmlElement t in plan.SelectNodes("typeChange")){
                string hidden=t.GetAttribute("hiddenFields");
                Warn("Ändert den Dokumenttyp von "+Name(t.GetAttribute("referenceId"))+": "+TypeName(t.GetAttribute("expectedType"))+" → "+TypeName(t.GetAttribute("targetType"))+
                    (hidden==""?"":". Danach nicht mehr sichtbar: "+String.Join(", ",hidden.Split(',').Select(x=>Label(x.Trim())).ToArray())));
            }
            if(plan.GetAttribute("createSeriesTitleName")!="")Line("Neue Reihe "+PlanView.Quote(plan.GetAttribute("createSeriesTitleName")));
            States(plan["before"],plan["after"],!CitaviRelations.IsCatalogue(op));
            if(op=="merge-periodicals"||op=="edit-periodicals"||op=="set-person-sex"){
                int n;Int32.TryParse(plan.GetAttribute("affectedReferences"),out n);Whole(n);
            }
        }
        void NewEntry(string what,XmlElement x,string[] names){
            fields++;Line(what);
            foreach(string n in names)if(x.GetAttribute(n)!="")Detail(Label(n)+": "+Value(n,x.GetAttribute(n),false));
        }
        static XmlElement[] Entities(XmlElement state){
            return state==null?new XmlElement[0]:state.SelectNodes("state//*[@id]").Cast<XmlElement>().ToArray();
        }
        // Every publisher on its own, so that a name with a separator cannot pass for two.
        string Publishers(XmlElement e){
            string ids=e.GetAttribute("publisherIds");
            if(e.GetAttribute("create")=="true")return PlanView.Quote(e.GetAttribute("name"));
            return ids==""?"leer":String.Join("; ",NamesOf(ids));
        }
        // The plan carries the checked state before and after. Only their differences reach the project.
        void States(XmlElement before,XmlElement after,bool complete=true){
            var old=Entities(before).GroupBy(x=>x.Name+"|"+x.GetAttribute("id")).ToDictionary(g=>g.Key,g=>g.First());
            var seen=new HashSet<string>();var removed=new HashSet<string>(StringComparer.Ordinal);
            foreach(var x in Entities(after)){
                string id=x.GetAttribute("id"),mark=x.Name+"|"+id;XmlElement was;
                var names=x.Attributes.Cast<XmlAttribute>().Select(a=>a.Name).Where(n=>n!="id"&&!SilentNames.Contains(n)).ToArray();
                if(id==""||!old.TryGetValue(mark,out was)){NewEntry("Neu: "+(x.GetAttribute("name")+x.GetAttribute("Name")==""?Name(id):PlanView.Quote(x.GetAttribute("name")+x.GetAttribute("Name"))),x,names);continue;}
                if(!seen.Add(mark))continue;
                if(was.HasAttribute("publisherIds")||x.HasAttribute("publisherIds")){
                    bool created=was.GetAttribute("create")=="true"||x.GetAttribute("create")=="true";
                    if(!created&&was.GetAttribute("publisherIds")==x.GetAttribute("publisherIds"))continue;
                    fields++;Line(Subject(id));Detail("Verlag: "+Publishers(was)+" → "+(x.GetAttribute("create")=="true"?"neuer Verlag ":"")+Publishers(x));
                    if(Publishers(x)=="leer")Warn("Leert Verlag bei "+Name(id));
                    if(was.GetAttribute("create")=="true"&&removed.Add(was.GetAttribute("name")))Warn("Löscht den angelegten Verlag "+PlanView.Quote(was.GetAttribute("name"))+".");
                    continue;
                }
                var changed=names.Union(was.Attributes.Cast<XmlAttribute>().Select(a=>a.Name).Where(n=>n!="id"&&!SilentNames.Contains(n)))
                    .Where(n=>was.GetAttribute(n)!=x.GetAttribute(n)&&!(n=="seriesTitleId"&&was.GetAttribute("seriesTitleName")!=x.GetAttribute("seriesTitleName")))
                    .Select(n=>Tuple.Create(n,was.GetAttribute(n),x.GetAttribute(n))).ToArray();
                if(changed.All(c=>c.Item2==c.Item3))continue;
                string subject=Subject(id);Line(subject);
                foreach(var c in changed){Change(subject,c.Item1,c.Item2,c.Item3,"");Automatic(id,c.Item1);}
            }
            var left=new HashSet<string>(Entities(after).Select(x=>x.Name+"|"+x.GetAttribute("id")));
            if(complete)foreach(var x in Entities(before))
                if(!left.Contains(x.Name+"|"+x.GetAttribute("id")))Warn("Entfällt: "+Name(x.GetAttribute("id")));
        }

        // ---- Every other order: all values it carries, old and new side by side ----
        static readonly string[] Subjects={"id","referenceId","knowledgeItemId","categoryId","sourceReferenceId"};
        static Dictionary<string,string> Values(XmlElement e){
            var d=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(XmlAttribute a in e.Attributes)d[a.Name]=a.Value;
            foreach(XmlElement x in e.SelectNodes("*"))if(Leaf(x)){
                if(d.ContainsKey(x.Name))throw new InvalidOperationException("Eine Angabe steht mehrfach im Auftrag und lässt sich nicht eindeutig anzeigen: "+x.Name+". Nichts geändert.");
                d[x.Name]=CitaviMacro.ReadScalar(x);
            }
            return d;
        }
        // A stored value may be encoded because XML cannot carry every character. The view always shows the decoded value.
        static bool Leaf(XmlElement x){return x.SelectNodes("*").Count==0&&x.Attributes.Cast<XmlAttribute>().All(a=>a.Name=="encoding"||a.Name=="xml:space");}
        static string Scalar(XmlElement x){return x==null?"":CitaviMacro.ReadScalar(x);}
        static string Lower(string s){return s==""?s:Char.ToLowerInvariant(s[0])+s.Substring(1);}
        bool AutomaticCore(string id){
            Guid g;if(!Guid.TryParse(id,out g))return false;
            var item=p.References.SelectMany(x=>x.Quotations).Concat(p.Thoughts).FirstOrDefault(x=>x.Id==g);
            return item!=null&&item.CoreStatementUpdateType==UpdateType.Automatic;
        }
        void Entry(XmlElement e,string op){
            var v=Values(e);string subject="",subjectKey=Subjects.FirstOrDefault(s=>v.ContainsKey(s)&&v[s]!="");
            if(subjectKey!=null)subject=Subject(v[subjectKey]);
            string parent=op=="reorder-categories"&&v.ContainsKey("parentCategoryId")?v["parentCategoryId"]:"";
            Line(subject!=""?subject:LabelNames.ContainsKey(e.Name)?Label(e.Name):op=="reorder-categories"?(parent==""?"Oberste Ebene":"Unterkategorien von "+Name(parent)):"Neuer Eintrag");
            var done=new HashSet<string>(StringComparer.Ordinal);if(subjectKey!=null)done.Add(subjectKey);
            if(op=="reorder-categories")done.Add("parentCategoryId");
            if(v.ContainsKey("allowDuplicate")&&v["allowDuplicate"]=="true")Warn("Legt trotz vorhandenem gleichem Eintrag neu an"+(subject==""?".":": "+subject+"."));
            // The title only repeats which entry is meant.
            if(op=="assign-categories")done.Add("title");
            int before=fields;
            foreach(string key in v.Keys.ToArray()){
                if(!key.StartsWith("expected",StringComparison.Ordinal)||key.Length==8)continue;
                done.Add(key);string rest=key.Substring(8);
                var next=new[]{"target"+rest,"new"+rest,Lower(rest)}.Where(v.ContainsKey).ToArray();
                if(next.Length>1)throw new InvalidOperationException("Der neue Wert steht mehrfach im Auftrag und lässt sich nicht eindeutig anzeigen: "+Lower(rest)+". Nichts geändert.");
                string to=next.FirstOrDefault();
                if(to==null||SilentNames.Contains(to)||op=="remove-attachment")continue;
                done.Add(to);
                string fixedNow=rest=="CoreStatement"&&AutomaticCore(v[subjectKey])?" (bisher automatisch, danach fest)":"";
                if(fixedNow!=""&&v[key]==v[to]){fields++;Detail(Label(Lower(rest))+": "+Value(Lower(rest),v[to],false)+fixedNow);}
                else Change(subject,Lower(rest),v[key],v[to],fixedNow);
            }
            // The attachment is identified by its address. Citavi keeps the file name at its end.
            if(op=="remove-attachment"&&v.ContainsKey("expectedUri"))Detail("Datei: "+FileName(v["expectedUri"]));
            foreach(string key in v.Keys){
                if(done.Contains(key)||SilentNames.Contains(key))continue;
                string name=key.StartsWith("target",StringComparison.Ordinal)&&key.Length>6&&!LabelNames.ContainsKey(key)?Lower(key.Substring(6)):key;
                Detail(Label(name)+": "+Value(name,v[key],false));
            }
            foreach(XmlElement x in e.SelectNodes("*"))if(!Leaf(x)){
                if(x.HasAttribute("id")&&x.Attributes.Count==1&&x.SelectNodes("*").Count==0)Detail(Label(x.Name)+": "+Name(x.GetAttribute("id")));
                else{
                    foreach(XmlAttribute a in x.Attributes)if(!SilentNames.Contains(a.Name))Detail(Label(a.Name)+": "+Value(a.Name,a.Value,false));
                    if(x.SelectNodes("*").Count==0){if(x.InnerText!="")Detail(Label(x.Name)+": "+PlanView.Quote(x.InnerText));}
                    else Entry(x,"");
                }
            }
            if(fields==before)fields++;
        }

        // ---- Undo: shown from the hash-checked journals, last step first ----
        XmlElement Checked(string file,string sha){
            var held=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);V.Held.Add(held);
            string actual;var j=ReadAndParseBoundedXml(file,out actual);
            if(sha==""||actual!=sha)throw new InvalidOperationException("Ein Ursprungsjournal wurde verändert. Nichts geändert.");
            return j;
        }
        internal void Undo(XmlElement plan){
            var source=plan["sourceJournal"];
            var j=Checked(CloudAttachmentUpload.LocalPath(source.GetAttribute("file"),"source journal"),source.GetAttribute("sha256"));
            if(j.Name!="compositeJournal"){UndoJournal(j,plan["command"].GetAttribute("operation")=="undo"?"apply-batch":j.GetAttribute("operation"),"");return;}
            var steps=j.SelectNodes("step").Cast<XmlElement>().Reverse().ToArray();int n=0;
            foreach(var s in steps){
                string op=s.GetAttribute("operation"),file=NativeJournalPathForOp(runtimeRoot,s.GetAttribute("session"),op,s.GetAttribute("requestId"));
                n++;prefix="Schritt "+n+": ";
                if(op=="import-record"){
                    Head(n+"  Import zurücknehmen");Line(Name(s.GetAttribute("createdReferenceId")));fields++;
                    Warn("Löscht den importierten Titel "+Name(s.GetAttribute("createdReferenceId"))+".");continue;
                }
                if(file=="")throw new InvalidOperationException("Ein Ursprungsjournal fehlt. Nichts geändert.");
                UndoJournal(Checked(file,s.GetAttribute("nativeJournalSha256")),op,n+"  ");
            }
        }
        void UndoJournal(XmlElement j,string op,string number){
            Head(number+"Zurücknehmen: "+OperationName(op));
            if(op=="apply-batch"){
                string last="";
                foreach(XmlElement x in j.SelectNodes("change")){
                    string id=x.GetAttribute("id"),subject=Subject(id);if(id!=last)Line(subject);last=id;
                    string before=Scalar(x["after"]),after=Scalar(x["before"]),mode=x.GetAttribute("beforeUpdateType")=="Automatic"?" (danach wieder automatisch)":"";
                    if(mode!=""&&before==after){fields++;Detail(Label(x.GetAttribute("field"))+": "+Value(x.GetAttribute("field"),after,false)+mode);}
                    else Change(subject,x.GetAttribute("field"),before,after,mode);
                    Automatic(id,x.GetAttribute("field"));
                }
                return;
            }
            var plan=j["personPlan"]??j["relationPlan"];
            if(plan!=null){
                Learn(plan);
                if(op=="merge-persons"||op=="merge-periodicals"){
                    fields++;Line("Trennt "+Name(plan.GetAttribute("sourceId"))+" wieder von "+Name(plan.GetAttribute("targetId"))+(plan.GetAttribute("deleteEmptySource")=="true"?" und legt den gelöschten Eintrag neu an":""));
                }
                if(op=="create-person"){fields++;Warn("Löscht die angelegte Person "+PlanView.Quote(plan.GetAttribute("LastName")+(plan.GetAttribute("FirstName")==""?"":", "+plan.GetAttribute("FirstName")))+".");return;}
                if(op=="create-periodical"){
                    fields++;foreach(XmlElement x in plan.SelectNodes("after/state/entry"))Warn("Löscht die angelegte Zeitschrift "+PlanView.Quote(x.GetAttribute("Name"))+".");return;
                }
                if(plan.GetAttribute("createSeriesTitleName")!="")Warn("Entfernt die angelegte Reihe "+PlanView.Quote(plan.GetAttribute("createSeriesTitleName"))+", falls kein anderer Titel sie nutzt.");
                States(plan["after"],plan["before"],!CitaviRelations.IsCatalogue(op));
                foreach(XmlElement t in plan.SelectNodes("typeChange"))
                    Warn("Ändert den Dokumenttyp von "+Name(t.GetAttribute("referenceId"))+" zurück: "+TypeName(t.GetAttribute("targetType"))+" → "+TypeName(t.GetAttribute("expectedType")));
                return;
            }
            foreach(XmlElement x in j.SelectNodes("*")){
                var v=Values(x);
                if(x.Name.StartsWith("created",StringComparison.Ordinal)||x.Name=="highlight"){
                    fields++;string id=v.ContainsKey("knowledgeItemId")?v["knowledgeItemId"]:v.ContainsKey("id")?v["id"]:"";
                    string what=x.Name=="createdLink"?"die Verknüpfung von "+Name(v["sourceReferenceId"])+" zu "+Name(v["targetReferenceId"]):
                        x.Name=="createdSavedSearch"?"die gespeicherte Suche "+PlanView.Quote(v["name"]):
                        x.Name=="highlight"?"die Markierung im PDF zu "+Name(id):
                        x.Name=="createdTask"?"die Aufgabe "+Name(id):x.Name=="created"&&v.ContainsKey("name")?"die Kategorie "+PlanView.QuoteOld(v["name"]):Name(id);
                    Line("Löscht "+what);Warn("Löscht "+what+".");continue;
                }
                string subjectKey=Subjects.FirstOrDefault(s=>v.ContainsKey(s)&&v[s]!=""),subject=subjectKey==null?"":Subject(v[subjectKey]);
                Line(subject==""?(LabelNames.ContainsKey(x.Name)?Label(x.Name):OperationName(op)):subject);
                foreach(string key in v.Keys)if(key.StartsWith("after",StringComparison.Ordinal)&&key!="afterId"&&v.ContainsKey("before"+key.Substring(5)))
                    Change(subject,Lower(key.Substring(5)),v[key],v["before"+key.Substring(5)],"");
            }
        }

        // ---- Rebaseline ----
        internal void Drift(XmlElement drift){
            if(drift==null){V.Warnings.Add("Die Abweichungen liessen sich nicht bestimmen.");return;}
            Head("Abweichungen vom letzten geprüften Stand");
            foreach(var kind in new[]{Tuple.Create("removed","Titel entfernt"),Tuple.Create("added","Titel neu"),Tuple.Create("modified","Titel geändert")}){
                string n=drift.GetAttribute(kind.Item1+"Count");if(n==""||n=="0")continue;
                if(kind.Item1=="removed")V.Warnings.Add(kind.Item2+": "+n);
                Line(kind.Item2+": "+n);
                foreach(XmlElement x in drift.SelectNodes(kind.Item1+"Ref")){
                    // Citavi notes time and user with every change. Naming them says nothing about the change itself.
                    var changed=x.GetAttribute("fields").Split(',').Where(f=>f!=""&&!new[]{"#structure","ModifiedOn","ModifiedBy","CreatedOn","CreatedBy"}.Contains(f)).Select(f=>PlanView.Shown(Label(f))).ToArray();
                    Detail(Name(x.GetAttribute("id"))+(changed.Length==0?"":": "+String.Join(", ",changed)));
                }
                int shown=drift.SelectNodes(kind.Item1+"Ref").Count,all;
                if(Int32.TryParse(n,out all)&&all>shown)Detail("und "+(all-shown)+" weitere");
            }
            foreach(XmlElement x in drift.SelectNodes("changedSection")){
                var counts=new[]{Tuple.Create("added","neu"),Tuple.Create("removed","entfernt"),Tuple.Create("modified","geändert")}
                    .Where(c=>x.GetAttribute(c.Item1+"Count")!=""&&x.GetAttribute(c.Item1+"Count")!="0").Select(c=>x.GetAttribute(c.Item1+"Count")+" "+c.Item2).ToArray();
                Line(SectionName(x.GetAttribute("name"))+(counts.Length==0?": geändert":": "+String.Join(", ",counts)));
            }
        }
        static string SectionName(string raw){
            string s;return Sections.TryGetValue(raw,out s)?s:PlanView.Shown(raw);
        }
        static readonly Dictionary<string,string> Sections=Names("Persons|Personen|Periodicals|Zeitschriften|Publishers|Verlage|SeriesTitles|Reihen|Categories|Kategorien|Keywords|Schlagwörter|Groups|Gruppen|"+
            "KnowledgeItems|Wissenselemente|Locations|Anhänge und Standorte|TaskItems|Aufgaben|Annotations|PDF-Markierungen|EntityLinks|Verknüpfungen|ProjectSettings|Projekteinstellungen|"+
            "ReferenceAuthors|Autoren der Titel|ReferenceEditors|Herausgeber der Titel|ReferenceCategories|Kategorien der Titel|ReferenceKeywords|Schlagwörter der Titel|ReferenceGroups|Gruppen der Titel|"+
            "ReferencePublishers|Verlage der Titel|CategoryCategories|Kategorienbaum|KnowledgeItemCategories|Kategorien der Wissenselemente|CitaviExchangeData|Projektdaten");
    }
}
