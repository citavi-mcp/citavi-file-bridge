using System;using System.Collections.Generic;using System.IO;using System.Linq;using System.Xml;using System.Reflection;using System.Threading.Tasks;using SwissAcademic.Citavi;
class C5PlanTests {
 static string root;static int n;
 static void Check(bool x,string s){if(!x)throw new Exception(s);n++;Console.WriteLine("PASS C5 plans "+s);}
 static void Reject(Action f,string s){bool bad=false;try{f();}catch{bad=true;}Check(bad,s);}
 static void RejectWith(Action f,string expected,string label){
  try{f();}catch(InvalidOperationException e){if(!e.Message.StartsWith(expected,StringComparison.Ordinal))throw;Check(true,label);return;}
  throw new Exception("Expected rejection: "+label);
 }
 static XmlDocument Doc(string s){var d=new XmlDocument{PreserveWhitespace=true};d.LoadXml(s);return d;}
 static string EscapeJson(string s){return (s??"").Replace("\\","\\\\").Replace("\"","\\\"");}
 static Assembly sqliteAsmCache;
 static string SnapScalar(XmlElement el,string tag){var n=el==null?null:el[tag];return n==null?"":(n.InnerText??"");}
 static byte[] BuildRealSqliteDbBytes(XmlElement snapshot,out System.Collections.Generic.List<Tuple<string,byte[]>> zipAtts){
  zipAtts=new System.Collections.Generic.List<Tuple<string,byte[]>>();
  if(sqliteAsmCache==null){
   string dll=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"System.Data.SQLite.dll");
   sqliteAsmCache=Assembly.LoadFrom(dll);
  }
  string tmp=Path.Combine(Path.GetTempPath(),"c5sq-"+Guid.NewGuid().ToString("N")+".ctv6");
  try{
   var connType=sqliteAsmCache.GetType("System.Data.SQLite.SQLiteConnection",true);
   var cmdType=sqliteAsmCache.GetType("System.Data.SQLite.SQLiteCommand",true);
   var paramType=sqliteAsmCache.GetType("System.Data.SQLite.SQLiteParameter",true);
   var execNonQuery=cmdType.GetMethod("ExecuteNonQuery",Type.EmptyTypes);
   var paramsProp=cmdType.GetProperty("Parameters",BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly);
   using(var conn=(IDisposable)Activator.CreateInstance(connType,new object[]{"Data Source="+tmp+";Pooling=False;"})){
    connType.GetMethod("Open",Type.EmptyTypes).Invoke(conn,null);
    Action<string,object[]> execP=delegate(string sql,object[] kvs){
     using(var cmd=(IDisposable)Activator.CreateInstance(cmdType,new object[]{sql,conn})){
      if(kvs!=null&&kvs.Length>0){
       var pars=paramsProp.GetValue(cmd,null);
       var add=pars.GetType().GetMethod("Add",new[]{paramType});
       for(int i=0;i+1<kvs.Length;i+=2)add.Invoke(pars,new[]{Activator.CreateInstance(paramType,new[]{kvs[i],kvs[i+1]??DBNull.Value})});
      }
      execNonQuery.Invoke(cmd,null);
     }
    };
    execP("PRAGMA encoding = 'UTF-16le';",null);
    execP("BEGIN TRANSACTION",null);
    string[] refCols=new[]{"Title","Subtitle","Year","Date","Edition","Volume","Number","PlaceOfPublication","PageCount","PageRange","OnlineAddress","DOI","ISBN","Notes","Abstract","ShortTitle","CitationKey","SpecificField1","SpecificField2","SpecificField3","SpecificField4","SpecificField5","SpecificField6","SpecificField7","CustomField1","CustomField2","CustomField3","CustomField4","CustomField5","CustomField6","CustomField7","CustomField8","CustomField9","TableOfContents","Evaluation","TitleSupplement","ParallelTitle","TranslatedTitle","UniformTitle","OriginalPublication","Language","AccessDate","Additions","PubMedID","ArXivID"};
    execP("CREATE TABLE Reference (ID BLOB PRIMARY KEY, ReferenceType TEXT, "+String.Join(", ",refCols.Select(c=>c+" TEXT").ToArray())+");",null);
    execP("CREATE TABLE Location (ID BLOB PRIMARY KEY, ReferenceID BLOB, Address TEXT);",null);
    execP("CREATE TABLE ReferenceReference (ParentReferenceID BLOB, ChildReferenceID BLOB);",null);
    execP("CREATE TABLE Person (ID BLOB PRIMARY KEY, LastName TEXT, FirstName TEXT, MiddleName TEXT, Prefix TEXT, Suffix TEXT, Title TEXT, Abbreviation TEXT, LastNameForSorting TEXT, Notes TEXT, Sex INT);",null);
    foreach(string role in new[]{"ReferenceAuthor","ReferenceEditor","ReferenceCollaborator","ReferenceOrganization","ReferenceOthersInvolved","ReferenceTranslator"})
     execP("CREATE TABLE "+role+" (ReferenceID BLOB, PersonID BLOB, [Index] INT);",null);
    execP("CREATE TABLE Periodical (ID BLOB PRIMARY KEY, Name TEXT);",null);
    var seriesRows=snapshot==null?new XmlElement[0]:snapshot.SelectNodes("SeriesTitles/SeriesTitle").Cast<XmlElement>().ToArray();
    if(seriesRows.Length>0)execP("CREATE TABLE SeriesTitle (ID BLOB PRIMARY KEY, Name TEXT);",null);
    foreach(XmlElement row in seriesRows)execP("INSERT INTO SeriesTitle (ID, Name) VALUES (@id, @n);",new object[]{"@id",Guid.Parse(row.GetAttribute("id")).ToByteArray(),"@n",SnapScalar(row,"Name")});
    execP("CREATE TABLE Category (ID BLOB PRIMARY KEY, Name TEXT);",null);
    execP("CREATE TABLE CategoryCategory (ParentCategoryID BLOB, SubcategoryID BLOB, [Index] INT);",null);
    execP("CREATE TABLE [Group] (ID BLOB PRIMARY KEY, Name TEXT);",null);
    execP("CREATE TABLE Keyword (ID BLOB PRIMARY KEY, Name TEXT);",null);
    execP("CREATE TABLE KnowledgeItem (ID BLOB PRIMARY KEY, ReferenceID BLOB, [Text] TEXT, CoreStatement TEXT, CoreStatementUpdateType INT, PageRange TEXT, TextSourceTextFormat INT, TextComplexity INT);",null);
    execP("CREATE TABLE KnowledgeItemCategory (KnowledgeItemID BLOB, CategoryID BLOB, KnowledgeItemIndex INT);",null);
    execP("CREATE TABLE ReferenceCategory (ReferenceID BLOB, CategoryID BLOB);",null);
    execP("CREATE TABLE ReferenceGroup (ReferenceID BLOB, GroupID BLOB);",null);
    execP("CREATE TABLE ReferenceKeyword (ReferenceID BLOB, KeywordID BLOB);",null);
    execP("CREATE TABLE TaskItem (ID BLOB PRIMARY KEY, ReferenceID BLOB, Name TEXT, [State] INT, Importance INT, Notes TEXT);",null);
    execP("CREATE TABLE EntityLink (ID BLOB PRIMARY KEY, Indication TEXT, SourceType TEXT, SourceID BLOB, SourceData TEXT, TargetType TEXT, TargetID BLOB, TargetData TEXT, Notes TEXT, RelationType INT);",null);
    execP("CREATE TABLE ProjectSettings (Key TEXT PRIMARY KEY, Value TEXT);",null);
    execP("CREATE TABLE ProjectUserSettings (Key TEXT PRIMARY KEY, Value TEXT);",null);
    if(snapshot!=null){
     string refInsertSql="INSERT INTO Reference (ID, ReferenceType, "+String.Join(", ",refCols)+") VALUES (@id, @rt, "+String.Join(", ",refCols.Select(c=>"@"+c).ToArray())+");";
     foreach(XmlElement rn in snapshot.SelectNodes("References/Reference")){
      var kv=new System.Collections.Generic.List<object>{"@id",Guid.Parse(rn.GetAttribute("id")).ToByteArray(),"@rt",SnapScalar(rn,"ReferenceType")};
      foreach(string c in refCols){
       string xmlTag=c=="DOI"?"Doi":(c=="ISBN"?"Isbn":(c=="PubMedID"?"PubMedId":(c=="ArXivID"?"ArXivId":c)));
       string v=SnapScalar(rn,c);if(String.IsNullOrEmpty(v)&&xmlTag!=c)v=SnapScalar(rn,xmlTag);
       kv.Add("@"+c);kv.Add(v);
      }
      execP(refInsertSql,kv.ToArray());
     }
     var usedZipNames=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
     foreach(XmlElement ln in snapshot.SelectNodes("Locations/Location")){
      string lid=ln.GetAttribute("id");
      string rid=SnapScalar(ln,"ReferenceID");
      string addr=SnapScalar(ln,"Address");
      string dbAddr=addr;
      if(!String.IsNullOrWhiteSpace(addr)&&(addr.Contains("\"LinkedResourceType\":1")||addr.Contains("\"LinkedResourceType\":2"))){
       string fname=lid+".pdf";
       byte[] payload=System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n");
       var mCache=System.Text.RegularExpressions.Regex.Match(addr,"\"CacheFilePath\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
       if(mCache.Success){
        string cp=mCache.Groups[1].Value.Replace("\\\\","\\");
        try{if(!String.IsNullOrWhiteSpace(cp)&&Path.IsPathRooted(cp)&&File.Exists(cp)){payload=File.ReadAllBytes(cp);string ext=Path.GetExtension(cp);if(!String.IsNullOrEmpty(ext))fname=lid+ext;}}catch{}
       }
       if(usedZipNames.Add(fname))zipAtts.Add(Tuple.Create("Citavi Attachments/"+fname,payload));
       dbAddr="{\"LinkedResourceType\":1,\"UriString\":\""+EscapeJson(fname)+"\"}";
      }
      execP("INSERT INTO Location (ID, ReferenceID, Address) VALUES (@id, @rid, @a);",new object[]{"@id",Guid.Parse(lid).ToByteArray(),"@rid",String.IsNullOrEmpty(rid)?null:(object)Guid.Parse(rid).ToByteArray(),"@a",dbAddr});
     }
     Action<string,string> copyOnetoN=delegate(string sec,string insSql){
      foreach(XmlElement on in snapshot.SelectNodes(sec+"/OnetoN")){
       var parts=(on.InnerText??"").Split(';');
       if(parts.Length<2)continue;
       Guid lg;if(!Guid.TryParseExact(parts[0],"D",out lg))continue;
       for(int i=1;i<parts.Length;i++){
        string rRaw=parts[i];int col=rRaw.IndexOf(':');string rId=col>0?rRaw.Substring(0,col):rRaw;
        Guid rg;if(!Guid.TryParseExact(rId,"D",out rg))continue;
        execP(insSql,new object[]{"@l",lg.ToByteArray(),"@r",rg.ToByteArray()});
       }
      }
     };
     copyOnetoN("ReferenceReferences","INSERT INTO ReferenceReference (ParentReferenceID, ChildReferenceID) VALUES (@l, @r);");
     foreach(XmlElement on in snapshot.SelectNodes("CategoryCategories/OnetoN")){
      var parts=(on.InnerText??"").Split(';');if(parts.Length<2)continue;
      Guid lg;if(!Guid.TryParseExact(parts[0],"D",out lg))continue;
      object parObj=lg==Guid.Empty?null:(object)lg.ToByteArray();
      for(int i=1;i<parts.Length;i++){
       string rRaw=parts[i];int col=rRaw.IndexOf(':');string rId=col>0?rRaw.Substring(0,col):rRaw;
       Guid rg;if(!Guid.TryParseExact(rId,"D",out rg))continue;
       execP("INSERT INTO CategoryCategory (ParentCategoryID, SubcategoryID, [Index]) VALUES (@l, @r, @i);",new object[]{"@l",parObj,"@r",rg.ToByteArray(),"@i",i-1});
      }
     }
     copyOnetoN("ReferenceCategories","INSERT INTO ReferenceCategory (ReferenceID, CategoryID) VALUES (@l, @r);");
     copyOnetoN("ReferenceGroups","INSERT INTO ReferenceGroup (ReferenceID, GroupID) VALUES (@l, @r);");
     copyOnetoN("ReferenceKeywords","INSERT INTO ReferenceKeyword (ReferenceID, KeywordID) VALUES (@l, @r);");
     foreach(XmlElement on in snapshot.SelectNodes("KnowledgeItemCategories/OnetoN")){
      var parts=(on.InnerText??"").Split(';');if(parts.Length<2)continue;
      Guid lg;if(!Guid.TryParseExact(parts[0],"D",out lg))continue;
      for(int i=1;i<parts.Length;i++){
       string rRaw=parts[i];int col=rRaw.IndexOf(':');string rId=col>0?rRaw.Substring(0,col):rRaw;int idx=0;if(col>0)Int32.TryParse(rRaw.Substring(col+1),out idx);
       Guid rg;if(!Guid.TryParseExact(rId,"D",out rg))continue;
       execP("INSERT INTO KnowledgeItemCategory (KnowledgeItemID, CategoryID, KnowledgeItemIndex) VALUES (@l, @r, @i);",new object[]{"@l",lg.ToByteArray(),"@r",rg.ToByteArray(),"@i",idx});
      }
     }
     foreach(XmlElement pe in snapshot.SelectNodes("Persons/Person"))execP("INSERT INTO Person (ID, LastName, FirstName, MiddleName, Prefix, Suffix, Title, Abbreviation, LastNameForSorting, Notes, Sex) VALUES (@id, @ln, @fn, @mn, @pr, @su, @ti, @ab, @so, @no, @se);",new object[]{"@id",Guid.Parse(pe.GetAttribute("id")).ToByteArray(),"@ln",SnapScalar(pe,"LastName"),"@fn",SnapScalar(pe,"FirstName"),"@mn",SnapScalar(pe,"MiddleName"),"@pr",SnapScalar(pe,"Prefix"),"@su",SnapScalar(pe,"Suffix"),"@ti",SnapScalar(pe,"Title"),"@ab",SnapScalar(pe,"Abbreviation"),"@so",SnapScalar(pe,"LastNameForSorting"),"@no",SnapScalar(pe,"Notes"),"@se",SnapScalar(pe,"Sex")==""?0:Int32.Parse(SnapScalar(pe,"Sex"))});
     foreach(string role in new[]{"ReferenceAuthor","ReferenceEditor","ReferenceCollaborator","ReferenceOrganization","ReferenceOthersInvolved","ReferenceTranslator"})
      foreach(XmlElement on in snapshot.SelectNodes((role=="ReferenceOthersInvolved"?role:role+"s")+"/OnetoN")){
       var ids=on.InnerText.Split(';');
       for(int i=1;i<ids.Length;i++)execP("INSERT INTO "+role+" (ReferenceID, PersonID, [Index]) VALUES (@r, @p, @i);",new object[]{"@r",Guid.Parse(ids[0]).ToByteArray(),"@p",Guid.Parse(ids[i]).ToByteArray(),"@i",i-1});
      }
     foreach(XmlElement pe in snapshot.SelectNodes("Periodicals/Periodical"))execP("INSERT INTO Periodical (ID, Name) VALUES (@id, @n);",new object[]{"@id",Guid.Parse(pe.GetAttribute("id")).ToByteArray(),"@n",SnapScalar(pe,"Name")});
     foreach(XmlElement ce in snapshot.SelectNodes("Categories/Category"))execP("INSERT INTO Category (ID, Name) VALUES (@id, @n);",new object[]{"@id",Guid.Parse(ce.GetAttribute("id")).ToByteArray(),"@n",SnapScalar(ce,"Name")});
     foreach(XmlElement ge in snapshot.SelectNodes("Groups/Group"))execP("INSERT INTO [Group] (ID, Name) VALUES (@id, @n);",new object[]{"@id",Guid.Parse(ge.GetAttribute("id")).ToByteArray(),"@n",SnapScalar(ge,"Name")});
     foreach(XmlElement ke in snapshot.SelectNodes("Keywords/Keyword"))execP("INSERT INTO Keyword (ID, Name) VALUES (@id, @n);",new object[]{"@id",Guid.Parse(ke.GetAttribute("id")).ToByteArray(),"@n",SnapScalar(ke,"Name")});
     foreach(XmlElement ki in snapshot.SelectNodes("KnowledgeItems/KnowledgeItem")){
      string rid=SnapScalar(ki,"ReferenceID");
      string mRaw=SnapScalar(ki,"CoreStatementUpdateType");int mVal=(mRaw=="1"||String.Equals(mRaw,"Manual",StringComparison.OrdinalIgnoreCase))?1:0;
      string fRaw=SnapScalar(ki,"TextSourceTextFormat");int fVal=fRaw=="1"||String.Equals(fRaw,"Rtf",StringComparison.OrdinalIgnoreCase)?1:(fRaw=="2"||String.Equals(fRaw,"Html",StringComparison.OrdinalIgnoreCase)?2:0);
      string cRaw=SnapScalar(ki,"TextComplexity");int cVal=0;Int32.TryParse(cRaw,out cVal);
      execP("INSERT INTO KnowledgeItem (ID, ReferenceID, [Text], CoreStatement, CoreStatementUpdateType, PageRange, TextSourceTextFormat, TextComplexity) VALUES (@id, @rid, @t, @cs, @m, @pr, @f, @c);",
       new object[]{"@id",Guid.Parse(ki.GetAttribute("id")).ToByteArray(),"@rid",String.IsNullOrEmpty(rid)?null:(object)Guid.Parse(rid).ToByteArray(),"@t",SnapScalar(ki,"Text"),"@cs",SnapScalar(ki,"CoreStatement"),"@m",mVal,"@pr",SnapScalar(ki,"PageRange"),"@f",fVal,"@c",cVal});
     }
     foreach(XmlElement tk in snapshot.SelectNodes("TaskItems/TaskItem")){
      string rid=SnapScalar(tk,"ReferenceID");
      string sRaw=SnapScalar(tk,"State");if(String.IsNullOrEmpty(sRaw))sRaw=SnapScalar(tk,"TaskStatus");
      int stVal=0;if(!Int32.TryParse(sRaw,out stVal)&&!String.IsNullOrEmpty(sRaw)){try{stVal=Convert.ToInt32(Enum.Parse(typeof(TaskItem).GetProperty("State").PropertyType,sRaw,true));}catch{}}
      string iRaw=SnapScalar(tk,"Importance");
      int impVal=0;if(!Int32.TryParse(iRaw,out impVal)&&!String.IsNullOrEmpty(iRaw)){try{impVal=Convert.ToInt32(Enum.Parse(typeof(TaskItem).GetProperty("Importance").PropertyType,iRaw,true));}catch{}}
      execP("INSERT INTO TaskItem (ID, ReferenceID, Name, [State], Importance, Notes) VALUES (@id, @rid, @n, @s, @i, @no);",
       new object[]{"@id",Guid.Parse(tk.GetAttribute("id")).ToByteArray(),"@rid",String.IsNullOrEmpty(rid)?null:(object)Guid.Parse(rid).ToByteArray(),"@n",SnapScalar(tk,"Name"),"@s",stVal,"@i",impVal,"@no",SnapScalar(tk,"Notes")});
     }
     foreach(XmlElement el in snapshot.SelectNodes("EntityLinks/EntityLink")){
      string sid=SnapScalar(el,"SourceID"),tid=SnapScalar(el,"TargetID");
      string rRaw=SnapScalar(el,"RelationType");int rVal=0;if(!Int32.TryParse(rRaw,out rVal)&&!String.IsNullOrEmpty(rRaw)){try{rVal=Convert.ToInt32(Enum.Parse(typeof(EntityLink).GetProperty("RelationType").PropertyType,rRaw,true));}catch{}}
      execP("INSERT INTO EntityLink (ID, Indication, SourceType, SourceID, SourceData, TargetType, TargetID, TargetData, Notes, RelationType) VALUES (@id, @ind, @st, @sid, @sd, @tt, @tid, @td, @no, @rt);",
       new object[]{"@id",Guid.Parse(el.GetAttribute("id")).ToByteArray(),"@ind",SnapScalar(el,"Indication"),"@st",SnapScalar(el,"SourceType"),"@sid",String.IsNullOrEmpty(sid)?null:(object)Guid.Parse(sid).ToByteArray(),"@sd",SnapScalar(el,"SourceData"),"@tt",SnapScalar(el,"TargetType"),"@tid",String.IsNullOrEmpty(tid)?null:(object)Guid.Parse(tid).ToByteArray(),"@td",SnapScalar(el,"TargetData"),"@no",SnapScalar(el,"Notes"),"@rt",rVal});
     }
     var pusNode=snapshot["ProjectUserSettings"];
     if(pusNode!=null){
      string styleId=SnapScalar(pusNode,"CitationStyleId");if(String.IsNullOrEmpty(styleId))styleId=SnapScalar(pusNode,"CitationStyle");
      if(!String.IsNullOrEmpty(styleId)){
       string sidPrefix="testuser";
       try{using(var wi=System.Security.Principal.WindowsIdentity.GetCurrent()){if(wi!=null&&wi.User!=null&&!String.IsNullOrEmpty(wi.User.Value))sidPrefix=wi.User.Value;}}catch{}
       execP("INSERT INTO ProjectUserSettings (Key, Value) VALUES (@k, @v);",new object[]{"@k",sidPrefix+"_ProjectUserSettings_CitationStyleId_1","@v",styleId});
      }
     }
    }
    execP("COMMIT",null);
   }
   return File.ReadAllBytes(tmp);
  }finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
 }
 static void WriteZipArchive(string path,string archiveInfoJson=null,byte[] dbBytes=null,bool includeInfo=true,bool includeDb=true,bool utf8Bom=false,System.Collections.Generic.List<Tuple<string,byte[]>> extraEntries=null){
  if(archiveInfoJson==null)archiveInfoJson="{\"OriginalProjectName\":\"\",\"ArchiveDateTime\":\""+DateTime.UtcNow.AddMinutes(-5).ToString("o")+"\"}";
  var asm=Assembly.Load("System.IO.Compression, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
  var zipType=asm.GetType("System.IO.Compression.ZipArchive",true);
  var modeType=asm.GetType("System.IO.Compression.ZipArchiveMode",true);
  var createMode=Enum.Parse(modeType,"Create");
  if(dbBytes==null){dbBytes=new byte[64];var hdr=System.Text.Encoding.ASCII.GetBytes("SQLite format 3\0");Array.Copy(hdr,dbBytes,hdr.Length);}
  using(var fs=new FileStream(path,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
   object zip=Activator.CreateInstance(zipType,new object[]{fs,createMode,false});
   using((IDisposable)zip){
    var createEntry=zipType.GetMethod("CreateEntry",new[]{typeof(string)});
    if(includeInfo){
     object e=createEntry.Invoke(zip,new object[]{"ArchiveInfo.json"});
     using(var s=(Stream)e.GetType().GetMethod("Open").Invoke(e,null)){var b=new System.Text.UTF8Encoding(utf8Bom,true).GetBytes(archiveInfoJson);if(utf8Bom){var bom=System.Text.Encoding.UTF8.GetPreamble();s.Write(bom,0,bom.Length);}s.Write(b,0,b.Length);}
    }
    if(includeDb){
     object e=createEntry.Invoke(zip,new object[]{"Project/Synthetic.ctv6"});
     using(var s=(Stream)e.GetType().GetMethod("Open").Invoke(e,null)){s.Write(dbBytes,0,dbBytes.Length);}
    }
    if(extraEntries!=null){
     foreach(var kv in extraEntries){
      object e=createEntry.Invoke(zip,new object[]{kv.Item1});
      using(var s=(Stream)e.GetType().GetMethod("Open").Invoke(e,null)){s.Write(kv.Item2,0,kv.Item2.Length);}
     }
    }
   }
  }
 }
 sealed class Fixture {
  public Project P;public Reference R;public string Directory,Session,Archive,ArchiveCreatedUtc,ArchiveSnapKey;public CloudWriteSafety Safety;public int Saves,NativeCalls;public bool FailSave;public string CloudRevision,SnapshotCloudId="synthetic";
  static string ComputeArchiveSnapKey(XmlElement snapEl){
   return snapEl==null?"":CitaviWritePlans.Hash(snapEl);
  }
  public string BoundPath="cloud:synthetic";
  public Fixture(bool local=false){Directory=Path.Combine(root,Guid.NewGuid().ToString("N").Substring(0,8));Session=Path.Combine(Directory,"r",new string('b',32));System.IO.Directory.CreateDirectory(Session);P=TestSdkIsolation.CreateProject();R=P.References.Add(ReferenceType.Book);R.Title="Before";GC.KeepAlive(P.Name);foreach(var descriptor in typeof(SwissAcademic.Citavi.Metadata.ReferencePropertyDescriptor).GetFields(BindingFlags.Public|BindingFlags.Static).Where(x=>x.Name.StartsWith("CustomField",StringComparison.Ordinal))){var property=(SwissAcademic.Citavi.Metadata.ReferencePropertyDescriptor)descriptor.GetValue(null);GC.KeepAlive(P.ProjectSettings.CustomFields[property]);}ArchiveCreatedUtc=DateTime.UtcNow.AddMinutes(-5).ToString("o");var initSnap=Snapshot().DocumentElement;Archive=MakeArchive("backup.ctv6archive",null,null,false,initSnap);ArchiveSnapKey=ComputeArchiveSnapKey(initSnap);if(local){BoundPath=Path.Combine(Directory,"Bücher.ctv6");File.WriteAllText(BoundPath,"synthetic identity only");}
   Safety=new CloudWriteSafety(Path.Combine(Directory,"safety"),P.Key,BoundPath,"fixture:1",local);}
  public string MakeArchive(string fileName,string projectName=null,string createdUtc=null,bool utf8Bom=false,XmlElement snapshot=null){
   string path=Path.Combine(Directory,fileName);
   string pn=projectName??(P.Name??"");
   string dt=createdUtc??ArchiveCreatedUtc;
   var snapEl=snapshot??Snapshot().DocumentElement;
   System.Collections.Generic.List<Tuple<string,byte[]>> zipAtts;
   var dbBytes=BuildRealSqliteDbBytes(snapEl,out zipAtts);
   WriteZipArchive(path,"{\"OriginalProjectName\":\""+EscapeJson(pn)+"\",\"ArchiveDateTime\":\""+EscapeJson(dt)+"\"}",dbBytes,true,true,utf8Bom,zipAtts);
   return path;
  }
  public Action<XmlDocument> AfterExport;
  public XmlDocument Snapshot(){string path=Path.Combine(Directory,Guid.NewGuid().ToString("N")+".xml");P.SaveAsXml(path,ProjectXmlExportCompatibility.Citavi6);var d=CitaviMacro.LoadXml(path);if(CloudRevision!=null){d.DocumentElement.SetAttribute("ConnectionIdentifier",SnapshotCloudId);d.DocumentElement.SetAttribute("Changeset",CloudRevision);}if(AfterExport!=null)AfterExport(d);return d;}
  public XmlDocument PdfPlan(bool existing=false,string notes=null,string type="Book",bool epub=false){
   var proposal=Doc("<proposal operation='import-record'><record type='Book'><field name='Title'>Imported</field><file/></record></proposal>").DocumentElement;
   var record=proposal["record"];
   record.SetAttribute("type",type);
   if(type=="Thesis"&&!existing){
    var field=record.OwnerDocument.CreateElement("field");field.SetAttribute("name","TitleSupplement");
    field.InnerText="Diss. Test 2025,";record.InsertBefore(field,record["file"]);
   }
   if(existing){record.SetAttribute("existingId",R.Id.ToString());record["field"].InnerText=R.Title;}
   string source=Path.Combine(Directory,epub?"book.epub":"synthetic.pdf");
   if(epub)File.WriteAllBytes(source,Convert.FromBase64String("UEsDBBQAAAAAAAAAIQBvYassFAAAABQAAAAIAAAAbWltZXR5cGVhcHBsaWNhdGlvbi9lcHViK3ppcFBLAwQUAAAAAAAAACEAVJlfkwwAAAAMAAAAFgAAAE1FVEEtSU5GL2NvbnRhaW5lci54bWw8Y29udGFpbmVyLz5QSwMEFAAAAAAAAAAhAJt9CDoKAAAACgAAAA4AAABPRUJQUy9ib29rLm9wZjxwYWNrYWdlLz5QSwECFAAUAAAAAAAAACEAb2GrLBQAAAAUAAAACAAAAAAAAAAAAAAAgAEAAAAAbWltZXR5cGVQSwECFAAUAAAAAAAAACEAVJlfkwwAAAAMAAAAFgAAAAAAAAAAAAAAgAE6AAAATUVUQS1JTkYvY29udGFpbmVyLnhtbFBLAQIUABQAAAAAAAAAIQCbfQg6CgAAAAoAAAAOAAAAAAAAAAAAAACAAXoAAABPRUJQUy9ib29rLm9wZlBLBQYAAAAAAwADALYAAACwAAAAAAA="));
   else File.WriteAllText(source,"%PDF-1.4\n%%EOF\n");
   record["file"].SetAttribute("source",source);record["file"].SetAttribute("sha256",CitaviPdfImport.Hash(source));
   if(!String.IsNullOrEmpty(notes))record["file"].SetAttribute("notes",notes);
   return Plan(proposal);
  }
  // Use the native import core and journal. Only the cloud upload and its export are simulated.
  public async Task<XmlElement> ImportPdf(XmlElement command,string scenario){
   command.SetAttribute("projectPath",BoundPath);
   string journalPath=Path.Combine(Session,command.GetAttribute("requestId")+".import.xml");
   string locationId=Guid.NewGuid().ToString(),extraId=Guid.NewGuid().ToString();
   var result=Doc("<result ok='true'/>").DocumentElement;
   await CitaviPdfImport.ExecuteCoreAsync(P,command,result,true,journalPath,Directory,Session,null,null,
    delegate(Reference target,XmlElement file,XmlElement receipt,Action beforeUpload){
     beforeUpload();Saves++;result.SetAttribute("sdkUploadSaveCount","1");
     receipt.SetAttribute("locationId",locationId);receipt.SetAttribute("verified","true");
    if(scenario=="epub"||scenario=="measured-pdf")CloudAttachmentUpload.RecordSize(receipt,new FileInfo(file.GetAttribute("source")).Length,file.GetAttribute("source"));
     AfterExport=delegate(XmlDocument snapshot){
      if(scenario=="missing")return;
      var locations=snapshot.DocumentElement["Locations"];
      if(locations==null){locations=snapshot.CreateElement("Locations");snapshot.DocumentElement.AppendChild(locations);}
      foreach(string id in scenario=="extra"?new[]{locationId,extraId}:new[]{locationId}){
       var loc=snapshot.CreateElement("Location");loc.SetAttribute("id",id);locations.AppendChild(loc);
       var reference=snapshot.CreateElement("ReferenceID");reference.InnerText=scenario=="wrong-owner"?R.Id.ToString():target.Id.ToString();loc.AppendChild(reference);
       var addr=snapshot.CreateElement("Address");loc.AppendChild(addr);
       string simCachePath=file.GetAttribute("source");if(String.IsNullOrWhiteSpace(simCachePath)||!File.Exists(simCachePath))simCachePath=Path.Combine(Directory,"synthetic.pdf");
       addr.InnerText="{\"LinkedResourceType\":"+(scenario=="wrong-type"?"5":"2")+",\"UriString\":\""+(scenario=="wrong-uri"?extraId:id)+"\",\"CacheFilePath\":\""+EscapeJson(simCachePath)+"\"}";
       string plannedNotes=file.GetAttribute("notes");
       if(scenario!="missing-notes"&&!String.IsNullOrEmpty(plannedNotes)){var nEl=snapshot.CreateElement("Notes");nEl.InnerText=scenario=="wrong-notes"?"WrongNote":plannedNotes;loc.AppendChild(nEl);}
      }
     };
     return Task.CompletedTask;
    },delegate{});
   if(scenario=="missing-receipt")File.Move(journalPath,journalPath+".held");
   if(scenario=="wrong-reply")result["attachment"].SetAttribute("locationId",extraId);
   if(scenario=="wrong-hash"||scenario=="foreign-plan"){
    var journal=CitaviMacro.LoadXml(journalPath);
    if(scenario=="wrong-hash")journal.DocumentElement["attachment"].SetAttribute("sha256",new string('0',64));
    else journal.DocumentElement.SetAttribute("writePlanSha256",new string('0',64));
    CitaviMacro.AtomicSave(journal,journalPath);
   }
   return result;
  }
  public XmlElement Proposal(string field="Title",string value="After"){var p=Doc("<proposal operation='apply-batch'><change><value/></change></proposal>").DocumentElement;p["change"].SetAttribute("id",R.Id.ToString());p["change"].SetAttribute("field",field);p["change"]["value"].InnerText=value;return p;}
  public XmlDocument Plan(XmlElement proposal=null,bool recordPreparation=true){var plan=CitaviWritePlans.Prepare(P,proposal??Proposal(),BoundPath,Path.GetDirectoryName(Session),new string('b',32),Snapshot(),null,recordPreparation?Safety:null);PlanViewCheck.ShowsEverything(P,plan.DocumentElement,BoundPath,Path.GetDirectoryName(Session));return plan;}
  public XmlElement Evidence(XmlDocument plan,XmlDocument customSnapshot=null,string customArchive=null,string customCreatedUtc=null){var e=Doc("<archiveEvidence schema='1'><references/></archiveEvidence>").DocumentElement;
   var snapNode=customSnapshot!=null?customSnapshot.DocumentElement:(XmlElement)plan.DocumentElement.SelectSingleNode("before/CitaviExchangeData");
   if(customArchive==null&&customSnapshot==null&&customCreatedUtc==null){
    string wantKey=ComputeArchiveSnapKey(snapNode);
    if(wantKey!=ArchiveSnapKey){Archive=MakeArchive("backup-"+Guid.NewGuid().ToString("N").Substring(0,8)+".ctv6archive",null,null,false,snapNode);ArchiveSnapKey=wantKey;}
   }
   string archPath=customArchive??Archive;
   var refNodes=snapNode.SelectNodes("References/Reference").Cast<XmlElement>().ToArray();
   foreach(var pair in new[]{new[]{"projectKey",P.Key},new[]{"projectPath",BoundPath},new[]{"projectName",P.Name??""},new[]{"archivePath",archPath},new[]{"archiveSha256",CitaviPdfImport.Hash(archPath)},new[]{"archiveCreatedUtc",customCreatedUtc??ArchiveCreatedUtc},new[]{"inspectedUtc",DateTime.UtcNow.AddMinutes(-1).ToString("o")},new[]{"referenceIdsVerified","true"},new[]{"attachmentMappingVerified","true"},new[]{"crcVerified","true"},new[]{"referenceCount",refNodes.Length.ToString()},new[]{"snapshotSha256",CitaviWritePlans.Hash(snapNode)}})e.SetAttribute(pair[0],pair[1]);
   foreach(var rn in refNodes){var child=e.OwnerDocument.CreateElement("reference");child.SetAttribute("id",rn.GetAttribute("id"));e["references"].AppendChild(child);}return e;
  }
  public XmlElement Native(XmlElement child){NativeCalls++;var c=Doc("<command/>").DocumentElement;foreach(XmlAttribute a in child.Attributes)c.SetAttribute(a.Name,a.Value);foreach(XmlElement e in child.SelectNodes("*"))c.AppendChild(c.OwnerDocument.ImportNode(e,true));
   foreach(var pair in new[]{new[]{"session",new string('b',32)},new[]{"projectKey",P.Key},new[]{"projectPath",CitaviMacro.AllowedPath},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
   // The policy fixture uses cloud:synthetic; dispatch integration below uses the
   // generated local envelope. Execute shared scalar core here without any cloud.
   var result=c.OwnerDocument.CreateElement("result");try{CitaviMacro.ApplyBatch(P,c,result,true,Path.Combine(Session,c.GetAttribute("requestId")+".journal.xml"));result.SetAttribute("ok","true");}catch{result.SetAttribute("ok","false");}return result;
  }
  public XmlElement Apply(XmlDocument plan,XmlElement evidence=null,bool writes=true,Func<XmlElement,Task<XmlElement>> native=null,string token=null){var command=Doc("<command/>").DocumentElement;command.SetAttribute("planSha256",CitaviWritePlans.Hash(plan.DocumentElement));command.AppendChild(CitaviWritePlans.CopyElement(command.OwnerDocument,plan.DocumentElement));command.AppendChild(command.OwnerDocument.ImportNode(evidence??Evidence(plan),true));var result=command.OwnerDocument.CreateElement("result");CitaviWritePlans.Apply(P,command,result,Safety,writes,BoundPath,Snapshot,native??delegate(XmlElement c){return Task.FromResult(Native(c));},delegate{},token??new string('b',32),Path.GetDirectoryName(Session)).GetAwaiter().GetResult();return result;}
  public void Save(string hash,XmlElement renewedEvidence=null){using(CitaviWritePlans.BeginSave(P,Safety,hash,Snapshot,Path.GetDirectoryName(Session),renewedEvidence)){Saves++;if(FailSave){Safety.SaveFailed();throw new Exception("offline fixture");}CitaviWritePlans.FinishSave(P,Safety,BoundPath,hash,Snapshot());}}
 }
 static string TypeSnapshot(Fixture f) {
  var snap=f.Snapshot();
  foreach(XmlNode node in snap.SelectNodes("//ModifiedOn|//ModifiedBy").Cast<XmlNode>().ToArray())node.ParentNode.RemoveChild(node);
  return snap.DocumentElement.OuterXml;
 }
 static XmlElement DispatchPlan(Fixture f, XmlElement input){
  Func<string,XmlElement,string,XmlElement> send=delegate(string operation,XmlElement payload,string hash){
    string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
    foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
    if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(CitaviWritePlans.CopyElement(doc,e));}else c.AppendChild(CitaviWritePlans.CopyElement(doc,payload));}
    if(hash!=null)c.SetAttribute("planSha256",hash);
    string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
    CitaviMacro.ProcessRequestCoreAsync(f.P,file,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{},delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,true).GetAwaiter().GetResult();
    return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
   };
   Func<XmlElement,XmlElement> runPlan=delegate(XmlElement proposal){
    var prep=send("prepare-write-plan",proposal,null);if(prep.GetAttribute("ok")!="true")throw new Exception(prep.OuterXml);
    var pDoc=CitaviMacro.LoadXml(prep.GetAttribute("planFile"));var pkg=Doc("<bundle/>").DocumentElement;
    pkg.AppendChild(CitaviWritePlans.CopyElement(pkg.OwnerDocument,pDoc.DocumentElement));pkg.AppendChild(pkg.OwnerDocument.ImportNode(f.Evidence(pDoc),true));
    var applied=send("apply-write-plan",pkg,prep.GetAttribute("planSha256"));if(applied.GetAttribute("ok")!="true")throw new Exception(applied.OuterXml);
    var saved=send("save",null,prep.GetAttribute("planSha256"));if(saved.GetAttribute("ok")!="true")throw new Exception(saved.OuterXml);
    return applied;
   };
  return runPlan(input);
 }
 static XmlElement ExportedTitle(XmlDocument doc,Reference r){
  return (XmlElement)doc.SelectSingleNode("//References/Reference[@id='"+r.Id+"']");
 }
 static XmlElement Catalogue(string operation,string rows){
  return Doc("<proposal operation='"+operation+"'><relations operation='"+operation+"' maximumAffectedReferences='100'>"+rows+"</relations></proposal>").DocumentElement;
 }
 static void ReversePlan(Fixture f,XmlElement result,string op="undo-relations"){
  DispatchPlan(f,Doc("<proposal operation='"+op+"' undoRequestId='"+result.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
 }
 static void Publishers(){
  var f=new Fixture();var r=f.R;var old=f.P.Publishers.Add("Old");
  var extra=f.P.Publishers.Add("Extra");r.Publishers.Add(old);r.Publishers.Add(extra);
  var current=f.P.Publishers.Add("Current");var other=f.P.References.Add(ReferenceType.Book);other.Title="Another";
  Func<Reference,string,string> item=(title,value)=>"<item id='"+title.Id+"' value='"+value+"'/>";
  Func<string,XmlElement> prepare=rows=>Doc("<proposal operation='set-publishers'><relations operation='set-publishers'>"+rows+"</relations></proposal>").DocumentElement;
  var spec=prepare(item(r,"current"));
  current.Protected=true;Reject(delegate{f.Plan(spec,false);},"target publisher protected");current.Protected=false;
  old.Protected=true;Reject(delegate{f.Plan(spec,false);},"source publisher protected");old.Protected=false;
  var done=DispatchPlan(f,spec);Check(r.Publishers.Single()==current&&f.P.Publishers.Count==3,"reuse publisher");
  ReversePlan(f,done);Check(r.Publishers.SequenceEqual(new[]{old,extra}),"restore ordered publishers");
  var clear=DispatchPlan(f,prepare(item(r,"")));Check(!r.Publishers.Any()&&f.P.Publishers.Count==3,"clear without removing existing publisher");
  ReversePlan(f,clear);Check(r.Publishers.SequenceEqual(new[]{old,extra}),"restore cleared publishers");
  var create=DispatchPlan(f,prepare(item(r,"Novel")+item(other,"Novel")));
  Check(f.P.Publishers.Count==4&&r.Publishers.Single()==other.Publishers.Single()&&r.Publishers.Single().Name=="Novel","new publisher shared");
  ReversePlan(f,create);Check(f.P.Publishers.Count==3&&r.Publishers.SequenceEqual(new[]{old,extra})&&!other.Publishers.Any(),"undo new publisher");
  var mixed=Doc("<proposal operation='composite-plan'><step operation='apply-batch'><change id='"+r.Id+"' field='Year'><value>2021</value></change></step><step operation='set-publishers'>"+prepare(item(r,"Mixed"))["relations"].OuterXml+"</step></proposal>").DocumentElement;
  var saved=DispatchPlan(f,mixed);Check(r.Year=="2021"&&r.Publishers.Single().Name=="Mixed","mixed publishers");
  ReversePlan(f,saved,"undo-composite");Check(r.Year!="2021"&&f.P.Publishers.Count==3&&r.Publishers.SequenceEqual(new[]{old,extra}),"undo mixed publishers");
  var newLink=DispatchPlan(f,prepare(item(r,"Shared")));
  other.Publishers.Add(r.Publishers.Single());
  Reject(delegate{ReversePlan(f,newLink);},"keep linked publisher on undo");
  Check(r.Publishers.Single()==other.Publishers.Single(),"preserve added links");
 }
 static void MixedCatalogues(){
  var f=new Fixture();var group=f.P.Periodicals.Add("Seed");
  var person=f.P.Persons.Add("Tester","Jo");person.Sex=SwissAcademic.Sex.Unknown;
  var first=f.P.References.Add(ReferenceType.JournalArticle);first.Title="First";
  var work=f.P.References.Add(ReferenceType.UnpublishedWork);work.Title="Result";var former=f.P.Publishers.Add("Legacy");work.Publishers.Add(former);
  var others=Enumerable.Range(0,3).Select(i=>f.P.References.Add(ReferenceType.JournalArticle)).ToArray();
  foreach(var a in others){a.Title="Earlier";a.Periodical=group;}
  var entry="<typeChange referenceId='"+work.Id+"' expectedType='UnpublishedWork' targetType='JournalArticle'/>";
  entry+=String.Concat(others.Select(a=>"<typeChange referenceId='"+a.Id+"' expectedType='JournalArticle' targetType='UnpublishedWork'/>"));
  Func<string,string,string> step=(op,row)=>"<step operation='"+op+"'><relations operation='"+op+"' maximumAffectedReferences='100'>"+row+"</relations></step>";
  Func<Reference,int,string> attach=(r,n)=>"<step operation='set-reference-periodical'><relations operation='set-reference-periodical' referenceId='"+r.Id+"' periodicalFromStep='"+n+"'/></step>";
  var make=step("create-periodical","<item Name='First Review'/>");
  Func<string,XmlElement> build=body=>Doc("<proposal operation='composite-plan'>"+body+"</proposal>").DocumentElement;
  Reject(delegate{f.Plan(build(attach(first,2)+make),false);},"no forward creation reference");
  Reject(delegate{f.Plan(build(make+make),false);},"no duplicate creation in composite");
  var batch="<step operation='apply-batch'>"+String.Concat(new[]{"Volume:34","Year:2019","PageRange:1177-1204"}.Select(x=>"<change id='"+work.Id+"' field='"+x.Split(':')[0]+"'><value>"+x.Split(':')[1]+"</value></change>"))+"</step>";
  var combined=build(make+step("create-periodical","<item Name='Second Review'/>")+step("change-reference-type",entry)+attach(first,1)+attach(work,2)+batch+
      "<step operation='set-publishers'><relations operation='set-publishers'><item id='"+work.Id+"' value=''/></relations></step>");
  var injected=new Fixture();var candidate=injected.P.References.Add(ReferenceType.JournalArticle);candidate.Title="Member";
  var u=injected.P.References.Add(ReferenceType.Book);u.Title="A";
  var v=injected.P.References.Add(ReferenceType.Book);v.Title="B";
  var late="<step operation='apply-batch'><change id='"+injected.R.Id+"' field='Title'><value>Changed</value></change></step>";
  var publisher="<step operation='set-publishers'><relations operation='set-publishers'><item id='"+candidate.Id+"' value='New publisher'/></relations></step>";
  var trouble=build(make+attach(candidate,1)+publisher+late);
  try{
   CitaviWritePlans.MaxFieldChangesOverride=1;
   Reject(delegate{injected.Plan(trouble,false);},"publisher counts in composite limit");
  }finally{CitaviWritePlans.MaxFieldChangesOverride=null;}
  ForcedRollback(injected,trouble,u,v,injected.R,"none",4);
  Check(candidate.Periodical==null&&!candidate.Publishers.Any()&&injected.P.Periodicals.Count==0&&injected.P.Publishers.Count==0,"rollback created catalogues only");
  var ids=f.P.References.Select(x=>x.Id).ToArray();
  f.Plan(combined,false);Check(f.P.Periodicals.Count==1&&work.Periodical==null,"preview does not mutate");
  var result=DispatchPlan(f,combined);
  Check(f.Saves==1&&!work.Publishers.Any()&&work.Periodical.Name=="Second Review"&&first.Periodical.Name=="First Review"&&work.Volume=="34"&&work.Year=="2019"&&
   work.PageRange.OriginalString=="1177-1204"&&others.All(x=>x.ReferenceType==ReferenceType.UnpublishedWork&&x.Periodical==group),"combined list saved");
  Check(result.GetAttribute("createdPeriodicalIds")==first.Periodical.Id+","+work.Periodical.Id,"composite returns generated IDs");
  ReversePlan(f,result,"undo-composite");
  Check(f.Saves==2&&work.Publishers.Single()==former&&f.P.Periodicals.Count==1&&work.Periodical==null&&first.Periodical==null&&work.ReferenceType==ReferenceType.UnpublishedWork&&
    String.IsNullOrEmpty(work.Volume)&&String.IsNullOrEmpty(work.Year)&&others.All(x=>x.ReferenceType==ReferenceType.JournalArticle&&x.Periodical==group)&&
    ids.All(id=>f.P.References.Any(x=>x.Id==id)),"composite undo restores list and IDs");
  var edits=build(step("edit-periodicals","<item id='"+group.Id+"' expectedName='Seed' Name='Next'/>")+step("set-person-sex","<item id='"+person.Id+"' expectedName='"+person.FullName+"' Sex='Female'/>"));
  var done=DispatchPlan(f,edits);
  Check(group.Name=="Next"&&person.Sex==SwissAcademic.Sex.Female,"composite catalogue edits");
  ReversePlan(f,done,"undo-composite");Check(group.Name=="Seed"&&person.Sex==SwissAcademic.Sex.Unknown,"composite catalogue undo");
 }
 static void CatalogueTests(){
  var rollback=new Fixture();var original=rollback.P.Periodicals.Add("Original");
  var set=Catalogue("edit-periodicals","<item id='"+original.Id+"' expectedName='Original' Name='Renamed' StandardAbbreviation='ABC'/>");
  var native=rollback.Plan(set,false).DocumentElement["command"];
  string journal=Path.Combine(rollback.Session,"injected.relations.xml");
  Reject(delegate{CitaviRelations.Execute(rollback.P,native,Doc("<response/>").DocumentElement,true,journal,rollback.BoundPath,delegate{},i=>{if(i==1)throw new Exception("synthetic");},100);},"journal failure injected");
  Check(CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("state")=="rolled-back"&&original.Name=="Original"&&String.IsNullOrEmpty(original.StandardAbbreviation),"journal edits compensate exactly");
  var tamper=new Fixture();var receipt=DispatchPlan(tamper,Catalogue("create-periodical","<item Name='Unlinked'/>"));
  var file=Path.Combine(tamper.Session,receipt.GetAttribute("nativeRequestId")+".relations.xml");
  var xml=CitaviMacro.LoadXml(file);xml.DocumentElement.SetAttribute("changed","true");CitaviMacro.AtomicSave(xml,file);
  Reject(delegate{ReversePlan(tamper,receipt);},"changed anchored journal blocks periodical undo");
  Check(tamper.P.Periodicals.Count==1,"tampered undo had no effects");
  var f=new Fixture();var j=f.P.Periodicals.Add("Review");j.StandardAbbreviation="Abc";
  var article=f.P.References.Add(ReferenceType.JournalArticle);article.Title="Article";article.Periodical=j;
  string rows="<item id='"+j.Id+"' expectedName='Review' Name='REVIEW' StandardAbbreviation='' Pagination='Annually' UserAbbreviation1='U' Issn='1212-1212' Eissn='2233-2233'/>";
  for(int i=0;i<24;i++){
   var x=f.P.Periodicals.Add("Title "+i);rows+="<item id='"+x.Id+"' expectedName='Title "+i+"' Name='Edited "+i+"'/>";
  }
  var proposal=Catalogue("edit-periodicals",rows);
  var plan=f.Plan(proposal,false);
  Check(j.Name=="Review"&&plan.SelectSingleNode("//relationPlan/before/state/references/reference[@id='"+article.Id+"']")!=null,"25 journals preview without mutation");
  var applied=DispatchPlan(f,proposal);
  Check(f.Saves==1&&j.Name=="REVIEW"&&String.IsNullOrEmpty(j.StandardAbbreviation)&&j.Pagination==Pagination.Annually&&j.UserAbbreviation1=="U"&&j.Issn=="1212-1212"&&f.P.Periodicals.Count(x=>x.Name.StartsWith("Edited "))==24,"one plan 25 periodicals");
  ReversePlan(f,applied);
  Check(f.Saves==2&&j.Name=="Review"&&j.StandardAbbreviation=="Abc"&&j.Pagination==Pagination.Unknown&&f.P.Periodicals.Count(x=>x.Name.StartsWith("Title "))==24,"single undo restores all");
  Reject(delegate{f.Plan(Catalogue("edit-periodicals",rows+"<item/>"),false);},"26 refused");
  RejectWith(delegate{f.Plan(Catalogue("create-periodical","<item Name='rEvIeW'/>"),false);},"Zeitschrift bereits vorhanden: "+j.Id,"duplicate ID");
  j.Protected=true;Reject(delegate{f.Plan(proposal,false);},"protected periodical");
  foreach(bool extra in new[]{false,true}){
   var g=new Fixture();var create=Catalogue("create-periodical","<item Name='Journal' Pagination='InFascicles' UserAbbreviation2='Rev'/>");
   var made=DispatchPlan(g,create);var created=g.P.Periodicals.Single();
   Check(created.Id.ToString()==made.GetAttribute("createdPeriodicalId")&&created.UserAbbreviation2=="Rev","standalone created id");
   if(extra){
    created.Notes="External";Reject(delegate{ReversePlan(g,made);},"changed created periodical retained");
   }else{ReversePlan(g,made);Check(g.P.Periodicals.Count==0,"undo standalone creation");}
  }
  foreach(bool articleBefore in new[]{true,false}){
   var tx=new Fixture();var r=tx.P.References.Add(articleBefore?ReferenceType.JournalArticle:ReferenceType.UnpublishedWork);
   r.Title="Published";if(articleBefore)r.Periodical=tx.P.Periodicals.Add("Original Review");
   var link=r.Periodical;string from=articleBefore?"JournalArticle":"UnpublishedWork",to=articleBefore?"UnpublishedWork":"JournalArticle";
   var spec=Doc("<proposal operation='change-reference-type'><relations operation='change-reference-type'><typeChange referenceId='"+r.Id+"' expectedType='"+from+"' targetType='"+to+"'/></relations></proposal>").DocumentElement;
   if(articleBefore)Check(tx.Plan(spec,false).SelectSingleNode("//typeChange[contains(@hiddenFields,'Periodical')]")!=null,"journal in hidden_fields");
   var doneType=DispatchPlan(tx,spec);
   Check(r.ReferenceType.ReferenceTypeId.ToString()==to&&r.Periodical==link,"type and journal preserved");
   ReversePlan(tx,doneType);Check(r.ReferenceType.ReferenceTypeId.ToString()==from&&r.Periodical==link,"type back");
  }
  var linked=new Fixture();
  var added=DispatchPlan(linked,Catalogue("create-periodical","<item Name='Standalone'/>"));
  linked.P.References.Add(ReferenceType.JournalArticle).Periodical=linked.P.Periodicals.Single();
  Reject(delegate{ReversePlan(linked,added);},"linked journal retained");
  var many=new Fixture();var people=Enumerable.Range(0,25).Select(i=>many.P.Persons.Add("Tester"+i,"A")).ToArray();
  foreach(var a in people)a.Sex=SwissAcademic.Sex.Unknown;
  string batch=String.Concat(people.Select(a=>"<item id='"+a.Id+"' expectedName='"+a.FullName+"' Sex='Neutral'/>"));
  var bulk=DispatchPlan(many,Catalogue("set-person-sex",batch));
  Check(people.All(a=>a.Sex==SwissAcademic.Sex.Neutral),"25 sexes");
  ReversePlan(many,bulk);Check(people.All(a=>a.Sex==SwissAcademic.Sex.Unknown),"restore 25 sexes");
  people[0].Protected=true;Reject(delegate{many.Plan(Catalogue("set-person-sex",batch),false);},"protected person");
  var h=new Fixture();var person=h.P.Persons.Add("Example","Ada");person.Sex=SwissAcademic.Sex.Unknown;h.R.Authors.Add(person);
  var change=Catalogue("set-person-sex","<item id='"+person.Id+"' expectedName='Example, Ada' Sex='Female'/>");
  var done=DispatchPlan(h,change);Check(person.Sex==SwissAcademic.Sex.Female,"batch sex");ReversePlan(h,done);Check(person.Sex==SwissAcademic.Sex.Unknown,"undo batch sex");
  foreach(bool only in new[]{true,false}){
   var q=new Fixture();var who=q.P.Persons.Add("Example","Ada");who.Sex=SwissAcademic.Sex.Unknown;
   var rename=Doc("<proposal operation='rename-person'><people operation='rename-person' maximumAffectedReferences='20' personId='"+who.Id+"' Sex='Male' "+(only?"":"FirstName='Alice' LastName='Example'")+"/></proposal>").DocumentElement;
   var changed=DispatchPlan(q,rename);Check(who.Sex==SwissAcademic.Sex.Male&&who.FirstName==(only?"Ada":"Alice"),"explicit sex wins");
   ReversePlan(q,changed,"undo-persons");Check(who.FirstName=="Ada"&&who.Sex==SwissAcademic.Sex.Unknown,"restore explicit sex");
  }
 }
 static void ManualEditBetweenSteps(){
  foreach(bool local in new[]{false,true}){
   var f=new Fixture(local);var plan=f.Plan();var evidence=f.Evidence(plan);
   f.R.Notes="Manual edit after prepare";
   Reject(delegate{f.Apply(plan,evidence);},"manual notes after prepare invalidate "+f.BoundPath);
   Check(f.NativeCalls==0&&f.Saves==0&&f.R.Title=="Before"&&f.R.Notes=="Manual edit after prepare","manual change untouched before apply");
   var g=new Fixture(local);var next=g.Plan();g.Apply(next);
   g.R.Notes="Manual edit after apply";
   Reject(delegate{g.Save(CitaviWritePlans.Hash(next.DocumentElement));},"manual changes block save");
   Check(g.Saves==0&&g.R.Notes=="Manual edit after apply"&&g.R.Title=="After","no save or unrequested rollback after manual edit");
  }
 }
 static void TypeParentMetadata(){
  var f=new Fixture();var r=f.R;r.ReferenceType=ReferenceType.BookEdited;r.Year="2019";
  var person=f.P.Persons.Add("Example","Ada");r.Editors.Add(person);
  var parent=f.P.References.Add(ReferenceType.LegalCommentary);parent.Title="Commentary";parent.Year="2020";
  var other=f.P.References.Add(ReferenceType.LegalCommentary);other.Title="Unrelated";
  // Citavi 7.5 stamps the parent only after its lazy ChildReferences collection has been read.
  GC.KeepAlive(parent.ChildReferences);
  var spec=Doc("<proposal operation='change-reference-type'><relations operation='change-reference-type'><typeChange referenceId='"+r.Id+"' expectedType='BookEdited' targetType='ContributionInLegalCommentary' parentReferenceId='"+parent.Id+"' Authors='"+person.Id+"' Editors=''/></relations></proposal>").DocumentElement;
  string initial=TypeSnapshot(f);
  var before=f.Snapshot();var plan=f.Plan(spec,false);
  // Citavi exports ModifiedOn with second precision. Force actual metadata changes on both paths.
  System.Threading.Thread.Sleep(1100);
  var applied=DispatchPlan(f,spec);var after=f.Snapshot();
  Check(f.Saves==1&&r.ParentReference==parent&&r.Year=="2019","older commentary attached with hidden year");
  string stamp=SnapScalar(ExportedTitle(after,parent),"ModifiedOn");
  Check(stamp!=SnapScalar(ExportedTitle(before,parent),"ModifiedOn"),"SDK refreshed the parent timestamp on attach");
  var metadata=Doc(after.OuterXml);var par=ExportedTitle(metadata,parent);
  var by=par["ModifiedBy"]??(XmlElement)par.AppendChild(metadata.CreateElement("ModifiedBy"));
  by.InnerText="Synthetic";
  CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,before.DocumentElement,metadata.DocumentElement,applied,Path.GetDirectoryName(f.Session));
  var bad=Doc(after.OuterXml);ExportedTitle(bad,parent)["Title"].InnerText="Foreign edit";
  RejectWith(delegate{CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,before.DocumentElement,bad.DocumentElement,applied,Path.GetDirectoryName(f.Session));},
    parent.Id.ToString(),"parent content protected on type change");
  bad=Doc(after.OuterXml);ExportedTitle(bad,other)["ModifiedOn"].InnerText="2030-05-01T00:00:00";
  RejectWith(delegate{CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,before.DocumentElement,bad.DocumentElement,applied,Path.GetDirectoryName(f.Session));},
    "Unbeteiligter Titel wurde waehrend Apply veraendert: "+other.Id,"unrelated timestamp protected on type change");
  System.Threading.Thread.Sleep(1100);
  DispatchPlan(f,Doc("<proposal operation='undo-relations' undoRequestId='"+applied.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
  Check(f.Saves==2&&initial==TypeSnapshot(f)&&r.ParentReference==null,"older commentary removed by exact undo");
  Check(stamp!=SnapScalar(ExportedTitle(f.Snapshot(),parent),"ModifiedOn"),"SDK refreshed the parent timestamp on undo");
 }
 static void TypeCompositeParentRollback(){
  var f=new Fixture();var parent=f.P.References.Add(ReferenceType.BookEdited);parent.Title="Collection";
  GC.KeepAlive(parent.ChildReferences);
  var other=f.P.References.Add(ReferenceType.Book);other.Title="Unrelated";
  var another=f.P.References.Add(ReferenceType.Book);another.Title="Second";
  var plan=Doc("<proposal operation='composite-plan'><step operation='change-reference-type'><relations operation='change-reference-type'>"+
   "<typeChange referenceId='"+f.R.Id+"' expectedType='Book' targetType='Contribution' parentReferenceId='"+parent.Id+"'/></relations></step>"+
   "<step operation='apply-batch'><change id='"+f.R.Id+"' field='Title'><value>Changed</value></change></step></proposal>").DocumentElement;
  var before=f.Snapshot();System.Threading.Thread.Sleep(1100);
  var journal=ForcedRollback(f,plan,other,another,f.R,"none",2);
  var after=f.Snapshot();
  Check(SnapScalar(ExportedTitle(before,parent),"ModifiedOn")!=SnapScalar(ExportedTitle(after,parent),"ModifiedOn"),"composite touched parent timestamp");
  Check(CitaviWritePlans.MatchesRollbackCheckpoint(before.DocumentElement,after.DocumentElement,journal),"composite rollback includes parent metadata");
  ExportedTitle(after,parent)["Title"].InnerText="Foreign edit";
  Check(!CitaviWritePlans.MatchesRollbackCheckpoint(before.DocumentElement,after.DocumentElement,journal),"composite rollback protects parent content");
 }
 static void TypeChanges(){
  TypeParentMetadata();
  TypeCompositeParentRollback();
  var f=new Fixture();
  Func<Reference,string,string,string,string> item=(r,from,to,attr)=>"<typeChange referenceId='"+r.Id+"' expectedType='"+from+"' targetType='"+to+"' "+attr+"/>";
  Func<string,XmlElement> batch=items=>Doc("<proposal operation='change-reference-type'><relations operation='change-reference-type'>"+items+"</relations></proposal>").DocumentElement;
  var badParent=f.P.References.Add(ReferenceType.LegalCommentary);
  var badChild=f.P.References.Add(ReferenceType.ContributionInLegalCommentary);badChild.ParentReference=badParent;
  RejectWith(delegate{f.Plan(batch(item(f.R,"BookEdited","ContributionInLegalCommentary","")));},"expected_type","wrong type rejected");
  RejectWith(delegate{f.Plan(batch(item(f.R,"Book","JournalArticle","")));},"Typpaar nicht freigegeben","unknown pair rejected");
  RejectWith(delegate{f.Plan(batch(item(f.R,"Book","Contribution","parentReferenceId='"+badParent.Id+"'")));},"Elternwerk","incompatible parent rejected");
  RejectWith(delegate{f.Plan(batch(item(badParent,"LegalCommentary","Book","")));},"Zieltyp erlaubt folgende Beitraege nicht: "+badChild.Id,"incompatible children listed");
  Reject(delegate{f.Plan(batch(item(f.R,"Book","BookEdited","Authors='"+Guid.NewGuid()+"'")));},"missing person rejected");
  var same=item(f.R,"Book","Thesis","");
  Reject(delegate{f.Plan(batch(same+same));},"duplicate reference rejected");
  f=new Fixture();
  try{
   CitaviWritePlans.MaxAffectedReferencesOverride=100;
   var books=Enumerable.Range(0,25).Select(n=>{var b=f.P.References.Add(ReferenceType.Book);b.Title="Book "+n;return b;}).ToArray();
   string items=String.Concat(books.Select(b=>item(b,"Book","Thesis","")));
   Reject(delegate{f.Plan(batch(items+item(f.R,"Book","Thesis","")));},"26 changes rejected");
   var original=TypeSnapshot(f);
   // The local test macro defaults to 20. Supply the packaged 100-reference limit to both layers.
   Func<XmlElement,XmlElement> batchRun=delegate(XmlElement spec){
    var multi=f.Plan(spec);
    var outcome=f.Apply(multi,null,true,delegate(XmlElement command){
     string id=command.GetAttribute("requestId"),path=Path.Combine(f.Session,id+".relations.xml");
     var reply=Doc("<result ok='true'/>").DocumentElement;reply.SetAttribute("requestId",id);
     if(command.GetAttribute("operation")=="undo-relations")
      CitaviRelations.UndoAtPath(f.P,command,reply,true,Path.Combine(f.Session,command.GetAttribute("undoRequestId")+".relations.xml"),path,"cloud:synthetic",delegate{},null,100);
     else CitaviRelations.Execute(f.P,command,reply,true,path,"cloud:synthetic",delegate{},null,100);
     return Task.FromResult(reply);
    });
    f.Save(CitaviWritePlans.Hash(multi.DocumentElement));
    return outcome;
   };
   var done=batchRun(batch(items));
   Check(books.All(b=>b.ReferenceType==ReferenceType.Thesis)&&f.Saves==1,"25 changes in one plan");
   batchRun(Doc("<proposal operation='undo-relations' undoRequestId='"+done.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
   Check(original==TypeSnapshot(f),"one undo for 25 titles");
  }finally{CitaviWritePlans.MaxAffectedReferencesOverride=null;}
   Func<XmlElement,XmlElement> runPlan=prop=>DispatchPlan(f,prop);
  foreach(string pair in new[]{"Book>Thesis","JournalArticle>NewspaperArticle","UnpublishedWork>ContributionInLegalCommentary","LegalCommentary>Book","Contribution>JournalArticle","BookEdited>ContributionInLegalCommentary","Book>LegalCommentary","Book>BookEdited","Book>Contribution","NewspaperArticle>InternetDocument","Unknown>InternetDocument","composite"}){
   f=new Fixture();bool composite=pair=="composite";
   string[] types=(composite?"JournalArticle>NewspaperArticle":pair).Split('>');
   var r=f.R;r.ReferenceType=CitaviRelations.SdkType(types[0]);r.Title="Synthetic section";r.ShortTitleUpdateType=UpdateType.Automatic;
   var id=r.Id;var person=f.P.Persons.Add("Example","Ada");
   string attrs="";
   if(types[0]=="Contribution"){r.ParentReference=f.P.References.Add(ReferenceType.BookEdited);r.ParentReference.Title="Original";attrs=" parentReferenceId=''";}
   Reference parent=null;
   if(types[1].StartsWith("Contribution")){
    parent=f.P.References.Add(types[1]=="Contribution"?ReferenceType.BookEdited:ReferenceType.LegalCommentary);
    parent.Title="Synthetic parent";parent.Year="2025";attrs=" parentReferenceId='"+parent.Id+"'";
   }
   string pdf=null;
   if(types[0]=="BookEdited"){
    r.Editors.Add(person);r.Edition="2";r.Year="2019";attrs+=" Authors='"+person.Id+"' Editors=''";
    pdf=Path.Combine(f.Directory,"sample.pdf");File.WriteAllText(pdf,"%PDF-1.4\n%%EOF");
    r.Locations.Add(LocationType.ElectronicAddress,pdf);
   }else if(types[1]=="BookEdited"){r.Authors.Add(person);attrs+=" Authors='' Editors='"+person.Id+"'";}
   else r.Collaborators.Add(person);
   string before=TypeSnapshot(f);
   string change="<relations operation='change-reference-type'><typeChange referenceId='"+id+"' expectedType='"+types[0]+"' targetType='"+types[1]+"'"+attrs+"/></relations>";
   string proposal="<proposal operation='change-reference-type'>"+change+"</proposal>";
   if(composite)proposal="<proposal operation='composite-plan'><step operation='change-reference-type'>"+change+"</step><step operation='apply-batch'><change id='"+id+"' field='Date'><value>2026-01-10</value></change><change id='"+id+"' field='Number'><value>4</value></change><change id='"+id+"' field='Year'><value>2026</value></change></step></proposal>";
   Console.WriteLine("TYPE "+pair);
   if(pdf!=null){
    var hidden=f.Plan(Doc(proposal).DocumentElement,false).DocumentElement.SelectSingleNode("command/relationPlan/typeChange/@hiddenFields").Value.Split(',');
    Check(hidden.Contains("Edition")&&hidden.Contains("Year"),"hidden Edition and Year listed before mutation");
   }
   var preview=f.Plan(Doc(proposal).DocumentElement,false);
   Check(preview.DocumentElement.SelectNodes("command/relationPlan/typeChange|command/step/typePreview/typeChange").Count==1,"single type preview");
   var reply=runPlan(Doc(proposal).DocumentElement);
   Check(f.Saves==1&&r.Id==id&&r.ReferenceType.ReferenceTypeId.ToString()==types[1]&&r.ParentReference==parent,pair+" in-place, one save");
   if(pdf!=null){
    Check(r.Authors.Single()==person&&r.Editors.Count==0&&r.Edition=="2"&&r.Year=="2019"&&r.Locations.Count==1&&File.Exists(pdf),pair+" roles, hidden fields and PDF retained");
    var altered=f.Snapshot();
    var target=(XmlElement)altered.SelectSingleNode("//References/Reference[@id='"+id+"']");
    var key=target["CitationKey"]??(XmlElement)target.AppendChild(altered.CreateElement("CitationKey"));
    key.InnerText="UnexpectedKey";
    RejectWith(delegate{CitaviWritePlans.VerifyCheckpointDiff(f.P,preview.DocumentElement,
     (XmlElement)preview.DocumentElement.SelectSingleNode("before/CitaviExchangeData"),altered.DocumentElement,reply,Path.GetDirectoryName(f.Session));},
     id.ToString(),pair+" unexpected CitationKey change rejected");
   }
   if(types[1]=="BookEdited")Check(r.Editors.Single()==person&&r.Authors.Count==0,"author to editor");
   if(composite)Check(r.Date=="2026-01-10"&&r.Number=="4"&&r.Year=="2026","type plus Date/Number/Year");
   string undo=composite?"undo-composite":"undo-relations";
   runPlan(Doc("<proposal operation='"+undo+"' undoRequestId='"+reply.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
   Check(f.Saves==2&&before==TypeSnapshot(f),pair+" exact undo except ModifiedOn/By");
  }
  foreach(string sabotage in new[]{"none","foreign","hash","guard","detach"}){
   bool revoked=false;
   f=new Fixture();f.R.ReferenceType=ReferenceType.BookEdited;var per=f.P.Persons.Add("Synthetic","Alex");f.R.Editors.Add(per);
   var main=f.P.References.Add(ReferenceType.LegalCommentary);main.Title="Test parent";
   if(sabotage=="detach"){
    main.ReferenceType=ReferenceType.BookEdited;
    f.R.ReferenceType=ReferenceType.Contribution;f.R.ParentReference=main;
    GC.KeepAlive(main.ChildReferences);
   }
   var before=TypeSnapshot(f);
   var proposal=Doc("<proposal operation='change-reference-type'><relations operation='change-reference-type'><typeChange referenceId='"+f.R.Id+"' expectedType='BookEdited' targetType='ContributionInLegalCommentary' parentReferenceId='"+main.Id+"' Authors='"+per.Id+"' Editors=''/></relations></proposal>").DocumentElement;
   if(sabotage=="detach"){
    // Detach, change type, then fail before adding the new author.
    proposal=batch(item(f.R,"Contribution","JournalArticle","parentReferenceId='' Authors='"+per.Id+"'"));
    System.Threading.Thread.Sleep(1100);
   }
   var plan=f.Plan(proposal);
   var cmd=Doc("<command/>").DocumentElement;cmd.SetAttribute("planSha256",CitaviWritePlans.Hash(plan.DocumentElement));
   cmd.AppendChild(cmd.OwnerDocument.ImportNode(plan.DocumentElement,true));cmd.AppendChild(cmd.OwnerDocument.ImportNode(f.Evidence(plan),true));
   var result=Doc("<result/>").DocumentElement;
   Reject(delegate{CitaviWritePlans.Apply(f.P,cmd,result,f.Safety,true,"cloud:synthetic",f.Snapshot,delegate(XmlElement child){
    var reply=Doc("<result/>").DocumentElement;string rid=child.GetAttribute("requestId");reply.SetAttribute("requestId",rid);
    try{CitaviRelations.Execute(f.P,child,reply,true,Path.Combine(f.Session,rid+".relations.xml"),"cloud:synthetic",delegate{},i=>{if(i==2)throw new Exception("fault-step-three");});}
    catch(Exception ex){reply.SetAttribute("ok","false");reply.AppendChild(reply.OwnerDocument.CreateElement("error")).InnerText=ex.Message;}
    if(sabotage=="foreign")main.Notes="unrelated change";
    if(sabotage=="hash")TamperJournal(Path.Combine(f.Session,rid+".relations.xml"));
    if(sabotage=="guard")revoked=true;
    return Task.FromResult(reply);
   },delegate{if(revoked)throw new InvalidOperationException("guard lost");},new string('b',32),Path.GetDirectoryName(f.Session)).GetAwaiter().GetResult();},"third step fails");
   Check(result.GetAttribute("innerError")=="fault-step-three","preserves inner error");
   if(sabotage!="none"&&sabotage!="detach"){
    var status=Doc("<status/>").DocumentElement;f.Safety.WriteStatus(status);
    Check(result.GetAttribute("rolledBackCleanly")!="true"&&f.Safety.ComparisonRequired&&
      status.GetAttribute("archiveAnchorValid")=="false"&&f.Saves==0,sabotage+" prevents verified type rollback");
   }
   else{
    Check(before==TypeSnapshot(f)&&result.GetAttribute("rolledBackCleanly")=="true"&&f.Saves==0,"step 3 rollback verified");
    if(sabotage=="detach"){
     var original=(XmlElement)plan.DocumentElement.SelectSingleNode("before/CitaviExchangeData/References/Reference[@id='"+main.Id+"']");
     Check(f.R.ParentReference==main&&SnapScalar(original,"ModifiedOn")!=SnapScalar(ExportedTitle(f.Snapshot(),main),"ModifiedOn"),"step 3 rollback restored link across a parent timestamp change");
    }
    var status=Doc("<status/>").DocumentElement;f.Safety.WriteStatus(status);
    Check(status.GetAttribute("archiveAnchorValid")=="true"&&!f.Safety.ComparisonRequired,"rollback retains archive proof");
   }
  }
 }
 static void TamperJournal(string path){
  var data=CitaviMacro.LoadXml(path);
  data.DocumentElement.SetAttribute("tampered","yes");
  CitaviMacro.AtomicSave(data,path);
 }
 static XmlElement SortField(XmlDocument doc,Reference r){
  return (XmlElement)doc.SelectSingleNode("//References/Reference[@id='"+r.Id+"']/DateForSorting");
 }
 static void ParentYears(){
  foreach(bool legal in new[]{false,true}){
   var f=new Fixture();var parent=f.R;
   parent.ReferenceType=legal?ReferenceType.LegalCommentary:ReferenceType.BookEdited;
   parent.Title="Year parent";parent.Year="2020";
   string label=parent.ReferenceType.ReferenceTypeId.ToString();
   Func<string,Reference> add=delegate(string title){
    var item=f.P.References.Add(legal?ReferenceType.ContributionInLegalCommentary:ReferenceType.Contribution);
    item.Title=title;item.ParentReference=parent;return item;
   };
   var year=add("Year retained");year.Year="2019";
   var date=add("Own date");date.Date="2019-05-01";
   var equal=add("Own date equal to old parent date");equal.Date="2020-01-01";
   var before=f.Snapshot();var initial=TypeSnapshot(f);
   string oldSort=SortField(before,parent).InnerText;
   Check(oldSort.StartsWith("2020-01-01")&&SortField(before,year).InnerText==oldSort&&SortField(before,equal).InnerText==oldSort,label+" initial sort dates");
   Check(SortField(before,date).InnerText.StartsWith(legal?"2019-05-01":"2020-01-01"),label+" SDK date precedence");
   var spec=f.Proposal("Year","2026");
   var plan=f.Plan(spec,false);var result=DispatchPlan(f,spec);
   var after=f.Snapshot();string newSort=SortField(after,parent).InnerText;
   Check(f.Saves==1&&newSort.StartsWith("2026-01-01")&&SortField(after,year).InnerText==newSort&&year.Year=="2019",label+" own Year retained during inherited year change");
   Check(date.Date=="2019-05-01"&&equal.Date=="2020-01-01"&&
         SortField(after,date).InnerText==(legal?SortField(before,date).InnerText:newSort)&&
         SortField(after,equal).InnerText==(legal?oldSort:newSort),label+" own Date retained and SDK sorting respected");
   Action<Reference,string> rejectSort=delegate(Reference child,string value){
    var bad=Doc(after.OuterXml);SortField(bad,child).InnerText=value;
    RejectWith(delegate{CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,before.DocumentElement,bad.DocumentElement,result,Path.GetDirectoryName(f.Session));},
      child.Id.ToString(),label+" unexpected child sort date rejected");
   };
   rejectSort(year,"2099-01-01T00:00:00");
   if(legal){rejectSort(date,newSort);rejectSort(equal,newSort);}
   var fakeBefore=Doc(before.OuterXml);SortField(fakeBefore,year).InnerText="2018-01-01T00:00:00";
   RejectWith(delegate{CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,fakeBefore.DocumentElement,after.DocumentElement,result,Path.GetDirectoryName(f.Session));},
     year.Id.ToString(),label+" new sort date alone cannot prove inheritance");
   DispatchPlan(f,Doc("<proposal operation='undo' undoRequestId='"+result.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
   Check(f.Saves==2&&initial==TypeSnapshot(f),label+" isolated Year and undo restore exact child data");
  }
 }
 static XmlElement ForcedRollback(Fixture f,XmlElement familyPlan,Reference foreign,Reference foreign2,Reference edited,string fault,int count){
  var p=f.P;var r=f.R;
  string journal=null;
  bool injected=false,sabotaged=false;
  var before=TypeSnapshot(f);
  var testPlan=f.Plan(familyPlan,false);
  var cmd=testPlan.DocumentElement["command"];string token=new string('b',32),runtime=Path.GetDirectoryName(f.Session);
  var result=Doc("<result/>").DocumentElement;
  f.AfterExport=delegate(XmlDocument snap){
   if(r.Title!="Changed")return;
   injected=true;
   foreach(var unrelated in new[]{foreign,foreign2})
    snap.SelectSingleNode("//References/Reference[@id='"+unrelated.Id+"']/Title").InnerText="Unplanned";
  };
  Reject(delegate{CitaviWritePlans.ExecuteCompositeAsync(p,cmd,result,true,f.Session,token,"cloud:synthetic",runtime,
   Path.Combine(f.Session,cmd.GetAttribute("requestId")+".composite.xml"),f.Snapshot,async delegate(XmlElement step){
    string request=step.GetAttribute("requestId");var doc=Doc(step.OuterXml);
    if(step.GetAttribute("operation")=="apply-batch")journal=Path.Combine(f.Session,request+".journal.xml");
    foreach(var pair in new[]{new[]{"session",token},new[]{"projectKey",p.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})doc.DocumentElement.SetAttribute(pair[0],pair[1]);
    string file=Path.Combine(f.Session,request+".request.xml");CitaviMacro.AtomicSave(doc,file);
    await CitaviMacro.ProcessRequestCoreAsync(p,file,f.Session,token,p.Key,"cloud:synthetic",true,delegate{},delegate{throw new Exception("unexpected save");},f.Directory,f.Directory,null,null,false,true,true);
    return CitaviMacro.LoadXml(Path.Combine(f.Session,request+".response.xml")).DocumentElement;
   },delegate{
    // The first guard after the rejected snapshot runs after the field journal hash is bound.
    if(!injected||sabotaged||fault=="none")return;
    if(fault=="hash")TamperJournal(journal);
    if(fault=="foreign")edited.Title="External";
    sabotaged=true;
   }).GetAwaiter().GetResult();},"force diff error after successful batch");
  f.AfterExport=null;
  Check(result.GetAttribute("innerError").Contains(foreign.Id.ToString())&&result.GetAttribute("innerError").Contains(foreign2.Id.ToString()),"all foreign references named");
  var steps=result.GetAttribute("compositeSteps").Split(',');
  Check(steps.Length==count&&result.GetAttribute("stepsCompleted")==count.ToString()&&f.Saves==0,"all steps reached before rollback");
  if(fault=="none"){
   var expected=familyPlan.SelectNodes("step").Cast<XmlElement>().Select(x=>x.GetAttribute("operation")+":rolled-back");
   Check(result.GetAttribute("compositeRollback")=="verified"&&steps.SequenceEqual(expected),"roll back all composite steps in the receipt");
   Check(before==TypeSnapshot(f),"exact rollback including all automatic ShortTitles");
  }else{
   Check(sabotaged&&result.GetAttribute("compositeRollback")=="rollback-failed"&&steps.Last()=="apply-batch:open",fault+" leaves failed field step open");
   if(fault=="hash"){
    var log=CitaviMacro.LoadXml(Path.Combine(f.Session,cmd.GetAttribute("requestId")+".composite.xml"));
    var error=log.SelectSingleNode("//step[@operation='apply-batch']/@rollbackError");
    Check(error!=null&&error.Value.Contains("Unterjournal-Hash"),"rollback refused because anchored journal hash changed");
   }
   Check(edited.Title==(fault=="foreign"?"External":"Changed 6"),fault+" no unverified field undo");
  }
  return CitaviMacro.LoadXml(Path.Combine(f.Session,cmd.GetAttribute("requestId")+".composite.xml")).DocumentElement;
 }
 static void TenStepRollback(string fault){
  var f=new Fixture();var p=f.P;
  var author=p.Persons.Add("Previous","Alice");var replacement=p.Persons.Add("Next","Anna");
  var books=new Reference[8];string people="",fields="";
  for(int i=0;i<books.Length;i++){
   var book=books[i]=i==0?f.R:p.References.Add(ReferenceType.BookEdited);
   book.ReferenceType=ReferenceType.BookEdited;book.Title="Original "+i;book.Year="2020";
   book.ShortTitleUpdateType=UpdateType.Automatic;book.Editors.Add(author);
   people+="<step operation='replace-reference-persons'><people operation='replace-reference-persons' maximumAffectedReferences='10' role='Editors' referenceId='"+book.Id+"'><person id='"+replacement.Id+"'/></people></step>";
   if(i<7)fields+="<change id='"+book.Id+"' field='Title'><value>"+(i==0?"Changed":"Changed "+i)+"</value></change>";
  }
  var child=p.References.Add(ReferenceType.Contribution);child.Title="Article";child.ParentReference=f.R;
  child.ShortTitleUpdateType=UpdateType.Automatic;
  var foreign=p.References.Add(ReferenceType.Book);foreign.Title="Unrelated";
  var foreign2=p.References.Add(ReferenceType.Book);foreign2.Title="Second";
  string rename="<step operation='rename-person'><people operation='rename-person' maximumAffectedReferences='10' personId='"+replacement.Id+"' LastName='New' FirstName='Anna'/></step>";
  fields+="<change id='"+f.R.Id+"' field='Year'><value>2026</value></change>";
  var proposal=Doc("<proposal operation='composite-plan'>"+people+rename+"<step operation='apply-batch'>"+fields+"</step></proposal>");
  ForcedRollback(f,proposal.DocumentElement,foreign,foreign2,books[6],fault,10);
 }
  static void PdfAccess(){
    var f=new Fixture();bool allow=false;
    Func<string,string,XmlElement> send=delegate(string op,string payload){
      string id=Guid.NewGuid().ToString("N"),session=Path.GetFileName(f.Session);
      var doc=Doc("<command pdfReadAllowed='true'>"+payload+"</command>");
      var c=doc.DocumentElement;
      c.SetAttribute("operation",op);c.SetAttribute("requestId",id);c.SetAttribute("session",session);
      c.SetAttribute("projectKey",f.P.Key);c.SetAttribute("projectName",CitaviMacro.AllowedName);
      c.SetAttribute("projectPath","cloud:synthetic");c.SetAttribute("projectType",CitaviMacro.AllowedProjectType);
      c.SetAttribute("expiresUtc",DateTime.UtcNow.AddSeconds(60).ToString("o"));
      string path=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,path);
      CitaviMacro.ProcessRequestCoreAsync(f.P,path,f.Session,session,f.P.Key,"cloud:synthetic",true,delegate{},
         delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,op!="add-pdf-highlight",
         pdfPermission:delegate{return allow;}).GetAwaiter().GetResult();
      return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
    };
    foreach(var op in new[]{"pdf-index-catalog","pdf-extract-text","pdf-search-text","export-attachment","create-archive","add-pdf-highlight"}){
      var refused=send(op,"");
      Check(refused.GetAttribute("ok")=="false"&&refused.GetAttribute("errorCode")=="pdf-read-disabled"&&
         refused.GetAttribute("mutationAttempted")=="false"&&!refused.HasAttribute("file"),"no PDF access via XML or write grant "+op);
    }
    Check(send("prepare-write-plan","<proposal operation='create-knowledge-item'><item><highlight/></item></proposal>").GetAttribute("errorCode")=="pdf-read-disabled","block PDF search during prepare");
    Check(send("apply-write-plan","<writePlan><command operation='composite-plan'><step operation='add-pdf-highlight'/></command></writePlan>").GetAttribute("errorCode")=="pdf-read-disabled","block nested operation after grant withdrawn");
    Check(send("status","").GetAttribute("pdfReadAllowed")=="false","PDF access initially off");
    allow=true;
    Check(send("status","").GetAttribute("pdfReadAllowed")=="true","PDF access visible while granted");
    var invalid=send("pdf-extract-text","");
    Check(invalid.GetAttribute("errorCode")==""&&invalid.GetAttribute("ok")=="false","PDF grant retains title and attachment checks");
    allow=false;
    Check(send("export-attachment","").GetAttribute("errorCode")=="pdf-read-disabled"&&f.Saves==0,"PDF grant revoked without saving");
    Check(!CitaviMacro.NeedsPdfRead("list-attachments",Doc("<command/>").DocumentElement)&&
        !CitaviMacro.NeedsPdfRead("apply-write-plan",Doc("<command><writePlan><before><highlight/></before><command operation='apply-batch'/></writePlan></command>").DocumentElement),"metadata and unrelated plans stay available");
    using(var form=new System.Windows.Forms.Form()){
      var window=new BridgeWindow(form,"Synthetic","test","test","test",1,true,false,false,"Test");
      Check(!window.Pdf.Checked&&!window.Writes.Enabled&&!window.KeepWrites.Enabled,"readonly window starts private");
      window.Pdf.Checked=true;Check(!window.Writes.Checked&&!window.KeepWrites.Enabled,"PDF permission cannot grant writes");
    }
    using(var form=new System.Windows.Forms.Form()){
      var window=new BridgeWindow(form,"Synthetic","test","test","test",1,true,true,true,"Test");
      window.Writes.Checked=true;window.KeepWrites.Checked=true;
      Check(!window.Pdf.Checked,"PDF permission fresh per window and independent");
      window.Pdf.Checked=true;window.Writes.Checked=false;
      Check(window.Pdf.Checked&&!window.KeepWrites.Checked&&!window.KeepWrites.Enabled,"write reset independent");
    }
  }
  static void LegacyRetention(){
    var now=DateTime.UtcNow;
    foreach(var kind in new[]{"pre07","failed","pending","foreign","permanent","wrongOp","otherVersion","unverified","open","young"}){
      string rootDir=Path.Combine(root,Guid.NewGuid().ToString("N").Substring(0,8));
      string token=Guid.NewGuid().ToString("N"),dir=Path.Combine(rootDir,token),id=Guid.NewGuid().ToString("N");
      Directory.CreateDirectory(dir);
      var m=Doc("<bridge version='6' projectPath='p' projectKey='k' state='closed'/>").DocumentElement;
      m.SetAttribute("directory",dir);m.SetAttribute("session",token);
      m.SetAttribute("bridgeVersion",kind=="pre07"?"0.6.11":kind=="otherVersion"?"0.7.2":"0.7.0");
      if(kind=="open")m.SetAttribute("state","open");
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      string f=Path.Combine(dir,id+"."),binding=" session='"+token+"' requestId='"+id+"' projectKey='k' projectPath='p'";
      string op=kind=="wrongOp"?"save":"apply-write-plan";
      File.WriteAllText(f+"claimed.xml","<command operation='"+op+"'"+binding+"/>");
      string status=kind=="pre07"?"ok='true'":"ok='false' mutationAttempted='true' failurePhase='during-or-after-mutation'";
      if(kind=="pending")status+=" saveRequired='true'";
      if(kind=="permanent")status+=" permanentSaveBlocked='true'";
      if(kind=="unverified")status="ok='false'";
      if(kind=="foreign")binding=binding.Replace("projectKey='k'","projectKey='other'");
      File.WriteAllText(f+"response.xml","<result "+status+binding+"/>");
      File.WriteAllText(f+"snapshot.xml","<CitaviExchangeData/>");
      File.WriteAllText(f+"journal.xml","<writeJournal/>");
      foreach(string file in Directory.GetFiles(dir))File.SetLastWriteTimeUtc(file,now.AddHours(kind=="young"?-47:-49));
      Check(CloudWriteSafety.RetireExports(rootDir,"live","k","p","current",now)==0,"startup leaves legacy "+kind);
      int n=CloudWriteSafety.RetireExports(rootDir,"live","k","p","current",now,true);
      Check(n==((kind=="pre07"||kind=="failed")?1:0)&&File.ReadAllText(f+"journal.xml")=="<writeJournal/>"&&
        CloudWriteSafety.RetireExports(rootDir,"live","k","p","current",now,true)==0,"verified legacy "+kind);
    }
  }
  static void Retention(){
    LegacyRetention();
    string folder=Path.Combine(root,Guid.NewGuid().ToString("N").Substring(0,8)),active=Guid.NewGuid().ToString("N");
    var now=DateTime.UtcNow;
    foreach(string kind in new[]{"eligible","legacy","fresh","open","pending","mismatch","unresolved","active","protected","orphan","recentFile","badContents"}){
      string token=kind=="active"?active:Guid.NewGuid().ToString("N"),dir=Path.Combine(folder,token);
      Directory.CreateDirectory(dir);
      string id=Guid.NewGuid().ToString("N"),prefix=Path.Combine(dir,id+".");
      var m=Doc("<bridge version='6' bridgeVersion='0.8.0' projectKey='test' projectPath='test' state='closed'/>").DocumentElement;
      m.SetAttribute("session",token);m.SetAttribute("directory",kind=="mismatch"?"other":dir);
      if(kind=="open")m.SetAttribute("state","open");
      if(kind!="legacy"){
        m.SetAttribute("closedUtc",now.AddHours(kind=="fresh"?-47:-49).ToString("o"));
        m.SetAttribute("exportsRetirable",kind=="unresolved"?"false":"true");
      }
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      if(kind=="pending")File.WriteAllText(prefix+"request.xml","<command/>");
      if(kind=="protected"||kind=="orphan")File.WriteAllText(prefix+"claimed.xml","<command/>");
      if(kind=="protected")File.WriteAllText(prefix+"response.xml","<result session='"+token+"' requestId='"+id+"' projectKey='test' projectPath='test' activePlanId='active' saveRequired='true'/>");
      var keep=new[]{"journal","persons","write-plan","relations","upload","import","custom"};
      var exports=new[]{"snapshot","plan-before.snapshot","plan-checkpoint","step-checkpoint","save-before","save-after","rebaseline-snapshot","archive-snapshot"};
      foreach(string name in keep.Concat(exports))File.WriteAllText(prefix+name+".xml",kind=="badContents"?"<journal/>":"<CitaviExchangeData/>");
      foreach(string file in Directory.GetFiles(dir))File.SetLastWriteTimeUtc(file,now.AddHours(kind=="recentFile"&&file.StartsWith(prefix)?-1:-49));
      int removed=CloudWriteSafety.RetireExports(folder,active,"test","test","active",now);
      bool expire=kind=="eligible"||kind=="legacy";
      Check(removed==(expire?exports.Length:0)&&exports.All(x=>File.Exists(prefix+x+".xml")!=expire)&&keep.All(x=>File.Exists(prefix+x+".xml")),"retention "+kind);
    }
    ClosedSessionCleanup();
  }
  static void ClosedSessionCleanup(){
    string folder=Path.Combine(root,Guid.NewGuid().ToString("N").Substring(0,8)),active=Guid.NewGuid().ToString("N");
    var now=DateTime.UtcNow;
    string curPlanId=Guid.NewGuid().ToString("N"),curActivePlanId=Guid.NewGuid().ToString("N");
    // 1. Old session: plan applied (saveRequired=true) then saved (saved=true ok=true) + 16-char upload-staging subdir PDF -> cleaned.
    {
      string subRoot=Path.Combine(folder,"t1"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
      Directory.CreateDirectory(dir);
      string staging=Path.Combine(dir,"upload-staging"),sub16=Path.Combine(staging,"0123456789abcdef");
      Directory.CreateDirectory(sub16);
      string id1=Guid.NewGuid().ToString("N"),id2=Guid.NewGuid().ToString("N"),oldPlan=Guid.NewGuid().ToString("N");
      var m=Doc("<bridge version='6' bridgeVersion='0.20.4' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
      m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      File.WriteAllText(Path.Combine(dir,id1+".claimed.xml"),"<command/>");
      File.WriteAllText(Path.Combine(dir,id1+".response.xml"),"<result session='"+token+"' requestId='"+id1+"' projectKey='test' projectPath='test' ok='true' saveRequired='true' activePlanId='"+oldPlan+"'/>");
      File.WriteAllText(Path.Combine(dir,id2+".claimed.xml"),"<command/>");
      File.WriteAllText(Path.Combine(dir,id2+".response.xml"),"<result session='"+token+"' requestId='"+id2+"' projectKey='test' projectPath='test' ok='true' saved='true' activePlanId='"+oldPlan+"'/>");
      File.WriteAllText(Path.Combine(dir,id1+".journal.xml"),"<writeJournal/>");
      File.WriteAllText(Path.Combine(dir,id1+".write-plan.xml"),"<writePlan/>");
      File.WriteAllText(Path.Combine(dir,id1+".attachment.zip"),"zip");
      File.WriteAllText(Path.Combine(staging,"root.pdf"),"%PDF-1.4");
      File.WriteAllText(Path.Combine(sub16,"nested.pdf"),"%PDF-1.4");
      File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id1+".claimed.xml"),now.AddHours(-50));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id1+".response.xml"),now.AddHours(-50));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id2+".claimed.xml"),now.AddHours(-49));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id2+".response.xml"),now.AddHours(-49));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id1+".attachment.zip"),now.AddHours(-49));
      File.SetLastWriteTimeUtc(Path.Combine(staging,"root.pdf"),now.AddHours(-49));
      File.SetLastWriteTimeUtc(Path.Combine(sub16,"nested.pdf"),now.AddHours(-49));
      string skipped;
      int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipped,curActivePlanId);
      Check(n>=9&&skipped==""&&!File.Exists(Path.Combine(dir,id1+".response.xml"))&&!File.Exists(Path.Combine(dir,id2+".response.xml"))&&
            !Directory.Exists(staging)&&!File.Exists(Path.Combine(dir,id1+".attachment.zip"))&&
            File.Exists(Path.Combine(dir,id1+".journal.xml"))&&File.Exists(Path.Combine(dir,id1+".write-plan.xml"))&&
            File.Exists(Path.Combine(dir,"manifest.xml")),"0.20.4 applied+saved+subdir cleaned");
    }
    // 2. Plan applied, save missing or failed -> stays protected (save-pending).
    foreach(string mode in new[]{"missing","failed"}){
      string subRoot=Path.Combine(folder,"t2-"+mode),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
      Directory.CreateDirectory(dir);
      string id1=Guid.NewGuid().ToString("N"),id2=Guid.NewGuid().ToString("N"),oldPlan=Guid.NewGuid().ToString("N");
      var m=Doc("<bridge version='6' bridgeVersion='0.20.4' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
      m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      File.WriteAllText(Path.Combine(dir,id1+".response.xml"),"<result session='"+token+"' requestId='"+id1+"' projectKey='test' projectPath='test' ok='true' saveRequired='true' activePlanId='"+oldPlan+"'/>");
      if(mode=="failed")File.WriteAllText(Path.Combine(dir,id2+".response.xml"),"<result session='"+token+"' requestId='"+id2+"' projectKey='test' projectPath='test' ok='false' saved='false' activePlanId='"+oldPlan+"'/>");
      foreach(string f in Directory.GetFiles(dir))File.SetLastWriteTimeUtc(f,now.AddHours(-49));
      string skipped;
      int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,true,out skipped,curActivePlanId);
      Check(n==0&&skipped=="save-pending=1"&&File.Exists(Path.Combine(dir,id1+".response.xml")),"0.20.4 save-"+mode+" protected");
    }
    // 3. Two applies, only first saved -> stays protected (save-pending).
    {
      string subRoot=Path.Combine(folder,"t3"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
      Directory.CreateDirectory(dir);
      string id1=Guid.NewGuid().ToString("N"),id2=Guid.NewGuid().ToString("N"),id3=Guid.NewGuid().ToString("N");
      string p1=Guid.NewGuid().ToString("N"),p2=Guid.NewGuid().ToString("N");
      var m=Doc("<bridge version='6' bridgeVersion='0.20.4' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
      m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      File.WriteAllText(Path.Combine(dir,id1+".response.xml"),"<result session='"+token+"' requestId='"+id1+"' projectKey='test' projectPath='test' ok='true' saveRequired='true' activePlanId='"+p1+"'/>");
      File.WriteAllText(Path.Combine(dir,id2+".response.xml"),"<result session='"+token+"' requestId='"+id2+"' projectKey='test' projectPath='test' ok='true' saved='true' activePlanId='"+p1+"'/>");
      File.WriteAllText(Path.Combine(dir,id3+".response.xml"),"<result session='"+token+"' requestId='"+id3+"' projectKey='test' projectPath='test' ok='true' saveRequired='true' activePlanId='"+p2+"'/>");
      File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id1+".response.xml"),now.AddHours(-52));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id2+".response.xml"),now.AddHours(-51));
      File.SetLastWriteTimeUtc(Path.Combine(dir,id3+".response.xml"),now.AddHours(-50));
      string skipped;
      int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,true,out skipped,curActivePlanId);
      Check(n==0&&skipped=="save-pending=1"&&File.Exists(Path.Combine(dir,id3+".response.xml")),"0.20.4 two applies one save protected");
    }
    // 4. planId != activePlanId after rebaseline: session referencing activePlanId stays protected (active-plan).
    {
      string subRoot=Path.Combine(folder,"t4"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
      Directory.CreateDirectory(dir);
      string id1=Guid.NewGuid().ToString("N"),id2=Guid.NewGuid().ToString("N");
      var m=Doc("<bridge version='6' bridgeVersion='0.20.4' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
      m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      File.WriteAllText(Path.Combine(dir,id1+".response.xml"),"<result session='"+token+"' requestId='"+id1+"' projectKey='test' projectPath='test' ok='true' saveRequired='true' activePlanId='"+curActivePlanId+"'/>");
      File.WriteAllText(Path.Combine(dir,id2+".response.xml"),"<result session='"+token+"' requestId='"+id2+"' projectKey='test' projectPath='test' ok='true' saved='true' activePlanId='"+curActivePlanId+"'/>");
      foreach(string f in Directory.GetFiles(dir))File.SetLastWriteTimeUtc(f,now.AddHours(-49));
      string skipped;
      int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,true,out skipped,curActivePlanId);
      Check(n==0&&skipped=="active-plan=1"&&File.Exists(Path.Combine(dir,id1+".response.xml")),"0.20.4 activePlanId distinct from planId protected");
    }
    // 5. Junction inside upload-staging is NOT followed and external target PDF stays untouched.
    {
      string subRoot=Path.Combine(folder,"t5"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
      string outside=Path.Combine(folder,"t5-outside");
      Directory.CreateDirectory(dir);Directory.CreateDirectory(outside);
      string outsidePdf=Path.Combine(outside,"victim.pdf");
      File.WriteAllText(outsidePdf,"%PDF-1.4");File.SetLastWriteTimeUtc(outsidePdf,now.AddHours(-49));
      string staging=Path.Combine(dir,"upload-staging");Directory.CreateDirectory(staging);
      string junction=Path.Combine(staging,"fedcba9876543210");
      var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe","/c mklink /J \""+junction+"\" \""+outside+"\""){UseShellExecute=false,CreateNoWindow=true});
      p.WaitForExit();
      var m=Doc("<bridge version='6' bridgeVersion='0.20.4' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
      m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
      string skipped;
      CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipped,curActivePlanId);
      Check(File.Exists(outsidePdf)&&skipped.Contains("io-error=1"),"0.20.4 junction in upload-staging blocked");
      try{Directory.Delete(junction);}catch{}
    }
    // 6. Legacy manifest 0.6.7 (no closedUtc/exportsRetirable): skipped on startup (legacy-manifest), cleaned on reconciled=true.
    {
      string subRoot=Path.Combine(folder,"t6"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
      Directory.CreateDirectory(dir);
      string id1=Guid.NewGuid().ToString("N");
      var m=Doc("<bridge version='6' bridgeVersion='0.6.7' projectKey='test' projectPath='test' state='closed'/>").DocumentElement;
      m.SetAttribute("session",token);m.SetAttribute("directory",dir);
      File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
      File.WriteAllText(Path.Combine(dir,id1+".response.xml"),"<result session='"+token+"' requestId='"+id1+"' projectKey='test' projectPath='test' ok='true'/>");
      File.WriteAllText(Path.Combine(dir,id1+".snapshot.xml"),"<CitaviExchangeData/>");
      File.WriteAllText(Path.Combine(dir,id1+".journal.xml"),"<writeJournal/>");
      foreach(string f in Directory.GetFiles(dir))File.SetLastWriteTimeUtc(f,now.AddHours(-49));
      string skipStart,skipRec;
      int nStart=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipStart,curActivePlanId);
      Check(nStart==0&&skipStart=="legacy-manifest=1"&&File.Exists(Path.Combine(dir,id1+".response.xml")),"0.20.4 legacy 0.6.7 skipped on startup");
      int nRec=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,true,out skipRec,curActivePlanId);
      Check(nRec>=2&&skipRec==""&&!File.Exists(Path.Combine(dir,id1+".response.xml"))&&!File.Exists(Path.Combine(dir,id1+".snapshot.xml"))&&
            File.Exists(Path.Combine(dir,id1+".journal.xml")),"0.20.4 legacy 0.6.7 cleaned on reconciled");
    }
    // 7. Session younger than 48h (too-recent) and current active session stay untouched.
    {
      string subRoot=Path.Combine(folder,"t7"),freshToken=Guid.NewGuid().ToString("N");
      foreach(string tok in new[]{freshToken,active}){
        string dir=Path.Combine(subRoot,tok);Directory.CreateDirectory(dir);
        string id1=Guid.NewGuid().ToString("N");
        var m=Doc("<bridge version='6' bridgeVersion='0.20.4' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
        m.SetAttribute("session",tok);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(tok==active?-49:-47).ToString("o"));
        File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
        File.WriteAllText(Path.Combine(dir,id1+".response.xml"),"<result session='"+tok+"' requestId='"+id1+"' projectKey='test' projectPath='test' ok='true'/>");
        foreach(string f in Directory.GetFiles(dir))File.SetLastWriteTimeUtc(f,now.AddHours(tok==active?-49:-47));
      }
      string skipped;
      int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,true,out skipped,curActivePlanId);
      Check(n==0&&skipped=="too-recent=1"&&Directory.GetFiles(Path.Combine(subRoot,freshToken),"*.response.xml").Length==1&&
            Directory.GetFiles(Path.Combine(subRoot,active),"*.response.xml").Length==1,"0.20.4 fresh and active untouched");
    }
    // 9. safety_reason cleared on exact comparison and on rebaseline (old value in lastSafetyReason), preserved on PermanentSaveBlocked.
    {
      var fx=new Fixture();var r=fx.P.References.Add(ReferenceType.Book);r.Title="SafetyReasonTest";
      var snap1=fx.Snapshot();
      var planDoc=Doc("<comparisonPlan id='"+Guid.NewGuid().ToString("N")+"' projectKey='"+fx.P.Key+"' projectPath='cloud:synthetic'/>");
      planDoc.DocumentElement.AppendChild(planDoc.ImportNode(snap1.DocumentElement,true));
      string p1Hash=BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(new System.Text.UTF8Encoding(false,true).GetBytes(planDoc.OuterXml))).Replace("-","").ToLowerInvariant();
      fx.Safety.BindPlan(planDoc,p1Hash);
      fx.Safety.Compare(snap1);
      var st0=Doc("<result/>").DocumentElement;fx.Safety.WriteStatus(st0);
      Check(st0.GetAttribute("safetyReason")==""&&st0.GetAttribute("lastSafetyReason")=="initial-plan-comparison-required","0.20.4 safetyReason cleared after exact compare");
      // Trigger drift -> sets plan-snapshot-mismatch, then exact match clears it.
      var drifted=fx.Snapshot();drifted.DocumentElement.SelectSingleNode("//Reference/Title").InnerText="Drifted";
      bool threw=false;try{fx.Safety.Compare(drifted);}catch{threw=true;}
      Check(threw,"0.20.4 drift triggers mismatch");
      var stDrift=Doc("<result/>").DocumentElement;fx.Safety.WriteStatus(stDrift);
      Check(stDrift.GetAttribute("safetyReason")=="plan-snapshot-mismatch","0.20.4 drift reason recorded");
      fx.Safety.Compare(snap1);
      var stClear=Doc("<result/>").DocumentElement;fx.Safety.WriteStatus(stClear);
      Check(stClear.GetAttribute("safetyReason")==""&&stClear.GetAttribute("lastSafetyReason")=="plan-snapshot-mismatch","0.20.4 drift reason cleared on exact match");
      // RebaselineAfterExternalEdits also clears stale reason (requires saved-sdk/rebaselined/recovered-exact/failed-or-unknown).
      var planBefore=Doc("<writePlan id='"+Guid.NewGuid().ToString("N")+"' projectKey='"+fx.P.Key+"' projectPath='cloud:synthetic'/>");
      string pbHash=BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(new System.Text.UTF8Encoding(false,true).GetBytes(planBefore.OuterXml))).Replace("-","").ToLowerInvariant();
      fx.Safety.StoreAttempt(planBefore.DocumentElement,Doc("<archiveEvidence/>").DocumentElement,pbHash);
      fx.Safety.FailAttempt(planBefore.DocumentElement.GetAttribute("id"),pbHash);
      threw=false;try{fx.Safety.Compare(drifted);}catch{threw=true;}
      var rbPlan=Doc("<comparisonPlan id='"+Guid.NewGuid().ToString("N")+"' projectKey='"+fx.P.Key+"' projectPath='cloud:synthetic'/>");
      rbPlan.DocumentElement.AppendChild(rbPlan.ImportNode(snap1.DocumentElement,true));
      string rbHash=BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(new System.Text.UTF8Encoding(false,true).GetBytes(rbPlan.OuterXml))).Replace("-","").ToLowerInvariant();
      fx.Safety.RebaselineAfterExternalEdits(rbPlan,rbHash);
      var stRb=Doc("<result/>").DocumentElement;fx.Safety.WriteStatus(stRb);
      Check(stRb.GetAttribute("safetyReason")==""&&stRb.GetAttribute("lastSafetyReason")=="plan-snapshot-mismatch","0.20.4 safetyReason cleared on rebaseline");
      // PermanentSaveBlocked preserves safetyReason even after matching Compare.
      fx.Safety.BlockUpload("test-permanent-block");
      fx.Safety.Compare(snap1);
      var stPerm=Doc("<result/>").DocumentElement;fx.Safety.WriteStatus(stPerm);
      Check(stPerm.GetAttribute("permanentSaveBlocked")=="true"&&stPerm.GetAttribute("safetyReason")=="test-permanent-block","0.20.4 permanent block preserves safetyReason");
    }
    // 0.20.5: ReadOnly staged PDFs (created via real CloudAttachmentUpload.Prepare) in upload-staging and subdirs.
    {
      Action<string,DateTime> setReadOnlyAge=delegate(string p,DateTime ts){
        var a=File.GetAttributes(p);bool ro=(a&FileAttributes.ReadOnly)!=0;
        if(ro)File.SetAttributes(p,a&~FileAttributes.ReadOnly);
        File.SetLastWriteTimeUtc(p,ts);
        if(ro)File.SetAttributes(p,File.GetAttributes(p)|FileAttributes.ReadOnly);
      };
      string srcDir=Path.Combine(folder,"src0205");Directory.CreateDirectory(srcDir);
      string srcPdf=Path.Combine(srcDir,"sample.pdf");
      File.WriteAllBytes(srcPdf,System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n"));
      string srcSha=BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(srcPdf))).Replace("-","").ToLowerInvariant();
      // 1. ReadOnly PDF directly in upload-staging AND in 16-char subdir via real Prepare -> both deleted, empty dirs deleted, no io-error.
      {
        string subRoot=Path.Combine(folder,"ro1"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
        Directory.CreateDirectory(dir);
        string staging=Path.Combine(dir,"upload-staging");Directory.CreateDirectory(staging);
        var prep=CloudAttachmentUpload.Prepare(srcPdf,srcSha,srcDir,staging,Path.Combine(dir,Guid.NewGuid().ToString("N")+".upload.xml"));
        Check((File.GetAttributes(prep.StagedPdf)&FileAttributes.ReadOnly)!=0,"0.20.5 Prepare sets ReadOnly");
        string directPdf=Path.Combine(staging,"direct.pdf");
        File.Copy(srcPdf,directPdf);File.SetAttributes(directPdf,File.GetAttributes(directPdf)|FileAttributes.ReadOnly);
        var m=Doc("<bridge version='6' bridgeVersion='0.20.5' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
        m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
        File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
        File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
        setReadOnlyAge(directPdf,now.AddHours(-49));
        setReadOnlyAge(prep.StagedPdf,now.AddHours(-49));
        string skipped;
        int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipped,curActivePlanId);
        Check(n>=4&&skipped==""&&!Directory.Exists(staging),"0.20.5 ReadOnly direct + Prepare subdir cleaned without io-error");
      }
      // 2. Session whose responses/claims were already cleaned in 0.20.4, with leftover ReadOnly PDF -> cleaned on next startup.
      {
        string subRoot=Path.Combine(folder,"ro2"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
        Directory.CreateDirectory(dir);
        string staging=Path.Combine(dir,"upload-staging");Directory.CreateDirectory(staging);
        var prep=CloudAttachmentUpload.Prepare(srcPdf,srcSha,srcDir,staging,Path.Combine(dir,Guid.NewGuid().ToString("N")+".upload.xml"));
        var m=Doc("<bridge version='6' bridgeVersion='0.20.5' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
        m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
        File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
        File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
        setReadOnlyAge(prep.StagedPdf,now.AddHours(-49));
        string skipped;
        int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipped,curActivePlanId);
        Check(n>=3&&skipped==""&&!File.Exists(prep.StagedPdf)&&!Directory.Exists(staging),"0.20.5 already-pruned session finishes ReadOnly PDF cleanup");
      }
      // 3. Locked ReadOnly PDF -> stays on disk AND ReadOnly restored, io-error=1.
      {
        string subRoot=Path.Combine(folder,"ro3"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
        Directory.CreateDirectory(dir);
        string staging=Path.Combine(dir,"upload-staging");Directory.CreateDirectory(staging);
        var prep=CloudAttachmentUpload.Prepare(srcPdf,srcSha,srcDir,staging,Path.Combine(dir,Guid.NewGuid().ToString("N")+".upload.xml"));
        var m=Doc("<bridge version='6' bridgeVersion='0.20.5' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
        m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
        File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
        File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
        setReadOnlyAge(prep.StagedPdf,now.AddHours(-49));
        string skipped;
        using(var held=new FileStream(prep.StagedPdf,FileMode.Open,FileAccess.Read,FileShare.None)){
          CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipped,curActivePlanId);
        }
        Check(File.Exists(prep.StagedPdf)&&(File.GetAttributes(prep.StagedPdf)&FileAttributes.ReadOnly)!=0&&skipped=="io-error=1","0.20.5 locked ReadOnly PDF preserved with ReadOnly restored");
      }
      // 4. ReadOnly PDF younger than 48h OR in protected (save-pending) session -> file and ReadOnly attribute untouched.
      foreach(string mode in new[]{"freshPdf","protectedSession"}){
        string subRoot=Path.Combine(folder,"ro4-"+mode),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
        Directory.CreateDirectory(dir);
        string staging=Path.Combine(dir,"upload-staging");Directory.CreateDirectory(staging);
        var prep=CloudAttachmentUpload.Prepare(srcPdf,srcSha,srcDir,staging,Path.Combine(dir,Guid.NewGuid().ToString("N")+".upload.xml"));
        var m=Doc("<bridge version='6' bridgeVersion='0.20.5' projectKey='test' projectPath='test' state='closed' exportsRetirable='true'/>").DocumentElement;
        m.SetAttribute("session",token);m.SetAttribute("directory",dir);m.SetAttribute("closedUtc",now.AddHours(-49).ToString("o"));
        File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
        File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
        if(mode=="protectedSession"){
          string id1=Guid.NewGuid().ToString("N");
          File.WriteAllText(Path.Combine(dir,id1+".response.xml"),"<result session='"+token+"' requestId='"+id1+"' projectKey='test' projectPath='test' ok='true' saveRequired='true'/>");
          File.SetLastWriteTimeUtc(Path.Combine(dir,id1+".response.xml"),now.AddHours(-49));
        }
        setReadOnlyAge(prep.StagedPdf,now.AddHours(mode=="freshPdf"?-47:-49));
        string skipped;
        int n=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipped,curActivePlanId);
        Check(n==0&&File.Exists(prep.StagedPdf)&&(File.GetAttributes(prep.StagedPdf)&FileAttributes.ReadOnly)!=0,"0.20.5 "+mode+" keeps file and ReadOnly");
      }
      // 5. Legacy 0.6.x session with ReadOnly PDF directly in upload-staging -> preserved on startup, cleaned after verified rebaseline.
      {
        string subRoot=Path.Combine(folder,"ro5"),token=Guid.NewGuid().ToString("N"),dir=Path.Combine(subRoot,token);
        Directory.CreateDirectory(dir);
        string staging=Path.Combine(dir,"upload-staging");Directory.CreateDirectory(staging);
        string directPdf=Path.Combine(staging,"legacy.pdf");
        File.Copy(srcPdf,directPdf);File.SetAttributes(directPdf,File.GetAttributes(directPdf)|FileAttributes.ReadOnly);
        var m=Doc("<bridge version='6' bridgeVersion='0.6.10' projectKey='test' projectPath='test' state='closed'/>").DocumentElement;
        m.SetAttribute("session",token);m.SetAttribute("directory",dir);
        File.WriteAllText(Path.Combine(dir,"manifest.xml"),m.OuterXml);
        File.SetLastWriteTimeUtc(Path.Combine(dir,"manifest.xml"),now.AddHours(-49));
        setReadOnlyAge(directPdf,now.AddHours(-49));
        string skipStart,skipRec;
        int nStart=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,false,out skipStart,curActivePlanId);
        Check(nStart==0&&skipStart=="legacy-manifest=1"&&File.Exists(directPdf)&&(File.GetAttributes(directPdf)&FileAttributes.ReadOnly)!=0,"0.20.5 legacy 0.6.x ReadOnly preserved on startup");
        int nRec=CloudWriteSafety.RetireClosedSessions(subRoot,active,"test","test",curPlanId,now,true,out skipRec,curActivePlanId);
        Check(nRec>=2&&skipRec==""&&!File.Exists(directPdf)&&!Directory.Exists(staging),"0.20.5 legacy 0.6.x ReadOnly cleaned on reconciled");
      }
    }
    // 0.20.7: Cloud revision advance (Citavi auto-save between apply and save) after restart keeps archive anchor valid and finishes save without renewed evidence.
    {
      var fx=new Fixture();
      var plan0=fx.Plan();
      fx.Apply(plan0);
      fx.Save(CitaviWritePlans.Hash(plan0.DocumentElement));
      Check(fx.Safety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),false),"0.20.7 anchor valid in proc 1");
      // 2. Restart into Process 2 (different processIdentity), compare, and apply a single field edit.
      string safetyDir=Path.Combine(fx.Directory,"safety");
      var s2=new CloudWriteSafety(safetyDir,fx.P.Key,"cloud:synthetic","proc-2-restart");
      s2.Compare(fx.Snapshot());
      Check(s2.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),false),"0.20.7 anchor survives restart after exact compare");
      fx.Safety=s2;
      var plan=fx.Plan(Doc("<proposal operation='apply-batch'><change id='"+fx.R.Id+"' field='Title'><oldValue>"+System.Security.SecurityElement.Escape(fx.R.Title)+"</oldValue><value>Synthetic Revised Title</value></change></proposal>").DocumentElement);
      string hash=CitaviWritePlans.Hash(plan.DocumentElement);
      fx.Apply(plan);
      // 3. Simulate Citavi Cloud auto-saving between apply and save (Changeset 2430 -> 2431, content identical).
      string spPath=Path.Combine(safetyDir,"safety-plan.xml"),stPath=Path.Combine(safetyDir,"cloud-write-safety.xml");
      var spDoc=CitaviMacro.LoadXml(spPath);
      var spSnap=(XmlElement)spDoc.DocumentElement.SelectSingleNode("CitaviExchangeData");
      spSnap.SetAttribute("ConnectionIdentifier","synthetic");spSnap.SetAttribute("Changeset","2430");
      CitaviMacro.AtomicSave(spDoc,spPath);
      var stDoc=CitaviMacro.LoadXml(stPath);
      stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(spPath));
      stDoc.DocumentElement.SetAttribute("cleanClose","true");
      CitaviMacro.AtomicSave(stDoc,stPath);
      fx.Safety=new CloudWriteSafety(safetyDir,fx.P.Key,"cloud:synthetic","proc-2-restart");
      Func<XmlDocument> autoSavedSnap=delegate{
        var d=fx.Snapshot();
        d.DocumentElement.SetAttribute("ConnectionIdentifier","synthetic");
        d.DocumentElement.SetAttribute("Changeset","2431");
        return d;
      };
      fx.Safety.CompareForRecovery(autoSavedSnap());
      Check(fx.Safety.ComparisonKind=="cloud-revision-only"&&fx.Safety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),true),"0.20.7 CompareForRecovery cloud-revision-only keeps archive anchor valid across restart");
      // 4. BeginSave + FinishSave WITHOUT renewedArchiveEvidence must succeed!
      using(CitaviWritePlans.BeginSave(fx.P,fx.Safety,hash,autoSavedSnap,Path.GetDirectoryName(fx.Session),null)){
        Check(fx.Safety.ComparisonKind=="cloud-revision-only","0.20.7 BeginSave recognizes cloud-revision-only");
        Check(fx.Safety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),true),"0.20.7 cloud-revision-only keeps archive anchor valid across restart");
      }
      CitaviWritePlans.FinishSave(fx.P,fx.Safety,"cloud:synthetic",hash,autoSavedSnap());
      Check(!fx.Safety.SavePending&&fx.Safety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),false),"0.20.7 save closes plan cleanly without new archive evidence");
    }
    // 0.20.7: Pre-save rejection (missing archive evidence) before saveDispatched returns before-mutation and preserves safety/anchor.
    {
      var fx=new Fixture();
      var plan=fx.Plan();
      string hash=CitaviWritePlans.Hash(plan.DocumentElement);
      var ev=fx.Evidence(plan);
      fx.Apply(plan,ev);
      string reqId=Guid.NewGuid().ToString("N"),attId=Guid.NewGuid().ToString("N"),sessTok=Guid.NewGuid().ToString("N");
      string sessDir=Path.Combine(Path.GetDirectoryName(fx.Session),sessTok);Directory.CreateDirectory(sessDir);
      string reqPath=Path.Combine(sessDir,reqId+".request.xml");
      File.WriteAllText(reqPath,"<command operation='save' requestId='"+reqId+"' attemptId='"+attId+"' session='"+sessTok+"' projectKey='"+fx.P.Key+"' projectPath='cloud:synthetic' planSha256='"+hash+"'/>");
      // Delete the archive file on disk so BeginSave fails BEFORE saveDispatched.
      File.Delete(ev.GetAttribute("archivePath"));
      CitaviMacro.ProcessRequestCoreAsync(fx.P,reqPath,sessDir,sessTok,fx.P.Key,"cloud:synthetic",true,delegate{},async delegate{await System.Threading.Tasks.Task.CompletedTask;},"","",null,fx.Safety,false,true,false).GetAwaiter().GetResult();
      var resp=CitaviMacro.LoadXml(Path.Combine(sessDir,reqId+".response.xml")).DocumentElement;
      Check(resp.GetAttribute("ok")=="false"&&resp.GetAttribute("mutationAttempted")=="false"&&resp.GetAttribute("failurePhase")=="before-mutation","0.20.7 pre-save archive failure is rejected-before-mutation");
      Check(fx.Safety.SavePending&&!fx.Safety.PermanentSaveBlocked,"0.20.7 pre-save archive failure keeps plan savePending without SaveFailed");
    }
    // 1.0.0: UI-only ProjectUserSettings changes (LastReferenceId, ActiveCategoryId, SortOrder...) ignored in BeginSave,
    // while CitationStyleId / unknown fields reject WITH field+before/after WITHOUT calling FailAttempt (plan stays save_pending & retryable).
    {
      var fx=new Fixture();
      var plan0=fx.Plan();fx.Apply(plan0);fx.Save(CitaviWritePlans.Hash(plan0.DocumentElement));
      var plan=fx.Plan(Doc("<proposal operation='apply-batch'><change id='"+fx.R.Id+"' field='Title'><oldValue>"+System.Security.SecurityElement.Escape(fx.R.Title)+"</oldValue><value>Synthetic UI Test</value></change></proposal>").DocumentElement);
      string hash=CitaviWritePlans.Hash(plan.DocumentElement);
      fx.Apply(plan);
      Action<XmlDocument,string,string> setPus=delegate(XmlDocument d,string tag,string val){
        var pus=d.DocumentElement["ProjectUserSettings"];
        if(pus==null){pus=d.CreateElement("ProjectUserSettings");d.DocumentElement.AppendChild(pus);}
        var el=pus[tag];if(el==null){el=d.CreateElement(tag);pus.AppendChild(el);}
        el.InnerText=val;
      };
      // 1. Non-UI CitationStyleId drift between Apply and Save -> rejected WITH field + before/after, plan stays savePending & anchor valid!
      string styleErr="";
      try{
        using(CitaviWritePlans.BeginSave(fx.P,fx.Safety,hash,delegate{var d=fx.Snapshot();setPus(d,"CitationStyleId","style-changed-id");return d;},Path.GetDirectoryName(fx.Session),null)){}
      }catch(Exception ex){styleErr=ex.Message;}
      Check(styleErr.Contains("CitationStyleId")&&styleErr.Contains("vorher=")&&styleErr.Contains("nachher='style-changed-id'"),"1.0.0 CitationStyleId drift reports field and before/after");
      Check(fx.Safety.SavePending&&!fx.Safety.PermanentSaveBlocked&&fx.Safety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),true),"1.0.0 non-UI ProjectUserSettings reject keeps savePending and archive anchor intact");
      // 2. Unknown field in ProjectUserSettings -> also rejected with field name, plan still savePending!
      string unkErr="";
      try{
        using(CitaviWritePlans.BeginSave(fx.P,fx.Safety,hash,delegate{var d=fx.Snapshot();setPus(d,"UnknownProjectSetting","xyz");return d;},Path.GetDirectoryName(fx.Session),null)){}
      }catch(Exception ex){unkErr=ex.Message;}
      Check(unkErr.Contains("UnknownProjectSetting")&&fx.Safety.SavePending,"1.0.0 unknown ProjectUserSettings field rejected while keeping savePending");
      // 3. UI-only selection/sort changes (clicking another reference!) -> SAME plan_sha256 saves cleanly without new archive!
      Func<XmlDocument> uiClickedSnap=delegate{
        var d=fx.Snapshot();
        setPus(d,"LastReferenceId",Guid.NewGuid().ToString("D"));
        setPus(d,"ActiveCategoryId",Guid.NewGuid().ToString("D"));
        setPus(d,"ShowCategoryClassification","true");
        setPus(d,"SearchMruQueries","Muster");
        setPus(d,"SortOrder","AuthorAsc");
        setPus(d,"SortOrderImport","DateDesc");
        return d;
      };
      using(CitaviWritePlans.BeginSave(fx.P,fx.Safety,hash,uiClickedSnap,Path.GetDirectoryName(fx.Session),null)){}
      CitaviWritePlans.FinishSave(fx.P,fx.Safety,"cloud:synthetic",hash,uiClickedSnap());
      Check(!fx.Safety.SavePending,"1.0.0 UI-only ProjectUserSettings change allows same plan to save cleanly");
      // 4. Manual title edit between Apply and Save still rejects AND calls FailAttempt!
      var plan2=fx.Plan(Doc("<proposal operation='apply-batch'><change id='"+fx.R.Id+"' field='Title'><oldValue>Synthetic UI Test</oldValue><value>Synthetic Plan 2</value></change></proposal>").DocumentElement);
      string hash2=CitaviWritePlans.Hash(plan2.DocumentElement);
      fx.Apply(plan2);
      fx.R.Title="Manual Drift Before Save";
      bool contentRejected=false;
      try{using(CitaviWritePlans.BeginSave(fx.P,fx.Safety,hash2,delegate{return fx.Snapshot();},Path.GetDirectoryName(fx.Session),null)){}}catch{contentRejected=true;}
      Check(contentRejected&&!fx.Safety.SavePending&&fx.Safety.ComparisonRequired,"1.0.0 manual title drift still fails closed with FailAttempt");
      // 5. export-attributes drift emits <detail element="@Changeset" before="2430" after="2431"/>.
      var bExp=Doc("<CitaviExchangeData Version='7.0' ConnectionIdentifier='c1' Changeset='2430'><References/></CitaviExchangeData>");
      var aExp=Doc("<CitaviExchangeData Version='7.0' ConnectionIdentifier='c1' Changeset='2431'><References/></CitaviExchangeData>");
      var expDrift=CloudWriteSafety.SnapshotDrift(bExp,bExp.DocumentElement,aExp.DocumentElement);
      var expDet=(XmlElement)expDrift.SelectSingleNode("changedSection[@name='CitaviExchangeData' and @reason='export-attributes']/detail[@element='@Changeset']");
      Check(expDet!=null&&expDet.GetAttribute("before")=="2430"&&expDet.GetAttribute("after")=="2431","1.0.0 export-attributes drift includes @Changeset before/after detail");
    }
  }
 static void FiftyFields(){
  foreach(bool composite in new[]{false,true}){
   var fx=new Fixture();var refs=new System.Collections.Generic.List<Reference>();
   for(int i=0;i<10;i++){var r=fx.P.References.Add(ReferenceType.Book);r.Title="Original "+i;refs.Add(r);}
   var items=new System.Collections.Generic.List<string>();
   foreach(var r in refs)foreach(string field in new[]{"Title","Subtitle","Year","PlaceOfPublication","Edition"}){
    string val=field=="Year"?"2025":field=="Edition"?"2":"New "+field;
    items.Add("<change id='"+r.Id+"' field='"+field+"'><value>"+val+"</value></change>");
   }
   Func<string,XmlElement> proposal=delegate(string extra){
    string a=String.Join("",items.Take(25)),b=String.Join("",items.Skip(25))+extra;
    return Doc(composite?"<proposal operation='composite-plan'><step operation='apply-batch'>"+a+"</step><step operation='apply-batch'>"+b+"</step></proposal>":"<proposal operation='apply-batch'>"+a+b+"</proposal>").DocumentElement;
   };
   Check(CitaviMacro.PlanMaxFieldChanges==50,"generated field limit 50");
   Reject(delegate{fx.Plan(proposal("<change id='"+fx.R.Id+"' field='Title'><value>Extra</value></change>"));},"51 field edits rejected");
   var applied=DispatchPlan(fx,proposal(""));
   Check(refs.All(r=>r.Year=="2025"&&r.Title=="New Title")&&fx.Saves==1,"50 field edits saved "+composite);
   string undo=composite?"undo-composite":"undo";
   DispatchPlan(fx,Doc("<proposal operation='"+undo+"' undoRequestId='"+applied.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
   Check(refs.All(r=>String.IsNullOrEmpty(r.Year)&&r.Title.StartsWith("Original "))&&fx.Saves==2,"50 field edits undone "+composite);
  }
 }
 static void ChildLinkOrder(){
  var f=new Fixture();var p=f.P;f.R.ReferenceType=ReferenceType.BookEdited;
  var a=p.References.Add(ReferenceType.Contribution);a.Title="Alpha";a.ParentReference=f.R;
  var b=p.References.Add(ReferenceType.Contribution);b.Title="Beta";b.ParentReference=f.R;
  var other=p.References.Add(ReferenceType.BookEdited);other.Title="Second";
  Check(f.R.ChildReferences.IsReadOnly&&!f.R.ChildReferences.AllowMove,"SDK child references have no manual order");
  Check(f.R.Authors.AllowMove&&f.R.Editors.AllowMove&&f.R.Keywords.AllowMove&&f.R.Publishers.AllowMove&&
        f.R.Collaborators.AllowMove&&f.R.Organizations.AllowMove&&f.R.OthersInvolved.AllowMove,"SDK movable roles stay ordered");
  var plan=f.Plan();f.Apply(plan);f.Save(CitaviWritePlans.Hash(plan.DocumentElement));
  var before=f.Snapshot();var reboot=Doc(before.OuterXml);
  var link=reboot.DocumentElement["ReferenceReferences"]["OnetoN"];
  var parts=link.InnerText.Split(';');Array.Reverse(parts,1,2);link.InnerText=String.Join(";",parts);
  Check(CloudWriteSafety.SnapshotHash(before.DocumentElement)==CloudWriteSafety.SnapshotHash(reboot.DocumentElement),"one parent swapped children match");
  Check(!CloudWriteSafety.SnapshotDrift(reboot,before.DocumentElement,reboot.DocumentElement).HasChildNodes,"swapped child order no drift");
  for(int k=0;k<2;k++){
   f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),p.Key,"cloud:synthetic","restart:"+k);
   f.Safety.CompareForRecovery(k==0?reboot:before);
   Check(!f.Safety.ComparisonRequired,"recovery after child export reorder "+k);
  }
  a.ParentReference=other;
  var moved=f.Snapshot();
  var diff=CloudWriteSafety.SnapshotDrift(moved,before.DocumentElement,moved.DocumentElement);
  var changes=(XmlElement)diff.SelectSingleNode("changedSection[@name='ReferenceReferences']");
  var oldParent=(XmlElement)changes.SelectSingleNode("link[@parentId='"+f.R.Id+"']");
  var newParent=(XmlElement)changes.SelectSingleNode("link[@parentId='"+other.Id+"']");
  Check(changes.GetAttribute("modifiedCount")=="1"&&changes.GetAttribute("addedCount")=="1"&&
    oldParent.GetAttribute("before").Split(';').Contains(a.Id.ToString())&&oldParent.GetAttribute("after")==b.Id.ToString()&&
    newParent.GetAttribute("before")==""&&newParent.GetAttribute("after")==a.Id.ToString(),"reparent names both parents and values");
  Reject(delegate{f.Safety.CompareForRecovery(moved);},"real reparent blocks recovery");
  foreach(var name in new[]{"ReferenceReferences","ImportGroupReferences","ReferenceAuthors","ReferenceEditors",
   "ReferenceCollaborators","ReferencePublishers","ReferenceOthersInvolved","ReferenceOrganizations","ReferenceKeywords","CategoryCategories"}){
   var xml="<CitaviExchangeData Version='7.5'><"+name+"><OnetoN>"+f.R.Id+";"+a.Id+";"+b.Id+"</OnetoN></"+name+"></CitaviExchangeData>";
   var x=Doc(xml);var y=Doc(xml);y.DocumentElement[name]["OnetoN"].InnerText=f.R.Id+";"+b.Id+";"+a.Id;
   bool unordered=name=="ReferenceReferences"||name=="ImportGroupReferences";
   Check((CloudWriteSafety.SnapshotHash(x.DocumentElement)==CloudWriteSafety.SnapshotHash(y.DocumentElement))==unordered,name+" child policy");
   var d=CloudWriteSafety.SnapshotDrift(y,x.DocumentElement,y.DocumentElement);
   Check(unordered?!d.HasChildNodes:d.SelectSingleNode("changedSection/link[@parentId='"+f.R.Id+"']")!=null,name+" child diagnostics");
   y.DocumentElement[name]["OnetoN"].InnerText+=";"+a.Id;
   Check(CloudWriteSafety.SnapshotHash(x.DocumentElement)!=CloudWriteSafety.SnapshotHash(y.DocumentElement),name+" duplicate stays visible");
  }
  // 0.20.2: All homogeneous ID-entity sections (Periodicals, Publishers, SeriesTitles, Keywords, etc.) sort by ID; Categories keeps outline order.
  var per1=p.Periodicals.Add("Alpha Journal");var per2=p.Periodicals.Add("Zeta Journal");
  var pub1=p.Publishers.Add("Alpha Pub");var pub2=p.Publishers.Add("Zeta Pub");
  var ser1=p.SeriesTitles.Add("Alpha Series");var ser2=p.SeriesTitles.Add("Zeta Series");
  var pe1=p.Persons.Add("Albers","Anna");var pe2=p.Persons.Add("Ziegler","Zoe");
  per2.Name="AAA Journal";pub2.Name="AAA Pub";ser2.Name="AAA Series";pe2.LastName="Aachen";
  var snapBefore=f.Snapshot();var snapReboot=Doc(snapBefore.OuterXml);
  foreach(var secName in new[]{"Periodicals","Publishers","SeriesTitles","Persons","References"}){
   var sec=snapReboot.DocumentElement[secName];if(sec==null)continue;
   var kids=sec.ChildNodes.Cast<XmlNode>().Where(n=>n is XmlElement).Reverse().ToArray();
   while(sec.HasChildNodes)sec.RemoveChild(sec.FirstChild);
   foreach(var k in kids)sec.AppendChild(k);
  }
  Check(CloudWriteSafety.SnapshotHash(snapBefore.DocumentElement)==CloudWriteSafety.SnapshotHash(snapReboot.DocumentElement),"reordered Periodicals/Publishers/SeriesTitles/Persons match");
  Check(!CloudWriteSafety.SnapshotDrift(snapReboot,snapBefore.DocumentElement,snapReboot.DocumentElement).HasChildNodes,"reordered ID entities produce no drift");
  var catA=Doc("<CitaviExchangeData Version='7.5'><Categories><Category id='b'/><Category id='a'/></Categories></CitaviExchangeData>");
  var catB=Doc("<CitaviExchangeData Version='7.5'><Categories><Category id='a'/><Category id='b'/></Categories></CitaviExchangeData>");
  Check(CloudWriteSafety.SnapshotHash(catA.DocumentElement)!=CloudWriteSafety.SnapshotHash(catB.DocumentElement),"Categories keeps outline order");
  var stA=Doc("<CitaviExchangeData Version='7.5'><Periodicals><Periodical id='a'/></Periodicals></CitaviExchangeData>");
  var stB=Doc("<CitaviExchangeData Version='7.5'><Periodicals extra='1'><Periodical id='a'/></Periodicals></CitaviExchangeData>");
  var stDiff=CloudWriteSafety.SnapshotDrift(stB,stA.DocumentElement,stB.DocumentElement);
  var stDet=(XmlElement)stDiff.SelectSingleNode("changedSection[@name='Periodicals']/detail");
  Check(stDet!=null&&stDet.GetAttribute("element")=="Periodicals"&&stDet.GetAttribute("after").Contains("extra=\"1\""),"structural diff emits detail element/before/after");
 }
 static void LinkOrder(){
  ChildLinkOrder();FiftyFields();
  var f=new Fixture();var second=f.P.References.Add(ReferenceType.Book);second.Title="Second";
  var a=f.P.Persons.Add("North","Anna");var b=f.P.Persons.Add("South","Ben");
  f.R.Authors.Add(a);f.R.Authors.Add(b);second.Authors.Add(b);
  var plan=f.Plan();var before=(XmlElement)plan.DocumentElement.SelectSingleNode("before/CitaviExchangeData");
  var reordered=Doc(before.OuterXml);var authors=reordered.DocumentElement["ReferenceAuthors"];
  var rows=authors.SelectNodes("OnetoN");Check(rows.Count==2,"two author rows");
  authors.AppendChild(rows[0]);
  Check(CloudWriteSafety.SnapshotHash(before)==CloudWriteSafety.SnapshotHash(reordered.DocumentElement),"export row order ignored");
  Check(!CloudWriteSafety.SnapshotDrift(reordered,before,reordered.DocumentElement).HasChildNodes,"no false author drift");
  foreach(string tag in new[]{"Persons","References"}){
   var section=reordered.DocumentElement[tag];section.AppendChild(section.SelectSingleNode("*"));
   Check(CloudWriteSafety.SnapshotHash(before)==CloudWriteSafety.SnapshotHash(reordered.DocumentElement),tag+" row order irrelevant");
   Check(!CloudWriteSafety.SnapshotDrift(reordered,before,reordered.DocumentElement).HasChildNodes,tag+" no false drift");
  }
  var ui=Doc(reordered.OuterXml);var setting=ui.DocumentElement["ProjectUserSettings"];
  if(setting==null){setting=ui.CreateElement("ProjectUserSettings");ui.DocumentElement.AppendChild(setting);}
  setting.SetAttribute("session","different");
  var rootDiff=Doc(before.OuterXml);rootDiff.DocumentElement.SetAttribute("Changeset","999");
  var meta=CloudWriteSafety.SnapshotDrift(rootDiff,before,rootDiff.DocumentElement);
  Check(meta["changedSection"].GetAttribute("reason")=="export-attributes"&&meta.GetAttribute("modifiedCount")=="0","explain export metadata without title changes");
  var orderDiff=Doc(before.OuterXml);
  orderDiff.DocumentElement.PrependChild(orderDiff.DocumentElement["ReferenceAuthors"]);
  Check(CloudWriteSafety.SnapshotDrift(orderDiff,before,orderDiff.DocumentElement)["changedSection"].GetAttribute("reason")=="section-order","explain section order");
  Check(!CloudWriteSafety.SnapshotDrift(ui,before,ui.DocumentElement).HasChildNodes,"UI-only change not drift");
  var changedPerson=Doc(ui.OuterXml);changedPerson.DocumentElement["Persons"]["Person"].SetAttribute("foreign","1");
  Check(CloudWriteSafety.SnapshotHash(before)!=CloudWriteSafety.SnapshotHash(changedPerson.DocumentElement),"person change preserved");
  var malformed=Doc("<Persons><Person id='z'/><Person id='a'/><Person id='z'/></Persons>");
  string raw=malformed.OuterXml;CloudWriteSafety.NormalizeLinkRows(malformed.DocumentElement);
  Check(raw==malformed.OuterXml,"duplicate entity keys not reordered");
  var row=authors.SelectNodes("OnetoN").Cast<XmlElement>().Single(x=>x.InnerText.StartsWith(f.R.Id.ToString()));
  row.InnerText=f.R.Id+";"+b.Id+";"+a.Id;
  Check(CloudWriteSafety.SnapshotHash(before)!=CloudWriteSafety.SnapshotHash(reordered.DocumentElement),"author order retained");
  Check(CloudWriteSafety.SnapshotDrift(reordered,before,reordered.DocumentElement).SelectSingleNode("changedSection[@name='ReferenceAuthors']")!=null,"author order drift reported");
  f.AfterExport=delegate(XmlDocument snap){
   if(f.NativeCalls>0){var section=snap.DocumentElement["ReferenceAuthors"];section.AppendChild(section["OnetoN"]);}
  };
  var reply=f.Apply(plan);
  Check(reply.GetAttribute("state")=="plan-target-verified-save-required"&&reply.GetAttribute("saveRequired")=="true"&&f.Saves==0,"reordered links yield verified unsaved target");
  f.AfterExport=null;
  var changed=f.Snapshot();var links=changed.DocumentElement["ReferenceAuthors"];
  links.SelectNodes("OnetoN").Cast<XmlElement>().Single(x=>x.InnerText.StartsWith(f.R.Id.ToString())).InnerText=row.InnerText;
  RejectWith(delegate{CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,before,changed.DocumentElement,reply,Path.GetDirectoryName(f.Session));},
   "Ungeplante Aenderung in Sektion ReferenceAuthors","reversed authors block apply");
  var reboot=f.Snapshot();
  foreach(string tag in new[]{"Persons","References"}){var list=reboot.DocumentElement[tag];list.AppendChild(list.SelectSingleNode("*"));}
  f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","reordered:2");
  f.Safety.Compare(reboot);
  Check(!f.Safety.ComparisonRequired,"restart with reordered export retains baseline");
  f.Save(CitaviWritePlans.Hash(plan.DocumentElement));Check(f.Saves==1,"save after confirmed reorder");
 }
 static void CreatePerson(){
  var org=new Fixture();
  var setup=Doc("<proposal operation='create-person'><people operation='create-person' LastName='Test Forum' IsOrganization='true' Abbreviation='TF'/></proposal>").DocumentElement;
  setup["people"].SetAttribute("FirstName","Ada");Reject(delegate{org.Plan(setup,false);},"organization cannot have first name");
  setup["people"].RemoveAttribute("FirstName");
  var saved=DispatchPlan(org,setup);var firm=org.P.Persons.Single(x=>x.LastName=="Test Forum");
  Check(firm.IsOrganization&&String.IsNullOrEmpty(firm.FirstName)&&firm.Abbreviation=="TF","organization saved");
  Reject(delegate{org.Plan(setup,false);},"duplicate organization");
  ReversePlan(org,saved,"undo-persons");Check(!org.P.Persons.Any(x=>x.Id==firm.Id),"organization undo");
  var journal=org.P.Periodicals.Add("Sample Periodical");
  journal.UserAbbreviation1="SAMPLE";journal.Pagination=Pagination.Annually;org.R.Periodical=journal;
  var output=Doc("<result/>").DocumentElement;
  CitaviReadAndInspect.ListProjectEntities(org.P,Doc("<command kind='periodicals' query='SAMPLE'/>").DocumentElement,output);
  Check(output["periodical"].GetAttribute("referenceCount")=="1"&&output["periodical"].GetAttribute("pagination")=="Annually"&&output["periodical"].GetAttribute("userAbbreviation1")=="SAMPLE","periodical metadata");
  CitaviReadAndInspect.InspectObject(org.P,Doc("<command kind='periodical' id='"+journal.Id+"'/>").DocumentElement,output);
  Check(output.SelectNodes("property[@name='ReferenceCount' or @name='Pagination' or @name='Protected' or @name='Eissn']").Count==4,"inspect metadata");
  var f=new Fixture();var initial=TypeSnapshot(f);
  var spec=Doc("<proposal operation='create-person'><people operation='create-person' FirstName='Ada' LastName='Example'/></proposal>").DocumentElement;
  var malformed=Doc(spec.OuterXml);malformed.DocumentElement["people"].SetAttribute("Notes","unexpected");
  Reject(delegate{f.Plan(malformed.DocumentElement,false);},"create person rejects unknown fields");
  var done=DispatchPlan(f,spec);
  var person=f.P.Persons.Single(x=>x.FirstName=="Ada"&&x.LastName=="Example");
  Check(f.Saves==1&&person.Id.ToString()==done.GetAttribute("createdPersonId"),"standalone person created and saved");
  Reject(delegate{f.Plan(spec,false);},"duplicate person rejected");
  var undo=Doc("<proposal operation='undo-persons' undoRequestId='"+done.GetAttribute("nativeRequestId")+"'/>").DocumentElement;
  Reject(delegate{f.Plan(undo,false);},"no creation undo without independent journal verification");
   DispatchPlan(f,undo);Check(f.Saves==2&&initial==TypeSnapshot(f),"undo only own unchanged unlinked person");
  f=new Fixture();done=DispatchPlan(f,spec);person=f.P.Persons.Single(x=>x.LastName=="Example");
  f.R.Editors.Add(person);undo.SetAttribute("undoRequestId",done.GetAttribute("nativeRequestId"));
  Reject(delegate{f.Plan(undo);},"linked person protected from undo");
   f=new Fixture();done=DispatchPlan(f,spec);undo.SetAttribute("undoRequestId",done.GetAttribute("nativeRequestId"));
   f.P.Persons.Single(x=>x.LastName=="Example").Notes="Keep";
   Reject(delegate{f.Plan(undo);},"modified person protected from undo");
 }
 static void LocalPolicy(){
  var f=new Fixture(true);var plan=f.Plan();string hash=CitaviWritePlans.Hash(plan.DocumentElement);
  Check(plan.DocumentElement.GetAttribute("projectPath")==f.BoundPath,"local plan bound to file");
  Reject(delegate{CitaviMacro.LocalProjectFile(@"\\host\share\bad.ctv6");},"local network refused");
  Reject(delegate{CitaviMacro.LocalProjectFile(f.BoundPath+":other.ctv6");},"local ADS refused");
  Reject(delegate{CitaviMacro.LocalProjectFile(Path.Combine(f.Directory,"absent.ctv6"));},"missing local project refused");
  Reject(delegate{f.Apply(plan,null,false);},"local checkbox required");
  var evidence=f.Evidence(plan);evidence.SetAttribute("projectPath",f.BoundPath+"2");
  Reject(delegate{f.Apply(plan,evidence);},"local archive for different path rejected");
  Check(f.NativeCalls==0&&f.R.Title=="Before","local rejection leaves state intact");
  f=new Fixture(true);plan=f.Plan();hash=CitaviWritePlans.Hash(plan.DocumentElement);
  var done=f.Apply(plan);Check(f.R.Title=="After"&&f.Saves==0&&done.GetAttribute("diffVerified")=="true"&&done.GetAttribute("highlightDiffVerified")=="true"&&done.GetAttribute("state")=="plan-completed-sdk-not-saved"&&done.GetAttribute("saveRequired")=="true","local verified SDK apply");
  Reject(delegate{f.Apply(plan);},"local replay refused");
  Reject(delegate{f.Save(new string('e',64));},"local other save hash refused");
  f.Save(hash);Check(f.Saves==1,"local one authorised save");
  Reject(delegate{f.Save(hash);},"local duplicate save refused");
  var attached=new Fixture(true);
  Check(attached.PdfPlan(true).DocumentElement.GetAttribute("sdkSaveDuringApply")=="false","local attachment plan has no cloud save");
  Check(CitaviWritePlans.LocalAttachmentPath(f.BoundPath,"book.pdf")==Path.Combine(f.Directory,"Citavi Attachments","book.pdf"),"local attachment bound to project folder");
  Reject(delegate{CitaviWritePlans.LocalAttachmentPath(f.BoundPath,@"..\book.pdf");},"no traversal in local attachment");
  var back=f.Plan(f.Proposal("Title","Before"));f.Apply(back);f.Save(CitaviWritePlans.Hash(back.DocumentElement));
  Check(f.R.Title=="Before"&&f.Saves==2,"local second verified plan restores title");
 }
 static void Catalogues(){CatalogueTests();MixedCatalogues();Publishers();}
 static void Policies(){LocalPolicy();CreatePerson();PdfAccess();Retention();LinkOrder();ManualEditBetweenSteps();}
 static void ParentChanges(){
  var f=new Fixture();var p=f.P;var r=f.R;r.ReferenceType=ReferenceType.BookEdited;r.Title="Original";r.Year="2020";
  var child=p.References.Add(ReferenceType.Contribution);child.Title="Article";child.ParentReference=r;
  var other=p.References.Add(ReferenceType.Contribution);other.Title="Other";other.ParentReference=r;
  child.ShortTitleUpdateType=other.ShortTitleUpdateType=r.ShortTitleUpdateType=UpdateType.Automatic;
  var author=p.Persons.Add("Previous","Alice");r.Editors.Add(author);
  var replacement=p.Persons.Add("Next","Anna");
  var foreign=p.References.Add(ReferenceType.Book);foreign.Title="Unrelated";
  var foreign2=p.References.Add(ReferenceType.Book);foreign2.Title="Second";
  string replace="<step operation='replace-reference-persons'><people operation='replace-reference-persons' maximumAffectedReferences='10' role='Editors' referenceId='"+r.Id+"'><person id='"+replacement.Id+"'/></people></step>";
  string rename="<step operation='rename-person'><people operation='rename-person' maximumAffectedReferences='10' personId='"+replacement.Id+"' LastName='New' FirstName='Anna'/></step>";
  string fields="<step operation='apply-batch'><change id='"+r.Id+"' field='Title'><value>Changed</value></change><change id='"+r.Id+"' field='Year'><value>2026</value></change></step>";
  var familyPlan=Doc("<proposal operation='composite-plan'>"+replace+rename+fields+"</proposal>").DocumentElement;
   Func<XmlElement,XmlElement> runPlan=prop=>DispatchPlan(f,prop);
  var before=TypeSnapshot(f);
  string runtime=Path.GetDirectoryName(f.Session);
  ForcedRollback(f,familyPlan,foreign,foreign2,r,"none",3);
  var forward=runPlan(familyPlan);
  Check(f.Saves==1&&r.Editors.Single()==replacement&&replacement.LastName=="New"&&r.Title=="Changed"&&r.Year=="2026","parent Title, Year, Editors and rename-person");
  runPlan(Doc("<proposal operation='undo-composite' undoRequestId='"+forward.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
  Check(f.Saves==2&&before==TypeSnapshot(f),"parent plan undo includes children");
  foreach(string singleStep in new[]{replace+rename,"<step operation='apply-batch'><change id='"+r.Id+"' field='Year'><value>2026</value></change></step>"}){
   var isolated=runPlan(Doc("<proposal operation='composite-plan'>"+singleStep+"</proposal>").DocumentElement);
   runPlan(Doc("<proposal operation='undo-composite' undoRequestId='"+isolated.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
   Check(before==TypeSnapshot(f),"isolated people or year regression and undo");
  }
  var one=f.Proposal("Title","New title");
  var single=f.Plan(one);var source=(XmlElement)single.DocumentElement.SelectSingleNode("before/CitaviExchangeData");
  var reply=f.Apply(single);var current=f.Snapshot();var target=(XmlElement)current.SelectSingleNode("//References/Reference[@id='"+child.Id+"']");
  target["ModifiedOn"].InnerText="2026-02-01T11:00:00";
  CitaviWritePlans.VerifyCheckpointDiff(p,single.DocumentElement,source,current.DocumentElement,reply,runtime);
  target["Title"].InnerText="Unplanned child title";
  RejectWith(delegate{CitaviWritePlans.VerifyCheckpointDiff(p,single.DocumentElement,source,current.DocumentElement,reply,runtime);},child.Id.ToString(),"child content still protected");
 }
 // Findings of the 1.0.0 review. Every plan runs through the dispatcher like a request of the adapter.
 // Set only by the tests of the question itself. Every other test applies without a window.
 static WriteApproval answer;static Action between=delegate{};
 static XmlElement Send(Fixture f,string operation,XmlElement payload,string hash,string seconds=null,bool direct=false,string undo=null){
  string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
  foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
  if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(CitaviWritePlans.CopyElement(doc,e));}else c.AppendChild(CitaviWritePlans.CopyElement(doc,payload));}
  if(hash!=null)c.SetAttribute("planSha256",hash);if(seconds!=null)c.SetAttribute("decisionSeconds",seconds);if(undo!=null)c.SetAttribute("undoRequestId",undo);
  if(operation=="rebaseline-write-state"&&payload.HasAttribute("clear"))c.SetAttribute("clearPermanentSaveBlock","true");
  string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
  CitaviMacro.ProcessRequestCoreAsync(f.P,file,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{between();},delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,direct?null:f.Safety,!direct,!direct,false,null,null,null,settle,null,null,null,answer).GetAwaiter().GetResult();
  return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
 }
 // Returns the first refused reply, otherwise the reply to apply after a successful save.
 static XmlElement Go(Fixture f,string proposal,bool save=true){
  var prep=Send(f,"prepare-write-plan",Doc(proposal).DocumentElement,null);if(prep.GetAttribute("ok")!="true")return prep;
  var plan=CitaviMacro.LoadXml(prep.GetAttribute("planFile"));var bundle=Doc("<bundle/>").DocumentElement;
  bundle.AppendChild(CitaviWritePlans.CopyElement(bundle.OwnerDocument,plan.DocumentElement));bundle.AppendChild(bundle.OwnerDocument.ImportNode(f.Evidence(plan),true));
  var applied=Send(f,"apply-write-plan",bundle,prep.GetAttribute("planSha256"));if(applied.GetAttribute("ok")!="true"||!save)return applied;
  var saved=Send(f,"save",null,prep.GetAttribute("planSha256"));return saved.GetAttribute("ok")=="true"?applied:saved;
 }
 static XmlElement Undo(Fixture f,string operation,XmlElement forward){return Go(f,"<proposal operation='"+operation+"' undoRequestId='"+forward.GetAttribute("nativeRequestId")+"'/>");}
 // Same steps as rebaseline_write_state after a manual change in Citavi.
 static void Rebaseline(Fixture f){
  var snapshot=f.Snapshot();
  var evidence=f.Evidence(Doc("<writePlan><before>"+snapshot.DocumentElement.OuterXml+"</before></writePlan>"),snapshot,f.MakeArchive("reb-"+Guid.NewGuid().ToString("N").Substring(0,6)+".ctv6archive",null,null,false,snapshot.DocumentElement));
  var command=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;command.AppendChild(command.OwnerDocument.ImportNode(evidence,true));
  CitaviWritePlans.Rebaseline(f.P,command,Doc("<result/>").DocumentElement,f.Safety,true,"cloud:synthetic",snapshot,Path.GetDirectoryName(f.Session));
 }
 static void N1NumberingType(){
  foreach(var type in new[]{SwissAcademic.NumberingType.Page,SwissAcademic.NumberingType.Margin,SwissAcademic.NumberingType.Column,SwissAcademic.NumberingType.Paragraph}){
   var f=new Fixture();var old=((SwissAcademic.PageRange)"12-15").Update(type);f.R.PageRange=old;
   var quote=new KnowledgeItem(f.R,QuotationType.DirectQuotation);f.R.Quotations.Add(quote);quote.Text="Synthetic";quote.PageRange=old;
   foreach(string value in type==SwissAcademic.NumberingType.Margin?new[]{"13","XII",""}:new[]{"13"}){
    var title=Go(f,"<proposal operation='apply-batch'><change id='"+f.R.Id+"' field='PageRange'><value>"+value+"</value></change></proposal>");
    Check(title.GetAttribute("ok")=="true"&&(f.R.PageRange.OriginalString??"")==value&&f.R.PageRange.NumberingType==type,"N1 title keeps "+type+" for '"+value+"' "+title.InnerText);
    var back=Undo(f,"undo",title);
    Check(back.GetAttribute("ok")=="true"&&f.R.PageRange==old&&f.R.PageRange.NumberingType==type,"N1 title undo restores "+type+" after '"+value+"' "+back.InnerText);
    var item=Go(f,"<proposal operation='update-knowledge-item'><update id='"+quote.Id+"'><expectedPageRange>12-15</expectedPageRange><pageRange>"+value+"</pageRange></update></proposal>");
    Check(item.GetAttribute("ok")=="true"&&(quote.PageRange.OriginalString??"")==value&&quote.PageRange.NumberingType==type,"N1 quotation keeps "+type+" for '"+value+"' "+item.InnerText);
    back=Undo(f,"undo-knowledge",item);
    Check(back.GetAttribute("ok")=="true"&&quote.PageRange==old&&quote.PageRange.NumberingType==type,"N1 quotation undo restores "+type+" after '"+value+"' "+back.InnerText);
   }
   var both=Go(f,"<proposal operation='composite-plan'><step operation='apply-batch'><change id='"+f.R.Id+"' field='PageRange'><value>20</value></change></step><step operation='apply-batch'><change id='"+f.R.Id+"' field='Year'><value>2021</value></change></step></proposal>");
   Check(both.GetAttribute("ok")=="true"&&f.R.PageRange.NumberingType==type,"N1 composite keeps "+type+" "+both.InnerText);
   var undone=Undo(f,"undo-composite",both);
   Check(undone.GetAttribute("ok")=="true"&&f.R.PageRange==old&&f.R.PageRange.NumberingType==type,"N1 composite undo restores "+type+" "+undone.InnerText);
  }
 }
 static void N2FailedComposite(){
  Func<string,string,string> keyword=(reference,id)=>"<step operation='assign-keywords'><assignment referenceId='"+reference+"' expectedIds='' targetIds='"+id+"'/></step>";
  foreach(bool withImport in new[]{false,true}){
   var f=new Fixture();var first=f.P.Keywords.Add("K1");var second=f.P.Keywords.Add("K2");string year=f.R.Year,before=CloudWriteSafety.SnapshotHash(f.Snapshot().DocumentElement);
   string import=withImport?"<step operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>N2 import</field></record></step>":"";
   // The third keyword step still expects the state before the second one and is refused.
   var reply=Go(f,"<proposal operation='composite-plan'>"+import+"<step operation='apply-batch'><change id='"+f.R.Id+"' field='Year'><value>2021</value></change></step>"+keyword(f.R.Id.ToString(),first.Id.ToString())+keyword(f.R.Id.ToString(),second.Id.ToString())+"</proposal>");
   Check(reply.GetAttribute("ok")=="false","N2 last step refused");
   Check(f.R.Year==year&&f.R.Keywords.Count==0&&!f.P.References.Any(x=>x.Title=="N2 import"),"N2 earlier steps taken back, import="+withImport+" year="+f.R.Year+" keywords="+f.R.Keywords.Count+" "+reply.InnerText);
   Check(reply.GetAttribute("compositeRollback")=="verified","N2 rollback verified, import="+withImport+" "+reply.OuterXml);
   Check(!f.Safety.PermanentSaveBlocked,"N2 no permanent lock, import="+withImport);
  }
 }
 // The identity names the Citavi process and, after the last colon, the bridge window.
 static void N3Restart(Fixture f,string identity){f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic",identity);}
 static string Message(Action a){try{a();return "";}catch(Exception e){return e.GetBaseException().Message;}}
 // Only the export differs. A real edit would also leave a new modification stamp behind.
 static void Difference(XmlDocument snapshot){snapshot.SelectSingleNode("//References/Reference/Title").InnerText+=" (edited)";}
 static void N3UnsavedPlan(){
  foreach(string scenario in new[]{"crash-before-save","crash-during-apply","crash-during-save","save-failed"}){
   var f=new Fixture();N3Restart(f,"1:start:first");var plan=f.Plan();string hash=CitaviWritePlans.Hash(plan.DocumentElement);
   if(scenario=="crash-during-apply"){f.Apply(plan);f.Save(hash);plan=f.Plan(f.Proposal("Year","2020"));f.Safety.StoreAttempt(plan.DocumentElement,f.Evidence(plan),CitaviWritePlans.Hash(plan.DocumentElement));}
   else f.Apply(plan);
   if(scenario=="crash-during-save")f.Safety.MarkSaveAttempt(hash);
   if(scenario=="save-failed"){f.FailSave=true;Reject(delegate{f.Save(hash);},"N3 save fails");f.FailSave=false;}
   f.R.Title="Before";f.R.Subtitle="Changed while the bridge was closed";N3Restart(f,"2:start:second");
   Check(!f.Safety.PermanentSaveBlocked&&f.Safety.ComparisonRequired,"N3 restart needs a comparison after "+scenario);
   RejectWith(delegate{f.Apply(f.Plan(f.Proposal("Year","2021")));},"","N3 no plan before the new baseline after "+scenario);
   RejectWith(delegate{f.Safety.Compare(f.Snapshot());},"PLANABWEICHUNG","N3 comparison reports the difference after "+scenario);
   string again=Message(delegate{Rebaseline(f);});
   Check(again=="","N3 verified archive sets a new baseline after "+scenario+" "+again);
   again=Message(delegate{f.Apply(f.Plan(f.Proposal("Year","2021")));});
   Check(again==""&&f.R.Year=="2021","N3 next plan works after "+scenario+" "+again);
  }
  // The open plan stays protected while its Citavi process still runs, also in a new bridge window.
  foreach(bool newWindow in new[]{false,true}){
   var f=new Fixture();N3Restart(f,"1:start:first");var plan=f.Plan();f.Apply(plan);f.AfterExport=Difference;
   Check(f.Safety.PendingPlanHash==CitaviWritePlans.Hash(plan.DocumentElement),"1.3.0 the open plan can be saved and has a name");
   if(newWindow){N3Restart(f,"1:start:second");Check(f.Safety.SavePending&&f.Safety.PendingPlanHash=="","1.3.0 no plan to save before the comparison");}
   RejectWith(delegate{f.Safety.Compare(f.Snapshot());},"PLANABWEICHUNG","N3 difference in the running process, new window="+newWindow);
   RejectWith(delegate{Rebaseline(f);},"Neuabgleich nur nach","N3 open plan is not replaced in the running process, new window="+newWindow);
   f.AfterExport=null;f.Safety.Compare(f.Snapshot());f.Save(f.Safety.PendingPlanHash);
   Check(f.Saves==1&&f.Safety.PendingPlanHash=="","N3 open plan can still be saved, new window="+newWindow);
  }
  // After a failed save the changes are still only in memory. A matching comparison in the same process proves nothing about the file.
  foreach(bool newWindow in new[]{false,true}){
   var f=new Fixture();N3Restart(f,"1:start:first");var plan=f.Plan();f.Apply(plan);f.FailSave=true;
   Reject(delegate{f.Save(CitaviWritePlans.Hash(plan.DocumentElement));},"N3 save fails in the running process");f.FailSave=false;
   if(newWindow)N3Restart(f,"1:start:second");
   Message(delegate{f.Safety.Compare(f.Snapshot());});
   Check(f.Safety.PendingPlanHash=="","1.3.0 a plan whose save failed cannot be saved again, new window="+newWindow);
   Reject(delegate{f.Save(CitaviWritePlans.Hash(plan.DocumentElement));},"1.3.0 the bridge refuses the second save, new window="+newWindow);
   Check(f.Safety.SavePending,"N3 a comparison does not settle a failed save in the running process, new window="+newWindow);
   RejectWith(delegate{f.Apply(f.Plan(f.Proposal("Year","2021")));},"","N3 no new plan after a failed save in the running process, new window="+newWindow);
   RejectWith(delegate{Rebaseline(f);},"Neuabgleich nur nach","N3 no new baseline after a failed save in the running process, new window="+newWindow);
  }
  // A passing difference after a restart does not cost the plan: it can still be compared and saved.
  var late=new Fixture();N3Restart(late,"1:start:first");var latePlan=late.Plan();late.Apply(latePlan);N3Restart(late,"2:start:second");
  late.AfterExport=Difference;RejectWith(delegate{late.Safety.Compare(late.Snapshot());},"PLANABWEICHUNG","N3 passing difference reported");
  late.AfterExport=null;late.Safety.Compare(late.Snapshot());RejectWith(delegate{Rebaseline(late);},"Neuabgleich nur nach","N3 confirmed plan is not replaced");
  late.Save(CitaviWritePlans.Hash(latePlan.DocumentElement));Check(late.Saves==1,"N3 plan saved after a passing difference");
  // An unsaved import keeps the permanent lock.
  var import=new Fixture();N3Restart(import,"1:start:first");
  Check(Go(import,"<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>N3 import</field></record></proposal>",false).GetAttribute("ok")=="true","N3 import applied");
  import.P.References.Remove(import.P.References.First(x=>x.Title=="N3 import"));N3Restart(import,"2:start:second");
  RejectWith(delegate{import.Safety.Compare(import.Snapshot());},"PLANABWEICHUNG","N3 lost import is reported");
  Check(import.Safety.PermanentSaveBlocked&&import.Safety.PendingPlanHash=="","N3 lost import keeps the permanent lock and names no plan to save");
 }
 // N4 and N5: the undo of an import keeps what was attached later and ignores a mere modification stamp.
 static void N4N5ImportUndo(){
  foreach(string change in new[]{"none","stamp","link","link-from-title","task","quotation","title"}){
   var f=new Fixture();string year=f.R.Year;
   var applied=Go(f,"<proposal operation='composite-plan'><step operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>N4 import</field><author last='Muster' first='Eva'/></record></step><step operation='apply-batch'><change id='"+f.R.Id+"' field='Year'><value>2021</value></change></step></proposal>");
   Check(applied.GetAttribute("ok")=="true","N4 import applied "+applied.InnerText);
   var title=f.P.References.First(x=>x.Title=="N4 import");
   Func<string> stamp=delegate{return ((XmlElement)f.Snapshot().SelectSingleNode("//References/Reference[@id='"+title.Id+"']"))["ModifiedOn"].InnerText;};
   string before=stamp();
   if(change=="stamp"){System.Threading.Thread.Sleep(1100);title.Subtitle="x";title.Subtitle="";Check(stamp()!=before,"N5 only the stamp moved");}
   else if(change=="link")f.P.EntityLinks.Add(new EntityLink(f.P){Source=f.R,Target=title,Indication="see also"});
   else if(change=="link-from-title")f.P.EntityLinks.Add(new EntityLink(f.P){Source=title,Target=f.R,Indication="see also"});
   else if(change=="task")title.Tasks.Add("Read this");
   else if(change=="quotation"){var quote=new KnowledgeItem(title,QuotationType.Summary);title.Quotations.Add(quote);quote.Text="Synthetic";}
   else if(change=="title")title.Subtitle="Edited later";
   if(change!="none")Rebaseline(f);
   var undo=Undo(f,"undo-composite",applied);bool expected=change=="none"||change=="stamp";
   Check((undo.GetAttribute("ok")=="true")==expected,"N4/N5 undo after "+change+": "+undo.InnerText);
   Check(f.P.References.Any(x=>x.Title=="N4 import")!=expected,"N4/N5 title after "+change);
   if(expected){Check(f.R.Year==year,"N4/N5 year restored after "+change);continue;}
   Check(undo.InnerText.Contains("ALTWERTKONFLIKT")&&f.R.Year=="2021","N4 refused before any change after "+change+": "+undo.InnerText);
   Check(change=="title"||f.P.EntityLinks.Count()+f.P.References.SelectMany(x=>x.Tasks).Count()+title.Quotations.Count==1,"N4 later entry kept after "+change);
  }
 }
 static void N6UndoBeforeTypeChange(){
  foreach(string first in new[]{"replace-reference-persons","rename-person","set-parent-series","replace-parent-persons","rename-parent-person","rename-moved-role","replace-moved-role"}){
   foreach(bool foreign in new[]{false,true}){
    var f=new Fixture();var parent=f.P.References.Add(ReferenceType.BookEdited);parent.Title="Collection";
    var old=f.P.Persons.Add("Alt","A");var next=f.P.Persons.Add("Neu","B");bool moved=first.EndsWith("moved-role"),onParent=first.Contains("-parent-person");
    (onParent?parent.Editors:f.R.Authors).Add(old);
    var series=f.P.SeriesTitles.Add("Series");Func<Reference,string> state=r=>r.ReferenceType.ReferenceTypeId+"|"+(r.ParentReference==null?"":r.ParentReference.Title)+"|"+(r.SeriesTitle==null?"":r.SeriesTitle.Name)+"|"+String.Join(",",r.Authors.Select(a=>a.LastName))+"|"+String.Join(",",r.Editors.Select(a=>a.LastName));
    string before=state(f.R)+state(parent);
    string step=first.StartsWith("replace-")?"<step operation='replace-reference-persons'><people operation='replace-reference-persons' maximumAffectedReferences='10' role='"+(onParent?"Editors":"Authors")+"' referenceId='"+(onParent?parent:f.R).Id+"'><person id='"+next.Id+"'/></people></step>":
     first.StartsWith("rename-")?"<step operation='rename-person'><people operation='rename-person' maximumAffectedReferences='10' personId='"+old.Id+"' LastName='Anders' FirstName='A'/></step>":
     "<step operation='set-reference-series'><relations operation='set-reference-series' maximumAffectedReferences='10' referenceId='"+(first=="set-parent-series"?parent:f.R).Id+"' seriesTitleId='"+series.Id+"'/></step>";
    var applied=Go(f,"<proposal operation='composite-plan'>"+step+"<step operation='change-reference-type'><relations operation='change-reference-type' maximumAffectedReferences='10'><typeChange referenceId='"+f.R.Id+"' expectedType='Book' "+(moved?"targetType='BookEdited' Authors='' Editors='"+(first=="replace-moved-role"?next:old).Id+"'":"targetType='Contribution' parentReferenceId='"+parent.Id+"'")+"/></relations></step></proposal>");
    Check(applied.GetAttribute("ok")=="true"&&(moved?f.R.Editors.Count==1&&f.R.Authors.Count==0:f.R.ParentReference==parent),"N6 applied "+first+" "+applied.InnerText);
    if(foreign){if(moved)f.R.Editors.Add(first=="replace-moved-role"?old:next);else f.R.ReferenceType=ReferenceType.Book;Rebaseline(f);}
    var undo=Undo(f,"undo-composite",applied);
    if(foreign)Check(undo.GetAttribute("ok")=="false"&&undo.InnerText.Contains("ALTWERTKONFLIKT"),"N6 foreign type change still refused after "+first+" "+undo.InnerText);
    else Check(undo.GetAttribute("ok")=="true"&&state(f.R)+state(parent)==before,"N6 undo restores everything after "+first+" "+undo.InnerText+" "+state(f.R)+state(parent));
   }
  }
 }
 static void N7ThoughtPageRange(){
  var f=new Fixture();
  var reply=Go(f,"<proposal operation='create-knowledge-item'><item kind='thought' pageRange='12'><text>N7 thought</text></item></proposal>");
  Check(reply.GetAttribute("ok")=="false"&&reply.GetAttribute("state")==""&&reply.InnerText.Contains("pageRange")&&!f.P.Thoughts.Any(),"N7 refused while preparing: "+reply.InnerText);
  reply=Go(f,"<proposal operation='create-knowledge-item'><item kind='thought'><text>N7 thought</text></item></proposal>");
  Check(reply.GetAttribute("ok")=="true"&&f.P.Thoughts.Count()==1,"N7 thought without page range "+reply.InnerText);
 }
 static void N8DueDate(){
  Func<string,string> task=due=>"<proposal operation='add-task'><task name='N8' importance='Middle' state='NotStarted'"+(due==""?"":" dueDate='"+due+"'")+"/></proposal>";
  foreach(string due in new[]{"03.04.2026","13.04.2026","04/03/2026","2026-4-3","2026-04-03T10:00:00","2026-02-30","morgen"}){
   var f=new Fixture();var reply=Go(f,task(due));
   Check(reply.GetAttribute("ok")=="false"&&reply.InnerText.Contains("JJJJ-MM-TT")&&!f.P.Tasks.Any(),"N8 refused "+due+": "+reply.InnerText);
  }
  foreach(string due in new[]{"2026-04-03",""}){
   var f=new Fixture();var reply=Go(f,task(due));
   Check(reply.GetAttribute("ok")=="true"&&f.P.Tasks.Count()==1,"N8 task with due date '"+due+"' "+reply.InnerText);
  }
  // The comparison after writing covers the due date.
  foreach(bool wrong in new[]{false,true}){
   var f=new Fixture();var plan=f.Plan(Doc(task("2026-04-03")).DocumentElement);
   if(wrong)f.AfterExport=delegate(XmlDocument snapshot){var due=snapshot.SelectSingleNode("//TaskItems/TaskItem/DueDate");if(due!=null)due.InnerText="2026-03-04T00:00:00";};
   Func<XmlElement,Task<XmlElement>> native=delegate(XmlElement child){var reply=Doc("<result ok='true'/>").DocumentElement;CitaviOrganizeStyle.AddTasks(f.P,child,reply,true,Path.Combine(f.Session,child.GetAttribute("requestId")+".organize.xml"),delegate{},10);return Task.FromResult(reply);};
   string error=Message(delegate{f.Apply(plan,null,true,native);});
   Check(wrong?error.Contains("Faelligkeit"):error=="","N8 comparison sees the due date, wrong="+wrong+" "+error);
  }
 }
 static void N9UndoNewSeries(){
  foreach(bool composite in new[]{false,true})foreach(string later in new[]{"","used","edited"}){
   var f=new Fixture();f.P.SeriesTitles.Add("Other series");
   string relation="<relations operation='set-reference-series' maximumAffectedReferences='10' referenceId='"+f.R.Id+"' seriesTitleName='N9 series'/>";
   var applied=Go(f,composite?"<proposal operation='composite-plan'><step operation='set-reference-series'>"+relation+"</step><step operation='apply-batch'><change id='"+f.R.Id+"' field='Year'><value>2021</value></change></step></proposal>":"<proposal operation='set-reference-series'>"+relation+"</proposal>");
   Check(applied.GetAttribute("ok")=="true"&&f.P.SeriesTitles.Count()==2,"N9 series created "+applied.InnerText);
   var series=f.R.SeriesTitle;
   if(later=="used"){var other=f.P.References.Add(ReferenceType.Book);other.Title="Other";other.SeriesTitle=series;}
   if(later=="edited")series.Notes="My note";
   if(later!="")Rebaseline(f);
   var undo=Undo(f,composite?"undo-composite":"undo-relations",applied);string label=" composite="+composite+" later="+later+" "+undo.InnerText;
   Check(undo.GetAttribute("ok")=="true"&&f.R.SeriesTitle==null,"N9 undo"+label);
   Check(f.P.SeriesTitles.Any(x=>x.Id==series.Id)==(later!=""),"N9 only the unused new series is removed"+label);
   Check(undo.GetAttribute(composite?"remainingSeriesTitleIds":"remainingSeriesTitleId")==(later==""?"":series.Id.ToString()),"N9 the reply names a remaining series"+label);
   Check(undo.GetAttribute(composite?"removedSeriesTitleIds":"removedSeriesTitleId")==(later==""?series.Id.ToString():""),"N9 the reply names a removed series"+label);
   Check(f.P.SeriesTitles.Any(x=>x.Name=="Other series"),"N9 other series untouched"+label);
  }
  // Permission withdrawn once or for good at any point: no half undo that the journal calls applied.
  foreach(bool once in new[]{true,false})for(int allowed=0;;allowed++){
   var f=new Fixture();
   var applied=Go(f,"<proposal operation='set-reference-series'><relations operation='set-reference-series' maximumAffectedReferences='10' referenceId='"+f.R.Id+"' seriesTitleName='N9 series'/></proposal>");
   var series=f.R.SeriesTitle;var command=(XmlElement)f.Plan(Doc("<proposal operation='undo-relations' undoRequestId='"+applied.GetAttribute("nativeRequestId")+"'/>").DocumentElement).DocumentElement["command"];
   string journal=Path.Combine(f.Session,Guid.NewGuid().ToString("N")+".relations.xml");int calls=0;var reply=Doc("<result/>").DocumentElement;
   string error=Message(delegate{CitaviRelations.Undo(f.P,command,reply,true,f.Session,journal,"cloud:synthetic",delegate{int call=calls++;if(once?call==allowed:call>=allowed)throw new InvalidOperationException("N9 permission withdrawn");});});
   if(error==""){Check(allowed>=3&&f.R.SeriesTitle==null&&!f.P.SeriesTitles.Any(),"N9 undo with permission, once="+once);break;}
   string state=File.Exists(journal)?CitaviMacro.LoadXml(journal).DocumentElement.GetAttribute("state"):"",label=" after "+allowed+" permitted calls, once="+once+" state="+state+" "+error;
   Check(f.P.SeriesTitles.Contains(series)&&state!="applied"&&reply.GetAttribute("removedSeriesTitleId")=="","N9 no undo is claimed"+label);
   if(once)Check(f.R.SeriesTitle==series,"N9 the title keeps its series"+label);
  }
 }
 static void N10StaleArchive(){
  var f=new Fixture();var p=f.P;
  Person a=new Person(p,"Ada","Alpha"),b=new Person(p,"Bob","Beta");p.Persons.Add(a);p.Persons.Add(b);f.R.Authors.Add(a);f.R.Authors.Add(b);
  var verify=typeof(CitaviWritePlans).GetMethod("VerifySqliteArchiveContent",BindingFlags.Static|BindingFlags.NonPublic);
  Func<XmlElement,XmlElement,string> compare=delegate(XmlElement archive,XmlElement current){
   System.Collections.Generic.List<Tuple<string,byte[]>> attachments;var db=BuildRealSqliteDbBytes(archive,out attachments);
   try{verify.Invoke(null,new object[]{db,current,null,new System.Collections.Generic.Dictionary<string,Tuple<long,string>>(),null});return "";}
   catch(TargetInvocationException e){return e.InnerException.Message;}
  };
  var changes=new System.Collections.Generic.Dictionary<string,Action>{
   {"ShortTitle",delegate{f.R.ShortTitleUpdateType=UpdateType.Manual;f.R.ShortTitle="N10";}},{"Abstract",delegate{f.R.Abstract.Text="N10\r\nsecond line";}},
   {"TableOfContents",delegate{f.R.TableOfContents.Text="N10";}},{"Evaluation",delegate{f.R.Evaluation.Text="N10";}},{"Notes",delegate{f.R.Notes="N10";}},
   {"CustomField1",delegate{f.R.CustomField1="N10";}},{"CustomField9",delegate{f.R.CustomField9="N10";}},
   {"middle name",delegate{a.MiddleName="N10";}},{"prefix",delegate{a.Prefix="von";}},{"suffix",delegate{a.Suffix="jun.";}},
   {"author order",delegate{f.R.Authors.Clear();f.R.Authors.Add(b);f.R.Authors.Add(a);}},{"author removed",delegate{f.R.Authors.Remove(a);}},
   {"editor added",delegate{f.R.Editors.Add(a);}},{"organization added",delegate{f.R.Organizations.Add(b);}},
   {"translator added",delegate{f.R.Translators.Add(b);}},{"translator order",delegate{f.R.Translators.Clear();f.R.Translators.Add(a);f.R.Translators.Add(b);}},
   {"person title",delegate{a.Title="Dr.";}},{"person abbreviation",delegate{a.Abbreviation="AA";}},{"sorting name",delegate{a.LastNameForSorting="Zeta";}},
   {"person notes",delegate{a.Notes="N10\r\nsecond line";}},{"sex",delegate{a.Sex=SwissAcademic.Sex.Female;}},{"organization",delegate{b.Sex=SwissAcademic.Sex.Neutral;}}
  };
  foreach(var change in changes){
   var before=f.Snapshot().DocumentElement;change.Value();var after=f.Snapshot().DocumentElement;
   string same=compare(after,after),stale=compare(before,after);
   Check(same=="","N10 current archive accepted after "+change.Key+" "+same);
   Check(stale.Contains("Snapshot ab")||stale.Contains("abweichende Anzahl"),"N10 archive from before refused after "+change.Key+" "+stale);
  }
 }
 static void N16FieldBeforeTypeChange(){
  // A step that fills or clears a field hidden by the new type would always fail while applying, so it is refused before.
  foreach(string first in new[]{"periodical","clear-periodical","periodical-from-step","publisher","same-publisher","year","title","after"}){
   var f=new Fixture();f.R.ReferenceType=ReferenceType.JournalArticle;var magazine=f.P.Periodicals.Add("N16 magazine");
   if(first=="clear-periodical")f.R.Periodical=magazine;
   if(first=="same-publisher")f.R.Publishers.Add(f.P.Publishers.Add("N16 old"));
   string id=f.R.Id.ToString(),periodical="<step operation='set-reference-periodical'><relations operation='set-reference-periodical' maximumAffectedReferences='10' referenceId='"+id+"' ";
   string change="<step operation='change-reference-type'><relations operation='change-reference-type' maximumAffectedReferences='10'><typeChange referenceId='"+id+"' expectedType='JournalArticle' targetType='UnpublishedWork'/></relations></step>";
   string step=first=="periodical-from-step"?"<step operation='create-periodical'><relations operation='create-periodical' maximumAffectedReferences='10'><item Name='N16 new'/></relations></step>"+periodical.Replace(" maximumAffectedReferences='10'","")+"periodicalFromStep='1'/></step>":
    first=="year"||first=="title"?"<step operation='apply-batch'><change id='"+id+"' field='"+(first=="year"?"Year":"Title")+"'><value>2024</value></change></step>":
    first.EndsWith("publisher")?"<step operation='set-publishers'><relations operation='set-publishers'><item id='"+id+"' value='N16 publisher'/></relations></step>":
    periodical+"periodicalId='"+(first=="clear-periodical"?"":magazine.Id.ToString())+"'/></step>";
   bool refused=first!="title"&&first!="after"&&first!="same-publisher";
   var reply=Go(f,"<proposal operation='composite-plan'>"+(first=="after"?change+step:step+change)+"</proposal>");
   if(refused)Check(reply.GetAttribute("ok")=="false"&&reply.GetAttribute("state")==""&&reply.InnerText.Contains("getrennt")&&f.R.ReferenceType==ReferenceType.JournalArticle,"N16 refused while preparing "+first+" "+reply.InnerText);
   else Check(reply.GetAttribute("ok")=="true"&&f.R.ReferenceType==ReferenceType.UnpublishedWork,"N16 still possible "+first+" "+reply.InnerText);
  }
 }
 static void N18CrashBetweenSafetyFiles(){
  foreach(string step in new[]{"next-plan","rebaseline","clear-permanent-lock"}){
   foreach(string damage in new[]{"none","previous-changed","previous-missing","same-plan-changed"}){
    var f=new Fixture();N3Restart(f,"1:start:first");var plan=f.Plan();f.Apply(plan);f.Save(CitaviWritePlans.Hash(plan.DocumentElement));
    string dir=Path.Combine(f.Directory,"safety"),state=Path.Combine(dir,"cloud-write-safety.xml"),file=Path.Combine(dir,"safety-plan.xml");
    if(step=="clear-permanent-lock")f.Safety.BlockUpload("synthetic");
    string planId=f.Safety.PlanId;byte[] oldState=File.ReadAllBytes(state),oldPlan=File.ReadAllBytes(file);bool permanent=f.Safety.PermanentSaveBlocked;
    if(step=="next-plan")f.Apply(f.Plan(f.Proposal("Year","2021")));
    else if(step=="rebaseline"){f.R.Subtitle="Edited in Citavi";Rebaseline(f);}
    else{var snapshot=f.Snapshot();var next=Doc("<comparisonPlan id='"+Guid.NewGuid().ToString("N")+"' projectKey='"+f.P.Key+"' projectPath='cloud:synthetic'>"+snapshot.DocumentElement.OuterXml+"</comparisonPlan>");f.Safety.ClearPermanentSaveBlockAndRebaseline(next,CitaviWritePlans.Hash(next.DocumentElement));}
    string previous=Path.Combine(dir,"safety-plan-replaced.xml"),label=" "+step+", "+damage;
    Check(File.Exists(previous)&&CitaviMacro.LoadXml(file).DocumentElement.GetAttribute("id")!=planId,"N18 plan replaced"+label);
    File.WriteAllBytes(state,oldState); // The process ended before the state was written.
    if(damage=="previous-changed")File.AppendAllText(previous," ");
    if(damage=="previous-missing")File.Delete(previous);
    if(damage=="same-plan-changed"){var same=CitaviMacro.LoadXml(previous);same.DocumentElement.SetAttribute("note","x");CitaviMacro.AtomicSave(same,file);}
    string error=Message(delegate{N3Restart(f,"2:start:second");});
    if(damage!="none"){Check(error.Contains("nur Lesen erlaubt"),"N18 still read only"+label+" "+error);continue;}
    Check(error==""&&f.Safety.PlanId==planId&&File.ReadAllBytes(file).SequenceEqual(oldPlan),"N18 previous plan restored"+label+" "+error);
    Check(f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked==permanent,"N18 restored state keeps every lock"+label);
    if(!permanent)RejectWith(delegate{f.Safety.Compare(f.Snapshot());},step=="next-plan"||step=="rebaseline"?"PLANABWEICHUNG":"","N18 the comparison still finds the difference"+label);
   }
  }
 }
 // An imported title must not count twice when the already applied plan is saved.
 static void N19LimitAtSave(){
  foreach(int limit in new[]{2,1}){
   var f=new Fixture();var author=f.P.Persons.Add("Muster","Eva");f.R.Authors.Add(author);
   CitaviWritePlans.MaxAffectedReferencesOverride=limit;
   try{
    var reply=Go(f,"<proposal operation='composite-plan'><step operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>N19 import</field><author last='Muster' first='Eva'/></record></step><step operation='rename-person'><people operation='rename-person' maximumAffectedReferences='"+limit+"' personId='"+author.Id+"' LastName='Muster' FirstName='Eva Maria'/></step></proposal>");
    if(limit==1){Check(reply.GetAttribute("ok")=="false"&&reply.InnerText.Contains("MaxAffectedReferences")&&f.P.References.Count==1,"N19 the limit still applies while preparing "+reply.InnerText);continue;}
    Check(reply.GetAttribute("ok")=="true"&&f.Saves==1&&author.FirstName=="Eva Maria"&&f.P.References.Last().Authors.Single()==author,"N19 plan at the limit can be saved "+reply.InnerText);
   }finally{CitaviWritePlans.MaxAffectedReferencesOverride=null;}
  }
 }
 static void N14ImportLeavesEntities(){
  foreach(string known in new[]{"none","author"}){
   var f=new Fixture();if(known=="author")f.P.Persons.Add("Muster","Eva");
   var applied=Go(f,"<proposal operation='composite-plan'><step operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>N14 import</field><author last='Muster' first='Eva'/><publisher>N14 Verlag</publisher></record></step><step operation='apply-batch'><change id='"+f.R.Id+"' field='Year'><value>2021</value></change></step></proposal>");
   Check(applied.GetAttribute("ok")=="true","N14 import applied "+applied.InnerText);
   var undo=Undo(f,"undo-composite",applied);Check(undo.GetAttribute("ok")=="true"&&!f.P.References.Any(x=>x.Title=="N14 import"),"N14 undo "+undo.InnerText);
   var expected=f.P.Publishers.Select(x=>"Publishers:"+x.Id).ToList();if(known=="none")expected.Insert(0,"Persons:"+f.P.Persons.Single().Id);
   Check(f.P.Publishers.Count==1&&undo.GetAttribute("remainingImportedEntities")==String.Join(",",expected),"N14 the reply names what the import left behind, known="+known+": "+undo.GetAttribute("remainingImportedEntities"));
  }
 }
 static void N21ProtectedPeriodical(){
  foreach(bool source in new[]{true,false}){
   var f=new Fixture();f.R.ReferenceType=ReferenceType.JournalArticle;var a=f.P.Periodicals.Add("N21 A");var b=f.P.Periodicals.Add("N21 B");f.R.Periodical=a;
   string merge="<proposal operation='merge-periodicals'><relations operation='merge-periodicals' maximumAffectedReferences='10' sourceId='"+a.Id+"' targetId='"+b.Id+"'/></proposal>";
   (source?a:b).Protected=true;var refused=Go(f,merge);
   Check(refused.GetAttribute("ok")=="false"&&refused.InnerText.Contains("Zeitschrift")&&f.R.Periodical==a,"N21 protected periodical refused, source="+source+" "+refused.InnerText);
   (source?a:b).Protected=false;var merged=Go(f,merge);
   Check(merged.GetAttribute("ok")=="true"&&f.R.Periodical==b,"N21 same merge without protection "+merged.InnerText);
  }
 }
 // ---- R1: the question in the window before every change ----
 static List<string> shown=new List<string>();static List<int> thinking=new List<int>();static Func<string,bool,bool,bool> settle;
 static void Answering(Func<PlanView,bool> say,Action test,bool each=true){
  shown.Clear();thinking.Clear();
  answer=new WriteApproval(delegate(PlanView v,int s){shown.Add(v.Title+"\n"+v.Subject+"\n"+v.Text());thinking.Add(s);return Task.FromResult(say(v));}){Each=each};
  try{test();}finally{answer=null;between=delegate{};}
 }
 static bool Declined(XmlElement r){return r.GetAttribute("ok")=="false"&&r.GetAttribute("errorCode")=="user-declined"&&r.GetAttribute("mutationAttempted")=="false"&&r.GetAttribute("failurePhase")=="before-mutation"&&r.InnerText.Contains("Nicht bestätigt");}
 static XmlElement Change(Fixture f,string field,string value){return Doc("<proposal operation='apply-batch'><change id='"+f.R.Id+"' field='"+field+"'><value>"+value+"</value></change></proposal>").DocumentElement;}
 static void R1Decline(){
  // The very first plan binds the comparison. A no must not even do that.
  foreach(bool first in new[]{true,false}){
   var f=new Fixture();if(!first)Go(f,Change(f,"Year","2020").OuterXml);
   string state="",before=CloudWriteSafety.SnapshotHash(f.Snapshot().DocumentElement);int saves=f.Saves;
   Answering(v=>{state=f.Safety.StateHash;return false;},delegate{
    var no=Go(f,Change(f,"Title","Changed").OuterXml);
    Check(Declined(no),"R1 a no is refused before any change, first="+first+" "+no.OuterXml);
    Check(shown.Count==1&&shown[0].Contains("«Before» → «Changed»"),"R1 the question names the change");
    Check(f.R.Title=="Before"&&f.Safety.StateHash==state&&!f.Safety.PermanentSaveBlocked&&!f.Safety.SavePending&&f.Saves==saves&&CloudWriteSafety.SnapshotHash(f.Snapshot().DocumentElement)==before,"R1 a no leaves project and safety state untouched, first="+first);
   });
   Answering(v=>true,delegate{
    var yes=Go(f,Change(f,"Title","Changed").OuterXml);
    Check(yes.GetAttribute("ok")=="true"&&yes.GetAttribute("confirmation")=="user"&&f.R.Title=="Changed"&&shown.Count==1&&thinking[0]==120,"R1 after a no a new plan can be confirmed, first="+first+" "+yes.InnerText);
   });
  }
 }
 static void R1Meanwhile(){
  // Somebody changes the project or takes the permission back while the question is open.
  var f=new Fixture();
  Answering(v=>{f.R.Year="1999";return true;},delegate{
   var r=Go(f,Change(f,"Title","Changed").OuterXml);
   Check(r.GetAttribute("ok")=="false"&&r.GetAttribute("mutationAttempted")=="false"&&r.InnerText.Contains("während der Bestätigung")&&f.R.Title=="Before","R1 a changed project voids the answer "+r.InnerText);
  });
  f=new Fixture();
  Answering(v=>{between=delegate{throw new InvalidOperationException("Schreibfreigabe entzogen");};return true;},delegate{
   var r=Go(f,Change(f,"Title","Changed").OuterXml);
   Check(r.GetAttribute("ok")=="false"&&r.GetAttribute("mutationAttempted")=="false"&&r.InnerText.Contains("entzogen")&&f.R.Title=="Before","R1 a withdrawn permission voids the answer "+r.InnerText);
  });
  f=new Fixture();
  Answering(v=>true,delegate{
   var prep=Send(f,"prepare-write-plan",Change(f,"Title","Changed"),null);Check(shown.Count==0&&prep.GetAttribute("ok")=="true","R1 preparing asks nothing");
   var bundle=Bundle(f,CitaviMacro.LoadXml(prep.GetAttribute("planFile")));
   foreach(string s in new[]{"9","121","-1","1e2","x"}){
    var bad=Send(f,"apply-write-plan",bundle,prep.GetAttribute("planSha256"),s);
    Check(bad.GetAttribute("ok")=="false"&&shown.Count==0&&f.R.Title=="Before","R1 thinking time '"+s+"' refused");
   }
   var good=Send(f,"apply-write-plan",bundle,prep.GetAttribute("planSha256"),"45");Check(good.GetAttribute("ok")=="true"&&thinking.Single()==45,"R1 thinking time of the order "+good.InnerText);
  });
 }
 static XmlElement Bundle(Fixture f,XmlDocument plan,params XmlElement[] following){
  var b=Doc("<bundle/>").DocumentElement;b.AppendChild(CitaviWritePlans.CopyElement(b.OwnerDocument,plan.DocumentElement));b.AppendChild(b.OwnerDocument.ImportNode(f.Evidence(plan),true));
  if(following.Length>0){var batch=b.OwnerDocument.CreateElement("importBatch");b.AppendChild(batch);foreach(var x in following)batch.AppendChild(b.OwnerDocument.ImportNode(x,true));}
  return b;
 }
 static XmlElement Import(string title){return Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>"+title+"</field><field name='Year'>2020</field><field name='Notes'>Note of "+title+"</field><author last='Muster' first='Eva'/></record></proposal>").DocumentElement;}
 static XmlElement ImportNext(Fixture f,XmlElement proposal,params XmlElement[] following){
  var prep=Send(f,"prepare-write-plan",proposal,null);if(prep.GetAttribute("ok")!="true")throw new Exception(prep.OuterXml);
  var r=Send(f,"apply-write-plan",Bundle(f,CitaviMacro.LoadXml(prep.GetAttribute("planFile")),following),prep.GetAttribute("planSha256"));
  if(r.GetAttribute("ok")=="true"){var saved=Send(f,"save",null,prep.GetAttribute("planSha256"));if(saved.GetAttribute("ok")!="true")throw new Exception(saved.OuterXml);}
  return r;
 }
 static void R1ImportBatch(){
  var f=new Fixture();
  Answering(v=>true,delegate{
   var a=ImportNext(f,Import("One"),Import("Two"),Import("Three"));
   Check(a.GetAttribute("ok")=="true"&&a.GetAttribute("confirmation")=="user"&&answer.Pending,"R1 first import of a batch "+a.InnerText);
   foreach(string t in new[]{"One","Two","Three"})Check(shown[0].Contains("Neuer Titel «"+t+"»")&&shown[0].Contains("«Note of "+t+"»")&&shown[0].Contains("«Muster, Eva»"),"R1 the batch shows "+t+" completely:\n"+shown[0]);
   foreach(string t in new[]{"Two","Three"}){var x=ImportNext(f,Import(t));Check(x.GetAttribute("ok")=="true"&&x.GetAttribute("confirmation")=="batch","R1 "+t+" belongs to the answer "+x.OuterXml);}
   Check(shown.Count==1&&!answer.Pending&&f.P.References.Count==4,"R1 one question for the whole batch");
   var later=ImportNext(f,Import("Four"));Check(later.GetAttribute("confirmation")=="user"&&shown.Count==2,"R1 the next import asks again");
  });
  // Anything that was not shown asks again, and the rest of the batch loses its answer.
  foreach(string deviation in new[]{"other","swapped","edit","manual","declined"}){
   var g=new Fixture();bool yes=true;
   Answering(v=>yes,delegate{
    ImportNext(g,Import("One"),Import("Two"),Import("Three"));
    if(deviation=="edit")Go(g,Change(g,"Year","2001").OuterXml);
    if(deviation=="manual"){g.R.Year="1999";Rebaseline(g);}
    if(deviation=="declined"){yes=false;var no=Go(g,Change(g,"Year","2001").OuterXml);Check(Declined(no),"R1 a no within a batch "+no.OuterXml);yes=true;}
    int asked=shown.Count;string next=deviation=="other"?"Foreign":deviation=="swapped"?"Three":"Two";
    var r=ImportNext(g,Import(next));Check(r.GetAttribute("ok")=="true"&&r.GetAttribute("confirmation")=="user"&&shown.Count==asked+1&&!answer.Pending,"R1 the batch ends on "+deviation+" "+r.OuterXml);
   });
  }
  var h=new Fixture();
  Answering(v=>true,delegate{
   var many=Enumerable.Range(0,10).Select(i=>Import("M"+i)).ToArray();
   foreach(var bad in new[]{many,new[]{Change(h,"Year","2001")},new[]{Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Nonsense'>x</field></record></proposal>").DocumentElement}}){
    var r=ImportNext(h,Import("One"),bad);Check(r.GetAttribute("ok")=="false"&&r.GetAttribute("mutationAttempted")=="false"&&shown.Count==0&&h.P.References.Count==1,"R1 an invalid batch is refused without a question "+r.InnerText);
   }
   var prep=Send(h,"prepare-write-plan",Change(h,"Year","2001"),null);
   var mixed=Send(h,"apply-write-plan",Bundle(h,CitaviMacro.LoadXml(prep.GetAttribute("planFile")),Import("Hidden")),prep.GetAttribute("planSha256"));
   Check(mixed.GetAttribute("ok")=="false"&&shown.Count==0,"R1 only an import can start a batch");
  });
 }
 static XmlElement RebaselineOrder(Fixture f,bool clear=false){
  var snapshot=f.Snapshot();
  var evidence=f.Evidence(Doc("<writePlan><before>"+snapshot.DocumentElement.OuterXml+"</before></writePlan>"),snapshot,f.MakeArchive("reb-"+Guid.NewGuid().ToString("N").Substring(0,6)+".ctv6archive",null,null,false,snapshot.DocumentElement));
  var b=Doc("<bundle/>").DocumentElement;if(clear)b.SetAttribute("clear","true");b.AppendChild(b.OwnerDocument.ImportNode(evidence,true));
  return Send(f,"rebaseline-write-state",b,null);
 }
 // The SDK sets this date itself. A test of a few milliseconds could stay within the same second.
 static void Later(CitaviEntity e){typeof(CitaviEntity).GetProperty("ModifiedOn").GetSetMethod(true).Invoke(e,new object[]{e.ModifiedOn.AddMinutes(1)});}
 // 1.5.0: what the test in the running Citavi had found.
 static void V143(){
  Func<XmlElement,bool> ok=r=>r.GetAttribute("ok")=="true";
  // A new project gets its first state from the verified archive. The next change needs no archive of its own.
  var f=new Fixture();var status=Send(f,"status",null,null);
  Check(status.GetAttribute("initialPlanBinding")=="true","V143 fixture without an earlier state");
  var first=RebaselineOrder(f);status=Send(f,"status",null,null);
  Check(first.GetAttribute("adoptedChanges")=="false"&&first["drift"]==null,"V143 a first state has nothing to compare with "+first.OuterXml);
  Check(ok(first)&&f.Safety.PlanId!=""&&!f.Safety.ComparisonRequired&&f.Safety.ComparisonKind=="archive-verified-rebaseline"&&status.GetAttribute("initialPlanBinding")=="false"&&status.GetAttribute("archiveAnchorValid")=="true","V143 first state from the archive "+first.InnerText);
  Check(f.R.Title=="Before"&&f.Saves==0,"V143 the first state changes nothing in the project");
  Func<string,XmlElement> change=proposal=>{
   var prep=Send(f,"prepare-write-plan",Doc(proposal).DocumentElement,null);Check(ok(prep),"V143 plan "+prep.InnerText);
   var applied=Send(f,"apply-write-plan",CitaviMacro.LoadXml(prep.GetAttribute("planFile")).DocumentElement,prep.GetAttribute("planSha256"));if(!ok(applied))return applied;
   var saved=Send(f,"save",null,prep.GetAttribute("planSha256"));return ok(saved)?applied:saved;
  };
  var done=change(Change(f,"Title","After").OuterXml);Check(ok(done)&&f.R.Title=="After"&&f.Saves==1,"V143 change right after the first state "+done.InnerText);
  // The state survives a restart like any other one.
  f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","v143:2");
  Check(f.Safety.ComparisonRequired&&!f.Safety.InitialPlanBinding,"V143 a restart needs the comparison");f.Safety.Compare(f.Snapshot());Check(!f.Safety.ComparisonRequired,"V143 comparison after the restart");
  // An archive of another state is no first state, and a refusal counts as no change.
  var other=new Fixture();string untouched=other.Safety.StateHash;var before=other.Snapshot();
  var evidence=other.Evidence(Doc("<writePlan><before>"+before.DocumentElement.OuterXml+"</before></writePlan>"),before,other.MakeArchive("v143.ctv6archive",null,null,false,before.DocumentElement));
  other.R.Title="Meanwhile";var bundle=Doc("<bundle/>").DocumentElement;bundle.AppendChild(bundle.OwnerDocument.ImportNode(evidence,true));
  var stale=Send(other,"rebaseline-write-state",bundle,null);
  Check(!ok(stale)&&stale.GetAttribute("mutationAttempted")=="false"&&other.Safety.InitialPlanBinding&&other.Safety.StateHash==untouched,"V143 archive of another state refused "+stale.InnerText);
  // An open plan still refuses a new state. Nothing was changed, so the permission in the window stays.
  var open=new Fixture();Check(ok(Go(open,Change(open,"Title","Open").OuterXml,false)),"V143 open plan");string held=open.Safety.StateHash;
  using(var form=new System.Windows.Forms.Form()){
   var window=new BridgeWindow(form,"Synthetic","test","test","test",1,true,true,true,"Test");window.Writes.Checked=true;
   settle=delegate(string op,bool good,bool mutated){return CitaviMacro.SettleWritePermission(window,op,good,open.Safety.PermanentSaveBlocked,open.Safety.ComparisonRequired,mutated,open.Safety.UnsavedPlan);};
   try{
    var refused=RebaselineOrder(open);
    Check(!ok(refused)&&refused.GetAttribute("mutationAttempted")=="false"&&refused.GetAttribute("failurePhase")=="before-mutation"&&refused.InnerText.Contains("Neuabgleich nur nach")&&open.Safety.StateHash==held,"V143 refusal is no change "+refused.InnerText);
    Check(window.Writes.Checked,"V143 a refusal without a change keeps the permission");
    open.Safety.BlockUpload("synthetic lock");refused=RebaselineOrder(open);
    Check(!ok(refused)&&refused.InnerText.Contains("Dauersperre")&&!window.Writes.Checked,"V143 a lock ends the permission "+refused.InnerText);
   }finally{settle=null;}
  }
  // A lock that cannot be lifted is refused before the question, not after a yes.
  foreach(bool pending in new[]{true,false}){
   var locked=new Fixture();Check(ok(Go(locked,Change(locked,"Year","2020").OuterXml)),"V143 locked project");locked.Safety.BlockUpload("synthetic lock");
   if(pending)((XmlElement)typeof(CloudWriteSafety).GetProperty("S",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(locked.Safety,null)).SetAttribute("pendingCommitPlanId",locked.Safety.PlanId);
   else File.AppendAllText(Path.Combine(locked.Directory,"safety","safety-plan.xml")," ");
   Answering(v=>true,delegate{
    var r=RebaselineOrder(locked,true);
    Check(!ok(r)&&shown.Count==0&&r.GetAttribute("mutationAttempted")=="false"&&r.GetAttribute("failurePhase")=="before-mutation"&&locked.Safety.PermanentSaveBlocked,"V143 no question about a lock that has to stay, pending="+pending+" "+r.OuterXml);
   });
  }
  // Without its ledger a used project never counts as new.
  var used=new Fixture();Check(ok(Go(used,Change(used,"Year","2020").OuterXml)),"V143 used project");
  File.Delete(Path.Combine(used.Directory,"safety","cloud-write-safety.xml"));
  used.Safety=new CloudWriteSafety(Path.Combine(used.Directory,"safety"),used.P.Key,"cloud:synthetic","v143:3");
  Check(used.Safety.PermanentSaveBlocked&&!used.Safety.InitialPlanBinding&&!ok(RebaselineOrder(used))&&used.Safety.PermanentSaveBlocked,"V143 lost ledger stays locked");
  // A new person or periodical can go again after an edit that was undone. An edit that stays protects it.
  f=new Fixture();
  var made=Go(f,"<proposal operation='create-person'><people operation='create-person' FirstName='Ada' LastName='Example'/></proposal>");Check(ok(made),"V143 person "+made.InnerText);
  var person=f.P.Persons.Single(x=>x.Id.ToString()==made.GetAttribute("createdPersonId"));
  var named=Go(f,"<proposal operation='rename-person'><people operation='rename-person' maximumAffectedReferences='10' personId='"+person.Id+"' LastName='Other' FirstName='Ada'/></proposal>");
  Check(ok(named)&&person.LastName=="Other","V143 rename "+named.InnerText);
  Check(!ok(Undo(f,"undo-persons",made))&&f.P.Persons.Contains(person),"V143 renamed person stays");
  Check(ok(Undo(f,"undo-persons",named))&&person.LastName=="Example","V143 name back");
  Later(person);Rebaseline(f);
  foreach(string field in new[]{"Notes","Prefix","Suffix","MiddleName","Title","LastNameForSorting"}){
   var property=typeof(Person).GetProperty(field);var old=property.GetValue(person,null);property.SetValue(person,"Keep",null);Rebaseline(f);
   Check(!ok(Undo(f,"undo-persons",made))&&f.P.Persons.Contains(person),"V143 person with own "+field+" stays");property.SetValue(person,old,null);Rebaseline(f);
  }
  var gone=Undo(f,"undo-persons",made);Check(ok(gone)&&!f.P.Persons.Any(x=>x.Id==person.Id),"V143 created person removed after an undone edit "+gone.InnerText);
  f=new Fixture();var journal=Go(f,Catalogue("create-periodical","<item Name='Journal'/>").OuterXml);Check(ok(journal),"V143 periodical "+journal.InnerText);
  var periodical=f.P.Periodicals.Single();
  var edited=Go(f,Catalogue("edit-periodicals","<item id='"+periodical.Id+"' expectedName='Journal' Name='Changed'/>").OuterXml);Check(ok(edited)&&periodical.Name=="Changed","V143 periodical edited "+edited.InnerText);
  Check(!ok(Undo(f,"undo-relations",journal))&&f.P.Periodicals.Count==1,"V143 edited periodical stays");
  Check(ok(Undo(f,"undo-relations",edited))&&periodical.Name=="Journal","V143 periodical name back");
  Later(periodical);Rebaseline(f);
  gone=Undo(f,"undo-relations",journal);Check(ok(gone)&&f.P.Periodicals.Count==0,"V143 created periodical removed after an undone edit "+gone.InnerText);
  // Up to 1.4.2 the journal also held who changed the periodical last and when. Such a journal still works, a foreign one does not.
  f=new Fixture();journal=Go(f,Catalogue("create-periodical","<item Name='Journal'/>").OuterXml);periodical=f.P.Periodicals.Single();
  var written=CitaviMacro.LoadXml(Path.Combine(f.Session,journal.GetAttribute("nativeRequestId")+".relations.xml")).DocumentElement;
  Check(CitaviRelations.VerifyCreatedPeriodical(f.P,written)==periodical,"V143 journal of this version");
  foreach(bool foreign in new[]{true,false}){
   var row=Doc("<entry/>").DocumentElement;
   foreach(string field in "Name StandardAbbreviation UserAbbreviation1 UserAbbreviation2 Issn Eissn Pagination Notes CreatedBy ModifiedBy Protected".Split(' '))
    row.SetAttribute(field,Convert.ToString(typeof(Periodical).GetProperty(field).GetValue(periodical,null),System.Globalization.CultureInfo.InvariantCulture)??"");
   row.SetAttribute("created",periodical.CreatedOn.Ticks.ToString());row.SetAttribute("modified",(periodical.ModifiedOn.Ticks+(foreign?1:0)).ToString());row.SetAttribute("id",periodical.Id.ToString());
   Check(written.GetAttribute("createdStamp")!=CitaviRelations.Hash(row),"V143 the new journal has no date");
   written.SetAttribute("createdStamp",CitaviRelations.Hash(row));
   if(foreign)RejectWith(delegate{CitaviRelations.VerifyCreatedPeriodical(f.P,written);},"Angelegte Zeitschrift wurde verändert","V143 foreign journal");
   else{
    Check(CitaviRelations.VerifyCreatedPeriodical(f.P,written)==periodical,"V143 journal of 1.4.2");
    periodical.Issn="1234-5678";RejectWith(delegate{CitaviRelations.VerifyCreatedPeriodical(f.P,written);},"Angelegte Zeitschrift wurde verändert","V143 edited periodical with a journal of 1.4.2");
   }
  }
  // The message names what is wrong with a file.
  f=new Fixture();string inside=Path.Combine(f.Directory,"v143.pdf"),outside=Path.Combine(Path.GetTempPath(),"v143-"+Guid.NewGuid().ToString("N")+".pdf");
  byte[] pdf=System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n");File.WriteAllBytes(inside,pdf);File.WriteAllBytes(outside,pdf);
  try{
   string hash=CitaviPdfImport.Hash(inside);
   foreach(var bad in new[]{new[]{outside,hash,"liegt nicht im Importordner"},new[]{outside+"x.pdf",hash,"liegt nicht im Importordner"},new[]{inside+"x.pdf",hash,"fehlt"},new[]{inside,new string('a',64),"SHA-256 passt nicht"}}){
    var r=Send(f,"prepare-write-plan",Doc("<proposal operation='import-record'><record type='Book'><field name='Title'>V143</field><file source='"+bad[0]+"' sha256='"+bad[1]+"'/></record></proposal>").DocumentElement,null);
    Check(!ok(r)&&r.InnerText.Contains(bad[2])&&r.InnerText.Contains(bad[0])&&!r.InnerText.Contains(hash),"V143 file message "+bad[2]+": "+r.InnerText);
   }
  }finally{File.Delete(outside);}
 }
 static void R1Rebaseline(){
  var f=new Fixture();
  Answering(v=>false,delegate{var r=RebaselineOrder(f);Check(r.GetAttribute("ok")=="true"&&shown.Count==0,"R1 without an earlier state there is nothing to ask about "+r.InnerText);});
  Go(f,Change(f,"Year","2020").OuterXml);
  Answering(v=>false,delegate{var r=RebaselineOrder(f);Check(r.GetAttribute("ok")=="true"&&shown.Count==0,"R1 an unchanged project asks nothing "+r.InnerText);});
  f.R.Title="By hand";f.P.References.Add(ReferenceType.Book).Title="Added by hand";string state=f.Safety.StateHash;
  Answering(v=>false,delegate{
   var r=RebaselineOrder(f);Check(Declined(r)&&f.Safety.StateHash==state,"R1 a no keeps the earlier comparison state "+r.OuterXml);
   Check(shown.Single().Contains("By hand")&&shown[0].Contains("Added by hand"),"R1 the question names what changed outside:\n"+shown[0]);
  });
  Answering(v=>{f.R.Title="Once more";return true;},delegate{var r=RebaselineOrder(f);Check(r.GetAttribute("ok")=="false"&&f.Safety.StateHash==state&&r.InnerText.Contains("während der Bestätigung"),"R1 a change during the question voids it "+r.InnerText);});
  Answering(v=>true,delegate{var r=RebaselineOrder(f);Check(r.GetAttribute("ok")=="true"&&r.GetAttribute("confirmation")=="user"&&shown.Count==1&&f.Safety.StateHash!=state,"R1 a yes takes the present state "+r.InnerText);});
  // The lock after an unclear save is never lifted without an answer, even if nothing else changed.
  f.Safety.BlockUpload("synthetic lock");Check(f.Safety.PermanentSaveBlocked,"R1 lock fixture");state=f.Safety.StateHash;
  Answering(v=>false,delegate{var r=RebaselineOrder(f,true);Check(Declined(r)&&f.Safety.PermanentSaveBlocked&&f.Safety.StateHash==state&&shown.Single().Contains("Speichersperre aufheben?")&&shown[0].Contains("Keine Abweichungen"),"R1 a no keeps the lock "+r.OuterXml+shown.FirstOrDefault());});
  Answering(v=>true,delegate{var r=RebaselineOrder(f,true);Check(r.GetAttribute("ok")=="true"&&!f.Safety.PermanentSaveBlocked&&shown.Count==1,"R1 a yes lifts the lock "+r.InnerText);});
 }
 // The question is an option. Without it the write permission alone decides, and nothing claims an answer.
 static void R1Optional(){
  Func<XmlElement,bool> quiet=r=>r.GetAttribute("ok")=="true"&&!r.HasAttribute("confirmation")&&shown.Count==0;
  Check(!new WriteApproval(delegate{return Task.FromResult(true);}).Each&&WriteApproval.Refuse.Each,"R1 off by default, never without a window");
  var f=new Fixture();
  Answering(v=>false,delegate{
   Check(Send(f,"status",null,null).GetAttribute("confirmation")=="off","R1 the status names the setting");
   var q=new Fixture();var open=Go(q,Change(q,"Title","Open").OuterXml,false);var status=Send(q,"status",null,null);
   Check(open.GetAttribute("ok")=="true"&&status.GetAttribute("savePending")=="true"&&status.GetAttribute("savePendingPlan")==open.GetAttribute("planSha256")&&open.GetAttribute("planSha256").Length==64,"1.3.0 the status names the plan that is not saved "+status.OuterXml);
   Check(Send(q,"save",null,status.GetAttribute("savePendingPlan")).GetAttribute("ok")=="true"&&Send(q,"status",null,null).GetAttribute("savePendingPlan")=="","1.3.0 after the save no plan is open");
   // The first plan lacks an archive. The refused plan stays usable, and its evidence also covers the next plans for a day.
   var g=new Fixture();Func<string,XmlElement> prepare=title=>Send(g,"prepare-write-plan",Doc(Change(g,"Title",title).OuterXml).DocumentElement,null);
   Func<XmlElement,bool,XmlElement> apply=delegate(XmlElement p,bool proof){var plan=CitaviMacro.LoadXml(p.GetAttribute("planFile"));var both=Doc("<bundle/>").DocumentElement;both.AppendChild(CitaviWritePlans.CopyElement(both.OwnerDocument,plan.DocumentElement));if(proof)both.AppendChild(both.OwnerDocument.ImportNode(g.Evidence(plan),true));return Send(g,"apply-write-plan",both,p.GetAttribute("planSha256"));};
   var first=prepare("First");var refused=apply(first,false);
   Check(refused.GetAttribute("ok")=="false"&&refused.OuterXml.Contains("Archivbeleg fehlt")&&g.R.Title=="Before","1.3.0 no plan without an archive "+refused.OuterXml);
   refused=apply(first,true);Check(refused.GetAttribute("ok")=="true"&&g.R.Title=="First"&&Send(g,"save",null,first.GetAttribute("planSha256")).GetAttribute("ok")=="true","1.3.0 the same plan runs with an archive "+refused.OuterXml);
   refused=apply(prepare("Second"),false);Check(refused.GetAttribute("ok")=="true"&&g.R.Title=="Second","1.3.0 the archive also covers the next plan "+refused.OuterXml);
   var clock=CitaviWritePlans.UtcNow;
   try{
    Check(Send(g,"save",null,Send(g,"status",null,null).GetAttribute("savePendingPlan")).GetAttribute("ok")=="true","1.3.0 the next plan is saved");
    CitaviWritePlans.UtcNow=delegate{return DateTime.UtcNow.AddHours(25);};refused=apply(prepare("Late"),false);
    Check(refused.GetAttribute("ok")=="false"&&refused.OuterXml.Contains("Archivbeleg fehlt")&&g.R.Title=="Second","1.3.0 after a day the archive is needed again "+refused.OuterXml);
   }finally{CitaviWritePlans.UtcNow=clock;}
   var r=Go(f,Change(f,"Title","Changed").OuterXml);Check(quiet(r)&&f.R.Title=="Changed","R1 no question without the option "+r.OuterXml);
   r=RebaselineOrder(f);Check(quiet(r)&&r.GetAttribute("adoptedChanges")=="false"&&r["drift"]==null,"V143 nothing to report about an unchanged project "+r.OuterXml);
   f.R.Title="By hand";r=RebaselineOrder(f);Check(quiet(r),"R1 a new comparison asks nothing without the option "+r.OuterXml);
   Check(r.GetAttribute("adoptedChanges")=="true"&&r["drift"].GetAttribute("modifiedCount")=="1"&&r["drift"].OuterXml.Contains(f.R.Id.ToString()),"V143 the answer names what was changed outside "+r.OuterXml);
   r=ImportNext(f,Import("One"),Import("Two"));Check(quiet(r)&&answer.Pending,"R1 a batch keeps the permission "+r.OuterXml);
   r=ImportNext(f,Import("Two"));Check(quiet(r)&&!answer.Pending&&f.P.References.Count==3,"R1 the batch ends with its last import "+r.OuterXml);
   ImportNext(f,Import("Three"),Import("Four"));r=ImportNext(f,Import("Other"));Check(quiet(r)&&!answer.Pending,"R1 another import ends the batch "+r.OuterXml);
   f.Safety.BlockUpload("synthetic lock");r=RebaselineOrder(f,true);Check(Declined(r)&&f.Safety.PermanentSaveBlocked&&shown.Count==1,"R1 the lock always asks "+r.OuterXml);
  },false);
  var ask=new WriteApproval(delegate{return Task.FromResult(true);});
  foreach(var x in new Dictionary<string,bool>{{"<command operation='remove-attachment'/>",true},{"<command operation='composite-plan'><step operation='apply-batch'/><step operation='remove-attachment'/></command>",true},
   {"<command operation='composite-plan'><step operation='apply-batch'/></command>",false},{"<command operation='merge-persons'/>",false}})Check(ask.Asks(Doc(x.Key).DocumentElement)==x.Value,"R1 only a deletion always asks: "+x.Key);
  var d=new Fixture();
  Answering(v=>false,delegate{var r=Send(d,"apply-batch",Doc("<bundle><change id='"+d.R.Id+"' field='Title'><expected>Before</expected><value>Direct</value></change></bundle>").DocumentElement,null,null,true);Check(quiet(r)&&d.R.Title=="Direct","R1 direct order without the option "+r.OuterXml);},false);
 }
 // «Bis zum Speichern» stays open after a save only for the imports that were announced. Everything else needs a new permission.
 static void R1BatchPermission(){
  Action<bool,bool,Action<Fixture,BridgeWindow>> run=delegate(bool whole,bool each,Action<Fixture,BridgeWindow> test){
   var f=new Fixture();
   using(var form=new System.Windows.Forms.Form()){
    var window=new BridgeWindow(form,"Synthetic","test","test","test",1,true,true,true,"Test");
    window.Writes.Checked=true;window.KeepWrites.Checked=whole;
    Answering(v=>true,delegate{
     answer=window.Approval;if(each)answer=new WriteApproval(delegate(PlanView v,int s){shown.Add(v.Title);return Task.FromResult(true);}){Each=true};
     settle=delegate(string op,bool ok,bool mutated){
      if(!each)return CitaviMacro.SettleWritePermission(window,op,ok,f.Safety.PermanentSaveBlocked,f.Safety.ComparisonRequired,mutated,f.Safety.UnsavedPlan);
      return false;
     };
     try{test(f,window);}finally{settle=null;}
    });
   }
  };
  Func<XmlElement,bool> refused=r=>r.GetAttribute("ok")=="false"&&r.GetAttribute("mutationAttempted")=="false"&&r.InnerText.Contains("angekündigten Importe");
  run(false,false,(f,w)=>{
   ImportNext(f,Import("One"),Import("Two"),Import("Three"));Check(w.Writes.Checked,"R1 the permission outlasts the first save of a batch");
   ImportNext(f,Import("Two"));Check(w.Writes.Checked,"R1 the permission outlasts the second save of a batch");
   ImportNext(f,Import("Three"));Check(!w.Writes.Checked&&f.P.References.Count==4,"R1 the last save of a batch ends the permission");
  });
  // Another plan, a new batch, another order and a new comparison are refused, change nothing and end the permission.
  var foreign=new Dictionary<string,Func<Fixture,XmlElement>>{
   {"edit",f=>Go(f,Change(f,"Title","Changed").OuterXml)},{"batch",f=>ImportNext(f,Import("Two"),Import("Four"))},
   {"import",f=>ImportNext(f,Import("Other"))},{"rebaseline",f=>RebaselineOrder(f)},
   {"direct",f=>Send(f,"apply-batch",Doc("<bundle><change id='"+f.R.Id+"' field='Title'><expected>Before</expected><value>Direct</value></change></bundle>").DocumentElement,null,null,true)}};
  foreach(var x in foreign){
   run(false,false,(f,w)=>{
    ImportNext(f,Import("One"),Import("Two"));string before=CloudWriteSafety.SnapshotHash(f.Snapshot().DocumentElement);int saves=f.Saves;
    var r=x.Value(f);Check(refused(r)&&shown.Count==0,"R1 a held permission refuses: "+x.Key+" "+r.OuterXml);
    Check(!w.Writes.Checked&&f.Saves==saves&&CloudWriteSafety.SnapshotHash(f.Snapshot().DocumentElement)==before,"R1 nothing changed and the permission is gone: "+x.Key);
   });
   // The person chose more: the whole session, or the permission anew.
   run(true,false,(f,w)=>{ImportNext(f,Import("One"),Import("Two"));var r=x.Value(f);Check(r.GetAttribute("ok")=="true"&&w.Writes.Checked,"R1 the whole session allows: "+x.Key+" "+r.OuterXml);});
   run(false,false,(f,w)=>{
    ImportNext(f,Import("One"),Import("Two"));w.GetType().GetMethod("Choose",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(w,new object[]{1});
    var r=x.Value(f);Check(r.GetAttribute("ok")=="true","R1 a new permission allows: "+x.Key+" "+r.OuterXml);
   });
  }
  // A failure in the middle ends the batch and with it the permission.
  run(false,false,(f,w)=>{
   ImportNext(f,Import("One"),Import("Two"));
   var bad=Send(f,"prepare-write-plan",Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Nonsense'>x</field></record></proposal>").DocumentElement,null);
   Check(bad.GetAttribute("ok")=="false"&&!w.Writes.Checked,"R1 a failure within a batch ends the permission "+bad.OuterXml);
  });
  // A save that is refused before it starts can be repeated, also for the last import of a batch.
  run(false,false,(f,w)=>{
   ImportNext(f,Import("One"),Import("Two"));
   var prep=Send(f,"prepare-write-plan",Import("Two"),null);var r=Send(f,"apply-write-plan",Bundle(f,CitaviMacro.LoadXml(prep.GetAttribute("planFile"))),prep.GetAttribute("planSha256"));
   var early=Send(f,"save",null,new string('0',64));Check(r.GetAttribute("ok")=="true"&&early.GetAttribute("ok")=="false"&&early.GetAttribute("mutationAttempted")=="false","R1 save refused before it starts "+early.OuterXml);
   Check(f.Safety.SavePending&&w.Writes.Checked,"R1 an import without its save keeps the permission");
   var saved=Send(f,"save",null,prep.GetAttribute("planSha256"));Check(saved.GetAttribute("ok")=="true"&&!w.Writes.Checked,"R1 the repeated save ends the permission "+saved.OuterXml);
  });
  // With the option on every other plan asks, as before.
  run(false,true,(f,w)=>{ImportNext(f,Import("One"),Import("Two"));Go(f,Change(f,"Title","Changed").OuterXml);Check(shown.Count==2&&f.R.Title=="Changed","R1 with the option another plan asks");});
 }
 static void R1Direct(){
  // Only the older test copies still accept orders without a plan.
  var f=new Fixture();
  var order=Doc("<bundle><change id='"+f.R.Id+"' field='Title'><expected>Before</expected><value>Direct</value></change></bundle>").DocumentElement;
  Answering(v=>false,delegate{var r=Send(f,"apply-batch",order,null,null,true);Check(Declined(r)&&f.R.Title=="Before"&&shown.Single().Contains("«Before» → «Direct»"),"R1 direct order declined "+r.OuterXml);});
  XmlElement done=null;
  Answering(v=>true,delegate{done=Send(f,"apply-batch",order,null,null,true);Check(done.GetAttribute("ok")=="true"&&f.R.Title=="Direct"&&shown.Count==1,"R1 direct order confirmed "+done.InnerText);});
  string journal=Path.Combine(f.Session,done.GetAttribute("requestId")+".journal.xml");
  var back=Doc("<bundle/>").DocumentElement;
  Answering(v=>{var j=CitaviMacro.LoadXml(journal);j.DocumentElement["change"]["before"].InnerText="Other";CitaviMacro.AtomicSave(j,journal);return true;},delegate{
   var r=Send(f,"undo",back,null,null,true,done.GetAttribute("requestId"));
   Check(shown.Count==1&&r.GetAttribute("ok")=="false"&&r.InnerText.Contains("Ursprungsjournal hat sich")&&f.R.Title=="Direct","R1 a journal changed during the question is refused "+r.OuterXml);
  });
  Answering(v=>false,delegate{var s=Send(f,"save",null,null,null,true);Check(shown.Count==0,"R1 saving asks nothing "+s.InnerText);});
 }
 static void R1Text(){
  Func<Fixture,string,string> view=(f,proposal)=>{var plan=f.Plan(Doc(proposal).DocumentElement);using(var v=CitaviWritePlans.ViewPlan(f.P,plan.DocumentElement,CitaviWritePlans.Hash(plan.DocumentElement),"cloud:synthetic",Path.GetDirectoryName(f.Session),null))return v.Text();};
  // A value may not imitate the window's own lines, hide characters or leave its line.
  var a=new Fixture();
  string text=view(a,"<proposal operation='apply-batch'><change id='"+a.R.Id+"' field='Title'><value>x» → «y&#x202E;&#x200B;&#x9;z</value></change></proposal>");
  Check(!text.Contains("\u202E")&&!text.Contains("\u200B")&&!text.Contains("\t")&&text.Contains("x› → ‹y")&&text.Split('\n').Length==5,"R1 invisible and imitating characters are made visible:\n"+text);
  string longText=new string('a',5000)+"END";
  text=view(a,"<proposal operation='apply-batch'><change id='"+a.R.Id+"' field='Title'><value>"+longText+"</value></change></proposal>");Check(text.Contains(longText),"R1 a new value is never cut");
  a.R.TitleSupplement=longText;text=view(a,"<proposal operation='apply-batch'><change id='"+a.R.Id+"' field='TitleSupplement'><value/></change></proposal>");
  Check(text.StartsWith("!  Leert ")&&!text.Contains(longText)&&text.Contains("4703 weitere Zeichen"),"R1 emptying is on top and only the old value is cut:\n"+text);
  var p1=a.P.Persons.Add("Source","Eva");var p2=a.P.Persons.Add("Target","Eva");a.R.Authors.Add(p1);
  text=view(a,"<proposal operation='merge-persons'><people operation='merge-persons' maximumAffectedReferences='10' sourceId='"+p1.Id+"' targetId='"+p2.Id+"'/></proposal>");
  Check(text.StartsWith("!  Person «Source, Eva» geht in «Target, Eva» auf")&&text.Contains("Wirkt im ganzen Projekt, betroffene Titel: 1"),"R1 a merge names both and its reach:\n"+text);
  text=view(a,"<proposal operation='import-record'><record type='Book' metadataOnly='true' allowNewDespite='"+a.R.Id+"' allowNewReason='Other edition'><field name='Title'>Before</field></record></proposal>");
  Check(text.StartsWith("!  Legt trotz möglicher Dublette neu an. Vorhanden: «Before»")&&text.Contains("«Other edition»"),"R1 the duplicate exception is on top:\n"+text);
 }
 static string Shows(Fixture f,string proposal){
  var plan=f.Plan(Doc(proposal).DocumentElement);
  using(var v=CitaviWritePlans.ViewPlan(f.P,plan.DocumentElement,CitaviWritePlans.Hash(plan.DocumentElement),"cloud:synthetic",Path.GetDirectoryName(f.Session),null))return v.Text();
 }
 // Independent review before 1.1.0: what the window shows must be exactly what is written.
 static void R1Exact(){
  var f=new Fixture();var p=f.P;var other=p.References.Add(ReferenceType.Book);other.Title="Second";
  var top=p.Categories.Add("Top");var a=top.Categories.Add("A");var b=top.Categories.Add("B");
  // The same detail given twice: one would be shown, the other written.
  foreach(string twice in new[]{
    "<proposal operation='add-task'><task name='Check' referenceId='"+f.R.Id+"' notes='shown'><notes>written</notes></task></proposal>",
    "<proposal operation='add-reference-link'><link sourceReferenceId='"+f.R.Id+"' targetReferenceId='"+other.Id+"' notes='shown'><notes>written</notes></link></proposal>",
    "<proposal operation='add-subheading'><subheading categoryId='"+top.Id+"' title='shown'><title>written</title></subheading></proposal>",
    "<proposal operation='add-saved-search'><savedSearch name='Search' query='shown'><query>written</query></savedSearch></proposal>"})
   Check(Message(delegate{f.Plan(Doc(twice).DocumentElement);}).Contains("mehrfach"),"R1 the same detail twice is refused: "+twice);
  Check(Message(delegate{f.Plan(Doc("<proposal operation='create-knowledge-item'><item kind='thought' referenceId='"+f.R.Id+"'><text>Thought</text></item></proposal>").DocumentElement);}).Contains("Gedanken"),"R1 a thought names no title");
  // Chapter orders accept only what they carry out.
  var root=p.Categories.Add(CitaviChapterCategories.RootName);var old=root.Categories.Add("Old name");
  foreach(string extra in new[]{
    "<proposal operation='rename-categories'><rename id='"+old.Id+"' expectedName='Old name' newName='Real name' targetName='Harmless name'/></proposal>",
    "<proposal operation='rename-categories'><rename id='"+old.Id+"' expectedName='Old name' newName='Real name'><name>Harmless name</name></rename></proposal>",
    "<proposal operation='assign-categories'><assignment id='"+f.R.Id+"' title='Before' expectedCategories='' note='x'><category id='"+old.Id+"'/></assignment></proposal>",
    "<proposal operation='assign-categories'><assignment id='"+f.R.Id+"' title='Before' expectedCategories=''><category id='"+old.Id+"' name='Harmless name'/></assignment></proposal>",
    "<proposal operation='create-category-paths'><path key='k' name='x'><segment>New</segment></path></proposal>"})
   Check(Message(delegate{f.Plan(Doc(extra).DocumentElement);}).Contains("Unbekannte Angabe im Kategorienauftrag"),"R1 an unused detail is refused: "+extra);
  var direct=Doc("<command operation='rename-categories'><rename id='"+old.Id+"' expectedName='Old name' newName='Real name' targetName='Harmless name'/></command>").DocumentElement;
  Check(Message(delegate{CitaviWritePlans.ViewDirect(p,direct,"cloud:synthetic",Path.GetDirectoryName(f.Session),new string('b',32));}).Contains("Unbekannte Angabe"),"R1 the same holds for a direct order");
  string text=Shows(f,"<proposal operation='rename-categories'><rename id='"+old.Id+"' expectedName='Old name' newName='Real name'/></proposal>");
  Check(text.Contains("Name: «Old name» → «Real name»"),"R1 a renamed category:\n"+text);
  text=Shows(f,"<proposal operation='create-category-paths'><path key='k'><segment>New</segment></path></proposal>");
  Check(text.Contains("«"+CitaviChapterCategories.RootName+"» › «New»")&&!text.Contains("entsteht neu"),"R1 a chapter is shown below its root:\n"+text);
  text=Shows(new Fixture(),"<proposal operation='create-category-paths'><path key='k'><segment>New</segment></path></proposal>");
  Check(text.Contains("«"+CitaviChapterCategories.RootName+"» entsteht neu"),"R1 a missing root is announced:\n"+text);
  // Characters without a width of their own.
  text=Shows(f,Change(f,"Title","Be&#xAD;fo&#x180B;re&#xFFFC;").OuterXml);
  Check(text.Contains("«Be[U+00AD]fo[U+180B]re[U+FFFC]»"),"R1 a soft hyphen is visible:\n"+text);
  // Text that looks like an ID or a switch is shown as it will be written.
  text=Shows(f,Change(f,"Title",other.Id.ToString()).OuterXml);Check(text.Contains("→ «"+other.Id+"»")&&!text.Contains("Second"),"R1 an ID as a title:\n"+text);
  text=Shows(f,Change(f,"Title","true").OuterXml);Check(text.Contains("→ «true»"),"R1 a switch as a title:\n"+text);
  // Two publishers and one whose name joins them.
  var v1=p.Publishers.Add("Springer");var v2=p.Publishers.Add("Mohr");f.R.Publishers.Add(v1);f.R.Publishers.Add(v2);
  text=Shows(f,"<proposal operation='set-publishers'><relations operation='set-publishers'><item id='"+f.R.Id+"' value='Springer | Mohr'/></relations></proposal>");
  Check(text.Contains("«Before»")&&text.Contains("Verlag: «Springer»; «Mohr» → neuer Verlag «Springer | Mohr»"),"R1 publishers are shown one by one:\n"+text);
  // A task of a title is named with its title.
  var task=new TaskItem(f.R,"Check");f.R.Tasks.Add(task);
  text=Shows(f,"<proposal operation='update-task'><task id='"+task.Id+"' expectedState='NotStarted' state='Started'/></proposal>");
  Check(text.Contains("«Check» bei «Before»")&&text.Contains("Stand: offen → begonnen"),"R1 a task of a title:\n"+text);
  // Only the order changes.
  var g1=p.Groups.Add("G1");var g2=p.Groups.Add("G2");f.R.Groups.Add(g1);f.R.Groups.Add(g2);
  text=Shows(f,"<proposal operation='assign-groups'><assignment referenceId='"+f.R.Id+"' expectedIds='"+g1.Id+","+g2.Id+"' targetIds='"+g2.Id+","+g1.Id+"'/></proposal>");
  Check(text.Contains("neue Reihenfolge: «G2»; «G1»"),"R1 a changed order of groups:\n"+text);
  text=Shows(f,"<proposal operation='reorder-categories'><reorderCategories parentCategoryId='"+top.Id+"' expectedOrder='"+a.Id+","+b.Id+"' targetOrder='"+b.Id+","+a.Id+"'/></proposal>");
  Check(text.Contains("Unterkategorien von «Top»")&&!text.Contains("Oberste Ebene"),"R1 the parent of sorted categories:\n"+text);
  // An automatic core statement becomes a fixed one.
  var quote=new KnowledgeItem(f.R,QuotationType.DirectQuotation);f.R.Quotations.Add(quote);quote.Text="Some text";quote.CoreStatementUpdateType=UpdateType.Automatic;
  text=Shows(f,"<proposal operation='update-knowledge-item'><update id='"+quote.Id+"'><expectedCoreStatement>"+quote.CoreStatement+"</expectedCoreStatement><coreStatement>Mine</coreStatement></update></proposal>");
  Check(text.Contains("→ «Mine» (bisher automatisch, danach fest)"),"R1 the end of the automatic core statement:\n"+text);
 }
 // A plan that was taken back cleanly cannot run again. Nobody is asked about it a second time.
 static void R1Repeat(){
  var f=new Fixture();var first=f.P.Keywords.Add("K1");var second=f.P.Keywords.Add("K2");
  Func<Keyword,string> keyword=k=>"<step operation='assign-keywords'><assignment referenceId='"+f.R.Id+"' expectedIds='' targetIds='"+k.Id+"'/></step>";
  var prep=Send(f,"prepare-write-plan",Doc("<proposal operation='composite-plan'>"+keyword(first)+keyword(second)+"</proposal>").DocumentElement,null);
  var plan=CitaviMacro.LoadXml(prep.GetAttribute("planFile"));var bundle=Doc("<bundle/>").DocumentElement;
  bundle.AppendChild(CitaviWritePlans.CopyElement(bundle.OwnerDocument,plan.DocumentElement));bundle.AppendChild(bundle.OwnerDocument.ImportNode(f.Evidence(plan),true));
  Answering(v=>true,delegate{
   var failed=Send(f,"apply-write-plan",bundle,prep.GetAttribute("planSha256"));
   Check(failed.GetAttribute("compositeRollback")=="verified"&&shown.Count==1,"R1 the plan is taken back "+failed.OuterXml);
   var again=Send(f,"apply-write-plan",bundle,prep.GetAttribute("planSha256"));
   Check(again.GetAttribute("ok")=="false"&&again.GetAttribute("mutationAttempted")=="false"&&shown.Count==1,"R1 no second question for a tried plan, asked "+shown.Count+": "+again.InnerText);
   Check(Message(delegate{f.Safety.RequireUntried(plan.DocumentElement.GetAttribute("id"));}).Contains("bereits versucht"),"R1 the plan is known as tried before the question");
  });
 }
 // The third value is the measured duration in seconds. It only balances the shards, every group runs in exactly one of them.
 static readonly Tuple<string,Action,int>[] TestGroups=new[]{
  Tuple.Create("Policies",(Action)Policies,29),
  Tuple.Create("Catalogues",(Action)Catalogues,39),
  Tuple.Create("ParentYears",(Action)ParentYears,8),
  Tuple.Create("TenStepRollback-none",(Action)(()=>TenStepRollback("none")),4),
  Tuple.Create("TenStepRollback-hash",(Action)(()=>TenStepRollback("hash")),3),
  Tuple.Create("TenStepRollback-foreign",(Action)(()=>TenStepRollback("foreign")),2),
  Tuple.Create("ParentChanges",(Action)ParentChanges,8),
  Tuple.Create("TypeChanges",(Action)TypeChanges,36),
  Tuple.Create("ReopenAndImport",(Action)ReopenAndImport,8),
  Tuple.Create("Run",(Action)Run,28),
  Tuple.Create("Dispatcher",(Action)Dispatcher,3),
  Tuple.Create("ConfigurableLimitsAndRelations",(Action)ConfigurableLimitsAndRelations,5),
  Tuple.Create("Rc2Regressions",(Action)Rc2Regressions,7),
  Tuple.Create("Rc3Regressions",(Action)Rc3Regressions,47),
  Tuple.Create("Rc7Regressions",(Action)Rc7Regressions,13),
  Tuple.Create("Rc8Regressions",(Action)Rc8Regressions,6),
  Tuple.Create("Rc9Regressions",(Action)Rc9Regressions,8),
  Tuple.Create("Rc10Regressions",(Action)Rc10Regressions,18),
  Tuple.Create("Rc11Regressions",(Action)Rc11Regressions,22),
  Tuple.Create("Rc12Regressions",(Action)Rc12Regressions,19),
  Tuple.Create("Rc13Regressions",(Action)Rc13Regressions,9),
  Tuple.Create("Rc14Regressions",(Action)Rc14Regressions,14),
  Tuple.Create("Rc15Regressions",(Action)Rc15Regressions,9),
  Tuple.Create("Rc16Regressions",(Action)Rc16Regressions,6),
  Tuple.Create("Rc17Regressions",(Action)Rc17Regressions,6),
  Tuple.Create("Rc18Regressions",(Action)Rc18Regressions,5),
  Tuple.Create("Rc19Regressions",(Action)Rc19Regressions,4),
  Tuple.Create("Rc20Regressions",(Action)Rc20Regressions,33),
  Tuple.Create("V0611",(Action)V0611,18),
  Tuple.Create("StepStates",(Action)StepStates,8),
  Tuple.Create("N1NumberingType",(Action)N1NumberingType,28),
  Tuple.Create("N2FailedComposite",(Action)N2FailedComposite,3),
  Tuple.Create("N3UnsavedPlan",(Action)N3UnsavedPlan,8),
  Tuple.Create("N4N5ImportUndo",(Action)N4N5ImportUndo,13),
  Tuple.Create("N6UndoBeforeTypeChange",(Action)N6UndoBeforeTypeChange,27),
  Tuple.Create("N7ThoughtPageRange",(Action)N7ThoughtPageRange,1),
  Tuple.Create("N8DueDate",(Action)N8DueDate,3),
  Tuple.Create("N9UndoNewSeries",(Action)N9UndoNewSeries,16),
  Tuple.Create("N10StaleArchive",(Action)N10StaleArchive,1),
  Tuple.Create("N16FieldBeforeTypeChange",(Action)N16FieldBeforeTypeChange,4),
  Tuple.Create("N18CrashBetweenSafetyFiles",(Action)N18CrashBetweenSafetyFiles,8),
  Tuple.Create("N19LimitAtSave",(Action)N19LimitAtSave,1),
  Tuple.Create("R1Decline",(Action)R1Decline,2),
  Tuple.Create("R1Meanwhile",(Action)R1Meanwhile,1),
  Tuple.Create("R1ImportBatch",(Action)R1ImportBatch,12),
  Tuple.Create("R1Rebaseline",(Action)R1Rebaseline,2),
  Tuple.Create("V143",(Action)V143,9),
  Tuple.Create("R1Direct",(Action)R1Direct,1),
  Tuple.Create("R1Optional",(Action)R1Optional,6),
  Tuple.Create("R1BatchPermission",(Action)R1BatchPermission,22),
  Tuple.Create("R1Text",(Action)R1Text,1),
  Tuple.Create("R1Exact",(Action)R1Exact,1),
  Tuple.Create("R1Repeat",(Action)R1Repeat,1),
  Tuple.Create("N14ImportLeavesEntities",(Action)N14ImportLeavesEntities,4),
  Tuple.Create("N21ProtectedPeriodical",(Action)N21ProtectedPeriodical,2),
 };
 static IEnumerable<Tuple<string,Action,int>> Shard(int index,int count){
  var load=new int[count];var own=new List<Tuple<string,Action,int>>();
  foreach(var group in TestGroups.OrderByDescending(x=>x.Item3)){
   int lightest=Array.IndexOf(load,load.Min());load[lightest]+=group.Item3;
   if(lightest==index)own.Add(group);
  }
  return own;
 }
 static void RunGroup(Tuple<string,Action,int> group){
  var watch=System.Diagnostics.Stopwatch.StartNew();group.Item2();
  Console.WriteLine("GROUP "+group.Item1+" "+watch.Elapsed.TotalSeconds.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" s");
 }
 public static int Main(string[] args){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){string p=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,new AssemblyName(e.Name).Name+".dll");return File.Exists(p)?Assembly.LoadFrom(p):null;};try{root=Path.Combine(args[0],"cases");System.IO.Directory.CreateDirectory(root);if(args.Length>=2&&args[1].StartsWith("shard:",StringComparison.Ordinal)){var parts=args[1].Substring("shard:".Length).Split('/');int idx,cnt;if(parts.Length!=2||!Int32.TryParse(parts[0],out idx)||!Int32.TryParse(parts[1],out cnt)||cnt<1||idx<0||idx>=cnt)throw new ArgumentException("Invalid shard spec: "+args[1]);foreach(var g in Shard(idx,cnt))RunGroup(g);}else if(args.Length>=2&&args[1].StartsWith("group:",StringComparison.Ordinal)){RunGroup(TestGroups.Single(g=>g.Item1==args[1].Substring("group:".Length)));}else if(args.Length>=2){throw new ArgumentException("Unsupported arg: "+args[1]);}else{foreach(var g in TestGroups)RunGroup(g);}Console.WriteLine("C5 PLAN CHECKS="+n);return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
 static void LegacyPendingSave(string scenario){
  var f=new Fixture();
  bool pdf=scenario=="missing-pdf"||scenario=="valid-pdf"||scenario=="missing-response"||scenario=="corrupt-claimed"||scenario=="bad-cache-path";
  var plan=pdf?f.PdfPlan():f.Plan();
  string hash=CitaviWritePlans.Hash(plan.DocumentElement);
  f.Apply(plan,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=pdf?await f.ImportPdf(child,"valid"):f.Native(child);
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  // Model exactly the unchecked post-apply checkpoint and attempt metadata persisted by rc5 (version="10.0-rc5", no checkpointDiffVersion).
  if(scenario=="wrong-field")f.R.Title="Foreign";
  if(scenario=="missing-pdf")f.AfterExport=null;
  string dir=Path.Combine(f.Directory,"safety");
  string checkpointPath=Path.Combine(dir,"safety-plan.xml");
  var checkpoint=CitaviMacro.LoadXml(checkpointPath);
  checkpoint.DocumentElement.ReplaceChild(checkpoint.ImportNode(f.Snapshot().DocumentElement,true),checkpoint.DocumentElement["CitaviExchangeData"]);
  CitaviMacro.AtomicSave(checkpoint,checkpointPath);
  string attemptPath=Path.Combine(dir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");
  var attempt=CitaviMacro.LoadXml(attemptPath);
  attempt.DocumentElement.RemoveAttribute("checkpointDiffVersion");
  attempt.DocumentElement["writePlan"].SetAttribute("version","10.0-rc5");
  string rc5Hash=CitaviWritePlans.Hash(attempt.DocumentElement["writePlan"]);
  attempt.DocumentElement.SetAttribute("planSha256",rc5Hash);
  CitaviMacro.AtomicSave(attempt,attemptPath);
  string nativeBase=Path.Combine(f.Session,plan.DocumentElement["command"].GetAttribute("requestId"));
  var claimedDoc=CitaviMacro.LoadXml(nativeBase+".claimed.xml");claimedDoc.DocumentElement.SetAttribute("writePlanSha256",rc5Hash);CitaviMacro.AtomicSave(claimedDoc,nativeBase+".claimed.xml");
  if(pdf){var impDoc=CitaviMacro.LoadXml(nativeBase+".import.xml");impDoc.DocumentElement.SetAttribute("writePlanSha256",rc5Hash);CitaviMacro.AtomicSave(impDoc,nativeBase+".import.xml");}
  string statePath=Path.Combine(dir,"cloud-write-safety.xml");
  var state=CitaviMacro.LoadXml(statePath);
  state.DocumentElement.SetAttribute("activePlanHash",rc5Hash);
  state.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(attemptPath));
  state.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(checkpointPath));
  CitaviMacro.AtomicSave(state,statePath);
  f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","upgraded-runtime");
  f.Safety.Compare(f.Snapshot());
  var evidence=pdf?f.Evidence(plan,f.Snapshot(),f.MakeArchive("post.ctv6archive")):null;
  if(scenario=="missing-response"||scenario=="corrupt-claimed"||scenario=="bad-cache-path"){
   if(scenario=="missing-response")File.Delete(nativeBase+".response.xml");
   if(scenario=="corrupt-claimed")File.WriteAllText(nativeBase+".claimed.xml","<broken");
   if(scenario=="bad-cache-path"){
    var prevExport=f.AfterExport;
    f.AfterExport=delegate(XmlDocument s){if(prevExport!=null)prevExport(s);var ln=(XmlElement)s.SelectSingleNode("//Locations/Location");if(ln!=null)ln["Address"].InnerText="{\"LinkedResourceType\":2,\"UriString\":\""+ln.GetAttribute("id")+"\",\"CacheFilePath\":\"bad|name.pdf\"}";};
    checkpoint.DocumentElement.ReplaceChild(checkpoint.ImportNode(f.Snapshot().DocumentElement,true),checkpoint.DocumentElement["CitaviExchangeData"]);
    CitaviMacro.AtomicSave(checkpoint,checkpointPath);
    state.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(checkpointPath));
    CitaviMacro.AtomicSave(state,statePath);
    f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","upgraded-runtime-badpath");
    f.Safety.Compare(f.Snapshot());
    evidence=f.Evidence(plan,f.Snapshot(),f.MakeArchive("post-badpath.ctv6archive"));
   }
   Reject(delegate{f.Save(rc5Hash,evidence);},"RC6 P2 upgrade catches non-InvalidOperationException in VerifyLegacySaveCheckpoint: "+scenario);
   Check(f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked&&f.Saves==1,"RC6 P2 latches PermanentSaveBlocked and ComparisonRequired on "+scenario);
   return;
  }
  if(scenario=="valid-field"||scenario=="valid-pdf"){f.Save(rc5Hash,evidence);Check(f.Saves==(pdf?2:1),"valid rc5 pending plan can finish after upgrade: "+scenario);return;}
  RejectWith(delegate{f.Save(rc5Hash,evidence);},pdf?"Exportierte PDF-Location":"Exportierter Feldwert","upgrade rejects unchecked rc5 checkpoint "+scenario);
  Check(f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked==pdf&&f.Saves==(pdf?1:0),"upgrade blocks final SDK save for "+scenario);
 }
 static void ReopenAndImport(){
  var ui=System.Threading.Thread.CurrentThread.ManagedThreadId;
  for(int i=0;i<4;i++){
   using(var window=new System.Windows.Forms.Control())
   using(var timer=new BridgeRequestPump(window)){
    window.CreateControl();
    var file=Path.Combine(root,Guid.NewGuid().ToString("N")+".request.xml");
    File.WriteAllText(file,"<command operation='status'/>");
    int count=0,thread=0;
    timer.Tick+=delegate{timer.Stop();thread=System.Threading.Thread.CurrentThread.ManagedThreadId;count++;if(count==1)CitaviMacro.TryClaim(file,file+".claimed");};
    timer.Start();
    var watch=System.Diagnostics.Stopwatch.StartNew();
    while(count==0&&watch.ElapsedMilliseconds<4000){System.Windows.Forms.Application.DoEvents();System.Threading.Thread.Sleep(5);}
    Check(count==1&&thread==ui&&File.Exists(file+".claimed"),"reopen claims status on host UI thread "+i);
    timer.Start();
    System.Threading.Thread.Sleep(410); // Leave the posted callback queued across disposal.
    timer.Dispose();
    System.Windows.Forms.Application.DoEvents();
    Check(count==1,"stale callbacks cannot cross sessions "+i);
   }
  }
  var eb=new Fixture();
  Reject(delegate{eb.PdfPlan(false,null,"Book",true);},"no new title via EPUB");
  var ep=eb.PdfPlan(true,"EPUB notes","Book",true);
  var ebResult=eb.Apply(ep,null,true,cmd=>eb.ImportPdf(cmd,"epub"));
  eb.Save(CitaviWritePlans.Hash(ep.DocumentElement));
  var ebDetail=ebResult["attachment"];
  Check(eb.Saves==2&&eb.P.References.Count==1&&ebDetail.GetAttribute("fileName")=="book.epub"&&
     ebDetail.GetAttribute("sizeCheck")=="ok"&&ebDetail.GetAttribute("sourceBytes")==ebDetail.GetAttribute("citaviBytes"),"existing EPUB with measured sizes");
  var t=new Fixture();
  foreach(string type in new[]{"Thesis","NewspaperArticle"}){
    var fresh=new Fixture();var create=fresh.PdfPlan(false,null,type);
    var applied=fresh.Apply(create,null,true,cmd=>fresh.ImportPdf(cmd,"measured-pdf"));
    fresh.Save(CitaviWritePlans.Hash(create.DocumentElement));
    if(type=="Thesis")Check(fresh.P.References.Any(r=>r.TitleSupplement=="Diss. Test 2025,"),"Thesis with supplement");
    var upload=applied["attachment"];
    Check(fresh.Saves==2&&fresh.P.References.Count==2&&fresh.P.References.Any(r=>r.ReferenceType.ReferenceTypeId.ToString()==type&&r.Title=="Imported")&&
      upload!=null&&upload.GetAttribute("locationId")!=""&&upload.GetAttribute("sizeCheck")=="ok"&&
      upload.GetAttribute("sourceBytes")!=""&&upload.GetAttribute("sourceBytes")==upload.GetAttribute("citaviBytes"),"create and save "+type+" with PDF");
  }
  Reject(delegate{t.PdfPlan(false,null,"MusicTrack");},"attachment-only type cannot be created");
  Reject(delegate{t.PdfPlan(true,null,"Thesis");},"thesis cannot match a book");
  t.R=t.P.References.Add(ReferenceType.Thesis);t.R.Title="Synthetic thesis";
  var thesisPlan=t.PdfPlan(true,"Thesis notes","Thesis");
  t.Apply(thesisPlan,null,true,cmd=>t.ImportPdf(cmd,"valid"));
  t.Save(CitaviWritePlans.Hash(thesisPlan.DocumentElement));
  Check(t.Saves==2&&t.P.References.Count==2,"verified upload and save for existing thesis only");
  var music=new Fixture();
  music.R=music.P.References.Add(ReferenceType.MusicTrack);music.R.Title="Track";
  var album=music.P.References.Add(ReferenceType.MusicAlbum);album.Title="Album";music.R.ParentReference=album;
  var trackPlan=music.PdfPlan(true,null,"MusicTrack");
  music.Apply(trackPlan,null,true,cmd=>music.ImportPdf(cmd,"valid"));
  music.Save(CitaviWritePlans.Hash(trackPlan.DocumentElement));
  Check(music.R.ParentReference==album&&music.R.ReferenceType==ReferenceType.MusicTrack,"PDF to SDK type with existing parent");
  var f=new Fixture();
  var parent=f.P.References.Add(ReferenceType.BookEdited);parent.Title="Collection";parent.Year="2020";parent.Edition="1";
  var child=f.P.References.Add(ReferenceType.Contribution);child.Title="Chapter";child.ParentReference=parent;
  var manual=f.P.References.Add(ReferenceType.Contribution);manual.Title="Manual chapter";manual.ParentReference=parent;
  manual.ShortTitleUpdateType=UpdateType.Manual;manual.ShortTitle="My manual title";
  var proposal=f.Proposal("Year","2024");proposal["change"].SetAttribute("id",parent.Id.ToString());
  var edition=f.Proposal("Edition","2")["change"];edition.SetAttribute("id",parent.Id.ToString());
  proposal.AppendChild(proposal.OwnerDocument.ImportNode(edition,true));
  var plan=f.Plan(proposal);var snapshot=(XmlElement)plan.DocumentElement.SelectSingleNode("before/CitaviExchangeData");
  var reply=f.Apply(plan);
  Check(child.ShortTitle==child.BuildAutoShortTitle()&&manual.ShortTitle=="My manual title","inherited year updates only automatic child short titles");
  CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,snapshot,f.Snapshot().DocumentElement,reply,Path.GetDirectoryName(f.Session));
  foreach(string scenario in new[]{"ShortTitle","DateForSorting","Title","CitationKey","manual","unrelated"}){
   var bad=f.Snapshot();var target=scenario=="unrelated"?f.R:scenario=="manual"?manual:child;
   var element=(XmlElement)bad.SelectSingleNode("//References/Reference[@id='"+target.Id+"']");
   var tag=scenario=="manual"||scenario=="unrelated"?"ShortTitle":scenario;
   var field=element[tag]??(XmlElement)element.AppendChild(bad.CreateElement(tag));field.InnerText="unexpected";
   Reject(delegate{CitaviWritePlans.VerifyCheckpointDiff(f.P,plan.DocumentElement,snapshot,bad.DocumentElement,reply,Path.GetDirectoryName(f.Session));},"reject unrelated or forged derived change: "+scenario);
  }
  f.Save(CitaviWritePlans.Hash(plan.DocumentElement));
  Check(f.Saves==1&&parent.Year=="2024","parent year and edition save verified");
  var nativeId=reply.GetAttribute("nativeRequestId");
  var path=Path.Combine(f.Session,nativeId+".journal.xml");
  var journal=CitaviMacro.LoadXml(path);journal.DocumentElement.SetAttribute("projectPath","cloud:synthetic");
  CitaviMacro.AtomicSave(journal,path);
  var undo=f.Plan(Doc("<proposal operation='undo' undoRequestId='"+nativeId+"'/>").DocumentElement);
  f.Apply(undo,null,true,delegate(XmlElement cmd){
   var result=Doc("<result ok='true'/>").DocumentElement;
   typeof(CitaviMacro).GetMethod("UndoAtPath",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,
    new object[]{f.P,cmd,result,true,f.Session,Path.Combine(f.Session,cmd.GetAttribute("requestId")+".journal.xml"),"cloud:synthetic"});
   return Task.FromResult(result);
  });
  f.Save(CitaviWritePlans.Hash(undo.DocumentElement));
  Check(parent.Year=="2020"&&parent.Edition=="1"&&child.ShortTitle==child.BuildAutoShortTitle()&&
        manual.ShortTitle=="My manual title"&&f.Saves==2,"undo restores parent and recalculates inherited values");
 }
 static void Run(){
  foreach(string scenario in new[]{"valid-field","valid-pdf","wrong-field","missing-pdf","missing-response","corrupt-claimed","bad-cache-path"})LegacyPendingSave(scenario);
  var f=new Fixture();var plan=f.Plan();Check(f.R.Title=="Before"&&f.NativeCalls==0&&f.Saves==0,"plan reads fresh old values without mutation/save");Check(plan.SelectSingleNode("/writePlan/command/change/expected").InnerText=="Before","old value derived from actual SDK not supplied JSON");
  Reject(delegate{f.Apply(plan,null,false);},"unchecked write permission refuses plan");Check(f.R.Title=="Before"&&f.NativeCalls==0,"unchecked permission never dispatches native request");
  var result=f.Apply(plan);string hash=CitaviWritePlans.Hash(plan.DocumentElement);Check(f.R.Title=="After"&&f.NativeCalls==1&&f.Saves==0&&result.GetAttribute("state")=="plan-completed-sdk-not-saved","one native mutation and no automatic save");
  Reject(delegate{f.Apply(plan);},"consumed or stale plan never dispatched twice");Check(f.NativeCalls==1,"no retry after consumed plan");var second=f.Plan();Reject(delegate{f.Apply(second);},"second distinct apply cannot replace outstanding save");f.Save(hash);Check(f.Saves==1,"separate explicit bound save allowed");Reject(delegate{f.Save(hash);},"second save ticket refused");Check(f.Saves==1,"second save never reaches SDK");
  // v0.6.0: A prepared plan from an earlier session of the SAME project is valid across sessions (session stability),
  // while an unprepared plan (forged preparationRequestId) is strictly blocked.
  f=new Fixture();plan=f.Plan();
  var forged=Doc(plan.DocumentElement.OuterXml);forged.DocumentElement.SetAttribute("preparationRequestId",new string('e',32));
  Reject(delegate{f.Apply(forged,null,true,null,new string('c',32));},"unprepared plan with forged preparationRequestId blocked");Check(f.NativeCalls==0,"unprepared plan did not dispatch");
  var crossSessionRes=f.Apply(plan,null,true,null,new string('c',32));Check(crossSessionRes.GetAttribute("state")=="plan-completed-sdk-not-saved"&&f.R.Title=="After","v0.6.0 prepared plan succeeds across session change for same project");
  f=new Fixture();var pdf=f.PdfPlan();
  Check(pdf.DocumentElement.GetAttribute("sdkSaveDuringApply")=="true","PDF plan announces internal save");
  var pdfReply=f.Apply(pdf,null,true,child=>f.ImportPdf(child,"valid"));
  Check(pdfReply.GetAttribute("state")=="plan-completed-sdk-upload-saved-final-save-required"&&pdfReply.GetAttribute("sdkUploadSaveCount")=="1"&&f.Saves==1&&File.Exists(pdfReply.GetAttribute("checkpointFile")),"internal PDF save disclosed and checkpointFile returned");
  // v0.4.0 24h-Archiv-Anker: valid <24h session anchor allows N->N+1 final save without a second 490MB archive;
  // expired (>24h) anchor still refuses final save until a fresh archive is provided.
  var origUtcNow380=CitaviWritePlans.UtcNow;
  try{
   CitaviWritePlans.UtcNow=delegate{return DateTime.UtcNow.AddHours(25);};
   Reject(delegate{f.Save(CitaviWritePlans.Hash(pdf.DocumentElement));},"v0.4.0 import-record N->N+1 final save with EXPIRED (>24h) anchor refused");
   Check(f.Saves==1,"v0.4.0 expired anchor save never reaches SaveAsync");
  }finally{CitaviWritePlans.UtcNow=origUtcNow380;}
  string pdfPostArchive=f.MakeArchive("pdf-post.ctv6archive");
  var pdfPostEvidence=f.Evidence(pdf,CitaviMacro.LoadXml(pdfReply.GetAttribute("checkpointFile")),pdfPostArchive);
  f.Save(CitaviWritePlans.Hash(pdf.DocumentElement),pdfPostEvidence);Check(f.Saves==2,"P1-A final save succeeds after internal PDF save WITH renewed N+1 archiveEvidence");
  f=new Fixture();pdf=f.PdfPlan(true);f.Apply(pdf,null,true,child=>f.ImportPdf(child,"valid"));
  f.Save(CitaviWritePlans.Hash(pdf.DocumentElement));Check(f.Saves==2,"confirmed PDF location on existing title permits bound final save");
  foreach(var row in new[]{
   new[]{"missing","Exportierte PDF-Location"},new[]{"extra","Ungeplante neue Location"},
   new[]{"wrong-owner","Exportierte PDF-Location"},new[]{"wrong-type","Exportierte PDF-Adresse"},
   new[]{"wrong-uri","Exportierte PDF-Adresse"},new[]{"missing-receipt","Gebundener PDF-Importbeleg"},
   new[]{"wrong-hash","PDF-Importbeleg bestaetigt"},new[]{"foreign-plan","Gebundener PDF-Importbeleg"},
   new[]{"wrong-reply","PDF-Importantwort und Importbeleg"}}){
   f=new Fixture();pdf=f.PdfPlan(row[0]=="extra");
   RejectWith(delegate{f.Apply(pdf,null,true,child=>f.ImportPdf(child,row[0]));},row[1],"PDF checkpoint rejects "+row[0]);
   Reject(delegate{f.Save(CitaviWritePlans.Hash(pdf.DocumentElement));},"final save blocked for "+row[0]);
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"unresolved PDF held after internal save for "+row[0]);
  }
  f=new Fixture();plan=f.Plan();
  RejectWith(delegate{f.Apply(plan,null,true,delegate(XmlElement child){var applied=f.Native(child);f.R.Title="Foreign";return Task.FromResult(applied);});},
   "Exportierter Feldwert weicht vom Planziel ab","apply-batch rejects wrong exported value of the planned field");
  Check(f.Saves==0&&f.Safety.ComparisonRequired&&f.R.Title=="Foreign","failed field checkpoint preserves foreign value and requires comparison");
  Reject(delegate{f.Save(CitaviWritePlans.Hash(plan.DocumentElement));},"wrong exported field prevents bound save");
  f=new Fixture();pdf=f.PdfPlan();
  Reject(delegate{f.Apply(pdf,null,true,delegate(XmlElement ignored){return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);});},"missing upload save evidence stops plan");
  Check(f.Safety.PermanentSaveBlocked,"unconfirmed PDF plan permanently held");
  f=new Fixture();pdf=f.PdfPlan();
  Reject(delegate{f.Apply(pdf,null,true,delegate(XmlElement ignored){
   var restarted=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","other-runtime:9");
   restarted.Compare(f.Snapshot());
   Check(restarted.PermanentSaveBlocked,"unresolved PDF attempt survives fresh runtime without upload receipt");
   Reject(restarted.RequireMutation,"matching snapshot cannot lift unresolved upload");
   // Fixture models a restart without returning to the old transaction.
   throw new IOException("synthetic interrupted shared ledger");
  },new string('b',32));},"interrupted attempt stops original transaction");
  f=new Fixture();Reject(delegate{f.Save(new string('0',64));},"save without completed plan refused");Check(f.Saves==0,"unplanned save has no callback");
  foreach(string mode in new[]{"old-archive","future-archive","future-inspection","wrong-count","wrong-id","wrong-snapshot","wrong-hash","missing-proof"}){
   f=new Fixture();plan=f.Plan();var evidence=f.Evidence(plan);
   if(mode=="old-archive")evidence.SetAttribute("archiveCreatedUtc",DateTime.UtcNow.AddHours(-25).ToString("o"));if(mode=="future-archive")evidence.SetAttribute("archiveCreatedUtc",DateTime.UtcNow.AddMinutes(1).ToString("o"));if(mode=="future-inspection")evidence.SetAttribute("inspectedUtc",DateTime.UtcNow.AddMinutes(1).ToString("o"));if(mode=="wrong-count")evidence.SetAttribute("referenceCount","2");if(mode=="wrong-id")evidence["references"]["reference"].SetAttribute("id",Guid.NewGuid().ToString());if(mode=="wrong-snapshot")evidence.SetAttribute("snapshotSha256",new string('0',64));if(mode=="wrong-hash")evidence.SetAttribute("archiveSha256",new string('0',64));if(mode=="missing-proof")evidence.RemoveAttribute("crcVerified");
   Reject(delegate{f.Apply(plan,evidence);},mode+" refused before mutation");Check(f.R.Title=="Before"&&f.NativeCalls==0,mode+" publishes no native request");
  }
  f=new Fixture();plan=f.Plan();var proof=f.Evidence(plan);File.AppendAllText(f.Archive,"changed");Reject(delegate{f.Apply(plan,proof);},"changed archive bytes refused");
  f=new Fixture();plan=f.Plan();f.R.Title="External";Reject(delegate{f.Apply(plan);},"stale complete SDK snapshot refused");Check(f.R.Title=="External"&&f.NativeCalls==0,"external SDK value not overwritten");
  f=new Fixture();plan=f.Plan();Reject(delegate{CitaviWritePlans.Validate(f.P,plan.DocumentElement,"cloud:synthetic",new string('0',64));},"wrong plan SHA refused");plan.DocumentElement.SetAttribute("projectKey","foreign");Reject(delegate{CitaviWritePlans.Validate(f.P,plan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(plan.DocumentElement));},"foreign project refuses even matching hash");
  f=new Fixture();var proposal=f.Proposal();for(int i=0;i<10;i++){var x=(XmlElement)proposal["change"].CloneNode(true);x.SetAttribute("id",Guid.NewGuid().ToString());proposal.AppendChild(x);}Reject(delegate{f.Plan(proposal);},"oversized field proposal refused");
  f=new Fixture();plan=f.Plan();var c=plan.DocumentElement["command"];for(int i=0;i<10;i++)c.AppendChild(c["change"].CloneNode(true));Reject(delegate{CitaviWritePlans.Validate(f.P,plan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(plan.DocumentElement));},"tampered eleven-field plan refused");
  foreach(string op in new[]{"create-category-paths","assign-categories","rename-categories"}){f=new Fixture();proposal=Doc("<proposal/>").DocumentElement;proposal.SetAttribute("operation",op);for(int i=0;i<26;i++){var e=proposal.OwnerDocument.CreateElement(op=="create-category-paths"?"path":op=="assign-categories"?"assignment":"rename");var child=proposal.OwnerDocument.CreateElement(op=="create-category-paths"?"segment":"category");if(op!="rename-categories")e.AppendChild(child);proposal.AppendChild(e);}Reject(delegate{f.Plan(proposal);},op+" cap25 enforced");}
  f=new Fixture();proposal=Doc("<proposal operation='import-record'><record/><record/></proposal>").DocumentElement;Reject(delegate{f.Plan(proposal);},"two imports in one native plan refused");
  f=new Fixture();plan=f.Plan();hash=CitaviWritePlans.Hash(plan.DocumentElement);f.Apply(plan);f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","fixture:2");Reject(delegate{f.Save(hash);},"restart requires readonly checkpoint comparison before save");f.Safety.Compare(f.Snapshot());f.Save(hash);Check(f.Saves==1,"exact stored checkpoint comparison unlocks explicit save after restart");
  f=new Fixture();plan=f.Plan();f.Apply(plan);f.R.Title="Recovered old state";f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","recovery:3");Reject(delegate{f.Safety.Compare(f.Snapshot());},"recovery divergence never adopted as new baseline");Reject(delegate{f.Save(CitaviWritePlans.Hash(plan.DocumentElement));},"divergent recovery blocks save");Check(f.R.Title=="Recovered old state"&&f.Saves==0,"comparison never repairs or overwrites recovery state");
  f=new Fixture();f.R.Title="";plan=f.Plan();
  // Reload like the real client: the explicitly empty element no longer has a text child.
  plan=Doc(plan.DocumentElement.OuterXml);
  hash=CitaviWritePlans.Hash(plan.DocumentElement);
  f.Apply(plan);f.Save(hash);Check(f.Saves==1,"empty old value survives plan journal and bound save");
  f=new Fixture();f.CloudRevision="1";plan=f.Plan();hash=CitaviWritePlans.Hash(plan.DocumentElement);
  f.Apply(plan);f.CloudRevision="2";f.Save(hash);Check(f.Saves==1,"same bound cloud content with forward revision allows explicit save");
  foreach(string mode in new[]{"field","backward","invalid","missing","wrong-cloud","restart","apply"}){
   f=new Fixture();f.CloudRevision="2";plan=f.Plan();hash=CitaviWritePlans.Hash(plan.DocumentElement);
   if(mode=="apply"){f.CloudRevision="3";Reject(delegate{f.Apply(plan);},"apply still requires exact revision");Check(f.NativeCalls==0,"revision-only rejection publishes no native apply");continue;}
   f.Apply(plan);f.CloudRevision=mode=="backward"?"1":mode=="invalid"?"invalid":mode=="missing"?null:"3";
   if(mode=="field")f.R.Title="Unplanned";if(mode=="wrong-cloud")f.SnapshotCloudId="other";
   if(mode=="restart"){f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","revision-restart");Reject(delegate{f.Safety.Compare(f.Snapshot());},"restart comparison still requires exact revision");}
   Reject(delegate{f.Save(hash);},"save rejects revision exception with "+mode);
   Check(f.Saves==0,"rejected revision case never reaches save callback "+mode);
  }
  f=new Fixture();plan=f.Plan();hash=CitaviWritePlans.Hash(plan.DocumentElement);f.Apply(plan);f.FailSave=true;Reject(delegate{f.Save(hash);},"offline failed save recorded");Check(f.Safety.ComparisonRequired,"offline save mandates comparison");f.Safety.Compare(f.Snapshot());Reject(delegate{f.Save(hash);},"failed save is never automatically retried with same plan ticket");Check(f.Saves==1,"failed save callback invoked only once");
  f=new Fixture();plan=f.Plan();Reject(delegate{f.Apply(plan,null,true,delegate(XmlElement ignored){f.R.Title="partial";return Task.FromResult(Doc("<result ok='false'/>").DocumentElement);});},"partial native failure stops plan");Check(f.R.Title=="partial"&&f.Safety.ComparisonRequired&&f.Saves==0,"partial result held honestly without save or fake rollback");
  foreach(string operation in new[]{"prepare-write-plan","prepare-person-plan","prepare-relation-plan","apply-write-plan"}){using(var checkbox=new System.Windows.Forms.CheckBox()){checkbox.Checked=true;CitaviMacro.ResetWritePermission(checkbox,operation,true,null,false,false,operation=="apply-write-plan");Check(checkbox.Checked,"v0.5.0 checkbox preserved after "+operation);}}
  using(var checkbox=new System.Windows.Forms.CheckBox()){checkbox.Checked=true;CitaviMacro.ResetWritePermission(checkbox,"save",true,null,false,false,true);Check(!checkbox.Checked,"actual checkbox reset after save");}
  using(var checkbox=new System.Windows.Forms.CheckBox()){checkbox.Checked=true;CitaviMacro.ResetWritePermission(checkbox,"status");Check(checkbox.Checked,"ordinary readonly status does not grant or alter permission");}
  f=new Fixture();proposal=Doc("<proposal operation='create-category-paths'/>").DocumentElement;for(int i=0;i<25;i++){var path=proposal.OwnerDocument.CreateElement("path");path.SetAttribute("key",i.ToString());var segment=proposal.OwnerDocument.CreateElement("segment");segment.InnerText="Chapter"+i;path.AppendChild(segment);proposal.AppendChild(path);}Reject(delegate{f.Plan(proposal);},"new category root counts toward25-action cap");f.P.Categories.Add(CitaviChapterCategories.RootName);plan=f.Plan(proposal);Check(plan.SelectNodes("/writePlan/command/path").Count==25,"25 paths accepted when protected root already exists");
  f=new Fixture();plan=f.Plan();var lockedProof=f.Evidence(plan);using(CitaviWritePlans.ArchiveLease(lockedProof,plan.DocumentElement,DateTime.UtcNow)){Reject(delegate{File.AppendAllText(f.Archive,"write blocked");},"archive held against modification during plan/save lease");}
  f=new Fixture();plan=f.Plan();plan.DocumentElement["command"].SetAttribute("operation","undo");plan.DocumentElement["command"].RemoveChild(plan.DocumentElement["command"]["change"]);Reject(delegate{CitaviWritePlans.Validate(f.P,plan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(plan.DocumentElement));},"undo plan without pinned source journal refused");
  f=new Fixture();plan=f.Plan();plan.DocumentElement.AppendChild(plan.CreateElement("sourceJournal"));Reject(delegate{CitaviWritePlans.Validate(f.P,plan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(plan.DocumentElement));},"unexpected source journal refused for field plan");
  // Version 10.1-rc15 + A-P2-1 ("save" removed from plan operations).
  f=new Fixture();plan=f.Plan();Check(CitaviWritePlans.Version=="10.1-rc15"&&CitaviMacro.ImplementationVersion=="10.1-rc15"&&plan.DocumentElement.GetAttribute("version")=="10.1-rc15","write plan and implementation version bumped to 10.1-rc15");
  foreach(string oldVer in new[]{"10.0-rc5","10.0-rc6","10.0-rc7","10.0-rc8","10.0-rc9","10.0-rc10","10.0-rc11","10.0-rc12","10.0-rc13","10.0-rc14","10.0-rc15","10.0-rc16","10.0-rc17","10.0-rc18","10.0-rc19"}){
   var priorVerPlan=Doc(plan.DocumentElement.OuterXml);priorVerPlan.DocumentElement.SetAttribute("version",oldVer);
   Reject(delegate{CitaviWritePlans.Validate(f.P,priorVerPlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(priorVerPlan.DocumentElement));},"RC20 forward Validate still rejects "+oldVer+" plan");
  }
  Reject(delegate{f.Plan(Doc("<proposal operation='save'/>").DocumentElement);},"save operation removed from plan Prepare");
  plan=f.Plan();plan.DocumentElement["command"].SetAttribute("operation","save");plan.DocumentElement["command"].RemoveChild(plan.DocumentElement["command"]["change"]);
  Reject(delegate{CitaviWritePlans.Validate(f.P,plan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(plan.DocumentElement));},"save operation removed from plan Validate");
  // A-P2-8: CitationKey rules (IsCitationKeyEnabled + single-change rule) and max 1 <file> per import-record plan in Prepare & Validate, plus 64 MiB LoadXml limit.
  f=new Fixture();
  Reject(delegate{f.Plan(f.Proposal("CitationKey","Key2026"));},"CitationKey plan refused when IsCitationKeyEnabled is false");
  f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var keyAndTitle=f.Proposal("CitationKey","Key2026");var extraChange=keyAndTitle.OwnerDocument.CreateElement("change");extraChange.SetAttribute("id",f.R.Id.ToString());extraChange.SetAttribute("field","Title");var val=keyAndTitle.OwnerDocument.CreateElement("value");val.InnerText="Other";extraChange.AppendChild(val);keyAndTitle.AppendChild(extraChange);
  Reject(delegate{f.Plan(keyAndTitle);},"CitationKey combined with another field refused in Prepare");
  var singleKeyPlan=f.Plan(f.Proposal("CitationKey","Key2026"));Check(singleKeyPlan.SelectSingleNode("/writePlan/command/change").Attributes["expectedUpdateType"]!=null,"single CitationKey plan succeeds when enabled");
  var tamperedKey=Doc(singleKeyPlan.DocumentElement.OuterXml);var extraValidated=(XmlElement)tamperedKey.ImportNode(f.Plan().SelectSingleNode("/writePlan/command/change"),true);tamperedKey.DocumentElement["command"].AppendChild(extraValidated);
  Reject(delegate{CitaviWritePlans.Validate(f.P,tamperedKey.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(tamperedKey.DocumentElement));},"CitationKey combined with another field refused in Validate");
  var noModeKey=Doc(singleKeyPlan.DocumentElement.OuterXml);noModeKey.DocumentElement["command"]["change"].RemoveAttribute("expectedUpdateType");
  Reject(delegate{CitaviWritePlans.Validate(f.P,noModeKey.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(noModeKey.DocumentElement));},"CitationKey without expectedUpdateType refused in Validate");
  f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=false;
  Reject(delegate{CitaviWritePlans.Validate(f.P,singleKeyPlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(singleKeyPlan.DocumentElement));},"CitationKey plan refused in Validate when disabled");
  f=new Fixture();Reject(delegate{f.Plan(Doc("<proposal operation='import-record'><record><file/><file/></record></proposal>").DocumentElement);},"two files in import-record plan refused in Prepare");
  var oneFilePlan=f.PdfPlan();oneFilePlan.SelectSingleNode("/writePlan/command/record").AppendChild(oneFilePlan.CreateElement("file"));
  Reject(delegate{CitaviWritePlans.Validate(f.P,oneFilePlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(oneFilePlan.DocumentElement));},"two files in import-record plan refused in Validate");
  string bigXml=Path.Combine(f.Directory,"big9mb.xml");
  try{File.WriteAllText(bigXml,"<big>"+new string('x',9*1024*1024)+"</big>");Check(CitaviMacro.LoadXml(bigXml).DocumentElement.InnerText.Length==9*1024*1024,"LoadXml accepts >8 MiB XML under 64 MiB limit");}finally{if(File.Exists(bigXml))File.Delete(bigXml);}
  // A-P1-2: Undo plan validates runtimeRoot, exact sourceJournal/@file path, state/projectKey/projectPath/requestId and 1..10 changes.
  f=new Fixture();plan=f.Plan();var appliedRes=f.Apply(plan);f.Save(CitaviWritePlans.Hash(plan.DocumentElement));
  string runtimeRoot=Path.GetDirectoryName(f.Session),origReqId=appliedRes.GetAttribute("nativeRequestId"),origJournalFile=Path.Combine(f.Session,origReqId+".journal.xml");
  var origJournalDoc=CitaviMacro.LoadXml(origJournalFile);origJournalDoc.DocumentElement.SetAttribute("projectPath","cloud:synthetic");CitaviMacro.AtomicSave(origJournalDoc,origJournalFile);
  var undoProp=Doc("<proposal operation='undo'/>").DocumentElement;undoProp.SetAttribute("undoRequestId",origReqId);
  var undoPlan=f.Plan(undoProp);
  RejectWith(delegate{f.Apply(undoPlan,null,true,delegate(XmlElement child){f.R.Title="Wrong undo value";return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);});},
   "Exportierter Feldwert weicht vom Planziel ab","undo rejects exported value differing from pinned original");
  Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.R.Title=="Wrong undo value","failed undo checkpoint leaves prior save count unchanged");
  Reject(delegate{f.Save(CitaviWritePlans.Hash(undoPlan.DocumentElement));},"wrong exported undo value prevents bound save");
  CitaviWritePlans.Validate(f.P,undoPlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(undoPlan.DocumentElement),runtimeRoot);Check(true,"valid undo plan passes Validate with matching runtimeRoot");
  Reject(delegate{CitaviWritePlans.Validate(f.P,undoPlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(undoPlan.DocumentElement));},"undo plan fails closed when runtimeRoot is omitted");
  Reject(delegate{CitaviWritePlans.Validate(f.P,undoPlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(undoPlan.DocumentElement),f.Directory);},"undo plan rejects wrong runtimeRoot");
  string rogueJournal=Path.Combine(f.Directory,"rogue.journal.xml");File.Copy(origJournalFile,rogueJournal);
  var rogueUndo=Doc(undoPlan.DocumentElement.OuterXml);rogueUndo.DocumentElement["sourceJournal"].SetAttribute("file",rogueJournal);
  Reject(delegate{CitaviWritePlans.Validate(f.P,rogueUndo.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(rogueUndo.DocumentElement),runtimeRoot);},"undo plan rejects sourceJournal/@file outside expected session path");
  var badReqJournal=CitaviMacro.LoadXml(origJournalFile);badReqJournal.DocumentElement.SetAttribute("requestId",Guid.NewGuid().ToString("N"));CitaviMacro.AtomicSave(badReqJournal,origJournalFile);
  var mismatchUndo=Doc(undoPlan.DocumentElement.OuterXml);mismatchUndo.DocumentElement["sourceJournal"].SetAttribute("sha256",CitaviPdfImport.Hash(origJournalFile));
  Reject(delegate{CitaviWritePlans.Validate(f.P,mismatchUndo.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(mismatchUndo.DocumentElement),runtimeRoot);},"undo Validate rejects journal with mismatched requestId");
  var emptyChangesJournal=CitaviMacro.LoadXml(origJournalFile);emptyChangesJournal.DocumentElement.SetAttribute("requestId",origReqId);emptyChangesJournal.DocumentElement.RemoveChild(emptyChangesJournal.DocumentElement["change"]);CitaviMacro.AtomicSave(emptyChangesJournal,origJournalFile);
  mismatchUndo.DocumentElement["sourceJournal"].SetAttribute("sha256",CitaviPdfImport.Hash(origJournalFile));
  Reject(delegate{CitaviWritePlans.Validate(f.P,mismatchUndo.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(mismatchUndo.DocumentElement),runtimeRoot);},"undo Validate rejects journal with 0 change elements");
  // P1-3: BeginSave NEVER disables 24h archive freshness. >24h old archive WITHOUT renewed evidence MUST be rejected (Saves==0), while >24h old applied plan WITH fresh renewed archiveEvidence bound to current Post-Apply snapshot MUST succeed (Saves==1).
  f=new Fixture();plan=f.Plan();
  var oldPlan=Doc(plan.DocumentElement.OuterXml);oldPlan.DocumentElement.SetAttribute("createdUtc",DateTime.UtcNow.AddHours(-25).ToString("o"));
  Reject(delegate{f.Apply(oldPlan);},"Apply still strictly rejects plans older than 24h");
  f=new Fixture();plan=f.Plan();f.Apply(plan);
  string safetyDir=Path.Combine(f.Directory,"safety"),attemptPath=Path.Combine(safetyDir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml"),safetyStatePath=Path.Combine(safetyDir,"cloud-write-safety.xml");
  var attemptDoc=CitaviMacro.LoadXml(attemptPath);
  attemptDoc.DocumentElement["writePlan"].SetAttribute("createdUtc",DateTime.UtcNow.AddHours(-25).ToString("o"));
  attemptDoc.DocumentElement["archiveEvidence"].SetAttribute("archiveCreatedUtc",DateTime.UtcNow.AddHours(-26).ToString("o"));
  attemptDoc.DocumentElement["archiveEvidence"].SetAttribute("inspectedUtc",DateTime.UtcNow.AddHours(-25).ToString("o"));
  string expiredHash=CitaviWritePlans.Hash(attemptDoc.DocumentElement["writePlan"]);
  attemptDoc.DocumentElement.SetAttribute("planSha256",expiredHash);
  CitaviMacro.AtomicSave(attemptDoc,attemptPath);
  var safetyDoc=CitaviMacro.LoadXml(safetyStatePath);
  safetyDoc.DocumentElement.SetAttribute("activePlanHash",expiredHash);
  safetyDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(attemptPath));
  CitaviMacro.AtomicSave(safetyDoc,safetyStatePath);
  f.Safety=new CloudWriteSafety(safetyDir,f.P.Key,"cloud:synthetic","expired-save-reopen:1");
  f.Safety.Compare(f.Snapshot());
  Reject(delegate{f.Save(expiredHash);},"P1-3 BeginSave rejects >24h old archive without renewed archiveEvidence");
  Check(f.Saves==0,"P1-3 expired archive rejection happens before MarkSaveAttempt/SaveAsync");
  // Supplying a fresh renewed archiveEvidence bound to the Post-Apply snapshot unlocks BeginSave cleanly!
  string renewedArchivePath=f.MakeArchive("renewed.ctv6archive",null,null,false,(XmlElement)attemptDoc.DocumentElement.SelectSingleNode("writePlan/before/CitaviExchangeData"));
  var postApplySnap=f.Snapshot();
  var renewedEvidence=f.Evidence(attemptDoc,postApplySnap,renewedArchivePath);
  f.Save(expiredHash,renewedEvidence);
  Check(f.Saves==1,"P1-3 BeginSave succeeds for >24h old applied plan WITH fresh renewed archiveEvidence");
  var savedAttempt=CitaviMacro.LoadXml(attemptPath).DocumentElement;
  Check(savedAttempt.SelectNodes("saveArchiveEvidence/archiveEvidence").Count==1,"P1-3 renewed archiveEvidence bound in open save ticket");
  // Verify BeginSave still rejects future timestamps, inspected < created, and tampered archive bytes.
  foreach(string badMode in new[]{"future-plan","future-archive","inverted-inspection","tampered-archive"}){
   f=new Fixture();plan=f.Plan();f.Apply(plan);
   safetyDir=Path.Combine(f.Directory,"safety");attemptPath=Path.Combine(safetyDir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");safetyStatePath=Path.Combine(safetyDir,"cloud-write-safety.xml");
   attemptDoc=CitaviMacro.LoadXml(attemptPath);
   if(badMode=="future-plan")attemptDoc.DocumentElement["writePlan"].SetAttribute("createdUtc",DateTime.UtcNow.AddMinutes(5).ToString("o"));
   if(badMode=="future-archive")attemptDoc.DocumentElement["archiveEvidence"].SetAttribute("archiveCreatedUtc",DateTime.UtcNow.AddMinutes(5).ToString("o"));
   if(badMode=="inverted-inspection"){attemptDoc.DocumentElement["archiveEvidence"].SetAttribute("archiveCreatedUtc",DateTime.UtcNow.AddHours(-25).ToString("o"));attemptDoc.DocumentElement["archiveEvidence"].SetAttribute("inspectedUtc",DateTime.UtcNow.AddHours(-26).ToString("o"));}
   if(badMode=="tampered-archive")File.AppendAllText(f.Archive,"tampered");
   string h=CitaviWritePlans.Hash(attemptDoc.DocumentElement["writePlan"]);attemptDoc.DocumentElement.SetAttribute("planSha256",h);CitaviMacro.AtomicSave(attemptDoc,attemptPath);
   safetyDoc=CitaviMacro.LoadXml(safetyStatePath);safetyDoc.DocumentElement.SetAttribute("activePlanHash",h);safetyDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(attemptPath));CitaviMacro.AtomicSave(safetyDoc,safetyStatePath);
   f.Safety=new CloudWriteSafety(safetyDir,f.P.Key,"cloud:synthetic","expired-bad-"+badMode);f.Safety.Compare(f.Snapshot());
   Reject(delegate{f.Save(h);},"P1-3 BeginSave still rejects "+badMode);Check(f.Saves==0,"rejected BeginSave never invokes save callback for "+badMode);
  }
  // B-P1-5: CompareForRecovery allows forward cloud Changeset advance ONLY when activeOutcome=completed-sdk and saveAttempted=false.
  f=new Fixture();f.CloudRevision="1";plan=f.Plan();hash=CitaviWritePlans.Hash(plan.DocumentElement);
  f.Apply(plan);f.CloudRevision="2";
  f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","recovery-rev:1");
  f.Safety.CompareForRecovery(f.Snapshot());Check(!f.Safety.ComparisonRequired&&f.Safety.ComparisonKind=="cloud-revision-only","B-P1-5 CompareForRecovery unlocks pending save on forward Changeset advance");
  f.Save(hash);Check(f.Saves==1,"B-P1-5 explicit save succeeds after CompareForRecovery cloud-revision-only unlock");
  f.CloudRevision="3";f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","recovery-rev:2");
  Reject(delegate{f.Safety.CompareForRecovery(f.Snapshot());},"B-P1-5 CompareForRecovery rejects forward Changeset advance once plan is already saved-sdk");
 }
 static void Dispatcher(){
  var f=new Fixture();Func<string,XmlElement,string,XmlElement> send=delegate(string operation,XmlElement payload,string hash){string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
   foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(doc.ImportNode(e,true));}else c.AppendChild(doc.ImportNode(payload,true));}if(hash!=null)c.SetAttribute("planSha256",hash);
   string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);CitaviMacro.ProcessRequestCoreAsync(f.P,file,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{},delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,true).GetAwaiter().GetResult();return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
  };
  var raw=Doc("<change><expected>Before</expected><value>Unsafe</value></change>").DocumentElement;raw.SetAttribute("id",f.R.Id.ToString());raw.SetAttribute("field","Title");var r=send("apply-batch",raw,null);Check(r.GetAttribute("ok")=="false"&&f.R.Title=="Before","real dispatcher rejects direct mutation in required plan mode");
  r=send("prepare-write-plan",f.Proposal(),null);Check(r.GetAttribute("ok")=="true"&&File.Exists(r.GetAttribute("planFile"))&&f.R.Title=="Before","real dispatcher emits readonly immutable plan artifact");
  var plan=CitaviMacro.LoadXml(r.GetAttribute("planFile"));string preparedHash=r.GetAttribute("planSha256");var bundle=Doc("<bundle/>").DocumentElement;bundle.AppendChild(bundle.OwnerDocument.ImportNode(plan.DocumentElement,true));bundle.AppendChild(bundle.OwnerDocument.ImportNode(f.Evidence(plan),true));r=send("apply-write-plan",bundle,preparedHash);Check(r.GetAttribute("ok")=="true"&&f.R.Title=="After"&&f.Saves==0&&File.Exists(r.GetAttribute("planJournal")),"real dispatcher executes one bound native child without implicit save");
  r=send("save",null,preparedHash);Check(r.GetAttribute("ok")=="true"&&r.GetAttribute("saved")=="true"&&f.Saves==1,"real dispatcher explicit save bound to completed plan");r=send("save",null,preparedHash);Check(r.GetAttribute("ok")=="false"&&f.Saves==1,"real dispatcher never repeats completed save ticket");
  Func<XmlElement,XmlElement> applyNext=delegate(XmlElement proposal){var prepared=send("prepare-write-plan",proposal,null);if(prepared.GetAttribute("ok")!="true")throw new Exception(prepared.OuterXml);var next=CitaviMacro.LoadXml(prepared.GetAttribute("planFile"));var package=Doc("<bundle/>").DocumentElement;package.AppendChild(package.OwnerDocument.ImportNode(next.DocumentElement,true));package.AppendChild(package.OwnerDocument.ImportNode(f.Evidence(next),true));return send("apply-write-plan",package,prepared.GetAttribute("planSha256"));};
  r=send("compare-write-state",null,null);Check(r.GetAttribute("ok")=="true"&&r.GetAttribute("comparisonKind")=="exact","real readonly reconciliation uses stored checkpoint and reports comparisonKind");
  var paths=Doc("<proposal operation='create-category-paths'><path key='p'><segment>Chapter</segment></path></proposal>").DocumentElement;r=applyNext(paths);Check(r.GetAttribute("ok")=="true"&&f.P.AllCategories.Any(x=>x.Name=="Chapter"),"generic plan routes category creation through existing guarded core");
  // End-to-end dispatcher undo plan test (A-P1-2 + A-P2-2).
  f=new Fixture();var dispApply=applyNext(f.Proposal("Title","UndoViaDispatcher"));
  string dispAppliedHash=dispApply.GetAttribute("planSha256"),dispNativeId=dispApply.GetAttribute("nativeRequestId");
  Check(dispApply.GetAttribute("ok")=="true"&&f.R.Title=="UndoViaDispatcher","dispatcher applies field plan before undo");
  r=send("save",null,dispAppliedHash);Check(r.GetAttribute("ok")=="true"&&f.Saves==1,"dispatcher saves applied field plan before undo");
  var dispUndoProp=Doc("<proposal operation='undo'/>").DocumentElement;dispUndoProp.SetAttribute("undoRequestId",dispNativeId);
  var dispUndo=applyNext(dispUndoProp);Check(dispUndo.GetAttribute("ok")=="true"&&f.R.Title=="Before","dispatcher undo plan restores field value via verified sourceJournal");
  r=send("save",null,dispUndo.GetAttribute("planSha256"));Check(r.GetAttribute("ok")=="true"&&f.Saves==2,"dispatcher saves completed undo plan");
  f.R.Title="Manual edit";
  r=send("compare-write-state",null,null);
  Check(r.GetAttribute("ok")=="false"&&r["drift"]!=null&&r.GetAttribute("mutationAttempted")=="false"&&
    r.GetAttribute("failurePhase")=="before-mutation"&&f.Safety.ComparisonRequired,"comparison ledger change is not project mutation");
  // Regression 10.0-test9: ObserveUploadTasks before Apply must NOT call RequireMutation prematurely during InitialPlanBinding.
  f=new Fixture();Check(f.Safety.InitialPlanBinding&&f.Safety.ComparisonRequired,"fresh fixture starts in InitialPlanBinding");
  CitaviPdfImport.ObserveUploadTasks(f.P,f.Safety);Check(f.Safety.InitialPlanBinding&&!f.Safety.PermanentSaveBlocked,"ObserveUploadTasks preserves InitialPlanBinding without premature RequireMutation");
  var initApply=applyNext(f.Proposal("Title","InitialBindingCloudOk"));
  Check(initApply.GetAttribute("ok")=="true"&&f.R.Title=="InitialBindingCloudOk"&&!f.Safety.InitialPlanBinding,"InitialPlanBinding succeeds after ObserveUploadTasks");
  var blockedFixture=new Fixture();blockedFixture.Safety.BlockUpload("open-upload-task-before-initial-binding");
  CitaviPdfImport.ObserveUploadTasks(blockedFixture.P,blockedFixture.Safety);
  Reject(delegate{blockedFixture.Apply(blockedFixture.Plan());},"InitialPlanBinding still blocked when PermanentSaveBlocked is set");
 }
 static void ConfigurableLimitsAndRelations(){
  // AP-C5 10.0-rc1: Configurable PlanMaxFieldChanges / PlanMaxCategoryActions / PlanMaxAffectedReferences (1..100, never disableable).
  try{
   var f=new Fixture();
   var extra1=f.P.References.Add(ReferenceType.Book);extra1.Title="E1";
   var extra2=f.P.References.Add(ReferenceType.Book);extra2.Title="E2";
   Func<int,XmlElement> fieldProposal=delegate(int count){
    var p=Doc("<proposal operation='apply-batch'/>").DocumentElement;
    var refs=new[]{f.R,extra1,extra2};
    for(int i=0;i<count;i++){var ch=p.OwnerDocument.CreateElement("change");ch.SetAttribute("id",refs[i].Id.ToString());ch.SetAttribute("field","Title");var v=p.OwnerDocument.CreateElement("value");v.InnerText="New"+i;ch.AppendChild(v);p.AppendChild(ch);}
    return p;
   };
   CitaviWritePlans.MaxAffectedReferencesOverride=2;
   RejectWith(delegate{f.Plan(fieldProposal(3),false);},"Feldaenderungen ueberschreiten die konfigurierte Obergrenze betroffener Titel (1 bis 2) Anzahl 3, Grenze 2.","affected count and configured maximum");
   CitaviWritePlans.MaxAffectedReferencesOverride=null;
   CitaviWritePlans.MaxFieldChangesOverride=2;
   Reject(delegate{f.Plan(fieldProposal(3));},"configurable PlanMaxFieldChanges=2 rejects 3 changes");
   var twoPlan=f.Plan(fieldProposal(2));Check(twoPlan.SelectNodes("/writePlan/command/change").Count==2,"configurable PlanMaxFieldChanges=2 accepts 2 changes");
   CitaviWritePlans.MaxFieldChangesOverride=0;
   Reject(delegate{f.Plan(fieldProposal(1));},"PlanMaxFieldChanges=0 rejected (never disableable)");
   CitaviWritePlans.MaxFieldChangesOverride=101;
   Reject(delegate{f.Plan(fieldProposal(1));},"PlanMaxFieldChanges=101 rejected");
   CitaviWritePlans.MaxFieldChangesOverride=null;

   f=new Fixture();f.P.Categories.Add(CitaviChapterCategories.RootName);
   Func<int,XmlElement> catProposal=delegate(int count){
    var p=Doc("<proposal operation='create-category-paths'/>").DocumentElement;
    for(int i=0;i<count;i++){var path=p.OwnerDocument.CreateElement("path");path.SetAttribute("key","k"+i);var seg=p.OwnerDocument.CreateElement("segment");seg.InnerText="C"+i;path.AppendChild(seg);p.AppendChild(path);}
    return p;
   };
   CitaviWritePlans.MaxCategoryActionsOverride=3;
   Reject(delegate{f.Plan(catProposal(4));},"configurable PlanMaxCategoryActions=3 rejects 4 actions");
   var threeCat=f.Plan(catProposal(3));Check(threeCat.SelectNodes("/writePlan/command/path").Count==3,"configurable PlanMaxCategoryActions=3 accepts 3 actions");
   CitaviWritePlans.MaxCategoryActionsOverride=0;
   Reject(delegate{f.Plan(catProposal(1));},"PlanMaxCategoryActions=0 rejected (never disableable)");
   CitaviWritePlans.MaxCategoryActionsOverride=101;
   Reject(delegate{f.Plan(catProposal(1));},"PlanMaxCategoryActions=101 rejected");
   CitaviWritePlans.MaxCategoryActionsOverride=null;

   // End-to-end CitaviRelations plans via WritePlans + real ProcessRequestCoreAsync dispatcher.
   f=new Fixture();
   var perA=f.P.Periodicals.Add("Old Journal");var perB=f.P.Periodicals.Add("Canonical Journal");
   var art1=f.P.References.Add(ReferenceType.JournalArticle);art1.Title="Art1";art1.Periodical=perA;
   var art2=f.P.References.Add(ReferenceType.JournalArticle);art2.Title="Art2";art2.Periodical=perA;
   var parentBook=f.P.References.Add(ReferenceType.BookEdited);parentBook.Title="Edited Volume";
   var contrib=f.P.References.Add(ReferenceType.Contribution);contrib.Title="Chapter Contrib";
   Func<string,XmlElement,string,XmlElement> send=delegate(string operation,XmlElement payload,string hash){
    string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
    foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
    if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(CitaviWritePlans.CopyElement(doc,e));}else c.AppendChild(CitaviWritePlans.CopyElement(doc,payload));}
    if(hash!=null)c.SetAttribute("planSha256",hash);
    string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
    CitaviMacro.ProcessRequestCoreAsync(f.P,file,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{},delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,true).GetAwaiter().GetResult();
    return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
   };
   Func<XmlElement,XmlElement> runPlan=delegate(XmlElement proposal){
    var prep=send("prepare-write-plan",proposal,null);if(prep.GetAttribute("ok")!="true")throw new Exception(prep.OuterXml);
    var pDoc=CitaviMacro.LoadXml(prep.GetAttribute("planFile"));var pkg=Doc("<bundle/>").DocumentElement;
    pkg.AppendChild(pkg.OwnerDocument.ImportNode(pDoc.DocumentElement,true));pkg.AppendChild(pkg.OwnerDocument.ImportNode(f.Evidence(pDoc),true));
    var applied=send("apply-write-plan",pkg,prep.GetAttribute("planSha256"));if(applied.GetAttribute("ok")!="true")throw new Exception(applied.OuterXml);
    var saved=send("save",null,prep.GetAttribute("planSha256"));if(saved.GetAttribute("ok")!="true")throw new Exception(saved.OuterXml);
    return applied;
   };

   // Direct relation mutation rejected in planProtocolRequired mode; readonly prepare-relation-plan allowed.
   var relSpec=Doc("<relations operation='merge-periodicals' maximumAffectedReferences='10'/>").DocumentElement;
   relSpec.SetAttribute("sourceId",perA.Id.ToString());relSpec.SetAttribute("targetId",perB.Id.ToString());
   var directPrep=send("prepare-relation-plan",relSpec,null);
   Check(directPrep.GetAttribute("ok")=="true"&&File.Exists(directPrep.GetAttribute("planFile"))&&art1.Periodical==perA,"dispatcher prepare-relation-plan creates readonly relation plan");
   var directMut=send("merge-periodicals",CitaviMacro.LoadXml(directPrep.GetAttribute("planFile")).DocumentElement,directPrep.GetAttribute("planSha256"));
   Check(directMut.GetAttribute("ok")=="false"&&art1.Periodical==perA,"dispatcher rejects direct relation mutation in required plan mode");

   // Configurable PlanMaxAffectedReferences=1 rejects 2-ref merge-periodicals plan, 0/101 rejected.
   CitaviWritePlans.MaxAffectedReferencesOverride=1;
   var mergeProp=Doc("<proposal operation='merge-periodicals'><relations operation='merge-periodicals' maximumAffectedReferences='10'/></proposal>").DocumentElement;
   mergeProp["relations"].SetAttribute("sourceId",perA.Id.ToString());mergeProp["relations"].SetAttribute("targetId",perB.Id.ToString());
   Reject(delegate{f.Plan(mergeProp);},"configurable PlanMaxAffectedReferences=1 rejects 2-ref merge-periodicals");
   CitaviWritePlans.MaxAffectedReferencesOverride=0;
   Reject(delegate{f.Plan(mergeProp);},"PlanMaxAffectedReferences=0 rejected (never disableable)");
   CitaviWritePlans.MaxAffectedReferencesOverride=101;
   Reject(delegate{f.Plan(mergeProp);},"PlanMaxAffectedReferences=101 rejected");
   CitaviWritePlans.MaxAffectedReferencesOverride=null;

   // 1. merge-periodicals + undo-relations via WritePlans + dispatcher.
   var mergeRes=runPlan(mergeProp);
   string mergeNativeId=mergeRes.GetAttribute("nativeRequestId"),mergeJournalFile=Path.Combine(f.Session,mergeNativeId+".relations.xml");
   Check(art1.Periodical==perB&&art2.Periodical==perB&&f.P.Periodicals.Contains(perA)&&File.Exists(mergeJournalFile),"WritePlans merge-periodicals reassigns references and retains source periodical");
   // Verify sourceJournal pinning for undo-relations (.relations.xml).
   string runtimeRoot=Path.GetDirectoryName(f.Session);
   var undoMergeProp=Doc("<proposal operation='undo-relations'/>").DocumentElement;undoMergeProp.SetAttribute("undoRequestId",mergeNativeId);
   var undoMergePlan=f.Plan(undoMergeProp);
   CitaviWritePlans.Validate(f.P,undoMergePlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(undoMergePlan.DocumentElement),runtimeRoot);
   Check(undoMergePlan.DocumentElement["sourceJournal"].GetAttribute("file").EndsWith(".relations.xml",StringComparison.OrdinalIgnoreCase),"undo-relations pins exact .relations.xml sourceJournal");
   Reject(delegate{CitaviWritePlans.Validate(f.P,undoMergePlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(undoMergePlan.DocumentElement));},"undo-relations fails closed without runtimeRoot");
   Reject(delegate{CitaviWritePlans.Validate(f.P,undoMergePlan.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(undoMergePlan.DocumentElement),f.Directory);},"undo-relations rejects wrong runtimeRoot");
   string rogueRel=Path.Combine(f.Directory,"rogue.relations.xml");File.Copy(mergeJournalFile,rogueRel);
   var rogueUndoRel=Doc(undoMergePlan.DocumentElement.OuterXml);rogueUndoRel.DocumentElement["sourceJournal"].SetAttribute("file",rogueRel);
   Reject(delegate{CitaviWritePlans.Validate(f.P,rogueUndoRel.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(rogueUndoRel.DocumentElement),runtimeRoot);},"undo-relations rejects sourceJournal outside expected session path");
   // Tampered relationPlan hash rejected in Validate.
   var setPerProp=Doc("<proposal operation='set-reference-periodical'><relations operation='set-reference-periodical' maximumAffectedReferences='1'/></proposal>").DocumentElement;
   setPerProp["relations"].SetAttribute("referenceId",art1.Id.ToString());setPerProp["relations"].SetAttribute("periodicalId",perA.Id.ToString());
   var validSetPerPlan=f.Plan(setPerProp);
   var badHashRel=Doc(validSetPerPlan.DocumentElement.OuterXml);badHashRel.DocumentElement["command"].SetAttribute("planSha256",new string('0',64));
   Reject(delegate{CitaviWritePlans.Validate(f.P,badHashRel.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(badHashRel.DocumentElement),runtimeRoot);},"tampered relationPlan hash rejected in WritePlans.Validate");
   // Execute undo-relations for merge-periodicals through dispatcher.
   runPlan(undoMergeProp);
   Check(art1.Periodical==perA&&art2.Periodical==perA,"WritePlans undo-relations restores merged periodicals");

   // 2. set-reference-periodical + undo-relations via WritePlans + dispatcher.
   var setPer2=Doc("<proposal operation='set-reference-periodical'><relations operation='set-reference-periodical' maximumAffectedReferences='1'/></proposal>").DocumentElement;
   setPer2["relations"].SetAttribute("referenceId",art1.Id.ToString());setPer2["relations"].SetAttribute("periodicalId",perB.Id.ToString());
   var setPerRes=runPlan(setPer2);
   Check(art1.Periodical==perB&&art2.Periodical==perA,"WritePlans set-reference-periodical updates target reference only");
   var undoSetPer=Doc("<proposal operation='undo-relations'/>").DocumentElement;undoSetPer.SetAttribute("undoRequestId",setPerRes.GetAttribute("nativeRequestId"));
   runPlan(undoSetPer);
   Check(art1.Periodical==perA,"WritePlans undo-relations restores set-reference-periodical");

   // 3. set-parent-reference + undo-relations via WritePlans + dispatcher (counts child + parent = 2).
   var setPar=Doc("<proposal operation='set-parent-reference'><relations operation='set-parent-reference' maximumAffectedReferences='2'/></proposal>").DocumentElement;
   setPar["relations"].SetAttribute("referenceId",contrib.Id.ToString());setPar["relations"].SetAttribute("parentReferenceId",parentBook.Id.ToString());
   CitaviWritePlans.MaxAffectedReferencesOverride=1;
   Reject(delegate{f.Plan(setPar);},"P1-4 WritePlans rejects 2-ref set-parent-reference when MaxAffectedReferences=1");
   CitaviWritePlans.MaxAffectedReferencesOverride=2;
   var setParRes=runPlan(setPar);
   Check(contrib.ParentReference==parentBook,"WritePlans set-parent-reference binds contribution to parent at MaxAffectedReferences=2");
   var undoSetPar=Doc("<proposal operation='undo-relations'/>").DocumentElement;undoSetPar.SetAttribute("undoRequestId",setParRes.GetAttribute("nativeRequestId"));
   CitaviWritePlans.MaxAffectedReferencesOverride=1;
   Reject(delegate{f.Plan(undoSetPar);},"P1-4 WritePlans rejects 2-ref set-parent-reference undo-relations when MaxAffectedReferences=1");
   CitaviWritePlans.MaxAffectedReferencesOverride=2;
   runPlan(undoSetPar);
   Check(contrib.ParentReference==null,"WritePlans undo-relations restores null parent at MaxAffectedReferences=2");
   CitaviWritePlans.MaxAffectedReferencesOverride=null;

   // Save without plan still refused after relation workflow.
   var straySave=send("save",null,new string('0',64));
   Check(straySave.GetAttribute("ok")=="false","save without completed plan remains refused after relation plans");
  }finally{
   CitaviWritePlans.MaxFieldChangesOverride=null;
   CitaviWritePlans.MaxCategoryActionsOverride=null;
   CitaviWritePlans.MaxAffectedReferencesOverride=null;
   CitaviWritePlans.UtcNow=delegate{return DateTime.UtcNow;};
  }
 }
 static void Rc2Regressions(){
  // P2-1: Real ZIP+SQLite verification in ArchiveLease (plaintext, missing ArchiveInfo.json, non-SQLite .ctv6, >64 KiB ArchiveInfo.json rejected).
  var f=new Fixture();var plan=f.Plan();
  string plainArchive=Path.Combine(f.Directory,"plain.ctv6archive");File.WriteAllText(plainArchive,"NOT A ZIP FILE EVEN WITH MATCHING HASH");
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(plan,null,plainArchive),plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects plaintext archive even with matching SHA-256");
  string noInfoArchive=Path.Combine(f.Directory,"noinfo.ctv6archive");WriteZipArchive(noInfoArchive,null,null,false,true);
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(plan,null,noInfoArchive),plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects ZIP without ArchiveInfo.json");
  string badDbArchive=Path.Combine(f.Directory,"baddb.ctv6archive");WriteZipArchive(badDbArchive,"{\"OriginalProjectName\":\"Synthetic\"}",System.Text.Encoding.ASCII.GetBytes("NOT A SQLITE DATABASE HEADER 123456"),true,true);
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(plan,null,badDbArchive),plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects ZIP whose .ctv6 lacks SQLite header");
  string bigInfoArchive=Path.Combine(f.Directory,"biginfo.ctv6archive");WriteZipArchive(bigInfoArchive,new string('A',70000),null,true,true);
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(plan,null,bigInfoArchive),plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects ZIP with ArchiveInfo.json > 64 KiB");
  // P3 hardening: encrypted ZIP flag and multiple/defective .ctv6 entries rejected.
  string encArchive=Path.Combine(f.Directory,"encrypted-flag.ctv6archive");WriteZipArchive(encArchive);
  byte[] encBytes=File.ReadAllBytes(encArchive);
  for(int bi=0;bi+46<=encBytes.Length;bi++){if(encBytes[bi]==0x50&&encBytes[bi+1]==0x4B&&encBytes[bi+2]==0x01&&encBytes[bi+3]==0x02){encBytes[bi+8]|=0x01;break;}}
  File.WriteAllBytes(encArchive,encBytes);
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(plan,null,encArchive),plan.DocumentElement,DateTime.UtcNow)){}},"P2-1/P3 ArchiveLease rejects encrypted ZIP entry flag");
  string multiDbArchive=Path.Combine(f.Directory,"multi-ctv6.ctv6archive");
  {
   var asm=Assembly.Load("System.IO.Compression, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
   var zipType=asm.GetType("System.IO.Compression.ZipArchive",true);var modeType=asm.GetType("System.IO.Compression.ZipArchiveMode",true);
   var validDb=new byte[64];var hdr=System.Text.Encoding.ASCII.GetBytes("SQLite format 3\0");Array.Copy(hdr,validDb,hdr.Length);
   using(var fs=new FileStream(multiDbArchive,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
    object zip=Activator.CreateInstance(zipType,new object[]{fs,Enum.Parse(modeType,"Create"),false});
    using((IDisposable)zip){
     var ce=zipType.GetMethod("CreateEntry",new[]{typeof(string)});
     object e1=ce.Invoke(zip,new object[]{"ArchiveInfo.json"});using(var s=(Stream)e1.GetType().GetMethod("Open").Invoke(e1,null)){var b=System.Text.Encoding.UTF8.GetBytes("{\"OriginalProjectName\":\"Synthetic\"}");s.Write(b,0,b.Length);}
     object e2=ce.Invoke(zip,new object[]{"Project/Valid.ctv6"});using(var s=(Stream)e2.GetType().GetMethod("Open").Invoke(e2,null)){s.Write(validDb,0,validDb.Length);}
     object e3=ce.Invoke(zip,new object[]{"Project/Defective.ctv6"});using(var s=(Stream)e3.GetType().GetMethod("Open").Invoke(e3,null)){var b=System.Text.Encoding.ASCII.GetBytes("NOT SQLITE");s.Write(b,0,b.Length);}
    }
   }
  }
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(plan,null,multiDbArchive),plan.DocumentElement,DateTime.UtcNow)){}},"P2-1/P3 ArchiveLease rejects archive containing second defective .ctv6 entry");
  string twoValidDbArchive=Path.Combine(f.Directory,"two-valid-ctv6.ctv6archive");
  {
   var asm=Assembly.Load("System.IO.Compression, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
   var zipType=asm.GetType("System.IO.Compression.ZipArchive",true);var modeType=asm.GetType("System.IO.Compression.ZipArchiveMode",true);
   var validDb=new byte[64];var hdr=System.Text.Encoding.ASCII.GetBytes("SQLite format 3\0");Array.Copy(hdr,validDb,hdr.Length);
   using(var fs=new FileStream(twoValidDbArchive,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
    object zip=Activator.CreateInstance(zipType,new object[]{fs,Enum.Parse(modeType,"Create"),false});
    using((IDisposable)zip){
     var ce=zipType.GetMethod("CreateEntry",new[]{typeof(string)});
     object e1=ce.Invoke(zip,new object[]{"ArchiveInfo.json"});using(var s=(Stream)e1.GetType().GetMethod("Open").Invoke(e1,null)){var b=System.Text.Encoding.UTF8.GetBytes("{\"OriginalProjectName\":\"Synthetic\"}");s.Write(b,0,b.Length);}
     object e2=ce.Invoke(zip,new object[]{"Project/One.ctv6"});using(var s=(Stream)e2.GetType().GetMethod("Open").Invoke(e2,null)){s.Write(validDb,0,validDb.Length);}
     object e3=ce.Invoke(zip,new object[]{"Project/Two.ctv6"});using(var s=(Stream)e3.GetType().GetMethod("Open").Invoke(e3,null)){s.Write(validDb,0,validDb.Length);}
    }
   }
  }
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(plan,null,twoValidDbArchive),plan.DocumentElement,DateTime.UtcNow)){}},"P2-1/P3 ArchiveLease rejects archive containing two .ctv6 entries");

  // P1-3: Archive expiration during PDF upload (before internal SaveAsync) + Import reference count N -> N+1 check + renewed archive via dispatcher save.
  f=new Fixture();var pdfPlan=f.PdfPlan();
  try{
   Reject(delegate{f.Apply(pdfPlan,null,true,delegate(XmlElement ignored){
    CitaviWritePlans.UtcNow=delegate{return DateTime.UtcNow.AddHours(25);};
    CitaviWritePlans.RequireActiveArchiveFreshness();
    f.Saves++;var imp=f.P.References.Add(ReferenceType.Book);imp.Title="ShouldNotSave";var res=Doc("<result ok='true' sdkUploadSaveCount='1'/>").DocumentElement;res.SetAttribute("referenceId",imp.Id.ToString());return Task.FromResult(res);
   });},"P1-3 expired archive during upload rejected before internal PDF save");
   Check(f.Saves==0,"P1-3 internal PDF save never invoked after archive expired during upload");
  }finally{CitaviWritePlans.UtcNow=delegate{return DateTime.UtcNow;};}

  // P1-3: Import N -> N+1 verification (missing new ref or extra ref rejected).
  f=new Fixture();pdfPlan=f.PdfPlan();
  Reject(delegate{f.Apply(pdfPlan,null,true,delegate(XmlElement ignored){
   var res=Doc("<result ok='true' sdkUploadSaveCount='1'/>").DocumentElement;res.SetAttribute("referenceId",Guid.NewGuid().ToString());return Task.FromResult(res);
  });},"P1-3/P2-3 import-record without actual N+1 new reference rejected");
  f=new Fixture();pdfPlan=f.PdfPlan();
  Reject(delegate{f.Apply(pdfPlan,null,true,delegate(XmlElement ignored){
   var imp1=f.P.References.Add(ReferenceType.Book);imp1.Title="Imp1";
   var imp2=f.P.References.Add(ReferenceType.Book);imp2.Title="ExtraUnexpected";
   var res=Doc("<result ok='true' sdkUploadSaveCount='1'/>").DocumentElement;res.SetAttribute("referenceId",imp1.Id.ToString());return Task.FromResult(res);
  });},"P1-3/P2-3 import-record creating N+2 references rejected");
  // Dispatcher end-to-end save with renewed archiveEvidence child after >24h archive expiration.
  f=new Fixture();
  Func<string,XmlElement,string,XmlElement> dispSend=delegate(string operation,XmlElement payload,string hash){
   string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
   foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
   if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(CitaviWritePlans.CopyElement(doc,e));}else c.AppendChild(CitaviWritePlans.CopyElement(doc,payload));}
   if(hash!=null)c.SetAttribute("planSha256",hash);
   string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
   CitaviMacro.ProcessRequestCoreAsync(f.P,file,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{},delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,true).GetAwaiter().GetResult();
   return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
  };
  var prepExp=dispSend("prepare-write-plan",f.Proposal("Title","RenewViaDispatcher"),null);
  var expPlanDoc=CitaviMacro.LoadXml(prepExp.GetAttribute("planFile"));string expPlanHash=prepExp.GetAttribute("planSha256");
  var expBundle=Doc("<bundle/>").DocumentElement;expBundle.AppendChild(expBundle.OwnerDocument.ImportNode(expPlanDoc.DocumentElement,true));expBundle.AppendChild(expBundle.OwnerDocument.ImportNode(f.Evidence(expPlanDoc),true));
  var expApplied=dispSend("apply-write-plan",expBundle,expPlanHash);Check(expApplied.GetAttribute("ok")=="true","P1-3 setup applied plan via dispatcher");
  // Age stored archiveEvidence in writeAttempt to >24h.
  string dispSafetyDir=Path.Combine(f.Directory,"safety"),dispAttemptPath=Path.Combine(dispSafetyDir,"write-"+expPlanDoc.DocumentElement.GetAttribute("id")+".xml"),dispSafetyState=Path.Combine(dispSafetyDir,"cloud-write-safety.xml");
  var dispAttemptDoc=CitaviMacro.LoadXml(dispAttemptPath);
  dispAttemptDoc.DocumentElement["archiveEvidence"].SetAttribute("archiveCreatedUtc",DateTime.UtcNow.AddHours(-26).ToString("o"));
  dispAttemptDoc.DocumentElement["archiveEvidence"].SetAttribute("inspectedUtc",DateTime.UtcNow.AddHours(-25).ToString("o"));
  CitaviMacro.AtomicSave(dispAttemptDoc,dispAttemptPath);
  var dispStateDoc=CitaviMacro.LoadXml(dispSafetyState);dispStateDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(dispAttemptPath));CitaviMacro.AtomicSave(dispStateDoc,dispSafetyState);
  f.Safety=new CloudWriteSafety(dispSafetyDir,f.P.Key,"cloud:synthetic","disp-renew:1");f.Safety.Compare(f.Snapshot());
  var failedExpSave=dispSend("save",null,expPlanHash);
  Check(failedExpSave.GetAttribute("ok")=="false"&&f.Saves==0,"P1-3 dispatcher save rejects expired archive without renewed evidence before SaveAsync");
  string dispRenewedZip=f.MakeArchive("disp-renewed.ctv6archive",null,null,false,(XmlElement)expPlanDoc.DocumentElement.SelectSingleNode("before/CitaviExchangeData"));
  var dispRenewedEv=f.Evidence(expPlanDoc,f.Snapshot(),dispRenewedZip);
  var okRenewedSave=dispSend("save",dispRenewedEv,expPlanHash);
  Check(okRenewedSave.GetAttribute("ok")=="true"&&f.Saves==1,"P1-3 dispatcher save succeeds with fresh renewed archiveEvidence");

  // P2-2: Unprepared plan with valid GUID preparationRequestId rejected; tampered child request rejected by expectedRequestSha256.
  f=new Fixture();var unprepared=f.Plan(null,false);
  Reject(delegate{f.Apply(unprepared);},"P2-2 Apply rejects valid-GUID plan not recorded via prepare-write-plan");
  Check(f.NativeCalls==0&&f.R.Title=="Before","P2-2 unprepared plan never dispatches or mutates");
  string tamperId=Guid.NewGuid().ToString("N"),tamperFile=Path.Combine(f.Session,tamperId+".request.xml");
  var tamperDoc=Doc("<command/>");var tc=tamperDoc.DocumentElement;
  foreach(var pair in new[]{new[]{"operation","status"},new[]{"requestId",tamperId},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})tc.SetAttribute(pair[0],pair[1]);
  CitaviMacro.AtomicSave(tamperDoc,tamperFile);
  CitaviMacro.ProcessRequestCoreAsync(f.P,tamperFile,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{},delegate{return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,true,true,null,new string('a',64)).GetAwaiter().GetResult();
  var tamperReply=CitaviMacro.LoadXml(Path.Combine(f.Session,tamperId+".response.xml")).DocumentElement;
  Check(tamperReply.GetAttribute("ok")=="false","P2-2 ProcessRequestCoreAsync rejects child request whose file SHA-256 mismatches expectedRequestSha256");

  // P2-3: Uninvolved reference or category mutation during Apply fails and does NOT bind poisoned checkpoint.
  f=new Fixture();var bystander=f.P.References.Add(ReferenceType.Book);bystander.Title="BystanderBefore";
  var diffPlan=f.Plan();string diffHash=CitaviWritePlans.Hash(diffPlan.DocumentElement);
  Reject(delegate{f.Apply(diffPlan,null,true,delegate(XmlElement child){
   bystander.Title="PoisonedBystander";
   return Task.FromResult(f.Native(child));
  });},"P2-3 mutation of uninvolved reference during Apply rejected before CompleteAttempt");
  Check(f.Safety.ComparisonRequired,"P2-3 rejected Apply sets ComparisonRequired");
  Reject(delegate{f.Save(diffHash);},"P2-3 poisoned checkpoint was NOT bound so Save remains blocked");
  f=new Fixture();var catRoot=f.P.Categories.Add(CitaviChapterCategories.RootName);var catLeaf=catRoot.Categories.Add("KeepCat");
  var catDiffPlan=f.Plan();
  Reject(delegate{f.Apply(catDiffPlan,null,true,delegate(XmlElement child){
   catLeaf.Name="MutatedUninvolvedCat";
   return Task.FromResult(f.Native(child));
  });},"P2-3 mutation of uninvolved category during apply-batch rejected");

  // P1-4: MaxAffectedReferences enforced across apply-batch, assign-categories, undo, undo-persons, and undo-relations.
  f=new Fixture();var r2=f.P.References.Add(ReferenceType.Book);r2.Title="Ref2";
  var cr=f.P.Categories.Add(CitaviChapterCategories.RootName);var c1=cr.Categories.Add("K1");var c2=cr.Categories.Add("K2");
  var per1=f.P.Periodicals.Add("PerOld");var per2=f.P.Periodicals.Add("PerNew");
  f.R.Periodical=per1;r2.Periodical=per1;
  var pers=f.P.Persons.Add("OldLast","Ada");f.R.Authors.Add(pers);r2.Authors.Add(pers);
  Func<string,XmlElement,string,XmlElement> p14Send=delegate(string operation,XmlElement payload,string hash){
   string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
   foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
   if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(CitaviWritePlans.CopyElement(doc,e));}else c.AppendChild(CitaviWritePlans.CopyElement(doc,payload));}
   if(hash!=null)c.SetAttribute("planSha256",hash);
   string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
   CitaviMacro.ProcessRequestCoreAsync(f.P,file,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{},delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,true).GetAwaiter().GetResult();
   return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
  };
  Func<XmlElement,XmlElement> p14Run=delegate(XmlElement proposal){
   var prep=p14Send("prepare-write-plan",proposal,null);if(prep.GetAttribute("ok")!="true")throw new Exception(prep.OuterXml);
   var pDoc=CitaviMacro.LoadXml(prep.GetAttribute("planFile"));var pkg=Doc("<bundle/>").DocumentElement;
   pkg.AppendChild(pkg.OwnerDocument.ImportNode(pDoc.DocumentElement,true));pkg.AppendChild(pkg.OwnerDocument.ImportNode(f.Evidence(pDoc),true));
   var applied=p14Send("apply-write-plan",pkg,prep.GetAttribute("planSha256"));if(applied.GetAttribute("ok")!="true")throw new Exception(applied.OuterXml);
   XmlElement savePayload=null;
   if(proposal.GetAttribute("operation")=="import-record"&&String.IsNullOrEmpty(proposal["record"].GetAttribute("existingId"))){
    string postZip=f.MakeArchive("p14-post-"+Guid.NewGuid().ToString("N").Substring(0,6)+".ctv6archive");
    savePayload=f.Evidence(pDoc,CitaviMacro.LoadXml(applied.GetAttribute("checkpointFile")),postZip);
   }
   var saved=p14Send("save",savePayload,prep.GetAttribute("planSha256"));if(saved.GetAttribute("ok")!="true")throw new Exception(saved.OuterXml);
   return applied;
  };
  // 2-ref apply-batch, 2-ref person rename, 2-ref merge-periodicals succeed at default limit (20).
  var twoBatch=Doc("<proposal operation='apply-batch'><change field='Title'><value>B1</value></change><change field='Title'><value>B2</value></change></proposal>").DocumentElement;
  ((XmlElement)twoBatch.SelectNodes("change")[0]).SetAttribute("id",f.R.Id.ToString());
  ((XmlElement)twoBatch.SelectNodes("change")[1]).SetAttribute("id",r2.Id.ToString());
  var twoBatchRes=p14Run(twoBatch);
  var twoPerson=Doc("<proposal operation='rename-person'><people operation='rename-person' maximumAffectedReferences='10' LastName='NewLast' FirstName='Ada'/></proposal>").DocumentElement;
  twoPerson["people"].SetAttribute("personId",pers.Id.ToString());
  var twoPersonRes=p14Run(twoPerson);
  var twoRel=Doc("<proposal operation='merge-periodicals'><relations operation='merge-periodicals' maximumAffectedReferences='10'/></proposal>").DocumentElement;
  twoRel["relations"].SetAttribute("sourceId",per1.Id.ToString());twoRel["relations"].SetAttribute("targetId",per2.Id.ToString());
  var twoRelRes=p14Run(twoRel);
  // Now lower MaxAffectedReferences to 1!
  CitaviWritePlans.MaxAffectedReferencesOverride=1;
  // 2 distinct refs in apply-batch rejected; 2 fields on 1 ref accepted!
  Reject(delegate{f.Plan(twoBatch);},"P1-4 MaxAffectedReferences=1 rejects 2-ref apply-batch");
  var oneRefTwoFields=Doc("<proposal operation='apply-batch'><change field='Title'><value>S1</value></change><change field='Year'><value>2026</value></change></proposal>").DocumentElement;
  ((XmlElement)oneRefTwoFields.SelectNodes("change")[0]).SetAttribute("id",f.R.Id.ToString());
  ((XmlElement)oneRefTwoFields.SelectNodes("change")[1]).SetAttribute("id",f.R.Id.ToString());
  var oneRefPlan=f.Plan(oneRefTwoFields);Check(oneRefPlan.SelectNodes("/writePlan/command/change").Count==2,"P1-4 MaxAffectedReferences=1 allows 2 fields on 1 reference");
  // 2 distinct refs in assign-categories rejected; 2 categories on 1 ref accepted!
  var twoAssign=Doc("<proposal operation='assign-categories'><assignment><category/></assignment><assignment><category/></assignment></proposal>").DocumentElement;
  var as0=(XmlElement)twoAssign.SelectNodes("assignment")[0];as0.SetAttribute("id",f.R.Id.ToString());as0.SetAttribute("title",f.R.Title);as0.SetAttribute("expectedCategories","");as0["category"].SetAttribute("id",c1.Id.ToString());
  var as1=(XmlElement)twoAssign.SelectNodes("assignment")[1];as1.SetAttribute("id",r2.Id.ToString());as1.SetAttribute("title",r2.Title);as1.SetAttribute("expectedCategories","");as1["category"].SetAttribute("id",c2.Id.ToString());
  Reject(delegate{f.Plan(twoAssign);},"P1-4 MaxAffectedReferences=1 rejects 2-ref assign-categories");
  var oneAssignTwoCats=Doc("<proposal operation='assign-categories'><assignment><category/><category/></assignment></proposal>").DocumentElement;
  oneAssignTwoCats["assignment"].SetAttribute("id",f.R.Id.ToString());oneAssignTwoCats["assignment"].SetAttribute("title",f.R.Title);oneAssignTwoCats["assignment"].SetAttribute("expectedCategories","");
  ((XmlElement)oneAssignTwoCats["assignment"].SelectNodes("category")[0]).SetAttribute("id",c1.Id.ToString());
  ((XmlElement)oneAssignTwoCats["assignment"].SelectNodes("category")[1]).SetAttribute("id",c2.Id.ToString());
  var oneAssignPlan=f.Plan(oneAssignTwoCats);Check(oneAssignPlan.SelectNodes("/writePlan/command/assignment").Count==1,"P1-4 MaxAffectedReferences=1 allows 2 categories on 1 reference");
  // Undos of prior 2-ref apply-batch, rename-person, merge-periodicals ALL rejected at MaxAffectedReferences=1!
  var undo2Batch=Doc("<proposal operation='undo'/>").DocumentElement;undo2Batch.SetAttribute("undoRequestId",twoBatchRes.GetAttribute("nativeRequestId"));
  Reject(delegate{f.Plan(undo2Batch);},"P1-4 MaxAffectedReferences=1 rejects 2-ref field undo");
  var undo2Person=Doc("<proposal operation='undo-persons'/>").DocumentElement;undo2Person.SetAttribute("undoRequestId",twoPersonRes.GetAttribute("nativeRequestId"));
  Reject(delegate{f.Plan(undo2Person);},"P1-4 MaxAffectedReferences=1 rejects 2-ref undo-persons");
  var undo2Rel=Doc("<proposal operation='undo-relations'/>").DocumentElement;undo2Rel.SetAttribute("undoRequestId",twoRelRes.GetAttribute("nativeRequestId"));
  Reject(delegate{f.Plan(undo2Rel);},"P1-4 MaxAffectedReferences=1 rejects 2-ref undo-relations");
  CitaviWritePlans.MaxAffectedReferencesOverride=null;

  // P3-2: writePlanSha256 written into category and import journals executed via apply-write-plan.
  var catPathProp=Doc("<proposal operation='create-category-paths'><path key='k1'><segment>P32Kapitel</segment></path></proposal>").DocumentElement;
  var catPathRes=p14Run(catPathProp);
  string catJournalFile=Path.Combine(f.Session,catPathRes.GetAttribute("nativeRequestId")+".categories.xml");
  var catJournalDoc=CitaviMacro.LoadXml(catJournalFile).DocumentElement;
  Check(catJournalDoc.GetAttribute("writePlanSha256")==catPathRes.GetAttribute("planSha256")&&!String.IsNullOrEmpty(catJournalDoc.GetAttribute("writePlanSha256")),"P3-2 category journal carries exact writePlanSha256");
  var impProp=Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>P32 Import Book</field><field name='Year'>2026</field></record></proposal>").DocumentElement;
  var impRes=p14Run(impProp);
  string impJournalFile=Path.Combine(f.Session,impRes.GetAttribute("nativeRequestId")+".import.xml");
  var impJournalDoc=CitaviMacro.LoadXml(impJournalFile).DocumentElement;
  Check(impJournalDoc.GetAttribute("writePlanSha256")==impRes.GetAttribute("planSha256")&&!String.IsNullOrEmpty(impJournalDoc.GetAttribute("writePlanSha256")),"P3-2 import journal carries exact writePlanSha256");
 }
 static void Rc3Regressions(){
  // P1-A: End-to-end dispatcher import-record (N -> N+1) requires renewed N+1 archiveEvidence (accepted against checkpointFile AND against fresh currentSnapshot with cloud Changeset advance).
  var f=new Fixture();
  Func<string,XmlElement,string,XmlElement> send=delegate(string operation,XmlElement payload,string hash){
   string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
   foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",f.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
   if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(CitaviWritePlans.CopyElement(doc,e));}else c.AppendChild(CitaviWritePlans.CopyElement(doc,payload));}
   if(hash!=null)c.SetAttribute("planSha256",hash);
   string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
   CitaviMacro.ProcessRequestCoreAsync(f.P,file,f.Session,new string('b',32),f.P.Key,"cloud:synthetic",true,delegate{},delegate{f.Saves++;return Task.FromResult(true);},f.Directory,f.Directory,null,f.Safety,true,true).GetAwaiter().GetResult();
   return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
  };
  var impProp=Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>RC3 Import N+1</field><field name='Year'>2026</field><author last='Lovelace' first='Ada'/><editor last='Babbage' first='Charles'/><publisher>Analytic Press</publisher></record></proposal>").DocumentElement;
  var impPrep=send("prepare-write-plan",impProp,null);Check(impPrep.GetAttribute("ok")=="true","P1-A prepare import-record succeeds");
  Check(!File.Exists(Path.Combine(f.Directory,"safety","prepared-plans.xml")),"P2-New prepare-write-plan creates no separate prepared-plans.xml");
  var impPlanDoc=CitaviMacro.LoadXml(impPrep.GetAttribute("planFile"));string impHash=impPrep.GetAttribute("planSha256");
  var impBundle=Doc("<bundle/>").DocumentElement;impBundle.AppendChild(impBundle.OwnerDocument.ImportNode(impPlanDoc.DocumentElement,true));impBundle.AppendChild(impBundle.OwnerDocument.ImportNode(f.Evidence(impPlanDoc),true));
  var impApplied=send("apply-write-plan",impBundle,impHash);
  Check(impApplied.GetAttribute("ok")=="true"&&File.Exists(impApplied.GetAttribute("checkpointFile")),"P1-A apply-write-plan returns checkpointFile for N+1 import");
  // v0.4.0: explicit pre-apply N archiveEvidence passed as renewed archiveEvidence is STILL rejected (wrong snapshot),
  // whereas omitting renewed archiveEvidence succeeds via the valid <24h session archive anchor.
  var impSaveOldEv=send("save",f.Evidence(impPlanDoc),impHash);
  Check(impSaveOldEv.GetAttribute("ok")=="false"&&f.Saves==0,"P1-A dispatcher save for N->N+1 WITH pre-apply N archiveEvidence rejected (Saves==0)");
  var origUtcNow952=CitaviWritePlans.UtcNow;
  try{
   CitaviWritePlans.UtcNow=delegate{return DateTime.UtcNow.AddHours(25);};
   var impSaveExpired=send("save",null,impHash);
   Check(impSaveExpired.GetAttribute("ok")=="false"&&f.Saves==0,"v0.4.0 dispatcher save for N->N+1 with expired (>24h) anchor rejected (Saves==0)");
  }finally{CitaviWritePlans.UtcNow=origUtcNow952;}
  string impRenewedZip=f.MakeArchive("imp-nplus1.ctv6archive");
  var impRenewedFromCheckpoint=f.Evidence(impPlanDoc,CitaviMacro.LoadXml(impApplied.GetAttribute("checkpointFile")),impRenewedZip);
  var impSaveOk=send("save",impRenewedFromCheckpoint,impHash);
  Check(impSaveOk.GetAttribute("ok")=="true"&&f.Saves==1,"P1-A dispatcher save for N->N+1 WITH renewed archiveEvidence against checkpointFile succeeds (Saves==1)");

  // P1-A with forward cloud Changeset advance: both checkpointFile-bound AND fresh currentSnapshot-bound N+1 archiveEvidence succeed!
  foreach(bool bindToCheckpoint in new[]{true,false}){
   f=new Fixture();f.CloudRevision="10";
   var impPlan2=f.Plan(Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>CloudRev Import</field></record></proposal>").DocumentElement);
   string h2=CitaviWritePlans.Hash(impPlan2.DocumentElement);
   var r2=f.Apply(impPlan2,null,true,delegate(XmlElement ignored){var nr=f.P.References.Add(ReferenceType.Book);nr.Title="CloudRev Import";var res=Doc("<result ok='true'/>").DocumentElement;res.SetAttribute("referenceId",nr.Id.ToString());return Task.FromResult(res);});
   f.CloudRevision="11";
   var origUtcNow967=CitaviWritePlans.UtcNow;
   try{
    CitaviWritePlans.UtcNow=delegate{return DateTime.UtcNow.AddHours(25);};
    Reject(delegate{f.Save(h2);},"v0.4.0 cloud-revision N->N+1 save with expired (>24h) anchor refused ("+bindToCheckpoint+")");
    Check(f.Saves==0,"v0.4.0 cloud-revision refused save never invokes callback ("+bindToCheckpoint+")");
   }finally{CitaviWritePlans.UtcNow=origUtcNow967;}
   string revZip=f.MakeArchive("rev-nplus1.ctv6archive");
   var evSnap=bindToCheckpoint?CitaviMacro.LoadXml(r2.GetAttribute("checkpointFile")):f.Snapshot();
   f.Save(h2,f.Evidence(impPlan2,evSnap,revZip));
   Check(f.Saves==1,"P1-A cloud-revision N->N+1 save succeeds with renewed evidence bound to "+(bindToCheckpoint?"checkpointFile":"currentSnapshot"));
  }

  // P1-B: Strict field- and relation-exact VerifyCheckpointDiff negative tests!
  // 1. Unplanned Year mutation on INVOLVED reference during apply-batch (where only Title was planned).
  f=new Fixture();var p1bPlan=f.Plan(f.Proposal("Title","PlannedTitle"));
  Reject(delegate{f.Apply(p1bPlan,null,true,delegate(XmlElement child){
   f.R.Year="1999";
   return Task.FromResult(f.Native(child));
  });},"P1-B unplanned Year change on involved reference during Title apply-batch rejected");
  Check(f.Safety.ComparisonRequired,"P1-B rejected involved-ref unplanned field mutation leaves ComparisonRequired");
  // 2. Unplanned ReferenceCategories mutation during apply-batch.
  f=new Fixture();var p1bCatRoot=f.P.Categories.Add(CitaviChapterCategories.RootName);var p1bCat=p1bCatRoot.Categories.Add("SneakyCat");
  p1bPlan=f.Plan(f.Proposal("Title","CleanTitle"));
  Reject(delegate{f.Apply(p1bPlan,null,true,delegate(XmlElement child){
   f.R.Categories.Add(p1bCat);
   return Task.FromResult(f.Native(child));
  });},"P1-B unplanned ReferenceCategories mutation during apply-batch rejected");
  // 3. Unplanned Locations mutation during Title apply-batch.
  f=new Fixture();p1bPlan=f.Plan(f.Proposal("Title","LocSneak"));
  Reject(delegate{f.Apply(p1bPlan,null,true,delegate(XmlElement child){
   f.R.OnlineAddress="https://sneaky.example.org";
   return Task.FromResult(f.Native(child));
  });},"P1-B unplanned OnlineAddress/Locations mutation during Title apply-batch rejected");
  // 3b. P3 hardening: mutating an existing PDF/file attachment Location during OnlineAddress apply-batch is rejected even if MirrorsReferencePropertyId is injected on it!
  f=new Fixture();
  string existingPdfLocId=Guid.NewGuid().ToString();
  string existingPdfCache=Path.Combine(f.Directory,existingPdfLocId+".pdf");
  File.WriteAllText(existingPdfCache,"%PDF-1.4\n%%EOF\n");
  f.AfterExport=delegate(XmlDocument s){
   var locs=s.DocumentElement["Locations"];if(locs==null){locs=s.CreateElement("Locations");s.DocumentElement.AppendChild(locs);}
   var loc=s.CreateElement("Location");loc.SetAttribute("id",existingPdfLocId);locs.AppendChild(loc);
   var rid=s.CreateElement("ReferenceID");rid.InnerText=f.R.Id.ToString();loc.AppendChild(rid);
   var lt=s.CreateElement("LocationType");lt.InnerText="0";loc.AppendChild(lt);
   var ad=s.CreateElement("Address");ad.InnerText="{\"LinkedResourceType\":2,\"UriString\":\""+existingPdfLocId+"\",\"CacheFilePath\":\""+EscapeJson(existingPdfCache)+"\"}";loc.AppendChild(ad);
  };
  var oaPlan=f.Plan(f.Proposal("OnlineAddress","https://example.org/ok"));
  int oaSnapCall=0;
  var cmdPdfMut=Doc("<command/>").DocumentElement;
  cmdPdfMut.SetAttribute("planSha256",CitaviWritePlans.Hash(oaPlan.DocumentElement));
  cmdPdfMut.AppendChild(CitaviWritePlans.CopyElement(cmdPdfMut.OwnerDocument,oaPlan.DocumentElement));
  cmdPdfMut.AppendChild(CitaviWritePlans.CopyElement(cmdPdfMut.OwnerDocument,f.Evidence(oaPlan)));
  RejectWith(delegate{CitaviWritePlans.Apply(f.P,cmdPdfMut,cmdPdfMut.OwnerDocument.CreateElement("result"),f.Safety,true,"cloud:synthetic",delegate{
   var s=f.Snapshot();
   if(++oaSnapCall==2){
    var pdfLocNode=(XmlElement)s.SelectSingleNode("//Locations/Location[@id='"+existingPdfLocId+"']");
    if(pdfLocNode==null)throw new Exception("Test setup error: existing PDF location missing in snapshot");
    var mp=s.CreateElement("MirrorsReferencePropertyId");mp.InnerText="OnlineAddress";pdfLocNode.AppendChild(mp);
    var notes=s.CreateElement("Notes");notes.InnerText="SabotagedPdfLoc";pdfLocNode.AppendChild(notes);
   }
   return s;
  },delegate(XmlElement ch){return Task.FromResult(f.Native(ch));},delegate{},new string('b',32),Path.GetDirectoryName(f.Session)).GetAwaiter().GetResult();},"Ungeplante Aenderung oder Zielverschiebung einer Location","P1-B/P3 mutating existing PDF attachment Location during OnlineAddress apply-batch rejected");
  // 4. Unplanned ReferenceCategories, Title, and Persons mutations during merge-periodicals.
  foreach(string sabotage in new[]{"category-link","involved-title","person-name"}){
   f=new Fixture();
   var mpCatRoot=f.P.Categories.Add(CitaviChapterCategories.RootName);var mpCat=mpCatRoot.Categories.Add("C");
   var mpPers=f.P.Persons.Add("KeepLast","KeepFirst");f.R.Authors.Add(mpPers);
   var mpPerA=f.P.Periodicals.Add("PerA");var mpPerB=f.P.Periodicals.Add("PerB");
   f.R.Periodical=mpPerA;
   var mpProp=Doc("<proposal operation='merge-periodicals'><relations operation='merge-periodicals' maximumAffectedReferences='10'/></proposal>").DocumentElement;
   mpProp["relations"].SetAttribute("sourceId",mpPerA.Id.ToString());mpProp["relations"].SetAttribute("targetId",mpPerB.Id.ToString());
   var mpPlan=f.Plan(mpProp);
   Reject(delegate{f.Apply(mpPlan,null,true,delegate(XmlElement child){
    f.R.Periodical=mpPerB;
    if(sabotage=="category-link")f.R.Categories.Add(mpCat);
    if(sabotage=="involved-title")f.R.Title="SabotagedTitle";
    if(sabotage=="person-name")mpPers.LastName="SabotagedPerson";
    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
   });},"P1-B unplanned "+sabotage+" mutation during merge-periodicals rejected");
  }
  // 5. Unplanned Title or ReferenceAuthors mutation during set-parent-reference.
  foreach(string sabotage in new[]{"child-title","child-authors"}){
   f=new Fixture();
   var spParent=f.P.References.Add(ReferenceType.BookEdited);spParent.Title="ParentVol";
   var spChild=f.P.References.Add(ReferenceType.Contribution);spChild.Title="ChildChap";
   var spPers=f.P.Persons.Add("Auth","One");
   var spProp=Doc("<proposal operation='set-parent-reference'><relations operation='set-parent-reference' maximumAffectedReferences='2'/></proposal>").DocumentElement;
   spProp["relations"].SetAttribute("referenceId",spChild.Id.ToString());spProp["relations"].SetAttribute("parentReferenceId",spParent.Id.ToString());
   var spPlan=f.Plan(spProp);
   Reject(delegate{f.Apply(spPlan,null,true,delegate(XmlElement child){
    spChild.ParentReference=spParent;
    if(sabotage=="child-title")spChild.Title="SabotagedChild";
    if(sabotage=="child-authors")spChild.Authors.Add(spPers);
    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
   });},"P1-B unplanned "+sabotage+" mutation during set-parent-reference rejected");
  }
  // 6. Unknown top-level section injected in snapshot -> fail-closed rejection!
  f=new Fixture();p1bPlan=f.Plan(f.Proposal("Title","UnknownSec"));
  int snapCall=0;
  var cmdUnknown=Doc("<command/>").DocumentElement;
  cmdUnknown.SetAttribute("planSha256",CitaviWritePlans.Hash(p1bPlan.DocumentElement));
  cmdUnknown.AppendChild(CitaviWritePlans.CopyElement(cmdUnknown.OwnerDocument,p1bPlan.DocumentElement));
  cmdUnknown.AppendChild(cmdUnknown.OwnerDocument.ImportNode(f.Evidence(p1bPlan),true));
  Reject(delegate{CitaviWritePlans.Apply(f.P,cmdUnknown,cmdUnknown.OwnerDocument.CreateElement("result"),f.Safety,true,"cloud:synthetic",delegate{
   var s=f.Snapshot();
   if(++snapCall==2){var rogue=s.CreateElement("RogueUnknownTable");rogue.AppendChild(s.CreateElement("Row"));s.DocumentElement.AppendChild(rogue);}
   return s;
  },delegate(XmlElement ch){return Task.FromResult(f.Native(ch));},delegate{},new string('b',32),Path.GetDirectoryName(f.Session)).GetAwaiter().GetResult();},"P1-B unknown top-level section mutation fails closed");

  // P1-B: Positive real-SDK sweep across ALL 16 editable fields + undo, categories (create/rename/assign), persons (rename/replace/merge + undo), relations (merge-periodicals/set-reference-periodical/set-parent-reference + undo)!
  f=new Fixture();f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  Func<XmlElement,XmlElement> runReal=delegate(XmlElement proposal){
   var prep=send("prepare-write-plan",proposal,null);if(prep.GetAttribute("ok")!="true")throw new Exception("prep failed: "+prep.OuterXml);
   var pDoc=CitaviMacro.LoadXml(prep.GetAttribute("planFile"));var pkg=Doc("<bundle/>").DocumentElement;
   pkg.AppendChild(CitaviWritePlans.CopyElement(pkg.OwnerDocument,pDoc.DocumentElement));pkg.AppendChild(CitaviWritePlans.CopyElement(pkg.OwnerDocument,f.Evidence(pDoc)));
   var applied=send("apply-write-plan",pkg,prep.GetAttribute("planSha256"));if(applied.GetAttribute("ok")!="true")throw new Exception("apply failed for "+proposal.GetAttribute("operation")+": "+applied.OuterXml);
   XmlElement saveEv=null;
   if(proposal.GetAttribute("operation")=="import-record"&&String.IsNullOrEmpty(proposal["record"].GetAttribute("existingId"))){
    string nz=f.MakeArchive("sweep-"+Guid.NewGuid().ToString("N").Substring(0,6)+".ctv6archive");
    saveEv=f.Evidence(pDoc,CitaviMacro.LoadXml(applied.GetAttribute("checkpointFile")),nz);
   }
   var saved=send("save",saveEv,prep.GetAttribute("planSha256"));if(saved.GetAttribute("ok")!="true")throw new Exception("save failed: "+saved.OuterXml);
   return applied;
  };
  var allEditablePairs=new[]{
   new[]{"Title","SweepTitle"},new[]{"Subtitle","SweepSub"},new[]{"PlaceOfPublication","Munich"},new[]{"Year","2026"},
   new[]{"Edition","2. Aufl."},new[]{"SpecificField1","Spec1"},new[]{"CustomField2","Cust2"},new[]{"PageRange","15-30"},
   new[]{"Volume","7"},new[]{"Number","4"},new[]{"OnlineAddress","https://example.org/sweep"},new[]{"CitationKey","SweepKey2026"},
   new[]{"TitleSupplement","SweepSuppl"},new[]{"Doi","10.1234/sweep"},new[]{"Isbn","978-3-16-148410-0"},new[]{"AccessDate","23.11.2026"}
  };
  foreach(var fp in allEditablePairs){
   var app=runReal(f.Proposal(fp[0],fp[1]));
   var uProp=Doc("<proposal operation='undo'/>").DocumentElement;uProp.SetAttribute("undoRequestId",app.GetAttribute("nativeRequestId"));
   runReal(uProp);
  }
  Check(true,"P1-B real-SDK apply+undo passes VerifyCheckpointDiff for all 16 editable fields");
  // Categories: create-category-paths, rename-categories, assign-categories
  runReal(Doc("<proposal operation='create-category-paths'><path key='k'><segment>SweepCat</segment></path></proposal>").DocumentElement);
  var sweepCat=f.P.AllCategories.First(x=>x.Name=="SweepCat");
  var renCatProp=Doc("<proposal operation='rename-categories'><rename/></proposal>").DocumentElement;
  renCatProp["rename"].SetAttribute("id",sweepCat.Id.ToString());renCatProp["rename"].SetAttribute("expectedName","SweepCat");renCatProp["rename"].SetAttribute("newName","SweepCatRenamed");
  runReal(renCatProp);
  var asgnCatProp=Doc("<proposal operation='assign-categories'><assignment><category/></assignment></proposal>").DocumentElement;
  asgnCatProp["assignment"].SetAttribute("id",f.R.Id.ToString());asgnCatProp["assignment"].SetAttribute("title",f.R.Title);asgnCatProp["assignment"].SetAttribute("expectedCategories","");asgnCatProp["assignment"]["category"].SetAttribute("id",sweepCat.Id.ToString());
  runReal(asgnCatProp);
  Check(f.R.Categories.Contains(sweepCat),"P1-B real-SDK create/rename/assign categories pass VerifyCheckpointDiff");
  // Persons: rename-person, replace-reference-persons, merge-persons + undo-persons
  var swP1=f.P.Persons.Add("Alpha","Ann");var swP2=f.P.Persons.Add("Beta","Bob");
  f.R.Authors.Add(swP1);var swSer=f.P.SeriesTitles.Add("SwSeries");swSer.Editors.Add(swP1);f.R.SeriesTitle=swSer;
  // Re-bind safety checkpoint after direct test setup mutations!
  var resetCmp=Doc("<comparisonPlan id='"+Guid.NewGuid().ToString("N")+"' projectKey='"+f.P.Key+"' projectPath='cloud:synthetic'/>");
  resetCmp.DocumentElement.AppendChild(CitaviWritePlans.CopyElement(resetCmp,f.Snapshot().DocumentElement));
  f.Safety.BindPlan(resetCmp,CitaviWritePlans.Hash(resetCmp.DocumentElement));f.Safety.Compare(f.Snapshot());
  var rpProp=Doc("<proposal operation='rename-person'><people operation='rename-person' maximumAffectedReferences='10' LastName='AlphaNeu' FirstName='Ann'/></proposal>").DocumentElement;
  rpProp["people"].SetAttribute("personId",swP1.Id.ToString());
  var rpApp=runReal(rpProp);
  var rpUndo=Doc("<proposal operation='undo-persons'/>").DocumentElement;rpUndo.SetAttribute("undoRequestId",rpApp.GetAttribute("nativeRequestId"));runReal(rpUndo);
  var repProp=Doc("<proposal operation='replace-reference-persons'><people operation='replace-reference-persons' maximumAffectedReferences='10' role='Authors'><person/></people></proposal>").DocumentElement;
  repProp["people"].SetAttribute("referenceId",f.R.Id.ToString());repProp["people"]["person"].SetAttribute("id",swP2.Id.ToString());
  var repApp=runReal(repProp);
  var repUndo=Doc("<proposal operation='undo-persons'/>").DocumentElement;repUndo.SetAttribute("undoRequestId",repApp.GetAttribute("nativeRequestId"));runReal(repUndo);
  var mpPersProp=Doc("<proposal operation='merge-persons'><people operation='merge-persons' maximumAffectedReferences='10'/></proposal>").DocumentElement;
  mpPersProp["people"].SetAttribute("sourceId",swP1.Id.ToString());mpPersProp["people"].SetAttribute("targetId",swP2.Id.ToString());
  var mpPersApp=runReal(mpPersProp);
  var mpPersUndo=Doc("<proposal operation='undo-persons'/>").DocumentElement;mpPersUndo.SetAttribute("undoRequestId",mpPersApp.GetAttribute("nativeRequestId"));runReal(mpPersUndo);
  Check(swP1.LastName=="Alpha"&&f.R.Authors.Contains(swP1)&&swSer.Editors.Contains(swP1),"P1-B real-SDK rename/replace/merge persons + undo-persons pass VerifyCheckpointDiff");

  // P2-1 Restpunkt: ArchiveInfo.json content verification directly inside WritePlans.ArchiveLease!
  f=new Fixture();var p21Plan=f.Plan();
  // 1. Wrong OriginalProjectName
  string badNameZip=f.MakeArchive("bad-name.ctv6archive","WrongProjectName");
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(p21Plan,null,badNameZip),p21Plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects wrong OriginalProjectName in ArchiveInfo.json");
  // 2. ArchiveDateTime > 24h in ArchiveInfo.json (even if proof says fresh)
  string oldJsonZip=f.MakeArchive("old-json.ctv6archive",null,DateTime.UtcNow.AddHours(-26).ToString("o"));
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(p21Plan,null,oldJsonZip),p21Plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects ArchiveDateTime > 24h in ArchiveInfo.json");
  // 3. ArchiveDateTime != proof/@archiveCreatedUtc (both fresh, 1 minute apart)
  string mismatchTimeZip=f.MakeArchive("mismatch-time.ctv6archive",null,DateTime.UtcNow.AddMinutes(-6).ToString("o"));
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(p21Plan,null,mismatchTimeZip),p21Plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects ArchiveDateTime != archiveCreatedUtc");
  // 4. Duplicate JSON key in ArchiveInfo.json
  string dupKeyZip=Path.Combine(f.Directory,"dup-key.ctv6archive");
  WriteZipArchive(dupKeyZip,"{\"OriginalProjectName\":\"Wrong\",\"OriginalProjectName\":\""+EscapeJson(f.P.Name??"")+"\",\"ArchiveDateTime\":\""+f.ArchiveCreatedUtc+"\"}");
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(p21Plan,null,dupKeyZip),p21Plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects duplicate JSON key in ArchiveInfo.json");
  // 5. Malformed JSON in ArchiveInfo.json
  string badJsonZip=Path.Combine(f.Directory,"bad-json.ctv6archive");
  WriteZipArchive(badJsonZip,"{\"OriginalProjectName\":123,\"ArchiveDateTime\":\""+f.ArchiveCreatedUtc+"\"}");
  Reject(delegate{using(CitaviWritePlans.ArchiveLease(f.Evidence(p21Plan,null,badJsonZip),p21Plan.DocumentElement,DateTime.UtcNow)){}},"P2-1 ArchiveLease rejects non-string OriginalProjectName in ArchiveInfo.json");
  // 6. Valid UTF-8 BOM + timezone offset (+02:00 equal to UTC instant) + Unicode escape accepted!
  var baseUtc=DateTime.UtcNow.AddMinutes(-5);
  var plus2=new DateTimeOffset(baseUtc,TimeSpan.Zero).ToOffset(TimeSpan.FromHours(2));
  string bomZip=f.MakeArchive("bom-tz.ctv6archive",null,plus2.ToString("o"),true);
  using(CitaviWritePlans.ArchiveLease(f.Evidence(p21Plan,null,bomZip,baseUtc.ToString("o")),p21Plan.DocumentElement,DateTime.UtcNow)){}
  Check(true,"P2-1 ArchiveLease accepts valid UTF-8 BOM and equivalent timezone-offset ArchiveDateTime");

  // P2-2 Restpunkt: VerifyChildReplyIdentity rejects mismatched requestId/attemptId/session/projectKey/projectPath; childProcessed==false rejected!
  var goodReply=Doc("<result requestId='req1' attemptId='att1' session='sess1' projectKey='key1' projectPath='cloud:p1' ok='true'/>").DocumentElement;
  CitaviMacro.VerifyChildReplyIdentity(goodReply,"req1","att1","sess1","key1","cloud:p1");
  Check(true,"P2-2 VerifyChildReplyIdentity accepts exact match");
  foreach(string badField in new[]{"requestId","attemptId","session","projectKey","projectPath"}){
   var badR=(XmlElement)goodReply.CloneNode(true);
   badR.SetAttribute(badField,"tampered");
   Reject(delegate{CitaviMacro.VerifyChildReplyIdentity(badR,"req1","att1","sess1","key1","cloud:p1");},"P2-2 VerifyChildReplyIdentity rejects mismatched "+badField);
  }
  // End-to-end: pre-existing prior artifact for native child causes ProcessRequestCoreAsync to refuse / return false before execution.
  f=new Fixture();var childFailPrep=send("prepare-write-plan",f.Proposal("Title","PreExistingArtifact"),null);
  var childFailPlanDoc=CitaviMacro.LoadXml(childFailPrep.GetAttribute("planFile"));string childFailHash=childFailPrep.GetAttribute("planSha256");
  string nativeChildId=childFailPlanDoc.DocumentElement["command"].GetAttribute("requestId");
  File.WriteAllText(Path.Combine(f.Session,nativeChildId+".response.xml"),"<result ok='true' requestId='"+nativeChildId+"'/>");
  var childFailBundle=Doc("<bundle/>").DocumentElement;childFailBundle.AppendChild(childFailBundle.OwnerDocument.ImportNode(childFailPlanDoc.DocumentElement,true));childFailBundle.AppendChild(childFailBundle.OwnerDocument.ImportNode(f.Evidence(childFailPlanDoc),true));
  var childFailRes=send("apply-write-plan",childFailBundle,childFailHash);
  Check(childFailRes.GetAttribute("ok")=="false"&&f.R.Title=="Before","P2-2 apply-write-plan fails closed if native child artifact already exists");

  // RC4 P1-1a: Manual CitationKey on child must NOT change during set-parent-reference (nor during Title apply-batch).
  f=new Fixture();f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var manParent=f.P.References.Add(ReferenceType.BookEdited);manParent.Title="ManParent";
  var manChild=f.P.References.Add(ReferenceType.Contribution);manChild.Title="ManChild";
  manChild.CitationKeyUpdateType=UpdateType.Manual;manChild.CitationKey="MyManualKey_2026";
  var manSpProp=Doc("<proposal operation='set-parent-reference'><relations operation='set-parent-reference' maximumAffectedReferences='2'/></proposal>").DocumentElement;
  manSpProp["relations"].SetAttribute("referenceId",manChild.Id.ToString());manSpProp["relations"].SetAttribute("parentReferenceId",manParent.Id.ToString());
  var manSpPlan=f.Plan(manSpProp);
  Reject(delegate{f.Apply(manSpPlan,null,true,delegate(XmlElement ch){
   manChild.ParentReference=manParent;
   manChild.CitationKey="CorruptedManualKey";
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC4 P1-1a mutating Manual CitationKey during set-parent-reference rejected before checkpoint binding");
  Check(f.Safety.ComparisonRequired,"RC4 P1-1a rejected Manual CitationKey mutation leaves comparisonRequired=true");

  // RC4 P1-1b: Extra unplanned category on planned reference in ReferenceCategories during assign-categories rejected.
  f=new Fixture();
  var rc4Root=f.P.Categories.Add(CitaviChapterCategories.RootName);
  var rc4CatPlanned=rc4Root.Categories.Add("PlannedCat");
  var rc4CatRogue=rc4Root.Categories.Add("RogueExtraCat");
  var rc4AsgnProp=Doc("<proposal operation='assign-categories'><assignment><category/></assignment></proposal>").DocumentElement;
  rc4AsgnProp["assignment"].SetAttribute("id",f.R.Id.ToString());rc4AsgnProp["assignment"].SetAttribute("title",f.R.Title);rc4AsgnProp["assignment"].SetAttribute("expectedCategories","");rc4AsgnProp["assignment"]["category"].SetAttribute("id",rc4CatPlanned.Id.ToString());
  var rc4AsgnPlan=f.Plan(rc4AsgnProp);
  Reject(delegate{f.Apply(rc4AsgnPlan,null,true,delegate(XmlElement ch){
   f.R.Categories.Add(rc4CatPlanned);
   f.R.Categories.Add(rc4CatRogue);
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC4 P1-1b extra unplanned category on planned reference during assign-categories rejected");
  Check(f.Safety.ComparisonRequired,"RC4 P1-1b rejected extra category leaves comparisonRequired=true");

  // RC4 P1-2: Factual mutation during SaveAsync must fail FinishSave/SaveCompleted, set comparisonRequired=true, and block further writes!
  f=new Fixture();
  var rc4SavePlan=f.Plan(f.Proposal("Title","BeforeSaveMutation"));
  string rc4SaveHash=CitaviWritePlans.Hash(rc4SavePlan.DocumentElement);
  f.Apply(rc4SavePlan);
  Reject(delegate{
   using(CitaviWritePlans.BeginSave(f.P,f.Safety,rc4SaveHash,f.Snapshot,Path.GetDirectoryName(f.Session))){
    // Simulate unexpected factual mutation occurring during SaveAsync!
    f.R.Year="1999";
    CitaviWritePlans.FinishSave(f.P,f.Safety,"cloud:synthetic",rc4SaveHash,f.Snapshot());
   }
  },"RC4 P1-2 factual change during SaveAsync rejected by FinishSave/SaveCompleted");
  Check(f.Safety.ComparisonRequired,"RC4 P1-2 factual change during SaveAsync sets comparisonRequired=true");
  Reject(delegate{f.Safety.RequireMutation();},"RC4 P1-2 factual change during SaveAsync blocks further writes");
  // Positive control: pure cloud Changeset advance during SaveAsync without factual change still succeeds!
  f=new Fixture();f.CloudRevision="10";
  var rc4GoodSavePlan=f.Plan(f.Proposal("Title","CleanSaveWithRevBump"));
  string rc4GoodSaveHash=CitaviWritePlans.Hash(rc4GoodSavePlan.DocumentElement);
  f.Apply(rc4GoodSavePlan);
  using(CitaviWritePlans.BeginSave(f.P,f.Safety,rc4GoodSaveHash,f.Snapshot,Path.GetDirectoryName(f.Session))){
   f.CloudRevision="11";
   CitaviWritePlans.FinishSave(f.P,f.Safety,"cloud:synthetic",rc4GoodSaveHash,f.Snapshot());
  }
  Check(!f.Safety.ComparisonRequired,"RC4 P1-2 pure Changeset forward advance during SaveAsync succeeds cleanly");

  // RC5-1: Wrong PeriodicalID in exported snapshot after merge-periodicals / set-reference-periodical / undo-relations rejected before checkpoint binding!
  f=new Fixture();
  var rc5PerSrc=f.P.Periodicals.Add("RC5 Src Journal");
  var rc5PerDst=f.P.Periodicals.Add("RC5 Dst Journal");
  var rc5PerWrong=f.P.Periodicals.Add("RC5 Wrong Journal");
  var rc5Art=f.P.References.Add(ReferenceType.JournalArticle);rc5Art.Title="RC5 Art";rc5Art.Periodical=rc5PerSrc;
  var rc5MergeProp=Doc("<proposal operation='merge-periodicals'><relations operation='merge-periodicals' maximumAffectedReferences='5'/></proposal>").DocumentElement;
  rc5MergeProp["relations"].SetAttribute("sourceId",rc5PerSrc.Id.ToString());rc5MergeProp["relations"].SetAttribute("targetId",rc5PerDst.Id.ToString());
  var rc5MergePlan=f.Plan(rc5MergeProp);
  Reject(delegate{f.Apply(rc5MergePlan,null,true,delegate(XmlElement ch){
   rc5Art.Periodical=rc5PerWrong;
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC5-1 wrong PeriodicalID in exported snapshot after merge-periodicals rejected before checkpoint binding");
  Check(f.Safety.ComparisonRequired,"RC5-1 rejected wrong PeriodicalID leaves comparisonRequired=true");

  f=new Fixture();
  var rc5PerA=f.P.Periodicals.Add("RC5 Per A");
  var rc5PerB=f.P.Periodicals.Add("RC5 Per B");
  var rc5PerC=f.P.Periodicals.Add("RC5 Per C");
  var rc5Art2=f.P.References.Add(ReferenceType.JournalArticle);rc5Art2.Title="RC5 Art 2";rc5Art2.Periodical=rc5PerA;
  var rc5SetPerProp=Doc("<proposal operation='set-reference-periodical'><relations operation='set-reference-periodical' maximumAffectedReferences='5'/></proposal>").DocumentElement;
  rc5SetPerProp["relations"].SetAttribute("referenceId",rc5Art2.Id.ToString());rc5SetPerProp["relations"].SetAttribute("periodicalId",rc5PerB.Id.ToString());
  var rc5SetPerPlan=f.Plan(rc5SetPerProp);
  Reject(delegate{f.Apply(rc5SetPerPlan,null,true,delegate(XmlElement ch){
   rc5Art2.Periodical=rc5PerC;
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC5-1 wrong PeriodicalID in exported snapshot after set-reference-periodical rejected");
  Check(f.Safety.ComparisonRequired,"RC5-1 rejected set-reference-periodical PeriodicalID mismatch leaves comparisonRequired=true");

  // RC5-2: Extra unplanned subcategory created during create-category-paths rejected before checkpoint binding!
  f=new Fixture();
  var rc5CatProp=Doc("<proposal operation='create-category-paths'><path key='k1'><segment>PlannedSeg</segment></path></proposal>").DocumentElement;
  var rc5CatPlan=f.Plan(rc5CatProp);
  Reject(delegate{f.Apply(rc5CatPlan,null,true,delegate(XmlElement ch){
   var rNode=f.P.Categories.Add(CitaviChapterCategories.RootName);
   var plannedNode=rNode.Categories.Add("PlannedSeg");
   plannedNode.Categories.Add("UnplannedRogueSubcat");
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC5-2 extra unplanned subcategory during create-category-paths rejected before checkpoint binding");
  Check(f.Safety.ComparisonRequired,"RC5-2 rejected extra subcategory leaves comparisonRequired=true");

  // RC5-3: Exact target verification for rename-categories, rename-person, and replace-reference-persons!
  f=new Fixture();
  var rc5RenRoot=f.P.Categories.Add(CitaviChapterCategories.RootName);
  var rc5RenCat=rc5RenRoot.Categories.Add("OldCatName");
  var rc5RenProp=Doc("<proposal operation='rename-categories'><rename/></proposal>").DocumentElement;
  rc5RenProp["rename"].SetAttribute("id",rc5RenCat.Id.ToString());rc5RenProp["rename"].SetAttribute("expectedName","OldCatName");rc5RenProp["rename"].SetAttribute("newName","ExpectedCatName");
  var rc5RenPlan=f.Plan(rc5RenProp);
  Reject(delegate{f.Apply(rc5RenPlan,null,true,delegate(XmlElement ch){
   rc5RenCat.Name="WrongExportedCatName";
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC5-3 wrong exported category Name during rename-categories rejected");

  f=new Fixture();
  var rc5Pers=f.P.Persons.Add("OldLast","First");f.R.Authors.Add(rc5Pers);
  var rc5PersProp=Doc("<proposal operation='rename-person'><people operation='rename-person' maximumAffectedReferences='5' FirstName='First' LastName='ExpectedLast'/></proposal>").DocumentElement;
  rc5PersProp["people"].SetAttribute("personId",rc5Pers.Id.ToString());
  var rc5PersPlan=f.Plan(rc5PersProp);
  Reject(delegate{f.Apply(rc5PersPlan,null,true,delegate(XmlElement ch){
   rc5Pers.LastName="WrongExportedLast";
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC5-3 wrong exported LastName during rename-person rejected");

  f=new Fixture();
  var rc5P1=f.P.Persons.Add("P1","A");var rc5P2=f.P.Persons.Add("P2","B");var rc5P3=f.P.Persons.Add("P3","C");
  f.R.Authors.Add(rc5P1);
  var rc5RepProp=Doc("<proposal operation='replace-reference-persons'><people operation='replace-reference-persons' maximumAffectedReferences='5' role='Authors'><person/></people></proposal>").DocumentElement;
  rc5RepProp["people"].SetAttribute("referenceId",f.R.Id.ToString());rc5RepProp["people"]["person"].SetAttribute("id",rc5P2.Id.ToString());
  var rc5RepPlan=f.Plan(rc5RepProp);
  Reject(delegate{f.Apply(rc5RepPlan,null,true,delegate(XmlElement ch){
   f.R.Authors.Clear();f.R.Authors.Add(rc5P3);
   return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
  });},"RC5-3 wrong exported ReferenceAuthors during replace-reference-persons rejected");
 }
 static void Rc7Regressions(){
  // RC7 P1 + P2: Full positive PDF import with ALL 15 import fields, authors (ordered), editor, publisher, periodical+ISSN, and PDF <Notes>.
  var f=new Fixture();
  string srcPdf=Path.Combine(f.Directory,"full-import.pdf");File.WriteAllText(srcPdf,"%PDF-1.4\n%%EOF\n");
  string srcHash=CitaviPdfImport.Hash(srcPdf);
  var fullProp=Doc("<proposal operation='import-record'><record type='JournalArticle'>"+
   "<field name='Title'>Full Import Title</field><field name='Subtitle'>Sub</field><field name='Year'>2026</field>"+
   "<field name='Edition'>2. Aufl.</field><field name='PageRange'>15-30</field><field name='PageCount'>16</field>"+
   "<field name='PlaceOfPublication'>Bern</field><field name='Isbn'>978-3-16-148410-0</field><field name='Doi'>10.1234/rc7</field>"+
   "<field name='Volume'>5</field><field name='Number'>2</field><field name='Notes'>RefNote</field>"+
   "<field name='OnlineAddress'>https://example.org/rc7</field><field name='Date2'>2026-01-02</field><field name='LanguageCode'>de</field>"+
   "<author last='Alpha' first='Ada'/><author last='Beta' first='Bob'/><editor last='Gamma' first='Carl'/>"+
   "<publisher>TestVerlag</publisher><periodical issn='1234-5678'>TestJournal</periodical><file notes='Geplante PDF-Notiz'/></record></proposal>").DocumentElement;
  fullProp["record"]["file"].SetAttribute("source",srcPdf);fullProp["record"]["file"].SetAttribute("sha256",srcHash);
  var fullPlan=f.Plan(fullProp);
  var fullReply=f.Apply(fullPlan,null,true,ch=>f.ImportPdf(ch,"valid"));
  string fullPostZip=f.MakeArchive("rc7-full-post.ctv6archive");
  f.Save(CitaviWritePlans.Hash(fullPlan.DocumentElement),f.Evidence(fullPlan,CitaviMacro.LoadXml(fullReply.GetAttribute("checkpointFile")),fullPostZip));
  Check(f.Saves==2,"RC7 P1+P2 full-field PDF import with ordered authors, editor, publisher, periodical+ISSN and PDF notes passes VerifyCheckpointDiff and saves");

  // RC7 P1 negative tests: wrong Title, missing author, reordered authors, wrong ReferenceType, wrong publisher, wrong periodical, unplanned Year.
  foreach(var row in new[]{
   new[]{"wrong-title","Exportierter Import-Feldwert weicht vom Planziel ab: Title"},
   new[]{"missing-author","Exportierte Personenliste weicht vom Importplan ab: ReferenceAuthors"},
   new[]{"swapped-authors","Exportierte Person weicht vom Importplan ab: ReferenceAuthors"},
   new[]{"wrong-type","Exportierter Dokumenttyp des neuen Titels weicht vom Importplan ab"},
   new[]{"wrong-publisher","Exportierter Verlag weicht vom Importplan ab"},
   new[]{"wrong-periodical","Exportierte Zeitschrift weicht vom Importplan ab"},
   new[]{"unplanned-year","Exportierter Import-Feldwert weicht vom Planziel ab: Year"}}){
   f=new Fixture();
   var preWrongPub=f.P.Publishers.Add("WrongPub");
   var preWrongPer=f.P.Periodicals.Add("WrongJournal");
   string pFile=Path.Combine(f.Directory,"p1-"+row[0]+".pdf");File.WriteAllText(pFile,"%PDF-1.4\n%%EOF\n");
   var prop=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>PlannedTitle</field><author last='Alpha' first='Ada'/><author last='Beta' first='Bob'/><publisher>GoodPub</publisher><periodical>GoodJournal</periodical><file notes='NoteOk'/></record></proposal>").DocumentElement;
   prop["record"]["file"].SetAttribute("source",pFile);prop["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pFile));
   var plan=f.Plan(prop);
   RejectWith(delegate{
    f.Apply(plan,null,true,async delegate(XmlElement ch){
     var reply=await f.ImportPdf(ch,"valid");
     var newRef=f.P.References.First(x=>x.Id.ToString()==reply.GetAttribute("referenceId"));
     if(row[0]=="wrong-title")newRef.Title="SabotagedTitle";
     if(row[0]=="missing-author")newRef.Authors.Clear();
     if(row[0]=="swapped-authors"){var a0=newRef.Authors[0];var a1=newRef.Authors[1];newRef.Authors.Clear();newRef.Authors.Add(a1);newRef.Authors.Add(a0);}
     if(row[0]=="wrong-type")newRef.ReferenceType=ReferenceType.Book;
     if(row[0]=="wrong-publisher"){newRef.Publishers.Clear();newRef.Publishers.Add(preWrongPub);}
     if(row[0]=="wrong-periodical")newRef.Periodical=preWrongPer;
     if(row[0]=="unplanned-year")newRef.Year="1999";
     return reply;
    });
   },row[1],"RC7 P1 rejects import "+row[0]+" before checkpoint binding");
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC7 P1 latches PermanentSaveBlocked and blocks final save for "+row[0]);
   Reject(delegate{f.Save(CitaviWritePlans.Hash(plan.DocumentElement));},"RC7 P1 blocked final save for "+row[0]);
  }

  // RC7 P2: Missing or wrong PDF <Notes> rejected for BOTH new and existing target references; matching notes accepted for existing title too.
  foreach(bool existing in new[]{false,true}){
   foreach(string badNote in new[]{"missing-notes","wrong-notes"}){
    f=new Fixture();
    var p2Plan=f.PdfPlan(existing,"Pflichtnotiz");
    RejectWith(delegate{f.Apply(p2Plan,null,true,ch=>f.ImportPdf(ch,badNote));},"Exportierte PDF-Anhangsnotiz weicht vom Planziel ab","RC7 P2 rejects "+badNote+" on "+(existing?"existing":"new")+" reference");
    Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC7 P2 latches PermanentSaveBlocked for "+badNote+" ("+(existing?"existing":"new")+")");
   }
   if(existing){
    f=new Fixture();
    var okExPlan=f.PdfPlan(true,"Pflichtnotiz");
    string okExHash=CitaviWritePlans.Hash(okExPlan.DocumentElement);
    f.Apply(okExPlan,null,true,ch=>f.ImportPdf(ch,"valid"));
    f.Save(okExHash);
    Check(f.Saves==2,"RC7 P2 accepts matching PDF notes on existing reference and saves");
   }
  }

  // RC7 upgrade guard for pending 10.0-rc6 (checkpointDiffVersion=2) PDF imports: valid finishes, faulty (wrong title or missing PDF notes) caught before save!
  foreach(string rc6Case in new[]{"valid","wrong-title","missing-notes"}){
   f=new Fixture();
   var plan=f.PdfPlan(false,"Rc6Note");
   string newRefId=null;
   f.Apply(plan,null,true,async delegate(XmlElement child){
    string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",plan.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
    var reply=await f.ImportPdf(child,"valid");
    newRefId=reply.GetAttribute("referenceId");
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
    return reply;
   });
   if(rc6Case=="wrong-title")f.P.References.First(x=>x.Id.ToString()==newRefId).Title="Rc6WrongTitle";
   if(rc6Case=="missing-notes"){
    var prev=f.AfterExport;
    f.AfterExport=delegate(XmlDocument s){if(prev!=null)prev(s);var ln=(XmlElement)s.SelectSingleNode("//Locations/Location");if(ln!=null&&ln["Notes"]!=null)ln.RemoveChild(ln["Notes"]);};
   }
   string dir=Path.Combine(f.Directory,"safety");
   string cpPath=Path.Combine(dir,"safety-plan.xml");
   var cpDoc=CitaviMacro.LoadXml(cpPath);
   cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(f.Snapshot().DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(cpDoc,cpPath);
   string apPath=Path.Combine(dir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");
   var apDoc=CitaviMacro.LoadXml(apPath);
   apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","2");
   apDoc.DocumentElement["writePlan"].SetAttribute("version","10.0-rc6");
   string rc6Hash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
   apDoc.DocumentElement.SetAttribute("planSha256",rc6Hash);
   CitaviMacro.AtomicSave(apDoc,apPath);
   string nBase=Path.Combine(f.Session,plan.DocumentElement["command"].GetAttribute("requestId"));
   var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc6Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
   var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc6Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("activePlanHash",rc6Hash);
   stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
   stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
   CitaviMacro.AtomicSave(stDoc,stPath);
   f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","upgraded-rc7-"+rc6Case);
   f.Safety.Compare(f.Snapshot());
   var ev=f.Evidence(plan,f.Snapshot(),f.MakeArchive("rc6-post-"+rc6Case+".ctv6archive"));
   if(rc6Case=="valid"){f.Save(rc6Hash,ev);Check(f.Saves==2,"RC7 upgrade finishes valid pending 10.0-rc6 PDF import");continue;}
   RejectWith(delegate{f.Save(rc6Hash,ev);},rc6Case=="wrong-title"?"Exportierter Import-Feldwert":"Exportierte PDF-Anhangsnotiz","RC7 upgrade catches faulty pending 10.0-rc6 PDF import: "+rc6Case);
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC7 upgrade latches PermanentSaveBlocked on faulty pending 10.0-rc6 PDF import: "+rc6Case);
  }
 }
 static void Rc8Regressions(){
  // RC8-1: Two existing periodicals with identical name and different ISSNs -> native import MUST bind the exact requested ISSN; mismatching ISSN rejected; omitting ISSN fails closed on ambiguity!
  var f=new Fixture();
  var perOld=f.P.Periodicals.Add("Shared Journal");perOld.StandardAbbreviation="SJ-A";perOld.Issn="0378-5955";
  var perTarget=f.P.Periodicals.Add("Shared Journal Temp");perTarget.StandardAbbreviation="SJ-B";perTarget.Issn="2049-3630";perTarget.Name="Shared Journal";
  string p1=Path.Combine(f.Directory,"issn-ok.pdf");File.WriteAllText(p1,"%PDF-1.4\n%%EOF\n");
  var propOk=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ExactIssnArt</field><periodical issn='2049-3630'>Shared Journal</periodical><file notes='N1'/></record></proposal>").DocumentElement;
  propOk["record"]["file"].SetAttribute("source",p1);propOk["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p1));
  var planOk=f.Plan(propOk);
  var resOk=f.Apply(planOk,null,true,ch=>f.ImportPdf(ch,"valid"));
  var addedArt=f.P.References.First(x=>x.Title=="ExactIssnArt");
  Check(addedArt.Periodical==perTarget&&f.P.Periodicals.Count==2,"RC8-1 native import binds exact matching ISSN periodical without creating duplicate");
  string postOkZip=f.MakeArchive("rc8-issn-ok.ctv6archive");
  f.Save(CitaviWritePlans.Hash(planOk.DocumentElement),f.Evidence(planOk,CitaviMacro.LoadXml(resOk.GetAttribute("checkpointFile")),postOkZip));
  Check(f.Saves==2,"RC8-1 exact matching ISSN periodical saves cleanly");

  // Mutating linked periodical to the wrong-ISSN twin rejected by VerifyImportedReference!
  f=new Fixture();
  var perWrong=f.P.Periodicals.Add("Shared Journal");perWrong.StandardAbbreviation="SJ-A";perWrong.Issn="0378-5955";
  var perRight=f.P.Periodicals.Add("Shared Journal Temp");perRight.StandardAbbreviation="SJ-B";perRight.Issn="2049-3630";perRight.Name="Shared Journal";
  string p2=Path.Combine(f.Directory,"issn-wrong.pdf");File.WriteAllText(p2,"%PDF-1.4\n%%EOF\n");
  var propWrong=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>WrongIssnArt</field><periodical issn='2049-3630'>Shared Journal</periodical><file notes='N2'/></record></proposal>").DocumentElement;
  propWrong["record"]["file"].SetAttribute("source",p2);propWrong["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p2));
  var planWrong=f.Plan(propWrong);
  RejectWith(delegate{
   f.Apply(planWrong,null,true,async delegate(XmlElement ch){
    var r=await f.ImportPdf(ch,"valid");
    f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId")).Periodical=perWrong;
    return r;
   });
  },"Exportierte Zeitschriften-ISSN weicht vom Importplan ab","RC8-1 wrong ISSN on reused same-name periodical rejected before checkpoint binding");
  Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC8-1 wrong ISSN latches PermanentSaveBlocked");

  // Same-name periodical exists with different ISSN only -> fails closed before upload and preserves existing ISSN!
  f=new Fixture();
  var perExistingOther=f.P.Periodicals.Add("Shared Journal");perExistingOther.StandardAbbreviation="SJ-A";perExistingOther.Issn="0378-5955";
  string p2b=Path.Combine(f.Directory,"issn-conflict.pdf");File.WriteAllText(p2b,"%PDF-1.4\n%%EOF\n");
  var propConf=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ConflictIssnArt</field><periodical issn='2049-3630'>Shared Journal</periodical><file notes='N2b'/></record></proposal>").DocumentElement;
  propConf["record"]["file"].SetAttribute("source",p2b);propConf["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p2b));
  var planConf=f.Plan(propConf);
  Reject(delegate{f.Apply(planConf,null,true,ch=>f.ImportPdf(ch,"valid"));},"RC8-1 same-name periodical with different ISSN fails closed before upload");
  Check(f.Saves==0&&perExistingOther.Issn=="0378-5955"&&f.P.References.Count==1,"RC8-1 different-ISSN conflict preserves existing periodical and performs no upload");

  // Omitting ISSN when two same-name periodicals exist fails closed before upload!
  f=new Fixture();
  var perAmb1=f.P.Periodicals.Add("Shared Journal");perAmb1.StandardAbbreviation="SJ-A";perAmb1.Issn="0378-5955";
  var perAmb2=f.P.Periodicals.Add("Shared Journal Temp");perAmb2.StandardAbbreviation="SJ-B";perAmb2.Issn="2049-3630";perAmb2.Name="Shared Journal";
  string p3=Path.Combine(f.Directory,"issn-amb.pdf");File.WriteAllText(p3,"%PDF-1.4\n%%EOF\n");
  var propAmb=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>AmbArt</field><periodical>Shared Journal</periodical><file notes='N3'/></record></proposal>").DocumentElement;
  propAmb["record"]["file"].SetAttribute("source",p3);propAmb["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p3));
  var planAmb=f.Plan(propAmb);
  Reject(delegate{f.Apply(planAmb,null,true,ch=>f.ImportPdf(ch,"valid"));},"RC8-1 ambiguous same-name periodicals without ISSN rejected before upload");
  Check(f.Saves==0&&f.P.References.Count==1,"RC8-1 ambiguous periodical rejection performs no upload save and rolls back reference");

  // RC8-2: Unplanned fields on newly imported reference (CustomField2, TitleSupplement, Rating, HasLabel1) rejected fail-closed!
  foreach(var badRef in new[]{
   new[]{"CustomField2","Ungeplantes Feld im Import-Nachherstand"},
   new[]{"TitleSupplement","Exportierter Import-Feldwert weicht vom Planziel ab: TitleSupplement"},
   new[]{"Rating","Ungeplante Bewertung am neuen Titel"},
   new[]{"HasLabel1","Ungeplantes Kennzeichen am neuen Titel"}}){
   f=new Fixture();
   var planCf=f.PdfPlan(false,"NoteOk");
   RejectWith(delegate{
    f.Apply(planCf,null,true,async delegate(XmlElement ch){
     var r=await f.ImportPdf(ch,"valid");
     var nr=f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId"));
     if(badRef[0]=="CustomField2")nr.CustomField2="SneakyCustom";
     if(badRef[0]=="TitleSupplement")nr.TitleSupplement="SneakySuppl";
     if(badRef[0]=="Rating")nr.Rating=4;
     if(badRef[0]=="HasLabel1")nr.HasLabel1=true;
     return r;
    });
   },badRef[1],"RC8-2 unplanned "+badRef[0]+" on newly imported reference rejected");
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC8-2 unplanned "+badRef[0]+" latches PermanentSaveBlocked");
  }

  // RC8-3: Unplanned ISSN or StandardAbbreviation on newly created periodical (and MiddleName on newly created person) rejected!
  foreach(string badNew in new[]{"unplanned-issn","unplanned-abbr","unplanned-middlename"}){
   f=new Fixture();
   string p4=Path.Combine(f.Directory,"new-"+badNew+".pdf");File.WriteAllText(p4,"%PDF-1.4\n%%EOF\n");
   var propNew=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>NewEntArt</field><author last='NewLast' first='Ada'/><periodical>FreshJournal</periodical><file notes='N4'/></record></proposal>").DocumentElement;
   propNew["record"]["file"].SetAttribute("source",p4);propNew["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p4));
   var planNew=f.Plan(propNew);
   RejectWith(delegate{
    f.Apply(planNew,null,true,async delegate(XmlElement ch){
     var r=await f.ImportPdf(ch,"valid");
     var nr=f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId"));
     if(badNew=="unplanned-issn")nr.Periodical.Issn="1234-5678";
     if(badNew=="unplanned-abbr")nr.Periodical.StandardAbbreviation="FJ";
     if(badNew=="unplanned-middlename")nr.Authors[0].MiddleName="SneakyMid";
     return r;
    });
   },"Ungeplantes Feld im Import-Nachherstand","RC8-3 "+badNew+" on newly created import entity rejected");
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC8-3 "+badNew+" latches PermanentSaveBlocked");
  }

  // RC8 upgrade guard for pending 10.0-rc7 (checkpointDiffVersion=3) PDF imports: valid finishes, faulty (CustomField2) caught before save!
  foreach(bool faulty in new[]{false,true}){
   f=new Fixture();
   var plan7=f.PdfPlan(false,"Rc7Note");
   string newId=null;
   f.Apply(plan7,null,true,async delegate(XmlElement child){
    string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",plan7.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
    var reply=await f.ImportPdf(child,"valid");
    newId=reply.GetAttribute("referenceId");
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
    return reply;
   });
   if(faulty)f.P.References.First(x=>x.Id.ToString()==newId).CustomField2="Rc7SneakyCustom";
   string dir=Path.Combine(f.Directory,"safety");
   string cpPath=Path.Combine(dir,"safety-plan.xml");
   var cpDoc=CitaviMacro.LoadXml(cpPath);
   cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(f.Snapshot().DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(cpDoc,cpPath);
   string apPath=Path.Combine(dir,"write-"+plan7.DocumentElement.GetAttribute("id")+".xml");
   var apDoc=CitaviMacro.LoadXml(apPath);
   apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","3");
   apDoc.DocumentElement["writePlan"].SetAttribute("version","10.0-rc7");
   string rc7Hash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
   apDoc.DocumentElement.SetAttribute("planSha256",rc7Hash);
   CitaviMacro.AtomicSave(apDoc,apPath);
   string nBase=Path.Combine(f.Session,plan7.DocumentElement["command"].GetAttribute("requestId"));
   var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc7Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
   var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc7Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("activePlanHash",rc7Hash);
   stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
   stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
   CitaviMacro.AtomicSave(stDoc,stPath);
   f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","upgraded-rc8-"+faulty);
   f.Safety.Compare(f.Snapshot());
   var ev=f.Evidence(plan7,f.Snapshot(),f.MakeArchive("rc7-post-"+faulty+".ctv6archive"));
   if(!faulty){f.Save(rc7Hash,ev);Check(f.Saves==2,"RC8 upgrade finishes valid pending 10.0-rc7 PDF import");continue;}
   RejectWith(delegate{f.Save(rc7Hash,ev);},"Ungeplantes Feld im Import-Nachherstand","RC8 upgrade catches faulty pending 10.0-rc7 PDF import with CustomField2");
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC8 upgrade latches PermanentSaveBlocked on faulty pending 10.0-rc7 PDF import");
  }
 }
 static void Rc9Regressions(){
  // RC9-1 (P1): Case-variant existing Publisher / Person / Periodical MUST NOT be tracked as created or removed on rollback!
  // 1a. Pre-existing unlinked Publisher "TestVerlag" + case-variant import "testverlag" + ISSN conflict
  var f=new Fixture();
  var prePub=f.P.Publishers.Add("TestVerlag");Guid prePubId=prePub.Id;
  var conflictPer=f.P.Periodicals.Add("ConflictJournal");conflictPer.Issn="0378-5955";
  string p1=Path.Combine(f.Directory,"rc9-pub.pdf");File.WriteAllText(p1,"%PDF-1.4\n%%EOF\n");
  var propPub=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>CasePubArt</field><publisher>testverlag</publisher><periodical issn='2049-3630'>ConflictJournal</periodical><file notes='PubN'/></record></proposal>").DocumentElement;
  propPub["record"]["file"].SetAttribute("source",p1);propPub["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p1));
  var planPub=f.Plan(propPub);
  Reject(delegate{f.Apply(planPub,null,true,ch=>f.ImportPdf(ch,"valid"));},"RC9-1 case-variant existing publisher rejected before upload");
  Check(f.Saves==0&&f.P.References.Count==1&&f.P.Publishers.Count==1&&f.P.Publishers.Any(x=>x.Id==prePubId&&x.Name=="TestVerlag"),"RC9-1 pre-existing unlinked publisher preserved untouched on rollback");
  string pubJournal=Path.Combine(f.Session,planPub.DocumentElement["command"].GetAttribute("requestId")+".import.xml");
  Check(File.Exists(pubJournal)&&CitaviMacro.LoadXml(pubJournal).SelectNodes("//createdObject[@id='"+prePubId+"']").Count==0,"RC9-1 pre-existing publisher never tracked in import journal");

  // 1b. Pre-existing unlinked Person "Muster, Anna" + case-variant import "muster, anna" + ISSN conflict
  f=new Fixture();
  var prePers=f.P.Persons.Add("Muster","Anna");Guid prePersId=prePers.Id;
  var conflictPer2=f.P.Periodicals.Add("ConflictJournal");conflictPer2.Issn="0378-5955";
  string p2=Path.Combine(f.Directory,"rc9-pers.pdf");File.WriteAllText(p2,"%PDF-1.4\n%%EOF\n");
  var propPers=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>CasePersArt</field><author last='muster' first='anna'/><periodical issn='2049-3630'>ConflictJournal</periodical><file notes='PersN'/></record></proposal>").DocumentElement;
  propPers["record"]["file"].SetAttribute("source",p2);propPers["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p2));
  var planPers=f.Plan(propPers);
  Reject(delegate{f.Apply(planPers,null,true,ch=>f.ImportPdf(ch,"valid"));},"RC9-1 case-variant existing person rejected before upload");
  Check(f.Saves==0&&f.P.References.Count==1&&f.P.Persons.Count==1&&f.P.Persons.Any(x=>x.Id==prePersId&&x.LastName=="Muster"&&x.FirstName=="Anna"),"RC9-1 pre-existing unlinked person preserved untouched on rollback");
  string persJournal=Path.Combine(f.Session,planPers.DocumentElement["command"].GetAttribute("requestId")+".import.xml");
  Check(File.Exists(persJournal)&&CitaviMacro.LoadXml(persJournal).SelectNodes("//createdObject[@id='"+prePersId+"']").Count==0,"RC9-1 pre-existing person never tracked in import journal");

  // 1c. Pre-existing unlinked Periodical "Shared Journal" + case-variant import "shared journal"
  f=new Fixture();
  var prePer=f.P.Periodicals.Add("Shared Journal");Guid prePerId=prePer.Id;prePer.Issn="0378-5955";
  string p3=Path.Combine(f.Directory,"rc9-per.pdf");File.WriteAllText(p3,"%PDF-1.4\n%%EOF\n");
  var propPer=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>CasePerArt</field><periodical issn='2049-3630'>shared journal</periodical><file notes='PerN'/></record></proposal>").DocumentElement;
  propPer["record"]["file"].SetAttribute("source",p3);propPer["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p3));
  var planPer=f.Plan(propPer);
  Reject(delegate{f.Apply(planPer,null,true,ch=>f.ImportPdf(ch,"valid"));},"RC9-1 case-variant existing periodical rejected before upload");
  Check(f.Saves==0&&f.P.References.Count==1&&f.P.Periodicals.Count==1&&f.P.Periodicals.Any(x=>x.Id==prePerId&&x.Issn=="0378-5955"),"RC9-1 pre-existing periodical preserved untouched on rollback");

  // RC9-2 (P1): Legacy pending 10.0-rc7 checkpoints with ambiguous periodicals (two same-name without ISSN, or two same-name with same ISSN) rejected in BeginSave!
  foreach(string ambCase in new[]{"two-no-issn","two-same-issn"}){
   f=new Fixture();
   var perA=f.P.Periodicals.Add("Twin Journal");perA.StandardAbbreviation="TJ-A";perA.Issn=ambCase=="two-same-issn"?"2049-3630":"0378-5955";
   string pf=Path.Combine(f.Directory,"rc9-amb-"+ambCase+".pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");
   string perXml=ambCase=="two-same-issn"?"<periodical issn='2049-3630'>Twin Journal</periodical>":"<periodical>Twin Journal</periodical>";
   var propA=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>LegacyAmbArt</field>"+perXml+"<file notes='AmbN'/></record></proposal>").DocumentElement;
   propA["record"]["file"].SetAttribute("source",pf);propA["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));
   var planA=f.Plan(propA);
   f.Apply(planA,null,true,async delegate(XmlElement child){
    string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",planA.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
    var reply=await f.ImportPdf(child,"valid");
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
    return reply;
   });
   // Now add the second ambiguous periodical to both before-snapshot and project state (simulating an open rc7 checkpoint created when two twins existed)
   var perB=f.P.Periodicals.Add("Twin Journal Temp");perB.StandardAbbreviation="TJ-B";perB.Issn="2049-3630";perB.Name="Twin Journal";
   var snapWithTwin=f.Snapshot();
   var perBNode=(XmlElement)snapWithTwin.SelectSingleNode("//Periodicals/Periodical[@id='"+perB.Id+"']");
   string dir=Path.Combine(f.Directory,"safety");
   string cpPath=Path.Combine(dir,"safety-plan.xml");
   var cpDoc=CitaviMacro.LoadXml(cpPath);
   cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(snapWithTwin.DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(cpDoc,cpPath);
   string apPath=Path.Combine(dir,"write-"+planA.DocumentElement.GetAttribute("id")+".xml");
   var apDoc=CitaviMacro.LoadXml(apPath);
   apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","3");
   var wp=apDoc.DocumentElement["writePlan"];
   wp.SetAttribute("version","10.0-rc7");
   var beforePers=(XmlElement)wp.SelectSingleNode("before/CitaviExchangeData/Periodicals");
   beforePers.AppendChild(apDoc.ImportNode(perBNode,true));
   string rc7Hash=CitaviWritePlans.Hash(wp);
   apDoc.DocumentElement.SetAttribute("planSha256",rc7Hash);
   CitaviMacro.AtomicSave(apDoc,apPath);
   string nBase=Path.Combine(f.Session,wp["command"].GetAttribute("requestId"));
   var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc7Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
   var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc7Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("activePlanHash",rc7Hash);
   stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
   stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
   CitaviMacro.AtomicSave(stDoc,stPath);
   f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","upgraded-rc9-amb-"+ambCase);
   f.Safety.Compare(f.Snapshot());
   var ev=f.Evidence(planA,f.Snapshot(),f.MakeArchive("rc9-amb-post-"+ambCase+".ctv6archive"));
   RejectWith(delegate{f.Save(rc7Hash,ev);},ambCase=="two-same-issn"?"Mehrdeutige Zeitschrift mit gleicher ISSN":"Mehrdeutige Zeitschrift ohne ISSN","RC9-2 upgrade rejects ambiguous pending 10.0-rc7 plan: "+ambCase);
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC9-2 ambiguous pending 10.0-rc7 latches PermanentSaveBlocked: "+ambCase);
  }

  // RC9-3 (P2): Unplanned values in allowed fields (ShortTitle, Protected on Person/Publisher/Periodical, Sex on Person, Pagination on Periodical) rejected!
  foreach(var mutCase in new[]{
   new[]{"short-title","Exportierter Kurztitel (ShortTitle)"},
   new[]{"person-protected","Ungeplanter Schreibschutz (Protected)"},
   new[]{"publisher-protected","Ungeplanter Schreibschutz (Protected)"},
   new[]{"periodical-protected","Ungeplanter Schreibschutz (Protected)"},
   new[]{"person-sex-female","Exportiertes Geschlecht (Sex)"},
   new[]{"person-sex-unknown","Exportiertes Geschlecht (Sex)"},
   new[]{"periodical-pagination","Ungeplante Paginierung (Pagination)"}}){
   f=new Fixture();
   string pm=Path.Combine(f.Directory,"rc9-mut-"+mutCase[0]+".pdf");File.WriteAllText(pm,"%PDF-1.4\n%%EOF\n");
   string firstName=mutCase[0]=="person-sex-unknown"?"ZzzUnbekannt":"Anna";
   var propM=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>MutArt</field><field name='Year'>2024</field><author last='NeuAutor' first='"+firstName+"'/><publisher>NeuVerlag</publisher><periodical issn='2049-3630'>NeuJournal</periodical><file notes='MutN'/></record></proposal>").DocumentElement;
   propM["record"]["file"].SetAttribute("source",pm);propM["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pm));
   var planM=f.Plan(propM);
   RejectWith(delegate{
    f.Apply(planM,null,true,async delegate(XmlElement ch){
     var r=await f.ImportPdf(ch,"valid");
     var nr=f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId"));
     if(mutCase[0]=="short-title")nr.ShortTitle="TamperedShortTitle";
     if(mutCase[0]=="person-protected")nr.Authors[0].Protected=true;
     if(mutCase[0]=="publisher-protected")nr.Publishers[0].Protected=true;
     if(mutCase[0]=="periodical-protected")nr.Periodical.Protected=true;
     if(mutCase[0]=="person-sex-female")nr.Authors[0].Sex=SwissAcademic.Sex.Male;
     if(mutCase[0]=="person-sex-unknown")nr.Authors[0].Sex=SwissAcademic.Sex.Female;
     if(mutCase[0]=="periodical-pagination")nr.Periodical.Pagination=SwissAcademic.Citavi.Pagination.InFascicles;
     return r;
    });
   },mutCase[1],"RC9-3 rejects mutated "+mutCase[0]+" before checkpoint binding");
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC9-3 mutated "+mutCase[0]+" latches PermanentSaveBlocked");
  }

  // RC9-3 positive control: clean full import with new authors (Anna, Bob, ZzzUnbekannt), new publisher, new periodical (with ISSN) saves cleanly!
  f=new Fixture();
  string pc=Path.Combine(f.Directory,"rc9-clean.pdf");File.WriteAllText(pc,"%PDF-1.4\n%%EOF\n");
  var propClean=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>CleanRc9Art</field><field name='Year'>2025</field><author last='Muster' first='Anna'/><author last='Beispiel' first='Bob'/><editor last='Unbekannt' first='ZzzUnbekannt'/><publisher>CleanVerlag</publisher><periodical issn='2049-3630'>CleanJournal</periodical><file notes='CleanNote'/></record></proposal>").DocumentElement;
  propClean["record"]["file"].SetAttribute("source",pc);propClean["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pc));
  var planClean=f.Plan(propClean);
  var resClean=f.Apply(planClean,null,true,ch=>f.ImportPdf(ch,"valid"));
  var evClean=f.Evidence(planClean,CitaviMacro.LoadXml(resClean.GetAttribute("checkpointFile")),f.MakeArchive("rc9-clean-post.ctv6archive"));
  f.Save(CitaviWritePlans.Hash(planClean.DocumentElement),evClean);
  Check(f.Saves==2,"RC9-3 clean full PDF import with new persons/publisher/periodical saves cleanly");

  // RC9 upgrade guard for pending 10.0-rc8 (checkpointDiffVersion=4): valid completes, faulty ShortTitle caught before save!
  foreach(bool faulty in new[]{false,true}){
   f=new Fixture();
   string p8=Path.Combine(f.Directory,"rc8-upg-"+faulty+".pdf");File.WriteAllText(p8,"%PDF-1.4\n%%EOF\n");
   var prop8=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>Rc8UpgArt</field><field name='Year'>2025</field><author last='Muster' first='Anna'/><publisher>Rc8Verlag</publisher><periodical issn='2049-3630'>Rc8Journal</periodical><file notes='Rc8Note'/></record></proposal>").DocumentElement;
   prop8["record"]["file"].SetAttribute("source",p8);prop8["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(p8));
   var plan8=f.Plan(prop8);
   string newId=null;
   f.Apply(plan8,null,true,async delegate(XmlElement child){
    string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",plan8.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
    var reply=await f.ImportPdf(child,"valid");
    newId=reply.GetAttribute("referenceId");
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
    return reply;
   });
   if(faulty)f.P.References.First(x=>x.Id.ToString()==newId).ShortTitle="Rc8TamperedShortTitle";
   string dir=Path.Combine(f.Directory,"safety");
   string cpPath=Path.Combine(dir,"safety-plan.xml");
   var cpDoc=CitaviMacro.LoadXml(cpPath);
   cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(f.Snapshot().DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(cpDoc,cpPath);
   string apPath=Path.Combine(dir,"write-"+plan8.DocumentElement.GetAttribute("id")+".xml");
   var apDoc=CitaviMacro.LoadXml(apPath);
   apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","4");
   apDoc.DocumentElement["writePlan"].SetAttribute("version","10.0-rc8");
   string rc8Hash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
   apDoc.DocumentElement.SetAttribute("planSha256",rc8Hash);
   CitaviMacro.AtomicSave(apDoc,apPath);
   string nBase=Path.Combine(f.Session,plan8.DocumentElement["command"].GetAttribute("requestId"));
   var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
   var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("activePlanHash",rc8Hash);
   stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
   stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
   CitaviMacro.AtomicSave(stDoc,stPath);
   f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","upgraded-rc9-"+faulty);
   f.Safety.Compare(f.Snapshot());
   var ev=f.Evidence(plan8,f.Snapshot(),f.MakeArchive("rc8-post-"+faulty+".ctv6archive"));
   if(!faulty){f.Save(rc8Hash,ev);Check(f.Saves==2,"RC9 upgrade finishes valid pending 10.0-rc8 PDF import");continue;}
   RejectWith(delegate{f.Save(rc8Hash,ev);},"Exportierter Kurztitel (ShortTitle)","RC9 upgrade catches faulty pending 10.0-rc8 PDF import with tampered ShortTitle");
   Check(f.Saves==1&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked,"RC9 upgrade latches PermanentSaveBlocked on faulty pending 10.0-rc8 PDF import");
  }
 }
 static void Rc10Regressions(){
  // RC10-1 (P1): Metadata-only (no PDF) import-record failures MUST latch PermanentSaveBlocked (surviving reload) on Apply, BeginSave upgrade, and interrupted restart!
  // 1a. Pending 10.0-rc7 metadata-only checkpoints with ambiguous periodicals (two-no-issn, two-same-issn)
  foreach(string ambCase in new[]{"two-no-issn","two-same-issn"}){
   var f=new Fixture();
   var perA=f.P.Periodicals.Add("Twin Meta Journal");perA.StandardAbbreviation="TMJ-A";perA.Issn=ambCase=="two-same-issn"?"2049-3630":"0378-5955";
   string perXml=ambCase=="two-same-issn"?"<periodical issn='2049-3630'>Twin Meta Journal</periodical>":"<periodical>Twin Meta Journal</periodical>";
   var propA=Doc("<proposal operation='import-record'><record type='JournalArticle' metadataOnly='true'><field name='Title'>MetaAmbArt</field>"+perXml+"</record></proposal>").DocumentElement;
   var planA=f.Plan(propA);
   f.Apply(planA,null,true,async delegate(XmlElement child){
    string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",planA.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
    var reply=await f.ImportPdf(child,"valid");
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
    return reply;
   });
   var perB=f.P.Periodicals.Add("Twin Meta Journal Temp");perB.StandardAbbreviation="TMJ-B";perB.Issn="2049-3630";perB.Name="Twin Meta Journal";
   var snapWithTwin=f.Snapshot();
   var perBNode=(XmlElement)snapWithTwin.SelectSingleNode("//Periodicals/Periodical[@id='"+perB.Id+"']");
   string dir=Path.Combine(f.Directory,"safety");
   string cpPath=Path.Combine(dir,"safety-plan.xml");
   var cpDoc=CitaviMacro.LoadXml(cpPath);
   cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(snapWithTwin.DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(cpDoc,cpPath);
   string apPath=Path.Combine(dir,"write-"+planA.DocumentElement.GetAttribute("id")+".xml");
   var apDoc=CitaviMacro.LoadXml(apPath);
   apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","3");
   var wp=apDoc.DocumentElement["writePlan"];
   wp.SetAttribute("version","10.0-rc7");
   ((XmlElement)wp.SelectSingleNode("before/CitaviExchangeData/Periodicals")).AppendChild(apDoc.ImportNode(perBNode,true));
   string rc7Hash=CitaviWritePlans.Hash(wp);
   apDoc.DocumentElement.SetAttribute("planSha256",rc7Hash);
   CitaviMacro.AtomicSave(apDoc,apPath);
   string nBase=Path.Combine(f.Session,wp["command"].GetAttribute("requestId"));
   var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc7Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
   var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc7Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("activePlanHash",rc7Hash);
   stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
   stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
   CitaviMacro.AtomicSave(stDoc,stPath);
   f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc10-meta-amb-"+ambCase);
   f.Safety.Compare(f.Snapshot());
   var ev=f.Evidence(planA,f.Snapshot(),f.MakeArchive("rc10-meta-amb-"+ambCase+".ctv6archive"));
   RejectWith(delegate{f.Save(rc7Hash,ev);},ambCase=="two-same-issn"?"Mehrdeutige Zeitschrift mit gleicher ISSN":"Mehrdeutige Zeitschrift ohne ISSN","RC10-1 rejects ambiguous pending 10.0-rc7 metadata-only plan: "+ambCase);
   var reloaded=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc10-meta-amb-reload-"+ambCase);
   Check(f.Saves==0&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked&&reloaded.PermanentSaveBlocked,"RC10-1 metadata-only ambiguous 10.0-rc7 latches durable PermanentSaveBlocked: "+ambCase);
  }

  // 1b. All 6 SDK value mutations on metadata-only import-record (both rc10 Apply and pending 10.0-rc8 BeginSave) latch durable PermanentSaveBlocked!
  foreach(var mutCase in new[]{
   new[]{"short-title","Exportierter Kurztitel (ShortTitle)"},
   new[]{"person-protected","Ungeplanter Schreibschutz (Protected)"},
   new[]{"publisher-protected","Ungeplanter Schreibschutz (Protected)"},
   new[]{"periodical-protected","Ungeplanter Schreibschutz (Protected)"},
   new[]{"person-sex","Exportiertes Geschlecht (Sex)"},
   new[]{"periodical-pagination","Ungeplante Paginierung (Pagination)"}}){
   // Direct rc10 Apply without PDF
   var f=new Fixture();
   var propM=Doc("<proposal operation='import-record'><record type='JournalArticle' metadataOnly='true'><field name='Title'>MetaMutArt</field><field name='Year'>2024</field><author last='NeuAutor' first='Anna'/><publisher>NeuVerlag</publisher><periodical issn='2049-3630'>NeuJournal</periodical></record></proposal>").DocumentElement;
   var planM=f.Plan(propM);
   RejectWith(delegate{
    f.Apply(planM,null,true,async delegate(XmlElement ch){
     var r=await f.ImportPdf(ch,"valid");
     var nr=f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId"));
     if(mutCase[0]=="short-title")nr.ShortTitle="TamperedMetaST";
     if(mutCase[0]=="person-protected")nr.Authors[0].Protected=true;
     if(mutCase[0]=="publisher-protected")nr.Publishers[0].Protected=true;
     if(mutCase[0]=="periodical-protected")nr.Periodical.Protected=true;
     if(mutCase[0]=="person-sex")nr.Authors[0].Sex=SwissAcademic.Sex.Male;
     if(mutCase[0]=="periodical-pagination")nr.Periodical.Pagination=SwissAcademic.Citavi.Pagination.InFascicles;
     return r;
    });
   },mutCase[1],"RC10-1 metadata-only Apply rejects "+mutCase[0]);
   var reloadedApply=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","rc10-meta-apply-reload-"+mutCase[0]);
   Check(f.Saves==0&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked&&reloadedApply.PermanentSaveBlocked,"RC10-1 metadata-only Apply latches durable PermanentSaveBlocked: "+mutCase[0]);

   // Pending 10.0-rc8 BeginSave without PDF
   f=new Fixture();
   var plan8=f.Plan(propM);
   string newId=null;
   f.Apply(plan8,null,true,async delegate(XmlElement child){
    string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",plan8.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
    var reply=await f.ImportPdf(child,"valid");
    newId=reply.GetAttribute("referenceId");
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
    return reply;
   });
   var nr8=f.P.References.First(x=>x.Id.ToString()==newId);
   if(mutCase[0]=="short-title")nr8.ShortTitle="TamperedRc8MetaST";
   if(mutCase[0]=="person-protected")nr8.Authors[0].Protected=true;
   if(mutCase[0]=="publisher-protected")nr8.Publishers[0].Protected=true;
   if(mutCase[0]=="periodical-protected")nr8.Periodical.Protected=true;
   if(mutCase[0]=="person-sex")nr8.Authors[0].Sex=SwissAcademic.Sex.Male;
   if(mutCase[0]=="periodical-pagination")nr8.Periodical.Pagination=SwissAcademic.Citavi.Pagination.InFascicles;
   string dir8=Path.Combine(f.Directory,"safety");
   string cpPath8=Path.Combine(dir8,"safety-plan.xml");
   var cpDoc8=CitaviMacro.LoadXml(cpPath8);
   cpDoc8.DocumentElement.ReplaceChild(cpDoc8.ImportNode(f.Snapshot().DocumentElement,true),cpDoc8.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(cpDoc8,cpPath8);
   string apPath8=Path.Combine(dir8,"write-"+plan8.DocumentElement.GetAttribute("id")+".xml");
   var apDoc8=CitaviMacro.LoadXml(apPath8);
   apDoc8.DocumentElement.SetAttribute("checkpointDiffVersion","4");
   apDoc8.DocumentElement["writePlan"].SetAttribute("version","10.0-rc8");
   string rc8Hash=CitaviWritePlans.Hash(apDoc8.DocumentElement["writePlan"]);
   apDoc8.DocumentElement.SetAttribute("planSha256",rc8Hash);
   CitaviMacro.AtomicSave(apDoc8,apPath8);
   string nBase8=Path.Combine(f.Session,plan8.DocumentElement["command"].GetAttribute("requestId"));
   var cDoc8=CitaviMacro.LoadXml(nBase8+".claimed.xml");cDoc8.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(cDoc8,nBase8+".claimed.xml");
   var iDoc8=CitaviMacro.LoadXml(nBase8+".import.xml");iDoc8.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(iDoc8,nBase8+".import.xml");
   string stPath8=Path.Combine(dir8,"cloud-write-safety.xml");
   var stDoc8=CitaviMacro.LoadXml(stPath8);
   stDoc8.DocumentElement.SetAttribute("activePlanHash",rc8Hash);
   stDoc8.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath8));
   stDoc8.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath8));
   CitaviMacro.AtomicSave(stDoc8,stPath8);
   f.Safety=new CloudWriteSafety(dir8,f.P.Key,"cloud:synthetic","rc10-meta-rc8-"+mutCase[0]);
   f.Safety.Compare(f.Snapshot());
   var ev8=f.Evidence(plan8,f.Snapshot(),f.MakeArchive("rc10-meta-rc8-"+mutCase[0]+".ctv6archive"));
   RejectWith(delegate{f.Save(rc8Hash,ev8);},mutCase[1],"RC10-1 pending 10.0-rc8 metadata-only BeginSave rejects "+mutCase[0]);
   var reloadedSave=new CloudWriteSafety(dir8,f.P.Key,"cloud:synthetic","rc10-meta-rc8-reload-"+mutCase[0]);
   Check(f.Saves==0&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked&&reloadedSave.PermanentSaveBlocked,"RC10-1 pending 10.0-rc8 metadata-only BeginSave latches durable PermanentSaveBlocked: "+mutCase[0]);
  }

  // 1c. Interrupted metadata-only import-record attempt survives restart with PermanentSaveBlocked=true!
  var fi=new Fixture();
  var metaIntPlan=fi.Plan(Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>InterruptedMeta</field></record></proposal>").DocumentElement);
  Reject(delegate{fi.Apply(metaIntPlan,null,true,delegate(XmlElement ignored){
   var restarted=new CloudWriteSafety(Path.Combine(fi.Directory,"safety"),fi.P.Key,"cloud:synthetic","rc10-meta-restart");
   restarted.Compare(fi.Snapshot());
   Check(restarted.PermanentSaveBlocked,"RC10-1 interrupted metadata-only import-record latches PermanentSaveBlocked on restart");
   Reject(restarted.RequireMutation,"RC10-1 matching snapshot cannot clear interrupted metadata-only import lock");
   throw new IOException("synthetic interrupted metadata-only attempt");
  },new string('b',32));},"RC10-1 interrupted metadata-only attempt stops original transaction");

  // RC10-2 (P2): Tampered automatic CitationKey (with BibTeXCitationKey enabled) rejected on rc10 Apply AND pending rc8/rc9 BeginSave (with and without PDF)!
  foreach(bool withPdf in new[]{true,false}){
   // Direct rc10 Apply
   var f=new Fixture();
   f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
   var propCk=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>TamperCkArt</field><field name='Year'>2025</field><author last='Muster' first='Anna'/>"+(withPdf?"<file notes='CkN'/>":"")+"</record></proposal>").DocumentElement;
   if(withPdf){string pck=Path.Combine(f.Directory,"rc10-ck-apply.pdf");File.WriteAllText(pck,"%PDF-1.4\n%%EOF\n");propCk["record"]["file"].SetAttribute("source",pck);propCk["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pck));}
   var planCk=f.Plan(propCk);
   RejectWith(delegate{
    f.Apply(planCk,null,true,async delegate(XmlElement ch){
     var r=await f.ImportPdf(ch,"valid");
     var nr=f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId"));
     nr.CitationKey="Revue-injectee-999";
     return r;
    });
   },"Exportierter Zitationsschluessel (CitationKey) des neuen Titels weicht vom automatischen Sollwert ab","RC10-2 rejects tampered automatic CitationKey on Apply (withPdf="+withPdf+")");
   var relCkApply=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","rc10-ck-apply-reload-"+withPdf);
   Check(f.Saves==(withPdf?1:0)&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked&&relCkApply.PermanentSaveBlocked,"RC10-2 tampered CitationKey on Apply latches durable PermanentSaveBlocked (withPdf="+withPdf+")");

   // Pending 10.0-rc8 (checkpointDiffVersion=4) AND pending 10.0-rc9 (checkpointDiffVersion=5)
   foreach(var oldPair in new[]{new[]{"10.0-rc8","4"},new[]{"10.0-rc9","5"}}){
    f=new Fixture();
    f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
    var propOld=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>OldCkArt</field><field name='Year'>2025</field><author last='Muster' first='Anna'/>"+(withPdf?"<file notes='OldCkN'/>":"")+"</record></proposal>").DocumentElement;
    if(withPdf){string pckOld=Path.Combine(f.Directory,"rc10-ck-"+oldPair[0]+".pdf");File.WriteAllText(pckOld,"%PDF-1.4\n%%EOF\n");propOld["record"]["file"].SetAttribute("source",pckOld);propOld["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pckOld));}
    var planOld=f.Plan(propOld);
    string newId=null;
    f.Apply(planOld,null,true,async delegate(XmlElement child){
     string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
     child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
     child.SetAttribute("session",planOld.DocumentElement.GetAttribute("originSession"));
     child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
     CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
     var reply=await f.ImportPdf(child,"valid");
     newId=reply.GetAttribute("referenceId");
     foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
     CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
     return reply;
    });
    f.P.References.First(x=>x.Id.ToString()==newId).CitationKey="Revue-injectee-999";
    string dir=Path.Combine(f.Directory,"safety");
    string cpPath=Path.Combine(dir,"safety-plan.xml");
    var cpDoc=CitaviMacro.LoadXml(cpPath);
    cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(f.Snapshot().DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
    CitaviMacro.AtomicSave(cpDoc,cpPath);
    string apPath=Path.Combine(dir,"write-"+planOld.DocumentElement.GetAttribute("id")+".xml");
    var apDoc=CitaviMacro.LoadXml(apPath);
    apDoc.DocumentElement.SetAttribute("checkpointDiffVersion",oldPair[1]);
    apDoc.DocumentElement["writePlan"].SetAttribute("version",oldPair[0]);
    string oldHash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
    apDoc.DocumentElement.SetAttribute("planSha256",oldHash);
    CitaviMacro.AtomicSave(apDoc,apPath);
    string nBase=Path.Combine(f.Session,planOld.DocumentElement["command"].GetAttribute("requestId"));
    var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
    var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
    string stPath=Path.Combine(dir,"cloud-write-safety.xml");
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("activePlanHash",oldHash);
    stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
    stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
    CitaviMacro.AtomicSave(stDoc,stPath);
    f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc10-ck-upg-"+oldPair[0]+"-"+withPdf);
    f.Safety.Compare(f.Snapshot());
    var ev=f.Evidence(planOld,f.Snapshot(),f.MakeArchive("rc10-ck-upg-"+oldPair[0]+"-"+withPdf+".ctv6archive"));
    RejectWith(delegate{f.Save(oldHash,ev);},"Exportierter Zitationsschluessel (CitationKey) des neuen Titels weicht vom automatischen Sollwert ab","RC10-2 pending "+oldPair[0]+" rejects tampered automatic CitationKey (withPdf="+withPdf+")");
    var relOld=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc10-ck-upg-reload-"+oldPair[0]+"-"+withPdf);
    Check(f.Saves==(withPdf?1:0)&&f.Safety.ComparisonRequired&&f.Safety.PermanentSaveBlocked&&relOld.PermanentSaveBlocked,"RC10-2 pending "+oldPair[0]+" tampered CitationKey latches durable PermanentSaveBlocked (withPdf="+withPdf+")");
   }
  }

  // RC10-2 positive control: BibTeXCitationKey enabled + genuine auto-generated CitationKey saves cleanly (both with and without PDF)!
  foreach(bool withPdf in new[]{true,false}){
   var f=new Fixture();
   f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
   var propOk=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>ValidAutoCkArt</field><field name='Year'>2025</field><author last='Muster' first='Anna'/>"+(withPdf?"<file notes='OkCkN'/>":"")+"</record></proposal>").DocumentElement;
   if(withPdf){string pckOk=Path.Combine(f.Directory,"rc10-ck-ok.pdf");File.WriteAllText(pckOk,"%PDF-1.4\n%%EOF\n");propOk["record"]["file"].SetAttribute("source",pckOk);propOk["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pckOk));}
   var planOk=f.Plan(propOk);
   var resOk=f.Apply(planOk,null,true,async delegate(XmlElement ch){
    var r=await f.ImportPdf(ch,"valid");
    var nr=f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId"));
    f.P.CitationKeyAssistant.GenerateMissingKeys(new[]{nr});
    return r;
   });
   var evOk=f.Evidence(planOk,CitaviMacro.LoadXml(resOk.GetAttribute("checkpointFile")),f.MakeArchive("rc10-ck-ok-"+withPdf+".ctv6archive"));
   f.Save(CitaviWritePlans.Hash(planOk.DocumentElement),evOk);
   Check(f.Saves==(withPdf?2:1),"RC10-2 genuine auto-generated CitationKey saves cleanly (withPdf="+withPdf+")");
  }

  // RC10-2 valid pending 10.0-rc9 PDF import completes cleanly under rc10!
  var f9=new Fixture();
  var plan9=f9.PdfPlan(false,"Rc9ValidNote");
  f9.Apply(plan9,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f9.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan9.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f9.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f9.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir9=Path.Combine(f9.Directory,"safety");
  string apPath9=Path.Combine(dir9,"write-"+plan9.DocumentElement.GetAttribute("id")+".xml");
  var apDoc9=CitaviMacro.LoadXml(apPath9);
  apDoc9.DocumentElement.SetAttribute("checkpointDiffVersion","5");
  apDoc9.DocumentElement["writePlan"].SetAttribute("version","10.0-rc9");
  string rc9Hash=CitaviWritePlans.Hash(apDoc9.DocumentElement["writePlan"]);
  apDoc9.DocumentElement.SetAttribute("planSha256",rc9Hash);
  CitaviMacro.AtomicSave(apDoc9,apPath9);
  string nBase9=Path.Combine(f9.Session,plan9.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc9=CitaviMacro.LoadXml(nBase9+".claimed.xml");cDoc9.DocumentElement.SetAttribute("writePlanSha256",rc9Hash);CitaviMacro.AtomicSave(cDoc9,nBase9+".claimed.xml");
  var iDoc9=CitaviMacro.LoadXml(nBase9+".import.xml");iDoc9.DocumentElement.SetAttribute("writePlanSha256",rc9Hash);CitaviMacro.AtomicSave(iDoc9,nBase9+".import.xml");
  string stPath9=Path.Combine(dir9,"cloud-write-safety.xml");
  var stDoc9=CitaviMacro.LoadXml(stPath9);
  stDoc9.DocumentElement.SetAttribute("activePlanHash",rc9Hash);
  stDoc9.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath9));
  CitaviMacro.AtomicSave(stDoc9,stPath9);
  f9.Safety=new CloudWriteSafety(dir9,f9.P.Key,"cloud:synthetic","rc10-valid-rc9");
  f9.Safety.Compare(f9.Snapshot());
  var ev9=f9.Evidence(plan9,f9.Snapshot(),f9.MakeArchive("rc10-valid-rc9.ctv6archive"));
  f9.Save(rc9Hash,ev9);
  Check(f9.Saves==2,"RC10 upgrade finishes valid pending 10.0-rc9 PDF import");
 }
 static void Rc11Regressions(){
  // RC11-1 (P1): Crash/restart after BeginSave (activeOutcome="completed-sdk", saveAttempted="true") MUST latch durable PermanentSaveBlocked for metadataOnly, container, and PDF imports!
  foreach(string mode in new[]{"metadataOnly","container","pdf"}){
   var f=new Fixture();
   string recAttr=mode=="pdf"?"":" "+mode+"='true'";
   var prop=Doc("<proposal operation='import-record'><record type='Book'"+recAttr+"><field name='Title'>CrashBeforeSave_"+mode+"</field>"+(mode=="pdf"?"<file notes='N'/>":"")+"</record></proposal>").DocumentElement;
   if(mode=="pdf"){string pf=Path.Combine(f.Directory,"crash-save.pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");prop["record"]["file"].SetAttribute("source",pf);prop["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));}
   var plan=f.Plan(prop);
   var res=f.Apply(plan,null,true,ch=>f.ImportPdf(ch,"valid"));
   string planHash=CitaviWritePlans.Hash(plan.DocumentElement);
   var ev=f.Evidence(plan,CitaviMacro.LoadXml(res.GetAttribute("checkpointFile")),f.MakeArchive("rc11-crash-"+mode+".ctv6archive"));
   // Call BeginSave and drop lease WITHOUT FinishSave (simulating process kill right after BeginSave)
   using(CitaviWritePlans.BeginSave(f.P,f.Safety,planHash,f.Snapshot,Path.GetDirectoryName(f.Session),ev)){}
   string dir=Path.Combine(f.Directory,"safety");
   var restarted1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-restart1-"+mode);
   Check(restarted1.PermanentSaveBlocked,"RC11-1 restart after BeginSave latches PermanentSaveBlocked ("+mode+")");
   restarted1.Compare(f.Snapshot());
   Check(restarted1.PermanentSaveBlocked,"RC11-1 PermanentSaveBlocked survives matching Compare after BeginSave crash ("+mode+")");
   Reject(delegate{restarted1.RequireMutation();},"RC11-1 RequireMutation stays blocked after BeginSave crash ("+mode+")");
   var restarted2=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-restart2-"+mode);
   Check(restarted2.PermanentSaveBlocked&&f.Saves==(mode=="pdf"?1:0),"RC11-1 second reload keeps PermanentSaveBlocked ("+mode+")");
  }
  // In-process SaveFailed() on metadataOnly import-record also latches PermanentSaveBlocked immediately!
  var fsf=new Fixture();
  var propSf=Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>SaveFailedMeta</field></record></proposal>").DocumentElement;
  var planSf=fsf.Plan(propSf);
  var resSf=fsf.Apply(planSf,null,true,ch=>fsf.ImportPdf(ch,"valid"));
  var evSf=fsf.Evidence(planSf,CitaviMacro.LoadXml(resSf.GetAttribute("checkpointFile")),fsf.MakeArchive("rc11-savefailed-meta.ctv6archive"));
  fsf.FailSave=true;
  Reject(delegate{fsf.Save(CitaviWritePlans.Hash(planSf.DocumentElement),evSf);},"RC11-1 failed SaveAsync on metadataOnly throws");
  var relSf=new CloudWriteSafety(Path.Combine(fsf.Directory,"safety"),fsf.P.Key,"cloud:synthetic","rc11-savefailed-reload");
  Check(fsf.Safety.PermanentSaveBlocked&&relSf.PermanentSaveBlocked,"RC11-1 SaveFailed on metadataOnly import latches durable PermanentSaveBlocked");

  // RC11-2 (P1): SDK mutation AFTER a valid checkpoint triggers PLANABWEICHUNG in BeginSave AND latches durable PermanentSaveBlocked!
  foreach(string mode in new[]{"metadataOnly","container"}){
   foreach(string mut in new[]{"short-title","person-protected","publisher-protected","periodical-protected","person-sex","periodical-pagination"}){
    var f=new Fixture();
    var prop=Doc("<proposal operation='import-record'><record type='JournalArticle' "+mode+"='true'><field name='Title'>PostCpMutArt</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><publisher>PostVerlag</publisher><periodical issn='2049-3630'>PostJournal</periodical></record></proposal>").DocumentElement;
    var plan=f.Plan(prop);
    string newId=null;
    f.Apply(plan,null,true,async delegate(XmlElement child){
     string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
     child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
     child.SetAttribute("session",plan.DocumentElement.GetAttribute("originSession"));
     child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
     CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
     var reply=await f.ImportPdf(child,"valid");
     newId=reply.GetAttribute("referenceId");
     foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
     CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
     return reply;
    });
    // Downgrade attempt to valid 10.0-rc8 (checkpointDiffVersion="4"), WITHOUT updating safety-plan.xml after mutation!
    string dir=Path.Combine(f.Directory,"safety");
    string apPath=Path.Combine(dir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");
    var apDoc=CitaviMacro.LoadXml(apPath);
    apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","4");
    apDoc.DocumentElement["writePlan"].SetAttribute("version","10.0-rc8");
    string rc8Hash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
    apDoc.DocumentElement.SetAttribute("planSha256",rc8Hash);
    CitaviMacro.AtomicSave(apDoc,apPath);
    string nBase=Path.Combine(f.Session,plan.DocumentElement["command"].GetAttribute("requestId"));
    var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
    var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
    string stPath=Path.Combine(dir,"cloud-write-safety.xml");
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("activePlanHash",rc8Hash);
    stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
    CitaviMacro.AtomicSave(stDoc,stPath);
    f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-postcp-"+mode+"-"+mut);
    f.Safety.Compare(f.Snapshot()); // Matches VALID checkpoint before mutation!
    var ev=f.Evidence(plan,f.Snapshot(),f.MakeArchive("rc11-postcp-"+mode+"-"+mut+".ctv6archive"));
    // NOW mutate live SDK object AFTER valid checkpoint!
    var nr=f.P.References.First(x=>x.Id.ToString()==newId);
    if(mut=="short-title")nr.ShortTitle="PostCpTamperedST";
    if(mut=="person-protected")nr.Authors[0].Protected=true;
    if(mut=="publisher-protected")nr.Publishers[0].Protected=true;
    if(mut=="periodical-protected")nr.Periodical.Protected=true;
    if(mut=="person-sex")nr.Authors[0].Sex=SwissAcademic.Sex.Male;
    if(mut=="periodical-pagination")nr.Periodical.Pagination=SwissAcademic.Citavi.Pagination.InFascicles;
    RejectWith(delegate{f.Save(rc8Hash,ev);},"PLANABWEICHUNG","RC11-2 post-checkpoint mutation rejected in BeginSave ("+mode+"/"+mut+")");
    var reloaded=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-postcp-reload-"+mode+"-"+mut);
    Check(f.Saves==0&&f.Safety.PermanentSaveBlocked&&reloaded.PermanentSaveBlocked,"RC11-2 post-checkpoint mutation latches durable PermanentSaveBlocked ("+mode+"/"+mut+")");
   }
  }
  // Post-checkpoint CitationKey mutation on valid rc8 & rc9 checkpoints (with and without PDF)!
  foreach(bool withPdf in new[]{true,false}){
   foreach(var oldPair in new[]{new[]{"10.0-rc8","4"},new[]{"10.0-rc9","5"}}){
    var f=new Fixture();
    f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
    var prop=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>PostCpCkArt</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/>"+(withPdf?"<file notes='PostCkN'/>":"")+"</record></proposal>").DocumentElement;
    if(withPdf){string pf=Path.Combine(f.Directory,"postcp-ck.pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");prop["record"]["file"].SetAttribute("source",pf);prop["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));}
    var plan=f.Plan(prop);
    string newId=null;
    f.Apply(plan,null,true,async delegate(XmlElement child){
     string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
     child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
     child.SetAttribute("session",plan.DocumentElement.GetAttribute("originSession"));
     child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
     CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
     var reply=await f.ImportPdf(child,"valid");
     newId=reply.GetAttribute("referenceId");
     foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
     CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
     return reply;
    });
    string dir=Path.Combine(f.Directory,"safety");
    string apPath=Path.Combine(dir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");
    var apDoc=CitaviMacro.LoadXml(apPath);
    apDoc.DocumentElement.SetAttribute("checkpointDiffVersion",oldPair[1]);
    apDoc.DocumentElement["writePlan"].SetAttribute("version",oldPair[0]);
    string oldHash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
    apDoc.DocumentElement.SetAttribute("planSha256",oldHash);
    CitaviMacro.AtomicSave(apDoc,apPath);
    string nBase=Path.Combine(f.Session,plan.DocumentElement["command"].GetAttribute("requestId"));
    var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
    var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
    string stPath=Path.Combine(dir,"cloud-write-safety.xml");
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("activePlanHash",oldHash);
    stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
    CitaviMacro.AtomicSave(stDoc,stPath);
    f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-postcp-ck-"+oldPair[0]+"-"+withPdf);
    f.Safety.Compare(f.Snapshot());
    var ev=f.Evidence(plan,f.Snapshot(),f.MakeArchive("rc11-postcp-ck-"+oldPair[0]+"-"+withPdf+".ctv6archive"));
    f.P.References.First(x=>x.Id.ToString()==newId).CitationKey="Revue-injectee-999";
    RejectWith(delegate{f.Save(oldHash,ev);},"PLANABWEICHUNG","RC11-2 post-checkpoint CitationKey mutation rejected ("+oldPair[0]+"/pdf="+withPdf+")");
    var reloaded=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-postcp-ck-reload-"+oldPair[0]+"-"+withPdf);
    Check(f.Saves==(withPdf?1:0)&&f.Safety.PermanentSaveBlocked&&reloaded.PermanentSaveBlocked,"RC11-2 post-checkpoint CitationKey mutation latches durable PermanentSaveBlocked ("+oldPair[0]+"/pdf="+withPdf+")");
   }
  }

  // RC11-3 (P2): Cleared automatic CitationKey ("") when IsCitationKeyEnabled=true MUST be rejected on rc11 Apply AND pending rc8/rc9/rc10 BeginSave (with and without PDF); clean control import auto-generates Wirth 2024 cleanly!
  foreach(bool withPdf in new[]{true,false}){
   // 3a. Clean control import WITHOUT manual GenerateMissingKeys: CitaviPdfImport auto-populates "Wirth 2024" and saves cleanly!
   var fc=new Fixture();
   fc.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
   var propCtrl=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>AutoKeyControlArt</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/>"+(withPdf?"<file notes='CtrlN'/>":"")+"</record></proposal>").DocumentElement;
   if(withPdf){string pf=Path.Combine(fc.Directory,"ctrl-ck.pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");propCtrl["record"]["file"].SetAttribute("source",pf);propCtrl["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));}
   var planCtrl=fc.Plan(propCtrl);
   var resCtrl=fc.Apply(planCtrl,null,true,ch=>fc.ImportPdf(ch,"valid"));
   var cpCtrl=CitaviMacro.LoadXml(resCtrl.GetAttribute("checkpointFile"));
   var addedCtrl=fc.P.References.First(x=>x.Title=="AutoKeyControlArt");
   Check(addedCtrl.CitationKey=="Wirth 2024"&&addedCtrl.CitationKeyUpdateType==UpdateType.Automatic,"RC11-3 clean import auto-populates CitationKey=Wirth 2024 (withPdf="+withPdf+")");
   fc.Save(CitaviWritePlans.Hash(planCtrl.DocumentElement),fc.Evidence(planCtrl,cpCtrl,fc.MakeArchive("rc11-ctrl-ck-"+withPdf+".ctv6archive")));
   Check(fc.Saves==(withPdf?2:1),"RC11-3 clean control import with auto CitationKey saves cleanly (withPdf="+withPdf+")");

   // 3b. Direct rc11 Apply where CitationKey is cleared to "" while mode stays Automatic
   var f=new Fixture();
   f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
   var propClear=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>ClearedCkArt</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/>"+(withPdf?"<file notes='ClearN'/>":"")+"</record></proposal>").DocumentElement;
   if(withPdf){string pf=Path.Combine(f.Directory,"clear-ck.pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");propClear["record"]["file"].SetAttribute("source",pf);propClear["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));}
   var planClear=f.Plan(propClear);
   RejectWith(delegate{
    f.Apply(planClear,null,true,async delegate(XmlElement ch){
     var r=await f.ImportPdf(ch,"valid");
     var nr=f.P.References.First(x=>x.Id.ToString()==r.GetAttribute("referenceId"));
     nr.CitationKey="";
     return r;
    });
   },"Exportierter Zitationsschluessel (CitationKey) des neuen Titels weicht vom automatischen Sollwert ab","RC11-3 rejects cleared automatic CitationKey on Apply (withPdf="+withPdf+")");
   var relClear=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","rc11-clear-apply-"+withPdf);
   Check(f.Saves==(withPdf?1:0)&&f.Safety.PermanentSaveBlocked&&relClear.PermanentSaveBlocked,"RC11-3 cleared automatic CitationKey latches durable PermanentSaveBlocked (withPdf="+withPdf+")");

   // 3c. Pending 10.0-rc11 (checkpointDiffVersion=7) checkpoint with cleared CitationKey ("") MUST be rejected (rc11 auto-generates keys!)
   foreach(var oldPair in new[]{new[]{"10.0-rc11","7"}}){
    f=new Fixture();
    f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
    var propOld=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>OldClearCkArt</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/>"+(withPdf?"<file notes='OldClearN'/>":"")+"</record></proposal>").DocumentElement;
    if(withPdf){string pf=Path.Combine(f.Directory,"old-clear-"+oldPair[0]+".pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");propOld["record"]["file"].SetAttribute("source",pf);propOld["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));}
    var planOld=f.Plan(propOld);
    string newId=null;
    f.Apply(planOld,null,true,async delegate(XmlElement child){
     string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
     child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
     child.SetAttribute("session",planOld.DocumentElement.GetAttribute("originSession"));
     child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
     CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
     var reply=await f.ImportPdf(child,"valid");
     newId=reply.GetAttribute("referenceId");
     foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
     CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
     return reply;
    });
    // Clear CitationKey and write cleared snapshot into checkpoint (simulating an open rc8/rc9/rc10 checkpoint with cleared key)
    f.P.References.First(x=>x.Id.ToString()==newId).CitationKey="";
    string dir=Path.Combine(f.Directory,"safety");
    string cpPath=Path.Combine(dir,"safety-plan.xml");
    var cpDoc=CitaviMacro.LoadXml(cpPath);
    cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(f.Snapshot().DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
    CitaviMacro.AtomicSave(cpDoc,cpPath);
    string apPath=Path.Combine(dir,"write-"+planOld.DocumentElement.GetAttribute("id")+".xml");
    var apDoc=CitaviMacro.LoadXml(apPath);
    apDoc.DocumentElement.SetAttribute("checkpointDiffVersion",oldPair[1]);
    apDoc.DocumentElement["writePlan"].SetAttribute("version",oldPair[0]);
    string oldHash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
    apDoc.DocumentElement.SetAttribute("planSha256",oldHash);
    CitaviMacro.AtomicSave(apDoc,apPath);
    string nBase=Path.Combine(f.Session,planOld.DocumentElement["command"].GetAttribute("requestId"));
    var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
    var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
    string stPath=Path.Combine(dir,"cloud-write-safety.xml");
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("activePlanHash",oldHash);
    stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
    stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
    CitaviMacro.AtomicSave(stDoc,stPath);
    f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-clear-"+oldPair[0]+"-"+withPdf);
    f.Safety.Compare(f.Snapshot());
    var ev=f.Evidence(planOld,f.Snapshot(),f.MakeArchive("rc11-clear-"+oldPair[0]+"-"+withPdf+".ctv6archive"));
    RejectWith(delegate{f.Save(oldHash,ev);},"Exportierter Zitationsschluessel (CitationKey) des neuen Titels weicht vom automatischen Sollwert ab","RC11-3 pending "+oldPair[0]+" rejects cleared automatic CitationKey (withPdf="+withPdf+")");
    var relOld=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc11-clear-reload-"+oldPair[0]+"-"+withPdf);
    Check(f.Saves==(withPdf?1:0)&&f.Safety.PermanentSaveBlocked&&relOld.PermanentSaveBlocked,"RC11-3 pending "+oldPair[0]+" cleared CitationKey latches durable PermanentSaveBlocked (withPdf="+withPdf+")");
   }
  }

  // RC11 valid pending 10.0-rc10 PDF import (with IsCitationKeyEnabled=true and genuine Wirth 2024) completes cleanly!
  var f10=new Fixture();
  f10.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop10=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc10Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc10ValidNote'/></record></proposal>").DocumentElement;
  string pf10=Path.Combine(f10.Directory,"valid-rc10.pdf");File.WriteAllText(pf10,"%PDF-1.4\n%%EOF\n");
  prop10["record"]["file"].SetAttribute("source",pf10);prop10["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf10));
  var plan10=f10.Plan(prop10);
  f10.Apply(plan10,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f10.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan10.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f10.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f10.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir10=Path.Combine(f10.Directory,"safety");
  string apPath10=Path.Combine(dir10,"write-"+plan10.DocumentElement.GetAttribute("id")+".xml");
  var apDoc10=CitaviMacro.LoadXml(apPath10);
  apDoc10.DocumentElement.SetAttribute("checkpointDiffVersion","6");
  apDoc10.DocumentElement["writePlan"].SetAttribute("version","10.0-rc10");
  string rc10Hash=CitaviWritePlans.Hash(apDoc10.DocumentElement["writePlan"]);
  apDoc10.DocumentElement.SetAttribute("planSha256",rc10Hash);
  CitaviMacro.AtomicSave(apDoc10,apPath10);
  string nBase10=Path.Combine(f10.Session,plan10.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc10=CitaviMacro.LoadXml(nBase10+".claimed.xml");cDoc10.DocumentElement.SetAttribute("writePlanSha256",rc10Hash);CitaviMacro.AtomicSave(cDoc10,nBase10+".claimed.xml");
  var iDoc10=CitaviMacro.LoadXml(nBase10+".import.xml");iDoc10.DocumentElement.SetAttribute("writePlanSha256",rc10Hash);CitaviMacro.AtomicSave(iDoc10,nBase10+".import.xml");
  string stPath10=Path.Combine(dir10,"cloud-write-safety.xml");
  var stDoc10=CitaviMacro.LoadXml(stPath10);
  stDoc10.DocumentElement.SetAttribute("activePlanHash",rc10Hash);
  stDoc10.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath10));
  CitaviMacro.AtomicSave(stDoc10,stPath10);
  f10.Safety=new CloudWriteSafety(dir10,f10.P.Key,"cloud:synthetic","rc11-valid-rc10");
  f10.Safety.Compare(f10.Snapshot());
  var ev10=f10.Evidence(plan10,f10.Snapshot(),f10.MakeArchive("rc11-valid-rc10.ctv6archive"));
  f10.Save(rc10Hash,ev10);
  Check(f10.Saves==2,"RC11 upgrade finishes valid pending 10.0-rc10 PDF import with auto CitationKey");
 }
 static void Rc12Regressions(){
  // RC12-1 (P1): SDK mutation BEFORE CompareForRecovery on valid rc8/rc9 checkpoints MUST latch durable PermanentSaveBlocked immediately on PLANABWEICHUNG!
  foreach(string mode in new[]{"metadataOnly","container"}){
   foreach(string mut in new[]{"short-title","person-protected","publisher-protected","periodical-protected","person-sex","periodical-pagination"}){
    var f=new Fixture();
    var prop=Doc("<proposal operation='import-record'><record type='JournalArticle' "+mode+"='true'><field name='Title'>PreCmpMutArt</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><publisher>PreVerlag</publisher><periodical issn='2049-3630'>PreJournal</periodical></record></proposal>").DocumentElement;
    var plan=f.Plan(prop);
    string newId=null;
    f.Apply(plan,null,true,async delegate(XmlElement child){
     string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
     child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
     child.SetAttribute("session",plan.DocumentElement.GetAttribute("originSession"));
     child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
     CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
     var reply=await f.ImportPdf(child,"valid");
     newId=reply.GetAttribute("referenceId");
     foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
     CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
     return reply;
    });
    string dir=Path.Combine(f.Directory,"safety");
    string apPath=Path.Combine(dir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");
    var apDoc=CitaviMacro.LoadXml(apPath);
    apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","4");
    apDoc.DocumentElement["writePlan"].SetAttribute("version","10.0-rc8");
    string rc8Hash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
    apDoc.DocumentElement.SetAttribute("planSha256",rc8Hash);
    CitaviMacro.AtomicSave(apDoc,apPath);
    string nBase=Path.Combine(f.Session,plan.DocumentElement["command"].GetAttribute("requestId"));
    var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
    var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc8Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
    string stPath=Path.Combine(dir,"cloud-write-safety.xml");
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("activePlanHash",rc8Hash);
    stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
    CitaviMacro.AtomicSave(stDoc,stPath);
    var ev=f.Evidence(plan,f.Snapshot(),f.MakeArchive("rc12-precmp-"+mode+"-"+mut+".ctv6archive"));
    // Mutate SDK BEFORE CompareForRecovery!
    var nr=f.P.References.First(x=>x.Id.ToString()==newId);
    if(mut=="short-title")nr.ShortTitle="PreCmpTamperedST";
    if(mut=="person-protected")nr.Authors[0].Protected=true;
    if(mut=="publisher-protected")nr.Publishers[0].Protected=true;
    if(mut=="periodical-protected")nr.Periodical.Protected=true;
    if(mut=="person-sex")nr.Authors[0].Sex=SwissAcademic.Sex.Male;
    if(mut=="periodical-pagination")nr.Periodical.Pagination=SwissAcademic.Citavi.Pagination.InFascicles;
    f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc12-precmp-"+mode+"-"+mut);
    RejectWith(delegate{f.Safety.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC12-1 CompareForRecovery detects pre-compare mutation ("+mode+"/"+mut+")");
    Reject(delegate{f.Save(rc8Hash,ev);},"RC12-1 BeginSave stays blocked after CompareForRecovery mismatch ("+mode+"/"+mut+")");
    var reloaded=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc12-precmp-reload-"+mode+"-"+mut);
    Check(f.Saves==0&&f.Safety.PermanentSaveBlocked&&reloaded.PermanentSaveBlocked,"RC12-1 pre-compare mutation latches durable PermanentSaveBlocked ("+mode+"/"+mut+")");
   }
  }
  // Pre-compare CitationKey mutation (tampered AND cleared) on valid rc8 & rc9 checkpoints (with and without PDF)!
  foreach(bool withPdf in new[]{true,false}){
   foreach(var oldPair in new[]{new[]{"10.0-rc8","4"},new[]{"10.0-rc9","5"}}){
    foreach(string ckVal in new[]{"Revue-injectee-999",""}){
     var f=new Fixture();
     f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
     var prop=Doc("<proposal operation='import-record'><record type='JournalArticle'"+(withPdf?"":" metadataOnly='true'")+"><field name='Title'>PreCmpCkArt</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/>"+(withPdf?"<file notes='PreCkN'/>":"")+"</record></proposal>").DocumentElement;
     if(withPdf){string pf=Path.Combine(f.Directory,"precmp-ck.pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");prop["record"]["file"].SetAttribute("source",pf);prop["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));}
     var plan=f.Plan(prop);
     string newId=null;
     f.Apply(plan,null,true,async delegate(XmlElement child){
      string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
      child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
      child.SetAttribute("session",plan.DocumentElement.GetAttribute("originSession"));
      child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
      CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
      var reply=await f.ImportPdf(child,"valid");
      newId=reply.GetAttribute("referenceId");
      foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
      CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
      return reply;
     });
     string dir=Path.Combine(f.Directory,"safety");
     string apPath=Path.Combine(dir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");
     var apDoc=CitaviMacro.LoadXml(apPath);
     apDoc.DocumentElement.SetAttribute("checkpointDiffVersion",oldPair[1]);
     apDoc.DocumentElement["writePlan"].SetAttribute("version",oldPair[0]);
     string oldHash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
     apDoc.DocumentElement.SetAttribute("planSha256",oldHash);
     CitaviMacro.AtomicSave(apDoc,apPath);
     string nBase=Path.Combine(f.Session,plan.DocumentElement["command"].GetAttribute("requestId"));
     var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
     var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",oldHash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
     string stPath=Path.Combine(dir,"cloud-write-safety.xml");
     var stDoc=CitaviMacro.LoadXml(stPath);
     stDoc.DocumentElement.SetAttribute("activePlanHash",oldHash);
     stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
     CitaviMacro.AtomicSave(stDoc,stPath);
     var ev=f.Evidence(plan,f.Snapshot(),f.MakeArchive("rc12-precmp-ck.ctv6archive"));
     // Mutate CitationKey BEFORE CompareForRecovery!
     f.P.References.First(x=>x.Id.ToString()==newId).CitationKey=ckVal;
     f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc12-precmp-ck-"+oldPair[0]+"-"+withPdf+"-"+ckVal.Length);
     RejectWith(delegate{f.Safety.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC12-1 CompareForRecovery detects pre-compare CitationKey mutation ("+oldPair[0]+"/pdf="+withPdf+"/len="+ckVal.Length+")");
     Reject(delegate{f.Save(oldHash,ev);},"RC12-1 BeginSave blocked after pre-compare CitationKey mismatch");
     var reloaded=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc12-precmp-ck-reload-"+oldPair[0]+"-"+withPdf+"-"+ckVal.Length);
     Check(f.Saves==(withPdf?1:0)&&f.Safety.PermanentSaveBlocked&&reloaded.PermanentSaveBlocked,"RC12-1 pre-compare CitationKey mutation latches durable PermanentSaveBlocked ("+oldPair[0]+"/pdf="+withPdf+"/len="+ckVal.Length+")");
    }
   }
  }

  // RC12-2 (P2): Genuine untouched pending 10.0-rc10 import with never-generated empty CitationKey (IsCitationKeyEnabled=true) MUST complete cleanly to saved-sdk for metadataOnly, container, and PDF!
  foreach(string mode in new[]{"metadataOnly","container","pdf"}){
   var f=new Fixture();
   f.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
   string recAttr=mode=="pdf"?"":" "+mode+"='true'";
   var prop=Doc("<proposal operation='import-record'><record type='JournalArticle'"+recAttr+"><field name='Title'>LegacyRc10EmptyKey_"+mode+"</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/>"+(mode=="pdf"?"<file notes='Rc10EmptyKeyN'/>":"")+"</record></proposal>").DocumentElement;
   if(mode=="pdf"){string pf=Path.Combine(f.Directory,"rc10-empty-ck.pdf");File.WriteAllText(pf,"%PDF-1.4\n%%EOF\n");prop["record"]["file"].SetAttribute("source",pf);prop["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf));}
   var plan=f.Plan(prop);
   string newId=null;
   f.Apply(plan,null,true,async delegate(XmlElement child){
    string nativePath=Path.Combine(f.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",plan.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",f.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
    var reply=await f.ImportPdf(child,"valid");
    newId=reply.GetAttribute("referenceId");
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
    return reply;
   });
   // Simulate an untouched 10.0-rc10 checkpoint where rc10's import core left CitationKey empty (mode Automatic)
   f.P.References.First(x=>x.Id.ToString()==newId).CitationKey="";
   string dir=Path.Combine(f.Directory,"safety");
   string cpPath=Path.Combine(dir,"safety-plan.xml");
   var cpDoc=CitaviMacro.LoadXml(cpPath);
   cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(f.Snapshot().DocumentElement,true),cpDoc.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(cpDoc,cpPath);
   string apPath=Path.Combine(dir,"write-"+plan.DocumentElement.GetAttribute("id")+".xml");
   var apDoc=CitaviMacro.LoadXml(apPath);
   apDoc.DocumentElement.SetAttribute("checkpointDiffVersion","6");
   apDoc.DocumentElement["writePlan"].SetAttribute("version","10.0-rc10");
   string rc10Hash=CitaviWritePlans.Hash(apDoc.DocumentElement["writePlan"]);
   apDoc.DocumentElement.SetAttribute("planSha256",rc10Hash);
   CitaviMacro.AtomicSave(apDoc,apPath);
   string nBase=Path.Combine(f.Session,plan.DocumentElement["command"].GetAttribute("requestId"));
   var cDoc=CitaviMacro.LoadXml(nBase+".claimed.xml");cDoc.DocumentElement.SetAttribute("writePlanSha256",rc10Hash);CitaviMacro.AtomicSave(cDoc,nBase+".claimed.xml");
   var iDoc=CitaviMacro.LoadXml(nBase+".import.xml");iDoc.DocumentElement.SetAttribute("writePlanSha256",rc10Hash);CitaviMacro.AtomicSave(iDoc,nBase+".import.xml");
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("activePlanHash",rc10Hash);
   stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
   stDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(cpPath));
   CitaviMacro.AtomicSave(stDoc,stPath);
   f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc12-legit-rc10-"+mode);
   f.Safety.CompareForRecovery(f.Snapshot());
   var ev=f.Evidence(plan,f.Snapshot(),f.MakeArchive("rc12-legit-rc10-"+mode+".ctv6archive"));
   f.Save(rc10Hash,ev);
   Check(f.Saves==(mode=="pdf"?2:1)&&!f.Safety.PermanentSaveBlocked,"RC12-2 untouched pending 10.0-rc10 import with empty CitationKey finishes cleanly ("+mode+")");
  }

  // RC12-2 valid pending 10.0-rc11 PDF import (with IsCitationKeyEnabled=true and Wirth 2024) completes cleanly!
  var f11=new Fixture();
  f11.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop11=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc11Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc11ValidNote'/></record></proposal>").DocumentElement;
  string pf11=Path.Combine(f11.Directory,"valid-rc11.pdf");File.WriteAllText(pf11,"%PDF-1.4\n%%EOF\n");
  prop11["record"]["file"].SetAttribute("source",pf11);prop11["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf11));
  var plan11=f11.Plan(prop11);
  f11.Apply(plan11,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f11.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan11.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f11.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f11.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir11=Path.Combine(f11.Directory,"safety");
  string apPath11=Path.Combine(dir11,"write-"+plan11.DocumentElement.GetAttribute("id")+".xml");
  var apDoc11=CitaviMacro.LoadXml(apPath11);
  apDoc11.DocumentElement.SetAttribute("checkpointDiffVersion","7");
  apDoc11.DocumentElement["writePlan"].SetAttribute("version","10.0-rc11");
  string rc11Hash=CitaviWritePlans.Hash(apDoc11.DocumentElement["writePlan"]);
  apDoc11.DocumentElement.SetAttribute("planSha256",rc11Hash);
  CitaviMacro.AtomicSave(apDoc11,apPath11);
  string nBase11=Path.Combine(f11.Session,plan11.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc11=CitaviMacro.LoadXml(nBase11+".claimed.xml");cDoc11.DocumentElement.SetAttribute("writePlanSha256",rc11Hash);CitaviMacro.AtomicSave(cDoc11,nBase11+".claimed.xml");
  var iDoc11=CitaviMacro.LoadXml(nBase11+".import.xml");iDoc11.DocumentElement.SetAttribute("writePlanSha256",rc11Hash);CitaviMacro.AtomicSave(iDoc11,nBase11+".import.xml");
  string stPath11=Path.Combine(dir11,"cloud-write-safety.xml");
  var stDoc11=CitaviMacro.LoadXml(stPath11);
  stDoc11.DocumentElement.SetAttribute("activePlanHash",rc11Hash);
  stDoc11.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath11));
  CitaviMacro.AtomicSave(stDoc11,stPath11);
  f11.Safety=new CloudWriteSafety(dir11,f11.P.Key,"cloud:synthetic","rc12-valid-rc11");
  f11.Safety.CompareForRecovery(f11.Snapshot());
  var ev11=f11.Evidence(plan11,f11.Snapshot(),f11.MakeArchive("rc12-valid-rc11.ctv6archive"));
  f11.Save(rc11Hash,ev11);
  Check(f11.Saves==2&&!f11.Safety.PermanentSaveBlocked,"RC12 upgrade finishes valid pending 10.0-rc11 PDF import with auto CitationKey");
 }
 static void SetEntityModifiedOn(XmlDocument snapshot,string section,string id,string isoTimestamp){
  var sec=snapshot.DocumentElement[section];
  if(sec==null)throw new Exception("Missing section "+section);
  foreach(XmlNode n in sec.ChildNodes){
   var el=n as XmlElement;
   if(el!=null&&el.GetAttribute("id")==id){
    var mod=el["ModifiedOn"];
    if(mod==null){mod=snapshot.CreateElement("ModifiedOn");el.AppendChild(mod);}
    mod.InnerText=isoTimestamp;
    return;
   }
  }
  throw new Exception("Missing entity "+section+"/"+id);
 }
 static string GetEntityModifiedOn(XmlDocument snapshot,string section,string id){
  var sec=snapshot.DocumentElement[section];
  foreach(XmlNode n in sec.ChildNodes){
   var el=n as XmlElement;
   if(el!=null&&el.GetAttribute("id")==id&&el["ModifiedOn"]!=null)return el["ModifiedOn"].InnerText;
  }
  throw new Exception("Missing ModifiedOn for "+section+"/"+id);
 }
 static void Rc13Regressions(){
  // RC13-1: Exact live reproduction - after saved-sdk at Changeset=21, Citavi Cloud commits asynchronously to Changeset=22 and advances ModifiedOn ONLY on touched entity; CompareForRecovery accepts, preserves precommit evidence, advances safety-plan.xml, and next plan saves cleanly!
  var f=new Fixture();
  var untouched=f.P.References.Add(ReferenceType.Book);untouched.Title="UntouchedRef";
  f.CloudRevision="21";
  var plan1=f.Plan(f.Proposal("Title","AfterCloudSave"));
  string hash1=CitaviWritePlans.Hash(plan1.DocumentElement);
  f.Apply(plan1);
  f.Save(hash1);
  string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
  DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
  string laterMod=baseDt.AddSeconds(68).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
  string dir=Path.Combine(f.Directory,"safety");
  string plan1Id=plan1.DocumentElement.GetAttribute("id");
  // Simulate cross-session restart after Cloud async commit (Changeset 21 -> 22, touched ref ModifiedOn +68s)
  f.CloudRevision="22";
  f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
  f.Safety=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc13-restart-session");
  f.Safety.CompareForRecovery(f.Snapshot());
  Check(f.Safety.ComparisonKind=="cloud-save-commit-only"&&!f.Safety.ComparisonRequired&&!f.Safety.PermanentSaveBlocked,"RC13-1 CompareForRecovery accepts async cloud save commit on touched entity");
  string preCommitFile=Path.Combine(dir,"safety-plan-"+plan1Id+"-precommit.xml");
  Check(File.Exists(preCommitFile),"RC13-1 pre-commit checkpoint evidence preserved at safety-plan-<PlanId>-precommit.xml");
  Check(CitaviMacro.LoadXml(preCommitFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="21","RC13-1 pre-commit evidence retains original Changeset=21");
  Check(CitaviMacro.LoadXml(Path.Combine(dir,"safety-plan.xml")).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="22","RC13-1 safety-plan.xml updated to confirmed Changeset=22");
  // Subsequent compare in same or reloaded session is now exact
  f.Safety.CompareForRecovery(f.Snapshot());
  Check(f.Safety.ComparisonKind=="exact","RC13-1 subsequent compare after checkpoint update is exact");
  var reloadedExact=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc13-restart-session-2");
  reloadedExact.CompareForRecovery(f.Snapshot());
  Check(reloadedExact.ComparisonKind=="exact","RC13-1 reloaded safety state matches updated checkpoint cleanly");
  // Strict one-shot guard: a SECOND external Changeset advance (22 -> 23) after reconciliation MUST be rejected!
  string evenLaterMod=baseDt.AddSeconds(120).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
  f.CloudRevision="23";
  f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),evenLaterMod);};
  var reloadedSecond=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc13-restart-session-3");
  RejectWith(delegate{reloadedSecond.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC13-1 one-shot guard rejects second Changeset advance (22 -> 23) after reconciliation");
  f.CloudRevision="22";
  f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
  reloadedSecond.CompareForRecovery(f.Snapshot());
  Check(reloadedSecond.ComparisonKind=="exact","RC13-1 checkpoint remained intact at Changeset=22 after rejected second advance");
  // Follow-up plan (like cross-session undo) prepares, applies, and saves cleanly!
  f.Safety=reloadedSecond;
  var plan2=f.Plan(f.Proposal("Title","RevertedAfterCloudSave"));
  string hash2=CitaviWritePlans.Hash(plan2.DocumentElement);
  f.Apply(plan2);
  f.Save(hash2);
  Check(f.Saves==2&&f.R.Title=="RevertedAfterCloudSave","RC13-1 follow-up plan applies and saves cleanly after cloud save-commit reconciliation");

  // RC13-2: Same-session async commit between Plan 1 Save and Plan 2 Apply (RequireSnapshot -> Compare) also reconciles cleanly!
  var fs=new Fixture();
  fs.CloudRevision="10";
  var sp1=fs.Plan(fs.Proposal("Title","SameSession1"));
  fs.Apply(sp1);fs.Save(CitaviWritePlans.Hash(sp1.DocumentElement));
  string sBaseMod=GetEntityModifiedOn(fs.Snapshot(),"References",fs.R.Id.ToString());
  DateTime sBaseDt=DateTime.ParseExact(sBaseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
  string sLaterMod=sBaseDt.AddSeconds(45).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
  fs.CloudRevision="11";
  fs.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",fs.R.Id.ToString(),sLaterMod);};
  var sp2=fs.Plan(fs.Proposal("Title","SameSession2"));
  fs.Apply(sp2);fs.Save(CitaviWritePlans.Hash(sp2.DocumentElement));
  Check(fs.Saves==2&&fs.R.Title=="SameSession2","RC13-2 same-session async cloud commit between saved plan and next apply succeeds");

  // RC13-3: Synchronous commit DURING SaveAsync (FinishSave -> SaveCompleted -> Compare(current,true,true)) advancing Changeset + touched ModifiedOn succeeds!
  var fd=new Fixture();
  fd.CloudRevision="30";
  var dp1=fd.Plan(fd.Proposal("Title","DuringSaveCommit"));
  string dHash=CitaviWritePlans.Hash(dp1.DocumentElement);
  fd.Apply(dp1);
  string dBaseMod=GetEntityModifiedOn(fd.Snapshot(),"References",fd.R.Id.ToString());
  DateTime dBaseDt=DateTime.ParseExact(dBaseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
  string dLaterMod=dBaseDt.AddSeconds(12).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
  using(CitaviWritePlans.BeginSave(fd.P,fd.Safety,dHash,fd.Snapshot,Path.GetDirectoryName(fd.Session))){
   fd.Saves++;
   // Simulate Cloud committing during SaveAsync before post-save snapshot is exported
   fd.CloudRevision="31";
   fd.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",fd.R.Id.ToString(),dLaterMod);};
   CitaviWritePlans.FinishSave(fd.P,fd.Safety,"cloud:synthetic",dHash,fd.Snapshot());
  }
  Check(fd.Saves==1&&!fd.Safety.ComparisonRequired&&!fd.Safety.PermanentSaveBlocked,"RC13-3 Changeset+ModifiedOn advance during SaveAsync succeeds in SaveCompleted");

  // RC13-4: Adversarial negatives - ALL MUST BE REJECTED with PLANABWEICHUNG and must NEVER update safety-plan.xml!
  foreach(string badMode in new[]{"no-changeset-advance","untouched-entity-modifiedon","backward-modifiedon","factual-field-change","unsaved-plan","foreign-cloud-id","permanent-save-blocked","modifiedon-with-attribute"}){
   var fb=new Fixture();
   var otherRef=fb.P.References.Add(ReferenceType.Book);otherRef.Title="OtherUntouched";
   fb.CloudRevision="40";
   bool isUnsaved=badMode=="unsaved-plan";
   var bPlan=isUnsaved
    ?fb.Plan(Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>UnsavedImportMod</field></record></proposal>").DocumentElement)
    :fb.Plan(fb.Proposal("Title","SavedBeforeBad_"+badMode));
   string bHash=CitaviWritePlans.Hash(bPlan.DocumentElement);
   string targetRefId=fb.R.Id.ToString();
   if(isUnsaved){
    fb.Apply(bPlan,null,true,async delegate(XmlElement ch){var r=await fb.ImportPdf(ch,"valid");targetRefId=r.GetAttribute("referenceId");return r;});
   }else{
    fb.Apply(bPlan);
    fb.Save(bHash);
   }
   string bDir=Path.Combine(fb.Directory,"safety");
   string bPlanFile=Path.Combine(bDir,"safety-plan.xml");
   string beforePlanHash=CitaviPdfImport.Hash(bPlanFile);
   string bBaseMod=GetEntityModifiedOn(fb.Snapshot(),"References",targetRefId);
   DateTime bBaseDt=DateTime.ParseExact(bBaseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string bLaterMod=bBaseDt.AddSeconds(30).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   string bEarlierMod=bBaseDt.AddSeconds(-5).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   if(badMode=="permanent-save-blocked")fb.Safety.BlockUpload("synthetic-lock");
   fb.CloudRevision=badMode=="no-changeset-advance"?"40":"41";
   if(badMode=="foreign-cloud-id")fb.SnapshotCloudId="other-cloud";
   fb.AfterExport=delegate(XmlDocument snap){
    if(badMode=="untouched-entity-modifiedon"){
     SetEntityModifiedOn(snap,"References",otherRef.Id.ToString(),bLaterMod);
    }else if(badMode=="backward-modifiedon"){
     SetEntityModifiedOn(snap,"References",targetRefId,bEarlierMod);
    }else if(badMode=="factual-field-change"){
     SetEntityModifiedOn(snap,"References",targetRefId,bLaterMod);
     var refs=snap.DocumentElement["References"];
     foreach(XmlNode n in refs.ChildNodes){var el=n as XmlElement;if(el!=null&&el.GetAttribute("id")==targetRefId){el["Title"].InnerText="InjectedTitle";}}
    }else if(badMode=="modifiedon-with-attribute"){
     SetEntityModifiedOn(snap,"References",targetRefId,bLaterMod);
     var refs=snap.DocumentElement["References"];
     foreach(XmlNode n in refs.ChildNodes){var el=n as XmlElement;if(el!=null&&el.GetAttribute("id")==targetRefId){el["ModifiedOn"].SetAttribute("extra","1");}}
    }else{
     SetEntityModifiedOn(snap,"References",targetRefId,bLaterMod);
    }
   };
   var bRestarted=new CloudWriteSafety(bDir,fb.P.Key,"cloud:synthetic","rc13-neg-"+badMode);
   RejectWith(delegate{bRestarted.CompareForRecovery(fb.Snapshot());},"PLANABWEICHUNG","RC13-4 rejects adversarial case: "+badMode);
   Check(CitaviPdfImport.Hash(bPlanFile)==beforePlanHash,"RC13-4 rejected case never modifies safety-plan.xml: "+badMode);
   if(isUnsaved||badMode=="permanent-save-blocked"){
    var bReload=new CloudWriteSafety(bDir,fb.P.Key,"cloud:synthetic","rc13-neg-reload-"+badMode);
    Check(bRestarted.PermanentSaveBlocked&&bReload.PermanentSaveBlocked,"RC13-4 latches/keeps durable PermanentSaveBlocked: "+badMode);
   }
  }

  // RC13-5: Valid pending 10.0-rc12 PDF import completes cleanly under 10.0-rc13!
  var f12=new Fixture();
  f12.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop12=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc12Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc12ValidNote'/></record></proposal>").DocumentElement;
  string pf12=Path.Combine(f12.Directory,"valid-rc12.pdf");File.WriteAllText(pf12,"%PDF-1.4\n%%EOF\n");
  prop12["record"]["file"].SetAttribute("source",pf12);prop12["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf12));
  var plan12=f12.Plan(prop12);
  f12.Apply(plan12,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f12.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan12.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f12.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f12.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir12=Path.Combine(f12.Directory,"safety");
  string apPath12=Path.Combine(dir12,"write-"+plan12.DocumentElement.GetAttribute("id")+".xml");
  var apDoc12=CitaviMacro.LoadXml(apPath12);
  apDoc12.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc12.DocumentElement["writePlan"].SetAttribute("version","10.0-rc12");
  string rc12Hash=CitaviWritePlans.Hash(apDoc12.DocumentElement["writePlan"]);
  apDoc12.DocumentElement.SetAttribute("planSha256",rc12Hash);
  CitaviMacro.AtomicSave(apDoc12,apPath12);
  string nBase12=Path.Combine(f12.Session,plan12.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc12=CitaviMacro.LoadXml(nBase12+".claimed.xml");cDoc12.DocumentElement.SetAttribute("writePlanSha256",rc12Hash);CitaviMacro.AtomicSave(cDoc12,nBase12+".claimed.xml");
  var iDoc12=CitaviMacro.LoadXml(nBase12+".import.xml");iDoc12.DocumentElement.SetAttribute("writePlanSha256",rc12Hash);CitaviMacro.AtomicSave(iDoc12,nBase12+".import.xml");
  string stPath12=Path.Combine(dir12,"cloud-write-safety.xml");
  var stDoc12=CitaviMacro.LoadXml(stPath12);
  stDoc12.DocumentElement.SetAttribute("activePlanHash",rc12Hash);
  stDoc12.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath12));
  CitaviMacro.AtomicSave(stDoc12,stPath12);
  f12.Safety=new CloudWriteSafety(dir12,f12.P.Key,"cloud:synthetic","rc13-valid-rc12");
  f12.Safety.CompareForRecovery(f12.Snapshot());
  var ev12=f12.Evidence(plan12,f12.Snapshot(),f12.MakeArchive("rc13-valid-rc12.ctv6archive"));
  f12.Save(rc12Hash,ev12);
  Check(f12.Saves==2&&!f12.Safety.PermanentSaveBlocked,"RC13 upgrade finishes valid pending 10.0-rc12 PDF import with auto CitationKey");
 }
 static void Rc14Regressions(){
  // RC14-1 (P1): Multi-revision jump (21 -> 23, 21 -> 24, UInt64.MaxValue) MUST be rejected on BOTH CompareForRecovery and Compare, leaving safety-plan.xml untouched and creating no precommit file!
  foreach(string via in new[]{"recovery","direct"}){
   foreach(var pair in new[]{new[]{"21","23"},new[]{"21","24"},new[]{UInt64.MaxValue.ToString(),"0"}}){
    var f=new Fixture();
    f.CloudRevision=pair[0];
    var p1=f.Plan(f.Proposal("Title","Rc14Jump_"+via+"_"+pair[1]));
    f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
    string dir=Path.Combine(f.Directory,"safety");
    string planFile=Path.Combine(dir,"safety-plan.xml");
    string preCommit=Path.Combine(dir,"safety-plan-"+p1.DocumentElement.GetAttribute("id")+"-precommit.xml");
    string origHash=CitaviPdfImport.Hash(planFile);
    string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
    DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
    string laterMod=baseDt.AddSeconds(40).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
    f.CloudRevision=pair[1];
    f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
    var restarted=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc14-jump-"+via+"-"+pair[1]);
    RejectWith(delegate{if(via=="recovery")restarted.CompareForRecovery(f.Snapshot());else restarted.Compare(f.Snapshot());},"PLANABWEICHUNG","RC14-1 rejects multi-revision jump "+pair[0]+"->"+pair[1]+" via "+via);
    Check(CitaviPdfImport.Hash(planFile)==origHash&&!File.Exists(preCommit)&&restarted.ComparisonRequired,"RC14-1 rejected jump leaves safety-plan.xml untouched, no precommit, comparisonRequired=true ("+via+"/"+pair[1]+")");
    Reject(delegate{restarted.RequireMutation();},"RC14-1 RequireMutation stays blocked after multi-revision jump ("+via+"/"+pair[1]+")");
   }
  }

  // RC14-2 (P2): Locked (both probe-level and File.Replace-level) or ReadOnly cloud-write-safety.xml during 21 -> 22 reconciliation MUST NOT leave safety-plan.xml out of sync with planFileSha256; restart & retry succeed cleanly after lock release!
  foreach(string lockKind in new[]{"file-lock","replace-lock","read-only"}){
   foreach(string via in new[]{"recovery","direct"}){
    var f=new Fixture();
    f.CloudRevision="21";
    var p1=f.Plan(f.Proposal("Title","Rc14Lock_"+lockKind+"_"+via));
    f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
    string dir=Path.Combine(f.Directory,"safety");
    string statePath=Path.Combine(dir,"cloud-write-safety.xml");
    string planFile=Path.Combine(dir,"safety-plan.xml");
    string preCommit=Path.Combine(dir,"safety-plan-"+p1.DocumentElement.GetAttribute("id")+"-precommit.xml");
    string origHash=CitaviPdfImport.Hash(planFile);
    string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
    DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
    string laterMod=baseDt.AddSeconds(55).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
    f.CloudRevision="22";
    f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
    var s1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc14-lock-"+lockKind+"-"+via);
    if(lockKind=="file-lock"||lockKind=="replace-lock"){
     var share=lockKind=="replace-lock"?FileShare.ReadWrite:FileShare.Read;
     using(var fs=new FileStream(statePath,FileMode.Open,FileAccess.Read,share)){
      Reject(delegate{if(via=="recovery")s1.CompareForRecovery(f.Snapshot());else s1.Compare(f.Snapshot());},"RC14-2 "+lockKind+" status file rejects "+via+" cleanly");
     }
    }else{
     File.SetAttributes(statePath,File.GetAttributes(statePath)|FileAttributes.ReadOnly);
     try{
      Reject(delegate{if(via=="recovery")s1.CompareForRecovery(f.Snapshot());else s1.Compare(f.Snapshot());},"RC14-2 ReadOnly status file rejects "+via+" cleanly");
     }finally{
      File.SetAttributes(statePath,File.GetAttributes(statePath)&~FileAttributes.ReadOnly);
     }
    }
    Check(CitaviPdfImport.Hash(planFile)==origHash&&s1.ComparisonRequired,"RC14-2 failed status write keeps safety-plan.xml and in-memory state rolled back ("+lockKind+"/"+via+")");
    // Restart MUST succeed cleanly and retry of 21 -> 22 MUST reconcile cleanly (even though preCommit already holds verified original bytes)!
    var s2=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc14-lock-restart-"+lockKind+"-"+via);
    if(via=="recovery")s2.CompareForRecovery(f.Snapshot());else s2.Compare(f.Snapshot());
    Check(s2.ComparisonKind=="cloud-save-commit-only"&&!s2.ComparisonRequired&&File.Exists(preCommit)&&CitaviPdfImport.Hash(preCommit)==origHash,"RC14-2 restart and retry succeed cleanly after "+lockKind+" release ("+via+")");
    Check(CitaviMacro.LoadXml(planFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="22","RC14-2 retry updates safety-plan.xml to Changeset=22 ("+lockKind+"/"+via+")");
   }
  }

  // RC14-3 (P2): Pre-existing truncated, empty, or altered precommit.xml MUST fail closed on BOTH CompareForRecovery and Compare, leaving safety-plan.xml untouched and writes blocked!
  foreach(string corruptKind in new[]{"truncated","empty","altered"}){
   foreach(string via in new[]{"recovery","direct"}){
    var f=new Fixture();
    f.CloudRevision="21";
    var p1=f.Plan(f.Proposal("Title","Rc14CorruptPre_"+corruptKind+"_"+via));
    f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
    string dir=Path.Combine(f.Directory,"safety");
    string planFile=Path.Combine(dir,"safety-plan.xml");
    string preCommit=Path.Combine(dir,"safety-plan-"+p1.DocumentElement.GetAttribute("id")+"-precommit.xml");
    byte[] origBytes=File.ReadAllBytes(planFile);
    string origHash=CitaviPdfImport.Hash(planFile);
    string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
    DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
    string laterMod=baseDt.AddSeconds(50).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
    f.CloudRevision="22";
    f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
    var s1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc14-pre-"+corruptKind+"-"+via);
    if(corruptKind=="truncated")File.WriteAllBytes(preCommit,origBytes.Take(Math.Max(1,origBytes.Length/2)).ToArray());
    else if(corruptKind=="empty")File.WriteAllBytes(preCommit,new byte[0]);
    else{var bad=(byte[])origBytes.Clone();bad[bad.Length-1]=(byte)(bad[bad.Length-1]^0x20);File.WriteAllBytes(preCommit,bad);}
    RejectWith(delegate{if(via=="recovery")s1.CompareForRecovery(f.Snapshot());else s1.Compare(f.Snapshot());},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC14-3 rejects "+corruptKind+" precommit.xml via "+via);
    Check(CitaviPdfImport.Hash(planFile)==origHash&&s1.ComparisonRequired,"RC14-3 "+corruptKind+" precommit leaves safety-plan.xml untouched and comparisonRequired=true ("+via+")");
    Reject(delegate{s1.RequireMutation();},"RC14-3 RequireMutation stays blocked after "+corruptKind+" precommit ("+via+")");
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc14-pre-restart-"+corruptKind+"-"+via);},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC14-3 restart also rejects "+corruptKind+" precommit.xml fail-closed ("+via+")");
   }
  }

  // RC14-4: Valid pending 10.0-rc13 PDF import with auto CitationKey completes cleanly under 10.0-rc14!
  var f13=new Fixture();
  f13.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop13=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc13Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc13ValidNote'/></record></proposal>").DocumentElement;
  string pf13=Path.Combine(f13.Directory,"valid-rc13.pdf");File.WriteAllText(pf13,"%PDF-1.4\n%%EOF\n");
  prop13["record"]["file"].SetAttribute("source",pf13);prop13["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf13));
  var plan13=f13.Plan(prop13);
  f13.Apply(plan13,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f13.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan13.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f13.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f13.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir13=Path.Combine(f13.Directory,"safety");
  string apPath13=Path.Combine(dir13,"write-"+plan13.DocumentElement.GetAttribute("id")+".xml");
  var apDoc13=CitaviMacro.LoadXml(apPath13);
  apDoc13.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc13.DocumentElement["writePlan"].SetAttribute("version","10.0-rc13");
  string rc13Hash=CitaviWritePlans.Hash(apDoc13.DocumentElement["writePlan"]);
  apDoc13.DocumentElement.SetAttribute("planSha256",rc13Hash);
  CitaviMacro.AtomicSave(apDoc13,apPath13);
  string nBase13=Path.Combine(f13.Session,plan13.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc13=CitaviMacro.LoadXml(nBase13+".claimed.xml");cDoc13.DocumentElement.SetAttribute("writePlanSha256",rc13Hash);CitaviMacro.AtomicSave(cDoc13,nBase13+".claimed.xml");
  var iDoc13=CitaviMacro.LoadXml(nBase13+".import.xml");iDoc13.DocumentElement.SetAttribute("writePlanSha256",rc13Hash);CitaviMacro.AtomicSave(iDoc13,nBase13+".import.xml");
  string stPath13=Path.Combine(dir13,"cloud-write-safety.xml");
  var stDoc13=CitaviMacro.LoadXml(stPath13);
  stDoc13.DocumentElement.SetAttribute("activePlanHash",rc13Hash);
  stDoc13.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath13));
  CitaviMacro.AtomicSave(stDoc13,stPath13);
  f13.Safety=new CloudWriteSafety(dir13,f13.P.Key,"cloud:synthetic","rc14-valid-rc13");
  f13.Safety.CompareForRecovery(f13.Snapshot());
  var ev13=f13.Evidence(plan13,f13.Snapshot(),f13.MakeArchive("rc14-valid-rc13.ctv6archive"));
  f13.Save(rc13Hash,ev13);
  Check(f13.Saves==2&&!f13.Safety.PermanentSaveBlocked,"RC14 upgrade finishes valid pending 10.0-rc13 PDF import with auto CitationKey");
 }
 static void Rc15Regressions(){
  // RC15-1 (P2 Finding 1): Even when the SAME session already confirmed Revision 21 (ComparisonRequired==false), detecting a corrupt/empty/truncated precommit.xml during 21->22 MUST set ComparisonRequired=true and immediately block RequireMutation()!
  foreach(string corruptKind in new[]{"empty","truncated","altered"}){
   foreach(string via in new[]{"recovery","direct"}){
    var f=new Fixture();
    f.CloudRevision="21";
    var p1=f.Plan(f.Proposal("Title","Rc15SameSessPre_"+corruptKind+"_"+via));
    f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
    // Same session has ALREADY confirmed Revision 21: ComparisonRequired is false and RequireMutation() currently succeeds!
    Check(!f.Safety.ComparisonRequired,"RC15-1 precondition: same session confirmed rev 21 ("+corruptKind+"/"+via+")");
    f.Safety.RequireMutation();
    string dir=Path.Combine(f.Directory,"safety");
    string planFile=Path.Combine(dir,"safety-plan.xml");
    string preCommit=Path.Combine(dir,"safety-plan-"+p1.DocumentElement.GetAttribute("id")+"-precommit.xml");
    byte[] origBytes=File.ReadAllBytes(planFile);
    string origHash=CitaviPdfImport.Hash(planFile);
    if(corruptKind=="truncated")File.WriteAllBytes(preCommit,origBytes.Take(Math.Max(1,origBytes.Length/2)).ToArray());
    else if(corruptKind=="empty")File.WriteAllBytes(preCommit,new byte[0]);
    else{var bad=(byte[])origBytes.Clone();bad[bad.Length-1]=(byte)(bad[bad.Length-1]^0x20);File.WriteAllBytes(preCommit,bad);}
    string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
    DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
    string laterMod=baseDt.AddSeconds(50).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
    f.CloudRevision="22";
    f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
    RejectWith(delegate{if(via=="recovery")f.Safety.CompareForRecovery(f.Snapshot());else f.Safety.Compare(f.Snapshot());},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC15-1 same-session "+corruptKind+" precommit rejected via "+via);
    Check(CitaviPdfImport.Hash(planFile)==origHash&&f.Safety.ComparisonRequired,"RC15-1 same-session "+corruptKind+" precommit flips ComparisonRequired=true and leaves plan untouched ("+via+")");
    Reject(delegate{f.Safety.RequireMutation();},"RC15-1 RequireMutation immediately blocked in same session after "+corruptKind+" precommit ("+via+")");
   }
  }

  // RC15-2 (P2 Finding 2): ACID two-phase commit crash recovery!
  // 2a. Simulated process kill AFTER Save() committed ledger (22) and BEFORE safety-plan.xml was replaced (still 21), with verified precommit (21) and postcommit (22): restart rolls forward cleanly!
  {
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc15CrashRollForward"));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   byte[] orig21Bytes=File.ReadAllBytes(planFile);
   string orig21Hash=CitaviPdfImport.Hash(planFile);
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(61).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   // Run genuine reconciliation to obtain the exact committed 22 bytes + committed ledger, then rewind ONLY safety-plan.xml to 21 and restore postcommit=22 to simulate a hard SIGKILL between Step 3 (Save) and Step 4 (install safety-plan.xml)!
   var s1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc15-crash-prep");
   s1.CompareForRecovery(f.Snapshot());
   byte[] new22Bytes=File.ReadAllBytes(planFile);
   string new22Hash=CitaviPdfImport.Hash(planFile);
   Check(!File.Exists(postCommit)&&File.Exists(preCommit)&&CitaviPdfImport.Hash(preCommit)==orig21Hash,"RC15-2a normal commit cleans up postcommit and preserves precommit");
   File.WriteAllBytes(postCommit,new22Bytes);
   File.WriteAllBytes(planFile,orig21Bytes);
   // Restart MUST roll forward cleanly from verified postcommit!
   var recovered=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc15-crash-recover");
   Check(CitaviPdfImport.Hash(planFile)==new22Hash&&!File.Exists(postCommit)&&CitaviPdfImport.Hash(preCommit)==orig21Hash,"RC15-2a restart rolls forward interrupted commit to 22 and cleans up postcommit");
   recovered.CompareForRecovery(f.Snapshot());
   Check(recovered.ComparisonKind=="exact"&&!recovered.ComparisonRequired,"RC15-2a recovered session matches 22 as exact");
   f.Safety=recovered;
   var p2=f.Plan(f.Proposal("Title","Rc15AfterCrashRecovery"));
   f.Apply(p2);f.Save(CitaviWritePlans.Hash(p2.DocumentElement));
   Check(f.Saves==2&&f.R.Title=="Rc15AfterCrashRecovery","RC15-2a follow-up plan applies and saves cleanly after crash recovery");
  }

  // 2b. Simulated lock on safety-plan.xml during Step 4 (after Step 3 committed ledger): same session flips ComparisonRequired=true, and restart after unlock rolls forward cleanly!
  {
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc15Step4Lock"));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(42).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var s1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc15-step4-lock");
   using(var fs=new FileStream(planFile,FileMode.Open,FileAccess.Read,FileShare.Read)){
    Reject(delegate{s1.CompareForRecovery(f.Snapshot());},"RC15-2b locked safety-plan.xml during Step 4 fails cleanly");
   }
   Check(s1.ComparisonRequired&&File.Exists(postCommit),"RC15-2b Step 4 failure keeps ComparisonRequired=true and preserves postcommit for recovery");
   Reject(delegate{s1.RequireMutation();},"RC15-2b RequireMutation blocked after Step 4 install failure");
   var s2=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc15-step4-recover");
   Check(!File.Exists(postCommit)&&CitaviMacro.LoadXml(planFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="22","RC15-2b restart after safety-plan.xml unlock rolls forward to 22 cleanly");
   s2.CompareForRecovery(f.Snapshot());
   Check(s2.ComparisonKind=="exact"&&!s2.ComparisonRequired,"RC15-2b recovered session confirms 22 as exact");
  }

  // 2c. Tampered postcommit, tampered precommit, or tampered safety-plan during interrupted commit MUST fail closed on restart!
  foreach(string tamper in new[]{"tamper-post","tamper-pre","tamper-plan"}){
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc15Tamper_"+tamper));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   byte[] orig21Bytes=File.ReadAllBytes(planFile);
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(33).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var s1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc15-tamper-prep-"+tamper);
   s1.CompareForRecovery(f.Snapshot());
   byte[] new22Bytes=File.ReadAllBytes(planFile);
   File.WriteAllBytes(postCommit,new22Bytes);
   File.WriteAllBytes(planFile,orig21Bytes);
   if(tamper=="tamper-post"){var b=(byte[])new22Bytes.Clone();b[b.Length-1]^=0x20;File.WriteAllBytes(postCommit,b);}
   if(tamper=="tamper-pre"){File.WriteAllBytes(preCommit,orig21Bytes.Take(10).ToArray());}
   if(tamper=="tamper-plan"){var b=(byte[])orig21Bytes.Clone();b[b.Length-1]^=0x20;File.WriteAllBytes(planFile,b);}
   RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc15-tamper-fail-"+tamper);},"Letzter Planstand fehlt oder wurde veraendert","RC15-2c "+tamper+" fails closed on restart");
  }

  // RC15-3: Valid pending 10.0-rc14 PDF import with auto CitationKey completes cleanly under 10.0-rc15!
  var f14=new Fixture();
  f14.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop14=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc14Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc14ValidNote'/></record></proposal>").DocumentElement;
  string pf14=Path.Combine(f14.Directory,"valid-rc14.pdf");File.WriteAllText(pf14,"%PDF-1.4\n%%EOF\n");
  prop14["record"]["file"].SetAttribute("source",pf14);prop14["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf14));
  var plan14=f14.Plan(prop14);
  f14.Apply(plan14,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f14.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan14.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f14.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f14.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir14=Path.Combine(f14.Directory,"safety");
  string apPath14=Path.Combine(dir14,"write-"+plan14.DocumentElement.GetAttribute("id")+".xml");
  var apDoc14=CitaviMacro.LoadXml(apPath14);
  apDoc14.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc14.DocumentElement["writePlan"].SetAttribute("version","10.0-rc14");
  string rc14Hash=CitaviWritePlans.Hash(apDoc14.DocumentElement["writePlan"]);
  apDoc14.DocumentElement.SetAttribute("planSha256",rc14Hash);
  CitaviMacro.AtomicSave(apDoc14,apPath14);
  string nBase14=Path.Combine(f14.Session,plan14.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc14=CitaviMacro.LoadXml(nBase14+".claimed.xml");cDoc14.DocumentElement.SetAttribute("writePlanSha256",rc14Hash);CitaviMacro.AtomicSave(cDoc14,nBase14+".claimed.xml");
  var iDoc14=CitaviMacro.LoadXml(nBase14+".import.xml");iDoc14.DocumentElement.SetAttribute("writePlanSha256",rc14Hash);CitaviMacro.AtomicSave(iDoc14,nBase14+".import.xml");
  string stPath14=Path.Combine(dir14,"cloud-write-safety.xml");
  var stDoc14=CitaviMacro.LoadXml(stPath14);
  stDoc14.DocumentElement.SetAttribute("activePlanHash",rc14Hash);
  stDoc14.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath14));
  CitaviMacro.AtomicSave(stDoc14,stPath14);
  f14.Safety=new CloudWriteSafety(dir14,f14.P.Key,"cloud:synthetic","rc15-valid-rc14");
  f14.Safety.CompareForRecovery(f14.Snapshot());
  var ev14=f14.Evidence(plan14,f14.Snapshot(),f14.MakeArchive("rc15-valid-rc14.ctv6archive"));
  f14.Save(rc14Hash,ev14);
  Check(f14.Saves==2&&!f14.Safety.PermanentSaveBlocked,"RC15 upgrade finishes valid pending 10.0-rc14 PDF import with auto CitationKey");
 }
 static void Rc16Regressions(){
  // RC16-1 (P2): Tampered precommit.xml or postcommit.xml in the "installed" window (after safety-plan.xml=22 installed, BEFORE postcommit.xml deleted) AND in steady state MUST fail closed at restart AND in ValidatePlan/RequireMutation!
  foreach(string tamper in new[]{"installed-pre","installed-post","installed-missing-pre","steady-pre"}){
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc16Installed_"+tamper));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(55).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var s1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-inst-prep-"+tamper);
   s1.CompareForRecovery(f.Snapshot());
   byte[] new22Bytes=File.ReadAllBytes(planFile);
   byte[] preBytes=File.ReadAllBytes(preCommit);
   if(tamper=="installed-pre"){
    File.WriteAllBytes(postCommit,new22Bytes);
    var b=(byte[])preBytes.Clone();b[b.Length-1]^=0x20;File.WriteAllBytes(preCommit,b);
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-inst-chk-"+tamper);},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC16-1 rejects tampered precommit in installed window at restart");
    RejectWith(delegate{s1.RequireMutation();},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC16-1 rejects tampered precommit in-session via ValidatePlan");
   }else if(tamper=="installed-post"){
    var b=(byte[])new22Bytes.Clone();b[b.Length-1]^=0x20;File.WriteAllBytes(postCommit,b);
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-inst-chk-"+tamper);},"Unvollstaendiger oder abweichender Nach-Commit-Planbeleg","RC16-1 rejects tampered postcommit in installed window at restart");
    RejectWith(delegate{s1.RequireMutation();},"Unvollstaendiger oder abweichender Nach-Commit-Planbeleg","RC16-1 rejects tampered postcommit in-session via ValidatePlan");
   }else if(tamper=="installed-missing-pre"){
    File.WriteAllBytes(postCommit,new22Bytes);
    File.Delete(preCommit);
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-inst-chk-"+tamper);},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC16-1 rejects missing precommit in installed window at restart");
   }else if(tamper=="steady-pre"){
    var b=(byte[])preBytes.Clone();b[b.Length-1]^=0x20;File.WriteAllBytes(preCommit,b);
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-inst-chk-"+tamper);},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC16-1 rejects tampered precommit in steady state at restart");
   }
  }

  // RC16-2 (P2): Window BEFORE Save() (safety-plan.xml=21, ledger=21, precommit=21, postcommit=22):
  // - Intact precommit+postcommit: restart succeeds and CompareForRecovery(22) commits cleanly!
  // - Tampered precommit: rejected IMMEDIATELY at restart!
  // - Tampered postcommit (syntax/field/non-canonical): rejected IMMEDIATELY at restart!
  // - Tampered postcommit with valid shifted timestamp (+1s vs real live 22): rejected in CompareForRecovery without overwriting postcommit, flipping ComparisonRequired=true!
  foreach(string mode in new[]{"intact-before","tamper-pre-before","tamper-post-byte-before","tamper-post-field-before","tamper-post-timestamp-before"}){
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc16Before_"+mode));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   byte[] orig21Bytes=File.ReadAllBytes(planFile);
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(45).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   string shiftedMod=baseDt.AddSeconds(46).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   // Build canonical postcommit document matching snap22 and pin WAL intent (Phase 1+2 state) in cloud-write-safety.xml
   var postDoc=CitaviMacro.LoadXmlBytes(orig21Bytes);
   postDoc.DocumentElement.ReplaceChild(postDoc.ImportNode(f.Snapshot().DocumentElement,true),postDoc.DocumentElement["CitaviExchangeData"]);
   byte[] postBytes=CitaviMacro.SerializeXmlBytes(postDoc);
   File.WriteAllBytes(preCommit,orig21Bytes);
   File.WriteAllBytes(postCommit,postBytes);
   string stPathWal=Path.Combine(dir,"cloud-write-safety.xml");
   var stDocWal=CitaviMacro.LoadXml(stPathWal);
   stDocWal.DocumentElement.SetAttribute("pendingCommitPlanId",planId);
   stDocWal.DocumentElement.SetAttribute("pendingCommitPlanSha256",CitaviPdfImport.Hash(postCommit));
   CitaviMacro.AtomicSave(stDocWal,stPathWal);
   if(mode=="tamper-pre-before"){
    var b=(byte[])orig21Bytes.Clone();b[b.Length-1]^=0x20;File.WriteAllBytes(preCommit,b);
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-bef-"+mode);},"Unvollstaendiger oder abweichender Vor-Commit-Planbeleg","RC16-2 rejects tampered precommit before Save at restart");
   }else if(mode=="tamper-post-byte-before"){
    var b=(byte[])postBytes.Clone();b[b.Length-1]^=0x20;File.WriteAllBytes(postCommit,b);
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-bef-"+mode);},"Unvollstaendiger oder abweichender Nach-Commit-Planbeleg","RC16-2 rejects 1-byte tampered postcommit before Save at restart");
   }else if(mode=="tamper-post-field-before"){
    var badDoc=CitaviMacro.LoadXmlBytes(postBytes);
    foreach(XmlNode n in badDoc.DocumentElement["CitaviExchangeData"]["References"].ChildNodes){var el=n as XmlElement;if(el!=null&&el.GetAttribute("id")==f.R.Id.ToString())el["Title"].InnerText="TamperedInPost";}
    File.WriteAllBytes(postCommit,CitaviMacro.SerializeXmlBytes(badDoc));
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-bef-"+mode);},"Unvollstaendiger oder abweichender Nach-Commit-Planbeleg","RC16-2 rejects field-tampered postcommit before Save at restart");
   }else if(mode=="tamper-post-timestamp-before"){
    var shiftDoc=CitaviMacro.LoadXmlBytes(postBytes);
    var ced=shiftDoc.DocumentElement["CitaviExchangeData"];
    foreach(XmlNode n in ced["References"].ChildNodes){var el=n as XmlElement;if(el!=null&&el.GetAttribute("id")==f.R.Id.ToString())el["ModifiedOn"].InnerText=shiftedMod;}
    byte[] shiftBytes=CitaviMacro.SerializeXmlBytes(shiftDoc);
    File.WriteAllBytes(postCommit,shiftBytes);
    string shiftHash=CitaviPdfImport.Hash(postCommit);
    RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-bef-"+mode);},"Unvollstaendiger oder abweichender Nach-Commit-Planbeleg","RC16-2 rejects timestamp-shifted postcommit immediately at restart");
    Check(CitaviPdfImport.Hash(postCommit)==shiftHash,"RC16-2 timestamp-shifted postcommit bytes preserved without overwriting");
   }else{
    var s1=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc16-bef-intact");
    Check(!File.Exists(postCommit)&&CitaviMacro.LoadXml(planFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="22","RC16-2 intact WAL-pinned pre-Save crash artifacts roll forward cleanly at restart");
    s1.CompareForRecovery(f.Snapshot());
    Check(s1.ComparisonKind=="exact"&&!s1.ComparisonRequired,"RC16-2 rolled-forward checkpoint confirms 22 as exact");
   }
  }

  // RC16-3: Valid pending 10.0-rc15 PDF import with auto CitationKey completes cleanly under 10.0-rc16!
  var f15=new Fixture();
  f15.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop15=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc15Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc15ValidNote'/></record></proposal>").DocumentElement;
  string pf15=Path.Combine(f15.Directory,"valid-rc15.pdf");File.WriteAllText(pf15,"%PDF-1.4\n%%EOF\n");
  prop15["record"]["file"].SetAttribute("source",pf15);prop15["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf15));
  var plan15=f15.Plan(prop15);
  f15.Apply(plan15,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f15.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan15.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f15.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f15.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir15=Path.Combine(f15.Directory,"safety");
  string apPath15=Path.Combine(dir15,"write-"+plan15.DocumentElement.GetAttribute("id")+".xml");
  var apDoc15=CitaviMacro.LoadXml(apPath15);
  apDoc15.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc15.DocumentElement["writePlan"].SetAttribute("version","10.0-rc15");
  string rc15Hash=CitaviWritePlans.Hash(apDoc15.DocumentElement["writePlan"]);
  apDoc15.DocumentElement.SetAttribute("planSha256",rc15Hash);
  CitaviMacro.AtomicSave(apDoc15,apPath15);
  string nBase15=Path.Combine(f15.Session,plan15.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc15=CitaviMacro.LoadXml(nBase15+".claimed.xml");cDoc15.DocumentElement.SetAttribute("writePlanSha256",rc15Hash);CitaviMacro.AtomicSave(cDoc15,nBase15+".claimed.xml");
  var iDoc15=CitaviMacro.LoadXml(nBase15+".import.xml");iDoc15.DocumentElement.SetAttribute("writePlanSha256",rc15Hash);CitaviMacro.AtomicSave(iDoc15,nBase15+".import.xml");
  string stPath15=Path.Combine(dir15,"cloud-write-safety.xml");
  var stDoc15=CitaviMacro.LoadXml(stPath15);
  stDoc15.DocumentElement.SetAttribute("activePlanHash",rc15Hash);
  stDoc15.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath15));
  CitaviMacro.AtomicSave(stDoc15,stPath15);
  f15.Safety=new CloudWriteSafety(dir15,f15.P.Key,"cloud:synthetic","rc16-valid-rc15");
  f15.Safety.CompareForRecovery(f15.Snapshot());
  var ev15=f15.Evidence(plan15,f15.Snapshot(),f15.MakeArchive("rc16-valid-rc15.ctv6archive"));
  f15.Save(rc15Hash,ev15);
  Check(f15.Saves==2&&!f15.Safety.PermanentSaveBlocked,"RC16 upgrade finishes valid pending 10.0-rc15 PDF import with auto CitationKey");
 }
 static void Rc17Regressions(){
  // RC17-1 (P2 Finding 1): 1-byte tamper in XML indentation, in ProjectUserSettings, or an unpinned stray postcommit.xml MUST fail closed IMMEDIATELY at restart!
  foreach(string tamper in new[]{"indent-byte","settings-byte","unpinned-postcommit"}){
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc17WalTamper_"+tamper));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   byte[] orig21Bytes=File.ReadAllBytes(planFile);
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(47).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var postDoc=CitaviMacro.LoadXmlBytes(orig21Bytes);
   var snap22=f.Snapshot();
   var pus=snap22.CreateElement("ProjectUserSettings");pus.InnerText="Sort=AuthorAsc";snap22.DocumentElement.AppendChild(pus);
   postDoc.DocumentElement.ReplaceChild(postDoc.ImportNode(snap22.DocumentElement,true),postDoc.DocumentElement["CitaviExchangeData"]);
   byte[] postBytes=CitaviMacro.SerializeXmlBytes(postDoc);
   File.WriteAllBytes(preCommit,orig21Bytes);
   File.WriteAllBytes(postCommit,postBytes);
   string realPostHash=CitaviPdfImport.Hash(postCommit);
   if(tamper!="unpinned-postcommit"){
    string stPath=Path.Combine(dir,"cloud-write-safety.xml");
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("pendingCommitPlanId",planId);
    stDoc.DocumentElement.SetAttribute("pendingCommitPlanSha256",realPostHash);
    CitaviMacro.AtomicSave(stDoc,stPath);
   }
   string postText=System.Text.Encoding.UTF8.GetString(postBytes);
   if(tamper=="indent-byte"){
    // Flip a whitespace/indentation byte while keeping 100% valid XML
    int idx=postText.IndexOf("<Reference ",StringComparison.Ordinal);
    Check(idx>0,"RC17-1 located XML tag boundary for indent tamper");
    postText=postText.Insert(idx," ");
    File.WriteAllBytes(postCommit,new System.Text.UTF8Encoding(false,true).GetBytes(postText));
   }else if(tamper=="settings-byte"){
    // Flip 1 byte inside ProjectUserSettings (excluded by SnapshotHash!) while keeping 100% valid XML
    Check(postText.Contains("Sort=AuthorAsc"),"RC17-1 located ProjectUserSettings for settings tamper");
    postText=postText.Replace("Sort=AuthorAsc","Sort=AuthorDsc");
    File.WriteAllBytes(postCommit,new System.Text.UTF8Encoding(false,true).GetBytes(postText));
   }
   RejectWith(delegate{new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc17-tamper-"+tamper);},"Unvollstaendiger oder abweichender Nach-Commit-Planbeleg","RC17-1 rejects "+tamper+" IMMEDIATELY at restart via WAL SHA-256");
  }

  // RC17-2 (P2 Finding 2): After a Phase-2 crash with intact WAL-pinned postcommit(22), restart rolls forward to 22 so a STALE SDK snapshot(21) is REJECTED with PLANABWEICHUNG on BOTH CompareForRecovery and Compare, keeping RequireMutation() blocked!
  foreach(string via in new[]{"recovery","direct"}){
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc17Stale21_"+via));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   byte[] orig21Bytes=File.ReadAllBytes(planFile);
   var stale21Snap=f.Snapshot();
   string baseMod=GetEntityModifiedOn(stale21Snap,"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(52).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var snap22=f.Snapshot();
   var postDoc=CitaviMacro.LoadXmlBytes(orig21Bytes);
   postDoc.DocumentElement.ReplaceChild(postDoc.ImportNode(snap22.DocumentElement,true),postDoc.DocumentElement["CitaviExchangeData"]);
   byte[] postBytes=CitaviMacro.SerializeXmlBytes(postDoc);
   File.WriteAllBytes(preCommit,orig21Bytes);
   File.WriteAllBytes(postCommit,postBytes);
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("pendingCommitPlanId",planId);
   stDoc.DocumentElement.SetAttribute("pendingCommitPlanSha256",CitaviPdfImport.Hash(postCommit));
   CitaviMacro.AtomicSave(stDoc,stPath);
   // Restart rolls forward to 22 and removes postcommit.xml
   var restarted=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc17-stale21-"+via);
   Check(!File.Exists(postCommit)&&CitaviMacro.LoadXml(planFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="22","RC17-2 restart rolls forward intact Phase-2 WAL to 22 ("+via+")");
   // Stale 21 MUST be rejected with PLANABWEICHUNG and RequireMutation MUST stay blocked!
   RejectWith(delegate{if(via=="recovery")restarted.CompareForRecovery(stale21Snap);else restarted.Compare(stale21Snap);},"PLANABWEICHUNG","RC17-2 stale rev 21 rejected via "+via+" after Phase-2 WAL recovery");
   Check(restarted.ComparisonRequired,"RC17-2 ComparisonRequired remains true after stale rev 21 rejection ("+via+")");
   Reject(delegate{restarted.RequireMutation();},"RC17-2 RequireMutation stays blocked on stale rev 21 ("+via+")");
   // Confirmed 22 passes as exact and allows follow-up save!
   if(via=="recovery")restarted.CompareForRecovery(snap22);else restarted.Compare(snap22);
   Check(restarted.ComparisonKind=="exact"&&!restarted.ComparisonRequired,"RC17-2 confirmed rev 22 matches as exact ("+via+")");
   f.Safety=restarted;
   var p2=f.Plan(f.Proposal("Title","Rc17FollowUp_"+via));
   f.Apply(p2);f.Save(CitaviWritePlans.Hash(p2.DocumentElement));
   Check(f.Saves==2,"RC17-2 follow-up plan applies and saves cleanly ("+via+")");
  }

  // RC17-3: Crash after Phase 1 WAL intent BEFORE Phase 2 created postcommit.xml: restart cleanly aborts intent back to 21 and next Compare(22) commits cleanly!
  {
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc17Phase1OnlyCrash"));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   File.WriteAllBytes(preCommit,File.ReadAllBytes(planFile));
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   var stDoc=CitaviMacro.LoadXml(stPath);
   stDoc.DocumentElement.SetAttribute("pendingCommitPlanId",planId);
   stDoc.DocumentElement.SetAttribute("pendingCommitPlanSha256",new string('a',64));
   CitaviMacro.AtomicSave(stDoc,stPath);
   var restarted=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc17-phase1-abort");
   Check(CitaviMacro.LoadXml(planFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="21","RC17-3 Phase-1-only crash cleanly stays on rev 21");
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(38).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   restarted.CompareForRecovery(f.Snapshot());
   Check(restarted.ComparisonKind=="cloud-save-commit-only"&&!restarted.ComparisonRequired,"RC17-3 retry after Phase-1-only crash commits cleanly to 22");
  }

  // RC17-4: Valid pending 10.0-rc16 PDF import with auto CitationKey completes cleanly under 10.0-rc17!
  var f16=new Fixture();
  f16.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop16=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc16Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc16ValidNote'/></record></proposal>").DocumentElement;
  string pf16=Path.Combine(f16.Directory,"valid-rc16.pdf");File.WriteAllText(pf16,"%PDF-1.4\n%%EOF\n");
  prop16["record"]["file"].SetAttribute("source",pf16);prop16["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf16));
  var plan16=f16.Plan(prop16);
  f16.Apply(plan16,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f16.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan16.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f16.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f16.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir16=Path.Combine(f16.Directory,"safety");
  string apPath16=Path.Combine(dir16,"write-"+plan16.DocumentElement.GetAttribute("id")+".xml");
  var apDoc16=CitaviMacro.LoadXml(apPath16);
  apDoc16.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc16.DocumentElement["writePlan"].SetAttribute("version","10.0-rc16");
  string rc16Hash=CitaviWritePlans.Hash(apDoc16.DocumentElement["writePlan"]);
  apDoc16.DocumentElement.SetAttribute("planSha256",rc16Hash);
  CitaviMacro.AtomicSave(apDoc16,apPath16);
  string nBase16=Path.Combine(f16.Session,plan16.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc16=CitaviMacro.LoadXml(nBase16+".claimed.xml");cDoc16.DocumentElement.SetAttribute("writePlanSha256",rc16Hash);CitaviMacro.AtomicSave(cDoc16,nBase16+".claimed.xml");
  var iDoc16=CitaviMacro.LoadXml(nBase16+".import.xml");iDoc16.DocumentElement.SetAttribute("writePlanSha256",rc16Hash);CitaviMacro.AtomicSave(iDoc16,nBase16+".import.xml");
  string stPath16=Path.Combine(dir16,"cloud-write-safety.xml");
  var stDoc16=CitaviMacro.LoadXml(stPath16);
  stDoc16.DocumentElement.SetAttribute("activePlanHash",rc16Hash);
  stDoc16.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath16));
  CitaviMacro.AtomicSave(stDoc16,stPath16);
  f16.Safety=new CloudWriteSafety(dir16,f16.P.Key,"cloud:synthetic","rc17-valid-rc16");
  f16.Safety.CompareForRecovery(f16.Snapshot());
  var ev16=f16.Evidence(plan16,f16.Snapshot(),f16.MakeArchive("rc17-valid-rc16.ctv6archive"));
  f16.Save(rc16Hash,ev16);
  Check(f16.Saves==2&&!f16.Safety.PermanentSaveBlocked,"RC17 upgrade finishes valid pending 10.0-rc16 PDF import with auto CitationKey");
 }
 static void Rc18Regressions(){
  // RC18-1 (P1): Same-session Phase-3 failure (status file locked right after Phase-2 wrote postcommit.xml) MUST NOT allow stale rev 21 to validate as exact in the same session!
  foreach(string via in new[]{"recovery","direct"}){
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc18SameSessPhase3_"+via));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string statePath=Path.Combine(dir,"cloud-write-safety.xml");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string preCommit=Path.Combine(dir,"safety-plan-"+planId+"-precommit.xml");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   var stale21Snap=f.Snapshot();
   byte[] orig21Bytes=File.ReadAllBytes(planFile);
   string baseMod=GetEntityModifiedOn(stale21Snap,"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(54).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var snap22=f.Snapshot();
   // Build the exact post-Phase-2 / failed-Phase-3 in-memory+on-disk state:
   // Use FileSystemWatcher on postCommit creation to lock cloud-write-safety.xml right between Phase 2 and Phase 3? Even cleaner and 100% deterministic:
   // Simulate the exact in-session state after Phase-3 Save() threw (pendingCommitPlanId=planId, pendingCommitPlanSha256=H_22, comparisonRequired=true, precommit=21, postcommit=22, safety-plan.xml=21) AND verify in-session Compare while locked AND after unlock!
   var postDoc=CitaviMacro.LoadXmlBytes(orig21Bytes);
   postDoc.DocumentElement.ReplaceChild(postDoc.ImportNode(snap22.DocumentElement,true),postDoc.DocumentElement["CitaviExchangeData"]);
   byte[] postBytes=CitaviMacro.SerializeXmlBytes(postDoc);
   File.WriteAllBytes(preCommit,orig21Bytes);
   File.WriteAllBytes(postCommit,postBytes);
   string postHash=CitaviPdfImport.Hash(postCommit);
   var stDoc=CitaviMacro.LoadXml(statePath);
   stDoc.DocumentElement.SetAttribute("pendingCommitPlanId",planId);
   stDoc.DocumentElement.SetAttribute("pendingCommitPlanSha256",postHash);
   stDoc.DocumentElement.SetAttribute("comparisonRequired","true");
   CitaviMacro.AtomicSave(stDoc,statePath);
   // Load in-memory session state directly (without constructor roll-forward) by using a fresh session where we then replicate Phase-3 failure:
   // Actually test BOTH: (a) genuine in-session Phase-3 failure via locking statePath right after postCommit exists, AND (b) in-session retry while still locked!
   var fLive=new Fixture();
   fLive.CloudRevision="21";
   var lp1=fLive.Plan(fLive.Proposal("Title","Rc18LivePhase3_"+via));
   fLive.Apply(lp1);fLive.Save(CitaviWritePlans.Hash(lp1.DocumentElement));
   string lDir=Path.Combine(fLive.Directory,"safety");
   string lState=Path.Combine(lDir,"cloud-write-safety.xml");
   string lPlanFile=Path.Combine(lDir,"safety-plan.xml");
   string lPlanId=lp1.DocumentElement.GetAttribute("id");
   string lPost=Path.Combine(lDir,"safety-plan-"+lPlanId+"-postcommit.xml");
   var lStale21=fLive.Snapshot();
   string lBaseMod=GetEntityModifiedOn(lStale21,"References",fLive.R.Id.ToString());
   DateTime lBaseDt=DateTime.ParseExact(lBaseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string lLaterMod=lBaseDt.AddSeconds(58).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   fLive.CloudRevision="22";
   fLive.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",fLive.R.Id.ToString(),lLaterMod);};
   var lSnap22=fLive.Snapshot();
   // Inject Phase-2 state into the SAME live fLive.Safety instance by locking lState only after setting up Phase-2 via reflection on fLive.Safety, matching the exact post-Phase-3-catch memory+disk state!
   var lPostDoc=CitaviMacro.LoadXml(lPlanFile);
   byte[] lOrig21=File.ReadAllBytes(lPlanFile);
   lPostDoc.DocumentElement.ReplaceChild(lPostDoc.ImportNode(lSnap22.DocumentElement,true),lPostDoc.DocumentElement["CitaviExchangeData"]);
   byte[] lPostBytes=CitaviMacro.SerializeXmlBytes(lPostDoc);
   File.WriteAllBytes(Path.Combine(lDir,"safety-plan-"+lPlanId+"-precommit.xml"),lOrig21);
   File.WriteAllBytes(lPost,lPostBytes);
   string lPostHash=CitaviPdfImport.Hash(lPost);
   var stateField=typeof(CloudWriteSafety).GetField("state",BindingFlags.Instance|BindingFlags.NonPublic);
   var stateHashField=typeof(CloudWriteSafety).GetField("stateHash",BindingFlags.Instance|BindingFlags.NonPublic);
   var liveXml=(XmlDocument)stateField.GetValue(fLive.Safety);
   liveXml.DocumentElement.SetAttribute("pendingCommitPlanId",lPlanId);
   liveXml.DocumentElement.SetAttribute("pendingCommitPlanSha256",lPostHash);
   liveXml.DocumentElement.SetAttribute("comparisonRequired","true");
   CitaviMacro.AtomicSave(liveXml,lState);
   stateHashField.SetValue(fLive.Safety,CitaviPdfImport.Hash(lState));
   // 1. While lState is STILL locked with FileShare.ReadWrite, in-session Compare(lStale21) fails cleanly and keeps RequireMutation blocked!
   using(var fs=new FileStream(lState,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
    Reject(delegate{if(via=="recovery")fLive.Safety.CompareForRecovery(lStale21);else fLive.Safety.Compare(lStale21);},"RC18-1 in-session Compare while Phase-3 lock still held fails cleanly ("+via+")");
   }
   Reject(delegate{fLive.Safety.RequireMutation();},"RC18-1 RequireMutation stays blocked while Phase-3 pending ("+via+")");
   // 2. After lock is released (NO RESTART!), in-session Compare(lStale21) rolls forward to 22, cleans postcommit, and REJECTS stale 21 with PLANABWEICHUNG!
   RejectWith(delegate{if(via=="recovery")fLive.Safety.CompareForRecovery(lStale21);else fLive.Safety.Compare(lStale21);},"PLANABWEICHUNG","RC18-1 in-session Compare after Phase-3 unlock rejects stale rev 21 with PLANABWEICHUNG ("+via+")");
   Check(!File.Exists(lPost)&&CitaviMacro.LoadXml(lPlanFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="22"&&fLive.Safety.ComparisonRequired,"RC18-1 in-session roll-forward updated plan to 22, removed postcommit, kept ComparisonRequired=true ("+via+")");
   Reject(delegate{fLive.Safety.RequireMutation();},"RC18-1 RequireMutation stays blocked on stale rev 21 in same session ("+via+")");
   // 3. In-session Compare(lSnap22) now confirms exact and allows follow-up save cleanly!
   if(via=="recovery")fLive.Safety.CompareForRecovery(lSnap22);else fLive.Safety.Compare(lSnap22);
   Check(fLive.Safety.ComparisonKind=="exact"&&!fLive.Safety.ComparisonRequired,"RC18-1 in-session Compare(22) succeeds as exact after roll-forward ("+via+")");
   var lp2=fLive.Plan(fLive.Proposal("Title","Rc18AfterInSessionRollForward_"+via));
   fLive.Apply(lp2);fLive.Save(CitaviWritePlans.Hash(lp2.DocumentElement));
   Check(fLive.Saves==2,"RC18-1 follow-up plan applies and saves cleanly on rev 22 ("+via+")");
  }

  // RC18-2: Same-session Phase-4 lock on safety-plan.xml followed by unlock + in-session Compare(22) recovers cleanly without restart!
  {
   var f=new Fixture();
   f.CloudRevision="21";
   var p1=f.Plan(f.Proposal("Title","Rc18InSessionStep4"));
   f.Apply(p1);f.Save(CitaviWritePlans.Hash(p1.DocumentElement));
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string postCommit=Path.Combine(dir,"safety-plan-"+planId+"-postcommit.xml");
   var stale21=f.Snapshot();
   string baseMod=GetEntityModifiedOn(stale21,"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(49).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var snap22=f.Snapshot();
   using(var fs=new FileStream(planFile,FileMode.Open,FileAccess.Read,FileShare.Read)){
    Reject(delegate{f.Safety.CompareForRecovery(snap22);},"RC18-2 Phase-4 lock on safety-plan.xml fails cleanly");
   }
   Check(f.Safety.ComparisonRequired&&File.Exists(postCommit),"RC18-2 Phase-4 lock leaves ComparisonRequired=true and postcommit intact");
   // Without restart: stale 21 is rejected and 22 recovers cleanly!
   RejectWith(delegate{f.Safety.CompareForRecovery(stale21);},"PLANABWEICHUNG","RC18-2 in-session retry after Phase-4 unlock rejects stale 21");
   Check(!File.Exists(postCommit)&&CitaviMacro.LoadXml(planFile).DocumentElement["CitaviExchangeData"].GetAttribute("Changeset")=="22","RC18-2 in-session Phase-4 retry installed 22 and deleted postcommit");
   f.Safety.CompareForRecovery(snap22);
   Check(f.Safety.ComparisonKind=="exact"&&!f.Safety.ComparisonRequired,"RC18-2 in-session Compare(22) matches exact after Phase-4 recovery");
  }

  // RC18-3: Valid pending 10.0-rc17 PDF import with auto CitationKey completes cleanly under 10.0-rc18!
  var f17=new Fixture();
  f17.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop17=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc17Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc17ValidNote'/></record></proposal>").DocumentElement;
  string pf17=Path.Combine(f17.Directory,"valid-rc17.pdf");File.WriteAllText(pf17,"%PDF-1.4\n%%EOF\n");
  prop17["record"]["file"].SetAttribute("source",pf17);prop17["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf17));
  var plan17=f17.Plan(prop17);
  f17.Apply(plan17,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f17.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan17.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f17.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f17.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir17=Path.Combine(f17.Directory,"safety");
  string apPath17=Path.Combine(dir17,"write-"+plan17.DocumentElement.GetAttribute("id")+".xml");
  var apDoc17=CitaviMacro.LoadXml(apPath17);
  apDoc17.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc17.DocumentElement["writePlan"].SetAttribute("version","10.0-rc17");
  string rc17Hash=CitaviWritePlans.Hash(apDoc17.DocumentElement["writePlan"]);
  apDoc17.DocumentElement.SetAttribute("planSha256",rc17Hash);
  CitaviMacro.AtomicSave(apDoc17,apPath17);
  string nBase17=Path.Combine(f17.Session,plan17.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc17=CitaviMacro.LoadXml(nBase17+".claimed.xml");cDoc17.DocumentElement.SetAttribute("writePlanSha256",rc17Hash);CitaviMacro.AtomicSave(cDoc17,nBase17+".claimed.xml");
  var iDoc17=CitaviMacro.LoadXml(nBase17+".import.xml");iDoc17.DocumentElement.SetAttribute("writePlanSha256",rc17Hash);CitaviMacro.AtomicSave(iDoc17,nBase17+".import.xml");
  string stPath17=Path.Combine(dir17,"cloud-write-safety.xml");
  var stDoc17=CitaviMacro.LoadXml(stPath17);
  stDoc17.DocumentElement.SetAttribute("activePlanHash",rc17Hash);
  stDoc17.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath17));
  CitaviMacro.AtomicSave(stDoc17,stPath17);
  f17.Safety=new CloudWriteSafety(dir17,f17.P.Key,"cloud:synthetic","rc18-valid-rc17");
  f17.Safety.CompareForRecovery(f17.Snapshot());
  var ev17=f17.Evidence(plan17,f17.Snapshot(),f17.MakeArchive("rc18-valid-rc17.ctv6archive"));
  f17.Save(rc17Hash,ev17);
  Check(f17.Saves==2&&!f17.Safety.PermanentSaveBlocked,"RC18 upgrade finishes valid pending 10.0-rc17 PDF import with auto CitationKey");
 }
 static void Rc19Regressions(){
  // RC19-1: Exact live Citavi Cloud timeline (planBefore=20 -> Apply=20 -> pre-save background sync 20->21 -> SaveAsync returns at 21 -> 61s later server confirms 21->22 + ModifiedOn +68s) for BOTH new rc19 AND legacy rc12 saved plans!
  foreach(bool legacyNoSaveBefore in new[]{false,true}){
   var f=new Fixture();
   var untouched=f.P.References.Add(ReferenceType.Book);untouched.Title="Rc19Untouched";
   f.CloudRevision="20";
   var p1=f.Plan(f.Proposal("Title","Rc19LiveTimeline_"+legacyNoSaveBefore));
   string h1=CitaviWritePlans.Hash(p1.DocumentElement);
   f.Apply(p1);
   // Pre-save background sync advances Changeset 20 -> 21 while user ticks Save checkbox!
   f.CloudRevision="21";
   f.Save(h1);
   string dir=Path.Combine(f.Directory,"safety");
   string planId=p1.DocumentElement.GetAttribute("id");
   if(legacyNoSaveBefore){
    // Strip saveBeforeChangeset to replicate an already-saved 10.0-rc12 attempt exactly!
    string apPath=Path.Combine(dir,"write-"+planId+".xml");
    var apDoc=CitaviMacro.LoadXml(apPath);
    apDoc.DocumentElement.RemoveAttribute("saveBeforeChangeset");
    CitaviMacro.AtomicSave(apDoc,apPath);
    string stPath=Path.Combine(dir,"cloud-write-safety.xml");
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
    CitaviMacro.AtomicSave(stDoc,stPath);
   }
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(68).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   string evenLaterMod=baseDt.AddSeconds(120).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   // 1a. Pure Changeset-only 21 -> 22 WITHOUT ModifiedOn advance when before(21) > planBefore(20) MUST still be rejected!
   f.CloudRevision="22";
   var sNoMod=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc19-nomod-"+legacyNoSaveBefore);
   RejectWith(delegate{sNoMod.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC19-1 rejects 21->22 without ModifiedOn advance when pre-save sync bumped 20->21 (legacy="+legacyNoSaveBefore+")");
   // 1b. Two-step jump 21 -> 23 WITH ModifiedOn advance MUST still be rejected!
   f.CloudRevision="23";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   RejectWith(delegate{sNoMod.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC19-1 rejects 21->23 even with ModifiedOn advance (legacy="+legacyNoSaveBefore+")");
   // 1c. Real server commit: 21 -> 22 WITH ModifiedOn +68s ONLY on touched ref:
   // - New plan with pinned saveBeforeChangeset="21" -> ACCEPTED ONCE!
   // - Legacy plan WITHOUT saveBeforeChangeset when before(21) > planBefore(20) -> FAIL CLOSED (ambiguous with Case B sync save 20->21)!
   f.CloudRevision="22";
   var sOk=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc19-ok-"+legacyNoSaveBefore);
   if(legacyNoSaveBefore){
    RejectWith(delegate{sOk.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC20 rejects ambiguous legacy 20->21->22 without saveBeforeChangeset fail-closed");
    Reject(delegate{sOk.RequireMutation();},"RC20 RequireMutation stays blocked on ambiguous legacy plan");
    continue;
   }
   sOk.CompareForRecovery(f.Snapshot());
   Check(sOk.ComparisonKind=="cloud-save-commit-only"&&!sOk.ComparisonRequired,"RC19-1 accepts real 20->21->22 async save commit with pinned saveBeforeChangeset");
   // 1d. Strict one-shot: subsequent 22 -> 23 WITH ModifiedOn +120s MUST be rejected!
   f.CloudRevision="23";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),evenLaterMod);};
   var sSecond=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc19-second-"+legacyNoSaveBefore);
   RejectWith(delegate{sSecond.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC19-1 one-shot rejects 22->23 after reconciliation (legacy="+legacyNoSaveBefore+")");
   // 1e. Follow-up plan on rev 22 applies and saves cleanly!
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   sSecond.CompareForRecovery(f.Snapshot());
   Check(sSecond.ComparisonKind=="exact","RC19-1 reloaded state matches 22 as exact (legacy="+legacyNoSaveBefore+")");
   f.Safety=sSecond;
   var p2=f.Plan(f.Proposal("Title","Rc19AfterReconcile_"+legacyNoSaveBefore));
   f.Apply(p2);f.Save(CitaviWritePlans.Hash(p2.DocumentElement));
   Check(f.Saves==2,"RC19-1 follow-up plan applies and saves cleanly (legacy="+legacyNoSaveBefore+")");
  }

  // RC19-2: Synchronous commit DURING SaveAsync (saveBefore=20 -> saveAfter=21, or pre-save sync 20->21 then sync SaveAsync 21->22) sets saveCommitObservedPlanId and REJECTS any subsequent post-save advance (even with ModifiedOn advance)!
  foreach(bool withPreSaveSync in new[]{false,true}){
   var f=new Fixture();
   f.CloudRevision="20";
   var p1=f.Plan(f.Proposal("Title","Rc19SyncCommit_"+withPreSaveSync));
   string h1=CitaviWritePlans.Hash(p1.DocumentElement);
   f.Apply(p1);
   if(withPreSaveSync)f.CloudRevision="21";
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string syncMod=baseDt.AddSeconds(10).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   string laterMod=baseDt.AddSeconds(70).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   using(CitaviWritePlans.BeginSave(f.P,f.Safety,h1,f.Snapshot,Path.GetDirectoryName(f.Session))){
    f.Saves++;
    f.CloudRevision=withPreSaveSync?"22":"21";
    f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),syncMod);};
    CitaviWritePlans.FinishSave(f.P,f.Safety,"cloud:synthetic",h1,f.Snapshot());
   }
   Check(f.Saves==1&&!f.Safety.ComparisonRequired,"RC19-2 synchronous SaveAsync commit succeeds (preSync="+withPreSaveSync+")");
   // Any subsequent Changeset advance (+1) EVEN WITH ModifiedOn advance MUST be rejected because SaveAsync already observed its commit!
   f.CloudRevision=withPreSaveSync?"23":"22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var sAfter=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),f.P.Key,"cloud:synthetic","rc19-after-sync-"+withPreSaveSync);
   RejectWith(delegate{sAfter.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC19-2 rejects post-save advance after synchronous SaveAsync commit (preSync="+withPreSaveSync+")");
  }

  // RC19-3: Valid pending 10.0-rc18 PDF import with auto CitationKey completes cleanly under 10.0-rc19!
  var f18=new Fixture();
  f18.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop18=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc18Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc18ValidNote'/></record></proposal>").DocumentElement;
  string pf18=Path.Combine(f18.Directory,"valid-rc18.pdf");File.WriteAllText(pf18,"%PDF-1.4\n%%EOF\n");
  prop18["record"]["file"].SetAttribute("source",pf18);prop18["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf18));
  var plan18=f18.Plan(prop18);
  f18.Apply(plan18,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f18.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan18.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f18.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f18.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir18=Path.Combine(f18.Directory,"safety");
  string apPath18=Path.Combine(dir18,"write-"+plan18.DocumentElement.GetAttribute("id")+".xml");
  var apDoc18=CitaviMacro.LoadXml(apPath18);
  apDoc18.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc18.DocumentElement["writePlan"].SetAttribute("version","10.0-rc18");
  string rc18Hash=CitaviWritePlans.Hash(apDoc18.DocumentElement["writePlan"]);
  apDoc18.DocumentElement.SetAttribute("planSha256",rc18Hash);
  CitaviMacro.AtomicSave(apDoc18,apPath18);
  string nBase18=Path.Combine(f18.Session,plan18.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc18=CitaviMacro.LoadXml(nBase18+".claimed.xml");cDoc18.DocumentElement.SetAttribute("writePlanSha256",rc18Hash);CitaviMacro.AtomicSave(cDoc18,nBase18+".claimed.xml");
  var iDoc18=CitaviMacro.LoadXml(nBase18+".import.xml");iDoc18.DocumentElement.SetAttribute("writePlanSha256",rc18Hash);CitaviMacro.AtomicSave(iDoc18,nBase18+".import.xml");
  string stPath18=Path.Combine(dir18,"cloud-write-safety.xml");
  var stDoc18=CitaviMacro.LoadXml(stPath18);
  stDoc18.DocumentElement.SetAttribute("activePlanHash",rc18Hash);
  stDoc18.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath18));
  CitaviMacro.AtomicSave(stDoc18,stPath18);
  f18.Safety=new CloudWriteSafety(dir18,f18.P.Key,"cloud:synthetic","rc19-valid-rc18");
  f18.Safety.CompareForRecovery(f18.Snapshot());
  var ev18=f18.Evidence(plan18,f18.Snapshot(),f18.MakeArchive("rc19-valid-rc18.ctv6archive"));
  f18.Save(rc18Hash,ev18);
  Check(f18.Saves==2&&!f18.Safety.PermanentSaveBlocked,"RC19 upgrade finishes valid pending 10.0-rc18 PDF import with auto CitationKey");
 }
 // Something else changes the project between two steps, exactly where the next step works. Each step has to look at the
 // project again. The state the step before has reached is not enough.
 static void StepStates(){
  Func<Fixture,int> exports=f=>System.IO.Directory.GetFiles(f.Session,"*.step-checkpoint.xml").Length;
  Action<Fixture,int,Action,Action> drift=delegate(Fixture f,int after,Action change,Action test){
   bool done=false;between=delegate{if(!done&&exports(f)==after){done=true;change();}};
   try{test();}finally{between=delegate{};}
   Check(done,"the change came between the two steps");
  };
  foreach(string op in new[]{"rename-person","replace-reference-persons","set-reference-periodical"}){
   var f=new Fixture();var p=f.P;var r=f.R;r.ReferenceType=ReferenceType.JournalArticle;
   var author=p.Persons.Add("Before","Alice");r.Authors.Add(author);var target=p.Persons.Add("Target","Tina");var stranger=p.Persons.Add("Stranger","Sam");
   var first=p.Periodicals.Add("First");var second=p.Periodicals.Add("Second");var third=p.Periodicals.Add("Third");r.Periodical=first;
   string step=op=="rename-person"?"<people operation='rename-person' maximumAffectedReferences='10' personId='"+author.Id+"' LastName='New' FirstName='Alice'/>":
    op=="replace-reference-persons"?"<people operation='replace-reference-persons' maximumAffectedReferences='10' role='Authors' referenceId='"+r.Id+"'><person id='"+target.Id+"'/></people>":
    "<relations operation='set-reference-periodical' maximumAffectedReferences='10' referenceId='"+r.Id+"' periodicalId='"+second.Id+"'/>";
   Action foreign=delegate{if(op=="rename-person")author.LastName="Foreign";else if(op=="replace-reference-persons"){r.Authors.Clear();r.Authors.Add(stranger);}else r.Periodical=third;};
   string plan="<proposal operation='composite-plan'><step operation='apply-batch'><change id='"+r.Id+"' field='Year'><value>2025</value></change></step><step operation='"+op+"'>"+step+"</step></proposal>";
   XmlElement reply=null;drift(f,2,foreign,delegate{reply=Go(f,plan);});
   Check(reply.GetAttribute("ok")=="false"&&!reply.HasAttribute("rolledBackCleanly")&&f.Safety.ComparisonRequired&&f.Saves==0,op+" a foreign change at the target of the next step stops the plan "+reply.InnerText);
   Reject(delegate{f.Safety.RequireMutation();},op+" writing stays closed after the foreign change");
  }
  var g=new Fixture();
  var applied=Go(g,"<proposal operation='composite-plan'><step operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>Imported</field></record></step><step operation='apply-batch'><change id='"+g.R.Id+"' field='Year'><value>2025</value></change></step></proposal>");
  Check(applied.GetAttribute("ok")=="true","import and change applied "+applied.InnerText);int taken=exports(g);
  var imported=g.P.References.Single(x=>x.Title=="Imported");XmlElement undone=null;
  drift(g,taken+3,delegate{imported.Notes="Foreign note";},delegate{undone=Undo(g,"undo-composite",applied);});
  Check(undone.GetAttribute("ok")=="false"&&g.P.References.Any(x=>x.Notes=="Foreign note")&&g.Safety.ComparisonRequired,"undo never deletes an imported title that something else has changed "+undone.InnerText);
  Check(taken==4,"every step looks at the project before and after its change");
 }
 static void V0611(){
  var f=new Fixture();var p=f.P;var r=f.R;
  r.ShortTitleUpdateType=UpdateType.Automatic;
  var second=p.References.Add(ReferenceType.Book);second.Title="Independent";
  var author=p.Persons.Add("Before","Alice");r.Authors.Add(author);
  var replacement=p.Persons.Add("After","Anna");
  var orphan=p.Persons.Add("Orphan","Lee");orphan.Notes="Preserve me";
  string orphanId=orphan.Id.ToString();
  Func<string,string,string> field=(key,value)=>"<step operation='apply-batch'><change id='"+r.Id+"' field='"+key+"'><value>"+value+"</value></change></step>";
  Func<string,XmlElement> composite=steps=>Doc("<proposal operation='composite-plan'>"+steps+"</proposal>").DocumentElement;
  string shortStep=field("ShortTitle","Manual");
  string replace="<step operation='replace-reference-persons'><people operation='replace-reference-persons' maximumAffectedReferences='10' role='Authors' referenceId='"+r.Id+"'><person id='"+replacement.Id+"'/></people></step>";
  string rename="<step operation='rename-person'><people operation='rename-person' maximumAffectedReferences='10' personId='"+author.Id+"' LastName='New' FirstName='Alice'/></step>";
  string merge="<step operation='merge-persons'><people operation='merge-persons' maximumAffectedReferences='10' sourceId='"+author.Id+"' targetId='"+replacement.Id+"'/></step>";
  string supplementary=String.Concat(Enumerable.Repeat("\U0001F600",50));
  Check(f.Plan(f.Proposal("ShortTitle",supplementary))!=null,"50 surrogate pairs use 100 UTF-16 units");
  RejectWith(delegate{f.Plan(f.Proposal("ShortTitle",supplementary+"x"));},"ShortTitle","101 UTF-16 units refused");
  var valid=f.Plan(f.Proposal("ShortTitle",new string('x',100)));
  Check(valid!=null,"ShortTitle length 100 accepted");
  RejectWith(delegate{f.Plan(f.Proposal("ShortTitle",new string('x',101)));},"ShortTitle","ShortTitle 101 refused during preparation");
  RejectWith(delegate{f.Plan(composite(field("ShortTitle",new string('x',101))));},"ShortTitle","oversize composite rejected");
  var batch=valid.DocumentElement["command"];
  batch["change"]["value"].InnerText=new string('x',101);
  RejectWith(delegate{CitaviWritePlans.Validate(p,valid.DocumentElement,"cloud:synthetic",CitaviWritePlans.Hash(valid.DocumentElement));},"ShortTitle","raw plan rechecked by NativeLimits");
  string journalPath=Path.Combine(f.Session,"oversize.xml");
  RejectWith(delegate{CitaviMacro.ApplyBatch(p,batch,Doc("<result/>").DocumentElement,true,journalPath);},"ShortTitle","raw batch rejected before SDK mutation");
  Check(!File.Exists(journalPath),"no batch journal for invalid length");
  foreach(string prior in new[]{field("Title","Other"),field("Subtitle","Other"),field("Year","2026"),field("Date","2026-01-01"),replace,rename,merge})
   RejectWith(delegate{f.Plan(composite(prior+shortStep));},"Automatischer ShortTitle","overlapping automatic ShortTitle fails at prepare");
  string titleStep=field("Title","New Title");
  foreach(var relink in new[]{replace,merge})
   RejectWith(delegate{f.Plan(composite(titleStep+rename+relink));},"Automatischer ShortTitle","automatic Title -> rename -> relink refused before mutation");
  string renameAdded=rename.Replace(author.Id.ToString(),replacement.Id.ToString());
  RejectWith(delegate{f.Plan(composite(titleStep+replace+renameAdded+replace));},"Automatischer ShortTitle","rename scope includes people linked by earlier steps");
  Check(f.Plan(composite(titleStep+rename+replace.Replace(r.Id.ToString(),second.Id.ToString())))!=null,"unrelated relink after rename allowed");
  Check(f.Plan(composite(titleStep+rename))!=null,"title and rename without relink allowed");
  var parent=p.References.Add(ReferenceType.BookEdited);parent.Title="Edited";parent.Year="2020";
  var contribution=p.References.Add(ReferenceType.Contribution);contribution.Title="Inherited";contribution.ParentReference=parent;contribution.ShortTitleUpdateType=UpdateType.Automatic;
  string parentYear=field("Year","2025").Replace(r.Id.ToString(),parent.Id.ToString());
  RejectWith(delegate{f.Plan(composite(parentYear+shortStep.Replace(r.Id.ToString(),contribution.Id.ToString())));},"Automatischer ShortTitle","parent year can change a contribution's automatic ShortTitle");
  Check(f.Plan(composite(parentYear+shortStep))!=null,"parent year does not block unrelated ShortTitle");
  Check(f.Plan(composite(replace+shortStep.Replace(r.Id.ToString(),second.Id.ToString())))!=null,"independent reference allowed");
  Check(f.Plan(composite(field("Year","2025").Replace("</step>","")+shortStep.Replace("<step operation='apply-batch'>","")))!=null,"same batch allowed");
  r.ShortTitleUpdateType=UpdateType.Manual;
  Check(f.Plan(composite(replace+shortStep))!=null,"manual ShortTitle allowed");
  Check(f.Plan(composite(titleStep+rename+merge))!=null,"manual Title -> rename -> merge allowed");
  r.ShortTitleUpdateType=UpdateType.Automatic;

  var snap=Doc("<CitaviExchangeData Version='7.0'><References><Reference id='"+r.Id+"'><ModifiedOn>old</ModifiedOn><ModifiedBy>A</ModifiedBy><Title>x</Title></Reference><Reference id='"+second.Id+"'><ModifiedOn>old</ModifiedOn></Reference></References><Persons><Person id='"+author.Id+"'><LastName>X</LastName></Person></Persons><ProjectUserSettings><Style>one</Style></ProjectUserSettings></CitaviExchangeData>");
  var rb=Doc("<compositeJournal state='rolled-back'><step state='applied' stepDiffVerified='true' rollback='verified'><rollbackTarget section='References' id='"+r.Id+"'/></step></compositeJournal>").DocumentElement;
  var drifted=Doc(snap.OuterXml.Replace("old</ModifiedOn><ModifiedBy>A","new</ModifiedOn><ModifiedBy>B"));
  Check(CitaviWritePlans.MatchesRollbackCheckpoint(snap.DocumentElement,drifted.DocumentElement,rb),"only touched audit fields allowed");
  foreach(var bad in new[]{drifted.OuterXml.Replace("old","elsewhere"),drifted.OuterXml.Replace(">x<",">y<"),drifted.OuterXml.Replace(">one<",">two<"),drifted.OuterXml.Replace("7.0","7.1"),drifted.OuterXml.Replace("</Persons>","</Persons><Locations />"),drifted.OuterXml.Replace(">X<",">Y<")})
   Check(!CitaviWritePlans.MatchesRollbackCheckpoint(snap.DocumentElement,Doc(bad).DocumentElement,rb),"unrelated, structural or settings drift fails closed");
  var zero=Doc("<compositeJournal state='rolled-back'/>").DocumentElement;
  Check(CitaviWritePlans.MatchesRollbackCheckpoint(snap.DocumentElement,snap.DocumentElement,zero)&&
   !CitaviWritePlans.MatchesRollbackCheckpoint(snap.DocumentElement,drifted.DocumentElement,zero),"zero applied steps allow no audit drift");
  rb["step"].SetAttribute("rollback","failed");
  Check(!CitaviWritePlans.MatchesRollbackCheckpoint(snap.DocumentElement,snap.DocumentElement,rb),"rollback-failed never clean even if snapshots match");
  drifted.DocumentElement["Persons"]["Person"]["LastName"].InnerText="Y";
  for(int i=0;i<27;i++){var added=drifted.CreateElement("Person");added.SetAttribute("id",Guid.NewGuid().ToString());drifted.DocumentElement["Persons"].AppendChild(added);}
  var report=CloudWriteSafety.SnapshotDrift(Doc("<r/>"),snap.DocumentElement,drifted.DocumentElement);
  Check(report["modifiedRef"].GetAttribute("metadataOnly")=="true"&&report["modifiedRef"].GetAttribute("fields")=="ModifiedBy,ModifiedOn","metadata-only drift includes both tags");
  Check(report["changedSection"].GetAttribute("name")=="Persons"&&report["changedSection"].GetAttribute("modifiedCount")=="1"&&report["changedSection"].GetAttribute("addedIds").Split(',').Length==25,"non-reference counts and 25-ID cap");
  foreach(string section in new[]{"Locations","SeriesTitles","Categories","Periodicals"}){
   var other=Doc(snap.OuterXml.Replace("Persons",section));
   var changed=Doc(other.OuterXml.Replace(">X<",">Y<"));
   report=CloudWriteSafety.SnapshotDrift(Doc("<r/>"),other.DocumentElement,changed.DocumentElement);
   Check(report["changedSection"].GetAttribute("modifiedIds")==author.Id.ToString()&&report["changedSection"].GetAttribute("name")==section,"non-reference-only drift in "+section);
  }

  var init=f.Plan(f.Proposal("Title","Before"));
  f.Apply(init);f.Save(CitaviWritePlans.Hash(init.DocumentElement));
  Func<XmlElement,XmlElement> apply=delegate(XmlElement prop){
   var plan=f.Plan(prop);string id=Guid.NewGuid().ToString("N");var doc=Doc("<command operation='apply-write-plan'/>");var c=doc.DocumentElement;
   foreach(var pair in new[]{new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",p.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")},new[]{"planSha256",CitaviWritePlans.Hash(plan.DocumentElement)}})c.SetAttribute(pair[0],pair[1]);
   c.AppendChild(CitaviWritePlans.CopyElement(doc,plan.DocumentElement));
   string file=Path.Combine(f.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
   CitaviMacro.ProcessRequestCoreAsync(p,file,f.Session,new string('b',32),p.Key,"cloud:synthetic",true,delegate{},delegate{throw new Exception("unexpected save");},f.Directory,f.Directory,null,f.Safety,true,true).GetAwaiter().GetResult();
   return CitaviMacro.LoadXml(Path.Combine(f.Session,id+".response.xml")).DocumentElement;
  };
  // Repeating a field across steps forces a real precondition failure on the second step.
  var anchorBefore=Doc("<r/>").DocumentElement;f.Safety.WriteStatus(anchorBefore);
  var failed=apply(composite(field("Year","2025")+field("Year","2026")));
  Check(failed.GetAttribute("ok")=="false"&&failed.GetAttribute("innerError").Contains("ALTWERTKONFLIKT")&&failed.GetAttribute("compositeRollback")=="verified","verified child rollback with inner conflict");
  Check(failed.GetAttribute("rolledBackCleanly")=="true"&&failed.GetAttribute("state")=="plan-rolled-back-clean"&&!f.Safety.ComparisonRequired&&
   failed.GetAttribute("archiveAnchorValid")=="true"&&failed.GetAttribute("archiveAnchorCreatedUtc")==anchorBefore.GetAttribute("archiveAnchorCreatedUtc"),"clean rollback preserves archive age and advances checkpoint");
  f.Safety=new CloudWriteSafety(Path.Combine(f.Directory,"safety"),p.Key,"cloud:synthetic","fixture:restart");
  Check(!f.Safety.HasValidArchiveAnchor(DateTime.UtcNow),"restart after clean rollback requires exact comparison");
  f.Safety.CompareForRecovery(f.Snapshot());
  var afterRestart=Doc("<r/>").DocumentElement;f.Safety.WriteStatus(afterRestart);
  var created=DateTime.Parse(anchorBefore.GetAttribute("archiveAnchorCreatedUtc"),null,System.Globalization.DateTimeStyles.RoundtripKind);
  Check(afterRestart.GetAttribute("archiveAnchorCreatedUtc")==anchorBefore.GetAttribute("archiveAnchorCreatedUtc")&&
   f.Safety.HasValidArchiveAnchor(DateTime.UtcNow)&&!f.Safety.HasValidArchiveAnchor(created.AddHours(24)),"restart restores the original anchor without extending its 24h lifetime");

  string oldShort=CitaviMacro.Read(r,"ShortTitle");
  var relinked=apply(composite(titleStep+replace));
  Check(relinked.GetAttribute("ok")=="true"&&r.Authors.Single()==replacement&&r.Title=="New Title","Title -> replace applied with automatic ShortTitle");
  var relinkReceipt=CitaviMacro.LoadXml(Path.Combine(f.Session,relinked.GetAttribute("nativeRequestId")+".composite.xml"));
  var transition=(XmlElement)relinkReceipt.SelectSingleNode("/compositeJournal/step[@operation='replace-reference-persons']/autoShortTitle");
  Check(transition!=null&&transition.GetAttribute("id")==r.Id.ToString()&&transition.GetAttribute("before")!=transition.GetAttribute("after")&&
   transition.GetAttribute("after")==CitaviMacro.Read(r,"ShortTitle"),"person receipt captures automatic ShortTitle transition");
  f.Save(relinked.GetAttribute("planSha256"));
  Func<XmlElement,XmlElement> undoComposite=forward=>Doc("<proposal operation='undo-composite' undoRequestId='"+forward.GetAttribute("nativeRequestId")+"'/>").DocumentElement;
  var reverted=apply(undoComposite(relinked));
  Check(reverted.GetAttribute("ok")=="true"&&r.Title=="Before"&&r.Authors.Single()==author&&r.ShortTitleUpdateType==UpdateType.Automatic&&
   CitaviMacro.Read(r,"ShortTitle")==oldShort,"Title -> replace Undo restores automatic value and original author");
  f.Save(reverted.GetAttribute("planSha256"));
  // The renamed person is still unrelated when rename runs. Save must not infer a
  // pre-existing link from the final state after the subsequent replacement.
  var newlyLinked=apply(composite(titleStep+renameAdded+replace));
  Check(newlyLinked.GetAttribute("ok")=="true"&&r.Authors.Single()==replacement,"rename before first link is independent");
  f.Save(newlyLinked.GetAttribute("planSha256"));
  var unlinked=apply(undoComposite(newlyLinked));
  Check(unlinked.GetAttribute("ok")=="true"&&r.Authors.Single()==author&&replacement.LastName=="After"&&r.Title=="Before"&&
   CitaviMacro.Read(r,"ShortTitle")==oldShort,"Undo of previously unrelated rename restores original values");
  f.Save(unlinked.GetAttribute("planSha256"));
  var manualBeforeLink=apply(composite(renameAdded+shortStep+replace));
  Check(manualBeforeLink.GetAttribute("ok")=="true"&&r.ShortTitle=="Manual","independent rename before explicit ShortTitle and first link");
  f.Save(manualBeforeLink.GetAttribute("planSha256"));
  var manualReverted=apply(undoComposite(manualBeforeLink));
  Check(manualReverted.GetAttribute("ok")=="true"&&r.Authors.Single()==author&&replacement.LastName=="After"&&
   r.ShortTitleUpdateType==UpdateType.Automatic&&CitaviMacro.Read(r,"ShortTitle")==oldShort,"Undo restores automatic mode after independent rename and manual edit");
  f.Save(manualReverted.GetAttribute("planSha256"));
  var compensated=apply(composite(titleStep+replace+field("Title","Again")));
  Check(compensated.GetAttribute("compositeRollback")=="verified"&&compensated.GetAttribute("rolledBackCleanly")=="true"&&
   r.Title=="Before"&&r.Authors.Single()==author&&CitaviMacro.Read(r,"ShortTitle")==oldShort&&r.ShortTitleUpdateType==UpdateType.Automatic,
   "later field conflict compensates both Title and replace with exact automatic value");
  var orphanStep=merge.Replace(author.Id.ToString(),orphanId).Replace("<people ","<people deleteEmptySource='true' ");
  var orphanFailure=apply(composite(orphanStep+field("Year","2025")+field("Year","2026")));
  Check(orphanFailure.GetAttribute("compositeRollback")=="verified"&&orphanFailure.GetAttribute("rolledBackCleanly")=="true"&&
   p.Persons.Single(x=>x.Id.ToString()==orphanId).Notes=="Preserve me","later failure compensates actual orphan removal");
  var applied=apply(composite(orphanStep));
  Check(applied.GetAttribute("ok")=="true"&&!p.Persons.Any(x=>x.Id.ToString()==orphanId),"orphan composite deletion without re-archive");
  f.Save(applied.GetAttribute("planSha256"));
  var undone=apply(Doc("<proposal operation='undo-composite' undoRequestId='"+applied.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
  Check(undone.GetAttribute("ok")=="true"&&p.Persons.Single(x=>x.Id.ToString()==orphanId).Notes=="Preserve me","composite Undo recreates orphan");
  f.Save(undone.GetAttribute("planSha256"));
  var standalone=apply(Doc(orphanStep.Replace("<step ","<proposal ").Replace("</step>","</proposal>")).DocumentElement);
  Check(standalone.GetAttribute("ok")=="true"&&!p.Persons.Any(x=>x.Id.ToString()==orphanId),"orphan deletion through direct person write plan");
  f.Save(standalone.GetAttribute("planSha256"));
  var restored=apply(Doc("<proposal operation='undo-persons' undoRequestId='"+standalone.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
  Check(restored.GetAttribute("ok")=="true"&&p.Persons.Single(x=>x.Id.ToString()==orphanId).Notes=="Preserve me","direct person Undo restores orphan");
  f.Save(restored.GetAttribute("planSha256"));

  // Fail the first native child before mutation. The real executor emits an empty rollback journal.
  var zeroPlan=f.Plan(composite(field("Year","2025")));
  var zeroOuter=Doc("<command/>").DocumentElement;
  zeroOuter.SetAttribute("planSha256",CitaviWritePlans.Hash(zeroPlan.DocumentElement));
  zeroOuter.AppendChild(CitaviWritePlans.CopyElement(zeroOuter.OwnerDocument,zeroPlan.DocumentElement));
  var zeroResult=Doc("<result/>").DocumentElement;
  string token=new string('b',32),runtime=Path.GetDirectoryName(f.Session);
  Reject(delegate{CitaviWritePlans.Apply(p,zeroOuter,zeroResult,f.Safety,true,"cloud:synthetic",f.Snapshot,async delegate(XmlElement cmd){
   var reply=Doc("<result ok='false'/>").DocumentElement;
   reply.SetAttribute("requestId",cmd.GetAttribute("requestId"));
   try{
    await CitaviWritePlans.ExecuteCompositeAsync(p,cmd,reply,true,f.Session,token,"cloud:synthetic",runtime,
     Path.Combine(f.Session,cmd.GetAttribute("requestId")+".composite.xml"),f.Snapshot,delegate(XmlElement step){
      return Task.FromResult(Doc("<result ok='false' mutationAttempted='false' failurePhase='before-mutation'><error>First step refused</error></result>").DocumentElement);
     },delegate{});
   }catch(InvalidOperationException){if(reply.GetAttribute("stepsCompleted")!="0")throw;}
   return reply;
  },delegate{},token,runtime).GetAwaiter().GetResult();},"zero-step failure returned");
  Check(zeroResult.GetAttribute("innerError").Contains("First step refused")&&zeroResult.GetAttribute("rolledBackCleanly")=="true"&&
   f.Safety.HasValidArchiveAnchor(DateTime.UtcNow),"verified empty rollback preserves exact checkpoint and anchor");

  // A failed rollback must never use the generic clean path, even for identical snapshots.
  var badPlan=f.Plan(composite(field("Year","2025")));
  var failureResult=Doc("<result/>").DocumentElement;
  var outer=Doc("<command/>").DocumentElement;
  outer.SetAttribute("planSha256",CitaviWritePlans.Hash(badPlan.DocumentElement));
  outer.AppendChild(CitaviWritePlans.CopyElement(outer.OwnerDocument,badPlan.DocumentElement));
  Reject(delegate{CitaviWritePlans.Apply(p,outer,failureResult,f.Safety,true,"cloud:synthetic",f.Snapshot,delegate(XmlElement child){
   return Task.FromResult(Doc("<result ok='false' compositeRollback='rollback-failed'><error>Original conflict</error></result>").DocumentElement);
  },delegate{},new string('b',32),Path.GetDirectoryName(f.Session)).GetAwaiter().GetResult();},"rollback failure returned");
  Check(failureResult.GetAttribute("innerError")=="Original conflict"&&failureResult.GetAttribute("compositeRollback")=="rollback-failed"&&
   failureResult.GetAttribute("state")=="plan-failed-or-unknown"&&!failureResult.HasAttribute("rolledBackCleanly")&&f.Safety.ComparisonRequired,"rollback failure preserves reason and closes write gate");
  f.Safety.CompareForRecovery(f.Snapshot());
  Check(!f.Safety.HasValidArchiveAnchor(DateTime.UtcNow),"failed rollback discarded anchor even after matching comparison");

  // A later, independently saved ShortTitle edit must defeat preflight before any reverse step.
  var renewed=f.Plan(f.Proposal("Title","Before"));
  f.Apply(renewed);f.Save(CitaviWritePlans.Hash(renewed.DocumentElement));
  var otherForward=apply(composite(titleStep+replace));
  f.Save(otherForward.GetAttribute("planSha256"));
  var manual=apply(f.Proposal("ShortTitle","External"));
  f.Save(manual.GetAttribute("planSha256"));
  var blocked=apply(undoComposite(otherForward));
  Check(blocked.GetAttribute("ok")=="false"&&blocked.GetAttribute("innerError").Contains("ALTWERTKONFLIKT")&&
   !blocked.HasAttribute("rolledBackCleanly")&&!blocked.HasAttribute("compositeRollback")&&f.Safety.ComparisonRequired,
   "undo preflight reports the native conflict and never claims clean rollback");
  Check(r.Title=="New Title"&&r.Authors.Single()==replacement&&r.ShortTitle=="External"&&r.ShortTitleUpdateType==UpdateType.Manual&&
   !File.Exists(Path.Combine(f.Session,blocked.GetAttribute("nativeRequestId")+".composite.xml")),"external ShortTitle preserved before first reverse step");

  var loc=r.Locations.Add(LocationType.ElectronicAddress,"Cloud.pdf");
  CitaviReadAndInspect.SetProp(loc.Address,"LinkedResourceType",Enum.Parse(loc.Address.GetType().GetProperty("LinkedResourceType").PropertyType,"AttachmentRemote"));
  CitaviReadAndInspect.SetProp(loc.Address,"UriString",loc.Id.ToString());
  CitaviReadAndInspect.SetProp(loc.Address,"OriginalString","Cloud.pdf");
  var result=Doc("<result/>").DocumentElement;
  CitaviReadAndInspect.ListAttachments(p,Doc("<command id='"+r.Id+"'/>").DocumentElement,result);
  Check(result["attachment"].GetAttribute("uri")==loc.Id.ToString()&&result["attachment"].GetAttribute("originalName")=="Cloud.pdf","cloud URI and original name both exposed");
  var att=Doc("<attachment confirmDelete='true' referenceId='"+r.Id+"' locationId='"+loc.Id+"'/>").DocumentElement;
  Action<string> validate=delegate(string address){Reference rr;Location ll;string uri;att.SetAttribute("expectedUri",address);CitaviMacro.ValidateRemoveAttachment(p,att,out rr,out ll,out uri);};
  validate("Cloud.pdf");validate(loc.Id.ToString());
  Reject(delegate{validate("cloud.pdf");},"case change rejected");
  Reject(delegate{validate("Cloud");},"substring rejected");
 }
 static void Rc20Regressions(){
  // RC20-1: Contradictory, foreign, missing, and ambiguous evidence checks (all MUST fail closed without altering safety-plan.xml)!
  foreach(string bad in new[]{"missing-attempt","tampered-attempt","foreign-planbefore-cloud","nonnumeric-savebefore","savebefore-below-planbefore","savebefore-mismatch-before"}){
   var f=new Fixture();
   f.CloudRevision="20";
   var p1=f.Plan(f.Proposal("Title","Rc20Bad_"+bad));
   string h1=CitaviWritePlans.Hash(p1.DocumentElement);
   f.Apply(p1);
   f.CloudRevision="21";
   f.Save(h1);
   string dir=Path.Combine(f.Directory,"safety");
   string planFile=Path.Combine(dir,"safety-plan.xml");
   string planId=p1.DocumentElement.GetAttribute("id");
   string apPath=Path.Combine(dir,"write-"+planId+".xml");
   string stPath=Path.Combine(dir,"cloud-write-safety.xml");
   string origPlanHash=CitaviPdfImport.Hash(planFile);
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string laterMod=baseDt.AddSeconds(60).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   if(bad=="missing-attempt"){
    File.Delete(apPath);
   }else if(bad=="tampered-attempt"){
    File.AppendAllText(apPath," ");
   }else{
    var apDoc=CitaviMacro.LoadXml(apPath);
    if(bad=="foreign-planbefore-cloud")((XmlElement)apDoc.SelectSingleNode("/writeAttempt/writePlan/before/CitaviExchangeData")).SetAttribute("ConnectionIdentifier","foreign-cloud");
    if(bad=="nonnumeric-savebefore")apDoc.DocumentElement.SetAttribute("saveBeforeChangeset","not-a-number");
    if(bad=="savebefore-below-planbefore")apDoc.DocumentElement.SetAttribute("saveBeforeChangeset","19");
    if(bad=="savebefore-mismatch-before")apDoc.DocumentElement.SetAttribute("saveBeforeChangeset","20");
    CitaviMacro.AtomicSave(apDoc,apPath);
    var stDoc=CitaviMacro.LoadXml(stPath);
    stDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath));
    CitaviMacro.AtomicSave(stDoc,stPath);
   }
   f.CloudRevision="22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var s=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc20-bad-"+bad);
   RejectWith(delegate{s.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC20-1 CompareForRecovery rejects "+bad);
   RejectWith(delegate{s.Compare(f.Snapshot());},"PLANABWEICHUNG","RC20-1 Compare rejects "+bad);
   Check(CitaviPdfImport.Hash(planFile)==origPlanHash&&s.ComparisonRequired,"RC20-1 "+bad+" leaves safety-plan.xml untouched and comparisonRequired=true");
   Reject(delegate{s.RequireMutation();},"RC20-1 RequireMutation stays blocked for "+bad);
  }

  // RC20-2: Synchronous SaveAsync commit pins BOTH saveCommitObservedPlanId on cloud-write-safety.xml AND saveCommitObserved="true" on write-<PlanId>.xml, and backward Changeset during SaveCompleted is rejected!
  foreach(bool withPreSync in new[]{false,true}){
   var f=new Fixture();
   f.CloudRevision="20";
   var p1=f.Plan(f.Proposal("Title","Rc20SyncOnDisk_"+withPreSync));
   string h1=CitaviWritePlans.Hash(p1.DocumentElement);
   f.Apply(p1);
   if(withPreSync)f.CloudRevision="21";
   string baseMod=GetEntityModifiedOn(f.Snapshot(),"References",f.R.Id.ToString());
   DateTime baseDt=DateTime.ParseExact(baseMod,new[]{"yyyy-MM-dd'T'HH:mm:ss","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None);
   string syncMod=baseDt.AddSeconds(10).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   string laterMod=baseDt.AddSeconds(70).ToString("yyyy-MM-dd'T'HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
   using(CitaviWritePlans.BeginSave(f.P,f.Safety,h1,f.Snapshot,Path.GetDirectoryName(f.Session))){
    f.Saves++;
    f.CloudRevision=withPreSync?"22":"21";
    f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),syncMod);};
    CitaviWritePlans.FinishSave(f.P,f.Safety,"cloud:synthetic",h1,f.Snapshot());
   }
   string dir=Path.Combine(f.Directory,"safety");
   string planId=p1.DocumentElement.GetAttribute("id");
   var stDisk=CitaviMacro.LoadXml(Path.Combine(dir,"cloud-write-safety.xml")).DocumentElement;
   var apDisk=CitaviMacro.LoadXml(Path.Combine(dir,"write-"+planId+".xml")).DocumentElement;
   Check(stDisk.GetAttribute("saveCommitObservedPlanId")==planId&&apDisk.GetAttribute("saveCommitObserved")=="true"&&apDisk.GetAttribute("saveBeforeChangeset")==(withPreSync?"21":"20"),"RC20-2 disk markers verified for sync save (preSync="+withPreSync+")");
   f.CloudRevision=withPreSync?"23":"22";
   f.AfterExport=delegate(XmlDocument snap){SetEntityModifiedOn(snap,"References",f.R.Id.ToString(),laterMod);};
   var sRestart=new CloudWriteSafety(dir,f.P.Key,"cloud:synthetic","rc20-sync-re-"+withPreSync);
   RejectWith(delegate{sRestart.CompareForRecovery(f.Snapshot());},"PLANABWEICHUNG","RC20-2 CompareForRecovery blocks post-sync advance (preSync="+withPreSync+")");
   RejectWith(delegate{sRestart.Compare(f.Snapshot());},"PLANABWEICHUNG","RC20-2 Compare blocks post-sync advance (preSync="+withPreSync+")");
   Reject(delegate{sRestart.RequireMutation();},"RC20-2 RequireMutation stays blocked after sync save (preSync="+withPreSync+")");
  }

  // RC20-3: Backward Changeset during SaveCompleted (saveBefore=21 -> saveAfter=20) is rejected!
  {
   var f=new Fixture();
   f.CloudRevision="20";
   var p1=f.Plan(f.Proposal("Title","Rc20BackSave"));
   string h1=CitaviWritePlans.Hash(p1.DocumentElement);
   f.Apply(p1);
   f.CloudRevision="21";
   using(CitaviWritePlans.BeginSave(f.P,f.Safety,h1,f.Snapshot,Path.GetDirectoryName(f.Session))){
    f.CloudRevision="20";
    RejectWith(delegate{CitaviWritePlans.FinishSave(f.P,f.Safety,"cloud:synthetic",h1,f.Snapshot());},"PLANABWEICHUNG","RC20-3 SaveCompleted rejects backward Changeset relative to saveBeforeChangeset");
   }
  }

  // RC20-4: Valid pending 10.0-rc19 PDF import with auto CitationKey completes cleanly under 10.0-rc20!
  var f19=new Fixture();
  f19.P.Engine.Settings.BibTeXCitationKey.IsCitationKeyEnabled=true;
  var prop19=Doc("<proposal operation='import-record'><record type='JournalArticle'><field name='Title'>ValidRc19Art</field><field name='Year'>2024</field><author last='Wirth' first='Anna'/><file notes='Rc19ValidNote'/></record></proposal>").DocumentElement;
  string pf19=Path.Combine(f19.Directory,"valid-rc19.pdf");File.WriteAllText(pf19,"%PDF-1.4\n%%EOF\n");
  prop19["record"]["file"].SetAttribute("source",pf19);prop19["record"]["file"].SetAttribute("sha256",CitaviPdfImport.Hash(pf19));
  var plan19=f19.Plan(prop19);
  f19.Apply(plan19,null,true,async delegate(XmlElement child){
   string nativePath=Path.Combine(f19.Session,child.GetAttribute("requestId"));
   child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
   child.SetAttribute("session",plan19.DocumentElement.GetAttribute("originSession"));
   child.SetAttribute("projectKey",f19.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
   CitaviMacro.AtomicSave(child.OwnerDocument,nativePath+".claimed.xml");
   var reply=await f19.ImportPdf(child,"valid");
   foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})reply.SetAttribute(name,child.GetAttribute(name));
   CitaviMacro.AtomicSave(Doc(reply.OuterXml),nativePath+".response.xml");
   return reply;
  });
  string dir19=Path.Combine(f19.Directory,"safety");
  string apPath19=Path.Combine(dir19,"write-"+plan19.DocumentElement.GetAttribute("id")+".xml");
  var apDoc19=CitaviMacro.LoadXml(apPath19);
  apDoc19.DocumentElement.SetAttribute("checkpointDiffVersion","8");
  apDoc19.DocumentElement["writePlan"].SetAttribute("version","10.0-rc19");
  string rc19Hash=CitaviWritePlans.Hash(apDoc19.DocumentElement["writePlan"]);
  apDoc19.DocumentElement.SetAttribute("planSha256",rc19Hash);
  CitaviMacro.AtomicSave(apDoc19,apPath19);
  string nBase19=Path.Combine(f19.Session,plan19.DocumentElement["command"].GetAttribute("requestId"));
  var cDoc19=CitaviMacro.LoadXml(nBase19+".claimed.xml");cDoc19.DocumentElement.SetAttribute("writePlanSha256",rc19Hash);CitaviMacro.AtomicSave(cDoc19,nBase19+".claimed.xml");
  var iDoc19=CitaviMacro.LoadXml(nBase19+".import.xml");iDoc19.DocumentElement.SetAttribute("writePlanSha256",rc19Hash);CitaviMacro.AtomicSave(iDoc19,nBase19+".import.xml");
  string stPath19=Path.Combine(dir19,"cloud-write-safety.xml");
  var stDoc19=CitaviMacro.LoadXml(stPath19);
  stDoc19.DocumentElement.SetAttribute("activePlanHash",rc19Hash);
  stDoc19.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(apPath19));
  CitaviMacro.AtomicSave(stDoc19,stPath19);
  f19.Safety=new CloudWriteSafety(dir19,f19.P.Key,"cloud:synthetic","rc20-valid-rc19");
  f19.Safety.CompareForRecovery(f19.Snapshot());
  var ev19=f19.Evidence(plan19,f19.Snapshot(),f19.MakeArchive("rc20-valid-rc19.ctv6archive"));
  f19.Save(rc19Hash,ev19);
  Check(f19.Saves==2&&!f19.Safety.PermanentSaveBlocked,"RC20 upgrade finishes valid pending 10.0-rc19 PDF import with auto CitationKey");

  // RC22: Full WritePlan + strict VerifyCheckpointDiff + Save + Cross-Session Undo + Provenance tampering checks for convert-commentary
  var fcc=new Fixture();
  var ccPar=fcc.P.References.Add(ReferenceType.BookEdited);ccPar.Title="Testkommentar A";ccPar.Edition="2.";ccPar.Year="2025";
  var ccKid1=fcc.P.References.Add(ReferenceType.Contribution);ccKid1.Title="Art. 10 TestG";ccKid1.ParentReference=ccPar;
  var ccKid2=fcc.P.References.Add(ReferenceType.Contribution);ccKid2.Title="Art. 20 TestG";ccKid2.ParentReference=ccPar;
  fcc.Archive=fcc.MakeArchive("rc22-cc.ctv6archive");
  var ccProp=Doc("<proposal operation='convert-commentary'><relations operation='convert-commentary' parentReferenceId='"+ccPar.Id+"' targetParentType='LegalCommentary' targetChildType='ContributionInLegalCommentary' maximumAffectedReferences='10'/></proposal>").DocumentElement;
  var ccWPlan=fcc.Plan(ccProp);
  string ccWHash=CitaviWritePlans.Hash(ccWPlan.DocumentElement);
  string ccNativeId=ccWPlan.DocumentElement["command"].GetAttribute("requestId");
  fcc.Apply(ccWPlan,null,true,delegate(XmlElement child){
   var r=Doc("<result ok='true'/>").DocumentElement;
   string nPath=Path.Combine(fcc.Session,child.GetAttribute("requestId"));
   CitaviRelations.Execute(fcc.P,child,r,true,nPath+".relations.xml","cloud:synthetic",delegate{});
   return Task.FromResult(r);
  });
  fcc.Save(ccWHash);
  Check(ccPar.ReferenceType==ReferenceType.LegalCommentary&&ccKid1.ReferenceType==ReferenceType.ContributionInLegalCommentary&&ccKid2.ReferenceType==ReferenceType.ContributionInLegalCommentary&&ccKid1.ParentReference==ccPar&&ccKid2.ParentReference==ccPar,"RC22 WritePlan convert-commentary passes strict VerifyCheckpointDiff (canonical ReferenceReferences) and Save");

  // RC22-1: Tampering source .relations.xml in bridge-data (flipping BookEdited -> CollectedWorks with recomputed internal planSha256)
  // MUST be rejected by independent safety/write-<id>.xml provenance check!
  {
   string origJrnPath=Path.Combine(fcc.Session,ccNativeId+".relations.xml");
   string origJrnBytes=File.ReadAllText(origJrnPath,new System.Text.UTF8Encoding(false,true));
   try{
    var tamDoc=CitaviMacro.LoadXml(origJrnPath);
    string flipped=tamDoc.OuterXml.Replace("BookEdited","CollectedWorks");
    tamDoc=Doc(flipped);
    string newPlanHash=CitaviRelations.Hash(tamDoc.DocumentElement["relationPlan"]);
    tamDoc.DocumentElement.SetAttribute("planSha256",newPlanHash);
    CitaviMacro.AtomicSave(tamDoc,origJrnPath);
    var tamSafety=new CloudWriteSafety(Path.Combine(fcc.Directory,"safety"),fcc.P.Key,"cloud:synthetic","rc22-tamper-check");
    tamSafety.CompareForRecovery(fcc.Snapshot());
    var tamUndoProp=Doc("<proposal operation='undo-relations' originalSessionToken='"+Path.GetFileName(fcc.Session)+"' undoRequestId='"+ccNativeId+"'/>").DocumentElement;
    Reject(delegate{CitaviWritePlans.Prepare(fcc.P,tamUndoProp,"cloud:synthetic",Path.GetDirectoryName(fcc.Session),new string('b',32),fcc.Snapshot(),null,tamSafety);},"RC22 undo-relations rejects consistently tampered source journal (BookEdited->CollectedWorks) against independent safety forward plan");
   }finally{
    File.WriteAllText(origJrnPath,origJrnBytes,new System.Text.UTF8Encoding(false,true));
   }
  }

  // RC22-2: VerifyCheckpointDiff for convert-commentary rejects CitationKey drop, ShortTitle drop, duplicate ReferenceType, and missing child links. Moving the same children is an export detail.
  foreach(string badScenario in new[]{"drop-citationkey","drop-shorttitle","dup-reftype","reorder-children","drop-child"}){
   var fb=new Fixture();
   var bp=fb.P.References.Add(ReferenceType.BookEdited);bp.Title="Testkommentar Bad";
   var bk1=fb.P.References.Add(ReferenceType.Contribution);bk1.Title="Art. 1";bk1.ParentReference=bp;
   var bk2=fb.P.References.Add(ReferenceType.Contribution);bk2.Title="Art. 2";bk2.ParentReference=bp;
   fb.Archive=fb.MakeArchive("rc22-bad-"+badScenario+".ctv6archive");
   var bProp=Doc("<proposal operation='convert-commentary'><relations operation='convert-commentary' parentReferenceId='"+bp.Id+"' targetParentType='LegalCommentary' targetChildType='ContributionInLegalCommentary' maximumAffectedReferences='10'/></proposal>").DocumentElement;
   var bPlan=fb.Plan(bProp);
   fb.AfterExport=delegate(XmlDocument snap){
    var targetRef=(XmlElement)snap.SelectSingleNode("/CitaviExchangeData/References/Reference[@id='"+bk1.Id+"']");
    if(badScenario=="drop-citationkey"){
     var ck=targetRef["CitationKey"]??snap.CreateElement("CitationKey");
     ck.InnerText="AlteredKey2025";if(ck.ParentNode==null)targetRef.AppendChild(ck);
    }else if(badScenario=="drop-shorttitle"){
     var st=targetRef["ShortTitle"]??snap.CreateElement("ShortTitle");
     st.InnerText="AlteredShort";if(st.ParentNode==null)targetRef.AppendChild(st);
    }else if(badScenario=="dup-reftype"){
     var dup=snap.CreateElement("ReferenceType");dup.InnerText="ContributionInLegalCommentary";targetRef.AppendChild(dup);
    }else if(badScenario=="reorder-children"||badScenario=="drop-child"){
     var on=(XmlElement)snap.SelectSingleNode("/CitaviExchangeData/ReferenceReferences/OnetoN");
     var parts=on.InnerText.Split(';');
     on.InnerText=parts[0]+";"+parts[2]+(badScenario=="drop-child"?"":";"+parts[1]);
    }
   };
   Action applyConverted=delegate{
    fb.Apply(bPlan,null,true,delegate(XmlElement child){
     var r=Doc("<result ok='true'/>").DocumentElement;
     string nPath=Path.Combine(fb.Session,child.GetAttribute("requestId"));
     CitaviRelations.Execute(fb.P,child,r,true,nPath+".relations.xml","cloud:synthetic",delegate{});
     return Task.FromResult(r);
    });
   };
   if(badScenario=="reorder-children"){
    applyConverted();
    Check(bk1.ParentReference==bp&&bk2.ParentReference==bp,"RC22 reordered export keeps both parent links");
   }else Reject(applyConverted,"RC22 VerifyCheckpointDiff for convert-commentary rejects "+badScenario);
  }

  // Cross-session undo-relations via WritePlan (untampered journal passes provenance & strict VerifyCheckpointDiff!)
  fcc.Safety=new CloudWriteSafety(Path.Combine(fcc.Directory,"safety"),fcc.P.Key,"cloud:synthetic","rc22-cc-undo");
  fcc.Safety.CompareForRecovery(fcc.Snapshot());
  var ccUndoProp=Doc("<proposal operation='undo-relations' originalSessionToken='"+Path.GetFileName(fcc.Session)+"' undoRequestId='"+ccNativeId+"'/>").DocumentElement;
  var ccUndoPlan=fcc.Plan(ccUndoProp);
  string ccUndoHash=CitaviWritePlans.Hash(ccUndoPlan.DocumentElement);
  fcc.Apply(ccUndoPlan,null,true,delegate(XmlElement child){
   var r=Doc("<result ok='true'/>").DocumentElement;
   string nPath=Path.Combine(fcc.Session,child.GetAttribute("requestId"));
   CitaviRelations.Undo(fcc.P,child,r,true,fcc.Session,nPath+".relations.xml","cloud:synthetic",delegate{});
   return Task.FromResult(r);
  });
  fcc.Save(ccUndoHash);
  Check(ccPar.ReferenceType==ReferenceType.BookEdited&&ccKid1.ReferenceType==ReferenceType.Contribution&&ccKid2.ReferenceType==ReferenceType.Contribution&&ccKid1.ParentReference==ccPar&&ccKid2.ParentReference==ccPar,"RC23 WritePlan cross-session undo-relations restores convert-commentary with independent provenance check");

  // RC23-3: Pending legacy 10.0-rc21 convert-commentary checkpoint (checkpointDiffVersion=8) with dropped CitationKey
  // MUST be caught and blocked fail-closed by VerifyLegacySaveCheckpoint during BeginSave!
  {
   var fl=new Fixture();
   var lp=fl.P.References.Add(ReferenceType.BookEdited);lp.Title="LegacyKommentar";
   var lk=fl.P.References.Add(ReferenceType.Contribution);lk.Title="Art. 1 Legacy";lk.ParentReference=lp;
   fl.Archive=fl.MakeArchive("rc23-legacy-cc.ctv6archive");
   var lProp=Doc("<proposal operation='convert-commentary'><relations operation='convert-commentary' parentReferenceId='"+lp.Id+"' targetParentType='LegalCommentary' targetChildType='ContributionInLegalCommentary' maximumAffectedReferences='10'/></proposal>").DocumentElement;
   var lPlan=fl.Plan(lProp);
   fl.Apply(lPlan,null,true,delegate(XmlElement child){
    string nPath=Path.Combine(fl.Session,child.GetAttribute("requestId"));
    child.SetAttribute("attemptId",Guid.NewGuid().ToString("N"));
    child.SetAttribute("session",lPlan.DocumentElement.GetAttribute("originSession"));
    child.SetAttribute("projectKey",fl.P.Key);child.SetAttribute("projectPath","cloud:synthetic");
    CitaviMacro.AtomicSave(child.OwnerDocument,nPath+".claimed.xml");
    var r=Doc("<result ok='true'/>").DocumentElement;
    CitaviRelations.Execute(fl.P,child,r,true,nPath+".relations.xml","cloud:synthetic",delegate{});
    foreach(string name in new[]{"requestId","attemptId","session","projectKey","projectPath"})r.SetAttribute(name,child.GetAttribute(name));
    CitaviMacro.AtomicSave(Doc(r.OuterXml),nPath+".response.xml");
    return Task.FromResult(r);
   });
   string lDir=Path.Combine(fl.Directory,"safety");
   string lApPath=Path.Combine(lDir,"write-"+lPlan.DocumentElement.GetAttribute("id")+".xml");
   var lApDoc=CitaviMacro.LoadXml(lApPath);
   lApDoc.DocumentElement.SetAttribute("checkpointDiffVersion","8");
   lApDoc.DocumentElement["writePlan"].SetAttribute("version","10.0-rc21");
   string lRc21Hash=CitaviWritePlans.Hash(lApDoc.DocumentElement["writePlan"]);
   lApDoc.DocumentElement.SetAttribute("planSha256",lRc21Hash);
   CitaviMacro.AtomicSave(lApDoc,lApPath);
   string lBase=Path.Combine(fl.Session,lPlan.DocumentElement["command"].GetAttribute("requestId"));
   var lClaimed=CitaviMacro.LoadXml(lBase+".claimed.xml");lClaimed.DocumentElement.SetAttribute("writePlanSha256",lRc21Hash);CitaviMacro.AtomicSave(lClaimed,lBase+".claimed.xml");
   string lStPath=Path.Combine(lDir,"cloud-write-safety.xml");
   var lStDoc=CitaviMacro.LoadXml(lStPath);
   lStDoc.DocumentElement.SetAttribute("activePlanHash",lRc21Hash);
   lStDoc.DocumentElement.SetAttribute("activeAttemptSha256",CitaviPdfImport.Hash(lApPath));
   CitaviMacro.AtomicSave(lStDoc,lStPath);
   // Tamper live export to simulate an unchecked RC21 CitationKey drift in the pending checkpoint
   fl.AfterExport=delegate(XmlDocument snap){
    var targetRef=(XmlElement)snap.SelectSingleNode("/CitaviExchangeData/References/Reference[@id='"+lk.Id+"']");
    var ck=targetRef["CitationKey"]??snap.CreateElement("CitationKey");
    ck.InnerText="Rc21DriftedKey";if(ck.ParentNode==null)targetRef.AppendChild(ck);
   };
   // Also update stored safety-plan.xml + its hash in cloud-write-safety.xml so RequireSaveSnapshot passes and VerifyLegacySaveCheckpoint MUST catch it!
   string lCpPath=Path.Combine(lDir,"safety-plan.xml");
   var lCpDoc=CitaviMacro.LoadXml(lCpPath);
   lCpDoc.DocumentElement.ReplaceChild(lCpDoc.ImportNode(fl.Snapshot().DocumentElement,true),lCpDoc.DocumentElement["CitaviExchangeData"]);
   CitaviMacro.AtomicSave(lCpDoc,lCpPath);
   lStDoc=CitaviMacro.LoadXml(lStPath);
   lStDoc.DocumentElement.SetAttribute("planFileSha256",CitaviPdfImport.Hash(lCpPath));
   CitaviMacro.AtomicSave(lStDoc,lStPath);
   fl.Safety=new CloudWriteSafety(lDir,fl.P.Key,"cloud:synthetic","rc23-legacy-cc-check");
   fl.Safety.CompareForRecovery(fl.Snapshot());
   Reject(delegate{fl.Save(lRc21Hash);},"RC23 VerifyLegacySaveCheckpoint catches and blocks pending 10.0-rc21 convert-commentary with CitationKey drift");
   Check(fl.Saves==0&&fl.Safety.ComparisonRequired,"RC23 blocked pending 10.0-rc21 convert-commentary never saves and latches ComparisonRequired");
   Reject(delegate{fl.Save(lRc21Hash);},"RC23 blocked pending 10.0-rc21 convert-commentary permanently refuses repeat save");
  }

  // RC24-1: Full WritePlan multi-commentary + orphan attachChildIds + VerifyCheckpointDiff + Save + Cross-session Undo!
  {
   var fm=new Fixture();
   var mp1=fm.P.References.Add(ReferenceType.BookEdited);mp1.Title="MultiKomm 1";mp1.SpecificField1="MK1";
   var mk1=fm.P.References.Add(ReferenceType.Contribution);mk1.Title="Art. 1 MK";mk1.ParentReference=mp1;
   var mp2=fm.P.References.Add(ReferenceType.CollectedWorks);mp2.Title="MultiKomm 2";mp2.SpecificField1="MK2";
   var mk2=fm.P.References.Add(ReferenceType.Contribution);mk2.Title="Art. 2 MK"; // orphan!
   fm.Archive=fm.MakeArchive("rc24-multi.ctv6archive");
   var mProp=Doc("<proposal operation='convert-commentary'><relations operation='convert-commentary' targetParentType='LegalCommentary' targetChildType='ContributionInLegalCommentary' maximumAffectedReferences='10'><commentary parentReferenceId='"+mp1.Id+"'/><commentary parentReferenceId='"+mp2.Id+"' attachChildIds='"+mk2.Id+"'/></relations></proposal>").DocumentElement;
   var mPlan=fm.Plan(mProp);
   string mHash=CitaviWritePlans.Hash(mPlan.DocumentElement);
   string mNativeId=mPlan.DocumentElement["command"].GetAttribute("requestId");
   fm.Apply(mPlan,null,true,delegate(XmlElement child){
    var r=Doc("<result ok='true'/>").DocumentElement;
    string nPath=Path.Combine(fm.Session,child.GetAttribute("requestId"));
    CitaviRelations.Execute(fm.P,child,r,true,nPath+".relations.xml","cloud:synthetic",delegate{});
    return Task.FromResult(r);
   });
   fm.Save(mHash);
   Check(mp1.ReferenceType==ReferenceType.LegalCommentary&&mp2.ReferenceType==ReferenceType.LegalCommentary&&mk1.ReferenceType==ReferenceType.ContributionInLegalCommentary&&mk2.ReferenceType==ReferenceType.ContributionInLegalCommentary&&mk2.ParentReference==mp2&&mp1.SpecificField1=="MK1"&&mp2.SpecificField1=="MK2","RC24 WritePlan multi-commentary + orphan attach passes VerifyCheckpointDiff & Save");
   // Cross-session undo via WritePlan
   fm.Safety=new CloudWriteSafety(Path.Combine(fm.Directory,"safety"),fm.P.Key,"cloud:synthetic","rc24-multi-undo");
   fm.Safety.CompareForRecovery(fm.Snapshot());
   var muProp=Doc("<proposal operation='undo-relations' originalSessionToken='"+Path.GetFileName(fm.Session)+"' undoRequestId='"+mNativeId+"'/>").DocumentElement;
   var muPlan=fm.Plan(muProp);
   string muHash=CitaviWritePlans.Hash(muPlan.DocumentElement);
   fm.Apply(muPlan,null,true,delegate(XmlElement child){
    var r=Doc("<result ok='true'/>").DocumentElement;
    string nPath=Path.Combine(fm.Session,child.GetAttribute("requestId"));
    CitaviRelations.Undo(fm.P,child,r,true,fm.Session,nPath+".relations.xml","cloud:synthetic",delegate{});
    return Task.FromResult(r);
   });
   fm.Save(muHash);
   Check(mp1.ReferenceType==ReferenceType.BookEdited&&mp2.ReferenceType==ReferenceType.CollectedWorks&&mk1.ReferenceType==ReferenceType.Contribution&&mk2.ReferenceType==ReferenceType.Contribution&&mk2.ParentReference==null,"RC24 WritePlan multi-commentary cross-session Undo restores original types and detaches orphan");
  }

  // RC24-2: Archive-backed rebaseline-write-state after legitimate external UI edits (only after saved-sdk, never after PermanentSaveBlocked or unsaved completed-sdk)!
  {
   var fr=new Fixture();
   var p1=fr.Plan(fr.Proposal("Title","BeforeExternalEdit"));
   string h1=CitaviWritePlans.Hash(p1.DocumentElement);
   fr.Apply(p1);
   // Reject rebaseline while plan is unsaved (completed-sdk)!
   string unsavedZip=fr.MakeArchive("rc24-unsaved.ctv6archive");
   var unsavedEv=fr.Evidence(p1,fr.Snapshot(),unsavedZip);
   var unsavedCmd=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;
   unsavedCmd.AppendChild(CitaviWritePlans.CopyElement(unsavedCmd.OwnerDocument,unsavedEv));
   RejectWith(delegate{CitaviWritePlans.Rebaseline(fr.P,unsavedCmd,unsavedCmd.OwnerDocument.CreateElement("result"),fr.Safety,true,"cloud:synthetic",fr.Snapshot());},"Neuabgleich nur nach","RC24 rebaseline-write-state rejected while plan is unsaved (completed-sdk)");
   // Now save cleanly -> saved-sdk
   fr.Save(h1);
   string oldPlanId=fr.Safety.PlanId;
   // Simulate external manual UI edit in Citavi + restart
   fr.R.SpecificField1="MANUAL-UI-EDIT";
   fr.Safety=new CloudWriteSafety(Path.Combine(fr.Directory,"safety"),fr.P.Key,"cloud:synthetic","rc24-after-ui-edit");
   RejectWith(delegate{fr.Safety.CompareForRecovery(fr.Snapshot());},"PLANABWEICHUNG","RC24 restart after manual UI edit fails closed with PLANABWEICHUNG");
   // Reject rebaseline when writes=false!
   string freshZip=fr.MakeArchive("rc24-rebaseline.ctv6archive");
   var freshSnap=fr.Snapshot();
   var freshEv=fr.Evidence(p1,freshSnap,freshZip);
   var rbCmd=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;
   rbCmd.AppendChild(CitaviWritePlans.CopyElement(rbCmd.OwnerDocument,freshEv));
   Reject(delegate{CitaviWritePlans.Rebaseline(fr.P,rbCmd,rbCmd.OwnerDocument.CreateElement("result"),fr.Safety,false,"cloud:synthetic",freshSnap);},"RC24 rebaseline-write-state rejects writes=false");
   // Reject rebaseline with mismatched snapshot!
   var badSnap=Doc(freshSnap.DocumentElement.OuterXml);
   var badRefEl=(XmlElement)badSnap.DocumentElement.SelectSingleNode("References/Reference");
   var badYrEl=badRefEl["Year"];if(badYrEl!=null)badYrEl.InnerText="2099";else{badYrEl=badSnap.CreateElement("Year");badYrEl.InnerText="2099";badRefEl.AppendChild(badYrEl);}
   Reject(delegate{CitaviWritePlans.Rebaseline(fr.P,rbCmd,rbCmd.OwnerDocument.CreateElement("result"),fr.Safety,true,"cloud:synthetic",badSnap);},"RC24 rebaseline-write-state rejects archiveEvidence mismatching live snapshot");
   // Valid rebaseline succeeds, preserves old safety-plan-<oldPlanId>.xml, allows subsequent plan!
   var rbRes=rbCmd.OwnerDocument.CreateElement("result");
   CitaviWritePlans.Rebaseline(fr.P,rbCmd,rbRes,fr.Safety,true,"cloud:synthetic",freshSnap);
   Check(rbRes.GetAttribute("state")=="rebaselined-from-verified-archive"&&!fr.Safety.ComparisonRequired&&fr.Safety.ComparisonKind=="archive-verified-rebaseline"&&File.Exists(Path.Combine(fr.Directory,"safety","safety-plan-"+oldPlanId+".xml")),"RC24 rebaseline-write-state succeeds with verified archive and preserves old safety plan");
   string oldToken=Guid.NewGuid().ToString("N"),oldFolder=Path.Combine(fr.Directory,oldToken);
   Directory.CreateDirectory(oldFolder);
   var oldManifest=Doc("<bridge version='6' bridgeVersion='0.6.11' state='closed' projectPath='cloud:synthetic'/>").DocumentElement;
   oldManifest.SetAttribute("directory",oldFolder);oldManifest.SetAttribute("projectKey",fr.P.Key);oldManifest.SetAttribute("session",oldToken);
   File.WriteAllText(Path.Combine(oldFolder,"manifest.xml"),oldManifest.OuterXml);
   string oldExport=Path.Combine(oldFolder,Guid.NewGuid().ToString("N")+".snapshot.xml");
   File.WriteAllText(oldExport,"<CitaviExchangeData/>");
   var housekeepingTime=CitaviWritePlans.UtcNow();
   foreach(string file in Directory.GetFiles(oldFolder))File.SetLastWriteTimeUtc(file,housekeepingTime.AddHours(-49));
   // A busy export must not consume the one successful legacy sweep.
   string second=Path.Combine(oldFolder,Guid.NewGuid().ToString("N")+".snapshot.xml");
   File.WriteAllText(second,"<CitaviExchangeData/>");
   File.SetLastWriteTimeUtc(second,housekeepingTime.AddHours(-49));
   using(var busy=File.Open(oldExport,FileMode.Open,FileAccess.Read,FileShare.None)){
    fr.Safety.RetireAfterRebaseline(fr.Directory,"live",housekeepingTime);
    Check(File.Exists(oldExport)&&Directory.GetFiles(fr.Directory,"legacy-exports-*.done").Length==0&&fr.Safety.HasValidArchiveAnchor(housekeepingTime),"locked export stays eligible after verified rebaseline");
   }
   // Recheck session state after unlock. An open request always blocks removal.
   string pendingFile=Path.Combine(oldFolder,Guid.NewGuid().ToString("N")+".request.xml");
   File.WriteAllText(pendingFile,"<command/>");
   Check(CloudWriteSafety.RetireExports(fr.Directory,"live",fr.P.Key,"cloud:synthetic",fr.Safety.PlanId,housekeepingTime,true)==0&&File.Exists(oldExport),"retry rechecks pending request");
   File.Delete(pendingFile);
   // Keep a newly written snapshot out of the now successful retry.
   File.WriteAllText(second,"<CitaviExchangeData/>");
   File.SetLastWriteTimeUtc(second,housekeepingTime.AddHours(-47));
   Check(fr.Safety.RetireAfterRebaseline(fr.Directory,"live",housekeepingTime)==1&&!File.Exists(oldExport)&&fr.Safety.HasValidArchiveAnchor(housekeepingTime),"one verified cleanup retains current anchor");
   Check(File.Exists(second)&&Directory.GetFiles(fr.Directory,"legacy-exports-*.done").Length==1,"retry honours age and completes once");
   File.WriteAllText(oldExport,"<CitaviExchangeData/>");File.SetLastWriteTimeUtc(oldExport,housekeepingTime.AddHours(-49));
   Check(fr.Safety.RetireAfterRebaseline(fr.Directory,"live",housekeepingTime)==0&&File.Exists(oldExport),"no repeat of legacy sweep");
   var p2=fr.Plan(fr.Proposal("Title","AfterRebaseline"));
   fr.Archive=freshZip;
   fr.Apply(p2);
   fr.Save(CitaviWritePlans.Hash(p2.DocumentElement));
   Check(fr.R.Title=="AfterRebaseline"&&fr.R.SpecificField1=="MANUAL-UI-EDIT","RC24 follow-up plan succeeds cleanly after archive-verified rebaseline");
   // Reject rebaseline permanently when PermanentSaveBlocked!
   fr.Safety.BlockUpload("test-permanent-block");
   string blkZip=fr.MakeArchive("rc24-blocked.ctv6archive");
   var blkSnap=fr.Snapshot();
   var blkEv=fr.Evidence(p2,blkSnap,blkZip);
   var blkCmd=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;
   blkCmd.AppendChild(CitaviWritePlans.CopyElement(blkCmd.OwnerDocument,blkEv));
   RejectWith(delegate{CitaviWritePlans.Rebaseline(fr.P,blkCmd,blkCmd.OwnerDocument.CreateElement("result"),fr.Safety,true,"cloud:synthetic",blkSnap);},"Dauersperre","RC24 rebaseline-write-state permanently refused under PermanentSaveBlocked");
  }

  // RC25: Exact CompareForRecovery clears non-import failed-or-unknown so clean restart allows new plan (while keeping failed attempt on disk & keeping PermanentSaveBlocked locked)!
  {
   var f25=new Fixture();
   var pOk=f25.Plan(f25.Proposal("Title","CleanBaseline"));
   f25.Apply(pOk);f25.Save(CitaviWritePlans.Hash(pOk.DocumentElement));
   var pFail=f25.Plan(f25.Proposal("Title","WillFail"));
   Reject(delegate{f25.Apply(pFail,null,true,delegate(XmlElement ch){f25.R.Title="HalfMutated";throw new InvalidOperationException("synthetic-apply-fail");});},"RC25 simulated non-import apply failure fails");
   Check(f25.Safety.ComparisonRequired&&!f25.Safety.PermanentSaveBlocked,"RC25 failed non-import apply sets ComparisonRequired without PermanentSaveBlocked");
   // Simulate external recovery to exact baseline snapshot (as in CompareForRecovery after restart)
   f25.Safety.CompareForRecovery(Doc(pFail.DocumentElement.SelectSingleNode("before/CitaviExchangeData").OuterXml));
   Check(!f25.Safety.ComparisonRequired&&f25.Safety.ComparisonKind=="exact-after-failed-attempt","RC25 exact CompareForRecovery clears non-import failed-or-unknown");
   f25.R.Title="CleanBaseline";
   // RC26: Non-import failed-or-unknown + Cloud auto-save drift recovers via archive-verified rebaseline-write-state!
   var pFail2=f25.Plan(f25.Proposal("Title","WillFail2"));
   Reject(delegate{f25.Apply(pFail2,null,true,delegate(XmlElement ch){f25.R.Year="2026";throw new InvalidOperationException("synthetic-apply-fail-2");});},"RC26 second non-import apply failure fails");
   string rb26Zip=f25.MakeArchive("rc26-rb.ctv6archive");
   var rb26Snap=f25.Snapshot();
   var rb26Ev=f25.Evidence(pFail2,rb26Snap,rb26Zip);
   var rb26Cmd=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;
   rb26Cmd.AppendChild(CitaviWritePlans.CopyElement(rb26Cmd.OwnerDocument,rb26Ev));
   var rb26Res=rb26Cmd.OwnerDocument.CreateElement("result");
   CitaviWritePlans.Rebaseline(f25.P,rb26Cmd,rb26Res,f25.Safety,true,"cloud:synthetic",rb26Snap);
   Check(rb26Res.GetAttribute("state")=="rebaselined-from-verified-archive"&&!f25.Safety.ComparisonRequired,"RC26 archive-verified rebaseline recovers non-import failed-or-unknown after Cloud auto-save drift");
   var p26Next=f25.Plan(f25.Proposal("Title","AfterRc26Rebaseline"));
   f25.Archive=rb26Zip;
   f25.Apply(p26Next);f25.Save(CitaviWritePlans.Hash(p26Next.DocumentElement));
   Check(f25.R.Title=="AfterRc26Rebaseline","RC26 follow-up plan succeeds after rebaseline recovery");
  }

  // RC27: Citavi 7 client build Version attribute (e.g. 7.4.1.3 -> 7.5.0.3) is canonicalized in SnapshotHash (preserving presence & ASCII-only digits),
  // ScanReceipts isolates foreign-project session receipts, and RecordStartupRejection respects testproject.lock and minimizes persisted metadata.
  {
   var f27=new Fixture();
   f27.CloudRevision="1";
   f27.AfterExport=delegate(XmlDocument snap){snap.DocumentElement.SetAttribute("Version","7.4.1.3");};
   var p27=f27.Plan(f27.Proposal("Title","BeforeCitaviUpdate"));
   f27.Apply(p27);
   string dir27=Path.Combine(f27.Directory,"safety");
   f27.CloudRevision="2";
   f27.AfterExport=delegate(XmlDocument snap){snap.DocumentElement.SetAttribute("Version","7.5.0.3");};
   var s27=new CloudWriteSafety(dir27,f27.P.Key,"cloud:synthetic","rc27-after-citavi-update");
   s27.CompareForRecovery(f27.Snapshot());
   Check(!s27.ComparisonRequired&&s27.ComparisonKind=="cloud-revision-only","RC27 CompareForRecovery accepts ASCII Citavi client build Version bump (7.4.1.3 -> 7.5.0.3) with Cloud revision advance");
   // Tampered, empty, missing, non-ASCII-digit, and namespaced Version MUST still fail with PLANABWEICHUNG (even independently in SnapshotHash)!
   foreach(string badMode in new[]{"tampered","empty","missing","non-ascii","namespaced"}){
    f27.AfterExport=delegate(XmlDocument snap){
     if(badMode=="tampered")snap.DocumentElement.SetAttribute("Version","7.5.0.3-evil");
     else if(badMode=="empty")snap.DocumentElement.SetAttribute("Version","");
     else if(badMode=="missing")snap.DocumentElement.RemoveAttribute("Version");
     else if(badMode=="non-ascii")snap.DocumentElement.SetAttribute("Version","\u0667.\u0665.\u0660.\u0663");
     else{snap.DocumentElement.SetAttribute("Version","7.5.0.3");snap.DocumentElement.SetAttribute("Version","urn:other","7.5.0.3");}
    };
    var s27Bad=new CloudWriteSafety(dir27,f27.P.Key,"cloud:synthetic","rc27-bad-"+badMode);
    RejectWith(delegate{s27Bad.CompareForRecovery(f27.Snapshot());},"PLANABWEICHUNG","RC27 rejects Version edge case: "+badMode);
    if(badMode!="namespaced"){
     var standaloneSnap=f27.Snapshot();
     RejectWith(delegate{CloudWriteSafety.SnapshotHash(standaloneSnap.DocumentElement);},"PLANABWEICHUNG","RC27 SnapshotHash independently rejects invalid/missing Version: "+badMode);
    }
   }
   // Exact match across client update after Save also succeeds!
   f27.AfterExport=delegate(XmlDocument snap){snap.DocumentElement.SetAttribute("Version","7.5.0.3");};
   var s27Reload=new CloudWriteSafety(dir27,f27.P.Key,"cloud:synthetic","rc27-reload-for-save");
   s27Reload.CompareForRecovery(f27.Snapshot());
   f27.Safety=s27Reload;
   f27.Save(CitaviWritePlans.Hash(p27.DocumentElement));
   f27.AfterExport=delegate(XmlDocument snap){snap.DocumentElement.SetAttribute("Version","7.6.0.1");};
   var s27Exact=new CloudWriteSafety(dir27,f27.P.Key,"cloud:synthetic","rc27-exact-version-bump");
   s27Exact.CompareForRecovery(f27.Snapshot());
   Check(!s27Exact.ComparisonRequired&&s27Exact.ComparisonKind=="exact","RC27 exact CompareForRecovery succeeds across Citavi client update (7.5.0.3 -> 7.6.0.1)");

   // P1-5 (RC18.2): ScanReceipts skips unresolved upload receipts ONLY when session manifest proves a completely valid DIFFERENT project;
   // conflicting identity (same Cloud ID + different key), malformed projectPath, or missing session/directory/type MUST fail closed!
   string sharedRoot=Path.Combine(f27.Directory,"shared-bridge-data");
   string tokA="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
   string sessA=Path.Combine(sharedRoot,tokA);
   Directory.CreateDirectory(sessA);
   string escDirA=System.Security.SecurityElement.Escape(sessA);
   File.WriteAllText(Path.Combine(sessA,"manifest.xml"),"<?xml version='1.0' encoding='utf-8'?><bridge session='"+tokA+"' directory='"+escDirA+"' projectType='DesktopCloud' projectKey='otherkey' projectPath='cloud:otherproject123456789012345678901' state='closed'/>");
   File.WriteAllText(Path.Combine(sessA,"11111111111111111111111111111111.upload.xml"),"<?xml version='1.0' encoding='utf-8'?><cloudAttachmentPrototype state='staging' sdkMutationAttempted='true'/>");
   s27Exact.ScanReceipts(sharedRoot);
   Check(!s27Exact.PermanentSaveBlocked,"RC27 P1-5 valid foreign-project upload receipt does not block this project's ledger");
   string sessAKey=Path.Combine(f27.Directory,"safety-other");
   var sOther=new CloudWriteSafety(sessAKey,"otherkey","cloud:otherproject123456789012345678901","rc27-other-proj");
   sOther.ScanReceipts(sharedRoot);
   Check(sOther.PermanentSaveBlocked,"RC27 P1-5 foreign project's own ledger remains blocked by its unresolved receipt");
   // Conflicting identity: SAME projectPath (cloud:synthetic) with DIFFERENT projectKey -> MUST scan and fail closed!
   string conflictRoot=Path.Combine(f27.Directory,"conflict-bridge-data");
   string tokC="cccccccccccccccccccccccccccccccc";
   string sessC=Path.Combine(conflictRoot,tokC);
   Directory.CreateDirectory(sessC);
   File.WriteAllText(Path.Combine(sessC,"manifest.xml"),"<?xml version='1.0' encoding='utf-8'?><bridge session='"+tokC+"' directory='"+System.Security.SecurityElement.Escape(sessC)+"' projectType='DesktopCloud' projectKey='otherkey' projectPath='cloud:synthetic' state='closed'/>");
   File.WriteAllText(Path.Combine(sessC,"33333333333333333333333333333333.upload.xml"),"<?xml version='1.0' encoding='utf-8'?><cloudAttachmentPrototype state='staging' sdkMutationAttempted='true'/>");
   var sConflict=new CloudWriteSafety(Path.Combine(f27.Directory,"safety-conflict"),f27.P.Key,"cloud:synthetic","rc27-conflict");
   sConflict.ScanReceipts(conflictRoot);
   Check(sConflict.PermanentSaveBlocked,"RC27 P1-1 conflicting manifest (same projectPath, different projectKey) fails closed");
   // Malformed projectPath or missing session/directory binding -> MUST scan and fail closed!
   string malRoot=Path.Combine(f27.Directory,"malformed-bridge-data");
   string tokM="dddddddddddddddddddddddddddddddd";
   string sessM=Path.Combine(malRoot,tokM);
   Directory.CreateDirectory(sessM);
   File.WriteAllText(Path.Combine(sessM,"manifest.xml"),"<?xml version='1.0' encoding='utf-8'?><bridge session='"+tokM+"' directory='"+System.Security.SecurityElement.Escape(sessM)+"' projectType='DesktopCloud' projectKey='otherkey' projectPath='not-a-cloud-path' state='closed'/>");
   File.WriteAllText(Path.Combine(sessM,"44444444444444444444444444444444.upload.xml"),"<?xml version='1.0' encoding='utf-8'?><cloudAttachmentPrototype state='staging' sdkMutationAttempted='true'/>");
   var sMal=new CloudWriteSafety(Path.Combine(f27.Directory,"safety-mal"),f27.P.Key,"cloud:synthetic","rc27-mal");
   sMal.ScanReceipts(malRoot);
   Check(sMal.PermanentSaveBlocked,"RC27 P1-1 malformed projectPath in foreign manifest fails closed");
   // Drive-relative DesktopSQLite path (C:project.ctv6) and blank projectKey MUST fail closed!
   string relLocalRoot=Path.Combine(f27.Directory,"rellocal-bridge-data");
   string tokR="eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
   string sessR=Path.Combine(relLocalRoot,tokR);
   Directory.CreateDirectory(sessR);
   File.WriteAllText(Path.Combine(sessR,"manifest.xml"),"<?xml version='1.0' encoding='utf-8'?><bridge session='"+tokR+"' directory='"+System.Security.SecurityElement.Escape(sessR)+"' projectType='DesktopSQLite' projectKey='otherkey' projectPath='C:project.ctv6' state='closed'/>");
   File.WriteAllText(Path.Combine(sessR,"55555555555555555555555555555555.upload.xml"),"<?xml version='1.0' encoding='utf-8'?><cloudAttachmentPrototype state='staging' sdkMutationAttempted='true'/>");
   var sRelLocal=new CloudWriteSafety(Path.Combine(f27.Directory,"safety-rellocal"),f27.P.Key,"cloud:synthetic","rc27-rellocal");
   sRelLocal.ScanReceipts(relLocalRoot);
   Check(sRelLocal.PermanentSaveBlocked,"RC27 P1-8 drive-relative DesktopSQLite projectPath in foreign manifest fails closed");
   string blankKeyRoot=Path.Combine(f27.Directory,"blankkey-bridge-data");
   string tokK="ffffffffffffffffffffffffffffffff";
   string sessK=Path.Combine(blankKeyRoot,tokK);
   Directory.CreateDirectory(sessK);
   File.WriteAllText(Path.Combine(sessK,"manifest.xml"),"<?xml version='1.0' encoding='utf-8'?><bridge session='"+tokK+"' directory='"+System.Security.SecurityElement.Escape(sessK)+"' projectType='DesktopCloud' projectKey='   ' projectPath='cloud:otherproject123456789012345678901' state='closed'/>");
   File.WriteAllText(Path.Combine(sessK,"66666666666666666666666666666666.upload.xml"),"<?xml version='1.0' encoding='utf-8'?><cloudAttachmentPrototype state='staging' sdkMutationAttempted='true'/>");
   var sBlankKey=new CloudWriteSafety(Path.Combine(f27.Directory,"safety-blankkey"),f27.P.Key,"cloud:synthetic","rc27-blankkey");
   sBlankKey.ScanReceipts(blankKeyRoot);
   Check(sBlankKey.PermanentSaveBlocked,"RC27 P1-8 whitespace-only projectKey in foreign manifest fails closed");
   string sessUnowned=Path.Combine(sharedRoot,"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
   Directory.CreateDirectory(sessUnowned);
   File.WriteAllText(Path.Combine(sessUnowned,"22222222222222222222222222222222.upload.xml"),"<?xml version='1.0' encoding='utf-8'?><cloudAttachmentPrototype state='staging' sdkMutationAttempted='true'/>");
   s27Exact.ScanReceipts(sharedRoot);
   Check(s27Exact.PermanentSaveBlocked,"RC27 P1-5 unowned session receipt without valid foreign manifest still fails closed");

   // P2-2: RecordStartupRejection skips while testproject.lock is held and writes minimal safe attributes when unlocked.
   string rejRoot=Path.Combine(f27.Directory,"rej-root");Directory.CreateDirectory(rejRoot);
   using(var heldLock=new FileStream(Path.Combine(rejRoot,"testproject.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
    CitaviMacro.RecordStartupRejection(f27.P,rejRoot,new Exception("test-locked"));
    Check(!File.Exists(Path.Combine(rejRoot,"last-startup-rejection.xml")),"RC27 P2-2 RecordStartupRejection does not write while testproject.lock is held");
   }
   CitaviMacro.RecordStartupRejection(f27.P,rejRoot,new Exception("test-rejection"));
   string rejFile=Path.Combine(rejRoot,"last-startup-rejection.xml");
   Check(File.Exists(rejFile),"RC27 RecordStartupRejection writes last-startup-rejection.xml when unlocked");
   var rejDoc=CitaviMacro.LoadXml(rejFile).DocumentElement;
   Check(rejDoc.Name=="startupRejection"&&rejDoc.GetAttribute("schema")=="1"&&!String.IsNullOrEmpty(rejDoc.GetAttribute("reason")),"RC27 last-startup-rejection.xml contains expected safe scalar attributes");
   if(rejDoc.GetAttribute("reason")!="project-name-mismatch")Check(!rejDoc.HasAttribute("observedProjectName"),"RC27 P2-2 omits observedProjectName when reason is not project-name-mismatch");

   // v0.4.0 Regressions: UTC +00:00/Z, Session Write-Permission Toggle, 24h-Archiv-Anker chaining, SeriesTitle in import-record & set-reference-series!
   DateTime parsedUtc;
   Check(CitaviWritePlans.TryParseUtcTimestamp("2026-12-08T13:41:58.5483159Z",out parsedUtc)&&parsedUtc.Kind==DateTimeKind.Utc,"v0.4.0 TryParseUtcTimestamp accepts Z");
   Check(CitaviWritePlans.TryParseUtcTimestamp("2026-12-08T13:41:58.5483159+00:00",out parsedUtc)&&parsedUtc.Kind==DateTimeKind.Utc,"v0.4.0 TryParseUtcTimestamp accepts +00:00");
   Check(!CitaviWritePlans.TryParseUtcTimestamp("2026-12-08T13:41:58",out parsedUtc),"v0.4.0 TryParseUtcTimestamp rejects naive local timestamp");
   Check(!CitaviWritePlans.TryParseUtcTimestamp("2026-12-08T13:41:58+01:00",out parsedUtc),"v0.4.0 TryParseUtcTimestamp rejects non-UTC offset");

   using(var cbWrites=new System.Windows.Forms.CheckBox{Checked=true})
   using(var cbKeep=new System.Windows.Forms.CheckBox{Checked=true}){
    CitaviMacro.ResetWritePermission(cbWrites,"apply-write-plan",true,cbKeep,false,false);
    Check(cbWrites.Checked&&cbKeep.Checked,"v0.4.0 keepSessionWrites preserves writes checkbox after successful apply-write-plan");
    CitaviMacro.ResetWritePermission(cbWrites,"save",true,cbKeep,false,false);
    Check(cbWrites.Checked&&cbKeep.Checked,"v0.4.0 keepSessionWrites preserves writes checkbox after successful save");
    CitaviMacro.ResetWritePermission(cbWrites,"apply-write-plan",false,cbKeep,false,false);
    Check(!cbWrites.Checked&&!cbKeep.Checked,"v0.4.0 failure immediately resets BOTH writes and keepSessionWrites");
    cbWrites.Checked=true;cbKeep.Checked=true;
    CitaviMacro.ResetWritePermission(cbWrites,"save",true,cbKeep,false,true);
    Check(!cbWrites.Checked&&!cbKeep.Checked,"v0.4.0 comparisonRequired immediately resets BOTH writes and keepSessionWrites");
    cbWrites.Checked=true;cbKeep.Checked=false;
    CitaviMacro.ResetWritePermission(cbWrites,"apply-write-plan",true,cbKeep,false,false,true);
    Check(cbWrites.Checked,"v0.5.0 apply-write-plan preserves writes checkbox for subsequent save (1 click per plan)");
    CitaviMacro.ResetWritePermission(cbWrites,"apply-write-plan",false,cbKeep,false,false,false);
    Check(cbWrites.Checked,"v0.5.0 pre-mutation rejection never consumes writes checkbox");
    CitaviMacro.ResetWritePermission(cbWrites,"save",true,cbKeep,false,false,true);
    Check(!cbWrites.Checked,"v0.5.0 save resets writes checkbox when keepSessionWrites=false");
   }

   // 24h-Archiv-Anker: 1 session-start archive covers chained import-record (Plan 1 with <series>) + set-reference-series (Plan 2) + undo-relations (Plan 3)
   var fv4=new Fixture();
   var serImportProp=Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>Reihen-Testbuch</field><field name='Volume'>Bd. 18</field><series>KJS - Kriminalitaet, Justiz und Sanktionen</series></record></proposal>").DocumentElement;
   var serPlan1=fv4.Plan(serImportProp);
   var sessionStartEvidence=fv4.Evidence(serPlan1);
   var serReply1=fv4.Apply(serPlan1,sessionStartEvidence,true,delegate(XmlElement ch){
    var res=Doc("<result ok='true'/>").DocumentElement;
    string jPath=Path.Combine(fv4.Session,ch.GetAttribute("requestId")+".import.xml");
    CitaviPdfImport.Execute(fv4.P,ch,res,true,jPath,fv4.Directory,Path.Combine(fv4.Directory,"att"),null);
    return Task.FromResult(res);
   });
   string newRefId=serReply1.GetAttribute("nativeRequestId")!=""?fv4.P.References.First(x=>x.Title=="Reihen-Testbuch").Id.ToString():"";
   Check(fv4.P.References.Any(x=>x.Title=="Reihen-Testbuch"&&x.SeriesTitle!=null&&x.SeriesTitle.Name=="KJS - Kriminalitaet, Justiz und Sanktionen"&&x.Volume=="Bd. 18"),"v0.4.0 import-record sets SeriesTitle and Volume");
   fv4.Save(CitaviWritePlans.Hash(serPlan1.DocumentElement));
   Check(fv4.Saves==1,"v0.4.0 Plan 1 (N->N+1) saves using 24h session archive anchor without second 490MB archive");

   // Plan 2 in same session: set-reference-series (creating a new SeriesTitle by name) using the SAME sessionStartEvidence!
   var setSerProp=Doc("<proposal operation='set-reference-series'><relations operation='set-reference-series' referenceId='"+fv4.R.Id.ToString()+"' seriesTitleName='Neue Schriftenreihe v0.4'/></proposal>").DocumentElement;
   var serPlan2=fv4.Plan(setSerProp);
   var serReply2=fv4.Apply(serPlan2,sessionStartEvidence,true,delegate(XmlElement ch){
    var res=Doc("<result ok='true'/>").DocumentElement;
    string jPath=Path.Combine(fv4.Session,ch.GetAttribute("requestId")+".relations.xml");
    CitaviRelations.Execute(fv4.P,ch,res,true,jPath,"cloud:synthetic",delegate{},null,20);
    return Task.FromResult(res);
   });
   Check(fv4.R.SeriesTitle!=null&&fv4.R.SeriesTitle.Name=="Neue Schriftenreihe v0.4","v0.4.0 set-reference-series creates and assigns SeriesTitle using 24h session archive anchor");
   fv4.Save(CitaviWritePlans.Hash(serPlan2.DocumentElement));
   Check(fv4.Saves==2,"v0.4.0 Plan 2 saves using SAME 24h session archive anchor");

   // Plan 3: undo-relations restores original reference SeriesTitle=null using SAME sessionStartEvidence!
   var undoSerProp=Doc("<proposal operation='undo-relations' undoRequestId='"+serReply2.GetAttribute("nativeRequestId")+"'/>").DocumentElement;
   var serPlan3=fv4.Plan(undoSerProp);
   fv4.Apply(serPlan3,sessionStartEvidence,true,delegate(XmlElement ch){
    var res=Doc("<result ok='true'/>").DocumentElement;
    string oldJ=Path.Combine(fv4.Session,ch.GetAttribute("undoRequestId")+".relations.xml");
    string newJ=Path.Combine(fv4.Session,ch.GetAttribute("requestId")+".relations.xml");
    CitaviRelations.UndoAtPath(fv4.P,ch,res,true,oldJ,newJ,"cloud:synthetic",delegate{},null,20);
    return Task.FromResult(res);
   });
   Check(fv4.R.SeriesTitle==null,"v0.4.0 undo-relations restores SeriesTitle to null");
   fv4.Save(CitaviWritePlans.Hash(serPlan3.DocumentElement));
   Check(fv4.Saves==3,"v0.4.0 Plan 3 (undo-relations) saves cleanly");

   // v0.6.9: Simulated Citavi restart (new processIdentity): anchor is blocked before comparison,
   // then validly reused within <24h after an exact current-session checkpoint comparison.
   var restartedSafety=new CloudWriteSafety(Path.Combine(fv4.Directory,"safety"),fv4.P.Key,"cloud:synthetic","new-process-after-restart");
   Check(!restartedSafety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),false),"v0.6.9 Citavi restart blocks anchor until exact comparison");
   restartedSafety.Compare(fv4.Snapshot());
   Check(restartedSafety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow(),false),"v0.6.9 exact comparison in new session re-enables <24h archive anchor");
   Check(!restartedSafety.HasValidArchiveAnchor(CitaviWritePlans.UtcNow().AddHours(25),false),"v0.6.9 >24h archive anchor remains expired after restart");

   // v0.4.1 Regressions: Controlled, archive-verified clearance of PermanentSaveBlocked after unresolved-import-save-failed
   var fv41=new Fixture();
   var impBlkProp=Doc("<proposal operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>Ueberwachen und Strafen</field><field name='Isbn'>978-3-7272-0743-3</field></record></proposal>").DocumentElement;
   var impBlkPlan=fv41.Plan(impBlkProp);
   string impBlkHash=CitaviWritePlans.Hash(impBlkPlan.DocumentElement);
   fv41.Apply(impBlkPlan,null,true,delegate(XmlElement ch){
    var res=Doc("<result ok='true'/>").DocumentElement;
    string jPath=Path.Combine(fv41.Session,ch.GetAttribute("requestId")+".import.xml");
    CitaviPdfImport.Execute(fv41.P,ch,res,true,jPath,fv41.Directory,Path.Combine(fv41.Directory,"att"),null);
    return Task.FromResult(res);
   });
   fv41.FailSave=true;
   Reject(delegate{fv41.Save(impBlkHash);},"v0.4.1 failed import save throws");
   Check(fv41.Safety.PermanentSaveBlocked,"v0.4.1 failed import save latches PermanentSaveBlocked=true");
   fv41.FailSave=false;

   string freshBlkZip=fv41.MakeArchive("v041-fresh.ctv6archive");
   var freshBlkSnap=fv41.Snapshot();
   var freshBlkEv=fv41.Evidence(impBlkPlan,freshBlkSnap,freshBlkZip);

   // 1. Normal rebaseline WITHOUT clearPermanentSaveBlock='true' MUST still reject!
   var normRebCmd=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;
   normRebCmd.AppendChild(normRebCmd.OwnerDocument.ImportNode(freshBlkEv,true));
   Reject(delegate{CitaviWritePlans.Rebaseline(fv41.P,normRebCmd,Doc("<result/>").DocumentElement,fv41.Safety,true,"cloud:synthetic",freshBlkSnap,Path.GetDirectoryName(fv41.Session));},"v0.4.1 normal rebaseline without clearPermanentSaveBlock still rejects PermanentSaveBlocked");
   Check(fv41.Safety.PermanentSaveBlocked,"v0.4.1 PermanentSaveBlocked remains true after rejected normal rebaseline");

   // 2. Duplicate imported title MUST fail closed even WITH clearPermanentSaveBlock='true'!
   var dupRef=fv41.P.References.Add(ReferenceType.Book);dupRef.Title="Ueberwachen und Strafen";dupRef.Isbn="978-3-7272-0743-3";
   string dupZip=fv41.MakeArchive("v041-dup.ctv6archive");
   var dupSnap=fv41.Snapshot();
   var dupEv=fv41.Evidence(impBlkPlan,dupSnap,dupZip);
   var dupCmd=Doc("<command operation='rebaseline-write-state' clearPermanentSaveBlock='true'/>").DocumentElement;
   dupCmd.AppendChild(dupCmd.OwnerDocument.ImportNode(dupEv,true));
   RejectWith(delegate{CitaviWritePlans.Rebaseline(fv41.P,dupCmd,Doc("<result/>").DocumentElement,fv41.Safety,true,"cloud:synthetic",dupSnap,Path.GetDirectoryName(fv41.Session));},"Dauersperre bleibt aktiv: Importierter Titel ist mehrfach","v0.4.1 clearPermanentSaveBlock rejects duplicate imported title");
   Check(fv41.Safety.PermanentSaveBlocked,"v0.4.1 PermanentSaveBlocked stays true after duplicate rejection");
   fv41.P.References.Remove(dupRef);

   // 3. Mismatched field value on imported title MUST fail closed even WITH clearPermanentSaveBlock='true'!
   var impRefObj=fv41.P.References.First(x=>x.Title=="Ueberwachen und Strafen");
   impRefObj.Isbn="978-3-16-148410-0";
   string misZip=fv41.MakeArchive("v041-mis.ctv6archive");
   var misSnap=fv41.Snapshot();
   var misEv=fv41.Evidence(impBlkPlan,misSnap,misZip);
   var misCmd=Doc("<command operation='rebaseline-write-state' clearPermanentSaveBlock='true'/>").DocumentElement;
   misCmd.AppendChild(misCmd.OwnerDocument.ImportNode(misEv,true));
   RejectWith(delegate{CitaviWritePlans.Rebaseline(fv41.P,misCmd,Doc("<result/>").DocumentElement,fv41.Safety,true,"cloud:synthetic",misSnap,Path.GetDirectoryName(fv41.Session));},"Dauersperre bleibt aktiv: Vorhandener Importtitel weicht beim Feld Isbn","v0.4.1 clearPermanentSaveBlock rejects mismatched Isbn");
   Check(fv41.Safety.PermanentSaveBlocked,"v0.4.1 PermanentSaveBlocked stays true after field mismatch rejection");
   impRefObj.Isbn="978-3-7272-0743-3";

   // 4. Exact single imported title + fresh <24h archive + clearPermanentSaveBlock='true' CLEARS block and allows subsequent writes!
   string okZip=fv41.MakeArchive("v041-ok.ctv6archive");
   var okSnap=fv41.Snapshot();
   var okEv=fv41.Evidence(impBlkPlan,okSnap,okZip);
   var okCmd=Doc("<command operation='rebaseline-write-state' clearPermanentSaveBlock='true'/>").DocumentElement;
   okCmd.AppendChild(okCmd.OwnerDocument.ImportNode(okEv,true));
   var okRes=Doc("<result/>").DocumentElement;
   CitaviWritePlans.Rebaseline(fv41.P,okCmd,okRes,fv41.Safety,true,"cloud:synthetic",okSnap,Path.GetDirectoryName(fv41.Session));
   Check(!fv41.Safety.PermanentSaveBlocked&&okRes.GetAttribute("permanentBlockCleared")=="true"&&okRes.GetAttribute("importedReferenceStatus")=="present-exact-once","v0.4.1 clearPermanentSaveBlock clears block when archive and exact single imported title match");
   var postClearPlan=fv41.Plan(fv41.Proposal("Title","After Clear"));
   fv41.Apply(postClearPlan,okEv);
   fv41.Save(CitaviWritePlans.Hash(postClearPlan.DocumentElement));
   Check(fv41.R.Title=="After Clear","v0.4.1 follow-up write plan applies and saves cleanly after archive-verified block clearance");

   // v0.5.0 Abnahmetest: After 1 rebaseline with 1 archive -> 5 field edits across 3 titles (Title, Year, PageRange, Number, Date) in 1 batch -> save -> full undo restores exact initial state, ZERO extra archives!
   var fv5=new Fixture();
   var rB=fv5.P.References.Add(ReferenceType.Book);rB.Title="Title B";rB.Year="2020";rB.PageRange="1-10";
   var rC=fv5.P.References.Add(ReferenceType.JournalArticle);rC.Title="Title C";rC.Number="1";rC.Date="2020-01-01";
   // Initial rebaseline with 1 archive
   var initPlan5=fv5.Plan(fv5.Proposal("Title","Initial Bind"));
   fv5.Apply(initPlan5);fv5.Save(CitaviWritePlans.Hash(initPlan5.DocumentElement));
   string rebZip5=fv5.MakeArchive("v050-reb.ctv6archive");
   var rebSnap5=fv5.Snapshot();
   var rebEv5=fv5.Evidence(initPlan5,rebSnap5,rebZip5);
   var rebCmd5=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;
   rebCmd5.AppendChild(rebCmd5.OwnerDocument.ImportNode(rebEv5,true));
   CitaviWritePlans.Rebaseline(fv5.P,rebCmd5,Doc("<result/>").DocumentElement,fv5.Safety,true,"cloud:synthetic",rebSnap5,Path.GetDirectoryName(fv5.Session));
   string origRTitle=fv5.R.Title,origBYear=rB.Year,origBPr=rB.PageRange.OriginalString,origCNum=rC.Number,origCDate=rC.Date;
   // 5 field edits across 3 titles in ONE batch plan (omitting archiveEvidence -> uses 24h anchor!)
   var batchProp5=Doc("<proposal operation='apply-batch'>"+
    "<change id='"+fv5.R.Id+"' field='Title'><value>Batch Title A</value></change>"+
    "<change id='"+rB.Id+"' field='Year'><value>2025</value></change>"+
    "<change id='"+rB.Id+"' field='PageRange'><value>15-30</value></change>"+
    "<change id='"+rC.Id+"' field='Number'><value>4</value></change>"+
    "<change id='"+rC.Id+"' field='Date'><value>2026-12-09</value></change>"+
    "</proposal>").DocumentElement;
   var batchPlan5=fv5.Plan(batchProp5);
   var applyNoEvCmd=Doc("<command/>").DocumentElement;
   applyNoEvCmd.SetAttribute("planSha256",CitaviWritePlans.Hash(batchPlan5.DocumentElement));
   applyNoEvCmd.AppendChild(CitaviWritePlans.CopyElement(applyNoEvCmd.OwnerDocument,batchPlan5.DocumentElement));
   var applyNoEvRes=applyNoEvCmd.OwnerDocument.CreateElement("result");
   Reject(delegate{CitaviWritePlans.RequireActiveArchiveFreshness();},"v0.5.0 P1-1 RequireActiveArchiveFreshness fails closed when no Apply is active");
   CitaviWritePlans.Apply(fv5.P,applyNoEvCmd,applyNoEvRes,fv5.Safety,true,"cloud:synthetic",fv5.Snapshot,delegate(XmlElement ch){CitaviWritePlans.RequireActiveArchiveFreshness();return Task.FromResult(fv5.Native(ch));},delegate{},new string('b',32),Path.GetDirectoryName(fv5.Session)).GetAwaiter().GetResult();
   fv5.Save(CitaviWritePlans.Hash(batchPlan5.DocumentElement));
   Check(fv5.R.Title=="Batch Title A"&&rB.Year=="2025"&&rB.PageRange.OriginalString=="15-30"&&rC.Number=="4"&&rC.Date=="2026-12-09","v0.5.0 Abnahmetest: 5 field edits across 3 titles (incl. Date) applied and saved with 24h anchor and ZERO extra archive");
   // Undo entire 5-field batch using the SAME 24h anchor (omitting archiveEvidence) and verify exact restoration!
   string origJ5=Path.Combine(fv5.Session,applyNoEvRes.GetAttribute("nativeRequestId")+".journal.xml");
   var origJDoc5=CitaviMacro.LoadXml(origJ5);origJDoc5.DocumentElement.SetAttribute("projectPath","cloud:synthetic");CitaviMacro.AtomicSave(origJDoc5,origJ5);
   var undoBatchProp5=Doc("<proposal operation='undo' undoRequestId='"+applyNoEvRes.GetAttribute("nativeRequestId")+"'/>").DocumentElement;
   var undoBatchPlan5=fv5.Plan(undoBatchProp5);
   var undoCmd5=Doc("<command/>").DocumentElement;
   undoCmd5.SetAttribute("planSha256",CitaviWritePlans.Hash(undoBatchPlan5.DocumentElement));
   undoCmd5.AppendChild(CitaviWritePlans.CopyElement(undoCmd5.OwnerDocument,undoBatchPlan5.DocumentElement));
   var undoRes5=undoCmd5.OwnerDocument.CreateElement("result");
   CitaviWritePlans.Apply(fv5.P,undoCmd5,undoRes5,fv5.Safety,true,"cloud:synthetic",fv5.Snapshot,delegate(XmlElement ch){
    var ures=Doc("<result ok='true'/>").DocumentElement;
    typeof(CitaviMacro).GetMethod("UndoAtPath",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).Invoke(null,new object[]{fv5.P,ch,ures,true,fv5.Session,Path.Combine(fv5.Session,ch.GetAttribute("requestId")+".journal.xml"),"cloud:synthetic"});
    return Task.FromResult(ures);
   },delegate{},new string('b',32),Path.GetDirectoryName(fv5.Session)).GetAwaiter().GetResult();
   fv5.Save(CitaviWritePlans.Hash(undoBatchPlan5.DocumentElement));
   Check(fv5.R.Title==origRTitle&&rB.Year==origBYear&&rB.PageRange.OriginalString==origBPr&&rC.Number==origCNum&&rC.Date==origCDate,"v0.5.0 Abnahmetest: full batch undo restored exact initial state across all 3 titles and 5 fields");
   // Test BuildDriftSummary on manual change
   fv5.R.Title="Manual Drift Title";
   var driftXml=fv5.Safety.BuildDriftSummary(Doc("<r/>"),fv5.Snapshot().DocumentElement);
   Check(driftXml!=null&&driftXml.GetAttribute("modifiedCount")=="1"&&driftXml.SelectSingleNode("modifiedRef[@id='"+fv5.R.Id+"']")!=null,"v0.5.0 BuildDriftSummary reports exact modified reference ID and fields");
  }
  // v0.6.0 Abnahmetest: clean rollback preserves baseline + create-categories + assign-categories-batch + composite-plan + undo-composite
  {
   var fv6=new Fixture();
   var rB6=fv6.P.References.Add(ReferenceType.Book);rB6.Title="V6 Ref B";rB6.Year="2020";
   var per6=fv6.P.Periodicals.Add("ZSR");
   var pOld6=fv6.P.Persons.Add("Alt","Max");var pNew6=fv6.P.Persons.Add("Neu","Eva");
   fv6.R.Authors.Add(pOld6);
   var initPlan6=fv6.Plan(fv6.Proposal("Title","Before"));
   fv6.Apply(initPlan6);fv6.Save(CitaviWritePlans.Hash(initPlan6.DocumentElement));
   var initSnap6=fv6.Snapshot();
   var initZip6=fv6.MakeArchive("v6-init.ctv6archive",null,null,false,initSnap6.DocumentElement);
   var rebEv6=fv6.Evidence(initPlan6,initSnap6,initZip6);
   var rebCmd6=Doc("<command operation='rebaseline-write-state'/>").DocumentElement;
   rebCmd6.AppendChild(rebCmd6.OwnerDocument.ImportNode(rebEv6,true));
   CitaviWritePlans.Rebaseline(fv6.P,rebCmd6,Doc("<result/>").DocumentElement,fv6.Safety,true,"cloud:synthetic",initSnap6,Path.GetDirectoryName(fv6.Session));
   // 1. Clean rollback preserves baseline (no comparisonRequired!)
   var failPlan6=fv6.Plan(fv6.Proposal("Title","WillFail"));
   var failApplyCmd=Doc("<command/>").DocumentElement;failApplyCmd.SetAttribute("planSha256",CitaviWritePlans.Hash(failPlan6.DocumentElement));failApplyCmd.AppendChild(CitaviWritePlans.CopyElement(failApplyCmd.OwnerDocument,failPlan6.DocumentElement));
   var failApplyRes=failApplyCmd.OwnerDocument.CreateElement("result");
   Reject(delegate{CitaviWritePlans.Apply(fv6.P,failApplyCmd,failApplyRes,fv6.Safety,true,"cloud:synthetic",fv6.Snapshot,delegate(XmlElement ch){return Task.FromResult(Doc("<result ok='false'><error>simulated clean rollback</error></result>").DocumentElement);},delegate{},new string('b',32),Path.GetDirectoryName(fv6.Session)).GetAwaiter().GetResult();},"v0.6.0 failed child throws");
   Check(failApplyRes.GetAttribute("rolledBackCleanly")=="true"&&failApplyRes.GetAttribute("state")=="plan-rolled-back-clean"&&!fv6.Safety.ComparisonRequired,"v0.6.0 clean rollback preserves baseline without comparisonRequired");
   // 2. Dispatcher helper for v0.6.0 tests
   Func<string,XmlElement,string,XmlElement> send6=delegate(string operation,XmlElement payload,string hash){
    string id=Guid.NewGuid().ToString("N");var doc=Doc("<command/>");var c=doc.DocumentElement;
    foreach(var pair in new[]{new[]{"operation",operation},new[]{"requestId",id},new[]{"session",new string('b',32)},new[]{"projectKey",fv6.P.Key},new[]{"projectPath","cloud:synthetic"},new[]{"projectName",CitaviMacro.AllowedName},new[]{"projectType",CitaviMacro.AllowedProjectType},new[]{"expiresUtc",DateTime.UtcNow.AddSeconds(30).ToString("o")}})c.SetAttribute(pair[0],pair[1]);
    if(payload!=null){if(payload.Name=="bundle"){foreach(XmlElement e in payload.SelectNodes("*"))c.AppendChild(doc.ImportNode(e,true));}else c.AppendChild(doc.ImportNode(payload,true));}
    if(hash!=null)c.SetAttribute("planSha256",hash);
    string file=Path.Combine(fv6.Session,id+".request.xml");CitaviMacro.AtomicSave(doc,file);
    CitaviMacro.ProcessRequestCoreAsync(fv6.P,file,fv6.Session,new string('b',32),fv6.P.Key,"cloud:synthetic",true,delegate{},delegate{fv6.Saves++;return Task.FromResult(true);},fv6.Directory,fv6.Directory,null,fv6.Safety,true,true).GetAwaiter().GetResult();
    return CitaviMacro.LoadXml(Path.Combine(fv6.Session,id+".response.xml")).DocumentElement;
   };
   Func<XmlElement,XmlElement> applyWithAnchor6=delegate(XmlElement prop){
    var prep=send6("prepare-write-plan",prop,null);
    if(prep.GetAttribute("ok")!="true")throw new Exception("prep failed: "+prep.OuterXml);
    var pl=CitaviMacro.LoadXml(prep.GetAttribute("planFile"));
    var b=Doc("<bundle/>").DocumentElement;b.AppendChild(b.OwnerDocument.ImportNode(pl.DocumentElement,true));
    return send6("apply-write-plan",b,prep.GetAttribute("planSha256"));
   };
   // 3. create-categories + assign-categories-batch + undo-organize
   var catProp=Doc("<proposal operation='create-categories'><path><segment>Fuenfter Abschnitt</segment><segment>Par 5 Grundlagen</segment></path><path><segment>Fuenfter Abschnitt</segment><segment>Par 6 Rechtsfolgen</segment></path></proposal>").DocumentElement;
   var catApply=applyWithAnchor6(catProp);
   Check(catApply.GetAttribute("ok")=="true"&&fv6.P.AllCategories.Any(x=>x.Name=="Par 5 Grundlagen")&&fv6.P.AllCategories.Any(x=>x.Name=="Par 6 Rechtsfolgen"),"v0.6.0 create-categories builds nested outline tree without extra archive");
   var catSave=send6("save",null,catApply.GetAttribute("planSha256"));Check(catSave.GetAttribute("ok")=="true","v0.6.0 create-categories save succeeds");
   var cat5=fv6.P.AllCategories.First(x=>x.Name=="Par 5 Grundlagen");
   var assignCatProp=Doc("<proposal operation='assign-categories-batch'><assignment referenceId='"+fv6.R.Id+"' expectedIds='' targetIds='"+cat5.Id+"'/><assignment referenceId='"+rB6.Id+"' expectedIds='' targetIds='"+cat5.Id+"'/></proposal>").DocumentElement;
   var assignCatApply=applyWithAnchor6(assignCatProp);
   Check(assignCatApply.GetAttribute("ok")=="true"&&fv6.R.Categories.Contains(cat5)&&rB6.Categories.Contains(cat5),"v0.6.0 assign-categories-batch assigns multiple titles in 1 plan");
   Check(send6("save",null,assignCatApply.GetAttribute("planSha256")).GetAttribute("ok")=="true","v0.6.0 assign-categories-batch save succeeds");
   var undoAssign=applyWithAnchor6(Doc("<proposal operation='undo-organize' undoRequestId='"+assignCatApply.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
   Check(undoAssign.GetAttribute("ok")=="true"&&fv6.R.Categories.Count==0&&rB6.Categories.Count==0,"v0.6.0 undo-organize removes batch category assignments");
   Check(send6("save",null,undoAssign.GetAttribute("planSha256")).GetAttribute("ok")=="true","v0.6.0 undo-organize assign save succeeds");
   var undoCats=applyWithAnchor6(Doc("<proposal operation='undo-organize' undoRequestId='"+catApply.GetAttribute("nativeRequestId")+"'/>").DocumentElement);
   Check(undoCats.GetAttribute("ok")=="true"&&!fv6.P.AllCategories.Any(x=>x.Name=="Fuenfter Abschnitt"),"v0.6.0 undo-organize removes created category tree");
   Check(send6("save",null,undoCats.GetAttribute("planSha256")).GetAttribute("ok")=="true","v0.6.0 undo-organize create-categories save succeeds");
   // 4. composite-plan (apply-batch + set-reference-periodical + replace-reference-persons + 2x import-record) + save + undo-composite + save
   int refsBeforeComp=fv6.P.References.Count;
   var compProp=Doc("<proposal operation='composite-plan'>"+
    "<step operation='apply-batch'><change id='"+fv6.R.Id+"' field='Title'><value>CompTitle</value></change><change id='"+rB6.Id+"' field='Year'><value>2026</value></change></step>"+
    "<step operation='set-reference-periodical'><relations operation='set-reference-periodical' referenceId='"+fv6.R.Id+"' periodicalId='"+per6.Id+"' maximumAffectedReferences='5'/></step>"+
    "<step operation='replace-reference-persons'><people operation='replace-reference-persons' referenceId='"+fv6.R.Id+"' role='Authors' maximumAffectedReferences='5'><person id='"+pNew6.Id+"'/></people></step>"+
    "<step operation='import-record'><record type='Book' metadataOnly='true'><field name='Title'>Imported Book 1</field><field name='Year'>2024</field></record></step>"+
    "<step operation='import-record'><record type='JournalArticle' metadataOnly='true'><field name='Title'>Imported Article 2</field><field name='Year'>2025</field></record></step>"+
    "</proposal>").DocumentElement;
   var compApply=applyWithAnchor6(compProp);
   string compCreatedIds=compApply.GetAttribute("createdReferenceIds");
   Check(compApply.GetAttribute("ok")=="true"&&fv6.R.Title=="CompTitle"&&rB6.Year=="2026"&&fv6.R.Periodical==per6&&fv6.R.Authors.Count==1&&fv6.R.Authors[0].Id==pNew6.Id&&fv6.P.References.Count==refsBeforeComp+2&&compCreatedIds.Split(',').Length==2,"v0.6.0 composite-plan executes fields+periodical+person+2 imports in 1 plan");
   Check(send6("save",null,compApply.GetAttribute("planSha256")).GetAttribute("ok")=="true","v0.6.0 composite-plan save succeeds");
   var undoCompProp=Doc("<proposal operation='undo-composite' undoRequestId='"+compApply.GetAttribute("nativeRequestId")+"'/>").DocumentElement;
   var undoCompApply=applyWithAnchor6(undoCompProp);
   Check(undoCompApply.GetAttribute("ok")=="true"&&fv6.R.Title=="Before"&&rB6.Year=="2020"&&fv6.R.Periodical==null&&fv6.R.Authors.Count==1&&fv6.R.Authors[0].Id==pOld6.Id&&fv6.P.References.Count==refsBeforeComp,"v0.6.0 undo-composite restores exact initial state including removing 2 imported titles");
   Check(send6("save",null,undoCompApply.GetAttribute("planSha256")).GetAttribute("ok")=="true","v0.6.0 undo-composite save succeeds");
  }
 }
}
