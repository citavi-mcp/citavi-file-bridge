// Person creation and edits, including explicitly requested source deletion and its inverse.
// Composed into the macro by the initializers; planning reads SDK state only.
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Collections.Generic;
using SwissAcademic.Citavi;

public static class CitaviPeople {
    public const string ModuleVersion="10.1-rc16";
    static readonly string[] CompatibleModuleVersions={"10.0-test9","10.0-rc1","10.0-rc2","10.0-rc3","10.0-rc4","10.0-rc5","10.0-rc6","10.0-rc7","10.0-rc8","10.0-rc9","10.0-rc10","10.0-rc11","10.0-rc12","10.0-rc13","10.0-rc14","10.0-rc15","10.0-rc16","10.0-rc17","10.0-rc18","10.0-rc19","10.0-rc20","10.0-rc21","10.0-rc22","10.0-rc23","10.0-rc24","10.0-rc25","10.0-rc26","10.1-rc1","10.1-rc2","10.1-rc3","10.1-rc4","10.1-rc5","10.1-rc6","10.1-rc7","10.1-rc8","10.1-rc9","10.1-rc10","10.1-rc11","10.1-rc12","10.1-rc13","10.1-rc14","10.1-rc15","10.1-rc16"};
    static readonly string[] Roles={"Authors","Collaborators","Editors","Organizations","OthersInvolved","Translators"};
    static readonly string[] NameFields={"FirstName","LastName","MiddleName","Prefix","Suffix","Title","Abbreviation","Notes","LastNameForSorting","IsOrganization","Sex","Protected"};
    static string[] DetectPersonFields(XmlElement state){
        if(state==null)return NameFields;
        var first=state.SelectSingleNode("persons/person") as XmlElement;
        if(first==null)return NameFields;
        var detected=NameFields.Where(f=>first.HasAttribute(f)).ToArray();
        return detected.Length>0?detected:NameFields;
    }
    static bool DeletesSource(XmlElement plan){
        return plan.GetAttribute("operation")=="merge-persons"&&plan.GetAttribute("deleteEmptySource")=="true";
    }
    static XmlElement DeletionMetadata(XmlDocument d,Person source,string tag="deletedSource"){
        var e=d.CreateElement(tag);
        e.SetAttribute("id",source.Id.ToString());
        foreach(string field in NameFields)e.SetAttribute(field,Value(source,field));
        e.SetAttribute("CreatedOn",XmlConvert.ToString(source.CreatedOn,XmlDateTimeSerializationMode.RoundtripKind));
        e.SetAttribute("CreatedBy",source.CreatedBy??"");
        e.SetAttribute("ModifiedOn",XmlConvert.ToString(source.ModifiedOn,XmlDateTimeSerializationMode.RoundtripKind));
        e.SetAttribute("ModifiedBy",source.ModifiedBy??"");
        return e;
    }
    static void ValidateDeletionReceipt(XmlElement journal,XmlElement plan){
        if(!DeletesSource(plan))return;
        if(journal.GetAttribute("sourceDeleted")!="true"||journal.HasAttribute("sourceDeletion"))
            throw new InvalidOperationException("Quellpersonen-Loeschung nicht bestaetigt.");
        // Older journals have verified edge mutations and only the embedded before/state.
        if(plan["deletedSource"]==null&&journal["deletedSource"]==null&&journal.SelectNodes("steps/step").Count>0&&
           !Same((XmlElement)plan.SelectSingleNode("before/state"),(XmlElement)plan.SelectSingleNode("after/state")))return;
        var meta=journal["deletedSource"];
        var receipt=journal.SelectSingleNode("steps/step[last()]") as XmlElement;
        string id=plan.GetAttribute("sourceId");
        Guid guid;
        if(!Guid.TryParseExact(id,"D",out guid)||plan.SelectNodes("deletedSource").Count!=1||journal.SelectNodes("deletedSource").Count!=1||
           !Same(meta,plan["deletedSource"])||meta.GetAttribute("id")!=id||receipt==null||receipt.GetAttribute("kind")!="delete-source"||
           receipt.GetAttribute("state")!="verified"||receipt.GetAttribute("sourceSha256")!=Hash(meta))
            throw new InvalidOperationException("Loeschbeleg der Quellperson fehlt oder weicht ab.");
        var original=(XmlElement)plan.SelectSingleNode("before/state/persons/person[@id='"+id+"']");
        if(original==null||NameFields.Any(f=>!meta.HasAttribute(f)||meta.GetAttribute(f)!=original.GetAttribute(f)))
            throw new InvalidOperationException("Quellpersonen-Metadaten stimmen nicht mit dem Plan ueberein.");
    }
    static Person RecreateDeletedPerson(Project p,XmlElement srcNode,string deletedSourceId){
        if(srcNode==null)throw new InvalidOperationException("Quellperson-Metadaten fuer Wiederherstellung fehlen.");
        var sexVal=ParseSexStrict(srcNode.GetAttribute("Sex"));
        var recreated=new Person(p,srcNode.GetAttribute("LastName"),srcNode.GetAttribute("FirstName"),srcNode.GetAttribute("MiddleName"),srcNode.GetAttribute("Abbreviation"),srcNode.GetAttribute("Prefix"),srcNode.GetAttribute("Suffix"),sexVal);
        if(!String.IsNullOrEmpty(srcNode.GetAttribute("Title")))recreated.Title=srcNode.GetAttribute("Title");
        if(!String.IsNullOrEmpty(srcNode.GetAttribute("Notes")))recreated.Notes=srcNode.GetAttribute("Notes");
        if(!String.IsNullOrEmpty(srcNode.GetAttribute("LastNameForSorting")))recreated.LastNameForSorting=srcNode.GetAttribute("LastNameForSorting");
        typeof(Person).GetProperty("Id").SetValue(recreated,Guid.ParseExact(deletedSourceId,"D"),null);
        if(srcNode.Name=="deletedSource"){
            recreated.CreatedBy=srcNode.GetAttribute("CreatedBy");
            recreated.ModifiedBy=srcNode.GetAttribute("ModifiedBy");
            foreach(string field in new[]{"CreatedOn","ModifiedOn"}){
                var prop=typeof(Person).GetProperty(field);
                prop.DeclaringType.GetProperty(field).SetValue(recreated,XmlConvert.ToDateTime(srcNode.GetAttribute(field),XmlDateTimeSerializationMode.RoundtripKind),null);
            }
        }
        p.Persons.Add(recreated);
        if(srcNode.Name=="deletedSource"&&!Same(srcNode,DeletionMetadata(srcNode.OwnerDocument,recreated)))
            throw new InvalidOperationException("Wiederhergestellte Quellperson weicht vom Loeschbeleg ab.");
        return recreated;
    }
    static string Value(Person p,string name){return Convert.ToString(typeof(Person).GetProperty(name).GetValue(p,null),System.Globalization.CultureInfo.InvariantCulture)??"";}
    static XmlDocument Doc(string xml){var d=new XmlDocument {XmlResolver=null};d.LoadXml(xml);return d;}
    static ReferencePersonCollection Collection(Reference r,string role){if(!Roles.Contains(role))throw new InvalidOperationException("Unbekannte Personenrolle.");return (ReferencePersonCollection)typeof(Reference).GetProperty(role).GetValue(r,null);}
    static Person PersonById(Project p,string id){Guid g;if(!Guid.TryParseExact(id,"D",out g))throw new InvalidOperationException("Personen-ID ungueltig.");var x=p.Persons.FirstOrDefault(y=>y.Id==g);if(x==null)throw new InvalidOperationException("Person nicht im gebundenen Projekt.");return x;}
    static string[] Ids(System.Collections.Generic.IEnumerable<Person> persons){return persons.Select(x=>x.Id.ToString()).ToArray();}
    static void RequireSchema(){
        var roles=typeof(Reference).GetProperties().Where(x=>x.PropertyType==typeof(ReferencePersonCollection)).Select(x=>x.Name);
        if(!new HashSet<string>(roles).SetEquals(Roles))throw new InvalidOperationException("SDK-Personenrollen unbekannt; keine Verknuepfung uebergehen.");
    }
    static void Attributes(XmlElement element,IEnumerable<string> allowed){foreach(XmlAttribute a in element.Attributes)if(!allowed.Contains(a.Name))throw new InvalidOperationException("Unbekannte Personenangabe: "+a.Name);}
    static string[] Parts(XmlElement e,string attribute){string text=e.GetAttribute(attribute);return text==""?new string[0]:text.Split(',');}
    static string[] Participants(XmlElement plan){return plan.SelectNodes("participants/person").Cast<XmlElement>().Select(x=>x.GetAttribute("id")).ToArray();}
    static HashSet<string> Affected(Project p,XmlElement plan){
        return AffectedByPeople(p,new HashSet<string>(Participants(plan)),plan.GetAttribute("operation")=="replace-reference-persons"?plan.GetAttribute("referenceId"):null);
    }
    internal static HashSet<string> ReferencesForPerson(Project p,string id){
        return AffectedByPeople(p,new HashSet<string>{Guid.ParseExact(id,"D").ToString()},null);
    }
    static HashSet<string> AffectedByPeople(Project p,HashSet<string> participants,string referenceId){
        var ids=new HashSet<string>();
        if(referenceId!=null)ids.Add(referenceId);
        else {
            foreach(var r in p.References)if(Roles.Any(role=>Collection(r,role).Any(x=>participants.Contains(x.Id.ToString())))||r.SeriesTitle!=null&&r.SeriesTitle.Editors.Any(x=>participants.Contains(x.Id.ToString())))ids.Add(r.Id.ToString());
        }
        IncludeDescendants(p,ids);
        return ids;
    }
    // A parent's fields and person lists can be inherited by contributions.
    internal static void IncludeDescendants(Project p,HashSet<string> ids){
        if(ids.Count==0)return;
        bool added;
        do{
            added=false;
            foreach(var r in p.References)
                if(r.ParentReference!=null&&ids.Contains(r.ParentReference.Id.ToString())&&ids.Add(r.Id.ToString()))added=true;
        }while(added);
    }
    static XmlElement Capture(Project p,XmlElement plan,string[] personFields=null){
        RequireSchema();var ids=Participants(plan);if(ids.Length==0||ids.Distinct().Count()!=ids.Length)throw new InvalidOperationException("Mehrdeutige Planpersonen.");
        var activeFields=personFields??NameFields;
        var d=Doc("<state><persons/><references/><series/></state>");var root=d.DocumentElement;
        foreach(string id in ids.OrderBy(x=>x,StringComparer.Ordinal)){
            var person=PersonById(p,id);var e=d.CreateElement("person");e.SetAttribute("id",id);
            foreach(string f in activeFields)e.SetAttribute(f,Value(person,f));root["persons"].AppendChild(e);
        }
        var actualAffected=Affected(p,plan);
        var affected=plan.SelectNodes("before/state").Count>0?new HashSet<string>(plan.SelectNodes("before/state/references/reference").Cast<XmlElement>().Select(x=>x.GetAttribute("id"))):actualAffected;
        if(!actualAffected.IsSubsetOf(affected))throw new InvalidOperationException("Weitere betroffene Titel ausserhalb des Plans.");int max;
        if(!Int32.TryParse(plan.GetAttribute("maximumAffectedReferences"),out max)||max<1||max>100||affected.Count>max)throw new InvalidOperationException("Obergrenze betroffener Titel fehlt oder ueberschritten. Anzahl "+affected.Count+", Grenze "+(max>0&&max<=100?max.ToString():"fehlt oder ungueltig (1 bis 100)")+".");
        foreach(string id in affected.OrderBy(x=>x,StringComparer.Ordinal)){
            var r=p.References.FirstOrDefault(x=>x.Id.ToString()==id);if(r==null)throw new InvalidOperationException("Geplanter Titel fehlt.");
            var e=d.CreateElement("reference");e.SetAttribute("id",id);e.SetAttribute("title",r.Title??"");e.SetAttribute("parentId",r.ParentReference==null?"":r.ParentReference.Id.ToString());e.SetAttribute("seriesId",r.SeriesTitle==null?"":r.SeriesTitle.Id.ToString());
            foreach(string role in Roles)e.SetAttribute(role,String.Join(",",Ids(Collection(r,role))));root["references"].AppendChild(e);
        }
        // Capture series edges for merge, and for validating rename's indirect scope.
        var actualSeries=p.SeriesTitles.Where(x=>x.Editors.Any(y=>ids.Contains(y.Id.ToString()))).Select(x=>x.Id.ToString()).ToArray();
        var seriesIds=plan.SelectNodes("before/state").Count>0?plan.SelectNodes("before/state/series/series").Cast<XmlElement>().Select(x=>x.GetAttribute("id")).ToArray():actualSeries;
        if(plan.GetAttribute("operation")!="replace-reference-persons"&&actualSeries.Except(seriesIds).Any())throw new InvalidOperationException("Weitere Reihenverknuepfung ausserhalb des Plans.");
        if(plan.GetAttribute("operation")!="replace-reference-persons")foreach(string seriesId in seriesIds.OrderBy(x=>x,StringComparer.Ordinal)){
            var series=p.SeriesTitles.FirstOrDefault(x=>x.Id.ToString()==seriesId);if(series==null)throw new InvalidOperationException("Geplante Reihe fehlt.");
            var e=d.CreateElement("series");e.SetAttribute("id",series.Id.ToString());e.SetAttribute("Editors",String.Join(",",Ids(series.Editors)));root["series"].AppendChild(e);
        }
        return root;
    }
    static bool Same(XmlElement a,XmlElement b){return a.OuterXml==b.OuterXml;}
    static SwissAcademic.Sex ParseSexStrict(string raw){
        SwissAcademic.Sex parsed;
        if(String.IsNullOrEmpty(raw)||!Enum.TryParse(raw,false,out parsed)||!Enum.IsDefined(typeof(SwissAcademic.Sex),parsed))
            throw new InvalidOperationException("Ungueltiger Sex-Wert im Personenstand.");
        return parsed;
    }
    static XmlElement StripDerivedPersonFields(XmlElement state,string personId){
        var clone=(XmlElement)state.CloneNode(true);
        if(!String.IsNullOrEmpty(personId)){
            var p=(XmlElement)clone.SelectSingleNode("persons/person[@id='"+personId+"']");
            if(p!=null){p.RemoveAttribute("Sex");p.RemoveAttribute("IsOrganization");}
        }
        return clone;
    }
    static bool ValidDerivedPersonFields(XmlElement state,string personId){
        var p=(XmlElement)state.SelectSingleNode("persons/person[@id='"+personId+"']");
        if(p==null)return false;
        SwissAcademic.Sex parsedSex;
        if(String.IsNullOrEmpty(p.GetAttribute("Sex"))||!Enum.TryParse(p.GetAttribute("Sex"),false,out parsedSex)||!Enum.IsDefined(typeof(SwissAcademic.Sex),parsedSex))return false;
        string isOrg=p.GetAttribute("IsOrganization");
        if(isOrg!="True"&&isOrg!="False")return false;
        if(!String.IsNullOrEmpty(p.GetAttribute("FirstName"))&&isOrg!="False")return false;
        return true;
    }
    static bool SameIgnoringDerivedPersonFields(XmlElement actual,XmlElement expected,string personId){
        if(Same(actual,expected))return true;
        if(String.IsNullOrEmpty(personId)||!ValidDerivedPersonFields(actual,personId))return false;
        return Same(StripDerivedPersonFields(actual,personId),StripDerivedPersonFields(expected,personId));
    }
    static void SyncDerivedPersonFields(XmlElement target,XmlElement actual,string personId){
        var tp=(XmlElement)target.SelectSingleNode("persons/person[@id='"+personId+"']");
        var ap=(XmlElement)actual.SelectSingleNode("persons/person[@id='"+personId+"']");
        if(tp!=null&&ap!=null){tp.SetAttribute("Sex",ap.GetAttribute("Sex"));tp.SetAttribute("IsOrganization",ap.GetAttribute("IsOrganization"));}
    }
    public static string Hash(XmlElement element){using(var hash=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(hash.ComputeHash(new UTF8Encoding(false,true).GetBytes(element.OuterXml))).Replace("-","").ToLowerInvariant();}
    static XmlDocument PrepareCreation(Project p,XmlElement spec,string path){
        Attributes(spec,new[]{"operation","FirstName","LastName","IsOrganization","Abbreviation"});
        if(spec.HasChildNodes)throw new InvalidOperationException("Personenanlage erwartet nur Vor- und Nachnamen.");
        string first=spec.GetAttribute("FirstName"),last=spec.GetAttribute("LastName");
        string abbr=spec.GetAttribute("Abbreviation"),org=spec.GetAttribute("IsOrganization");
        if(spec.HasAttribute("IsOrganization")&&org!="true"&&org!="false")throw new InvalidOperationException("IsOrganization muss true oder false sein.");
        CitaviMacro.ValidateValue(abbr,"Abbreviation");
        if(abbr.Length>300||(abbr!=""&&SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.Abbreviation.Clean(abbr)!=abbr))
            throw new InvalidOperationException("Ungültige Abkürzung.");
        if((org=="true"?first!="":String.IsNullOrWhiteSpace(first))||String.IsNullOrWhiteSpace(last)||first.Length>300||last.Length>300)
            throw new InvalidOperationException("Vor- und Nachname erforderlich (max. 300 Zeichen). Bei Körperschaften nur den Namen in LastName eintragen.");
        CitaviMacro.ValidateValue(first,"FirstName");CitaviMacro.ValidateValue(last,"LastName");
        if((first!=""&&SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.FirstName.Clean(first)!=first)||
           SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.LastName.Clean(last)!=last)
            throw new InvalidOperationException("Der Personenname wuerde vom SDK normalisiert.");
        foreach(var other in p.Persons){
            if(String.Equals((other.LastName??"").Normalize(),last.Normalize(),StringComparison.OrdinalIgnoreCase)&&
               String.Equals((other.FirstName??"").Normalize(),first.Normalize(),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("PERSON_NAME_NOT_UNIQUE: Person existiert bereits: "+other.Id);
        }
        var d=Doc("<personPlan schema='1' operation='create-person'><before><state/></before><after><state/></after></personPlan>");
        var plan=d.DocumentElement;
        plan.SetAttribute("moduleVersion",ModuleVersion);plan.SetAttribute("projectKey",p.Key);plan.SetAttribute("projectPath",path);
        plan.SetAttribute("FirstName",first);plan.SetAttribute("LastName",last);
        if(org=="true")plan.SetAttribute("IsOrganization","true");
        if(abbr!="")plan.SetAttribute("Abbreviation",abbr);
        return d;
    }
    // Undoing an edit restores every field but leaves a new modification date. DeletionMetadata lists all fields with content.
    static bool SameContent(XmlElement now,XmlElement then){
        var pair=new[]{(XmlElement)now.CloneNode(true),(XmlElement)then.CloneNode(true)};
        foreach(var e in pair){e.RemoveAttribute("ModifiedOn");e.RemoveAttribute("ModifiedBy");}
        return Same(pair[0],pair[1]);
    }
    internal static Person VerifyCreatedPerson(Project p,XmlElement old){
        var plan=old["personPlan"];
        if(old.GetAttribute("operation")!="create-person"||old.GetAttribute("state")!="applied"||
           plan==null||plan.GetAttribute("operation")!="create-person"||plan.GetAttribute("projectKey")!=p.Key||
           old.GetAttribute("planSha256")!=Hash(plan)||old.SelectNodes("created/person").Count!=1)
            throw new InvalidOperationException("Kein eindeutiger Beleg fuer die Personenanlage.");
        var person=PersonById(p,old.GetAttribute("createdPersonId"));
        if(person.Protected||person.EntityLinks.Any()||person.IsOrganization!=(plan.GetAttribute("IsOrganization")=="true")||
           (person.Abbreviation??"")!=plan.GetAttribute("Abbreviation")||(person.FirstName??"")!=plan.GetAttribute("FirstName")||person.LastName!=plan.GetAttribute("LastName")||
           !SameContent(DeletionMetadata(old.OwnerDocument,person,"person"),old["created"]["person"])||
           p.References.Any(r=>Roles.Any(role=>Collection(r,role).Any(x=>x.Id==person.Id)))||
           p.SeriesTitles.Any(s=>s.Editors.Any(x=>x.Id==person.Id)))
            throw new InvalidOperationException("Neu angelegte Person veraendert, geschuetzt oder inzwischen verknuepft.");
        return person;
    }
    static void ApplyCreation(Project p,XmlElement command,XmlElement result,XmlElement plan,string journalPath,Action guard,XmlElement original=null){
        bool undo=original!=null;
        if(!command.HasAttribute("writePlanSha256"))throw new InvalidOperationException("Personenanlage nur im geprueften Schreibplan.");
        if(!undo){
            var spec=Doc("<people operation='create-person'/>").DocumentElement;
            foreach(string name in new[]{"FirstName","LastName","Abbreviation","IsOrganization"})if(plan.HasAttribute(name))spec.SetAttribute(name,plan.GetAttribute(name));
            if(!Same(plan,PrepareCreation(p,spec,command.GetAttribute("projectPath")).DocumentElement)||Hash(plan)!=command.GetAttribute("planSha256"))
                throw new InvalidOperationException("Personenanlage weicht vom validierten Plan ab.");
        }
        var d=Doc("<personJournal schema='1' state='attempted'/>");var log=d.DocumentElement;
        foreach(string key in new[]{"operation","projectPath","requestId","writePlanSha256","undoRequestId"})
            if(command.HasAttribute(key))log.SetAttribute(key,command.GetAttribute(key));
        log.SetAttribute("projectKey",p.Key);log.SetAttribute("planSha256",Hash(plan));log.AppendChild(d.ImportNode(plan,true));
        CitaviMacro.AtomicSave(d,journalPath);guard();
        if(undo){
            var person=VerifyCreatedPerson(p,original);
            log.SetAttribute("removedPersonId",person.Id.ToString());
            log.AppendChild(d.ImportNode(original["created"],true));CitaviMacro.AtomicSave(d,journalPath);
            guard();p.Persons.Remove(VerifyCreatedPerson(p,original));
            if(p.Persons.Any(x=>x.Id==person.Id))throw new InvalidOperationException("Person nicht entfernt.");
            result.SetAttribute("removedPersonId",person.Id.ToString());
        }else{
            var person=new Person(p,plan.GetAttribute("LastName"),plan.GetAttribute("FirstName"),"",plan.GetAttribute("Abbreviation"),"","",SwissAcademic.Sex.Unknown);
            if(person.IsOrganization!=(plan.GetAttribute("IsOrganization")=="true")||(person.Abbreviation??"")!=plan.GetAttribute("Abbreviation"))
                throw new InvalidOperationException("Körperschaft oder Abkürzung weicht vom Plan ab.");
            guard();p.Persons.Add(person);
            var created=d.CreateElement("created");created.AppendChild(DeletionMetadata(d,person,"person"));log.AppendChild(created);
            log.SetAttribute("createdPersonId",person.Id.ToString());result.SetAttribute("createdPersonId",person.Id.ToString());
        }
        log.SetAttribute("state","applied");CitaviMacro.AtomicSave(d,journalPath);result.SetAttribute("journal",journalPath);
    }
    public static XmlDocument Prepare(Project p,XmlElement specification,string projectPath){
        RequireSchema();if(specification.Name!="people")throw new InvalidOperationException("people erwartet.");
        string op=specification.GetAttribute("operation");
        if(op=="create-person")return PrepareCreation(p,specification,projectPath);
        if(!new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(op))throw new InvalidOperationException("Personenoperation nicht freigegeben.");
        var fields=new List<string>{"operation","maximumAffectedReferences"};fields.AddRange(op=="rename-person"?new[]{"personId","FirstName","LastName","MiddleName","Prefix","Suffix","Abbreviation","IsOrganization","Sex"}:op=="merge-persons"?new[]{"sourceId","targetId","deleteEmptySource"}:new[]{"referenceId","role"});Attributes(specification,fields);
        if(specification.SelectNodes("*").Count!=(op=="replace-reference-persons"?specification.SelectNodes("person").Count:0)||!String.IsNullOrWhiteSpace(specification.InnerText))throw new InvalidOperationException("Unbekannte Personenelemente oder Freitext.");
        foreach(XmlElement child in specification.SelectNodes("person")){Attributes(child,new[]{"id"});if(child.ChildNodes.Count!=0)throw new InvalidOperationException("Personen-ID muss skalar sein.");}
        int max;if(!Int32.TryParse(specification.GetAttribute("maximumAffectedReferences"),out max)||max<1||max>100)throw new InvalidOperationException("Explizite Obergrenze betroffener Titel (1 bis100) erforderlich.");
        var d=Doc("<personPlan schema='1' moduleVersion='"+ModuleVersion+"'><participants/></personPlan>");var root=d.DocumentElement;
        foreach(var pair in new[]{new[]{"operation",op},new[]{"projectKey",p.Key},new[]{"projectPath",projectPath},new[]{"id",Guid.NewGuid().ToString("N")},new[]{"maximumAffectedReferences",max.ToString()}})root.SetAttribute(pair[0],pair[1]);
        var ids=new HashSet<string>();
        if(op=="rename-person"){
            var person=PersonById(p,specification.GetAttribute("personId"));ids.Add(person.Id.ToString());root.SetAttribute("personId",person.Id.ToString());
            if(specification.HasAttribute("Sex")){
                string sx=specification.GetAttribute("Sex");
                if(specification.HasAttribute("IsOrganization")||!Enum.GetNames(typeof(SwissAcademic.Sex)).Contains(sx))
                    throw new InvalidOperationException("Geschlecht separat von der Organisationsumstellung angeben.");
                root.SetAttribute("Sex",sx);
                if(!specification.HasAttribute("FirstName")&&!specification.HasAttribute("LastName")){
                    specification=(XmlElement)specification.CloneNode(true);
                    specification.SetAttribute("FirstName",person.FirstName??"");
                    specification.SetAttribute("LastName",person.LastName??"");
                }
            }
            foreach(string field in new[]{"FirstName","LastName"}){if(!specification.HasAttribute(field))throw new InvalidOperationException("Neuer Personenname unvollstaendig.");CitaviMacro.ValidateValue(specification.GetAttribute(field),field);var descriptor=field=="LastName"?SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.LastName:SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.FirstName;if(descriptor.Clean(specification.GetAttribute(field))!=specification.GetAttribute(field))throw new InvalidOperationException("Personenname wuerde vom SDK normalisiert; exakten Wert planen.");root.SetAttribute(field,specification.GetAttribute(field));}
            if(String.IsNullOrWhiteSpace(root.GetAttribute("LastName")))throw new InvalidOperationException("Nachname fehlt.");
            if(specification.HasAttribute("Abbreviation")){string abbr=specification.GetAttribute("Abbreviation");CitaviMacro.ValidateValue(abbr,"Abbreviation");if(SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.Abbreviation.Clean(abbr)!=abbr)throw new InvalidOperationException("Personenabkuerzung wuerde vom SDK normalisiert; exakten Wert planen.");root.SetAttribute("Abbreviation",abbr);}
            foreach(string optField in new[]{"MiddleName","Prefix","Suffix"}){
                if(specification.HasAttribute(optField)){
                    string val=specification.GetAttribute(optField);CitaviMacro.ValidateValue(val,optField);
                    var desc=optField=="MiddleName"?SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.MiddleName:(optField=="Prefix"?SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.Prefix:SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.Suffix);
                    if(desc.Clean(val)!=val)throw new InvalidOperationException("Personenfeld "+optField+" wuerde vom SDK normalisiert; exakten Wert planen.");
                    root.SetAttribute(optField,val);
                }
            }
            if(specification.HasAttribute("IsOrganization")){
                string rawOrg=specification.GetAttribute("IsOrganization");
                if(rawOrg!="true"&&rawOrg!="false")throw new InvalidOperationException("IsOrganization muss 'true' oder 'false' sein.");
                if(rawOrg=="true"&&!String.IsNullOrEmpty(root.GetAttribute("FirstName")))throw new InvalidOperationException("Organisation darf keinen Vornamen (FirstName) haben.");
                if(rawOrg=="false"&&String.IsNullOrEmpty(root.GetAttribute("FirstName")))throw new InvalidOperationException("Person (IsOrganization='false') erfordert einen nicht-leeren Vornamen (FirstName), da Citavi leere Vornamen als Organisation fuehrt.");
                root.SetAttribute("IsOrganization",rawOrg);
            }
            // v0.6.0/v0.6.9: Pre-mutation uniqueness check matching Citavi's FormatFullName key (without Title) so duplicates fail cleanly BEFORE mutation.
            string targetFirst=root.GetAttribute("FirstName"),targetLast=root.GetAttribute("LastName");
            string targetMid=root.HasAttribute("MiddleName")?root.GetAttribute("MiddleName"):(person.MiddleName??"");
            string targetPre=root.HasAttribute("Prefix")?root.GetAttribute("Prefix"):(person.Prefix??"");
            string targetSuf=root.HasAttribute("Suffix")?root.GetAttribute("Suffix"):(person.Suffix??"");
            foreach(var other in p.Persons){
                if(other.Id==person.Id)continue;
                if(String.Equals(other.LastName??"",targetLast,StringComparison.OrdinalIgnoreCase)
                    &&String.Equals(other.FirstName??"",targetFirst,StringComparison.OrdinalIgnoreCase)
                    &&String.Equals(other.MiddleName??"",targetMid,StringComparison.OrdinalIgnoreCase)
                    &&String.Equals(other.Prefix??"",targetPre,StringComparison.OrdinalIgnoreCase)
                    &&String.Equals(other.Suffix??"",targetSuf,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("PERSON_NAME_NOT_UNIQUE: Zielname existiert bereits fuer Person "+other.Id+" ("+targetLast+(String.IsNullOrEmpty(targetFirst)?"":", "+targetFirst)+"). Nutze merge-persons oder replace-reference-persons.");
            }
        }else if(op=="merge-persons"){
            var source=PersonById(p,specification.GetAttribute("sourceId"));var target=PersonById(p,specification.GetAttribute("targetId"));if(source.Id==target.Id)throw new InvalidOperationException("Verschiedene Personen erforderlich.");
            bool deleteEmpty=false;
            if(specification.HasAttribute("deleteEmptySource")){
                string rawDel=specification.GetAttribute("deleteEmptySource");
                if(rawDel!="true"&&rawDel!="false")throw new InvalidOperationException("deleteEmptySource muss 'true' oder 'false' sein.");
                deleteEmpty=rawDel=="true";
            }
            if(deleteEmpty)root.SetAttribute("deleteEmptySource","true");
            root.SetAttribute("sourceId",source.Id.ToString());root.SetAttribute("targetId",target.Id.ToString());ids.Add(source.Id.ToString());ids.Add(target.Id.ToString());
        }else{
            string role=specification.GetAttribute("role");if(!new[]{"Authors","Editors","Collaborators"}.Contains(role))throw new InvalidOperationException("Nur Autor/Bearbeiter/Herausgeber ersetzen.");
            var r=p.References.FirstOrDefault(x=>x.Id.ToString()==specification.GetAttribute("referenceId"));if(r==null)throw new InvalidOperationException("Zieltitel fehlt.");
            root.SetAttribute("role",role);root.SetAttribute("referenceId",r.Id.ToString());
            var wanted=specification.SelectNodes("person").Cast<XmlElement>().Select(x=>PersonById(p,x.GetAttribute("id")).Id.ToString()).ToArray();if(wanted.Distinct().Count()!=wanted.Length||wanted.Length>100)throw new InvalidOperationException("Doppelte oder zu viele Rollenpersonen.");
            root.SetAttribute("replacementIds",String.Join(",",wanted));foreach(var person in Collection(r,role))ids.Add(person.Id.ToString());foreach(string id in wanted)ids.Add(id);
            // Empty before+after is a no-op and has no participants.
            if(ids.Count==0)throw new InvalidOperationException("Leerer unveraenderter Auftrag.");
        }
        foreach(string id in ids.OrderBy(x=>x,StringComparer.Ordinal)){
            var person=PersonById(p,id);CitaviMacro.ValidateValue(person.FirstName??"","vorheriger Vorname");CitaviMacro.ValidateValue(person.LastName??"","vorheriger Nachname");if(person.Protected)throw new InvalidOperationException("Geschuetzte Person nicht bearbeiten.");
            if(op!="replace-reference-persons"&&person.EntityLinks.Any())throw new InvalidOperationException("Weitere EntityLinks vorhanden; vollstaendigen Umfang zuerst klaeren.");
            var e=d.CreateElement("person");e.SetAttribute("id",id);root["participants"].AppendChild(e);
        }
        var before=Capture(p,root);var after=(XmlElement)before.CloneNode(true);
        if(op=="rename-person"){
            var person=(XmlElement)after.SelectSingleNode("persons/person[@id='"+root.GetAttribute("personId")+"']");
            person.SetAttribute("FirstName",root.GetAttribute("FirstName"));
            person.SetAttribute("LastName",root.GetAttribute("LastName"));
            foreach(string optF in new[]{"MiddleName","Prefix","Suffix","Abbreviation"})if(root.HasAttribute(optF))person.SetAttribute(optF,root.GetAttribute(optF));
            if(root.HasAttribute("Sex")){
                person.SetAttribute("Sex",root.GetAttribute("Sex"));
                person.SetAttribute("IsOrganization",String.IsNullOrEmpty(root.GetAttribute("FirstName"))?"True":"False");
            }
            if(root.HasAttribute("IsOrganization")){
                bool wantOrg=root.GetAttribute("IsOrganization")=="true";
                if(wantOrg){person.SetAttribute("Sex","Neutral");person.SetAttribute("IsOrganization","True");}
                else{if(person.GetAttribute("Sex")=="Neutral")person.SetAttribute("Sex","Unknown");person.SetAttribute("IsOrganization","False");}
            }
        }else if(op=="replace-reference-persons")((XmlElement)after.SelectSingleNode("references/reference[@id='"+root.GetAttribute("referenceId")+"']")).SetAttribute(root.GetAttribute("role"),root.GetAttribute("replacementIds"));
        else{
            string source=root.GetAttribute("sourceId"),target=root.GetAttribute("targetId");
            foreach(XmlElement edge in after.SelectNodes("references/reference|series/series"))foreach(string role in edge.Name=="series"?new[]{"Editors"}:Roles)edge.SetAttribute(role,String.Join(",",Parts(edge,role).Select(x=>x==source?target:x).Distinct()));
        }
        if(DeletesSource(root))root.AppendChild(DeletionMetadata(d,PersonById(p,root.GetAttribute("sourceId"))));
        else if(Same(before,after))throw new InvalidOperationException("Keine Aenderung geplant.");
        foreach(var item in new[]{new{Tag="before",State=before},new{Tag="after",State=after}}){var e=d.CreateElement(item.Tag);e.AppendChild(d.ImportNode(item.State,true));root.AppendChild(e);}
        return d;
    }
    sealed class Step {public XmlElement Before,After;public Action Write,Restore;public XmlElement Receipt;public bool AllowsDerivedSex,IsExplicitSexStep,Verified;}
    static void RequirePlan(Project p,XmlElement plan,string operation,string path,string hash){
        Guid id;if(plan.Name!="personPlan"||plan.GetAttribute("schema")!="1"||plan.GetAttribute("moduleVersion")!=ModuleVersion||plan.GetAttribute("projectKey")!=p.Key||plan.GetAttribute("projectPath")!=path||plan.GetAttribute("operation")!=operation||!Guid.TryParseExact(plan.GetAttribute("id"),"N",out id)||Hash(plan)!=hash||plan.SelectNodes("before/state").Count!=1||plan.SelectNodes("after/state").Count!=1)throw new InvalidOperationException("Personenplan, Hash oder Projektbindung stimmt nicht.");
        // Re-derive the proposed after-state from the actual, still unchanged SDK state.
        // A matching hash alone never makes arbitrary XML payloads writable.
        var spec=Doc("<people/>").DocumentElement;spec.SetAttribute("operation",operation);spec.SetAttribute("maximumAffectedReferences",plan.GetAttribute("maximumAffectedReferences"));
        foreach(string field in new[]{"personId","FirstName","LastName","MiddleName","Prefix","Suffix","Abbreviation","IsOrganization","Sex","sourceId","targetId","deleteEmptySource","referenceId","role"})if(plan.HasAttribute(field))spec.SetAttribute(field,plan.GetAttribute(field));
        foreach(string personId in Parts(plan,"replacementIds")){var e=spec.OwnerDocument.CreateElement("person");e.SetAttribute("id",personId);spec.AppendChild(e);}
        var derived=Prepare(p,spec,path).DocumentElement;
        if(DeletesSource(derived)&&(plan.SelectNodes("deletedSource").Count!=1||!Same(derived["deletedSource"],plan["deletedSource"])))
            throw new InvalidOperationException("ALTWERTKONFLIKT: Quellperson vor Loeschung veraendert.");
        if(!Same((XmlElement)derived.SelectSingleNode("before/state"),(XmlElement)plan.SelectSingleNode("before/state"))||!Same((XmlElement)derived.SelectSingleNode("after/state"),(XmlElement)plan.SelectSingleNode("after/state")))throw new InvalidOperationException("ALTWERTKONFLIKT oder manipulierte Personenplanung.");
    }
    static List<Step> Steps(Project p,XmlElement plan,XmlElement before,XmlElement after,Action guard,bool isUndoOp){
        var steps=new List<Step>();var model=(XmlElement)before.CloneNode(true);
        bool isRenamePlan=plan.GetAttribute("operation")=="rename-person";
        string renameTargetId=isRenamePlan?plan.GetAttribute("personId"):"";
        foreach(XmlElement name in after.SelectNodes("persons/person")){
            var person=PersonById(p,name.GetAttribute("id"));
            string pid=person.Id.ToString();
            var old=(XmlElement)model.SelectSingleNode("persons/person[@id='"+pid+"']");
            SwissAcademic.Sex oldSexVal=ParseSexStrict(old.GetAttribute("Sex"));
            SwissAcademic.Sex newSexVal=ParseSexStrict(name.GetAttribute("Sex"));
            bool isRenameTarget=isRenamePlan&&pid==renameTargetId;
            bool firstNameDiff=old.GetAttribute("FirstName")!=name.GetAttribute("FirstName");
            foreach(string field in new[]{"LastName","FirstName","MiddleName","Prefix","Suffix","Abbreviation"}){
                string from=old.GetAttribute(field),to=name.GetAttribute(field);if(from==to)continue;
                string attribute=field;
                SwissAcademic.Sex fromSexCaptured=oldSexVal;
                SwissAcademic.Sex targetSexCaptured=newSexVal;
                var prev=(XmlElement)model.CloneNode(true);old.SetAttribute(field,to);
                // On undo-persons FirstName restore, also restore trusted target Sex (and IsOrganization) if Citavi SDK re-infers Sex.
                if((isUndoOp||plan.HasAttribute("Sex"))&&isRenameTarget&&attribute=="FirstName"){
                    old.SetAttribute("Sex",name.GetAttribute("Sex"));
                    old.SetAttribute("IsOrganization",name.GetAttribute("IsOrganization"));
                }else if(!isUndoOp&&isRenameTarget&&attribute=="FirstName"&&plan.HasAttribute("IsOrganization")&&old.GetAttribute("Sex")==name.GetAttribute("Sex")){
                    // Citavi derives IsOrganization=False when FirstName becomes non-empty even when planned Sex stays Unknown.
                    old.SetAttribute("IsOrganization",name.GetAttribute("IsOrganization"));
                }
                var next=(XmlElement)model.CloneNode(true);
                bool allowsDerived=!isUndoOp&&!plan.HasAttribute("Sex")&&isRenameTarget&&attribute=="FirstName";
                steps.Add(new Step{
                    Before=prev,
                    After=next,
                    AllowsDerivedSex=allowsDerived,
                    Write=delegate{
                        typeof(Person).GetProperty(attribute).SetValue(person,to,null);
                        if((isUndoOp||plan.HasAttribute("Sex"))&&isRenameTarget&&attribute=="FirstName"&&person.Sex!=targetSexCaptured){
                            guard();
                            person.Sex=targetSexCaptured;
                        }
                    },
                    Restore=delegate{
                        typeof(Person).GetProperty(attribute).SetValue(person,from,null);
                        if(isRenameTarget&&attribute=="FirstName"&&person.Sex!=fromSexCaptured){
                            guard();
                            person.Sex=fromSexCaptured;
                        }
                    }
                });
            }
            if(isRenameTarget&&(isUndoOp&&firstNameDiff||plan.HasAttribute("IsOrganization")||plan.HasAttribute("Sex"))&&old.GetAttribute("Sex")!=name.GetAttribute("Sex")){
                var prev=(XmlElement)model.CloneNode(true);
                old.SetAttribute("Sex",name.GetAttribute("Sex"));
                old.SetAttribute("IsOrganization",name.GetAttribute("IsOrganization"));
                var next=(XmlElement)model.CloneNode(true);
                SwissAcademic.Sex targetSexCaptured=newSexVal;
                SwissAcademic.Sex restoreSexCaptured=oldSexVal;
                steps.Add(new Step{
                    Before=prev,
                    After=next,
                    IsExplicitSexStep=true,
                    Write=delegate{person.Sex=targetSexCaptured;},
                    Restore=delegate{person.Sex=restoreSexCaptured;}
                });
            }
        }
        foreach(XmlElement edge in after.SelectNodes("references/reference|series/series")){
            string kind=edge.Name,id=edge.GetAttribute("id");
            foreach(string role in kind=="series"?new[]{"Editors"}:Roles){
                var old=(XmlElement)model.SelectSingleNode((kind=="series"?"series/series":"references/reference")+"[@id='"+id+"']");string[] oldIds=Parts(old,role),newIds=Parts(edge,role);if(oldIds.SequenceEqual(newIds))continue;
                // Clear and each Add are separate journaled SDK mutations.
                Action clear;Action<Person> add;
                if(kind=="series"){var s=p.SeriesTitles.First(x=>x.Id.ToString()==id);clear=delegate{s.Editors.Clear();};add=delegate(Person person){s.Editors.Add(person);};}
                else{var c=Collection(p.References.First(x=>x.Id.ToString()==id),role);clear=delegate{c.Clear();};add=delegate(Person person){c.Add(person);};}
                var values=oldIds.ToList();
                Action<string[]> restore=delegate(string[] previous){guard();clear();foreach(string personId in previous){guard();add(PersonById(p,personId));}};
                var prev=(XmlElement)model.CloneNode(true);old.SetAttribute(role,"");var next=(XmlElement)model.CloneNode(true);string[] clearBefore=values.ToArray();
                steps.Add(new Step{Before=prev,After=next,Write=clear,Restore=delegate{restore(clearBefore);}});values.Clear();
                foreach(string personId in newIds){
                    string selected=personId;string[] previous=values.ToArray();prev=(XmlElement)model.CloneNode(true);values.Add(personId);old.SetAttribute(role,String.Join(",",values));next=(XmlElement)model.CloneNode(true);
                    steps.Add(new Step{Before=prev,After=next,Write=delegate{add(PersonById(p,selected));},Restore=delegate{restore(previous);}});
                }
            }
        }
        if(!Same(model,after)||(steps.Count==0&&!DeletesSource(plan)))throw new InvalidOperationException("Personenplan enthaelt nicht unterstuetzte Aenderungen.");return steps;
    }
    public static void Execute(Project p,XmlElement command,XmlElement result,bool writes,string journalPath,Action guard,Action<int> injectFailure=null){
        if(!writes||guard==null)throw new InvalidOperationException("Schreibfreigabe/Pflicht-Guard fehlt.");guard();CitaviMacro.EnsureNewJournal(journalPath);
        if(command.SelectNodes("personPlan").Count!=1)throw new InvalidOperationException("Genau ein Personenplan erforderlich.");var plan=command["personPlan"];
        if(command.GetAttribute("operation")=="create-person"){ApplyCreation(p,command,result,plan,journalPath,guard);return;}
        RequirePlan(p,plan,command.GetAttribute("operation"),command.GetAttribute("projectPath"),command.GetAttribute("planSha256"));
        Apply(p,command,result,plan,(XmlElement)plan.SelectSingleNode("before/state"),(XmlElement)plan.SelectSingleNode("after/state"),journalPath,guard,injectFailure);
    }
    static void Apply(Project p,XmlElement command,XmlElement result,XmlElement plan,XmlElement before,XmlElement after,string journalPath,Action guard,Action<int> injectFailure,string[] personFields=null){
        var activeFields=personFields??DetectPersonFields(before);
        bool isUndoOp=command.GetAttribute("operation")=="undo-persons";
        var steps=Steps(p,plan,before,after,guard,isUndoOp);var d=Doc("<personJournal><steps/></personJournal>");var root=d.DocumentElement;
        foreach(var pair in new[]{new[]{"schema","1"},new[]{"state","prepared"},new[]{"projectKey",p.Key},new[]{"projectPath",command.GetAttribute("projectPath")},new[]{"requestId",command.GetAttribute("requestId")},new[]{"operation",command.GetAttribute("operation")},new[]{"planSha256",Hash(plan)}})root.SetAttribute(pair[0],pair[1]);
        if(command.HasAttribute("writePlanSha256"))root.SetAttribute("writePlanSha256",command.GetAttribute("writePlanSha256"));
        root.AppendChild(d.ImportNode(plan,true));var from=d.CreateElement("before");from.AppendChild(d.ImportNode(before,true));root.AppendChild(from);var to=d.CreateElement("after");to.AppendChild(d.ImportNode(after,true));root.AppendChild(to);
        if((long)root.OuterXml.Length+steps.Count*384L+before.OuterXml.Length+2048>7*1024*1024)throw new InvalidOperationException("Personenjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
        CitaviMacro.AtomicSave(d,journalPath);result.SetAttribute("journal",journalPath);var touched=new List<Step>();int index=0;
        bool isRenamePlan=plan.GetAttribute("operation")=="rename-person";
        string renamePersonId=isRenamePlan?plan.GetAttribute("personId"):"";
        var effectiveAfter=(XmlElement)after.CloneNode(true);
        bool sourceRemoved=false;
        XmlElement deletionStep=null;
        string removedSourceId="";
        try{
            for(int si=0;si<steps.Count;si++){
                var step=steps[si];
                guard();if(!Same(Capture(p,plan,activeFields),step.Before))throw new InvalidOperationException("Personenbezug hat sich waehrend des Auftrags geaendert.");
                if(injectFailure!=null)injectFailure(index);
                var e=d.CreateElement("step");e.SetAttribute("index",(index++).ToString());e.SetAttribute("state","attempted");e.SetAttribute("beforeSha256",Hash(step.Before));e.SetAttribute("afterSha256",Hash(step.After));root["steps"].AppendChild(e);step.Receipt=e;touched.Add(step);CitaviMacro.AtomicSave(d,journalPath);
                step.Write();
                var observed=Capture(p,plan,activeFields);
                bool stepOk=step.AllowsDerivedSex?SameIgnoringDerivedPersonFields(observed,step.After,renamePersonId):Same(observed,step.After);
                if(!stepOk)throw new InvalidOperationException("Personen-Sollwertabweichung; SDK-Aenderung nicht exakt bestaetigt.");
                if(step.AllowsDerivedSex&&!Same(observed,step.After)){
                    SyncDerivedPersonFields(step.After,observed,renamePersonId);
                    e.SetAttribute("afterSha256",Hash(step.After));
                    bool hasLaterExplicitSex=false;
                    for(int ni=si+1;ni<steps.Count;ni++){
                        SyncDerivedPersonFields(steps[ni].Before,observed,renamePersonId);
                        if(steps[ni].IsExplicitSexStep)hasLaterExplicitSex=true;
                        else SyncDerivedPersonFields(steps[ni].After,observed,renamePersonId);
                    }
                    if(!hasLaterExplicitSex)SyncDerivedPersonFields(effectiveAfter,observed,renamePersonId);
                }
                step.Verified=true;
                e.SetAttribute("state","verified");CitaviMacro.AtomicSave(d,journalPath);
            }
            var finalActual=Capture(p,plan,activeFields);
            if(!Same(finalActual,effectiveAfter))throw new InvalidOperationException("Personen-Endzustand abweichend.");
            if(!isUndoOp&&isRenamePlan&&!Same(effectiveAfter,after)){
                var toNode=root["after"];toNode.RemoveAll();toNode.AppendChild(d.ImportNode(effectiveAfter,true));
            }
            int deletedCount=0;
            if(!isUndoOp&&DeletesSource(plan)){
                removedSourceId=plan.GetAttribute("sourceId");
                var srcPerson=PersonById(p,removedSourceId);
                if(srcPerson.Protected||srcPerson.EntityLinks.Any())throw new InvalidOperationException("Quellperson ist geschuetzt oder hat EntityLinks; Loeschung verweigert.");
                bool stillLinked=p.References.Any(r=>Roles.Any(role=>Collection(r,role).Any(x=>x.Id==srcPerson.Id)))||p.SeriesTitles.Any(s=>s.Editors.Any(x=>x.Id==srcPerson.Id));
                if(stillLinked)throw new InvalidOperationException("Quellperson hat noch Verknuepfungen; Loeschung verweigert.");
                guard();
                // P1.7: Persist deletion intent and mark attempted BEFORE calling SDK Remove!
                if(injectFailure!=null)injectFailure(index);
                var metadata=plan["deletedSource"];
                root.AppendChild(d.ImportNode(metadata,true));
                deletionStep=d.CreateElement("step");
                deletionStep.SetAttribute("index",index.ToString());
                deletionStep.SetAttribute("kind","delete-source");
                deletionStep.SetAttribute("state","attempted");
                deletionStep.SetAttribute("sourceSha256",Hash(metadata));
                root["steps"].AppendChild(deletionStep);
                root.SetAttribute("sourceDeletion","pending");
                CitaviMacro.AtomicSave(d,journalPath);
                sourceRemoved=true;
                p.Persons.Remove(srcPerson);
                if(p.Persons.Any(x=>x.Id==srcPerson.Id))throw new InvalidOperationException("Quellperson wurde vom SDK nicht entfernt.");
                root.RemoveAttribute("sourceDeletion");
                deletionStep.SetAttribute("state","verified");
                root.SetAttribute("sourceDeleted","true");
                deletedCount=1;
            }
            root.SetAttribute("state","applied");CitaviMacro.AtomicSave(d,journalPath);
            result.SetAttribute("personOutcome","applied");result.SetAttribute("journal",journalPath);result.SetAttribute("affectedReferences",after["references"].ChildNodes.Count.ToString());result.SetAttribute("personsDeleted",deletedCount.ToString());
            return;
        }catch{
            bool restored=true;
            // P1.7: If source person was removed before an error (e.g. final AtomicSave failure), recreate it FIRST before reversing links!
            if(sourceRemoved&&!String.IsNullOrEmpty(removedSourceId)){
                try{
                    if(!p.Persons.Any(x=>x.Id.ToString()==removedSourceId)){
                        guard();
                        RecreateDeletedPerson(p,plan["deletedSource"],removedSourceId);
                    }
                    root.RemoveAttribute("sourceDeleted");
                    root.SetAttribute("sourceDeletion","rolled-back");
                    deletionStep.SetAttribute("rollback","verified");
                }catch{restored=false;root.SetAttribute("sourceDeletion","rollback-failed");}
            }
            foreach(var step in touched.AsEnumerable().Reverse()){
                try{
                    var actual=Capture(p,plan,activeFields);if(Same(actual,step.Before)){step.Receipt.SetAttribute("rollback","not-mutated");continue;}
                    bool canRollback=Same(actual,step.After)||(!step.Verified&&step.AllowsDerivedSex&&SameIgnoringDerivedPersonFields(actual,step.After,renamePersonId));
                    if(!canRollback)throw new InvalidOperationException("Unklare oder fremde Teilmutation; nicht ueberschreiben.");
                    guard();step.Restore();if(!Same(Capture(p,plan,activeFields),step.Before))throw new InvalidOperationException("Ruecklesen nach Ruecknahme abweichend.");step.Receipt.SetAttribute("rollback","verified");
                }catch{restored=false;step.Receipt.SetAttribute("rollback","failed");}
            }
            try{var actual=Capture(p,plan,activeFields);if(!Same(actual,before))restored=false;var actualNode=d.CreateElement("actualAfterFailure");actualNode.AppendChild(d.ImportNode(actual,true));root.AppendChild(actualNode);}catch{restored=false;root.SetAttribute("actualStateReadable","false");}
            root.SetAttribute("state",restored?"rolled-back":"rollback-failed");CitaviMacro.AtomicSave(d,journalPath);result.SetAttribute("personOutcome",root.GetAttribute("state"));throw;
        }
    }
    public static void Undo(Project p,XmlElement command,XmlElement result,bool writes,string oldJournal,string newJournal,Action guard,Action<int> injectFailure=null){
        if(!writes||guard==null)throw new InvalidOperationException("Schreibfreigabe/Pflicht-Guard fehlt.");guard();CitaviMacro.EnsureNewJournal(newJournal);
        var old=CitaviMacro.LoadXml(oldJournal).DocumentElement;
        if(command.GetAttribute("operation")!="undo-persons")throw new InvalidOperationException("Expliziter Personen-Undo erforderlich.");
        if(old.Name!="personJournal"||old.GetAttribute("state")!="applied"||old.GetAttribute("schema")!="1"||old.GetAttribute("projectKey")!=p.Key||old.GetAttribute("projectPath")!=command.GetAttribute("projectPath")||old.GetAttribute("requestId")!=command.GetAttribute("undoRequestId")||old.SelectNodes("personPlan").Count!=1)throw new InvalidOperationException("Personenjournal passt nicht zum Projekt oder ist nicht angewendet.");
        var plan=old["personPlan"];
        if(plan.Name!="personPlan"||plan.GetAttribute("schema")!="1"||!CompatibleModuleVersions.Contains(plan.GetAttribute("moduleVersion"))||plan.GetAttribute("projectKey")!=p.Key||plan.GetAttribute("projectPath")!=command.GetAttribute("projectPath")||Hash(plan)!=old.GetAttribute("planSha256"))throw new InvalidOperationException("Personenjournal/Planhash abweichend.");
        string op=plan.GetAttribute("operation");
        if(op=="create-person"){ApplyCreation(p,command,result,plan,newJournal,guard,old);return;}
        if(!new[]{"rename-person","replace-reference-persons","merge-persons"}.Contains(op))throw new InvalidOperationException("Personenoperation nicht freigegeben.");
        if(op=="replace-reference-persons"&&!new[]{"Authors","Editors","Collaborators"}.Contains(plan.GetAttribute("role")))throw new InvalidOperationException("Nur Autor/Bearbeiter/Herausgeber ersetzen.");
        ValidateDeletionReceipt(old,plan);
        bool sourceWasDeleted=DeletesSource(plan);
        string deletedSourceId=sourceWasDeleted?plan.GetAttribute("sourceId"):"";
        foreach(string id in Participants(plan)){
            if(sourceWasDeleted&&id==deletedSourceId){
                if(p.Persons.Any(x=>x.Id.ToString()==id))throw new InvalidOperationException("ALTWERTKONFLIKT: Geloeschte Quellperson existiert bereits wieder.");
                continue;
            }
            if(PersonById(p,id).Protected)throw new InvalidOperationException("Geschuetzte Person nicht bearbeiten.");
        }
        var after=(XmlElement)old.SelectSingleNode("after/state");var before=(XmlElement)old.SelectSingleNode("before/state");
        var planBefore=(XmlElement)plan.SelectSingleNode("before/state");var planAfter=(XmlElement)plan.SelectSingleNode("after/state");
        bool firstNameChanged=false;
        if(op=="rename-person"&&planBefore!=null&&planAfter!=null){
            var pb=(XmlElement)planBefore.SelectSingleNode("persons/person[@id='"+plan.GetAttribute("personId")+"']");
            var pa=(XmlElement)planAfter.SelectSingleNode("persons/person[@id='"+plan.GetAttribute("personId")+"']");
            firstNameChanged=pb!=null&&pa!=null&&pb.GetAttribute("FirstName")!=pa.GetAttribute("FirstName");
        }
        bool afterMatchesPlan=(op=="rename-person"&&firstNameChanged)?SameIgnoringDerivedPersonFields(after,planAfter,plan.GetAttribute("personId")):Same(after,planAfter);
        if(old.GetAttribute("operation")!=op||after==null||before==null||planBefore==null||planAfter==null||!Same(before,planBefore)||!afterMatchesPlan||old.SelectNodes("steps/step").Count==0||old.SelectNodes("steps/step[not(@state='verified')]").Count>0)throw new InvalidOperationException("Unvollstaendiges oder veraendertes Ursprungsjournal; Undo von Undo nicht freigegeben.");
        foreach(XmlElement pbNode in planBefore.SelectNodes("persons/person")){
            var paNode=(XmlElement)planAfter.SelectSingleNode("persons/person[@id='"+pbNode.GetAttribute("id")+"']");
            if(paNode==null)throw new InvalidOperationException("Unzulaessige Sex-/IsOrganization-Aenderung im eingebetteten Personenplan.");
            bool explicitOrgAllowed=op=="rename-person"&&pbNode.GetAttribute("id")==plan.GetAttribute("personId")&&plan.HasAttribute("IsOrganization");
            if(op=="rename-person"&&pbNode.GetAttribute("id")==plan.GetAttribute("personId")&&plan.HasAttribute("Sex")){
                if(paNode.GetAttribute("Sex")!=plan.GetAttribute("Sex")||!Same(planAfter,after))
                    throw new InvalidOperationException("Abweichendes Geschlecht im Journal.");
            }else if(explicitOrgAllowed){
                bool wantOrg=plan.GetAttribute("IsOrganization")=="true";
                string expSex=wantOrg?"Neutral":(pbNode.GetAttribute("Sex")=="Neutral"?"Unknown":pbNode.GetAttribute("Sex"));
                string expOrg=wantOrg?"True":"False";
                if(paNode.GetAttribute("Sex")!=expSex||paNode.GetAttribute("IsOrganization")!=expOrg)
                    throw new InvalidOperationException("Unzulaessige Sex-/IsOrganization-Aenderung im eingebetteten Personenplan.");
            }else if(pbNode.GetAttribute("Sex")!=paNode.GetAttribute("Sex")||pbNode.GetAttribute("IsOrganization")!=paNode.GetAttribute("IsOrganization")){
                throw new InvalidOperationException("Unzulaessige Sex-/IsOrganization-Aenderung im eingebetteten Personenplan.");
            }
        }
        foreach(XmlElement personNode in before.SelectNodes("persons/person")){
            string first=personNode.GetAttribute("FirstName"),last=personNode.GetAttribute("LastName");
            CitaviMacro.ValidateValue(first,"FirstName");CitaviMacro.ValidateValue(last,"LastName");
            if(SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.FirstName.Clean(first)!=first||SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.LastName.Clean(last)!=last)throw new InvalidOperationException("Personenname wuerde vom SDK normalisiert; Ruecknahme gestoppt.");if(personNode.HasAttribute("Abbreviation")){string abbr=personNode.GetAttribute("Abbreviation");CitaviMacro.ValidateValue(abbr,"Abbreviation");if(SwissAcademic.Citavi.Metadata.PersonPropertyDescriptor.Abbreviation.Clean(abbr)!=abbr)throw new InvalidOperationException("Abkuerzung wuerde vom SDK normalisiert; Ruecknahme gestoppt.");}
            ParseSexStrict(personNode.GetAttribute("Sex"));
            if(String.IsNullOrWhiteSpace(last))throw new InvalidOperationException("Nachname fehlt.");
        }
        foreach(XmlElement personNode in after.SelectNodes("persons/person")){
            ParseSexStrict(personNode.GetAttribute("Sex"));
        }
        if(op=="replace-reference-persons"){
            string targetRef=plan.GetAttribute("referenceId"),targetRole=plan.GetAttribute("role");
            if(!Same(before["persons"],after["persons"])||!Same(before["series"],after["series"]))throw new InvalidOperationException("Unzulaessige Aenderung im Rollen-Undo-Journal.");
            foreach(XmlElement refAfter in after.SelectNodes("references/reference")){
                var refBefore=(XmlElement)before.SelectSingleNode("references/reference[@id='"+refAfter.GetAttribute("id")+"']");
                if(refBefore==null)throw new InvalidOperationException("Unvollstaendiger Titelstand im Rollen-Undo-Journal.");
                foreach(string role in Roles)if((refAfter.GetAttribute("id")!=targetRef||role!=targetRole)&&refBefore.GetAttribute(role)!=refAfter.GetAttribute(role))throw new InvalidOperationException("Unzulaessige Rollen- oder Titelaenderung im Undo-Journal.");
            }
        }
        if(op=="rename-person"&&(!Same(before["references"],after["references"])||!Same(before["series"],after["series"])))throw new InvalidOperationException("Unzulaessige Aenderung im Umbenennungs-Undo-Journal.");
        bool sourceRecreationAttempted=false;
        string[] journalFields=DetectPersonFields(after);
        try{
            if(sourceWasDeleted){
                var srcNode=(XmlElement)before.SelectSingleNode("persons/person[@id='"+deletedSourceId+"']");
                guard();
                sourceRecreationAttempted=true;
                RecreateDeletedPerson(p,old["deletedSource"]??srcNode,deletedSourceId);
            }
            var current=Capture(p,plan,journalFields);
            if(!Same(current,after))throw new InvalidOperationException("ALTWERTKONFLIKT vor Personen-Undo.");
            Apply(p,command,result,plan,after,before,newJournal,guard,injectFailure,journalFields);
        }catch(Exception failure){
            if(sourceRecreationAttempted&&!String.IsNullOrEmpty(deletedSourceId)){
                string remains="";
                try{
                    var existing=p.Persons.FirstOrDefault(x=>x.Id.ToString()==deletedSourceId);
                    if(existing!=null){
                        // Removing a person also removes its links. Only an unlinked one may go again.
                        if(existing.Protected||existing.EntityLinks.Any()||p.References.Any(r=>Roles.Any(role=>Collection(r,role).Any(x=>x.Id==existing.Id)))||p.SeriesTitles.Any(s=>s.Editors.Any(x=>x.Id==existing.Id)))
                            remains="Sie ist verknüpft oder geschützt.";
                        else{guard();p.Persons.Remove(existing);}
                    }
                }catch(Exception cleanup){remains=cleanup.Message;}
                if(remains!="")throw new InvalidOperationException(failure.Message+" Die wiederhergestellte Person "+deletedSourceId+" bleibt im Projekt. "+remains,failure);
            }
            throw;
        }
    }
    public static void ValidateUndoPrecheck(Project p,XmlElement old,string projectPath,string undoRequestId,HashSet<string> ignoreTitleRefs=null,HashSet<string> laterSeriesRefs=null,HashSet<string> laterPersonRefs=null,HashSet<string> laterFullRefs=null,HashSet<string> laterPersonIds=null,HashSet<string> laterSeriesEditorIds=null,HashSet<string> laterTypeRefs=null,HashSet<string> laterTypeRoles=null){
        if(old==null||old.Name!="personJournal"||old.GetAttribute("state")!="applied"||old.GetAttribute("schema")!="1"||old.GetAttribute("projectKey")!=p.Key||old.GetAttribute("projectPath")!=projectPath||old.GetAttribute("requestId")!=undoRequestId||old.SelectNodes("personPlan").Count!=1)
            throw new InvalidOperationException("Personenjournal passt nicht zum Projekt oder ist nicht angewendet.");
        var plan=old["personPlan"];
        if(plan.Name!="personPlan"||plan.GetAttribute("schema")!="1"||!CompatibleModuleVersions.Contains(plan.GetAttribute("moduleVersion"))||Hash(plan)!=old.GetAttribute("planSha256"))
            throw new InvalidOperationException("Personenjournal/Planhash abweichend.");
        string op=plan.GetAttribute("operation");
        ValidateDeletionReceipt(old,plan);
        bool sourceWasDeleted=DeletesSource(plan);
        string deletedSourceId=sourceWasDeleted?plan.GetAttribute("sourceId"):"";
        var participantSet=new HashSet<string>(Participants(plan),StringComparer.Ordinal);
        foreach(string id in participantSet){
            if(sourceWasDeleted&&id==deletedSourceId){
                if(p.Persons.Any(x=>x.Id.ToString()==id))throw new InvalidOperationException("ALTWERTKONFLIKT: Geloeschte Quellperson existiert bereits wieder.");
                continue;
            }
            if(laterPersonIds!=null&&laterPersonIds.Contains(id))continue;
            if(PersonById(p,id).Protected)throw new InvalidOperationException("Geschuetzte Person nicht bearbeiten.");
        }
        var after=(XmlElement)old.SelectSingleNode("after/state");
        if(after==null)throw new InvalidOperationException("Personenjournal-Endzustand fehlt.");
        string[] journalFields=DetectPersonFields(after);
        // P1: Validate per-entity independently; excuse laterSeriesRefs ONLY when the reference does NOT directly reference any participant in Roles.
        var liveAffectedRefs=Affected(p,plan);
        var recordedRefs=new HashSet<string>(after.SelectNodes("references/reference").Cast<XmlElement>().Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);
        foreach(string rid in liveAffectedRefs){
            if(recordedRefs.Contains(rid))continue;
            if(laterPersonRefs!=null&&laterPersonRefs.Contains(rid))continue;
            if(laterFullRefs!=null&&laterFullRefs.Contains(rid))continue;
            if(op!="replace-reference-persons"&&laterSeriesRefs!=null&&laterSeriesRefs.Contains(rid)){
                var extraR=p.References.FirstOrDefault(x=>x.Id.ToString()==rid);
                bool hasDirectRole=extraR!=null&&Roles.Any(role=>Collection(extraR,role).Any(x=>participantSet.Contains(x.Id.ToString())));
                if(!hasDirectRole)continue;
            }
            // A later type change of the same plan gave this title its parent or moved its roles. That step checks both itself.
            if(laterTypeRefs!=null&&laterTypeRefs.Contains(rid)){
                var changed=p.References.First(x=>x.Id.ToString()==rid);
                if(Roles.All(role=>(laterTypeRoles!=null&&laterTypeRoles.Contains(rid+"|"+role))||!Collection(changed,role).Any(x=>participantSet.Contains(x.Id.ToString())))&&
                    (changed.SeriesTitle==null||!changed.SeriesTitle.Editors.Any(x=>participantSet.Contains(x.Id.ToString()))))continue;
            }
            throw new InvalidOperationException("ALTWERTKONFLIKT: Zusaetzlicher betroffener Titel "+rid+" seit Personenoperation.");
        }
        if(op!="replace-reference-persons"){
            var survivingIds=new HashSet<string>(participantSet.Where(id=>!sourceWasDeleted||id!=deletedSourceId),StringComparer.Ordinal);
            var liveAffectedSeries=new HashSet<string>(p.SeriesTitles.Where(s=>s.Editors.Any(y=>survivingIds.Contains(y.Id.ToString()))).Select(s=>s.Id.ToString()),StringComparer.Ordinal);
            var recordedSeries=new HashSet<string>(after.SelectNodes("series/series").Cast<XmlElement>().Select(x=>x.GetAttribute("id")),StringComparer.Ordinal);
            foreach(string sid in liveAffectedSeries){
                if(!recordedSeries.Contains(sid)&&(laterSeriesEditorIds==null||!laterSeriesEditorIds.Contains(sid)))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Zusaetzliche betroffene Reihe "+sid+" seit Personenoperation.");
            }
            foreach(string sid in recordedSeries){
                if(!liveAffectedSeries.Contains(sid)&&(laterSeriesEditorIds==null||!laterSeriesEditorIds.Contains(sid)))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Reihe "+sid+" hat Personenverknuepfung seit Personenoperation verloren.");
            }
        }
        foreach(XmlElement pNode in after.SelectNodes("persons/person")){
            string pid=pNode.GetAttribute("id");
            if(sourceWasDeleted&&pid==deletedSourceId)continue;
            if(laterPersonIds!=null&&laterPersonIds.Contains(pid))continue;
            var liveP=PersonById(p,pid);
            foreach(string f in journalFields){
                if(Value(liveP,f)!=pNode.GetAttribute(f))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Person "+pid+" wurde seit Personenoperation veraendert ("+f+").");
            }
        }
        foreach(XmlElement rNode in after.SelectNodes("references/reference")){
            string rid=rNode.GetAttribute("id");
            if(laterFullRefs!=null&&laterFullRefs.Contains(rid))continue;
            var liveR=p.References.FirstOrDefault(x=>x.Id.ToString()==rid);
            if(liveR==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Titel "+rid+" fehlt vor Personen-Undo.");
            if(ignoreTitleRefs==null||!ignoreTitleRefs.Contains(rid)){
                if((liveR.Title??"")!=rNode.GetAttribute("title"))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Titeltext an Titel "+rid+" wurde seit Personenoperation veraendert.");
            }
            if((laterTypeRefs==null||!laterTypeRefs.Contains(rid))&&(liveR.ParentReference==null?"":liveR.ParentReference.Id.ToString())!=rNode.GetAttribute("parentId"))
                throw new InvalidOperationException("ALTWERTKONFLIKT: Elterntitel an Titel "+rid+" wurde seit Personenoperation veraendert.");
            if(laterSeriesRefs==null||!laterSeriesRefs.Contains(rid)){
                if((liveR.SeriesTitle==null?"":liveR.SeriesTitle.Id.ToString())!=rNode.GetAttribute("seriesId"))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Reihe an Titel "+rid+" wurde seit Personenoperation veraendert.");
            }
            if(laterPersonRefs==null||!laterPersonRefs.Contains(rid)){
                foreach(string role in Roles){
                    if(laterTypeRoles!=null&&laterTypeRoles.Contains(rid+"|"+role))continue;
                    if(String.Join(",",Ids(Collection(liveR,role)))!=rNode.GetAttribute(role))
                        throw new InvalidOperationException("ALTWERTKONFLIKT: Personenrolle "+role+" an Titel "+rid+" wurde seit Personenoperation veraendert.");
                }
            }
        }
        if(op!="replace-reference-persons"){
            foreach(XmlElement sNode in after.SelectNodes("series/series")){
                string sid=sNode.GetAttribute("id");
                if(laterSeriesEditorIds!=null&&laterSeriesEditorIds.Contains(sid))continue;
                var liveS=p.SeriesTitles.FirstOrDefault(x=>x.Id.ToString()==sid);
                if(liveS==null)throw new InvalidOperationException("ALTWERTKONFLIKT: Reihe "+sid+" fehlt vor Personen-Undo.");
                if(String.Join(",",Ids(liveS.Editors))!=sNode.GetAttribute("Editors"))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Reihenherausgeber an Reihe "+sid+" wurden seit Personenoperation veraendert.");
            }
        }
    }
}
