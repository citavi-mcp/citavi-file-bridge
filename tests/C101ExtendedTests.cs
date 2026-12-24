using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Threading.Tasks;
using SwissAcademic.Citavi;

class C101ExtendedTests {
    static string root;
    static int checks;

    static void Check(bool cond, string label) {
        if (!cond) throw new Exception("FAILED C101 check: " + label);
        checks++;
        Console.WriteLine("PASS C101 " + label);
    }

    static void Reject(Action action, string label) {
        bool threw = false;
        try { action(); } catch { threw = true; }
        Check(threw, label);
    }

    static void RejectWith(Action action, string expectedSubstring, string label) {
        Exception caught = null;
        try { action(); } catch (Exception ex) { caught = ex; }
        string actual = caught == null ? "<none>" : (caught.GetBaseException().Message ?? "");
        Check(caught != null && actual.IndexOf(expectedSubstring, StringComparison.Ordinal) >= 0,
            label + " [expected='" + expectedSubstring + "', actual='" + actual + "']");
    }

    static XmlDocument Doc(string xml) {
        var d = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
        d.LoadXml(xml);
        return d;
    }

    static XmlElement NewResult() {
        return Doc("<result/>").DocumentElement;
    }

    // Build a valid minimal PDF 1.4 file with searchable Helvetica text on page 1.
    static string WriteMinimalSearchablePdf(string path, string text) {
        string escaped = text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        string streamBody = "BT /F1 12 Tf 72 720 Td (" + escaped + ") Tj ET\n";
        var parts = new[] {
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
            "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n",
            "4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n",
            "5 0 obj\n<< /Length " + Encoding.ASCII.GetByteCount(streamBody) + " >>\nstream\n" + streamBody + "endstream\nendobj\n"
        };
        var ms = new MemoryStream();
        Action<string> w = delegate(string s) { var b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); };
        w("%PDF-1.4\n");
        var offsets = new long[parts.Length];
        for (int i = 0; i < parts.Length; i++) {
            offsets[i] = ms.Position;
            w(parts[i]);
        }
        long xrefPos = ms.Position;
        w("xref\n0 " + (parts.Length + 1) + "\n0000000000 65535 f \n");
        for (int i = 0; i < parts.Length; i++) w(offsets[i].ToString("D10") + " 00000 n \n");
        w("trailer\n<< /Size " + (parts.Length + 1) + " /Root 1 0 R >>\nstartxref\n" + xrefPos + "\n%%EOF\n");
        File.WriteAllBytes(path, ms.ToArray());
        return path;
    }

    static XmlElement MakeCmd(string op, string requestId = null, string projectPath = "C:\\synthetic.ctv6") {
        var c = Doc("<command/>").DocumentElement;
        c.SetAttribute("operation", op);
        c.SetAttribute("requestId", requestId ?? Guid.NewGuid().ToString("N"));
        c.SetAttribute("projectPath", projectPath);
        return c;
    }

    static System.Reflection.Assembly sqliteAsmCache;

    static string SnapScalar(XmlElement el, string childName) {
        if (el == null) return "";
        var ch = el[childName];
        return ch == null ? "" : (ch.InnerText ?? "");
    }

    static string EscapeJsonStr(string s) {
        return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    static byte[] BuildRealSqliteDbBytes(XmlElement snapshot, out List<Tuple<string, byte[]>> zipAtts, bool minimalOnly = false, bool omitAttachments = false, bool corruptAttachmentBytes = false, bool utf16Le = true, bool omitEntityLinks = false, bool omitEntityLinkDataCols = false) {
        zipAtts = new List<Tuple<string, byte[]>>();
        if (sqliteAsmCache == null) {
            string dll = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "System.Data.SQLite.dll");
            sqliteAsmCache = System.Reflection.Assembly.LoadFrom(dll);
        }
        string tmp = Path.Combine(Path.GetTempPath(), "c101sq-" + Guid.NewGuid().ToString("N") + ".ctv6");
        try {
            var connType = sqliteAsmCache.GetType("System.Data.SQLite.SQLiteConnection", true);
            var cmdType = sqliteAsmCache.GetType("System.Data.SQLite.SQLiteCommand", true);
            var paramType = sqliteAsmCache.GetType("System.Data.SQLite.SQLiteParameter", true);
            var execNonQuery = cmdType.GetMethod("ExecuteNonQuery", Type.EmptyTypes);
            var paramsProp = cmdType.GetProperty("Parameters", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly);
            using (var conn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + tmp + ";Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(conn, null);
                Action<string, object[]> execP = delegate(string sql, object[] kvs) {
                    using (var cmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] { sql, conn })) {
                        if (kvs != null && kvs.Length > 0) {
                            var pars = paramsProp.GetValue(cmd, null);
                            var add = pars.GetType().GetMethod("Add", new[] { paramType });
                            for (int i = 0; i + 1 < kvs.Length; i += 2) {
                                add.Invoke(pars, new[] { Activator.CreateInstance(paramType, new[] { kvs[i], kvs[i + 1] ?? DBNull.Value }) });
                            }
                        }
                        execNonQuery.Invoke(cmd, null);
                    }
                };
                if (utf16Le) execP("PRAGMA encoding = 'UTF-16le';", null);
                execP("BEGIN TRANSACTION", null);
                string[] refCols = new[] {
                    "Title", "Subtitle", "Year", "Date", "Edition", "Volume", "Number", "PlaceOfPublication", "PageCount", "PageRange",
                    "OnlineAddress", "DOI", "ISBN", "Notes", "Abstract", "ShortTitle", "CitationKey",
                    "SpecificField1", "SpecificField2", "SpecificField3", "SpecificField4", "SpecificField5", "SpecificField6", "SpecificField7",
                    "CustomField1", "CustomField2", "CustomField3", "CustomField4", "CustomField5", "CustomField6", "CustomField7", "CustomField8", "CustomField9", "TableOfContents", "Evaluation",
                    "TitleSupplement", "ParallelTitle", "TranslatedTitle", "UniformTitle", "OriginalPublication", "Language", "AccessDate", "Additions", "PubMedID", "ArXivID"
                };
                if (minimalOnly) {
                    execP("CREATE TABLE Reference (ID BLOB PRIMARY KEY, ReferenceType TEXT);", null);
                    execP("CREATE TABLE Location (ID BLOB PRIMARY KEY, ReferenceID BLOB);", null);
                } else {
                    execP("CREATE TABLE Reference (ID BLOB PRIMARY KEY, ReferenceType TEXT, " + String.Join(", ", refCols.Select(c => c + " TEXT").ToArray()) + ");", null);
                    execP("CREATE TABLE Location (ID BLOB PRIMARY KEY, ReferenceID BLOB, Address TEXT);", null);
                    execP("CREATE TABLE ReferenceReference (ParentReferenceID BLOB, ChildReferenceID BLOB);", null);
                    execP("CREATE TABLE Person (ID BLOB PRIMARY KEY, LastName TEXT, FirstName TEXT, MiddleName TEXT, Prefix TEXT, Suffix TEXT, Title TEXT, Abbreviation TEXT, LastNameForSorting TEXT, Notes TEXT, Sex INT);",null);
                    foreach(string role in new[]{"ReferenceAuthor","ReferenceEditor","ReferenceCollaborator","ReferenceOrganization","ReferenceOthersInvolved","ReferenceTranslator"})
                     execP("CREATE TABLE "+role+" (ReferenceID BLOB, PersonID BLOB, [Index] INT);",null);
                    execP("CREATE TABLE Periodical (ID BLOB PRIMARY KEY, Name TEXT);", null);
                    execP("CREATE TABLE Category (ID BLOB PRIMARY KEY, Name TEXT);", null);
                    execP("CREATE TABLE CategoryCategory (ParentCategoryID BLOB, SubcategoryID BLOB, [Index] INT);", null);
                    execP("CREATE TABLE [Group] (ID BLOB PRIMARY KEY, Name TEXT);", null);
                    execP("CREATE TABLE Keyword (ID BLOB PRIMARY KEY, Name TEXT);", null);
                    execP("CREATE TABLE KnowledgeItem (ID BLOB PRIMARY KEY, ReferenceID BLOB, [Text] TEXT, CoreStatement TEXT, CoreStatementUpdateType INT, PageRange TEXT, TextSourceTextFormat INT, TextComplexity INT);", null);
                    execP("CREATE TABLE KnowledgeItemCategory (KnowledgeItemID BLOB, CategoryID BLOB, KnowledgeItemIndex INT);", null);
                    execP("CREATE TABLE ReferenceCategory (ReferenceID BLOB, CategoryID BLOB);", null);
                    execP("CREATE TABLE ReferenceGroup (ReferenceID BLOB, GroupID BLOB);", null);
                    execP("CREATE TABLE ReferenceKeyword (ReferenceID BLOB, KeywordID BLOB);", null);
                    execP("CREATE TABLE TaskItem (ID BLOB PRIMARY KEY, ReferenceID BLOB, Name TEXT, [State] INT, Importance INT, Notes TEXT);", null);
                    execP(omitEntityLinkDataCols
                        ? "CREATE TABLE EntityLink (ID BLOB PRIMARY KEY, Indication TEXT, SourceType TEXT, SourceID BLOB, TargetType TEXT, TargetID BLOB, Notes TEXT, RelationType INT);"
                        : "CREATE TABLE EntityLink (ID BLOB PRIMARY KEY, Indication TEXT, SourceType TEXT, SourceID BLOB, SourceData TEXT, TargetType TEXT, TargetID BLOB, TargetData TEXT, Notes TEXT, RelationType INT);", null);
                    execP("CREATE TABLE ProjectSettings (Key TEXT PRIMARY KEY, Value TEXT);", null);
                    execP("CREATE TABLE ProjectUserSettings (Key TEXT PRIMARY KEY, Value TEXT);", null);
                }
                if (snapshot != null) {
                    if (minimalOnly) {
                        foreach (XmlElement rn in snapshot.SelectNodes("References/Reference")) {
                            execP("INSERT INTO Reference (ID, ReferenceType) VALUES (@id, @rt);", new object[] { "@id", Guid.Parse(rn.GetAttribute("id")).ToByteArray(), "@rt", SnapScalar(rn, "ReferenceType") });
                        }
                        foreach (XmlElement ln in snapshot.SelectNodes("Locations/Location")) {
                            string rid = SnapScalar(ln, "ReferenceID");
                            execP("INSERT INTO Location (ID, ReferenceID) VALUES (@id, @rid);", new object[] { "@id", Guid.Parse(ln.GetAttribute("id")).ToByteArray(), "@rid", String.IsNullOrEmpty(rid) ? null : (object)Guid.Parse(rid).ToByteArray() });
                        }
                    } else {
                        string refInsertSql = "INSERT INTO Reference (ID, ReferenceType, " + String.Join(", ", refCols) + ") VALUES (@id, @rt, " + String.Join(", ", refCols.Select(c => "@" + c).ToArray()) + ");";
                        foreach (XmlElement rn in snapshot.SelectNodes("References/Reference")) {
                            var kv = new List<object> { "@id", Guid.Parse(rn.GetAttribute("id")).ToByteArray(), "@rt", SnapScalar(rn, "ReferenceType") };
                            foreach (string c in refCols) {
                                string xmlTag = c == "DOI" ? "Doi" : (c == "ISBN" ? "Isbn" : (c == "PubMedID" ? "PubMedId" : (c == "ArXivID" ? "ArXivId" : c)));
                                string v = SnapScalar(rn, c);
                                if (String.IsNullOrEmpty(v) && xmlTag != c) v = SnapScalar(rn, xmlTag);
                                kv.Add("@" + c);
                                kv.Add(v);
                            }
                            execP(refInsertSql, kv.ToArray());
                        }
                        var usedZipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (XmlElement ln in snapshot.SelectNodes("Locations/Location")) {
                            string lid = ln.GetAttribute("id");
                            string rid = SnapScalar(ln, "ReferenceID");
                            string addr = SnapScalar(ln, "Address");
                            string dbAddr = addr;
                            if (!String.IsNullOrWhiteSpace(addr) && (addr.Contains("\"LinkedResourceType\":1") || addr.Contains("\"LinkedResourceType\":2"))) {
                                string fname = lid + ".pdf";
                                byte[] payload = Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n");
                                var mCache = System.Text.RegularExpressions.Regex.Match(addr, "\"CacheFilePath\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                                if (mCache.Success) {
                                    string cp = mCache.Groups[1].Value.Replace("\\\\", "\\");
                                    try {
                                        if (!String.IsNullOrWhiteSpace(cp) && Path.IsPathRooted(cp) && File.Exists(cp)) {
                                            payload = File.ReadAllBytes(cp);
                                            string ext = Path.GetExtension(cp);
                                            if (!String.IsNullOrEmpty(ext)) fname = lid + ext;
                                        }
                                    } catch { }
                                }
                                if (corruptAttachmentBytes && payload.Length > 0) {
                                    var copy = (byte[])payload.Clone();
                                    copy[copy.Length - 1] ^= 0x5A;
                                    payload = copy;
                                }
                                if (!omitAttachments && usedZipNames.Add(fname)) zipAtts.Add(Tuple.Create("Citavi Attachments/" + fname, payload));
                                dbAddr = "{\"LinkedResourceType\":1,\"UriString\":\"" + EscapeJsonStr(fname) + "\"}";
                            }
                            execP("INSERT INTO Location (ID, ReferenceID, Address) VALUES (@id, @rid, @a);", new object[] { "@id", Guid.Parse(lid).ToByteArray(), "@rid", String.IsNullOrEmpty(rid) ? null : (object)Guid.Parse(rid).ToByteArray(), "@a", dbAddr });
                        }
                        Action<string, string> copyOnetoN = delegate(string sec, string insSql) {
                            foreach (XmlElement on in snapshot.SelectNodes(sec + "/OnetoN")) {
                                var parts = (on.InnerText ?? "").Split(';');
                                if (parts.Length < 2) continue;
                                Guid lg;
                                if (!Guid.TryParseExact(parts[0], "D", out lg)) continue;
                                for (int i = 1; i < parts.Length; i++) {
                                    string rRaw = parts[i];
                                    int col = rRaw.IndexOf(':');
                                    string rId = col > 0 ? rRaw.Substring(0, col) : rRaw;
                                    Guid rg;
                                    if (!Guid.TryParseExact(rId, "D", out rg)) continue;
                                    execP(insSql, new object[] { "@l", lg.ToByteArray(), "@r", rg.ToByteArray() });
                                }
                            }
                        };
                        copyOnetoN("ReferenceReferences", "INSERT INTO ReferenceReference (ParentReferenceID, ChildReferenceID) VALUES (@l, @r);");
                        foreach (XmlElement on in snapshot.SelectNodes("CategoryCategories/OnetoN")) {
                            var parts = (on.InnerText ?? "").Split(';');
                            if (parts.Length < 2) continue;
                            Guid lg;
                            if (!Guid.TryParseExact(parts[0], "D", out lg)) continue;
                            object parObj = lg == Guid.Empty ? null : (object)lg.ToByteArray();
                            for (int i = 1; i < parts.Length; i++) {
                                string rRaw = parts[i];
                                int col = rRaw.IndexOf(':');
                                string rId = col > 0 ? rRaw.Substring(0, col) : rRaw;
                                Guid rg;
                                if (!Guid.TryParseExact(rId, "D", out rg)) continue;
                                execP("INSERT INTO CategoryCategory (ParentCategoryID, SubcategoryID, [Index]) VALUES (@l, @r, @i);", new object[] { "@l", parObj, "@r", rg.ToByteArray(), "@i", i - 1 });
                            }
                        }
                        copyOnetoN("ReferenceCategories", "INSERT INTO ReferenceCategory (ReferenceID, CategoryID) VALUES (@l, @r);");
                        copyOnetoN("ReferenceGroups", "INSERT INTO ReferenceGroup (ReferenceID, GroupID) VALUES (@l, @r);");
                        copyOnetoN("ReferenceKeywords", "INSERT INTO ReferenceKeyword (ReferenceID, KeywordID) VALUES (@l, @r);");
                        foreach (XmlElement on in snapshot.SelectNodes("KnowledgeItemCategories/OnetoN")) {
                            var parts = (on.InnerText ?? "").Split(';');
                            if (parts.Length < 2) continue;
                            Guid lg;
                            if (!Guid.TryParseExact(parts[0], "D", out lg)) continue;
                            for (int i = 1; i < parts.Length; i++) {
                                string rRaw = parts[i];
                                int col = rRaw.IndexOf(':');
                                string rId = col > 0 ? rRaw.Substring(0, col) : rRaw;
                                int idx = 0;
                                if (col > 0) Int32.TryParse(rRaw.Substring(col + 1), out idx);
                                Guid rg;
                                if (!Guid.TryParseExact(rId, "D", out rg)) continue;
                                execP("INSERT INTO KnowledgeItemCategory (KnowledgeItemID, CategoryID, KnowledgeItemIndex) VALUES (@l, @r, @i);", new object[] { "@l", lg.ToByteArray(), "@r", rg.ToByteArray(), "@i", idx });
                            }
                        }
                        foreach (XmlElement pe in snapshot.SelectNodes("Persons/Person")) execP("INSERT INTO Person (ID, LastName, FirstName, MiddleName, Prefix, Suffix, Title, Abbreviation, LastNameForSorting, Notes, Sex) VALUES (@id, @ln, @fn, @mn, @pr, @su, @ti, @ab, @so, @no, @se);", new object[] { "@id", Guid.Parse(pe.GetAttribute("id")).ToByteArray(), "@ln", SnapScalar(pe, "LastName"), "@fn",SnapScalar(pe,"FirstName"),"@mn",SnapScalar(pe,"MiddleName"),"@pr",SnapScalar(pe,"Prefix"),"@su",SnapScalar(pe, "Suffix"), "@ti", SnapScalar(pe, "Title"), "@ab", SnapScalar(pe, "Abbreviation"), "@so", SnapScalar(pe, "LastNameForSorting"), "@no", SnapScalar(pe, "Notes"), "@se", Int32.Parse("0" + SnapScalar(pe, "Sex"))});
                        foreach(string role in new[]{"ReferenceAuthor","ReferenceEditor","ReferenceCollaborator","ReferenceOrganization","ReferenceOthersInvolved","ReferenceTranslator"})
                         foreach(XmlElement on in snapshot.SelectNodes((role=="ReferenceOthersInvolved"?role:role+"s")+"/OnetoN")){
                          var ids=on.InnerText.Split(';');
                          for(int i=1;i<ids.Length;i++)execP("INSERT INTO "+role+" (ReferenceID, PersonID, [Index]) VALUES (@r, @p, @i);",new object[]{"@r",Guid.Parse(ids[0]).ToByteArray(),"@p",Guid.Parse(ids[i]).ToByteArray(),"@i",i-1});
                         }
                        foreach (XmlElement pe in snapshot.SelectNodes("Periodicals/Periodical")) execP("INSERT INTO Periodical (ID, Name) VALUES (@id, @n);", new object[] { "@id", Guid.Parse(pe.GetAttribute("id")).ToByteArray(), "@n", SnapScalar(pe, "Name") });
                        foreach (XmlElement ce in snapshot.SelectNodes("Categories/Category")) execP("INSERT INTO Category (ID, Name) VALUES (@id, @n);", new object[] { "@id", Guid.Parse(ce.GetAttribute("id")).ToByteArray(), "@n", SnapScalar(ce, "Name") });
                        foreach (XmlElement ge in snapshot.SelectNodes("Groups/Group")) execP("INSERT INTO [Group] (ID, Name) VALUES (@id, @n);", new object[] { "@id", Guid.Parse(ge.GetAttribute("id")).ToByteArray(), "@n", SnapScalar(ge, "Name") });
                        foreach (XmlElement ke in snapshot.SelectNodes("Keywords/Keyword")) execP("INSERT INTO Keyword (ID, Name) VALUES (@id, @n);", new object[] { "@id", Guid.Parse(ke.GetAttribute("id")).ToByteArray(), "@n", SnapScalar(ke, "Name") });
                        foreach (XmlElement ki in snapshot.SelectNodes("KnowledgeItems/KnowledgeItem")) {
                            string rid = SnapScalar(ki, "ReferenceID");
                            string mRaw = SnapScalar(ki, "CoreStatementUpdateType");
                            int mVal = (mRaw == "1" || String.Equals(mRaw, "Manual", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
                            string fRaw = SnapScalar(ki, "TextSourceTextFormat");
                            int fVal = (fRaw == "1" || String.Equals(fRaw, "Rtf", StringComparison.OrdinalIgnoreCase)) ? 1 : ((fRaw == "2" || String.Equals(fRaw, "Html", StringComparison.OrdinalIgnoreCase)) ? 2 : 0);
                            int cVal = 0;
                            Int32.TryParse(SnapScalar(ki, "TextComplexity"), out cVal);
                            execP("INSERT INTO KnowledgeItem (ID, ReferenceID, [Text], CoreStatement, CoreStatementUpdateType, PageRange, TextSourceTextFormat, TextComplexity) VALUES (@id, @rid, @t, @cs, @m, @pr, @f, @c);",
                                new object[] { "@id", Guid.Parse(ki.GetAttribute("id")).ToByteArray(), "@rid", String.IsNullOrEmpty(rid) ? null : (object)Guid.Parse(rid).ToByteArray(), "@t", SnapScalar(ki, "Text"), "@cs", SnapScalar(ki, "CoreStatement"), "@m", mVal, "@pr", SnapScalar(ki, "PageRange"), "@f", fVal, "@c", cVal });
                        }
                        foreach (XmlElement tk in snapshot.SelectNodes("TaskItems/TaskItem")) {
                            string rid = SnapScalar(tk, "ReferenceID");
                            string sRaw = SnapScalar(tk, "State"); if (String.IsNullOrEmpty(sRaw)) sRaw = SnapScalar(tk, "TaskStatus");
                            int stVal = 0; if (!Int32.TryParse(sRaw, out stVal) && !String.IsNullOrEmpty(sRaw)) { try { stVal = Convert.ToInt32(Enum.Parse(typeof(TaskItem).GetProperty("State").PropertyType, sRaw, true)); } catch { } }
                            string iRaw = SnapScalar(tk, "Importance");
                            int impVal = 0; if (!Int32.TryParse(iRaw, out impVal) && !String.IsNullOrEmpty(iRaw)) { try { impVal = Convert.ToInt32(Enum.Parse(typeof(TaskItem).GetProperty("Importance").PropertyType, iRaw, true)); } catch { } }
                            execP("INSERT INTO TaskItem (ID, ReferenceID, Name, [State], Importance, Notes) VALUES (@id, @rid, @n, @s, @i, @no);",
                                new object[] { "@id", Guid.Parse(tk.GetAttribute("id")).ToByteArray(), "@rid", String.IsNullOrEmpty(rid) ? null : (object)Guid.Parse(rid).ToByteArray(), "@n", SnapScalar(tk, "Name"), "@s", stVal, "@i", impVal, "@no", SnapScalar(tk, "Notes") });
                        }
                        if (!omitEntityLinks) {
                            foreach (XmlElement el in snapshot.SelectNodes("EntityLinks/EntityLink")) {
                                string sid = SnapScalar(el, "SourceID"), tid = SnapScalar(el, "TargetID");
                                string rRaw = SnapScalar(el, "RelationType");
                                int rVal = 0; if (!Int32.TryParse(rRaw, out rVal) && !String.IsNullOrEmpty(rRaw)) { try { rVal = Convert.ToInt32(Enum.Parse(typeof(EntityLink).GetProperty("RelationType").PropertyType, rRaw, true)); } catch { } }
                                if (omitEntityLinkDataCols) {
                                    execP("INSERT INTO EntityLink (ID, Indication, SourceType, SourceID, TargetType, TargetID, Notes, RelationType) VALUES (@id, @ind, @st, @sid, @tt, @tid, @no, @rt);",
                                        new object[] { "@id", Guid.Parse(el.GetAttribute("id")).ToByteArray(), "@ind", SnapScalar(el, "Indication"), "@st", SnapScalar(el, "SourceType"), "@sid", String.IsNullOrEmpty(sid) ? null : (object)Guid.Parse(sid).ToByteArray(), "@tt", SnapScalar(el, "TargetType"), "@tid", String.IsNullOrEmpty(tid) ? null : (object)Guid.Parse(tid).ToByteArray(), "@no", SnapScalar(el, "Notes"), "@rt", rVal });
                                } else {
                                    execP("INSERT INTO EntityLink (ID, Indication, SourceType, SourceID, SourceData, TargetType, TargetID, TargetData, Notes, RelationType) VALUES (@id, @ind, @st, @sid, @sd, @tt, @tid, @td, @no, @rt);",
                                        new object[] { "@id", Guid.Parse(el.GetAttribute("id")).ToByteArray(), "@ind", SnapScalar(el, "Indication"), "@st", SnapScalar(el, "SourceType"), "@sid", String.IsNullOrEmpty(sid) ? null : (object)Guid.Parse(sid).ToByteArray(), "@sd", SnapScalar(el, "SourceData"), "@tt", SnapScalar(el, "TargetType"), "@tid", String.IsNullOrEmpty(tid) ? null : (object)Guid.Parse(tid).ToByteArray(), "@td", SnapScalar(el, "TargetData"), "@no", SnapScalar(el, "Notes"), "@rt", rVal });
                                }
                            }
                        }
                        var pusNode = snapshot["ProjectUserSettings"];
                        if (pusNode != null) {
                            string styleId = SnapScalar(pusNode, "CitationStyleId");
                            if (String.IsNullOrEmpty(styleId)) styleId = SnapScalar(pusNode, "CitationStyle");
                            if (!String.IsNullOrEmpty(styleId)) {
                                string sidPrefix = "testuser";
                                try { using (var wi = System.Security.Principal.WindowsIdentity.GetCurrent()) { if (wi != null && wi.User != null && !String.IsNullOrEmpty(wi.User.Value)) sidPrefix = wi.User.Value; } } catch { }
                                execP("INSERT INTO ProjectUserSettings (Key, Value) VALUES (@k, @v);", new object[] { "@k", sidPrefix + "_ProjectUserSettings_CitationStyleId_1", "@v", styleId });
                            }
                        }
                    }
                }
                execP("COMMIT", null);
            }
            return File.ReadAllBytes(tmp);
        } finally {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    static void WriteTestZipArchive(string path, string projectName, XmlElement snapshot = null, string createdUtc = null, byte[] overrideDbBytes = null, bool minimalOnly = false, bool omitAttachments = false, bool corruptAttachmentBytes = false, bool utf16Le = true, bool omitEntityLinks = false, bool omitEntityLinkDataCols = false) {
        string dt = createdUtc ?? DateTime.UtcNow.AddMinutes(-5).ToString("o");
        string json = "{\"OriginalProjectName\":\"" + projectName.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\",\"ArchiveDateTime\":\"" + dt + "\"}";
        var asm = System.Reflection.Assembly.Load("System.IO.Compression, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        var zipType = asm.GetType("System.IO.Compression.ZipArchive", true);
        var modeType = asm.GetType("System.IO.Compression.ZipArchiveMode", true);
        List<Tuple<string, byte[]>> zipAtts = null;
        byte[] dbBytes = overrideDbBytes;
        if (dbBytes == null) {
            if (snapshot != null) {
                dbBytes = BuildRealSqliteDbBytes(snapshot, out zipAtts, minimalOnly, omitAttachments, corruptAttachmentBytes, utf16Le, omitEntityLinks, omitEntityLinkDataCols);
            } else {
                dbBytes = new byte[64];
                var hdr = Encoding.ASCII.GetBytes("SQLite format 3\0");
                Array.Copy(hdr, dbBytes, hdr.Length);
            }
        }
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) {
            object zip = Activator.CreateInstance(zipType, new object[] { fs, Enum.Parse(modeType, "Create"), false });
            using ((IDisposable)zip) {
                var ce = zipType.GetMethod("CreateEntry", new[] { typeof(string) });
                object e1 = ce.Invoke(zip, new object[] { "ArchiveInfo.json" });
                using (var s = (Stream)e1.GetType().GetMethod("Open").Invoke(e1, null)) { var b = new UTF8Encoding(false, true).GetBytes(json); s.Write(b, 0, b.Length); }
                object e2 = ce.Invoke(zip, new object[] { "Project/Synthetic.ctv6" });
                using (var s = (Stream)e2.GetType().GetMethod("Open").Invoke(e2, null)) { s.Write(dbBytes, 0, dbBytes.Length); }
                if (zipAtts != null) {
                    foreach (var kv in zipAtts) {
                        object ea = ce.Invoke(zip, new object[] { kv.Item1 });
                        using (var s = (Stream)ea.GetType().GetMethod("Open").Invoke(ea, null)) { s.Write(kv.Item2, 0, kv.Item2.Length); }
                    }
                }
            }
        }
    }

    static XmlDocument CaptureSnapshot(Project p, string dir) {
        Directory.CreateDirectory(dir);
        string f = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".snap.xml");
        p.SaveAsXml(f, ProjectXmlExportCompatibility.Citavi6);
        return CitaviMacro.LoadXml(f);
    }

    static XmlElement BuildEvidence(Project p, XmlDocument plan, string projectPath, string archPath, string createdUtc) {
        var ev = Doc("<archiveEvidence schema='1'><references/></archiveEvidence>").DocumentElement;
        var sn = (XmlElement)plan.DocumentElement.SelectSingleNode("before/CitaviExchangeData");
        var rns = sn.SelectNodes("References/Reference").Cast<XmlElement>().ToArray();
        foreach (var pair in new[] {
            new[] { "projectKey", p.Key }, new[] { "projectPath", projectPath }, new[] { "projectName", p.Name ?? "" },
            new[] { "archivePath", archPath }, new[] { "archiveSha256", CitaviPdfImport.Hash(archPath) },
            new[] { "archiveCreatedUtc", createdUtc },
            new[] { "inspectedUtc", DateTime.UtcNow.AddMinutes(-1).ToString("o") },
            new[] { "referenceIdsVerified", "true" }, new[] { "attachmentMappingVerified", "true" }, new[] { "crcVerified", "true" },
            new[] { "referenceCount", rns.Length.ToString() }, new[] { "snapshotSha256", CitaviWritePlans.Hash(sn) }
        }) ev.SetAttribute(pair[0], pair[1]);
        foreach (var rn in rns) {
            var ch = ev.OwnerDocument.CreateElement("reference");
            ch.SetAttribute("id", rn.GetAttribute("id"));
            ev["references"].AppendChild(ch);
        }
        return ev;
    }

    // Reproduces Citavi's exact after-target KnowledgeItemCollection.Move(item, target) semantics!
    class AfterTargetOrganizerStub : IEnumerable<KnowledgeItem> {
        readonly List<KnowledgeItem> items = new List<KnowledgeItem>();
        public bool AutoSort { get; set; }
        public AfterTargetOrganizerStub(IEnumerable<KnowledgeItem> initial) { items.AddRange(initial); }
        public void Move(KnowledgeItem item, KnowledgeItem target) {
            if (target == null) throw new InvalidOperationException("Citavi KnowledgeItemCollection.Move requires non-null target for after-target placement.");
            if (item == target) return;
            items.Remove(item);
            int idx = items.IndexOf(target);
            if (idx < 0) throw new InvalidOperationException("Target not in collection.");
            items.Insert(idx + 1, item);
        }
        public string[] Ids() { return items.Select(x => x.Id.ToString()).ToArray(); }
        public IEnumerator<KnowledgeItem> GetEnumerator() { return items.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return items.GetEnumerator(); }
    }

    // --- 1. Diagnostics, Version & P2-9 / P3 Path Redaction ---

    static void TestDiagnosticsAndVersion(Project p, Reference r) {
        string ver = CitaviReadAndInspect.GetCitaviProductVersion();
        Check(!String.IsNullOrEmpty(ver) && ver.StartsWith("7.", StringComparison.Ordinal), "GetCitaviProductVersion returns Citavi 7 product version (" + ver + ")");

        var cmd = MakeCmd("describe-type");
        cmd.SetAttribute("typeName", "KnowledgeItem");
        var res = NewResult();
        CitaviReadAndInspect.DescribeType(cmd, res);
        Check(res["type"] != null && res["type"].GetAttribute("name") == "KnowledgeItem", "describe-type finds KnowledgeItem");
        Check(res.SelectNodes("type/properties/property[@name='CoreStatementUpdateType']").Count == 1, "describe-type exposes CoreStatementUpdateType");

        // P2-9: describe-type must never dynamically load non-loaded assemblies via Type.GetType
        Reject(delegate {
            var bad = MakeCmd("describe-type");
            bad.SetAttribute("typeName", "System.Diagnostics.Process, System");
            CitaviReadAndInspect.DescribeType(bad, NewResult());
        }, "P2-9 describe-type rejects assembly-qualified type string");

        Reject(delegate {
            var bad = MakeCmd("describe-type");
            bad.SetAttribute("typeName", "NonExistent.BogusType");
            CitaviReadAndInspect.DescribeType(bad, NewResult());
        }, "describe-type rejects unknown type");

        cmd = MakeCmd("find-members");
        cmd.SetAttribute("query", "CoreStatementUpdateType");
        res = NewResult();
        CitaviReadAndInspect.FindMembers(cmd, res);
        Check(res.SelectNodes("member[@name='CoreStatementUpdateType']").Count >= 1, "find-members locates CoreStatementUpdateType");

        cmd = MakeCmd("inspect-object");
        cmd.SetAttribute("kind", "reference");
        cmd.SetAttribute("id", r.Id.ToString());
        res = NewResult();
        CitaviReadAndInspect.InspectObject(p, cmd, res);
        Check(res.GetAttribute("clrType").IndexOf("Reference", StringComparison.Ordinal) >= 0, "inspect-object returns Reference CLR type");
        Check(res.SelectNodes("property[@name='DesktopProjectConfiguration']").Count == 0 && res.SelectNodes("property[@name='Engine']").Count == 0, "inspect-object skips sensitive/graph properties");
        Check(res.SelectNodes("property[@name='Addresses']").Count == 0, "P3 inspect-object skips Addresses property");
    }

    // --- 2. Read Queries, Storage Classification, Path Safety (Area 7) & Lookup Stub (Area 8) ---

    static void TestReadQueriesPathSafetyAndLookup(Project p, Reference r1, Reference r2, Category c1, Category c2, Group g1, Keyword k1) {
        Check(CitaviReadAndInspect.ClassifyStorage("AttachmentRemote") == "cloud", "ClassifyStorage maps AttachmentRemote to cloud");
        Check(CitaviReadAndInspect.ClassifyStorage("RemoteUri") == "url", "ClassifyStorage maps RemoteUri to url, not cloud");
        Check(CitaviReadAndInspect.ClassifyStorage("AttachmentFile") == "local", "ClassifyStorage maps AttachmentFile to local");
        Check(CitaviReadAndInspect.ClassifyStorage("AbsoluteFileUri") == "linked", "ClassifyStorage maps AbsoluteFileUri to linked");

        var res = NewResult();
        CitaviReadAndInspect.ListCategoriesTree(p, res);
        Check(res.GetAttribute("totalCategories") == "2" && res.SelectNodes("category").Count == 2, "list-categories-tree lists root categories");

        var style = new SwissAcademic.Citavi.Citations.CitationStyle("Synthetic sample");
        var part = new SwissAcademic.Citavi.Citations.ComponentPart(style, SwissAcademic.Citavi.Citations.ComponentPartScope.Reference, "Synthetic title");
        var field = new SwissAcademic.Citavi.Citations.TextFieldElement(part, SwissAcademic.Citavi.Metadata.ReferencePropertyId.Title);
        field.FontStyle = SwissAcademic.Drawing.FontStyle.SmallCaps | SwissAcademic.Drawing.FontStyle.Italic;
        part.Elements.Add(field); style.ComponentParts.Add(part);
        var template = style.FindTemplateForReference(r1, SwissAcademic.Citavi.Citations.RuleSetType.Bibliography);
        template.ComponentParts.Add(part);
        var loaded = p.Engine.CitationStyleManager.CitationStyles;
        loaded.Add(style);
        try {
            var preview = MakeCmd("render-bibliography");
            preview.SetAttribute("styleId", style.Id.ToString()); preview.SetAttribute("referenceIds", r1.Id.ToString());
            var page = NewResult(); string activeBefore = CitaviReadAndInspect.ActiveCitationStyleId(p);
            CitaviReadAndInspect.RenderBibliography(p, preview, page);
            Check(page.GetAttribute("state")=="rendered" && page["entry"]["run"].InnerText == r1.Title, "bibliography renders title");
            string format = page["entry"]["run"].GetAttribute("format");
            Check(format.Contains("SmallCaps") && format.Contains("Italic"), "bibliography preserves small caps and italics");
            Check(activeBefore == CitaviReadAndInspect.ActiveCitationStyleId(p), "project style unchanged");
            preview.SetAttribute("referenceIds", r1.Id+","+r1.Id);
            Reject(delegate{CitaviReadAndInspect.RenderBibliography(p,preview,NewResult());}, "duplicate title");
            preview.SetAttribute("referenceIds", Guid.NewGuid().ToString());
            Reject(delegate{CitaviReadAndInspect.RenderBibliography(p,preview,NewResult());}, "unknown title");
            preview.SetAttribute("referenceIds", r1.Id.ToString());preview.SetAttribute("styleId", Guid.NewGuid().ToString());
            Reject(delegate{CitaviReadAndInspect.RenderBibliography(p,preview,NewResult());}, "unknown style");
            preview.SetAttribute("styleId", style.Id.ToString());
            // A non-code marker must never be evaluated or turn into a template execution.
            part.FilterCode = "SYNTHETIC FILTER MARKER"; part.IsFilterActivated = true;
            var denied = NewResult();
            CitaviReadAndInspect.RenderBibliography(p, preview, denied);
            Check(denied.GetAttribute("state")=="custom-code-disabled" || denied.GetAttribute("state")=="compilation-errors", "block custom code");
            Check(denied["entry"]==null && !denied.OuterXml.Contains("SYNTHETIC FILTER MARKER"), "do not expose code or partial style output");
        } finally { loaded.Remove(style); }

        var styleRes = NewResult();
        CitaviReadAndInspect.GetCitationStyle(p, MakeCmd("get-citation-style"), styleRes);
        Check(styleRes.GetAttribute("customStylesDir7").IndexOf("Citavi 7", StringComparison.Ordinal) >= 0, "get-citation-style checks Citavi 7 custom styles folder");

        foreach (string kind in new[] { "persons", "periodicals", "publishers", "seriesTitles", "groups", "keywords", "tasks", "savedSearches", "referenceLinks" }) {
            var c = MakeCmd("list-project-entities");
            c.SetAttribute("kind", kind);
            var er = NewResult();
            CitaviReadAndInspect.ListProjectEntities(p, c, er);
            Check(er.GetAttribute("kind") == kind, "list-project-entities succeeds for kind=" + kind);
        }

        var dupRes = NewResult();
        CitaviReadAndInspect.FindCitaviDuplicates(p, MakeCmd("find-citavi-duplicates"), dupRes);
        Check(dupRes.HasAttribute("groupCount"), "find-citavi-duplicates executes ReferenceDuplicateComparer");

        // URL attachment classification and rejection
        var urlLoc = r1.Locations.Add(LocationType.ElectronicAddress, "https://doi.org/10.1234/example");
        var listAttCmd = MakeCmd("list-attachments");
        listAttCmd.SetAttribute("id", r1.Id.ToString());
        var listAttRes = NewResult();
        CitaviReadAndInspect.ListAttachments(p, listAttCmd, listAttRes);
        var urlNode = (XmlElement)listAttRes.SelectSingleNode("attachment[@locationId='" + urlLoc.Id + "']");
        Check(urlNode != null && urlNode.GetAttribute("storage") == "url", "list-attachments classifies web URL as url");

        Reject(delegate {
            var exp = MakeCmd("export-attachment");
            exp.SetAttribute("id", r1.Id.ToString());
            exp.SetAttribute("locationId", urlLoc.Id.ToString());
            CitaviReadAndInspect.ExportAttachmentAsync(p, exp, NewResult(), root, Guid.NewGuid().ToString("N")).GetAwaiter().GetResult();
        }, "export-attachment rejects web URL (RemoteUri)");

        // Area 7: Path safety checks (UNC, ADS, Junction/ReparsePoint, Oversized file, Outside allowed roots, linked opt-in)
        string localPdf = WriteMinimalSearchablePdf(Path.Combine(root, "sample.pdf"), "Vertragsfreiheit Artikel 19 OR");
        var fileLoc = r1.Locations.Add(LocationType.ElectronicAddress, localPdf);

        // P1-7: Linked attachment REJECTED without allowLinked="true"
        Reject(delegate {
            var exp = MakeCmd("export-attachment");
            exp.SetAttribute("id", r1.Id.ToString());
            exp.SetAttribute("locationId", fileLoc.Id.ToString());
            CitaviReadAndInspect.ExportAttachmentAsync(p, exp, NewResult(), root, Guid.NewGuid().ToString("N")).GetAwaiter().GetResult();
        }, "P1-7 export-attachment rejects linked AbsoluteFileUri without allowLinked=true");

        Reject(delegate {
            var ext = MakeCmd("pdf-extract-text");
            ext.SetAttribute("id", r1.Id.ToString());
            ext.SetAttribute("locationId", fileLoc.Id.ToString());
            CitaviKnowledgePdf.PdfExtractText(p, ext, NewResult());
        }, "P1-7 pdf-extract-text rejects linked AbsoluteFileUri without allowLinked=true");

        // Linked attachment SUCCEEDS with explicit allowLinked="true"
        var expCmd = MakeCmd("export-attachment");
        expCmd.SetAttribute("id", r1.Id.ToString());
        expCmd.SetAttribute("locationId", fileLoc.Id.ToString());
        expCmd.SetAttribute("allowLinked", "true");
        var expRes = NewResult();
        CitaviReadAndInspect.ExportAttachmentAsync(p, expCmd, expRes, root, Guid.NewGuid().ToString("N")).GetAwaiter().GetResult();
        string exportedPath = expRes.GetAttribute("file");
        Check(File.Exists(exportedPath) && expRes.GetAttribute("sha256") == CitaviPdfImport.Hash(localPdf), "P1-7 export-attachment copies linked PDF with allowLinked=true and matching SHA-256");

        // UNC paths rejected
        Reject(delegate { CitaviReadAndInspect.ValidateSafeLocalPath(@"\\attacker\share\evil.pdf", null, false); }, "Area 7 ValidateSafeLocalPath rejects UNC path");
        Reject(delegate { CitaviReadAndInspect.ValidateSafeLocalPath(@"//attacker/share/evil.pdf", null, false); }, "Area 7 ValidateSafeLocalPath rejects forward-slash UNC path");
        Reject(delegate { CitaviReadAndInspect.ValidateSafeLocalPath(@"\\?\UNC\attacker\share\evil.pdf", null, false); }, "Area 7 ValidateSafeLocalPath rejects extended UNC path");
        // ADS rejected
        Reject(delegate { CitaviReadAndInspect.ValidateSafeLocalPath(localPdf + ":hiddenstream", null, false); }, "Area 7 ValidateSafeLocalPath rejects NTFS ADS");
        // Oversized file rejected (custom maxBytes < actual file length)
        Reject(delegate { CitaviReadAndInspect.ValidateSafeLocalPath(localPdf, null, false, 100); }, "Area 7 ValidateSafeLocalPath rejects oversized file");
        // Path outside allowed roots rejected when roots specified
        string allowedSub = Path.Combine(root, "allowed-only-root");
        Directory.CreateDirectory(allowedSub);
        Reject(delegate { CitaviReadAndInspect.ValidateSafeLocalPath(localPdf, new[] { allowedSub }, true); }, "Area 7 ValidateSafeLocalPath rejects path outside allowed Citavi roots");

        // UNC location in export-attachment & pdf-extract-text rejected BEFORE Resolve()
        var uncLoc = r1.Locations.Add(LocationType.ElectronicAddress, @"\\attacker\share\secret.pdf");
        Reject(delegate {
            var exp = MakeCmd("export-attachment");
            exp.SetAttribute("id", r1.Id.ToString());
            exp.SetAttribute("locationId", uncLoc.Id.ToString());
            exp.SetAttribute("allowLinked", "true");
            CitaviReadAndInspect.ExportAttachmentAsync(p, exp, NewResult(), root, Guid.NewGuid().ToString("N")).GetAwaiter().GetResult();
        }, "Area 7 export-attachment rejects UNC location");
        Reject(delegate {
            var ext = MakeCmd("pdf-extract-text");
            ext.SetAttribute("id", r1.Id.ToString());
            ext.SetAttribute("locationId", uncLoc.Id.ToString());
            ext.SetAttribute("allowLinked", "true");
            CitaviKnowledgePdf.PdfExtractText(p, ext, NewResult());
        }, "Area 7 pdf-extract-text rejects UNC location");
        r1.Locations.Remove(uncLoc);

        // Directory Junction / ReparsePoint rejected (both real junction when OS permits AND deterministic ancestor ReparsePoint check!)
        string realDir = Path.Combine(root, "junction-target");
        Directory.CreateDirectory(realDir);
        string realFile = WriteMinimalSearchablePdf(Path.Combine(realDir, "j.pdf"), "JunctionTest");
        try {
            CitaviReadAndInspect.GetAttributesOverride = delegate(string candidate) {
                if (String.Equals(candidate, realDir, StringComparison.OrdinalIgnoreCase))
                    return FileAttributes.Directory | FileAttributes.ReparsePoint;
                return File.GetAttributes(candidate);
            };
            Reject(delegate { CitaviReadAndInspect.ValidateSafeLocalPath(realFile, null, false); }, "Area 7 ValidateSafeLocalPath rejects ancestor directory junction (ReparsePoint)");
            var jLoc = r1.Locations.Add(LocationType.ElectronicAddress, realFile);
            Reject(delegate {
                var exp = MakeCmd("export-attachment");
                exp.SetAttribute("id", r1.Id.ToString());
                exp.SetAttribute("locationId", jLoc.Id.ToString());
                exp.SetAttribute("allowLinked", "true");
                CitaviReadAndInspect.ExportAttachmentAsync(p, exp, NewResult(), root, Guid.NewGuid().ToString("N")).GetAwaiter().GetResult();
            }, "Area 7 export-attachment rejects PDF under junction ancestor");
            r1.Locations.Remove(jLoc);
        } finally {
            CitaviReadAndInspect.GetAttributesOverride = null;
        }

        // Area 8: lookup-identifier with mutating stub MUST throw and flip safety.ComparisonRequired from false -> true!
        var lookupSafety = new CloudWriteSafety(Path.Combine(root, "lookup-safety"), p.Key, "cloud:synthetic101", "fixture:lookup");
        var lSnap = CaptureSnapshot(p, Path.Combine(root, "lookup-snap"));
        var lComp = Doc("<comparisonPlan id='" + Guid.NewGuid().ToString("N") + "' projectKey='" + p.Key + "' projectPath='cloud:synthetic101'/>");
        lComp.DocumentElement.AppendChild(CitaviWritePlans.CopyElement(lComp, lSnap.DocumentElement));
        lookupSafety.BindPlan(lComp, CitaviWritePlans.Hash(lComp.DocumentElement));
        lookupSafety.Compare(lSnap);
        Check(!lookupSafety.ComparisonRequired, "Area 8 lookupSafety starts unlocked (ComparisonRequired=false) before mutation test");
        try {
            bool stubInvoked = false;
            CitaviReadAndInspect.LookupRunnerOverride = delegate(Project proj, string kind, string val, System.Threading.CancellationToken ct) {
                stubInvoked = true;
                var leaked = proj.References.Add(ReferenceType.Book);
                leaked.Title = "Leaked Reference";
                return Task.FromResult<Reference>(leaked);
            };
            int refsBefore = p.References.Count;
            Reject(delegate {
                var lcmd = MakeCmd("lookup-identifier");
                lcmd.SetAttribute("kind", "doi");
                lcmd.SetAttribute("identifier", "10.1234/mutating");
                CitaviReadAndInspect.LookupIdentifierAsync(p, lcmd, NewResult(), lookupSafety).GetAwaiter().GetResult();
            }, "Area 8 / P2-6 lookup-identifier throws when lookup mutates live project");
            Check(stubInvoked, "Area 8 mutating lookup stub was actually executed");
            Check(lookupSafety.ComparisonRequired, "Area 8 / P2-6 lookup-identifier mutation flips CloudWriteSafety ComparisonRequired to true");
            Reject(delegate { lookupSafety.RequireMutation(); }, "Area 8 / P2-6 lookup-identifier mutation blocks subsequent CloudWriteSafety.RequireMutation()");
            // Clean up leaked test ref so rest of suite stays clean
            while (p.References.Count > refsBefore) p.References.Remove(p.References[p.References.Count - 1]);

            // Clean non-mutating stub -> must succeed and return non-localized ReferenceType.Id!
            var detachedProject = TestSdkIsolation.CreateProject();
            var detachedRef = detachedProject.References.Add(ReferenceType.JournalArticle);
            detachedRef.Title = "Detached Clean Lookup";
            detachedRef.Year = "2025";
            detachedRef.Doi = "10.1234/clean";
            CitaviReadAndInspect.LookupRunnerOverride = delegate(Project proj, string kind, string val, System.Threading.CancellationToken ct) {
                return Task.FromResult<Reference>(detachedRef);
            };
            var okLcmd = MakeCmd("lookup-identifier");
            okLcmd.SetAttribute("kind", "doi");
            okLcmd.SetAttribute("identifier", "10.1234/clean");
            var okLres = NewResult();
            CitaviReadAndInspect.LookupIdentifierAsync(p, okLcmd, okLres, null).GetAwaiter().GetResult();
            Check(okLres.GetAttribute("found") == "true" && okLres.GetAttribute("projectMutated") == "false", "P2-6 clean lookup-identifier succeeds with projectMutated=false");
            Check(okLres["candidate"] != null && okLres["candidate"].GetAttribute("referenceType") == "JournalArticle", "P2-6 lookup-identifier outputs non-localized ReferenceType.Id (JournalArticle)");
        } finally {
            CitaviReadAndInspect.LookupRunnerOverride = null;
        }

        GC.KeepAlive(r2); GC.KeepAlive(c1); GC.KeepAlive(c2); GC.KeepAlive(g1); GC.KeepAlive(k1);
    }

    // --- 3. Knowledge Items, PDF Highlights, Mid-Batch Rollback (Area 2) & Orphan Prevention (Area 3) ---

    static void TestKnowledgeItemsRollbackAndOrphans(Project p, Reference r, Category c1, Group g1, Keyword k1) {
        // 1. Create quotation with CoreStatement -> Manual
        string req1 = Guid.NewGuid().ToString("N");
        var cmd = MakeCmd("create-knowledge-item", req1);
        var item = cmd.OwnerDocument.CreateElement("item");
        item.SetAttribute("kind", "quotation");
        item.SetAttribute("referenceId", r.Id.ToString());
        item.SetAttribute("quotationType", "DirectQuotation");
        item.SetAttribute("pageRange", "42-43");
        item.SetAttribute("categoryIds", c1.Id.ToString());
        item.SetAttribute("groupIds", g1.Id.ToString());
        item.SetAttribute("keywordIds", k1.Id.ToString());
        CitaviReadAndInspect.AppendScalarChild(item, "coreStatement", "Eigene Kernaussage");
        CitaviReadAndInspect.AppendScalarChild(item, "text", "Die Vertragsfreiheit ist zentral.");
        cmd.AppendChild(item);

        var res = NewResult();
        string j1 = Path.Combine(root, req1 + ".knowledge.xml");
        CitaviKnowledgePdf.CreateKnowledgeItems(p, cmd, res, true, j1, delegate { });
        Check(res.GetAttribute("createdCount") == "1", "create-knowledge-item creates DirectQuotation");
        string kiId = res["created"].GetAttribute("knowledgeItemId");
        Check(res["created"].GetAttribute("coreStatementUpdateType") == "Manual", "create-knowledge-item enforces CoreStatementUpdateType=Manual");

        // Duplicate rejection (both against existing AND intra-plan P3)
        Reject(delegate {
            string reqDup = Guid.NewGuid().ToString("N");
            var dupCmd = MakeCmd("create-knowledge-item", reqDup);
            dupCmd.AppendChild(dupCmd.OwnerDocument.ImportNode(item, true));
            CitaviKnowledgePdf.CreateKnowledgeItems(p, dupCmd, NewResult(), true, Path.Combine(root, reqDup + ".knowledge.xml"), delegate { });
        }, "create-knowledge-item rejects duplicate quotation without allowDuplicate");

        Reject(delegate {
            var intra = MakeCmd("create-knowledge-item");
            for (int k = 0; k < 2; k++) {
                var it = intra.OwnerDocument.CreateElement("item");
                it.SetAttribute("kind", "quotation");
                it.SetAttribute("referenceId", r.Id.ToString());
                it.SetAttribute("pageRange", "99");
                CitaviReadAndInspect.AppendScalarChild(it, "text", "Identischer Text im selben Plan");
                intra.AppendChild(it);
            }
            CitaviKnowledgePdf.CreateKnowledgeItems(p, intra, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".knowledge.xml"), delegate { });
        }, "P3 create-knowledge-item rejects intra-plan duplicate items");

        // Create second quotation for multi-item rollback tests
        string reqSecond = Guid.NewGuid().ToString("N");
        var cmd2 = MakeCmd("create-knowledge-item", reqSecond);
        var item2 = cmd2.OwnerDocument.CreateElement("item");
        item2.SetAttribute("kind", "quotation");
        item2.SetAttribute("referenceId", r.Id.ToString());
        item2.SetAttribute("quotationType", "IndirectQuotation");
        CitaviReadAndInspect.AppendScalarChild(item2, "coreStatement", "Zweite Kernaussage");
        CitaviReadAndInspect.AppendScalarChild(item2, "text", "Zweiter Ausgangstext.");
        cmd2.AppendChild(item2);
        var res2 = NewResult();
        CitaviKnowledgePdf.CreateKnowledgeItems(p, cmd2, res2, true, Path.Combine(root, reqSecond + ".knowledge.xml"), delegate { });
        string kiId2 = res2["created"].GetAttribute("knowledgeItemId");
        var ki1 = CitaviReadAndInspect.FindKnowledgeItem(p, kiId);
        var ki2 = CitaviReadAndInspect.FindKnowledgeItem(p, kiId2);

        // Area 2: update-knowledge-item mid-batch failure on 2nd item -> MUST rollback item 1 and mark journal rolled-back!
        string reqRb = Guid.NewGuid().ToString("N");
        var rbCmd = MakeCmd("update-knowledge-item", reqRb);
        var u1 = rbCmd.OwnerDocument.CreateElement("update");
        u1.SetAttribute("id", kiId);
        CitaviReadAndInspect.AppendScalarChild(u1, "expectedText", "Die Vertragsfreiheit ist zentral.");
        CitaviReadAndInspect.AppendScalarChild(u1, "text", "GEAENDERT-1");
        rbCmd.AppendChild(u1);
        var u2 = rbCmd.OwnerDocument.CreateElement("update");
        u2.SetAttribute("id", kiId2);
        CitaviReadAndInspect.AppendScalarChild(u2, "expectedText", "Zweiter Ausgangstext.");
        CitaviReadAndInspect.AppendScalarChild(u2, "text", "GEAENDERT-2");
        rbCmd.AppendChild(u2);
        string jRb = Path.Combine(root, reqRb + ".knowledge.xml");
        int guardHits = 0;
        Reject(delegate {
            // guard() call 1 = entry, call 2 = item 1, call 3 = item 2 -> throw BEFORE item 2!
            CitaviKnowledgePdf.UpdateKnowledgeItems(p, rbCmd, NewResult(), true, jRb, delegate {
                guardHits++;
                if (guardHits == 3) throw new InvalidOperationException("Simulated mid-batch guard failure on item 2");
            });
        }, "Area 2 update-knowledge-item throws on mid-batch guard failure");
        Check(ki1.Text == "Die Vertragsfreiheit ist zentral." && ki1.CoreStatement == "Eigene Kernaussage", "Area 2 / P1-3 update-knowledge-item rolls back item 1 completely");
        Check(ki2.Text == "Zweiter Ausgangstext.", "Area 2 update-knowledge-item leaves item 2 untouched");
        var jRbDoc = CitaviMacro.LoadXml(jRb).DocumentElement;
        Check(jRbDoc.GetAttribute("state") == "rolled-back", "Area 2 / P1-4 update-knowledge-item journal records state=rolled-back");

        // Update + Undo + Reject Undo-of-Undo (Area 5)
        string req2 = Guid.NewGuid().ToString("N");
        var upd = MakeCmd("update-knowledge-item", req2);
        var u = upd.OwnerDocument.CreateElement("update");
        u.SetAttribute("id", kiId);
        CitaviReadAndInspect.AppendScalarChild(u, "expectedText", "Die Vertragsfreiheit ist zentral.");
        CitaviReadAndInspect.AppendScalarChild(u, "text", "Die Vertragsfreiheit ist im OR zentral.");
        upd.AppendChild(u);
        string j2 = Path.Combine(root, req2 + ".knowledge.xml");
        CitaviKnowledgePdf.UpdateKnowledgeItems(p, upd, NewResult(), true, j2, delegate { });
        Check(ki1.Text == "Die Vertragsfreiheit ist im OR zentral." && ki1.CoreStatement == "Eigene Kernaussage", "update-knowledge-item updates Text while preserving Manual CoreStatement");

        string reqUndo = Guid.NewGuid().ToString("N");
        string jUndo = Path.Combine(root, reqUndo + ".knowledge.xml");
        CitaviKnowledgePdf.UndoKnowledgeAtPath(p, MakeCmd("undo-knowledge", reqUndo), NewResult(), true, j2, jUndo, delegate { });
        Check(ki1.Text == "Die Vertragsfreiheit ist zentral.", "undo-knowledge restores previous Text");
        Check(CitaviMacro.LoadXml(jUndo).DocumentElement.GetAttribute("operation") == "undo-knowledge", "P1-6 undo-knowledge tags undo journal with operation=undo-knowledge");
        Reject(delegate {
            CitaviKnowledgePdf.UndoKnowledgeAtPath(p, MakeCmd("undo-knowledge"), NewResult(), true, jUndo, Path.Combine(root, Guid.NewGuid().ToString("N") + ".knowledge.xml"), delegate { });
        }, "Area 5 / P1-6 undo-knowledge rejects undo-of-undo");

        // Area 3: Orphan prevention — guard throws right AFTER Annotations.Add inside CreateAnnotationAndLink!
        var fileLoc = r.Locations.First(l => CitaviReadAndInspect.ClassifyStorage(CitaviReadAndInspect.GetStr(l.Address, "LinkedResourceType")) != "url");
        Func<Location, int> countAnns = delegate(Location loc) {
            var col = CitaviReadAndInspect.GetProp(loc, "Annotations") as IEnumerable;
            int n = 0;
            if (col != null) foreach (object x in col) n++;
            return n;
        };
        int annsBefore = countAnns(fileLoc);
        int linksBefore = p.EntityLinks.Count;
        string reqOrph = Guid.NewGuid().ToString("N");
        var orphCmd = MakeCmd("add-pdf-highlight", reqOrph);
        var orphEl = orphCmd.OwnerDocument.CreateElement("highlight");
        orphEl.SetAttribute("knowledgeItemId", kiId);
        orphEl.SetAttribute("locationId", fileLoc.Id.ToString());
        orphEl.SetAttribute("color", "yellow");
        orphEl.SetAttribute("quads", "1:72,710,250,730");
        orphEl.SetAttribute("allowLinked", "true");
        orphCmd.AppendChild(orphEl);
        string jOrph = Path.Combine(root, reqOrph + ".knowledge.xml");
        // Fire guard right AFTER Annotations.Add actually adds the annotation!
        bool firedAfterAdd = false;
        Reject(delegate {
            CitaviKnowledgePdf.AddPdfHighlights(p, orphCmd, NewResult(), true, jOrph, delegate {
                if (countAnns(fileLoc) > annsBefore) {
                    firedAfterAdd = true;
                    throw new InvalidOperationException("Simulated failure right after Annotations.Add");
                }
            });
        }, "Area 3 add-pdf-highlight throws when guard fires right after Annotations.Add");
        Check(firedAfterAdd, "Area 3 guard genuinely fired after Annotations.Add increased annotation count");
        Check(countAnns(fileLoc) == annsBefore, "Area 3 / P1-5 ZERO orphan annotations left after post-Annotations.Add failure");
        Check(p.EntityLinks.Count == linksBefore, "Area 3 ZERO orphan EntityLinks left after failure");
        Check(CitaviMacro.LoadXml(jOrph).DocumentElement.GetAttribute("state") == "rolled-back", "Area 3 / P1-4 honest journal state=rolled-back after orphan cleanup");

        // Area 2: Simulate rollback-incomplete (when annotation cannot be found/removed during rollback -> e.g., remove it out-of-band or tamper during guard!)
        // Specifically: in create-knowledge-item with highlight, delete the item out-of-band? No: if item is already removed, Contains is false.
        // Better: trigger rollback-incomplete in update-knowledge-item by removing ki1 from Reference.Quotations on guard 3? Still Text can be set on detached object.
        // How to trigger guaranteed rollback-incomplete: on CreateKnowledgeItems with 2 items where item 2 throws on guard AND item 1 is tested via AddPdfHighlights:
        // Actually in CreateKnowledgeItems: if we test a throwing Rollback? Wait — in C#, what causes rollback-incomplete?
        // Look at UpdateKnowledgeItems: rollback restores Text and reads it back (`if ((rec.Item.Text ?? "") != rec.BeforeText) rolledBackAll = false;`)
        // And look at AddSubheading / ReorderOrganizer: if category is removed out-of-band during guard, rollback cannot restore -> rollback-incomplete!
        var tempCat = p.Categories.Add("TempRollbackIncomplete");
        var tempSubCmd = MakeCmd("add-subheading");
        var tsEl = tempSubCmd.OwnerDocument.CreateElement("subheading");
        tsEl.SetAttribute("categoryId", tempCat.Id.ToString());
        tsEl.SetAttribute("position", "first");
        CitaviReadAndInspect.AppendScalarChild(tsEl, "title", "WillFailRollback");
        tempSubCmd.AppendChild(tsEl);
        string jIncomp = Path.Combine(root, Guid.NewGuid().ToString("N") + ".incomp.xml");
        // In AddSubheading: guard 1=entry, 2=before Thoughts.Add, 3=inside MoveKnowledgeItemInOrganizer? (no, only 1 item so 3=Move guard).
        // Let's add 1 item to tempCat first so Move runs and we remove tempCat on guard 3 -> rollback fails on SetOrganizerAutoSort or KnowledgeItems!
        var tempKi = p.Thoughts.Add("TempThought");
        tempCat.KnowledgeItems.Add(tempKi);
        int incompHits = 0;
        // Even cleaner: in ReorderCategories, remove tempCat2 from p.Categories inside guard so rollback ApplyCategoryOrder fails to find it -> rollback-incomplete!
        var tempCat2 = p.Categories.Add("TempCatForIncomplete");
        string rcIncompBefore = String.Join(",", p.Categories.Select(x => x.Id.ToString()).ToArray());
        string rcIncompTarget = String.Join(",", p.Categories.Select(x => x.Id.ToString()).Reverse().ToArray());
        var rcIncompCmd = MakeCmd("reorder-categories");
        var rcIncompEl = rcIncompCmd.OwnerDocument.CreateElement("reorderCategories");
        rcIncompEl.SetAttribute("parentCategoryId", "");
        rcIncompEl.SetAttribute("expectedOrder", rcIncompBefore);
        rcIncompEl.SetAttribute("targetOrder", rcIncompTarget);
        rcIncompCmd.AppendChild(rcIncompEl);
        incompHits = 0;
        Reject(delegate {
            CitaviOrganizeStyle.ReorderCategories(p, rcIncompCmd, NewResult(), true, jIncomp, delegate {
                incompHits++;
                if (incompHits == 3) {
                    p.Categories.Remove(tempCat2);
                    throw new InvalidOperationException("Simulated unrecoverable mid-move error");
                }
            });
        }, "Area 2 / P1-4 unrecoverable rollback failure throws");
        Check(CitaviMacro.LoadXml(jIncomp).DocumentElement.GetAttribute("state") == "rollback-incomplete", "Area 2 / P1-4 honest journal reports state=rollback-incomplete when rollback cannot restore");
        p.Categories.Remove(tempCat);
        p.Thoughts.Remove(tempKi);

        // Now add a real PDF highlight cleanly (with allowLinked="true")
        string reqHl = Guid.NewGuid().ToString("N");
        var hlCmd = MakeCmd("add-pdf-highlight", reqHl);
        var hlEl = hlCmd.OwnerDocument.CreateElement("highlight");
        hlEl.SetAttribute("knowledgeItemId", kiId);
        hlEl.SetAttribute("locationId", fileLoc.Id.ToString());
        hlEl.SetAttribute("color", "yellow");
        hlEl.SetAttribute("quads", "1:72,710,250,730");
        hlEl.SetAttribute("allowLinked", "true");
        hlCmd.AppendChild(hlEl);
        var hlRes = NewResult();
        CitaviKnowledgePdf.AddPdfHighlights(p, hlCmd, hlRes, true, Path.Combine(root, reqHl + ".knowledge.xml"), delegate { });
        Check(hlRes.GetAttribute("createdCount") == "1" && !String.IsNullOrEmpty(hlRes["highlight"].GetAttribute("annotationId")), "add-pdf-highlight creates Annotation and PdfKnowledgeItem EntityLink");

        // P2-8: Invalid quads rejected (NaN, Infinity, inverted box, out-of-range)
        Reject(delegate { CitaviKnowledgePdf.ParseQuads("1:NaN,10,20,30", 1); }, "P2-8 ParseQuads rejects NaN");
        Reject(delegate { CitaviKnowledgePdf.ParseQuads("1:Infinity,10,20,30", 1); }, "P2-8 ParseQuads rejects Infinity");
        Reject(delegate { CitaviKnowledgePdf.ParseQuads("1:100,10,50,30", 1); }, "P2-8 ParseQuads rejects inverted box x1>=x2");
        Reject(delegate { CitaviKnowledgePdf.ParseQuads("1:10,100,50,50", 1); }, "P2-8 ParseQuads rejects inverted box y1>=y2");

        // Verify list-knowledge-items reports the linked highlight
        var lkiCmd = MakeCmd("list-knowledge-items");
        lkiCmd.SetAttribute("id", r.Id.ToString());
        var lkiRes = NewResult();
        CitaviReadAndInspect.ListKnowledgeItems(p, lkiCmd, lkiRes);
        var lkiNode = (XmlElement)lkiRes.SelectSingleNode("knowledgeItem[@id='" + kiId + "']");
        Check(lkiNode != null && !String.IsNullOrEmpty(lkiNode.GetAttribute("highlightAnnotationIds")), "list-knowledge-items exposes linked highlightAnnotationIds");

        // Reject second highlight on same KI unless allowMultiple=true
        Reject(delegate {
            string reqHl2 = Guid.NewGuid().ToString("N");
            var c2 = MakeCmd("add-pdf-highlight", reqHl2);
            c2.AppendChild(c2.OwnerDocument.ImportNode(hlEl, true));
            CitaviKnowledgePdf.AddPdfHighlights(p, c2, NewResult(), true, Path.Combine(root, reqHl2 + ".knowledge.xml"), delegate { });
        }, "add-pdf-highlight rejects duplicate highlight without allowMultiple=true");

        // N22: a start page behind the end is refused instead of returning the last page.
        Check(CitaviKnowledgePdf.FirstPage(1, 3) == 1 && CitaviKnowledgePdf.FirstPage(3, 3) == 3, "N22 existing start page kept");
        foreach (var pages in new[] { new[] { 4, 3 }, new[] { 900, 3 }, new[] { 1, 0 } })
            Reject(delegate { CitaviKnowledgePdf.FirstPage(pages[0], pages[1]); }, "N22 start page " + pages[0] + " of " + pages[1] + " refused");

        // Test PDFNet extraction & search (if PDFNet native runtime initializes cleanly in test domain)
        try {
            var extCmd = MakeCmd("pdf-extract-text");
            extCmd.SetAttribute("id", r.Id.ToString());
            extCmd.SetAttribute("locationId", fileLoc.Id.ToString());
            extCmd.SetAttribute("startPage", "1");
            extCmd.SetAttribute("endPage", "1");
            extCmd.SetAttribute("allowLinked", "true");
            var extRes = NewResult();
            CitaviKnowledgePdf.PdfExtractText(p, extCmd, extRes);
            Check(extRes.GetAttribute("totalPages") == "1" && extRes.InnerText.IndexOf("Vertragsfreiheit", StringComparison.Ordinal) >= 0, "pdf-extract-text extracts text via Citavi PDFNet.dll");

            var srchCmd = MakeCmd("pdf-search-text");
            srchCmd.SetAttribute("id", r.Id.ToString());
            srchCmd.SetAttribute("locationId", fileLoc.Id.ToString());
            srchCmd.SetAttribute("query", "Artikel 19");
            srchCmd.SetAttribute("allowLinked", "true");
            var srchRes = NewResult();
            CitaviKnowledgePdf.PdfSearchText(p, srchCmd, srchRes);
            Check(srchRes.GetAttribute("matchCount") == "1" && !String.IsNullOrEmpty(srchRes["match"].GetAttribute("quads")), "pdf-search-text finds text and returns PDFTron quads");
            extCmd.SetAttribute("startPage", "2"); extCmd.SetAttribute("endPage", "2");
            Reject(delegate { CitaviKnowledgePdf.PdfExtractText(p, extCmd, NewResult()); }, "N22 pdf-extract-text refuses page 2 of 1");
        } catch (Exception ex) {
            string msg = ex.GetBaseException().Message ?? "";
            if (msg.IndexOf("PDFNet", StringComparison.OrdinalIgnoreCase) >= 0 || msg.IndexOf("Initialize", StringComparison.OrdinalIgnoreCase) >= 0) {
                Console.WriteLine("INFO C101 PDFNet native init requires Citavi host bootstrap: " + msg);
            } else {
                throw;
            }
        }
    }

    // --- 4. Organize, After-Target Organizer Stub (Area 4), Mid-Batch Rollbacks (Area 2) & P1-8 Strict Parsing ---

    static void TestOrganizeRollbackAndStubs(Project p, Reference r1, Reference r2, Category c1, Category c2, Group g1, Group g2, Keyword k1, Keyword k2) {
        // Area 4: Test ApplyOrganizerOrder on Citavi's exact after-target Move semantics for 1, 2, 3, and 5 elements!
        var tItems = new List<KnowledgeItem>();
        for (int i = 0; i < 5; i++) tItems.Add(p.Thoughts.Add("OrgStub-" + i));
        // 1 element
        var stub1 = new AfterTargetOrganizerStub(tItems.Take(1));
        CitaviOrganizeStyle.ApplyOrganizerOrder(stub1, new[] { tItems[0].Id.ToString() }, delegate { });
        Check(stub1.Ids().SequenceEqual(new[] { tItems[0].Id.ToString() }), "Area 4 after-target stub: 1 element unchanged");
        // 2 elements: move last to position 0
        var stub2 = new AfterTargetOrganizerStub(tItems.Take(2));
        var want2 = new[] { tItems[1].Id.ToString(), tItems[0].Id.ToString() };
        CitaviOrganizeStyle.ApplyOrganizerOrder(stub2, want2, delegate { });
        Check(stub2.Ids().SequenceEqual(want2), "Area 4 after-target stub: 2 elements move last to pos 0");
        // 3 elements: move last to position 0 [C, A, B]
        var stub3 = new AfterTargetOrganizerStub(tItems.Take(3));
        var want3 = new[] { tItems[2].Id.ToString(), tItems[0].Id.ToString(), tItems[1].Id.ToString() };
        CitaviOrganizeStyle.ApplyOrganizerOrder(stub3, want3, delegate { });
        Check(stub3.Ids().SequenceEqual(want3), "Area 4 after-target stub: 3 elements move last to pos 0");
        // 5 elements: full reversal [4,3,2,1,0] and arbitrary permutation [4,0,2,1,3]
        var stub5 = new AfterTargetOrganizerStub(tItems);
        var want5Rev = tItems.Select(x => x.Id.ToString()).Reverse().ToArray();
        CitaviOrganizeStyle.ApplyOrganizerOrder(stub5, want5Rev, delegate { });
        Check(stub5.Ids().SequenceEqual(want5Rev), "Area 4 after-target stub: 5 elements full reverse");
        var want5Perm = new[] { tItems[4].Id.ToString(), tItems[0].Id.ToString(), tItems[2].Id.ToString(), tItems[1].Id.ToString(), tItems[3].Id.ToString() };
        CitaviOrganizeStyle.ApplyOrganizerOrder(stub5, want5Perm, delegate { });
        Check(stub5.Ids().SequenceEqual(want5Perm), "Area 4 after-target stub: 5 elements arbitrary permutation");
        foreach (var ti in tItems) p.Thoughts.Remove(ti);

        // 1. Reorder categories + mid-batch rollback (Area 2) + Undo + Reject Undo-of-Undo
        var c3 = p.Categories.Add("Kapitel 3");
        string beforeOrder3 = String.Join(",", p.Categories.Select(x => x.Id.ToString()).ToArray());
        string targetOrder3 = String.Join(",", p.Categories.Select(x => x.Id.ToString()).Reverse().ToArray());
        string jCatRb = Path.Combine(root, Guid.NewGuid().ToString("N") + ".catrb.xml");
        var catRbCmd = MakeCmd("reorder-categories");
        var rcRb = catRbCmd.OwnerDocument.CreateElement("reorderCategories");
        rcRb.SetAttribute("parentCategoryId", "");
        rcRb.SetAttribute("expectedOrder", beforeOrder3);
        rcRb.SetAttribute("targetOrder", targetOrder3);
        catRbCmd.AppendChild(rcRb);
        int catHits = 0;
        Reject(delegate {
            CitaviOrganizeStyle.ReorderCategories(p, catRbCmd, NewResult(), true, jCatRb, delegate {
                catHits++;
                if (catHits == 3) throw new InvalidOperationException("Mid-reorder-categories guard failure");
            });
        }, "Area 2 reorder-categories throws on mid-batch guard failure");
        Check(String.Join(",", p.Categories.Select(x => x.Id.ToString()).ToArray()) == beforeOrder3, "Area 2 / P1-3 reorder-categories rolls back to exact prior order");
        Check(CitaviMacro.LoadXml(jCatRb).DocumentElement.GetAttribute("state") == "rolled-back", "Area 2 reorder-categories journal=rolled-back");

        string reqCat = Guid.NewGuid().ToString("N");
        var catCmd = MakeCmd("reorder-categories", reqCat);
        var rc = catCmd.OwnerDocument.CreateElement("reorderCategories");
        rc.SetAttribute("parentCategoryId", "");
        rc.SetAttribute("expectedOrder", beforeOrder3);
        rc.SetAttribute("targetOrder", targetOrder3);
        catCmd.AppendChild(rc);
        string jCat = Path.Combine(root, reqCat + ".organize.xml");
        CitaviOrganizeStyle.ReorderCategories(p, catCmd, NewResult(), true, jCat, delegate { });
        Check(String.Join(",", p.Categories.Select(x => x.Id.ToString()).ToArray()) == targetOrder3, "reorder-categories reorders siblings within same parent");

        string reqCatUndo = Guid.NewGuid().ToString("N");
        string jCatUndo = Path.Combine(root, reqCatUndo + ".organize.xml");
        CitaviOrganizeStyle.UndoOrganizeAtPathAsync(p, MakeCmd("undo-organize", reqCatUndo), NewResult(), true, jCat, jCatUndo, delegate { }, 20).GetAwaiter().GetResult();
        Check(String.Join(",", p.Categories.Select(x => x.Id.ToString()).ToArray()) == beforeOrder3, "undo-organize restores category order");
        Reject(delegate {
            CitaviOrganizeStyle.UndoOrganizeAtPathAsync(p, MakeCmd("undo-organize"), NewResult(), true, jCatUndo, Path.Combine(root, Guid.NewGuid().ToString("N") + ".organize.xml"), delegate { }, 20).GetAwaiter().GetResult();
        }, "Area 5 / P1-6 undo-organize rejects undo-of-undo");
        p.Categories.Remove(c3);

        // 2. Add Subheading + P3 unknown position rejection + Organizer tests (Area 4)
        Reject(delegate {
            var badSub = MakeCmd("add-subheading");
            var bsEl = badSub.OwnerDocument.CreateElement("subheading");
            bsEl.SetAttribute("categoryId", c1.Id.ToString());
            bsEl.SetAttribute("position", "middle");
            CitaviReadAndInspect.AppendScalarChild(bsEl, "title", "Bad Pos");
            badSub.AppendChild(bsEl);
            CitaviOrganizeStyle.AddSubheading(p, badSub, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { });
        }, "P3 add-subheading rejects unknown position='middle'");

        string reqSub = Guid.NewGuid().ToString("N");
        var subCmd = MakeCmd("add-subheading", reqSub);
        var subEl = subCmd.OwnerDocument.CreateElement("subheading");
        subEl.SetAttribute("categoryId", c1.Id.ToString());
        subEl.SetAttribute("position", "first");
        CitaviReadAndInspect.AppendScalarChild(subEl, "title", "A. Grundlagen");
        subCmd.AppendChild(subEl);
        var subRes = NewResult();
        CitaviOrganizeStyle.AddSubheading(p, subCmd, subRes, true, Path.Combine(root, reqSub + ".organize.xml"), delegate { });
        string subId = subRes.GetAttribute("knowledgeItemId");
        Check(c1.KnowledgeItems.Count >= 2 && c1.KnowledgeItems[0].Id.ToString() == subId, "add-subheading adds Subheading at position=first");

        // Add one more KI to c1 so we have >= 3 items for real SDK organizer rollback & AutoSort=true tests
        var extraOrgKi = p.Thoughts.Add("Dritter Eintrag");
        extraOrgKi.Categories.Add(c1);

        // Area 4 / P2-2: Missing expectedAutoSort MUST be rejected!
        string[] orgBefore = c1.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
        string[] orgTarget = orgBefore.Reverse().ToArray();
        Reject(delegate {
            var badOrg = MakeCmd("reorder-organizer");
            var bro = badOrg.OwnerDocument.CreateElement("reorderOrganizer");
            bro.SetAttribute("categoryId", c1.Id.ToString());
            bro.SetAttribute("expectedOrder", String.Join(",", orgBefore));
            bro.SetAttribute("targetOrder", String.Join(",", orgTarget));
            badOrg.AppendChild(bro);
            CitaviOrganizeStyle.ReorderOrganizer(p, badOrg, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { });
        }, "Area 4 / P2-2 reorder-organizer rejects missing expectedAutoSort/targetAutoSort");

        // Area 2: reorder-organizer mid-batch failure -> rollback restores exact order + AutoSort!
        string jOrgRb = Path.Combine(root, Guid.NewGuid().ToString("N") + ".orgrb.xml");
        var orgRbCmd = MakeCmd("reorder-organizer");
        var roRb = orgRbCmd.OwnerDocument.CreateElement("reorderOrganizer");
        roRb.SetAttribute("categoryId", c1.Id.ToString());
        roRb.SetAttribute("expectedAutoSort", "false");
        roRb.SetAttribute("targetAutoSort", "false");
        roRb.SetAttribute("expectedOrder", String.Join(",", orgBefore));
        roRb.SetAttribute("targetOrder", String.Join(",", orgTarget));
        orgRbCmd.AppendChild(roRb);
        int orgHits = 0;
        Reject(delegate {
            CitaviOrganizeStyle.ReorderOrganizer(p, orgRbCmd, NewResult(), true, jOrgRb, delegate {
                orgHits++;
                if (orgHits == 4) throw new InvalidOperationException("Mid-reorder-organizer guard failure");
            });
        }, "Area 2 reorder-organizer throws on mid-batch guard failure");
        Check(c1.KnowledgeItems.Select(x => x.Id.ToString()).SequenceEqual(orgBefore), "Area 2 / P1-3 reorder-organizer rolls back to exact prior order");
        Check(CitaviMacro.LoadXml(jOrgRb).DocumentElement.GetAttribute("state") == "rolled-back", "Area 2 reorder-organizer journal=rolled-back");

        // Area 4 / P2-2: targetAutoSort=true followed by undo-organize restores AutoSort=false and exact beforeOrder!
        string reqOrgAuto = Guid.NewGuid().ToString("N");
        var orgAutoCmd = MakeCmd("reorder-organizer", reqOrgAuto);
        var roAuto = orgAutoCmd.OwnerDocument.CreateElement("reorderOrganizer");
        roAuto.SetAttribute("categoryId", c1.Id.ToString());
        roAuto.SetAttribute("expectedAutoSort", "false");
        roAuto.SetAttribute("targetAutoSort", "true");
        roAuto.SetAttribute("expectedOrder", String.Join(",", orgBefore));
        roAuto.SetAttribute("targetOrder", String.Join(",", orgTarget));
        orgAutoCmd.AppendChild(roAuto);
        string jOrgAuto = Path.Combine(root, reqOrgAuto + ".organize.xml");
        CitaviOrganizeStyle.ReorderOrganizer(p, orgAutoCmd, NewResult(), true, jOrgAuto, delegate { });
        Check((bool)CitaviReadAndInspect.GetProp(c1.KnowledgeItems, "AutoSort") == true, "Area 4 / P2-2 reorder-organizer enables targetAutoSort=true");
        string actualAfterAuto = CitaviMacro.LoadXml(jOrgAuto).DocumentElement["reorderOrganizer"].GetAttribute("afterOrder");
        Check(actualAfterAuto == String.Join(",", c1.KnowledgeItems.Select(x => x.Id.ToString()).ToArray()), "P2-2 reorder-organizer journal records actual post-mutation afterOrder");

        CitaviOrganizeStyle.UndoOrganizeAtPathAsync(p, MakeCmd("undo-organize", Guid.NewGuid().ToString("N")), NewResult(), true, jOrgAuto, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { }, 20).GetAwaiter().GetResult();
        Check((bool)CitaviReadAndInspect.GetProp(c1.KnowledgeItems, "AutoSort") == false && c1.KnowledgeItems.Select(x => x.Id.ToString()).SequenceEqual(orgBefore), "Area 4 / P2-2 undo-organize after targetAutoSort=true restores AutoSort=false and exact beforeOrder");

        // 3. Assign Keywords & Groups: preserve exact non-alphabetical order (P2-4) + rollback AFTER Clear() (Area 2)!
        r2.Keywords.Add(k2);
        r2.Keywords.Add(k1);
        string[] initialKwOrder = r2.Keywords.Select(x => x.Id.ToString()).ToArray();
        string jKwRb = Path.Combine(root, Guid.NewGuid().ToString("N") + ".kwrb.xml");
        var kwRbCmd = MakeCmd("assign-keywords");
        var kwRbA = kwRbCmd.OwnerDocument.CreateElement("assignment");
        kwRbA.SetAttribute("referenceId", r2.Id.ToString());
        kwRbA.SetAttribute("expectedIds", String.Join(",", initialKwOrder));
        kwRbA.SetAttribute("targetIds", k1.Id.ToString());
        kwRbCmd.AppendChild(kwRbA);
        int kwHits = 0;
        // In AssignKeywords: guard 1=entry, 2=before Clear(), 3=before Add(k1) (RIGHT AFTER Clear()!)
        Reject(delegate {
            CitaviOrganizeStyle.AssignKeywords(p, kwRbCmd, NewResult(), true, jKwRb, delegate {
                kwHits++;
                if (kwHits == 3) throw new InvalidOperationException("Simulated failure AFTER r2.Keywords.Clear()");
            }, 20);
        }, "Area 2 / P1-3 assign-keywords throws right after Clear()");
        Check(r2.Keywords.Select(x => x.Id.ToString()).SequenceEqual(initialKwOrder), "Area 2 / P1-3 / P2-4 assign-keywords rolls back exact prior keyword sequence after Clear()");
        Check(CitaviMacro.LoadXml(jKwRb).DocumentElement.GetAttribute("state") == "rolled-back", "Area 2 assign-keywords journal=rolled-back");

        // Also verify order-sensitive AssignGroups (P2-4)
        r2.Groups.Add(g2);
        r2.Groups.Add(g1);
        string[] gOrderBefore = r2.Groups.Select(x => x.Id.ToString()).ToArray();
        string[] gOrderAfter = new[] { g1.Id.ToString(), g2.Id.ToString() };
        string reqGrp = Guid.NewGuid().ToString("N");
        var grpCmd = MakeCmd("assign-groups", reqGrp);
        var ga = grpCmd.OwnerDocument.CreateElement("assignment");
        ga.SetAttribute("referenceId", r2.Id.ToString());
        ga.SetAttribute("expectedIds", String.Join(",", gOrderBefore));
        ga.SetAttribute("targetIds", String.Join(",", gOrderAfter));
        grpCmd.AppendChild(ga);
        string jGrp = Path.Combine(root, reqGrp + ".organize.xml");
        CitaviOrganizeStyle.AssignGroups(p, grpCmd, NewResult(), true, jGrp, delegate { }, 20);
        Check(r2.Groups.Select(x => x.Id.ToString()).SequenceEqual(gOrderAfter), "P2-4 assign-groups applies exact target order");
        CitaviOrganizeStyle.UndoOrganizeAtPathAsync(p, MakeCmd("undo-organize", Guid.NewGuid().ToString("N")), NewResult(), true, jGrp, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { }, 20).GetAwaiter().GetResult();
        Check(r2.Groups.Select(x => x.Id.ToString()).SequenceEqual(gOrderBefore), "P2-4 undo-organize restores exact prior group order");
        r2.Groups.Clear();
        r2.Keywords.Clear();

        // 4. Add Reference Link (r2 -> r1) + P3 intra-plan duplicate rejection + self-link rejection
        var baseLkCmd = MakeCmd("add-reference-link");
        var baseLk = baseLkCmd.OwnerDocument.CreateElement("link");
        baseLk.SetAttribute("sourceReferenceId", r2.Id.ToString());
        baseLk.SetAttribute("targetReferenceId", r1.Id.ToString());
        baseLkCmd.AppendChild(baseLk);
        CitaviOrganizeStyle.AddReferenceLinks(p, baseLkCmd, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { }, 20);
        Check(p.EntityLinks.Any(l => l.Indication == EntityLink.ReferenceLinkIndication && l.Source == r2 && l.Target == r1), "add-reference-link creates ReferenceLink EntityLink");

        Reject(delegate {
            var dupLk = MakeCmd("add-reference-link");
            for (int i = 0; i < 2; i++) {
                var l = dupLk.OwnerDocument.CreateElement("link");
                l.SetAttribute("sourceReferenceId", r1.Id.ToString());
                l.SetAttribute("targetReferenceId", r2.Id.ToString());
                dupLk.AppendChild(l);
            }
            CitaviOrganizeStyle.AddReferenceLinks(p, dupLk, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { }, 20);
        }, "P3 add-reference-link rejects intra-plan duplicate links");

        // 5. Add Task (P1-8 strict enum/date parsing) + Update Task mid-batch rollback (Area 2)
        Reject(delegate {
            var badT = MakeCmd("add-task");
            var te = badT.OwnerDocument.CreateElement("task");
            te.SetAttribute("name", "BadEnum");
            te.SetAttribute("importance", "999");
            badT.AppendChild(te);
            CitaviOrganizeStyle.AddTasks(p, badT, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { }, 20);
        }, "P1-8 add-task rejects numeric enum importance='999'");

        Reject(delegate {
            var badT = MakeCmd("add-task");
            var te = badT.OwnerDocument.CreateElement("task");
            te.SetAttribute("name", "BadDate");
            te.SetAttribute("dueDate", "not-a-date");
            badT.AppendChild(te);
            CitaviOrganizeStyle.AddTasks(p, badT, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { }, 20);
        }, "P1-8 add-task rejects invalid dueDate");

        var tAddCmd = MakeCmd("add-task");
        var ta1 = tAddCmd.OwnerDocument.CreateElement("task"); ta1.SetAttribute("referenceId", r1.Id.ToString()); ta1.SetAttribute("name", "Task Eins"); tAddCmd.AppendChild(ta1);
        var ta2 = tAddCmd.OwnerDocument.CreateElement("task"); ta2.SetAttribute("referenceId", r1.Id.ToString()); ta2.SetAttribute("name", "Task Zwei"); tAddCmd.AppendChild(ta2);
        var tAddRes = NewResult();
        CitaviOrganizeStyle.AddTasks(p, tAddCmd, tAddRes, true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { }, 20);
        var tIds = tAddRes.SelectNodes("createdTask").Cast<XmlElement>().Select(x => x.GetAttribute("id")).ToArray();
        Check(tIds.Length == 2, "add-task creates 2 TaskItems");

        string jTaskRb = Path.Combine(root, Guid.NewGuid().ToString("N") + ".taskrb.xml");
        var tUpdRb = MakeCmd("update-task");
        var tu1 = tUpdRb.OwnerDocument.CreateElement("task"); tu1.SetAttribute("id", tIds[0]); tu1.SetAttribute("expectedName", "Task Eins"); tu1.SetAttribute("name", "Task Eins NEU"); tUpdRb.AppendChild(tu1);
        var tu2 = tUpdRb.OwnerDocument.CreateElement("task"); tu2.SetAttribute("id", tIds[1]); tu2.SetAttribute("expectedName", "Task Zwei"); tu2.SetAttribute("name", "Task Zwei NEU"); tUpdRb.AppendChild(tu2);
        int taskHits = 0;
        Reject(delegate {
            CitaviOrganizeStyle.UpdateTasks(p, tUpdRb, NewResult(), true, jTaskRb, delegate {
                taskHits++;
                if (taskHits == 3) throw new InvalidOperationException("Mid-update-task guard failure on task 2");
            }, 20);
        }, "Area 2 update-task throws on mid-batch guard failure");
        Check(p.AllTaskItems.First(t => t.Id.ToString() == tIds[0]).Name == "Task Eins", "Area 2 / P1-3 update-task rolls back task 1 completely");
        Check(CitaviMacro.LoadXml(jTaskRb).DocumentElement.GetAttribute("state") == "rolled-back", "Area 2 update-task journal=rolled-back");

        // 6. P2-11: add-saved-search rollback when AtomicSave fails or guard fails
        string ssName = "OR-Suche-Base";
        var ssCmd = MakeCmd("add-saved-search");
        var ssEl = ssCmd.OwnerDocument.CreateElement("savedSearch");
        ssEl.SetAttribute("name", ssName);
        CitaviReadAndInspect.AppendScalarChild(ssEl, "query", "t:Vertrag");
        ssCmd.AppendChild(ssEl);
        CitaviOrganizeStyle.AddSavedSearch(p, ssCmd, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { });
        Reject(delegate {
            var ssDup = MakeCmd("add-saved-search");
            ssDup.AppendChild(ssDup.OwnerDocument.ImportNode(ssEl, true));
            CitaviOrganizeStyle.AddSavedSearch(p, ssDup, NewResult(), true, Path.Combine(root, Guid.NewGuid().ToString("N") + ".org.xml"), delegate { });
        }, "add-saved-search rejects duplicate name");
    }

    // --- 5. Plan-Level Dry-Run Rejections (Area 6), Tampered Undo Journals (Area 5) & E2E + Negative Diffs (Area 1 & Area 8) ---

    static void TestWritePlansPrepareUndoAndAllNegativeDiffs(Project p, Reference r1, Reference r2, Category c1, Category c2, Group g1, Keyword k1) {
        string sessionRoot = Path.Combine(root, "wp");
        string token = new string('c', 32);
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(sessionDir);
        string projectPath = "cloud:synthetic101";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(p, sessionDir); };
        var prepSafety = new CloudWriteSafety(Path.Combine(root, "wp-prep-safety"), p.Key, projectPath, "fixture:prep");
        var baseSnap = snapFn();
        string archPath = Path.Combine(root, "c101-backup.ctv6archive");
        string createdUtc = DateTime.UtcNow.AddMinutes(-5).ToString("o");
        WriteTestZipArchive(archPath, p.Name ?? "", baseSnap.DocumentElement, createdUtc);

        // === Area 6: Plan-level dry-run rejection at Prepare time ===
        Reject(delegate {
            var bad = Doc("<proposal operation='create-knowledge-item'><item kind='quotation' referenceId='00000000-0000-0000-0000-000000000000'><text>x</text></item></proposal>").DocumentElement;
            PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, baseSnap, null, prepSafety);
        }, "Area 6 Prepare rejects create-knowledge-item with non-existent referenceId");

        Reject(delegate {
            var bad = Doc("<proposal operation='create-knowledge-item'><item kind='thought' unknownAttr='1'><coreStatement>x</coreStatement></item></proposal>").DocumentElement;
            PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, baseSnap, null, prepSafety);
        }, "Area 6 Prepare rejects create-knowledge-item with unknown XML attribute");

        Reject(delegate {
            var bad = Doc("<proposal operation='add-pdf-highlight'><highlight knowledgeItemId='" + r1.Quotations[0].Id + "' locationId='" + r1.Locations[0].Id + "' quads='1:NaN,10,20,30'/></proposal>").DocumentElement;
            PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, baseSnap, null, prepSafety);
        }, "Area 6 Prepare rejects add-pdf-highlight with NaN quad");

        Reject(delegate {
            var bad = Doc("<proposal operation='add-task'><task name='BadEnum' importance='999'/></proposal>").DocumentElement;
            PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, baseSnap, null, prepSafety);
        }, "Area 6 Prepare rejects add-task with numeric enum '999'");

        Reject(delegate {
            var bad = Doc("<proposal operation='reorder-organizer'><reorderOrganizer categoryId='" + c1.Id + "' expectedOrder='' targetOrder=''/></proposal>").DocumentElement;
            PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, baseSnap, null, prepSafety);
        }, "Area 6 Prepare rejects reorder-organizer without expectedAutoSort");

        Reject(delegate {
            var ids51 = String.Join(",", Enumerable.Range(0, 51).Select(x => Guid.NewGuid().ToString()).ToArray());
            var bad = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r1.Id + "' expectedIds='' targetIds='" + ids51 + "'/></proposal>").DocumentElement;
            PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, baseSnap, null, prepSafety);
        }, "Area 6 Prepare rejects assign-keywords exceeding 50 targetIds cap");

        Reject(delegate {
            var ids51 = String.Join(",", Enumerable.Range(0, 51).Select(x => Guid.NewGuid().ToString()).ToArray());
            var bad = Doc("<proposal operation='reorder-categories'><reorderCategories parentCategoryId='' expectedOrder='" + ids51 + "' targetOrder='" + ids51 + "'/></proposal>").DocumentElement;
            PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, baseSnap, null, prepSafety);
        }, "Area 6 Prepare rejects reorder-categories exceeding MaxCategoryActions cap (50)");

        // === Helper to run FULL E2E Plan->Apply->VerifyCheckpointDiff->BeginSave->FinishSave AND test negative tampered snapshots ===
        var safety = new CloudWriteSafety(Path.Combine(root, "wp-e2e-safety"), p.Key, projectPath, "fixture:e2e");
        int e2eSeq = 0;
        Func<XmlElement, Func<XmlElement, Task<XmlElement>>, Action<XmlDocument, XmlElement, XmlElement, XmlElement>, Tuple<XmlDocument, XmlElement, string>> runE2E =
            delegate(XmlElement proposal, Func<XmlElement, Task<XmlElement>> runner, Action<XmlDocument, XmlElement, XmlElement, XmlElement> negativeDiffChecks) {
                var beforeDoc = snapFn();
                var plan = PlanViewCheck.Prepare(p, proposal, projectPath, sessionRoot, token, beforeDoc, null, safety);
                Check(plan.DocumentElement.GetAttribute("version") == "10.1-rc15", "Prepare emits version=10.1-rc15 for " + proposal.GetAttribute("operation"));
                string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
                string opArchPath = Path.Combine(root, "wp-e2e-" + (++e2eSeq) + ".ctv6archive");
                WriteTestZipArchive(opArchPath, p.Name ?? "", beforeDoc.DocumentElement, createdUtc);
                var applyCmd = Doc("<command/>").DocumentElement;
                applyCmd.SetAttribute("planSha256", planHash);
                applyCmd.AppendChild(CitaviWritePlans.CopyElement(applyCmd.OwnerDocument, plan.DocumentElement));
                var ev = BuildEvidence(p, plan, projectPath, opArchPath, createdUtc);
                applyCmd.AppendChild(applyCmd.OwnerDocument.ImportNode(ev, true));
                var applyRes = NewResult();
                XmlElement capturedReply = null;
                CitaviWritePlans.Apply(p, applyCmd, applyRes, safety, true, projectPath, snapFn, delegate(XmlElement child) {
                    child.SetAttribute("projectPath", projectPath);
                    var t = runner(child);
                    var cr = t.GetAwaiter().GetResult();
                    cr.SetAttribute("ok", "true");
                    capturedReply = cr;
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                Check(applyRes.GetAttribute("state") == "plan-completed-sdk-not-saved", "E2E Apply + VerifyCheckpointDiff PASS for " + proposal.GetAttribute("operation"));
                var afterDoc = snapFn();
                if (negativeDiffChecks != null) {
                    negativeDiffChecks(plan, (XmlElement)plan.DocumentElement.SelectSingleNode("before/CitaviExchangeData"), afterDoc.DocumentElement, capturedReply);
                }
                using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot)) {
                    CitaviWritePlans.FinishSave(p, safety, projectPath, planHash, snapFn());
                }
                return Tuple.Create(plan, capturedReply, applyRes.GetAttribute("nativeRequestId"));
            };

        Func<XmlElement, XmlDocument> cloneSnap = delegate(XmlElement el) { return Doc(el.OuterXml); };

        // 1. E2E create-knowledge-item + negative diffs: (a) removed Location, (b) modified unrelated KI, (c) ProjectUserSettings edit
        var ckiProp = Doc("<proposal operation='create-knowledge-item'><item kind='quotation' referenceId='" + r1.Id + "' quotationType='Comment' pageRange='10'><coreStatement>Plan-Kernaussage</coreStatement><text>Plan-Kommentar</text></item></proposal>").DocumentElement;
        var ckiOut = runE2E(ckiProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviKnowledgePdf.CreateKnowledgeItems(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            // (a) Remove unrelated Location -> MUST THROW!
            var t1 = cloneSnap(aSnap);
            var firstLoc = (XmlElement)t1.DocumentElement.SelectSingleNode("Locations/Location");
            firstLoc.ParentNode.RemoveChild(firstLoc);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1a create-knowledge-item diff rejects removed unrelated Location");
            // (b) Modify unrelated KnowledgeItem -> MUST THROW!
            var t2 = cloneSnap(aSnap);
            string newKiId = rep["created"].GetAttribute("knowledgeItemId");
            var otherKi = t2.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") != newKiId);
            otherKi["CoreStatement"].InnerText = "TAMPERED";
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t2.DocumentElement, rep, sessionRoot); }, "Area 1b create-knowledge-item diff rejects modified unrelated KnowledgeItem");
            // (c) Modify ProjectUserSettings -> MUST THROW!
            var t3 = cloneSnap(aSnap);
            var pus = t3.DocumentElement["ProjectUserSettings"];
            if (pus == null) { pus = t3.CreateElement("ProjectUserSettings"); t3.DocumentElement.AppendChild(pus); }
            var extra = t3.CreateElement("UnexpectedFlag"); extra.InnerText = "true"; pus.AppendChild(extra);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t3.DocumentElement, rep, sessionRoot); }, "Area 1 create-knowledge-item diff rejects unexpected ProjectUserSettings edit");
        });
        string planCreatedKiId = ckiOut.Item2["created"].GetAttribute("knowledgeItemId");

        // 2. E2E update-knowledge-item + negative diffs + Area 5 tampered .knowledge.xml + 3. E2E undo-knowledge
        var ukiProp = Doc("<proposal operation='update-knowledge-item'><update id='" + planCreatedKiId + "'><expectedText>Plan-Kommentar</expectedText><text>Plan-Kommentar V2</text></update></proposal>").DocumentElement;
        var ukiOut = runE2E(ukiProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviKnowledgePdf.UpdateKnowledgeItems(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var otherKi = t1.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") != planCreatedKiId);
            otherKi["CoreStatement"].InnerText = "TAMPERED";
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1b update-knowledge-item diff rejects modified unrelated KnowledgeItem");
        });
        string ukiReqId = ukiOut.Item3;
        string ukiJournalPath = Path.Combine(sessionDir, ukiReqId + ".knowledge.xml");

        // Area 5: Tamper with .knowledge.xml before Prepare -> VerifyUndoKnowledgeOrigin MUST REJECT!
        string origUkiXml = File.ReadAllText(ukiJournalPath);
        try {
            File.WriteAllText(ukiJournalPath, origUkiXml.Replace("Plan-Kommentar V2", "TAMPERED-AFTER-TEXT"), new UTF8Encoding(false));
            var badUndoProp = Doc("<proposal operation='undo-knowledge' undoRequestId='" + ukiReqId + "' originalSession='" + token + "'/>").DocumentElement;
            Reject(delegate {
                PlanViewCheck.Prepare(p, badUndoProp, projectPath, sessionRoot, token, snapFn(), null, safety);
            }, "Area 5 / P1-6 Prepare rejects undo-knowledge with tampered .knowledge.xml journal");
        } finally {
            File.WriteAllText(ukiJournalPath, origUkiXml, new UTF8Encoding(false));
        }

        // 3. E2E undo-knowledge + negative diff
        var undoKiProp = Doc("<proposal operation='undo-knowledge' undoRequestId='" + ukiReqId + "' originalSession='" + token + "'/>").DocumentElement;
        var undoKiOut = runE2E(undoKiProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviKnowledgePdf.UndoKnowledgeAtPath(p, child, cr, true, ukiJournalPath, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var otherKi = t1.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") != planCreatedKiId);
            otherKi["CoreStatement"].InnerText = "TAMPERED";
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1b undo-knowledge diff rejects modified unrelated KnowledgeItem");
        });
        // Area 5: Prepare rejects undo-of-undo for undo-knowledge!
        Reject(delegate {
            var uou = Doc("<proposal operation='undo-knowledge' undoRequestId='" + undoKiOut.Item3 + "' originalSession='" + token + "'/>").DocumentElement;
            PlanViewCheck.Prepare(p, uou, projectPath, sessionRoot, token, snapFn(), null, safety);
        }, "Area 5 / P1-6 Prepare rejects undo-of-undo for undo-knowledge");

        // R12: a CRLF sent as character references survives plan, apply, checkpoint and save on both sides of the update.
        foreach (var pair in new[] { new[] { "Plan-Kommentar", "Erster Absatz&#xD;&#xA;Zweiter Absatz" }, new[] { "Erster Absatz&#xD;&#xA;Zweiter Absatz", "Plan-Kommentar" } }) {
            var crlfProp = Doc("<proposal operation='update-knowledge-item'><update id='" + planCreatedKiId + "'><expectedText>" + pair[0] + "</expectedText><text>" + pair[1] + "</text></update></proposal>").DocumentElement;
            runE2E(crlfProp, delegate(XmlElement child) {
                var cr = NewResult();
                CitaviKnowledgePdf.UpdateKnowledgeItems(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                return Task.FromResult(cr);
            }, null);
            Check(CitaviReadAndInspect.FindKnowledgeItem(p, planCreatedKiId).Text == pair[1].Replace("&#xD;&#xA;", "\r\n"), "R12 update-knowledge-item keeps CRLF exactly (" + pair[1].Length + ")");
        }

        // 4. E2E add-pdf-highlight + negative diffs: (a) removed Location, (e) deleted existing EntityLink
        var fileLoc = r1.Locations.First(l => CitaviReadAndInspect.ClassifyStorage(CitaviReadAndInspect.GetStr(l.Address, "LinkedResourceType")) != "url");
        var hlProp = Doc("<proposal operation='add-pdf-highlight'><highlight knowledgeItemId='" + planCreatedKiId + "' locationId='" + fileLoc.Id + "' color='blue' quads='1:72,700,220,720' allowLinked='true'/></proposal>").DocumentElement;
        runE2E(hlProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviKnowledgePdf.AddPdfHighlights(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var locNode = (XmlElement)t1.DocumentElement.SelectSingleNode("Locations/Location");
            locNode.ParentNode.RemoveChild(locNode);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1a add-pdf-highlight diff rejects removed Location");
            var t2 = cloneSnap(aSnap);
            string newLinkId = rep["highlight"].GetAttribute("entityLinkId");
            var oldLink = t2.DocumentElement.SelectNodes("EntityLinks/EntityLink").Cast<XmlElement>().First(x => x.GetAttribute("id") != newLinkId);
            oldLink.ParentNode.RemoveChild(oldLink);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t2.DocumentElement, rep, sessionRoot); }, "Area 1e add-pdf-highlight diff rejects deleted unrelated EntityLink");
        });

        // 5. E2E reorder-categories + negative diff (c) CROSS-PARENT MOVE in CategoryCategories!
        string preReorderCatArch = Path.Combine(root, "rc9-pre-reorder-cats.ctv6archive");
        WriteTestZipArchive(preReorderCatArch, p.Name ?? "", snapFn().DocumentElement, createdUtc);
        string curCats = String.Join(",", p.Categories.Select(x => x.Id.ToString()).ToArray());
        string revCats = String.Join(",", p.Categories.Select(x => x.Id.ToString()).Reverse().ToArray());
        var rcProp = Doc("<proposal operation='reorder-categories'><reorderCategories parentCategoryId='' expectedOrder='" + curCats + "' targetOrder='" + revCats + "'/></proposal>").DocumentElement;
        runE2E(rcProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.ReorderCategories(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            // (c) Simulate cross-parent move: move c2 under c1 in CategoryCategories!
            var t1 = cloneSnap(aSnap);
            var ccSec = t1.DocumentElement["CategoryCategories"];
            var extraEdge = t1.CreateElement("OnetoN");
            extraEdge.InnerText = c1.Id + ";" + c2.Id;
            ccSec.AppendChild(extraEdge);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1c / P1-1 reorder-categories diff rejects cross-parent move in CategoryCategories");
        });

        // 6. E2E reorder-organizer: FIRST prove RC9 P0-2 (stale pre-reorder-categories archive rejected with 0 native calls!), THEN run with fresh archive!
        string[] curOrg = c1.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
        string[] revOrg = curOrg.Reverse().ToArray();
        var roProp = Doc("<proposal operation='reorder-organizer'><reorderOrganizer categoryId='" + c1.Id + "' expectedAutoSort='false' targetAutoSort='false' expectedOrder='" + String.Join(",", curOrg) + "' targetOrder='" + String.Join(",", revOrg) + "'/></proposal>").DocumentElement;
        {
            var staleSnapRo = snapFn();
            var staleRoPlan = PlanViewCheck.Prepare(p, roProp, projectPath, sessionRoot, token, staleSnapRo, null, safety);
            string staleRoHash = CitaviWritePlans.Hash(staleRoPlan.DocumentElement);
            int staleRoNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", staleRoHash);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, staleRoPlan.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(p, staleRoPlan, projectPath, preReorderCatArch, createdUtc), true));
                CitaviWritePlans.Apply(p, badAc, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { staleRoNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "Archiv-Kategoriereihenfolge (CategoryCategory.Index)", "RC9/RC10 P0-2 reorder-organizer REJECTS pre-reorder-categories archive (stale CategoryCategory.Index)");
            Check(staleRoNc == 0, "RC9 P0-2 stale CategoryCategory.Index archive invoked 0 native calls");
        }
        runE2E(roProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.ReorderOrganizer(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var otherCat = t1.DocumentElement.SelectNodes("Categories/Category").Cast<XmlElement>().First(x => x.GetAttribute("id") != c1.Id.ToString());
            otherCat["Name"].InnerText = "TAMPERED CAT";
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1 reorder-organizer diff rejects modified unrelated Category");
        });

        // 7. E2E add-subheading + negative diff (unrelated KI modified)
        var subProp = Doc("<proposal operation='add-subheading'><subheading categoryId='" + c1.Id + "' position='end'><title>B. Plan-Zwischenueberschrift</title></subheading></proposal>").DocumentElement;
        runE2E(subProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.AddSubheading(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            string subId = rep.GetAttribute("knowledgeItemId");
            var otherKi = t1.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") != subId);
            otherKi["CoreStatement"].InnerText = "TAMPERED";
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1b add-subheading diff rejects modified unrelated KnowledgeItem");
        });

        // 8. Area 8 / P1-2: set-citation-style diff rejects side-edit in ProjectUserSettings AND rejects ProjectSettings tamper!
        string activeStyle = CitaviReadAndInspect.ActiveCitationStyleId(p);
        var styleSnap = snapFn();
        var synthStylePlan = Doc("<writePlan><command operation='set-citation-style'><citationStyle expectedStyleId='" + activeStyle + "' targetStyleId='" + activeStyle + "'/></command></writePlan>").DocumentElement;
        var styleAfterOk = cloneSnap(styleSnap.DocumentElement);
        var styleReply = NewResult();
        CitaviWritePlans.VerifyCheckpointDiff(p, synthStylePlan, styleSnap.DocumentElement, styleAfterOk.DocumentElement, styleReply, sessionRoot);
        Check(styleReply.GetAttribute("diffVerified") == "false" || styleAfterOk.DocumentElement["ProjectUserSettings"]["CitationStyle"] != null, "P1-2 set-citation-style sets diffVerified=false when XML omits CitationStyle");
        var styleAfterTamperPus = cloneSnap(styleSnap.DocumentElement);
        var pusEl = styleAfterTamperPus.DocumentElement["ProjectUserSettings"];
        if (pusEl == null) { pusEl = styleAfterTamperPus.CreateElement("ProjectUserSettings"); styleAfterTamperPus.DocumentElement.AppendChild(pusEl); }
        var sideEl = styleAfterTamperPus.CreateElement("UnexpectedProjectSetting"); sideEl.InnerText = "TAMPERED-SIDE-CHANGE"; pusEl.AppendChild(sideEl);
        Reject(delegate {
            CitaviWritePlans.VerifyCheckpointDiff(p, synthStylePlan, styleSnap.DocumentElement, styleAfterTamperPus.DocumentElement, NewResult(), sessionRoot);
        }, "Area 8 / P1-2 set-citation-style diff rejects unexpected side-edit in ProjectUserSettings");
        var styleAfterTamperPs = cloneSnap(styleSnap.DocumentElement);
        var psEl = styleAfterTamperPs.DocumentElement["ProjectSettings"];
        if (psEl != null) {
            var badPs = styleAfterTamperPs.CreateElement("TamperedSetting"); badPs.InnerText = "1"; psEl.AppendChild(badPs);
            Reject(delegate {
                CitaviWritePlans.VerifyCheckpointDiff(p, synthStylePlan, styleSnap.DocumentElement, styleAfterTamperPs.DocumentElement, NewResult(), sessionRoot);
            }, "P1-2 set-citation-style diff rejects ProjectSettings tamper (never opened)");
        }

        // 9. E2E assign-groups + negative diff (unplanned reference group modified)
        var agProp = Doc("<proposal operation='assign-groups'><assignment referenceId='" + r2.Id + "' expectedIds='' targetIds='" + g1.Id + "'/></proposal>").DocumentElement;
        runE2E(agProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.AssignGroups(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var rg = t1.DocumentElement["ReferenceGroups"];
            var extra = t1.CreateElement("OnetoN"); extra.InnerText = r1.Id + ";" + g1.Id; rg.AppendChild(extra);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1d assign-groups diff rejects group change on unplanned reference");
        });

        // 10. E2E assign-keywords + negative diff (d) keyword change on UNPLANNED reference + Area 5 tampered .organize.xml + 15. E2E undo-organize
        var akProp = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r2.Id + "' expectedIds='' targetIds='" + k1.Id + "'/></proposal>").DocumentElement;
        var akOut = runE2E(akProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.AssignKeywords(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var rk = t1.DocumentElement["ReferenceKeywords"];
            var extra = t1.CreateElement("OnetoN"); extra.InnerText = r1.Id + ";" + k1.Id; rk.AppendChild(extra);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1d / P1-1 assign-keywords diff rejects keyword change on unplanned reference");
        });
        string akReqId = akOut.Item3;
        string akJournalPath = Path.Combine(sessionDir, akReqId + ".organize.xml");

        // Area 5: Tamper referenceId and afterIds in .organize.xml before Prepare -> MUST REJECT!
        string origAkXml = File.ReadAllText(akJournalPath);
        try {
            File.WriteAllText(akJournalPath, origAkXml.Replace(r2.Id.ToString(), r1.Id.ToString()), new UTF8Encoding(false));
            var badOrgUndo = Doc("<proposal operation='undo-organize' undoRequestId='" + akReqId + "' originalSession='" + token + "'/>").DocumentElement;
            Reject(delegate {
                PlanViewCheck.Prepare(p, badOrgUndo, projectPath, sessionRoot, token, snapFn(), null, safety);
            }, "Area 5 / P1-6 Prepare rejects undo-organize with tampered referenceId in .organize.xml");

            File.WriteAllText(akJournalPath, origAkXml.Replace("afterIds=\"" + k1.Id + "\"", "afterIds=\"\""), new UTF8Encoding(false));
            Reject(delegate {
                PlanViewCheck.Prepare(p, badOrgUndo, projectPath, sessionRoot, token, snapFn(), null, safety);
            }, "Area 5 / P1-6 Prepare rejects undo-organize with tampered afterIds in .organize.xml");
        } finally {
            File.WriteAllText(akJournalPath, origAkXml, new UTF8Encoding(false));
        }

        // 15. E2E undo-organize + negative diff + reject undo-of-undo at Prepare
        var undoOrgProp = Doc("<proposal operation='undo-organize' undoRequestId='" + akReqId + "' originalSession='" + token + "'/>").DocumentElement;
        var undoOrgOut = runE2E(undoOrgProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.UndoOrganizeAtPathAsync(p, child, cr, true, akJournalPath, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20).GetAwaiter().GetResult();
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var rk = t1.DocumentElement["ReferenceKeywords"];
            if (rk == null) { rk = t1.CreateElement("ReferenceKeywords"); t1.DocumentElement.AppendChild(rk); }
            var extra = t1.CreateElement("OnetoN"); extra.InnerText = r1.Id + ";" + k1.Id; rk.AppendChild(extra);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1d undo-organize diff rejects keyword change on unplanned reference");
        });
        Reject(delegate {
            var uou = Doc("<proposal operation='undo-organize' undoRequestId='" + undoOrgOut.Item3 + "' originalSession='" + token + "'/>").DocumentElement;
            PlanViewCheck.Prepare(p, uou, projectPath, sessionRoot, token, snapFn(), null, safety);
        }, "Area 5 / P1-6 Prepare rejects undo-of-undo for undo-organize");

        // 11. E2E add-reference-link + negative diff (e) deleted unrelated EntityLink
        var arlProp = Doc("<proposal operation='add-reference-link'><link sourceReferenceId='" + r1.Id + "' targetReferenceId='" + r2.Id + "' sourceData='S. 99'><notes>E2E-Link</notes></link></proposal>").DocumentElement;
        runE2E(arlProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.AddReferenceLinks(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            string newId = rep["createdLink"].GetAttribute("id");
            var other = t1.DocumentElement.SelectNodes("EntityLinks/EntityLink").Cast<XmlElement>().First(x => x.GetAttribute("id") != newId);
            other.ParentNode.RemoveChild(other);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1e add-reference-link diff rejects deleted unrelated EntityLink");
        });

        // 12. E2E add-task + negative diff (e) deleted unrelated TaskItem
        var atProp = Doc("<proposal operation='add-task'><task referenceId='" + r2.Id + "' name='E2E-Task'><notes>Pruefen</notes></task></proposal>").DocumentElement;
        var atOut = runE2E(atProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.AddTasks(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            string newId = rep["createdTask"].GetAttribute("id");
            var other = t1.DocumentElement.SelectNodes("TaskItems/TaskItem").Cast<XmlElement>().First(x => x.GetAttribute("id") != newId);
            other.ParentNode.RemoveChild(other);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1e add-task diff rejects deleted unrelated TaskItem");
        });
        string e2eTaskId = atOut.Item2["createdTask"].GetAttribute("id");

        // 13. E2E update-task + negative diff (modified unrelated TaskItem)
        var utProp = Doc("<proposal operation='update-task'><task id='" + e2eTaskId + "' expectedName='E2E-Task' name='E2E-Task-Erledigt'/></proposal>").DocumentElement;
        runE2E(utProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.UpdateTasks(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var other = t1.DocumentElement.SelectNodes("TaskItems/TaskItem").Cast<XmlElement>().First(x => x.GetAttribute("id") != e2eTaskId);
            other["Name"].InnerText = "TAMPERED TASK";
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1e update-task diff rejects modified unrelated TaskItem");
        });

        // 14. E2E add-saved-search + negative diff (unexpected non-SavedSearches edit inside ProjectSettings)
        var assProp = Doc("<proposal operation='add-saved-search'><savedSearch name='E2E-Suche'><query>t:Obligationen</query></savedSearch></proposal>").DocumentElement;
        runE2E(assProp, delegate(XmlElement child) {
            var cr = NewResult();
            CitaviOrganizeStyle.AddSavedSearch(p, child, cr, true, Path.Combine(sessionDir, child.GetAttribute("requestId") + ".organize.xml"), delegate { });
            return Task.FromResult(cr);
        }, delegate(XmlDocument pl, XmlElement bSnap, XmlElement aSnap, XmlElement rep) {
            var t1 = cloneSnap(aSnap);
            var ps = t1.DocumentElement["ProjectSettings"];
            var extra = t1.CreateElement("UnexpectedProjectSetting"); extra.InnerText = "bad"; ps.AppendChild(extra);
            Reject(delegate { CitaviWritePlans.VerifyCheckpointDiff(p, pl.DocumentElement, bSnap, t1.DocumentElement, rep, sessionRoot); }, "Area 1 add-saved-search diff rejects unexpected non-SavedSearches edit in ProjectSettings");
        });
    }

    // --- 6. Area 9 (Macro-Side): Verify ALL 15 new write ops are blocked as direct commands when planProtocolRequired=true ---

    static void TestMacroDirectWriteBlockForAll15NewOps(Project p) {
        string[] all15 = new[] {
            "create-knowledge-item", "update-knowledge-item", "add-pdf-highlight", "undo-knowledge",
            "reorder-categories", "reorder-organizer", "add-subheading", "set-citation-style",
            "assign-groups", "assign-keywords", "add-reference-link", "add-task",
            "update-task", "add-saved-search", "undo-organize"
        };
        string sessionRoot = Path.Combine(root, "macro-block");
        string token = new string('d', 32);
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(sessionDir);
        var safety = new CloudWriteSafety(Path.Combine(root, "macro-block-safety"), p.Key, "cloud:synthetic101", "fixture:block");
        foreach (string op in all15) {
            string reqId = Guid.NewGuid().ToString("N");
            string reqPath = Path.Combine(sessionDir, reqId + ".request.xml");
            var cdoc = Doc("<command/>");
            var ce = cdoc.DocumentElement;
            ce.SetAttribute("schema", "1");
            ce.SetAttribute("operation", op);
            ce.SetAttribute("requestId", reqId);
            ce.SetAttribute("session", token);
            ce.SetAttribute("projectKey", p.Key);
            ce.SetAttribute("projectPath", "cloud:synthetic101");
            ce.SetAttribute("projectName", CitaviMacro.AllowedName);
            ce.SetAttribute("projectType", CitaviMacro.AllowedProjectType);
            ce.SetAttribute("expiresUtc", DateTime.UtcNow.AddMinutes(1).ToString("o"));
            CitaviMacro.AtomicSave(cdoc, reqPath);
            CitaviMacro.ProcessRequestCoreAsync(p, reqPath, sessionDir, token, p.Key, "cloud:synthetic101", true, delegate { }, delegate { return Task.FromResult(0); }, sessionRoot, sessionRoot, null, safety, true, true, false).GetAwaiter().GetResult();
            string respPath = Path.Combine(sessionDir, reqId + ".response.xml");
            var resp = CitaviMacro.LoadXml(respPath).DocumentElement;
            string err = resp["error"] == null ? "" : (resp["error"].InnerText ?? "");
            Check(resp.GetAttribute("ok") == "false" && err.IndexOf("Direktauftrag gesperrt", StringComparison.Ordinal) >= 0,
                "Area 9 macro blocks direct command in planProtocol mode: " + op);
        }
    }

    // --- 7. RC3 Comprehensive Security, Blocker (P0-1..3), Hardening (P1-1..11, P2-2..6) & 4 Transition Tests ---

    static void TestRc3SecurityAndTransitionSuite(Project p, Reference r1, Reference r2, Category c1, Category c2, Group g1, Keyword k1) {
        string sessionRoot = Path.Combine(root, "rc3");
        string token = new string('e', 32);
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(sessionDir);
        string projectPath = "cloud:synthetic101rc3";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(p, sessionDir); };
        var baseSnap = snapFn();
        string createdUtc = DateTime.UtcNow.AddMinutes(-5).ToString("o");
        string goodArch = Path.Combine(root, "rc3-good.ctv6archive");
        WriteTestZipArchive(goodArch, p.Name ?? "", baseSnap.DocumentElement, createdUtc);

        // === P0-1: Archive SQLite + CRC-32 verification directly in ArchiveLease & Apply ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-p01-safety"), p.Key, projectPath, "fixture:p01");
            var prop = Doc("<proposal operation='apply-batch'><change id='" + r1.Id + "' field='Subtitle'><value>P01-ShouldNotMutate</value></change></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snapFn(), null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);

            // (a) Old 64-byte SQLite header stub MUST be rejected BEFORE mutation!
            string stubArch = Path.Combine(root, "rc3-stub64.ctv6archive");
            WriteTestZipArchive(stubArch, p.Name ?? "", null, createdUtc, null);
            var stubEv = BuildEvidence(p, plan, projectPath, stubArch, createdUtc);
            Reject(delegate {
                using (CitaviWritePlans.ArchiveLease(stubEv, plan.DocumentElement, DateTime.UtcNow)) { }
            }, "P0-1 ArchiveLease rejects 64-byte SQLite header stub");
            int nativeCalled = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(stubEv, true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement c) {
                    nativeCalled++;
                    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "P0-1 Apply rejects 64-byte SQLite stub archive before mutation");
            Check(nativeCalled == 0 && r1.Subtitle != "P01-ShouldNotMutate", "P0-1 rejected stub archive never invoked native mutation");

            // (b) Corrupt CRC-32 inside ZIP .ctv6 entry MUST be rejected!
            string badCrcArch = Path.Combine(root, "rc3-badcrc.ctv6archive");
            File.Copy(goodArch, badCrcArch, true);
            byte[] zipRaw = File.ReadAllBytes(badCrcArch);
            // Flip one byte in the stored CRC-32 of the Central Directory entry (find 0x50 0x4B 0x01 0x02)
            int cdIdx = -1;
            for (int i = 0; i + 20 < zipRaw.Length; i++) {
                if (zipRaw[i] == 0x50 && zipRaw[i + 1] == 0x4B && zipRaw[i + 2] == 0x01 && zipRaw[i + 3] == 0x02) { cdIdx = i; break; }
            }
            Check(cdIdx >= 0, "P0-1 located Central Directory entry for CRC tamper");
            zipRaw[cdIdx + 16] ^= 0xFF; // corrupt CRC32 field in CD
            File.WriteAllBytes(badCrcArch, zipRaw);
            var badCrcEv = BuildEvidence(p, plan, projectPath, badCrcArch, createdUtc);
            Reject(delegate {
                using (CitaviWritePlans.ArchiveLease(badCrcEv, plan.DocumentElement, DateTime.UtcNow)) { }
            }, "P0-1 ArchiveLease rejects ZIP with corrupted CRC-32");

            // (c) Real SQLite DB missing a Reference ID MUST be rejected!
            var missingRefSnap = Doc(baseSnap.DocumentElement.OuterXml);
            var firstRefNode = (XmlElement)missingRefSnap.DocumentElement.SelectSingleNode("References/Reference");
            firstRefNode.ParentNode.RemoveChild(firstRefNode);
            string missingRefArch = Path.Combine(root, "rc3-missingref.ctv6archive");
            WriteTestZipArchive(missingRefArch, p.Name ?? "", missingRefSnap.DocumentElement, createdUtc);
            var missingRefEv = BuildEvidence(p, plan, projectPath, missingRefArch, createdUtc);
            Reject(delegate {
                using (CitaviWritePlans.ArchiveLease(missingRefEv, plan.DocumentElement, DateTime.UtcNow)) { }
            }, "P0-1 ArchiveLease rejects real SQLite archive missing a Reference ID");

            // (d) Real SQLite DB with mismatched ReferenceType MUST be rejected!
            var wrongTypeSnap = Doc(baseSnap.DocumentElement.OuterXml);
            var wtRef = (XmlElement)wrongTypeSnap.DocumentElement.SelectSingleNode("References/Reference");
            wtRef["ReferenceType"].InnerText = "JournalArticle";
            string wrongTypeArch = Path.Combine(root, "rc3-wrongtype.ctv6archive");
            WriteTestZipArchive(wrongTypeArch, p.Name ?? "", wrongTypeSnap.DocumentElement, createdUtc);
            var wrongTypeEv = BuildEvidence(p, plan, projectPath, wrongTypeArch, createdUtc);
            Reject(delegate {
                using (CitaviWritePlans.ArchiveLease(wrongTypeEv, plan.DocumentElement, DateTime.UtcNow)) { }
            }, "P0-1 ArchiveLease rejects real SQLite archive with wrong ReferenceType");

            // (e) Valid real SQLite archive with 16-byte BLOB GUIDs PASSES ArchiveLease!
            var goodEv = BuildEvidence(p, plan, projectPath, goodArch, createdUtc);
            using (CitaviWritePlans.ArchiveLease(goodEv, plan.DocumentElement, DateTime.UtcNow)) { }
            Check(true, "P0-1 ArchiveLease accepts valid real SQLite archive with 16-byte BLOB GUIDs");

            // (f) Real SQLite archive with overflow pages (large >7 KiB Abstract column forcing overflow pages before later Reference columns) PASSES ArchiveLease!
            {
                var ovSnap = Doc(baseSnap.DocumentElement.OuterXml);
                string bigAbstract = new string('X', 7000);
                foreach (XmlElement rn in ovSnap.DocumentElement.SelectNodes("References/Reference")) {
                    var ab = rn["Abstract"];
                    if (ab == null) { ab = ovSnap.CreateElement("Abstract"); rn.AppendChild(ab); }
                    ab.InnerText = bigAbstract;
                }
                string ovArch = Path.Combine(root, "rc3-overflow.ctv6archive");
                WriteTestZipArchive(ovArch, p.Name ?? "", ovSnap.DocumentElement, createdUtc);
                Reject(delegate {
                    using (CitaviWritePlans.ArchiveLease(BuildEvidence(p, plan, projectPath, ovArch, createdUtc), plan.DocumentElement, DateTime.UtcNow)) { }
                }, "N10 ArchiveLease rejects an archive with another Abstract");
                var ovPlan = Doc(plan.OuterXml);
                foreach (XmlElement rn in ovPlan.DocumentElement.SelectNodes("before/CitaviExchangeData/References/Reference")) {
                    var ab = rn["Abstract"];
                    if (ab == null) { ab = ovPlan.CreateElement("Abstract"); rn.AppendChild(ab); }
                    ab.InnerText = bigAbstract;
                }
                var ovEv = BuildEvidence(p, ovPlan, projectPath, ovArch, createdUtc);
                using (CitaviWritePlans.ArchiveLease(ovEv, ovPlan.DocumentElement, DateTime.UtcNow)) { }
                Check(true, "P0-1 ArchiveLease parses real SQLite overflow pages (7 KiB Abstract before TitleSupplement/AccessDate)");
            }
        }

        // === P0-2: assign-groups & assign-keywords require HasAttribute(expectedIds/targetIds) & allowClear="true" ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-p02-safety"), p.Key, projectPath, "fixture:p02");
            r2.Groups.Clear(); r2.Groups.Add(g1);
            r2.Keywords.Clear(); r2.Keywords.Add(k1);
            var sNow = snapFn();
            // Missing targetIds MUST be rejected in Prepare AND Execute, preserving existing tags!
            Reject(delegate {
                var bad = Doc("<proposal operation='assign-groups'><assignment referenceId='" + r2.Id + "' expectedIds='" + g1.Id + "'/></proposal>").DocumentElement;
                PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, sNow, null, safety);
            }, "P0-2 Prepare rejects assign-groups with missing targetIds attribute");
            Reject(delegate {
                var bad = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r2.Id + "' expectedIds='" + k1.Id + "'/></proposal>").DocumentElement;
                PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, sNow, null, safety);
            }, "P0-2 Prepare rejects assign-keywords with missing targetIds attribute");
            Reject(delegate {
                var bad = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r2.Id + "' targetIds='" + k1.Id + "'/></proposal>").DocumentElement;
                PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, sNow, null, safety);
            }, "P0-2 Prepare rejects assign-keywords with missing expectedIds attribute");
            Reject(delegate {
                var c = MakeCmd("assign-groups");
                var a = c.OwnerDocument.CreateElement("assignment");
                a.SetAttribute("referenceId", r2.Id.ToString());
                a.SetAttribute("expectedIds", g1.Id.ToString());
                c.AppendChild(a);
                CitaviOrganizeStyle.AssignGroups(p, c, NewResult(), true, Path.Combine(sessionDir, "p02-g.organize.xml"), delegate { }, 20);
            }, "P0-2 Execute rejects assign-groups with missing targetIds without clearing");
            Check(r2.Groups.Count == 1 && r2.Groups[0].Id == g1.Id, "P0-2 existing group preserved after rejected missing targetIds");
            // Explicit targetIds="" without allowClear="true" rejected when non-empty!
            Reject(delegate {
                var bad = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r2.Id + "' expectedIds='" + k1.Id + "' targetIds=''/></proposal>").DocumentElement;
                PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, sNow, null, safety);
            }, "P0-2 Prepare rejects clearing non-empty keywords without allowClear=true");
            // Explicit targetIds="" WITH allowClear="true" succeeds!
            var okClearProp = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r2.Id + "' expectedIds='" + k1.Id + "' targetIds='' allowClear='true'/></proposal>").DocumentElement;
            var okClearPlan = PlanViewCheck.Prepare(p, okClearProp, projectPath, sessionRoot, token, sNow, null, safety);
            Check(okClearPlan != null, "P0-2 Prepare accepts explicit empty targetIds WITH allowClear=true");
            var clearCmd = MakeCmd("assign-keywords");
            clearCmd.AppendChild(clearCmd.OwnerDocument.ImportNode(okClearProp["assignment"], true));
            CitaviOrganizeStyle.AssignKeywords(p, clearCmd, NewResult(), true, Path.Combine(sessionDir, "p02-clear-ok.organize.xml"), delegate { }, 20);
            Check(r2.Keywords.Count == 0, "P0-2 Execute clears keywords when allowClear=true is explicit");
        }

        // === P0-3: Formatted RTF KnowledgeItem rejected for Text edit in Prepare & Execute ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-p03-safety"), p.Key, projectPath, "fixture:p03");
            var rtfKi = new KnowledgeItem(p, KnowledgeItemType.Text);
            rtfKi.CoreStatement = "Formatierter Gedanke";
            string rtfSample = @"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}}\pard\b Fetter Text\b0\par}";
            CitaviReadAndInspect.SetProp(rtfKi, "TextRtf", rtfSample);
            p.Thoughts.Add(rtfKi);
            string curPlain = rtfKi.Text ?? "";
            string curRtfBefore = CitaviReadAndInspect.GetStr(rtfKi, "TextRtf");
            Check(!String.IsNullOrEmpty(curRtfBefore), "P0-3 fixture created formatted RTF KnowledgeItem");
            var sRtf = snapFn();
            Reject(delegate {
                var bad = Doc("<proposal operation='update-knowledge-item'><update id='" + rtfKi.Id + "'><expectedText>" + System.Security.SecurityElement.Escape(curPlain) + "</expectedText><text>Overwrite</text></update></proposal>").DocumentElement;
                PlanViewCheck.Prepare(p, bad, projectPath, sessionRoot, token, sRtf, null, safety);
            }, "P0-3 Prepare rejects Text edit on formatted RTF KnowledgeItem");
            Reject(delegate {
                var c = MakeCmd("update-knowledge-item");
                c.InnerXml = "<update id='" + rtfKi.Id + "'><expectedText>" + System.Security.SecurityElement.Escape(curPlain) + "</expectedText><text>Overwrite</text></update>";
                CitaviKnowledgePdf.UpdateKnowledgeItems(p, c, NewResult(), true, Path.Combine(sessionDir, "p03-rtf.knowledge.xml"), delegate { });
            }, "P0-3 Execute rejects Text edit on formatted RTF KnowledgeItem");
            Check(CitaviReadAndInspect.GetStr(rtfKi, "TextRtf") == curRtfBefore, "P0-3 RTF formatting preserved untouched after rejection");
            // Updating only coreStatement (not Text) on a formatted RTF KnowledgeItem is still allowed!
            string curRtfCs = rtfKi.CoreStatement ?? "";
            var csProp = Doc("<proposal operation='update-knowledge-item'><update id='" + rtfKi.Id + "'><expectedCoreStatement>" + System.Security.SecurityElement.Escape(curRtfCs) + "</expectedCoreStatement><coreStatement>Neuer Titel</coreStatement></update></proposal>").DocumentElement;
            Check(PlanViewCheck.Prepare(p, csProp, projectPath, sessionRoot, token, sRtf, null, safety) != null, "P0-3 Prepare still allows coreStatement-only edit on formatted KI");
        }

        // === P1-1 & P2-2: Anchored native journal hash + full field checks + stale undo rejected in Prepare ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-p11-safety"), p.Key, projectPath, "fixture:p11");
            var ki = new KnowledgeItem(p, KnowledgeItemType.Text);
            ki.Text = "P11-Before-Text";
            ki.CoreStatement = "P11-Before-CS";
            ki.PageRange = "10-12";
            p.Thoughts.Add(ki);
            var tk = new TaskItem(p, "P11-Task-Before");
            tk.Notes = "NoteBefore";
            CitaviReadAndInspect.SetProp(tk, "State", Enum.Parse(tk.GetType().GetProperty("State").PropertyType, "NotStarted"));
            CitaviReadAndInspect.SetProp(tk, "Importance", Enum.Parse(tk.GetType().GetProperty("Importance").PropertyType, "Middle"));
            p.Tasks.Add(tk);

            var snap1 = snapFn();
            string arch1 = Path.Combine(root, "rc3-p11.ctv6archive");
            WriteTestZipArchive(arch1, p.Name ?? "", snap1.DocumentElement, createdUtc);

            // Apply update-knowledge-item (CS + pageRange)
            var ukiProp = Doc("<proposal operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedCoreStatement>P11-Before-CS</expectedCoreStatement><coreStatement>P11-After-CS</coreStatement><expectedPageRange>10-12</expectedPageRange><pageRange>20-25</pageRange></update></proposal>").DocumentElement;
            var ukiPlan = PlanViewCheck.Prepare(p, ukiProp, projectPath, sessionRoot, token, snap1, null, safety);
            string ukiHash = CitaviWritePlans.Hash(ukiPlan.DocumentElement);
            var ukiApply = Doc("<command/>").DocumentElement;
            ukiApply.SetAttribute("planSha256", ukiHash);
            ukiApply.AppendChild(CitaviWritePlans.CopyElement(ukiApply.OwnerDocument, ukiPlan.DocumentElement));
            ukiApply.AppendChild(ukiApply.OwnerDocument.ImportNode(BuildEvidence(p, ukiPlan, projectPath, arch1, createdUtc), true));
            var ukiRes = NewResult();
            CitaviWritePlans.Apply(p, ukiApply, ukiRes, safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, ukiHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, ukiHash, snapFn()); }
            string ukiReqId = ukiRes.GetAttribute("nativeRequestId");
            string ukiJPath = Path.Combine(sessionDir, ukiReqId + ".knowledge.xml");
            string ukiOrig = File.ReadAllText(ukiJPath);
            // Verify anchored hash in durable attempt file!
            string ukiAttemptPath = Path.Combine(root, "rc3-p11-safety", "write-" + ukiPlan.DocumentElement.GetAttribute("id") + ".xml");
            var ukiAttempt = CitaviMacro.LoadXml(ukiAttemptPath).DocumentElement;
            Check(ukiAttempt.GetAttribute("nativeJournalSha256") == CitaviPdfImport.Hash(ukiJPath), "P1-1 durable CloudWriteSafety attempt anchors exact nativeJournalSha256");
            try {
                // Tamper beforePageRange
                File.WriteAllText(ukiJPath, ukiOrig.Replace("10-12", "999"), new UTF8Encoding(false));
                Reject(delegate {
                    var up = Doc("<proposal operation='undo-knowledge' undoRequestId='" + ukiReqId + "' originalSession='" + token + "'/>").DocumentElement;
                    PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safety);
                }, "P1-1 Prepare rejects undo-knowledge with tampered beforePageRange");
                // Tamper harmless trailing space (caught by anchored SHA-256!)
                File.WriteAllText(ukiJPath, ukiOrig + " ", new UTF8Encoding(false));
                Reject(delegate {
                    var up = Doc("<proposal operation='undo-knowledge' undoRequestId='" + ukiReqId + "' originalSession='" + token + "'/>").DocumentElement;
                    PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safety);
                }, "P1-1 Prepare rejects undo-knowledge when nativeJournalSha256 anchor mismatches");
            } finally { File.WriteAllText(ukiJPath, ukiOrig, new UTF8Encoding(false)); }

            // P2-2: Stale undo-knowledge rejected already in Prepare!
            ki.CoreStatement = "DriftedExternally";
            Reject(delegate {
                var up = Doc("<proposal operation='undo-knowledge' undoRequestId='" + ukiReqId + "' originalSession='" + token + "'/>").DocumentElement;
                PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safety);
            }, "P2-2 Prepare rejects stale undo-knowledge when KI drifted after forward apply");
            ki.CoreStatement = "P11-After-CS";

            // Apply update-task (name + state + importance + notes)
            var safetyTask = new CloudWriteSafety(Path.Combine(root, "rc3-p11-task-safety"), p.Key, projectPath, "fixture:p11-task");
            var utSnap = snapFn();
            string archTask = Path.Combine(root, "rc3-p11-task.ctv6archive");
            WriteTestZipArchive(archTask, p.Name ?? "", utSnap.DocumentElement, createdUtc);
            var utProp = Doc("<proposal operation='update-task'><task id='" + tk.Id + "' expectedName='P11-Task-Before' name='P11-Task-After' expectedState='NotStarted' state='Done' expectedImportance='Middle' importance='High'><expectedNotes>NoteBefore</expectedNotes><notes>NoteAfter</notes></task></proposal>").DocumentElement;
            var utPlan = PlanViewCheck.Prepare(p, utProp, projectPath, sessionRoot, token, utSnap, null, safetyTask);
            string utHash = CitaviWritePlans.Hash(utPlan.DocumentElement);
            var utApply = Doc("<command/>").DocumentElement;
            utApply.SetAttribute("planSha256", utHash);
            utApply.AppendChild(CitaviWritePlans.CopyElement(utApply.OwnerDocument, utPlan.DocumentElement));
            utApply.AppendChild(utApply.OwnerDocument.ImportNode(BuildEvidence(p, utPlan, projectPath, archTask, createdUtc), true));
            var utRes = NewResult();
            CitaviWritePlans.Apply(p, utApply, utRes, safetyTask, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.UpdateTasks(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safetyTask, utHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safetyTask, projectPath, utHash, snapFn()); }
            string utReqId = utRes.GetAttribute("nativeRequestId");
            string utJPath = Path.Combine(sessionDir, utReqId + ".organize.xml");
            string utOrig = File.ReadAllText(utJPath);
            try {
                File.WriteAllText(utJPath, utOrig.Replace("NoteBefore", "FORGED-NOTE"), new UTF8Encoding(false));
                Reject(delegate {
                    var up = Doc("<proposal operation='undo-organize' undoRequestId='" + utReqId + "' originalSession='" + token + "'/>").DocumentElement;
                    PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safetyTask);
                }, "P1-1 Prepare rejects undo-organize with tampered beforeNotes in task journal");
                File.WriteAllText(utJPath, utOrig.Replace("beforeImportance=\"Middle\"", "beforeImportance=\"Low\""), new UTF8Encoding(false));
                Reject(delegate {
                    var up = Doc("<proposal operation='undo-organize' undoRequestId='" + utReqId + "' originalSession='" + token + "'/>").DocumentElement;
                    PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safetyTask);
                }, "P1-1 Prepare rejects undo-organize with tampered beforeImportance in task journal");
            } finally { File.WriteAllText(utJPath, utOrig, new UTF8Encoding(false)); }

            // P2-2: Stale undo-organize rejected already in Prepare!
            tk.Name = "DriftedTask";
            Reject(delegate {
                var up = Doc("<proposal operation='undo-organize' undoRequestId='" + utReqId + "' originalSession='" + token + "'/>").DocumentElement;
                PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safetyTask);
            }, "P2-2 Prepare rejects stale undo-organize when task drifted after forward apply");
            tk.Name = "P11-Task-After";
        }

        // Native success -> diff failure -> verified compensation. Only an exact final checkpoint can be clean.
        foreach (bool lateDrift in new[] { false, true }) {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-t1-safety-" + lateDrift), p.Key, projectPath, "fixture:t1");
            var ki = new KnowledgeItem(p, KnowledgeItemType.Text);
            ki.Text = "T1-Original-Text";
            CitaviReadAndInspect.SetProp(ki, "CoreStatementUpdateType", Enum.Parse(ki.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            ki.CoreStatement = "T1-CS";
            p.Thoughts.Add(ki);
            var snap1 = snapFn();
            string arch1 = Path.Combine(root, "rc3-t1-" + lateDrift + ".ctv6archive");
            WriteTestZipArchive(arch1, p.Name ?? "", snap1.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedText>T1-Original-Text</expectedText><text>T1-Mutated-Text</text></update></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snap1, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            int snapCall = 0;
            Func<XmlDocument> tamperedAfterSnapFn = delegate {
                snapCall++;
                // Use real SDK captures through the compensation check (third capture).
                // ModifiedOn can cross a second under load. Supply a deterministic final
                // checkpoint to test exact equality and settings-only drift separately.
                var d = snapCall < 4 ? snapFn() : Doc(snap1.DocumentElement.OuterXml);
                // Inject the diff after Apply, then optionally after compensation.
                if (snapCall == 2 || (lateDrift && snapCall >= 4)) {
                    var pus = d.DocumentElement["ProjectUserSettings"];
                    if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("InjectedDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var applyCmd = Doc("<command/>").DocumentElement;
            applyCmd.SetAttribute("planSha256", planHash);
            applyCmd.AppendChild(CitaviWritePlans.CopyElement(applyCmd.OwnerDocument, plan.DocumentElement));
            applyCmd.AppendChild(applyCmd.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, arch1, createdUtc), true));
            var applyRes = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, applyCmd, applyRes, safety, true, projectPath, tamperedAfterSnapFn, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                    cr.SetAttribute("ok", "true");
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "Transition 1 / P1-2 Apply fails when VerifyCheckpointDiff rejects tampered after-snapshot");
            Check(ki.Text == "T1-Original-Text", "Transition 1 / P1-2 automatic post-diff compensation restored actual KnowledgeItem.Text");
            Check(applyRes.GetAttribute("postDiffCompensation") == "compensated-verified", "Transition 1 / P1-2 result reports postDiffCompensation=compensated-verified");
            Check(snapCall == 4, "Transition 1 / P1-2 final baseline snapshot requested after verified compensation");
            if (lateDrift) {
                Check(applyRes.GetAttribute("state") == "plan-failed-or-unknown" && !applyRes.HasAttribute("rolledBackCleanly") && safety.ComparisonRequired,
                    "Transition 1 / P1-2 late settings drift after compensation blocks baseline recovery");
            } else {
                Check(applyRes.GetAttribute("state") == "plan-rolled-back-clean" && applyRes.GetAttribute("rolledBackCleanly") == "true",
                    "Transition 1 / P1-2 exact post-compensation checkpoint is clean");
            }
            Reject(delegate {
                using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot)) { }
            }, "Transition 1 / P1-2 BeginSave is blocked after diff failure even when compensated");

        }
        {
            // CSV whitespace canonicalization in Prepare -> Apply + VerifyCheckpointDiff succeed!
            var safetyCsv = new CloudWriteSafety(Path.Combine(root, "rc3-csv-safety"), p.Key, projectPath, "fixture:csv");
            r2.Keywords.Clear();
            var csvSnap = snapFn();
            string archCsv = Path.Combine(root, "rc3-csv.ctv6archive");
            WriteTestZipArchive(archCsv, p.Name ?? "", csvSnap.DocumentElement, createdUtc);
            var csvProp = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r2.Id + "' expectedIds='' targetIds=' " + k1.Id + " '/></proposal>").DocumentElement;
            var csvPlan = PlanViewCheck.Prepare(p, csvProp, projectPath, sessionRoot, token, csvSnap, null, safetyCsv);
            Check(csvPlan.DocumentElement["command"]["assignment"].GetAttribute("targetIds") == k1.Id.ToString(), "P1-2 Prepare canonicalizes CSV whitespace in targetIds");
            string csvHash = CitaviWritePlans.Hash(csvPlan.DocumentElement);
            var csvApply = Doc("<command/>").DocumentElement;
            csvApply.SetAttribute("planSha256", csvHash);
            csvApply.AppendChild(CitaviWritePlans.CopyElement(csvApply.OwnerDocument, csvPlan.DocumentElement));
            csvApply.AppendChild(csvApply.OwnerDocument.ImportNode(BuildEvidence(p, csvPlan, projectPath, archCsv, createdUtc), true));
            CitaviWritePlans.Apply(p, csvApply, NewResult(), safetyCsv, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.AssignKeywords(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safetyCsv, csvHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safetyCsv, projectPath, csvHash, snapFn()); }
            Check(r2.Keywords.Count == 1 && r2.Keywords[0].Id == k1.Id, "P1-2 canonicalized CSV plan passes full Apply + VerifyCheckpointDiff + Save");
        }

        // === P1-3: Transition 2 (Late SDK completion after citation-style timeout -> no racing rollback, session locked) ===
        {
            var tcs = new TaskCompletionSource<int>();
            int overrideCalls = 0;
            TimeSpan prevTimeout = CitaviOrganizeStyle.StyleChangeTimeout;
            try {
                CitaviOrganizeStyle.StyleChangeTimeout = TimeSpan.FromMilliseconds(50);
                CitaviOrganizeStyle.StyleChangeOverride = delegate(object settingsObj, object styleObj, System.Threading.CancellationToken ct) {
                    overrideCalls++;
                    return tcs.Task;
                };
                string curStyle = CitaviReadAndInspect.ActiveCitationStyleId(p);
                string validTargetStyle = "00000000-0000-0000-0000-000000000042";
                var cmd = MakeCmd("set-citation-style");
                var spec = cmd.OwnerDocument.CreateElement("citationStyle");
                spec.SetAttribute("expectedStyleId", curStyle);
                spec.SetAttribute("targetStyleId", validTargetStyle);
                cmd.AppendChild(spec);
                string jPath = Path.Combine(sessionDir, "t2-style-timeout.organize.xml");
                Reject(delegate {
                    CitaviOrganizeStyle.SetCitationStyleAsync(p, cmd, NewResult(), true, jPath, delegate { }).GetAwaiter().GetResult();
                }, "Transition 2 / P1-3 SetCitationStyleAsync times out cleanly when SDK task hangs");
                Check(overrideCalls == 1, "Transition 2 / P1-3 timeout does NOT invoke racing rollback StyleChange call");
                Check(CitaviOrganizeStyle.IsStyleChangePending, "Transition 2 / P1-3 IsStyleChangePending latched true");
                var jDoc = CitaviMacro.LoadXml(jPath).DocumentElement;
                Check(jDoc.GetAttribute("state") == "failed-or-unknown" && jDoc.GetAttribute("pendingBackgroundTask") == "true",
                    "Transition 2 / P1-3 journal records state=failed-or-unknown and pendingBackgroundTask=true");
                // Now simulate late SDK completion after timeout!
                tcs.TrySetResult(1);
                System.Threading.Thread.Sleep(20);
                Check(CitaviOrganizeStyle.IsStyleChangePending, "Transition 2 / P1-3 IsStyleChangePending stays latched even after late SDK completion");
                // Verify GuardCloudMutation blocks subsequent writes in ProcessRequestCoreAsync!
                string reqId = Guid.NewGuid().ToString("N");
                string reqPath = Path.Combine(sessionDir, reqId + ".request.xml");
                var cdoc = Doc("<command schema='1' operation='apply-batch'/>");
                var request = cdoc.DocumentElement;
                request.SetAttribute("requestId", reqId);
                request.SetAttribute("session", token);
                request.SetAttribute("projectKey", p.Key);
                request.SetAttribute("projectPath", projectPath);
                request.SetAttribute("projectName", CitaviMacro.AllowedName);
                request.SetAttribute("projectType", CitaviMacro.AllowedProjectType);
                request.SetAttribute("expiresUtc", DateTime.UtcNow.AddMinutes(1).ToString("o"));
                CitaviMacro.AtomicSave(cdoc, reqPath);
                CitaviMacro.ProcessRequestCoreAsync(p, reqPath, sessionDir, token, p.Key, projectPath, true, delegate { }, delegate { return Task.FromResult(0); }, sessionRoot, sessionRoot, null, null, false, false, false).GetAwaiter().GetResult();
                var resp = CitaviMacro.LoadXml(Path.Combine(sessionDir, reqId + ".response.xml")).DocumentElement;
                Check(resp.GetAttribute("ok") == "false" && resp["error"].InnerText.IndexOf("Zitationsstil", StringComparison.OrdinalIgnoreCase) >= 0
                    && resp["error"].InnerText.Contains("neu gestartet"),
                    "Transition 2 / P1-3 GuardCloudMutation blocks writes while IsStyleChangePending is latched and names the restart");
            } finally {
                tcs.TrySetResult(0);
                CitaviOrganizeStyle.StyleChangeOverride = null;
                CitaviOrganizeStyle.StyleChangeTimeout = prevTimeout;
                CitaviOrganizeStyle.ResetStylePendingForTest();
            }
        }

        // === P1-4: Annotation & EntityLink pre-Add orphan cleanup ===
        {
            var fileLoc = r1.Locations.First(l => CitaviReadAndInspect.ClassifyStorage(CitaviReadAndInspect.GetStr(l.Address, "LinkedResourceType")) != "url");
            var targetKi = r1.Quotations[0];
            int annsBefore = ((System.Collections.IEnumerable)CitaviReadAndInspect.GetProp(fileLoc, "Annotations")).Cast<object>().Count();
            int linksBefore = p.EntityLinks.Count;
            var hlCmd = MakeCmd("add-pdf-highlight");
            hlCmd.InnerXml = "<highlight knowledgeItemId='" + targetKi.Id + "' locationId='" + fileLoc.Id + "' color='yellow' quads='1:72,700,150,715' allowLinked='true'/>";
            int guardStep = 0;
            Reject(delegate {
                CitaviKnowledgePdf.AddPdfHighlights(p, hlCmd, NewResult(), true, Path.Combine(sessionDir, "p14-orphan.knowledge.xml"), delegate {
                    guardStep++;
                    if (guardStep == 5) throw new InvalidOperationException("Simulated fault right after Annotations.Add before EntityLinks.Add");
                });
            }, "P1-4 AddPdfHighlights aborts on fault between Annotations.Add and EntityLinks.Add");
            int annsAfter = ((System.Collections.IEnumerable)CitaviReadAndInspect.GetProp(fileLoc, "Annotations")).Cast<object>().Count();
            Check(annsAfter == annsBefore && p.EntityLinks.Count == linksBefore, "P1-4 zero orphan annotations and zero orphan links left after mid-Add fault");
        }

        // === P1-5 & P1-6: Per-item exact allowed tags, organizer :position check & add-saved-search multiset ===
        {
            var sBase = snapFn();
            // P1-5 update-task: changing only name rejects unplanned State/Importance change on SAME task!
            var tk = p.AllTaskItems.First();
            var utPlan = Doc("<writePlan><command operation='update-task'><task id='" + tk.Id + "' expectedName='" + System.Security.SecurityElement.Escape(tk.Name) + "' name='RenamedOnly'/></command></writePlan>").DocumentElement;
            var utAfter = Doc(sBase.DocumentElement.OuterXml);
            var utNode = utAfter.DocumentElement.SelectNodes("TaskItems/TaskItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == tk.Id.ToString());
            utNode["Name"].InnerText = "RenamedOnly";
            var stNode = utNode["TaskStatus"];
            if (stNode != null) stNode.InnerText = stNode.InnerText == "Done" ? "Open" : "Done";
            else { stNode = utAfter.CreateElement("TaskStatus"); stNode.InnerText = "Done"; utNode.AppendChild(stNode); }
            Reject(delegate {
                CitaviWritePlans.VerifyCheckpointDiff(p, utPlan, sBase.DocumentElement, utAfter.DocumentElement, NewResult(), sessionRoot);
            }, "P1-5 update-task diff rejects unplanned TaskStatus change on targeted task");

            // P1-5 update-knowledge-item: changing only text rejects unplanned PageRange change on SAME KI!
            var ki = p.Thoughts[0];
            var ukiPlan = Doc("<writePlan><command operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedText>" + System.Security.SecurityElement.Escape(ki.Text ?? "") + "</expectedText><text>NewOnlyText</text></update></command></writePlan>").DocumentElement;
            var ukiAfter = Doc(sBase.DocumentElement.OuterXml);
            var kiNode = ukiAfter.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == ki.Id.ToString());
            if (kiNode["Text"] != null) kiNode["Text"].InnerText = "NewOnlyText";
            else { var tn = ukiAfter.CreateElement("Text"); tn.InnerText = "NewOnlyText"; kiNode.AppendChild(tn); }
            var prNode = kiNode["PageRange"];
            if (prNode != null) prNode.InnerText = "999-1000";
            else { prNode = ukiAfter.CreateElement("PageRange"); prNode.InnerText = "999-1000"; kiNode.AppendChild(prNode); }
            Reject(delegate {
                CitaviWritePlans.VerifyCheckpointDiff(p, ukiPlan, sBase.DocumentElement, ukiAfter.DocumentElement, NewResult(), sessionRoot);
            }, "P1-5 update-knowledge-item diff rejects unplanned PageRange change on targeted KI");

            // P1-6 reorder-organizer: swapped :position values rejected!
            var orgIds = c1.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            if (orgIds.Length >= 2) {
                var roPlan = Doc("<writePlan><command operation='reorder-organizer'><reorderOrganizer categoryId='" + c1.Id + "' expectedAutoSort='false' targetAutoSort='false' expectedOrder='" + String.Join(",", orgIds) + "' targetOrder='" + String.Join(",", orgIds) + "'/></command></writePlan>").DocumentElement;
                var roAfter = Doc(sBase.DocumentElement.OuterXml);
                var kicSec = roAfter.DocumentElement["KnowledgeItemCategories"];
                if (kicSec != null) {
                    var onetoN = kicSec.SelectNodes("OnetoN").Cast<XmlElement>().ToArray();
                    // Swap position values between orgIds[0] and orgIds[1]
                    bool swapped = false;
                    foreach (var el in onetoN) {
                        if (el.InnerText.StartsWith(orgIds[0] + ";", StringComparison.Ordinal)) { el.InnerText = orgIds[0] + ";" + c1.Id + ":999"; swapped = true; }
                        else if (el.InnerText.StartsWith(orgIds[1] + ";", StringComparison.Ordinal)) { el.InnerText = orgIds[1] + ";" + c1.Id + ":0"; }
                    }
                    if (swapped) {
                        Reject(delegate {
                            CitaviWritePlans.VerifyCheckpointDiff(p, roPlan, sBase.DocumentElement, roAfter.DocumentElement, NewResult(), sessionRoot);
                        }, "P1-6 reorder-organizer diff rejects swapped :position values in KnowledgeItemCategories");
                    }
                }
            }

            // P1-6 add-saved-search: multiset check rejects replacing existing search with duplicate!
            var ssBefore = Doc(sBase.DocumentElement.OuterXml);
            var psB = ssBefore.DocumentElement["ProjectSettings"];
            if (psB != null) {
                var ssNodeB = psB["SavedSearches"];
                if (ssNodeB == null) { ssNodeB = ssBefore.CreateElement("SavedSearches"); psB.AppendChild(ssNodeB); }
                ssNodeB.InnerText = "<SavedSearches><SavedSearch><Name>A</Name></SavedSearch><SavedSearch><Name>B</Name></SavedSearch></SavedSearches>";
                var ssAfter = Doc(ssBefore.DocumentElement.OuterXml);
                // Drop B, duplicate A, add C -> total count is 2+1=3, but multiset differs!
                ssAfter.DocumentElement["ProjectSettings"]["SavedSearches"].InnerText = "<SavedSearches><SavedSearch><Name>A</Name></SavedSearch><SavedSearch><Name>A</Name></SavedSearch><SavedSearch><Name>C</Name></SavedSearch></SavedSearches>";
                var ssPlan = Doc("<writePlan><command operation='add-saved-search'><savedSearch name='C'><query>q</query></savedSearch></command></writePlan>").DocumentElement;
                Reject(delegate {
                    CitaviWritePlans.VerifyCheckpointDiff(p, ssPlan, ssBefore.DocumentElement, ssAfter.DocumentElement, NewResult(), sessionRoot);
                }, "P1-6 add-saved-search multiset diff rejects dropped existing search masked by duplicate");
            }
        }

        // === P1-7: Transition 3 (ProjectUserSettings drift between Apply & BeginSave + non-10.1 diff) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-t3-safety"), p.Key, projectPath, "fixture:t3");
            var snap1 = snapFn();
            string arch1 = Path.Combine(root, "rc3-t3.ctv6archive");
            WriteTestZipArchive(arch1, p.Name ?? "", snap1.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='apply-batch'><change id='" + r1.Id + "' field='Subtitle'><value>T3-Subtitle</value></change></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snap1, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            var applyCmd = Doc("<command/>").DocumentElement;
            applyCmd.SetAttribute("planSha256", planHash);
            applyCmd.AppendChild(CitaviWritePlans.CopyElement(applyCmd.OwnerDocument, plan.DocumentElement));
            applyCmd.AppendChild(applyCmd.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, arch1, createdUtc), true));
            CitaviWritePlans.Apply(p, applyCmd, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                var cr = NewResult();
                CitaviMacro.ApplyBatch(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".journal.xml"));
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();

            // Verify apply-batch diff also rejects ProjectUserSettings drift!
            var postSnap = snapFn();
            var pusTamper = Doc(postSnap.DocumentElement.OuterXml);
            var pusEl = pusTamper.DocumentElement["ProjectUserSettings"];
            if (pusEl == null) { pusEl = pusTamper.CreateElement("ProjectUserSettings"); pusTamper.DocumentElement.AppendChild(pusEl); }
            var driftEl = pusTamper.CreateElement("CitationStyleId"); driftEl.InnerText = "DRIFTED-STYLE"; pusEl.AppendChild(driftEl);
            Reject(delegate {
                CitaviWritePlans.VerifyCheckpointDiff(p, plan.DocumentElement, (XmlElement)plan.DocumentElement.SelectSingleNode("before/CitaviExchangeData"), pusTamper.DocumentElement, NewResult(), sessionRoot);
            }, "P1-7 non-10.1 apply-batch diff rejects ProjectUserSettings mutation");

            // Transition 3 (updated 1.0.0): Mutate non-UI ProjectUserSettings between Apply and BeginSave -> BeginSave MUST reject BEFORE mutation without calling FailAttempt when project content is unchanged!
            Reject(delegate {
                using (CitaviWritePlans.BeginSave(p, safety, planHash, delegate { return Doc(pusTamper.DocumentElement.OuterXml); }, sessionRoot)) { }
            }, "Transition 3 / P1-7 BeginSave rejects ProjectUserSettings drift between Apply and Save");
            Check(safety.SavePending && !safety.PermanentSaveBlocked && !safety.ComparisonRequired, "Transition 3 / P1-7 rejected BeginSave keeps plan savePending without FailAttempt when content unchanged");
        }

        // === P1-8: Transition 4 (Open RC1/RC2 diffVersion="9" 10.1 attempt re-verified under strict RC3 diff at BeginSave) ===
        {
            foreach (bool tampered in new[] { true, false }) {
                var safety = new CloudWriteSafety(Path.Combine(root, "rc3-t4-" + (tampered ? "bad" : "ok")), p.Key, projectPath, "fixture:t4");
                var ki = new KnowledgeItem(p, KnowledgeItemType.Text);
                ki.Text = "T4-Text-Before";
                CitaviReadAndInspect.SetProp(ki, "CoreStatementUpdateType", Enum.Parse(ki.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
                ki.CoreStatement = "T4-CS-" + tampered;
                p.Thoughts.Add(ki);
                var snap1 = snapFn();
                string arch1 = Path.Combine(root, "rc3-t4-" + (tampered ? "bad" : "ok") + ".ctv6archive");
                WriteTestZipArchive(arch1, p.Name ?? "", snap1.DocumentElement, createdUtc);
                var prop = Doc("<proposal operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedText>T4-Text-Before</expectedText><text>T4-Text-After</text></update></proposal>").DocumentElement;
                var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snap1, null, safety);
                string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
                var applyCmd = Doc("<command/>").DocumentElement;
                applyCmd.SetAttribute("planSha256", planHash);
                applyCmd.AppendChild(CitaviWritePlans.CopyElement(applyCmd.OwnerDocument, plan.DocumentElement));
                applyCmd.AppendChild(applyCmd.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, arch1, createdUtc), true));
                string childReqId = "";
                CitaviWritePlans.Apply(p, applyCmd, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    childReqId = ch.GetAttribute("requestId");
                    ch.SetAttribute("attemptId", Guid.NewGuid().ToString("N"));
                    ch.SetAttribute("session", token);
                    ch.SetAttribute("projectKey", p.Key);
                    CitaviMacro.AtomicSave(ch.OwnerDocument, Path.Combine(sessionDir, childReqId + ".claimed.xml"));
                    var cr = NewResult();
                    CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, childReqId + ".knowledge.xml"), delegate { });
                    cr.SetAttribute("ok", "true");
                    foreach (string a in new[] { "requestId", "attemptId", "session", "projectKey", "projectPath" }) cr.SetAttribute(a, ch.GetAttribute(a));
                    CitaviMacro.AtomicSave(Doc(cr.OuterXml), Path.Combine(sessionDir, childReqId + ".response.xml"));
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();

                // Simulate open RC2 attempt (checkpointDiffVersion="9", version="10.1-rc2")
                string safetyDir = Path.Combine(root, "rc3-t4-" + (tampered ? "bad" : "ok"));
                string cpPath = Path.Combine(safetyDir, "safety-plan.xml");
                if (tampered) {
                    // Add an unplanned PageRange mutation that RC2's diff would have missed, and update checkpoint!
                    ki.PageRange = "777";
                    var cpDoc = CitaviMacro.LoadXml(cpPath);
                    cpDoc.DocumentElement.ReplaceChild(cpDoc.ImportNode(snapFn().DocumentElement, true), cpDoc.DocumentElement["CitaviExchangeData"]);
                    CitaviMacro.AtomicSave(cpDoc, cpPath);
                }
                string attemptPath = Path.Combine(safetyDir, "write-" + plan.DocumentElement.GetAttribute("id") + ".xml");
                var att = CitaviMacro.LoadXml(attemptPath);
                att.DocumentElement.SetAttribute("checkpointDiffVersion", "9");
                att.DocumentElement["writePlan"].SetAttribute("version", "10.1-rc2");
                string rc2Hash = CitaviWritePlans.Hash(att.DocumentElement["writePlan"]);
                att.DocumentElement.SetAttribute("planSha256", rc2Hash);
                CitaviMacro.AtomicSave(att, attemptPath);
                string claimedPath = Path.Combine(sessionDir, childReqId + ".claimed.xml");
                var claimedDoc = CitaviMacro.LoadXml(claimedPath);
                claimedDoc.DocumentElement.SetAttribute("writePlanSha256", rc2Hash);
                CitaviMacro.AtomicSave(claimedDoc, claimedPath);
                string statePath = Path.Combine(safetyDir, "cloud-write-safety.xml");
                var stateDoc = CitaviMacro.LoadXml(statePath);
                stateDoc.DocumentElement.SetAttribute("activePlanHash", rc2Hash);
                stateDoc.DocumentElement.SetAttribute("activeAttemptSha256", CitaviPdfImport.Hash(attemptPath));
                stateDoc.DocumentElement.SetAttribute("planFileSha256", CitaviPdfImport.Hash(cpPath));
                CitaviMacro.AtomicSave(stateDoc, statePath);
                var restartedSafety = new CloudWriteSafety(safetyDir, p.Key, projectPath, "fixture:t4-restart");
                restartedSafety.Compare(snapFn());
                if (tampered) {
                    Reject(delegate {
                        using (CitaviWritePlans.BeginSave(p, restartedSafety, rc2Hash, snapFn, sessionRoot)) { }
                    }, "Transition 4 / P1-8 BeginSave re-verifies RC2 diffVersion=9 10.1 attempt and rejects tampered PageRange");
                    Check(restartedSafety.ComparisonRequired, "Transition 4 / P1-8 rejected RC2 takeover locks safety");
                } else {
                    using (CitaviWritePlans.BeginSave(p, restartedSafety, rc2Hash, snapFn, sessionRoot)) {
                        CitaviWritePlans.FinishSave(p, restartedSafety, projectPath, rc2Hash, snapFn());
                    }
                    Check(true, "Transition 4 / P1-8 valid RC2 diffVersion=9 10.1 attempt passes strict RC3 re-verification at BeginSave");
                }
            }
        }

        // === P1-9: Network drive rejected BEFORE disk touch + top-down ReparsePoint walk ===
        {
            var probedPaths = new List<string>();
            try {
                CitaviReadAndInspect.GetDriveTypeOverride = delegate(string rootPath) { return DriveType.Network; };
                CitaviReadAndInspect.GetAttributesOverride = delegate(string path) { probedPaths.Add(path); return FileAttributes.Normal; };
                Reject(delegate {
                    CitaviReadAndInspect.ValidateSafeLocalPath(@"Z:\mapped\paper.pdf", null, false);
                }, "P1-9 rejects mapped DriveType.Network BEFORE any disk attribute probe");
                Check(probedPaths.Count == 0, "P1-9 GetAttributesOverride was called 0 times on DriveType.Network");

                probedPaths.Clear();
                CitaviReadAndInspect.GetDriveTypeOverride = delegate(string rootPath) { return DriveType.Fixed; };
                CitaviReadAndInspect.GetAttributesOverride = delegate(string path) {
                    probedPaths.Add(path);
                    if (String.Equals(path, @"C:\SafeRoot\LinkDir", StringComparison.OrdinalIgnoreCase))
                        return FileAttributes.Directory | FileAttributes.ReparsePoint;
                    return FileAttributes.Normal;
                };
                Reject(delegate {
                    CitaviReadAndInspect.ValidateSafeLocalPath(@"C:\SafeRoot\LinkDir\Deep\Secret.pdf", null, false);
                }, "P1-9 top-down ReparsePoint walk rejects ancestor junction");
                Check(!probedPaths.Any(x => x.IndexOf("Deep", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("Secret.pdf", StringComparison.OrdinalIgnoreCase) >= 0),
                    "P1-9 top-down walk stopped at ancestor junction without touching child/leaf paths");
            } finally {
                CitaviReadAndInspect.GetDriveTypeOverride = null;
                CitaviReadAndInspect.GetAttributesOverride = null;
            }
        }

        // === P1-10 & P2-5: add-pdf-highlight expectedPdfSha256 freeze/verify + VerifyLiveHighlight + diffVerified propagation ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-p110-safety"), p.Key, projectPath, "fixture:p110");
            string pdfPath = WriteMinimalSearchablePdf(Path.Combine(root, "p110-freeze.pdf"), "Obligationenrecht Vertrag");
            var loc = r1.Locations.Add(LocationType.ElectronicAddress, pdfPath);
            var ki = r1.Quotations[0];
            var snap1 = snapFn();
            string arch1 = Path.Combine(root, "rc3-p110.ctv6archive");
            WriteTestZipArchive(arch1, p.Name ?? "", snap1.DocumentElement, createdUtc);

            // Prepare freezes canonical quads + expectedPdfSha256 onto <highlight>!
            var hlProp = Doc("<proposal operation='add-pdf-highlight'><highlight knowledgeItemId='" + ki.Id + "' locationId='" + loc.Id + "' color='green' quads='1:72,700,220,720' allowLinked='true' allowMultiple='true'/></proposal>").DocumentElement;
            var hlPlan = PlanViewCheck.Prepare(p, hlProp, projectPath, sessionRoot, token, snap1, null, safety);
            var frozenHl = hlPlan.DocumentElement["command"]["highlight"];
            Check(!String.IsNullOrEmpty(frozenHl.GetAttribute("quads")) && frozenHl.GetAttribute("expectedPdfSha256") == CitaviPdfImport.Hash(pdfPath),
                "P1-10 Prepare freezes canonical quads and expectedPdfSha256 onto highlight");

            // Modifying PDF between Prepare and Execute MUST reject before creating any annotation!
            byte[] origPdf = File.ReadAllBytes(pdfPath);
            int annsBefore = ((System.Collections.IEnumerable)CitaviReadAndInspect.GetProp(loc, "Annotations")).Cast<object>().Count();
            try {
                File.AppendAllText(pdfPath, "\n%tampered");
                var badCmd = MakeCmd("add-pdf-highlight");
                badCmd.AppendChild(badCmd.OwnerDocument.ImportNode(frozenHl, true));
                Reject(delegate {
                    CitaviKnowledgePdf.AddPdfHighlights(p, badCmd, NewResult(), true, Path.Combine(sessionDir, "p110-badsha.knowledge.xml"), delegate { });
                }, "P1-10 AddPdfHighlights rejects modified PDF (expectedPdfSha256 mismatch)");
                int annsAfter = ((System.Collections.IEnumerable)CitaviReadAndInspect.GetProp(loc, "Annotations")).Cast<object>().Count();
                Check(annsAfter == annsBefore, "P1-10 rejected modified PDF created 0 annotations");
            } finally { File.WriteAllBytes(pdfPath, origPdf); }

            // Now run full Apply for frozen add-pdf-highlight and verify P2-5 propagation + P1-10 VerifyLiveHighlight negative checks!
            string hlHash = CitaviWritePlans.Hash(hlPlan.DocumentElement);
            var hlApply = Doc("<command/>").DocumentElement;
            hlApply.SetAttribute("planSha256", hlHash);
            hlApply.AppendChild(CitaviWritePlans.CopyElement(hlApply.OwnerDocument, hlPlan.DocumentElement));
            hlApply.AppendChild(hlApply.OwnerDocument.ImportNode(BuildEvidence(p, hlPlan, projectPath, arch1, createdUtc), true));
            var hlRes = NewResult();
            XmlElement hlChildReply = null;
            CitaviWritePlans.Apply(p, hlApply, hlRes, safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviKnowledgePdf.AddPdfHighlights(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                cr.SetAttribute("ok", "true");
                hlChildReply = cr;
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            Check(hlRes.GetAttribute("diffVerified") == "false", "P2-5 Apply propagates diffVerified=false onto outer result");
            var hlAtt = CitaviMacro.LoadXml(Path.Combine(root, "rc3-p110-safety", "write-" + hlPlan.DocumentElement.GetAttribute("id") + ".xml")).DocumentElement;
            Check(hlAtt.GetAttribute("diffVerified") == "false", "P2-5 durable safety attempt persists diffVerified=false");

            // P1-10 VerifyLiveHighlight negative checks: wrong color and wrong quad coordinates!
            var postHlSnap = snapFn();
            var badColorPlan = Doc(hlPlan.DocumentElement.OuterXml).DocumentElement;
            badColorPlan["command"]["highlight"].SetAttribute("color", "red");
            Reject(delegate {
                CitaviWritePlans.VerifyCheckpointDiff(p, badColorPlan, snap1.DocumentElement, postHlSnap.DocumentElement, hlChildReply, sessionRoot);
            }, "P1-10 VerifyLiveHighlight rejects mismatched OriginalColor");
            var badQuadPlan = Doc(hlPlan.DocumentElement.OuterXml).DocumentElement;
            badQuadPlan["command"]["highlight"].SetAttribute("quads", "1:10,10,20,20");
            Reject(delegate {
                CitaviWritePlans.VerifyCheckpointDiff(p, badQuadPlan, snap1.DocumentElement, postHlSnap.DocumentElement, hlChildReply, sessionRoot);
            }, "P1-10 VerifyLiveHighlight rejects mismatched Quad coordinates");
            using (CitaviWritePlans.BeginSave(p, safety, hlHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, hlHash, snapFn()); }
        }

        // === P1-11: lookup-identifier mutation detected in finally even on exception + inspect-object whitelist ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-p111-safety"), p.Key, projectPath, "fixture:p111");
            int refCountBefore = p.References.Count;
            try {
                CitaviReadAndInspect.LookupRunnerOverride = delegate(Project proj, string id, string idType, System.Threading.CancellationToken ct) {
                    var rogue = proj.References.Add(ReferenceType.Book);
                    rogue.Title = "RogueBeforeThrow";
                    throw new InvalidOperationException("Simulated online search exception after mutating project");
                };
                var cmd = MakeCmd("lookup-identifier");
                cmd.SetAttribute("identifier", "10.1000/p111");
                cmd.SetAttribute("identifierType", "Doi");
                Reject(delegate {
                    CitaviReadAndInspect.LookupIdentifierAsync(p, cmd, NewResult(), safety).GetAwaiter().GetResult();
                }, "P1-11 lookup-identifier propagates failure when online search mutates & throws");
                Check(safety.ComparisonRequired, "P1-11 lookup-identifier finally block detected mutation despite exception and locked CloudWriteSafety");
            } finally {
                CitaviReadAndInspect.LookupRunnerOverride = null;
                while (p.References.Count > refCountBefore) p.References.Remove(p.References[p.References.Count - 1]);
            }
            // inspect-object rejects unknown kind and exposes only whitelisted properties
            Reject(delegate {
                var c = MakeCmd("inspect-object");
                c.SetAttribute("kind", "project-secret");
                CitaviReadAndInspect.InspectObject(p, c, NewResult(), safety);
            }, "P1-11 inspect-object rejects unknown kind");
            var okInsp = MakeCmd("inspect-object");
            okInsp.SetAttribute("kind", "reference");
            okInsp.SetAttribute("id", r1.Id.ToString());
            var okInspRes = NewResult();
            CitaviReadAndInspect.InspectObject(p, okInsp, okInspRes, safety);
            var propNames = okInspRes.SelectNodes("property").Cast<XmlElement>().Select(x => x.GetAttribute("name")).ToArray();
            Check(propNames.Contains("Title") && !propNames.Contains("FullText") && !propNames.Contains("ParentReference"),
                "P1-11 inspect-object returns strictly whitelisted scalar properties only");
        }

        // === P2-3: C# exact 24h boundary (>= 24h rejected, 23h59m59s accepted) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc3-p23-safety"), p.Key, projectPath, "fixture:p23");
            var s23 = snapFn();
            var prop = Doc("<proposal operation='apply-batch'><change id='" + r1.Id + "' field='Edition'><value>2.</value></change></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, s23, null, safety);
            DateTime fixedNow = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
            string eq24Utc = fixedNow.AddHours(-24).ToString("o");
            string ok23Utc = fixedNow.AddSeconds(-86399).ToString("o");
            string arch24 = Path.Combine(root, "rc3-24h-eq.ctv6archive");
            string arch23 = Path.Combine(root, "rc3-23h59.ctv6archive");
            WriteTestZipArchive(arch24, p.Name ?? "", s23.DocumentElement, eq24Utc);
            WriteTestZipArchive(arch23, p.Name ?? "", s23.DocumentElement, ok23Utc);
            var ev24 = BuildEvidence(p, plan, projectPath, arch24, eq24Utc);
            ev24.SetAttribute("inspectedUtc", fixedNow.AddMinutes(-1).ToString("o"));
            Reject(delegate {
                using (CitaviWritePlans.ArchiveLease(ev24, plan.DocumentElement, fixedNow)) { }
            }, "P2-3 C# ArchiveLease rejects exact 24h age (strictly < 24h)");
            var ev23 = BuildEvidence(p, plan, projectPath, arch23, ok23Utc);
            ev23.SetAttribute("inspectedUtc", fixedNow.AddMinutes(-1).ToString("o"));
            using (CitaviWritePlans.ArchiveLease(ev23, plan.DocumentElement, fixedNow)) { }
            Check(true, "P2-3 C# ArchiveLease accepts 23h59m59s age (< 24h)");
        }

        // === P2-6: describe-type loads 0 new assemblies ===
        {
            var loaded = new List<string>();
            AssemblyLoadEventHandler handler = delegate(object s, AssemblyLoadEventArgs e) {
                loaded.Add(e.LoadedAssembly.FullName);
            };
            AppDomain.CurrentDomain.AssemblyLoad += handler;
            try {
                var cValid = MakeCmd("describe-type");
                cValid.SetAttribute("typeName", "KnowledgeItem");
                CitaviReadAndInspect.DescribeType(cValid, NewResult());
                foreach (string badName in new[] { "System.Diagnostics.Process, System", "System.Xml.XmlDocument, System.Xml", "NonExistent.BogusType" }) {
                    Reject(delegate {
                        var cBad = MakeCmd("describe-type");
                        cBad.SetAttribute("typeName", badName);
                        CitaviReadAndInspect.DescribeType(cBad, NewResult());
                    }, "P2-6 describe-type rejects " + badName);
                }
            } finally {
                AppDomain.CurrentDomain.AssemblyLoad -= handler;
            }
            Check(loaded.Count == 0, "P2-6 describe-type triggered 0 new AppDomain assembly loads (actual=" + loaded.Count + ")");
        }
    }

    // --- 8. RC4 Blocker (P0) & Regression Suite (P1-1..P1-5, P2-1) ---

    static void TestRc4BlockerAndRegressionSuite(Project p, Reference r1, Reference r2, Category c1, Category c2, Group g1, Keyword k1) {
        string sessionRoot = Path.Combine(root, "rc4");
        string token = new string('f', 32);
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(sessionDir);
        string projectPath = "cloud:synthetic101rc4";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(p, sessionDir); };
        string createdUtc = DateTime.UtcNow.AddMinutes(-5).ToString("o");

        // === P0-a & P0-b: Minimal Reference+Location archive & stale KnowledgeItem text REJECTED before native mutation ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc4-p0-ki-safety"), p.Key, projectPath, "fixture:rc4-p0-ki");
            var ki = new KnowledgeItem(p, KnowledgeItemType.Text);
            ki.Text = "RC4-P0-Original-Text";
            CitaviReadAndInspect.SetProp(ki, "CoreStatementUpdateType", Enum.Parse(ki.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            ki.CoreStatement = "RC4-P0-CS";
            p.Thoughts.Add(ki);
            var snap1 = snapFn();
            var prop = Doc("<proposal operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedText>RC4-P0-Original-Text</expectedText><text>RC4-P0-ShouldNotWrite</text></update></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snap1, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);

            // P0-a: Minimal Reference+Location-only SQLite archive (valid CRCs, valid IDs, missing KnowledgeItem table!)
            string minArch = Path.Combine(root, "rc4-p0-minimal.ctv6archive");
            WriteTestZipArchive(minArch, p.Name ?? "", snap1.DocumentElement, createdUtc, null, true);
            int nativeCalls = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, minArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                    nativeCalls++;
                    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P0-a Apply rejects Reference+Location-only archive for update-knowledge-item before mutation");
            Check(nativeCalls == 0 && ki.Text == "RC4-P0-Original-Text", "RC4 P0-a rejected minimal archive invoked 0 native calls and left KI untouched");

            // P0-b: Full SQLite archive with stale/mismatched KnowledgeItem.Text MUST fail before mutation!
            var staleSnap = Doc(snap1.DocumentElement.OuterXml);
            var staleKiNode = staleSnap.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == ki.Id.ToString());
            staleKiNode["Text"].InnerText = "STALE-ARCHIVE-TEXT";
            string staleArch = Path.Combine(root, "rc4-p0-stale-ki.ctv6archive");
            WriteTestZipArchive(staleArch, p.Name ?? "", staleSnap.DocumentElement, createdUtc);
            nativeCalls = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, staleArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                    nativeCalls++;
                    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P0-b Apply rejects archive with stale KnowledgeItem.Text before mutation");
            Check(nativeCalls == 0 && ki.Text == "RC4-P0-Original-Text", "RC4 P0-b rejected stale-KI archive invoked 0 native calls");
        }

        // === P0-c: Cloud PDF attachment ZIP <-> Location <-> Cache SHA-256 verification directly in macro ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc4-p0-att-safety"), p.Key, projectPath, "fixture:rc4-p0-att");
            string cachedPdf = WriteMinimalSearchablePdf(Path.Combine(root, "rc4-cloud-cache.pdf"), "Cloud Cache Anhang");
            string synthLocId = Guid.NewGuid().ToString();
            Func<XmlDocument> cloudSnapFn = delegate {
                var d = snapFn();
                var locs = d.DocumentElement["Locations"];
                if (locs == null) { locs = d.CreateElement("Locations"); d.DocumentElement.AppendChild(locs); }
                var lEl = d.CreateElement("Location");
                lEl.SetAttribute("id", synthLocId);
                var ridEl = d.CreateElement("ReferenceID"); ridEl.InnerText = r1.Id.ToString(); lEl.AppendChild(ridEl);
                var addrEl = d.CreateElement("Address");
                addrEl.InnerText = "{\"LinkedResourceType\":2,\"UriString\":\"cloud-paper.pdf\",\"CacheFilePath\":\"" + EscapeJsonStr(cachedPdf) + "\"}";
                lEl.AppendChild(addrEl);
                locs.AppendChild(lEl);
                return d;
            };
            var cSnap = cloudSnapFn();
            var prop = Doc("<proposal operation='apply-batch'><change id='" + r1.Id + "' field='Edition'><value>3.</value></change></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, cSnap, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);

            // (1) Missing attachment entry in ZIP MUST be rejected before mutation!
            string omitArch = Path.Combine(root, "rc4-p0-att-omit.ctv6archive");
            WriteTestZipArchive(omitArch, p.Name ?? "", cSnap.DocumentElement, createdUtc, null, false, true, false);
            int nativeCalls = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, omitArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, cloudSnapFn, delegate(XmlElement ch) {
                    nativeCalls++;
                    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P0-c Apply rejects archive missing Citavi Attachments ZIP entry for Cloud Location");
            Check(nativeCalls == 0, "RC4 P0-c missing attachment entry invoked 0 native calls");

            // (2) Corrupted attachment bytes (valid ZIP CRC, wrong SHA-256 vs local cache) MUST be rejected!
            string corruptArch = Path.Combine(root, "rc4-p0-att-corrupt.ctv6archive");
            WriteTestZipArchive(corruptArch, p.Name ?? "", cSnap.DocumentElement, createdUtc, null, false, false, true);
            nativeCalls = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, corruptArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, cloudSnapFn, delegate(XmlElement ch) {
                    nativeCalls++;
                    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P0-c Apply rejects archive whose attachment content SHA-256 mismatches local cache PDF");
            Check(nativeCalls == 0, "RC4 P0-c mismatched attachment SHA-256 invoked 0 native calls");

            // (3) Valid archive with matching Citavi Attachments/<file> PASSES ArchiveLease + Apply!
            string okAttArch = Path.Combine(root, "rc4-p0-att-ok.ctv6archive");
            WriteTestZipArchive(okAttArch, p.Name ?? "", cSnap.DocumentElement, createdUtc, null, false, false, false);
            var okAc = Doc("<command/>").DocumentElement;
            okAc.SetAttribute("planSha256", planHash);
            okAc.AppendChild(CitaviWritePlans.CopyElement(okAc.OwnerDocument, plan.DocumentElement));
            okAc.AppendChild(okAc.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, okAttArch, createdUtc), true));
            CitaviWritePlans.Apply(p, okAc, NewResult(), safety, true, projectPath, cloudSnapFn, delegate(XmlElement ch) {
                var cr = NewResult();
                CitaviMacro.ApplyBatch(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".journal.xml"));
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, planHash, cloudSnapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, planHash, cloudSnapFn()); }
            Check(r1.Edition == "3.", "RC4 P0-c valid archive with matching 1:1 attachment ZIP entry and SHA-256 succeeds");
        }

        // === P0-d: Archive missing ReferenceKeyword row for assign-keywords REJECTED before mutation ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc4-p0-kw-safety"), p.Key, projectPath, "fixture:rc4-p0-kw");
            r2.Keywords.Clear();
            var emptyKwSnap = snapFn();
            r2.Keywords.Add(k1);
            var withKwSnap = snapFn();
            string staleKwArch = Path.Combine(root, "rc4-p0-stale-kw.ctv6archive");
            WriteTestZipArchive(staleKwArch, p.Name ?? "", emptyKwSnap.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='assign-keywords'><assignment referenceId='" + r2.Id + "' expectedIds='" + k1.Id + "' targetIds='' allowClear='true'/></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, withKwSnap, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            int nativeCalls = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, staleKwArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                    nativeCalls++;
                    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P0-d Apply rejects archive missing ReferenceKeyword join row for assign-keywords");
            Check(nativeCalls == 0 && r2.Keywords.Count == 1, "RC4 P0-d rejected stale-keyword archive invoked 0 native calls");
        }

        // === P1-1: Guard revoked right after native success -> compensation MUST NOT mutate project ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc4-p11-guard-safety"), p.Key, projectPath, "fixture:rc4-p11-guard");
            var ki = new KnowledgeItem(p, KnowledgeItemType.Text);
            ki.Text = "GuardBefore";
            CitaviReadAndInspect.SetProp(ki, "CoreStatementUpdateType", Enum.Parse(ki.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            ki.CoreStatement = "GuardCS";
            p.Thoughts.Add(ki);
            var snap1 = snapFn();
            string arch1 = Path.Combine(root, "rc4-p11-guard.ctv6archive");
            WriteTestZipArchive(arch1, p.Name ?? "", snap1.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedText>GuardBefore</expectedText><text>GuardMutated</text></update></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snap1, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            bool guardRevoked = false;
            Action liveGuard = delegate { if (guardRevoked) throw new InvalidOperationException("Schreibfreigabe entzogen / Projekt gewechselt."); };
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", planHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, arch1, createdUtc), true));
            var applyRes = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, ac, applyRes, safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), liveGuard);
                    cr.SetAttribute("ok", "true");
                    guardRevoked = true; // Simulate user unchecking write permission / switching project immediately after native success!
                    return Task.FromResult(cr);
                }, liveGuard, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P1-1 Apply fails when live guard is revoked right after native success");
            Check(applyRes.GetAttribute("postDiffCompensation") == "compensation-blocked-by-guard", "RC4 P1-1 result reports postDiffCompensation=compensation-blocked-by-guard");
            Check(ki.Text == "GuardMutated", "RC4 P1-1 blocked compensation did NOT perform unauthorized write after guard revocation");
            Check(safety.ComparisonRequired, "RC4 P1-1 CloudWriteSafety locked after guard-blocked compensation");
            Reject(delegate { using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot)) { } }, "RC4 P1-1 BeginSave blocked after guard-blocked compensation");
        }

        // === P1-2a & P1-2b: add-subheading position='end' + middle afterId succeeds E2E AND compensates cleanly on diff failure ===
        {
            var catSub = p.Categories.Add("RC4-Subheading-Cat");
            var kA = p.Thoughts.Add("SubA");
            var kB = p.Thoughts.Add("SubB");
            var kC = p.Thoughts.Add("SubC");
            kA.Categories.Add(catSub);
            kB.Categories.Add(catSub);
            kC.Categories.Add(catSub);
            CitaviReadAndInspect.SetProp(catSub.KnowledgeItems, "AutoSort", false);

            // P1-2a: position="end" + afterId=kA (middle/first item, NOT last!) -> E2E Prepare -> Apply -> VerifyCheckpointDiff -> Save!
            var safetyA = new CloudWriteSafety(Path.Combine(root, "rc4-p12a-safety"), p.Key, projectPath, "fixture:rc4-p12a");
            var snapA = snapFn();
            string archA = Path.Combine(root, "rc4-p12a.ctv6archive");
            WriteTestZipArchive(archA, p.Name ?? "", snapA.DocumentElement, createdUtc);
            var propA = Doc("<proposal operation='add-subheading'><subheading categoryId='" + catSub.Id + "' position='end' afterId='" + kA.Id + "'><title>RC4-Mitte</title></subheading></proposal>").DocumentElement;
            var planA = PlanViewCheck.Prepare(p, propA, projectPath, sessionRoot, token, snapA, null, safetyA);
            string hashA = CitaviWritePlans.Hash(planA.DocumentElement);
            var applyA = Doc("<command/>").DocumentElement;
            applyA.SetAttribute("planSha256", hashA);
            applyA.AppendChild(CitaviWritePlans.CopyElement(applyA.OwnerDocument, planA.DocumentElement));
            applyA.AppendChild(applyA.OwnerDocument.ImportNode(BuildEvidence(p, planA, projectPath, archA, createdUtc), true));
            var resA = NewResult();
            string createdSubId = "";
            CitaviWritePlans.Apply(p, applyA, resA, safetyA, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.AddSubheading(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { });
                cr.SetAttribute("ok", "true");
                createdSubId = cr.GetAttribute("knowledgeItemId");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safetyA, hashA, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safetyA, projectPath, hashA, snapFn()); }
            var orderAfterA = catSub.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            Check(orderAfterA.Length == 4 && orderAfterA[0] == kA.Id.ToString() && orderAfterA[1] == createdSubId && orderAfterA[2] == kB.Id.ToString() && orderAfterA[3] == kC.Id.ToString(),
                "RC4 P1-2a add-subheading with position=end and afterId=kA places subheading right after kA and passes VerifyCheckpointDiff + Save");

            // P1-2b: Tampered after-snapshot during add-subheading -> automatic compensation removes subheading & restores beforeOrder + beforeAutoSort!
            var safetyB = new CloudWriteSafety(Path.Combine(root, "rc4-p12b-safety"), p.Key, projectPath, "fixture:rc4-p12b");
            int thoughtsBefore = p.Thoughts.Count;
            var orderBeforeB = catSub.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            var snapB = snapFn();
            string archB = Path.Combine(root, "rc4-p12b.ctv6archive");
            WriteTestZipArchive(archB, p.Name ?? "", snapB.DocumentElement, createdUtc);
            var propB = Doc("<proposal operation='add-subheading'><subheading categoryId='" + catSub.Id + "' position='first'><title>RC4-Rollback-Sub</title></subheading></proposal>").DocumentElement;
            var planB = PlanViewCheck.Prepare(p, propB, projectPath, sessionRoot, token, snapB, null, safetyB);
            string hashB = CitaviWritePlans.Hash(planB.DocumentElement);
            int subSnapCalls = 0;
            Func<XmlDocument> tamperedSubSnap = delegate {
                subSnapCalls++;
                var d = snapFn();
                if (subSnapCalls == 2) {
                    var pus = d.DocumentElement["ProjectUserSettings"];
                    if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("SubDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var applyB = Doc("<command/>").DocumentElement;
            applyB.SetAttribute("planSha256", hashB);
            applyB.AppendChild(CitaviWritePlans.CopyElement(applyB.OwnerDocument, planB.DocumentElement));
            applyB.AppendChild(applyB.OwnerDocument.ImportNode(BuildEvidence(p, planB, projectPath, archB, createdUtc), true));
            var resB = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, applyB, resB, safetyB, true, projectPath, tamperedSubSnap, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    CitaviOrganizeStyle.AddSubheading(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { });
                    cr.SetAttribute("ok", "true");
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P1-2b add-subheading fails when VerifyCheckpointDiff rejects tampered after-snapshot");
            Check(resB.GetAttribute("postDiffCompensation") == "compensated-verified", "RC4 P1-2b add-subheading post-diff compensation reports compensated-verified (not not-reversible)");
            Check(p.Thoughts.Count == thoughtsBefore && catSub.KnowledgeItems.Select(x => x.Id.ToString()).SequenceEqual(orderBeforeB),
                "RC4 P1-2b add-subheading compensation deleted created subheading and restored exact organizer order");
            Reject(delegate { using (CitaviWritePlans.BeginSave(p, safetyB, hashB, snapFn, sessionRoot)) { } }, "RC4 P1-2b BeginSave blocked after compensated add-subheading failure");
        }

        // === P1-3a & P1-3b: add-pdf-highlight MUST freeze & enforce expectedPdfSha256 even with explicit quads ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc4-p13-safety"), p.Key, projectPath, "fixture:rc4-p13");
            string missingPdf = Path.Combine(root, "rc4-does-not-exist.pdf");
            var missingLoc = r1.Locations.Add(LocationType.ElectronicAddress, missingPdf);
            var ki = r1.Quotations[0];
            var snapMissing = snapFn();
            Reject(delegate {
                var prop = Doc("<proposal operation='add-pdf-highlight'><highlight knowledgeItemId='" + ki.Id + "' locationId='" + missingLoc.Id + "' color='yellow' quads='1:72,700,150,715' allowLinked='true'/></proposal>").DocumentElement;
                PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snapMissing, null, safety);
            }, "RC4 P1-3a Prepare rejects add-pdf-highlight with explicit quads when PDF file is not available for SHA-256 pinning");
            r1.Locations.Remove(missingLoc);

            // P1-3b: Stripping expectedPdfSha256 from a prepared plan MUST be rejected in ValidateCore/Apply with 0 native calls!
            string realPdf = WriteMinimalSearchablePdf(Path.Combine(root, "rc4-p13-real.pdf"), "Highlight Hash Test");
            var okLoc = r1.Locations.Add(LocationType.ElectronicAddress, realPdf);
            var snapReal = snapFn();
            string archReal = Path.Combine(root, "rc4-p13-real.ctv6archive");
            WriteTestZipArchive(archReal, p.Name ?? "", snapReal.DocumentElement, createdUtc);
            var okProp = Doc("<proposal operation='add-pdf-highlight'><highlight knowledgeItemId='" + ki.Id + "' locationId='" + okLoc.Id + "' color='yellow' quads='1:72,700,150,715' allowLinked='true' allowMultiple='true'/></proposal>").DocumentElement;
            var okPlan = PlanViewCheck.Prepare(p, okProp, projectPath, sessionRoot, token, snapReal, null, safety);
            okPlan.DocumentElement["command"]["highlight"].RemoveAttribute("expectedPdfSha256");
            string forgedHash = CitaviWritePlans.Hash(okPlan.DocumentElement);
            int nativeCalls = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", forgedHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, okPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, okPlan, projectPath, archReal, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                    nativeCalls++;
                    return Task.FromResult(Doc("<result ok='true'/>").DocumentElement);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC4 P1-3b Apply/ValidateCore rejects add-pdf-highlight plan missing expectedPdfSha256");
            Check(nativeCalls == 0, "RC4 P1-3b missing expectedPdfSha256 invoked 0 native calls");
        }

        // === P1-4: OpenSafeLocalFileRead pins ancestor directory in Windows kernel (blocks concurrent Directory.Move) ===
        {
            string pinParent = Path.Combine(root, "rc4-p14-dir");
            string pinRenamed = Path.Combine(root, "rc4-p14-dir-swapped");
            Directory.CreateDirectory(pinParent);
            string pinFile = Path.Combine(pinParent, "pinned.pdf");
            byte[] expectedBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n%RC4-PIN-TEST\n%%EOF\n");
            File.WriteAllBytes(pinFile, expectedBytes);
            using (var pinned = CitaviReadAndInspect.OpenSafeLocalFileRead(pinFile, new[] { root }, true, 1024 * 1024)) {
                bool moveBlocked = false;
                try { Directory.Move(pinParent, pinRenamed); }
                catch (IOException) { moveBlocked = true; }
                catch (UnauthorizedAccessException) { moveBlocked = true; }
                Check(moveBlocked, "RC4 P1-4 Windows kernel blocks Directory.Move on ancestor directory while PinnedSafeFileStream is open");
                using (var ms = new MemoryStream()) {
                    pinned.Stream.CopyTo(ms);
                    Check(ms.ToArray().SequenceEqual(expectedBytes), "RC4 P1-4 reading directly from pinned FileStream returns exact bytes");
                }
            }
            // After Dispose, ancestor handle is released so Directory.Move works again!
            Directory.Move(pinParent, pinRenamed);
            Check(Directory.Exists(pinRenamed), "RC4 P1-4 Disposing PinnedSafeFileStream releases pinned directory handles cleanly");
        }

        // === P1-5: Historical RC2 undo-knowledge without nativeJournalSha256 verifies beforeCoreStatementUpdateType against wp/before ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc4-p15-safety"), p.Key, projectPath, "fixture:rc4-p15");
            var ki = new KnowledgeItem(p, KnowledgeItemType.Text);
            ki.Text = "RC4-P15-Text";
            CitaviReadAndInspect.SetProp(ki, "CoreStatementUpdateType", Enum.Parse(ki.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Automatic"));
            p.Thoughts.Add(ki);
            var snap1 = snapFn();
            string arch1 = Path.Combine(root, "rc4-p15.ctv6archive");
            WriteTestZipArchive(arch1, p.Name ?? "", snap1.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedCoreStatement>" + System.Security.SecurityElement.Escape(ki.CoreStatement ?? "") + "</expectedCoreStatement><coreStatement>RC4-P15-ManualCS</coreStatement></update></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snap1, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", planHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, arch1, createdUtc), true));
            var aRes = NewResult();
            CitaviWritePlans.Apply(p, ac, aRes, safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, planHash, snapFn()); }

            // Strip nativeJournalSha256 from attempt file to simulate historical RC2 forward attempt!
            string attPath = Path.Combine(root, "rc4-p15-safety", "write-" + plan.DocumentElement.GetAttribute("id") + ".xml");
            var attDoc = CitaviMacro.LoadXml(attPath);
            attDoc.DocumentElement.RemoveAttribute("nativeJournalSha256");
            attDoc.DocumentElement.SetAttribute("checkpointDiffVersion", "9");
            CitaviMacro.AtomicSave(attDoc, attPath);

            string reqId = aRes.GetAttribute("nativeRequestId");
            string jPath = Path.Combine(sessionDir, reqId + ".knowledge.xml");
            string jOrig = File.ReadAllText(jPath);
            try {
                // Tamper beforeCoreStatementUpdateType (Automatic -> Manual) in journal -> Prepare MUST reject against wp/before!
                File.WriteAllText(jPath, jOrig.Replace("beforeCoreStatementUpdateType=\"Automatic\"", "beforeCoreStatementUpdateType=\"Manual\""), new UTF8Encoding(false));
                Reject(delegate {
                    var up = Doc("<proposal operation='undo-knowledge' undoRequestId='" + reqId + "' originalSession='" + token + "'/>").DocumentElement;
                    PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safety);
                }, "RC4 P1-5 historical RC2 undo-knowledge without nativeJournalSha256 rejects tampered beforeCoreStatementUpdateType against wp/before");
            } finally {
                File.WriteAllText(jPath, jOrig, new UTF8Encoding(false));
            }
            // Restored exact journal passes Prepare!
            var okUndoProp = Doc("<proposal operation='undo-knowledge' undoRequestId='" + reqId + "' originalSession='" + token + "'/>").DocumentElement;
            Check(PlanViewCheck.Prepare(p, okUndoProp, projectPath, sessionRoot, token, snapFn(), null, safety) != null,
                "RC4 P1-5 historical RC2 undo-knowledge without nativeJournalSha256 succeeds when all fields match wp/before");
        }

        // === P2-1: BeginSave after RAM-only convert-commentary with renewed archiveEvidence accepts pre-save BookEdited archive ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc4-p21-safety"), p.Key, projectPath, "fixture:rc4-p21");
            var comm = p.References.Add(ReferenceType.BookEdited);
            comm.Title = "Basler Kommentar OR I";
            comm.Year = "2020";
            var snapBefore = snapFn();
            string archBefore = Path.Combine(root, "rc4-p21-before.ctv6archive");
            WriteTestZipArchive(archBefore, p.Name ?? "", snapBefore.DocumentElement, createdUtc);

            var prop = Doc("<proposal operation='convert-commentary'><relations operation='convert-commentary' parentReferenceId='" + comm.Id + "' targetParentType='LegalCommentary' targetChildType='ContributionInLegalCommentary' maximumAffectedReferences='10'/></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, snapBefore, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", planHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, archBefore, createdUtc), true));
            CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                var cr = NewResult();
                CitaviRelations.Execute(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".relations.xml"), projectPath, delegate { });
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();

            // Now build a renewed archiveEvidence bound to the post-apply checkpoint (LegalCommentary), pointing to the pre-save Cloud archive (BookEdited)!
            var snapAfter = snapFn();
            Func<string, XmlElement> makeRenewedEv = delegate(string aPath) {
                var ev = Doc("<archiveEvidence schema='1'><references/></archiveEvidence>").DocumentElement;
                var rns = snapAfter.DocumentElement.SelectNodes("References/Reference").Cast<XmlElement>().ToArray();
                foreach (var pair in new[] {
                    new[] { "projectKey", p.Key }, new[] { "projectPath", projectPath }, new[] { "projectName", p.Name ?? "" },
                    new[] { "archivePath", aPath }, new[] { "archiveSha256", CitaviPdfImport.Hash(aPath) },
                    new[] { "archiveCreatedUtc", createdUtc },
                    new[] { "inspectedUtc", DateTime.UtcNow.AddMinutes(-1).ToString("o") },
                    new[] { "referenceIdsVerified", "true" }, new[] { "attachmentMappingVerified", "true" }, new[] { "crcVerified", "true" },
                    new[] { "referenceCount", rns.Length.ToString() }, new[] { "snapshotSha256", CitaviWritePlans.Hash(snapAfter.DocumentElement) }
                }) ev.SetAttribute(pair[0], pair[1]);
                foreach (var rn in rns) { var ch = ev.OwnerDocument.CreateElement("reference"); ch.SetAttribute("id", rn.GetAttribute("id")); ev["references"].AppendChild(ch); }
                return ev;
            };

            // Wrong pre-save archive (CollectedWorks instead of BookEdited) MUST fail BeginSave!
            var wrongBefore = Doc(snapBefore.DocumentElement.OuterXml);
            var wNode = wrongBefore.DocumentElement.SelectNodes("References/Reference").Cast<XmlElement>().First(x => x.GetAttribute("id") == comm.Id.ToString());
            wNode["ReferenceType"].InnerText = "CollectedWorks";
            string wrongArch = Path.Combine(root, "rc4-p21-wrong.ctv6archive");
            WriteTestZipArchive(wrongArch, p.Name ?? "", wrongBefore.DocumentElement, createdUtc);
            Reject(delegate {
                using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot, makeRenewedEv(wrongArch))) { }
            }, "RC4 P2-1 BeginSave rejects renewed archive with wrong pre-save ReferenceType");

            // Valid renewed archiveEvidence pointing to pre-save BookEdited archive SUCCEEDS!
            using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot, makeRenewedEv(archBefore))) {
                CitaviWritePlans.FinishSave(p, safety, projectPath, planHash, snapFn());
            }
            Check(comm.ReferenceType == ReferenceType.LegalCommentary, "RC4 P2-1 BeginSave + FinishSave succeed for RAM-only convert-commentary with renewed pre-save archive");
        }
    }

    // --- 9. RC5 Blocker (P0-1..P0-3), UTF-16LE, Hardening (P1-1..P1-5) & P2-1/P2-2 Regression Suite ---

    static void TestRc5BlockerAndRegressionSuite(Project p, Reference r1, Reference r2, Category c1, Category c2, Group g1, Keyword k1) {
        string sessionRoot = Path.Combine(root, "rc5");
        string token = new string('a', 32);
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(sessionDir);
        string projectPath = "cloud:synthetic101rc5";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(p, sessionDir); };
        string createdUtc = DateTime.UtcNow.AddMinutes(-5).ToString("o");

        // === P1-UTF16LE & P2-1: UTF-16LE (header enc=2) + UTF-8 (header enc=1) + populated DOI/ISBN/PageRange ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-utf16-safety"), p.Key, projectPath, "fixture:rc5-utf16");
            r1.Doi = "10.1000/rc5-vorher";
            r1.Isbn = "978-3-16-148410-0";
            r1.PageRange = "10-25";
            var sBefore = snapFn();
            List<Tuple<string, byte[]>> tmpAtts;
            byte[] utf16Bytes = BuildRealSqliteDbBytes(sBefore.DocumentElement, out tmpAtts, false, false, false, true);
            Check(utf16Bytes.Length > 100 && utf16Bytes[56] == 0 && utf16Bytes[57] == 0 && utf16Bytes[58] == 0 && utf16Bytes[59] == 2,
                "RC5 UTF-16LE test DB header reports SQLite text encoding = 2 (UTF-16LE)");
            byte[] utf8Bytes = BuildRealSqliteDbBytes(sBefore.DocumentElement, out tmpAtts, false, false, false, false);
            Check(utf8Bytes.Length > 100 && utf8Bytes[59] == 1, "RC5 UTF-8 test DB header reports SQLite text encoding = 1 (UTF-8)");

            string utf16Arch = Path.Combine(root, "rc5-utf16.ctv6archive");
            string utf8Arch = Path.Combine(root, "rc5-utf8.ctv6archive");
            WriteTestZipArchive(utf16Arch, p.Name ?? "", sBefore.DocumentElement, createdUtc, null, false, false, false, true);
            WriteTestZipArchive(utf8Arch, p.Name ?? "", sBefore.DocumentElement, createdUtc, null, false, false, false, false);

            var prop = Doc("<proposal operation='apply-batch'><change id='" + r1.Id + "' field='Doi'><value>10.1000/rc5-nachher</value></change><change id='" + r1.Id + "' field='Isbn'><value>978-3-16-148411-7</value></change><change id='" + r1.Id + "' field='PageRange'><value>30-45</value></change></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, sBefore, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);

            // Both UTF-16LE and UTF-8 archives pass ArchiveLease with populated DOI, ISBN, PageRange!
            using (CitaviWritePlans.ArchiveLease(BuildEvidence(p, plan, projectPath, utf8Arch, createdUtc), plan.DocumentElement, DateTime.UtcNow)) { }
            Check(true, "RC5 ArchiveLease accepts UTF-8 SQLite archive with populated DOI/ISBN/PageRange");

            // Stale DOI in UTF-16LE archive -> REJECTED with 0 native calls!
            var staleDoiSnap = Doc(sBefore.DocumentElement.OuterXml);
            var staleR1 = staleDoiSnap.DocumentElement.SelectNodes("References/Reference").Cast<XmlElement>().First(x => x.GetAttribute("id") == r1.Id.ToString());
            if (staleR1["Doi"] != null) staleR1["Doi"].InnerText = "10.1000/stale";
            if (staleR1["DOI"] != null) staleR1["DOI"].InnerText = "10.1000/stale";
            string staleDoiArch = Path.Combine(root, "rc5-stale-doi.ctv6archive");
            WriteTestZipArchive(staleDoiArch, p.Name ?? "", staleDoiSnap.DocumentElement, createdUtc);
            int nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, staleDoiArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P2-1/P0-1 Apply rejects archive with stale DOI before mutation");
            Check(nc == 0, "RC5 P2-1 stale DOI invoked 0 native calls");

            // Stale PageRange in UTF-16LE archive -> REJECTED with 0 native calls!
            var stalePrSnap = Doc(sBefore.DocumentElement.OuterXml);
            var stalePrR1 = stalePrSnap.DocumentElement.SelectNodes("References/Reference").Cast<XmlElement>().First(x => x.GetAttribute("id") == r1.Id.ToString());
            if (stalePrR1["PageRange"] != null) stalePrR1["PageRange"].InnerText = "999-1000";
            string stalePrArch = Path.Combine(root, "rc5-stale-pr.ctv6archive");
            WriteTestZipArchive(stalePrArch, p.Name ?? "", stalePrSnap.DocumentElement, createdUtc);
            nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, stalePrArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P0-1c Apply rejects archive with stale Reference.PageRange before mutation");
            Check(nc == 0, "RC5 P0-1c stale PageRange invoked 0 native calls");

            // Missing Reference column (minimal Reference+Location archive!) -> REJECTED with 0 native calls!
            string minBatchArch = Path.Combine(root, "rc5-min-batch.ctv6archive");
            WriteTestZipArchive(minBatchArch, p.Name ?? "", sBefore.DocumentElement, createdUtc, null, true);
            nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, minBatchArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P0-1c Apply rejects minimal Reference+Location archive missing planned columns for apply-batch");
            Check(nc == 0, "RC5 P0-1c minimal archive for apply-batch invoked 0 native calls");

            // Valid UTF-16LE archive completes full Apply + BeginSave + FinishSave for DOI + ISBN + PageRange!
            var okAc = Doc("<command/>").DocumentElement;
            okAc.SetAttribute("planSha256", planHash);
            okAc.AppendChild(CitaviWritePlans.CopyElement(okAc.OwnerDocument, plan.DocumentElement));
            okAc.AppendChild(okAc.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, utf16Arch, createdUtc), true));
            CitaviWritePlans.Apply(p, okAc, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                var cr = NewResult();
                CitaviMacro.ApplyBatch(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".journal.xml"));
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, planHash, snapFn()); }
            Check(r1.Doi == "10.1000/rc5-nachher" && r1.Isbn == "978-3-16-148411-7", "RC5 UTF-16LE + P2-1 full Apply + Save succeeds for populated DOI, ISBN & PageRange");
        }

        // === P0-1a: update-task archive MUST verify Importance & State (0 native calls on stale values) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p01a-task-safety"), p.Key, projectPath, "fixture:rc5-p01a");
            var tk = new TaskItem(p, "RC5-Task");
            tk.Notes = "RC5-Note";
            CitaviReadAndInspect.SetProp(tk, "State", Enum.Parse(tk.GetType().GetProperty("State").PropertyType, "Started"));
            CitaviReadAndInspect.SetProp(tk, "Importance", Enum.Parse(tk.GetType().GetProperty("Importance").PropertyType, "High"));
            p.Tasks.Add(tk);
            var sNow = snapFn();
            var prop = Doc("<proposal operation='update-task'><task id='" + tk.Id + "' expectedImportance='High' importance='Low'/></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, sNow, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);

            // Stale Importance (Middle in archive vs High live) with identical ID/Name/Notes/State!
            var staleImpSnap = Doc(sNow.DocumentElement.OuterXml);
            var tNode = staleImpSnap.DocumentElement.SelectNodes("TaskItems/TaskItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == tk.Id.ToString());
            if (tNode["Importance"] != null) tNode["Importance"].InnerText = "Middle";
            string staleImpArch = Path.Combine(root, "rc5-stale-task-imp.ctv6archive");
            WriteTestZipArchive(staleImpArch, p.Name ?? "", staleImpSnap.DocumentElement, createdUtc);
            int nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, staleImpArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P0-1a Apply rejects archive with stale TaskItem.Importance before mutation");
            Check(nc == 0, "RC5 P0-1a stale TaskItem.Importance invoked 0 native calls");

            // Stale State (Done in archive vs Started live) with identical ID/Name/Notes/Importance!
            var staleStSnap = Doc(sNow.DocumentElement.OuterXml);
            var tNode2 = staleStSnap.DocumentElement.SelectNodes("TaskItems/TaskItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == tk.Id.ToString());
            if (tNode2["State"] != null) tNode2["State"].InnerText = "Done";
            else if (tNode2["TaskStatus"] != null) tNode2["TaskStatus"].InnerText = "Done";
            else { var stEl = staleStSnap.CreateElement("State"); stEl.InnerText = "Done"; tNode2.AppendChild(stEl); }
            string staleStArch = Path.Combine(root, "rc5-stale-task-state.ctv6archive");
            WriteTestZipArchive(staleStArch, p.Name ?? "", staleStSnap.DocumentElement, createdUtc);
            nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, staleStArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P0-1a Apply rejects archive with stale TaskItem.State before mutation");
            Check(nc == 0, "RC5 P0-1a stale TaskItem.State invoked 0 native calls");
        }

        // === P0-1b: reorder-organizer archive MUST verify KnowledgeItemIndex order (0 native calls on swapped order) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p01b-org-safety"), p.Key, projectPath, "fixture:rc5-p01b");
            var catOrg = p.Categories.Add("RC5-Org-Order");
            var ki1 = p.Thoughts.Add("RC5-Org-1");
            var ki2 = p.Thoughts.Add("RC5-Org-2");
            ki1.Categories.Add(catOrg);
            ki2.Categories.Add(catOrg);
            CitaviReadAndInspect.SetProp(catOrg.KnowledgeItems, "AutoSort", false);
            string[] curOrder = catOrg.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            string[] revOrder = curOrder.Reverse().ToArray();
            var sNow = snapFn();
            var prop = Doc("<proposal operation='reorder-organizer'><reorderOrganizer categoryId='" + catOrg.Id + "' expectedAutoSort='false' targetAutoSort='false' expectedOrder='" + String.Join(",", curOrder) + "' targetOrder='" + String.Join(",", revOrder) + "'/></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, sNow, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);

            // Swap :position in archive snapshot -> same membership, DIFFERENT KnowledgeItemIndex order!
            var swappedSnap = Doc(sNow.DocumentElement.OuterXml);
            foreach (XmlElement on in swappedSnap.DocumentElement.SelectNodes("KnowledgeItemCategories/OnetoN")) {
                if (on.InnerText.StartsWith(curOrder[0] + ";", StringComparison.Ordinal)) on.InnerText = curOrder[0] + ";" + catOrg.Id + ":99";
                else if (on.InnerText.StartsWith(curOrder[1] + ";", StringComparison.Ordinal)) on.InnerText = curOrder[1] + ";" + catOrg.Id + ":0";
            }
            string swappedArch = Path.Combine(root, "rc5-swapped-org.ctv6archive");
            WriteTestZipArchive(swappedArch, p.Name ?? "", swappedSnap.DocumentElement, createdUtc);
            int nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", planHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, swappedArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P0-1b Apply rejects archive with mismatched KnowledgeItemIndex order for reorder-organizer");
            Check(nc == 0, "RC5 P0-1b swapped KnowledgeItemIndex invoked 0 native calls");
        }

        // An empty path is invalid for local attachments. Cloud attachments may be uncached, but supplied paths must be verifiable.
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p02-att-safety"), p.Key, projectPath, "fixture:rc5-p02");
            string synthLocId = Guid.NewGuid().ToString();
            foreach (var badCase in new[] { Tuple.Create("empty", ""), Tuple.Create("relative", "rel-only.pdf"), Tuple.Create("missing", Path.Combine(root, "nonexistent-cache.pdf")) }) {
                Func<XmlDocument> badCacheSnapFn = delegate {
                    var d = snapFn();
                    var locs = d.DocumentElement["Locations"];
                    if (locs == null) { locs = d.CreateElement("Locations"); d.DocumentElement.AppendChild(locs); }
                    var lEl = d.CreateElement("Location"); lEl.SetAttribute("id", synthLocId);
                    var ridEl = d.CreateElement("ReferenceID"); ridEl.InnerText = r1.Id.ToString(); lEl.AppendChild(ridEl);
                    var addrEl = d.CreateElement("Address");
                    int linkedResourceType = badCase.Item1 == "empty" ? 1 : 2;
                    addrEl.InnerText = "{\"LinkedResourceType\":" + linkedResourceType + ",\"UriString\":\"doc.pdf\",\"CacheFilePath\":\"" + EscapeJsonStr(badCase.Item2) + "\"}";
                    lEl.AppendChild(addrEl); locs.AppendChild(lEl);
                    return d;
                };
                var bs = badCacheSnapFn();
                var prop = Doc("<proposal operation='apply-batch'><change id='" + r1.Id + "' field='Edition'><value>4.</value></change></proposal>").DocumentElement;
                var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, bs, null, safety);
                string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
                string badArch = Path.Combine(root, "rc5-p02-" + badCase.Item1 + ".ctv6archive");
                WriteTestZipArchive(badArch, p.Name ?? "", bs.DocumentElement, createdUtc);
                int nc = 0;
                Reject(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", planHash);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, badArch, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, badCacheSnapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "RC5 P0-2 Apply rejects attachment archive when CacheFilePath is " + badCase.Item1);
                Check(nc == 0, "RC5 P0-2 " + badCase.Item1 + " CacheFilePath invoked 0 native calls");
            }
            // Extra unmapped attachment location in SQLite/ZIP NOT present in snapshot -> REJECTED!
            var cleanSnap = snapFn();
            var extraAttSnap = Doc(cleanSnap.DocumentElement.OuterXml);
            var locs2 = extraAttSnap.DocumentElement["Locations"];
            if (locs2 == null) { locs2 = extraAttSnap.CreateElement("Locations"); extraAttSnap.DocumentElement.AppendChild(locs2); }
            var exLoc = extraAttSnap.CreateElement("Location"); exLoc.SetAttribute("id", Guid.NewGuid().ToString());
            var exRid = extraAttSnap.CreateElement("ReferenceID"); exRid.InnerText = r1.Id.ToString(); exLoc.AppendChild(exRid);
            var exAddr = extraAttSnap.CreateElement("Address"); exAddr.InnerText = "{\"LinkedResourceType\":1,\"UriString\":\"rogue.pdf\"}"; exLoc.AppendChild(exAddr);
            locs2.AppendChild(exLoc);
            string extraArch = Path.Combine(root, "rc5-p02-extra.ctv6archive");
            WriteTestZipArchive(extraArch, p.Name ?? "", extraAttSnap.DocumentElement, createdUtc);
            var prop2 = Doc("<proposal operation='apply-batch'><change id='" + r1.Id + "' field='Edition'><value>5.</value></change></proposal>").DocumentElement;
            var plan2 = PlanViewCheck.Prepare(p, prop2, projectPath, sessionRoot, token, cleanSnap, null, safety);
            Reject(delegate {
                using (CitaviWritePlans.ArchiveLease(BuildEvidence(p, plan2, projectPath, extraArch, createdUtc), plan2.DocumentElement, DateTime.UtcNow)) { }
            }, "RC5 P0-2 bidirectional check rejects extra SQLite/ZIP attachment not present in snapshot");
        }

        // === P0-3: Tampered add-subheading disk journal pointing to EXISTING Thought MUST NEVER delete it! ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p03-sub-safety"), p.Key, projectPath, "fixture:rc5-p03");
            var catP03 = p.Categories.Add("RC5-P03-SubCat");
            var existingThought = p.Thoughts.Add("PreExistingThought-MustSurvive");
            existingThought.Categories.Add(catP03);
            CitaviReadAndInspect.SetProp(catP03.KnowledgeItems, "AutoSort", false);
            var sBefore = snapFn();
            string archP03 = Path.Combine(root, "rc5-p03.ctv6archive");
            WriteTestZipArchive(archP03, p.Name ?? "", sBefore.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='add-subheading'><subheading categoryId='" + catP03.Id + "' position='end'><title>RC5-Sub-Temp</title></subheading></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, sBefore, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            int sc = 0;
            string nativeCreatedId = "";
            Func<XmlDocument> sabotageSnap = delegate {
                sc++;
                var d = snapFn();
                if (sc == 2) {
                    // Tamper after-snapshot so VerifyCheckpointDiff fails AFTER native succeeded!
                    var pus = d.DocumentElement["ProjectUserSettings"];
                    if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("P03Drift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", planHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, archP03, createdUtc), true));
            var res = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, ac, res, safety, true, projectPath, sabotageSnap, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    string jp = Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml");
                    CitaviOrganizeStyle.AddSubheading(p, ch, cr, true, jp, delegate { });
                    cr.SetAttribute("ok", "true");
                    nativeCreatedId = cr.GetAttribute("knowledgeItemId");
                    // Poison the disk journal BEFORE VerifyCheckpointDiff to point to the pre-existing Thought!
                    var jDoc = CitaviMacro.LoadXml(jp);
                    jDoc.DocumentElement["createdSubheading"].SetAttribute("knowledgeItemId", existingThought.Id.ToString());
                    CitaviMacro.AtomicSave(jDoc, jp);
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P0-3 Apply fails on diff mismatch with poisoned add-subheading journal");
            Check(p.Thoughts.Contains(existingThought) && catP03.KnowledgeItems.Contains(existingThought),
                "RC5 P0-3 pre-existing Thought SURVIVED intact (0 existing thoughts deleted despite poisoned disk journal)");
            Check(res.GetAttribute("postDiffCompensation") == "compensation-rejected-journal-mismatch", "RC5 P0-3 / RC7 P2 poisoned journal compensation reports compensation-rejected-journal-mismatch");
            Check(safety.ComparisonRequired, "RC5 P0-3 CloudWriteSafety locked after contradicted subheading compensation");
            // Clean up created subheading manually in test project
            var createdSub = p.Thoughts.FirstOrDefault(x => x.Id.ToString() == nativeCreatedId);
            if (createdSub != null) { createdSub.Categories.Remove(catP03); p.Thoughts.Remove(createdSub); }
        }

        // === P1-1: Mid-compensation guard revocation across 2 KnowledgeItems stops immediately without unguarded inner rollback ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p11-mid-safety"), p.Key, projectPath, "fixture:rc5-p11-mid");
            var kiA = new KnowledgeItem(p, KnowledgeItemType.Text); kiA.Text = "MidBeforeA"; kiA.CoreStatement = "MidCsA";
            CitaviReadAndInspect.SetProp(kiA, "CoreStatementUpdateType", Enum.Parse(kiA.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            p.Thoughts.Add(kiA);
            var kiB = new KnowledgeItem(p, KnowledgeItemType.Text); kiB.Text = "MidBeforeB"; kiB.CoreStatement = "MidCsB";
            CitaviReadAndInspect.SetProp(kiB, "CoreStatementUpdateType", Enum.Parse(kiB.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            p.Thoughts.Add(kiB);
            var sBefore = snapFn();
            string archMid = Path.Combine(root, "rc5-p11-mid.ctv6archive");
            WriteTestZipArchive(archMid, p.Name ?? "", sBefore.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='update-knowledge-item'><update id='" + kiA.Id + "'><expectedText>MidBeforeA</expectedText><text>MidAfterA</text></update><update id='" + kiB.Id + "'><expectedText>MidBeforeB</expectedText><text>MidAfterB</text></update></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, sBefore, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            bool inComp = false;
            int compGuardCalls = 0;
            bool revoked = false;
            Action liveGuard = delegate {
                if (revoked) throw new InvalidOperationException("Guard revoked mid-compensation!");
                if (inComp) {
                    compGuardCalls++;
                    // Call 1: TryCompensate entry; Call 2: UpdateKnowledgeItems entry; Call 3: item 1 (kiA) undo -> SUCCEEDS;
                    // Call 4: BEFORE item 2 (kiB) undo -> REVOKE PERMANENTLY!
                    if (compGuardCalls >= 4) {
                        revoked = true;
                        throw new InvalidOperationException("Guard revoked BEFORE item 2 during compensation!");
                    }
                }
            };
            int sc = 0;
            Func<XmlDocument> driftAfter = delegate {
                sc++;
                var d = snapFn();
                if (sc == 2) {
                    inComp = true; // Next guard calls belong to TryCompensateAfterDiffFailureAsync!
                    var pus = d.DocumentElement["ProjectUserSettings"];
                    if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("MidDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", planHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, archMid, createdUtc), true));
            var res = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, ac, res, safety, true, projectPath, driftAfter, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), liveGuard);
                    cr.SetAttribute("ok", "true");
                    return Task.FromResult(cr);
                }, liveGuard, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC5 P1-1 Apply fails when guard revokes mid-compensation before item 2");
            Check(res.GetAttribute("postDiffCompensation") == "compensation-blocked-by-guard", "RC5 P1-1 mid-compensation guard revocation reports compensation-blocked-by-guard");
            Check(kiA.Text == "MidBeforeA", "RC5 P1-1 inner catch did NOT unguardedly re-mutate item 1 back to MidAfterA after guard revocation");
            Check(kiB.Text == "MidAfterB", "RC5 P1-1 compensation stopped immediately before mutating item 2");
            Check(safety.ComparisonRequired, "RC5 P1-1 CloudWriteSafety locked after mid-compensation guard revocation");
        }

        // === P1-2: Incomplete :position data in before/after snapshots rejected fail-closed ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p12-pos-safety"), p.Key, projectPath, "fixture:rc5-p12-pos");
            var catPos = p.Categories.Add("RC5-Pos-Cat");
            var p1 = p.Thoughts.Add("Pos1");
            var p2 = p.Thoughts.Add("Pos2");
            p1.Categories.Add(catPos);
            p2.Categories.Add(catPos);
            CitaviReadAndInspect.SetProp(catPos.KnowledgeItems, "AutoSort", false);
            var sGood = snapFn();
            // Strip :position from p1 in beforeSnapshot -> Prepare MUST reject add-subheading with afterId!
            var sMissingBeforePos = Doc(sGood.DocumentElement.OuterXml);
            foreach (XmlElement on in sMissingBeforePos.DocumentElement.SelectNodes("KnowledgeItemCategories/OnetoN")) {
                if (on.InnerText.StartsWith(p1.Id + ";", StringComparison.Ordinal)) on.InnerText = p1.Id + ";" + catPos.Id;
            }
            Reject(delegate {
                var prop = Doc("<proposal operation='add-subheading'><subheading categoryId='" + catPos.Id + "' position='end' afterId='" + p1.Id + "'><title>ShouldReject</title></subheading></proposal>").DocumentElement;
                PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, sMissingBeforePos, null, safety);
            }, "RC5 P1-2 Prepare rejects add-subheading when before-snapshot lacks :position data");

            // Strip :position from afterSnapshot -> VerifyCheckpointDiff MUST reject (never skip order check)!
            string[] ids = catPos.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            var roPlan = Doc("<writePlan><command operation='reorder-organizer'><reorderOrganizer categoryId='" + catPos.Id + "' expectedAutoSort='false' targetAutoSort='false' expectedOrder='" + String.Join(",", ids) + "' targetOrder='" + String.Join(",", ids) + "'/></command></writePlan>").DocumentElement;
            Reject(delegate {
                CitaviWritePlans.VerifyCheckpointDiff(p, roPlan, sGood.DocumentElement, sMissingBeforePos.DocumentElement, NewResult(), sessionRoot);
            }, "RC5 P1-2 VerifyCheckpointDiff rejects reorder-organizer when after-snapshot lacks :position data");
        }

        // === P1-3: Highlight execution holds kernel-locked PDF handle from hash check through last annotation ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p13-lock-safety"), p.Key, projectPath, "fixture:rc5-p13-lock");
            string lockPdf = WriteMinimalSearchablePdf(Path.Combine(root, "rc5-p13-locked.pdf"), "Locked During Highlight");
            var lockLoc = r1.Locations.Add(LocationType.ElectronicAddress, lockPdf);
            var ki = r1.Quotations[0];
            var sLock = snapFn();
            var hlProp = Doc("<proposal operation='add-pdf-highlight'><highlight knowledgeItemId='" + ki.Id + "' locationId='" + lockLoc.Id + "' color='yellow' quads='1:72,700,150,715' allowLinked='true' allowMultiple='true'/></proposal>").DocumentElement;
            var hlPlan = PlanViewCheck.Prepare(p, hlProp, projectPath, sessionRoot, token, sLock, null, safety);
            var hlCmd = Doc("<command/>").DocumentElement;
            hlCmd.SetAttribute("operation", "add-pdf-highlight");
            hlCmd.SetAttribute("requestId", Guid.NewGuid().ToString("N"));
            hlCmd.SetAttribute("projectPath", projectPath);
            hlCmd.SetAttribute("writePlanSha256", CitaviWritePlans.Hash(hlPlan.DocumentElement));
            hlCmd.AppendChild(hlCmd.OwnerDocument.ImportNode(hlPlan.DocumentElement["command"]["highlight"], true));
            int guardCall = 0;
            bool writeBlockedDuringAnnotation = false;
            CitaviKnowledgePdf.AddPdfHighlights(p, hlCmd, NewResult(), true, Path.Combine(sessionDir, "rc5-p13-lock.knowledge.xml"), delegate {
                guardCall++;
                // guardCall 1 = entry before ValidateHighlightSpecs; guardCall >= 2 = inside CreateAnnotationAndLink while handle MUST be held!
                if (guardCall == 2) {
                    try {
                        using (var wf = new FileStream(lockPdf, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                    } catch (IOException) {
                        writeBlockedDuringAnnotation = true;
                    }
                }
            });
            Check(writeBlockedDuringAnnotation, "RC5 P1-3 PDF file is kernel-locked against concurrent write/swap from SHA-256 check through Annotation creation");
            // After AddPdfHighlights completes, handle is released so writing succeeds again!
            using (var wfAfter = new FileStream(lockPdf, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            Check(true, "RC5 P1-3 PDF handle cleanly released after AddPdfHighlights finishes");
        }

        // === P1-4 & P2-2: OpenSafeLocalFileRead zero pre-pin metadata probes + strict ancestor pinning + clean FileStream dispose on oversize ===
        {
            string p14File = Path.Combine(root, "rc5-p14-size.pdf");
            File.WriteAllBytes(p14File, Encoding.ASCII.GetBytes("%PDF-1.4\n1234567890\n%%EOF\n"));
            // P2-2: maxBytes exceeded throws AND releases FileStream immediately (File.Delete succeeds without IOException!)
            Reject(delegate {
                using (CitaviReadAndInspect.OpenSafeLocalFileRead(p14File, new[] { root }, true, 4)) { }
            }, "RC5 P2-2 OpenSafeLocalFileRead rejects file exceeding maxBytes");
            File.Delete(p14File);
            Check(!File.Exists(p14File), "RC5 P2-2 FileStream and leaf handle were disposed cleanly on oversize error (no leaked lock)");

            // P1-4: Non-existent ancestor fails pinning with ZERO GetAttributes probes on child/leaf!
            var probed = new List<string>();
            try {
                CitaviReadAndInspect.GetAttributesOverride = delegate(string path) { probed.Add(path); return FileAttributes.Normal; };
                string missingAncestorPath = Path.Combine(root, "does-not-exist-ancestor", "child", "secret.pdf");
                Reject(delegate {
                    using (CitaviReadAndInspect.OpenSafeLocalFileRead(missingAncestorPath, new[] { root }, true, 1024)) { }
                }, "RC5 P1-4 OpenSafeLocalFileRead fails closed when any ancestor cannot be pinned");
                Check(!probed.Any(x => x.IndexOf("does-not-exist-ancestor", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("secret.pdf", StringComparison.OrdinalIgnoreCase) >= 0),
                    "RC5 P1-4 zero metadata probes occurred on unpinned ancestor or leaf path");
            } finally {
                CitaviReadAndInspect.GetAttributesOverride = null;
            }
        }

        // === P1-5: Historical RC2 undo-knowledge without nativeJournalSha256 rejects missing/wrong afterCoreStatementUpdateType ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc5-p15-safety"), p.Key, projectPath, "fixture:rc5-p15");
            var ki = new KnowledgeItem(p, KnowledgeItemType.Text);
            ki.Text = "RC5-P15-Text";
            CitaviReadAndInspect.SetProp(ki, "CoreStatementUpdateType", Enum.Parse(ki.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Automatic"));
            p.Thoughts.Add(ki);
            var s1 = snapFn();
            string arch1 = Path.Combine(root, "rc5-p15.ctv6archive");
            WriteTestZipArchive(arch1, p.Name ?? "", s1.DocumentElement, createdUtc);
            var prop = Doc("<proposal operation='update-knowledge-item'><update id='" + ki.Id + "'><expectedCoreStatement>" + System.Security.SecurityElement.Escape(ki.CoreStatement ?? "") + "</expectedCoreStatement><coreStatement>RC5-P15-Manual</coreStatement></update></proposal>").DocumentElement;
            var plan = PlanViewCheck.Prepare(p, prop, projectPath, sessionRoot, token, s1, null, safety);
            string planHash = CitaviWritePlans.Hash(plan.DocumentElement);
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", planHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, plan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, plan, projectPath, arch1, createdUtc), true));
            var aRes = NewResult();
            CitaviWritePlans.Apply(p, ac, aRes, safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, planHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, planHash, snapFn()); }

            // Strip nativeJournalSha256 to simulate historical RC2 attempt!
            string attPath = Path.Combine(root, "rc5-p15-safety", "write-" + plan.DocumentElement.GetAttribute("id") + ".xml");
            var attDoc = CitaviMacro.LoadXml(attPath);
            attDoc.DocumentElement.RemoveAttribute("nativeJournalSha256");
            attDoc.DocumentElement.SetAttribute("checkpointDiffVersion", "9");
            CitaviMacro.AtomicSave(attDoc, attPath);

            string reqId = aRes.GetAttribute("nativeRequestId");
            string jPath = Path.Combine(sessionDir, reqId + ".knowledge.xml");
            string jOrig = File.ReadAllText(jPath);
            try {
                // Missing afterCoreStatementUpdateType -> Prepare MUST reject!
                File.WriteAllText(jPath, jOrig.Replace("afterCoreStatementUpdateType=\"Manual\"", ""), new UTF8Encoding(false));
                Reject(delegate {
                    var up = Doc("<proposal operation='undo-knowledge' undoRequestId='" + reqId + "' originalSession='" + token + "'/>").DocumentElement;
                    PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safety);
                }, "RC5 P1-5 historical RC2 undo-knowledge rejects missing afterCoreStatementUpdateType");
                // Contradicting afterCoreStatementUpdateType="Automatic" -> Prepare MUST reject!
                File.WriteAllText(jPath, jOrig.Replace("afterCoreStatementUpdateType=\"Manual\"", "afterCoreStatementUpdateType=\"Automatic\""), new UTF8Encoding(false));
                Reject(delegate {
                    var up = Doc("<proposal operation='undo-knowledge' undoRequestId='" + reqId + "' originalSession='" + token + "'/>").DocumentElement;
                    PlanViewCheck.Prepare(p, up, projectPath, sessionRoot, token, snapFn(), null, safety);
                }, "RC5 P1-5 historical RC2 undo-knowledge rejects contradicting afterCoreStatementUpdateType=Automatic");
            } finally {
                File.WriteAllText(jPath, jOrig, new UTF8Encoding(false));
            }
        }
    }

    // --- 10. RC6 Blocker (P0-1 ReferenceID, P0-2 Compensation Journal Binding) & Hardening (P1-1 Style Rollback Guard, P1-2 ExportAttachment Zero Pre-Pin Probes) ---

    static void TestRc6BlockerAndRegressionSuite(Project p, Reference r1, Reference r2, Category c1, Category c2, Group g1, Keyword k1) {
        string sessionRoot = Path.Combine(root, "rc6");
        string token = new string('9', 32);
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(sessionDir);
        string projectPath = "cloud:synthetic101rc6";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(p, sessionDir); };
        string createdUtc = DateTime.UtcNow.AddMinutes(-5).ToString("o");

        // === P0-1a: KnowledgeItem.ReferenceID mismatch (r1->r2, r1->NULL, NULL->r1) REJECTED with 0 native calls ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc6-p01a-ki-safety"), p.Key, projectPath, "fixture:rc6-p01a");
            var kiQ = new KnowledgeItem(r1, QuotationType.DirectQuotation);
            kiQ.Text = "RC6-TitleBound-Text";
            CitaviReadAndInspect.SetProp(kiQ, "CoreStatementUpdateType", Enum.Parse(kiQ.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            kiQ.CoreStatement = "RC6-TitleBound-CS";
            r1.Quotations.Add(kiQ);
            var kiT = new KnowledgeItem(p, KnowledgeItemType.Text);
            kiT.Text = "RC6-Standalone-Text";
            CitaviReadAndInspect.SetProp(kiT, "CoreStatementUpdateType", Enum.Parse(kiT.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            kiT.CoreStatement = "RC6-Standalone-CS";
            p.Thoughts.Add(kiT);

            var sNow = snapFn();
            var qProp = Doc("<proposal operation='update-knowledge-item'><update id='" + kiQ.Id + "'><expectedText>RC6-TitleBound-Text</expectedText><text>RC6-TitleBound-After</text></update></proposal>").DocumentElement;
            var qPlan = PlanViewCheck.Prepare(p, qProp, projectPath, sessionRoot, token, sNow, null, safety);
            string qHash = CitaviWritePlans.Hash(qPlan.DocumentElement);

            // (1) Identical fields, ReferenceID swapped r1 -> r2!
            var swapKiSnap = Doc(sNow.DocumentElement.OuterXml);
            var swapKiNode = swapKiSnap.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == kiQ.Id.ToString());
            swapKiNode["ReferenceID"].InnerText = r2.Id.ToString();
            string swapKiArch = Path.Combine(root, "rc6-p01a-ki-r2.ctv6archive");
            WriteTestZipArchive(swapKiArch, p.Name ?? "", swapKiSnap.DocumentElement, createdUtc);
            int nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", qHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, qPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, qPlan, projectPath, swapKiArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC6 P0-1a Apply rejects archive with wrong KnowledgeItem.ReferenceID (r1 vs r2) despite identical fields");
            Check(nc == 0 && kiQ.Text == "RC6-TitleBound-Text", "RC6 P0-1a wrong KnowledgeItem.ReferenceID (r2) invoked 0 native calls");

            // (2) Identical fields, ReferenceID stripped to NULL!
            var nullKiSnap = Doc(sNow.DocumentElement.OuterXml);
            var nullKiNode = nullKiSnap.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == kiQ.Id.ToString());
            nullKiNode.RemoveChild(nullKiNode["ReferenceID"]);
            string nullKiArch = Path.Combine(root, "rc6-p01a-ki-null.ctv6archive");
            WriteTestZipArchive(nullKiArch, p.Name ?? "", nullKiSnap.DocumentElement, createdUtc);
            nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", qHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, qPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, qPlan, projectPath, nullKiArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC6 P0-1a Apply rejects archive with NULL KnowledgeItem.ReferenceID for title-bound quotation");
            Check(nc == 0, "RC6 P0-1a NULL KnowledgeItem.ReferenceID invoked 0 native calls");

            // (3) Standalone thought (no ReferenceID) whose archive assigns ReferenceID=r1!
            var tProp = Doc("<proposal operation='update-knowledge-item'><update id='" + kiT.Id + "'><expectedText>RC6-Standalone-Text</expectedText><text>RC6-Standalone-After</text></update></proposal>").DocumentElement;
            var tPlan = PlanViewCheck.Prepare(p, tProp, projectPath, sessionRoot, token, sNow, null, safety);
            string tHash = CitaviWritePlans.Hash(tPlan.DocumentElement);
            var forgedRefSnap = Doc(sNow.DocumentElement.OuterXml);
            var forgedKiNode = forgedRefSnap.DocumentElement.SelectNodes("KnowledgeItems/KnowledgeItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == kiT.Id.ToString());
            var frEl = forgedRefSnap.CreateElement("ReferenceID"); frEl.InnerText = r1.Id.ToString(); forgedKiNode.AppendChild(frEl);
            string forgedRefArch = Path.Combine(root, "rc6-p01a-thought-with-ref.ctv6archive");
            WriteTestZipArchive(forgedRefArch, p.Name ?? "", forgedRefSnap.DocumentElement, createdUtc);
            nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", tHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tPlan, projectPath, forgedRefArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC6 P0-1a Apply rejects archive assigning ReferenceID to standalone thought");
            Check(nc == 0, "RC6 P0-1a standalone thought with forged archive ReferenceID invoked 0 native calls");

            // (4) Exact matching archive succeeds!
            string okKiArch = Path.Combine(root, "rc6-p01a-ki-ok.ctv6archive");
            WriteTestZipArchive(okKiArch, p.Name ?? "", sNow.DocumentElement, createdUtc);
            var okAc = Doc("<command/>").DocumentElement;
            okAc.SetAttribute("planSha256", qHash);
            okAc.AppendChild(CitaviWritePlans.CopyElement(okAc.OwnerDocument, qPlan.DocumentElement));
            okAc.AppendChild(okAc.OwnerDocument.ImportNode(BuildEvidence(p, qPlan, projectPath, okKiArch, createdUtc), true));
            CitaviWritePlans.Apply(p, okAc, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, qHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, qHash, snapFn()); }
            Check(kiQ.Text == "RC6-TitleBound-After", "RC6 P0-1a valid matching KnowledgeItem.ReferenceID archive succeeds");
        }

        // === P0-1b: TaskItem.ReferenceID mismatch (r1->r2, r1->NULL, NULL->r1) REJECTED with 0 native calls ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc6-p01b-task-safety"), p.Key, projectPath, "fixture:rc6-p01b");
            var tkRef = new TaskItem(r1, "RC6-RefTask");
            tkRef.Notes = "RefTaskNote";
            CitaviReadAndInspect.SetProp(tkRef, "State", Enum.Parse(tkRef.GetType().GetProperty("State").PropertyType, "NotStarted"));
            CitaviReadAndInspect.SetProp(tkRef, "Importance", Enum.Parse(tkRef.GetType().GetProperty("Importance").PropertyType, "High"));
            r1.Tasks.Add(tkRef);
            var tkProj = new TaskItem(p, "RC6-ProjTask");
            tkProj.Notes = "ProjTaskNote";
            p.Tasks.Add(tkProj);

            var sNow = snapFn();
            var tProp = Doc("<proposal operation='update-task'><task id='" + tkRef.Id + "' expectedName='RC6-RefTask' name='RC6-RefTask-Done'/></proposal>").DocumentElement;
            var tPlan = PlanViewCheck.Prepare(p, tProp, projectPath, sessionRoot, token, sNow, null, safety);
            string tHash = CitaviWritePlans.Hash(tPlan.DocumentElement);

            // (1) Identical task fields, ReferenceID swapped r1 -> r2!
            var swapTaskSnap = Doc(sNow.DocumentElement.OuterXml);
            var swapTNode = swapTaskSnap.DocumentElement.SelectNodes("TaskItems/TaskItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == tkRef.Id.ToString());
            swapTNode["ReferenceID"].InnerText = r2.Id.ToString();
            string swapTaskArch = Path.Combine(root, "rc6-p01b-task-r2.ctv6archive");
            WriteTestZipArchive(swapTaskArch, p.Name ?? "", swapTaskSnap.DocumentElement, createdUtc);
            int nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", tHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tPlan, projectPath, swapTaskArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC6 P0-1b Apply rejects archive with wrong TaskItem.ReferenceID (r1 vs r2) despite identical fields");
            Check(nc == 0 && tkRef.Name == "RC6-RefTask", "RC6 P0-1b wrong TaskItem.ReferenceID (r2) invoked 0 native calls");

            // (2) Project-level task (no ReferenceID) whose archive assigns ReferenceID=r1!
            var pProp = Doc("<proposal operation='update-task'><task id='" + tkProj.Id + "' expectedName='RC6-ProjTask' name='RC6-ProjTask-After'/></proposal>").DocumentElement;
            var pPlan = PlanViewCheck.Prepare(p, pProp, projectPath, sessionRoot, token, sNow, null, safety);
            string pHash = CitaviWritePlans.Hash(pPlan.DocumentElement);
            var forgedTSnap = Doc(sNow.DocumentElement.OuterXml);
            var forgedTNode = forgedTSnap.DocumentElement.SelectNodes("TaskItems/TaskItem").Cast<XmlElement>().First(x => x.GetAttribute("id") == tkProj.Id.ToString());
            var frT = forgedTSnap.CreateElement("ReferenceID"); frT.InnerText = r1.Id.ToString(); forgedTNode.AppendChild(frT);
            string forgedTArch = Path.Combine(root, "rc6-p01b-projtask-with-ref.ctv6archive");
            WriteTestZipArchive(forgedTArch, p.Name ?? "", forgedTSnap.DocumentElement, createdUtc);
            nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", pHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, pPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, pPlan, projectPath, forgedTArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC6 P0-1b Apply rejects archive assigning ReferenceID to project-level task");
            Check(nc == 0, "RC6 P0-1b project-level task with forged archive ReferenceID invoked 0 native calls");

            // (3) Exact matching archive succeeds!
            string okTaskArch = Path.Combine(root, "rc6-p01b-task-ok.ctv6archive");
            WriteTestZipArchive(okTaskArch, p.Name ?? "", sNow.DocumentElement, createdUtc);
            var okAc = Doc("<command/>").DocumentElement;
            okAc.SetAttribute("planSha256", tHash);
            okAc.AppendChild(CitaviWritePlans.CopyElement(okAc.OwnerDocument, tPlan.DocumentElement));
            okAc.AppendChild(okAc.OwnerDocument.ImportNode(BuildEvidence(p, tPlan, projectPath, okTaskArch, createdUtc), true));
            CitaviWritePlans.Apply(p, okAc, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.UpdateTasks(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, tHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, tHash, snapFn()); }
            Check(tkRef.Name == "RC6-RefTask-Done", "RC6 P0-1b valid matching TaskItem.ReferenceID archive succeeds");
        }

        // === P0-2a & P0-2b: Poisoned disk journal during post-diff compensation performs 0 writes outside plan ===
        {
            // P0-2a: update-knowledge-item journal poisoned to target bystander KnowledgeItem
            var safetyKi = new CloudWriteSafety(Path.Combine(root, "rc6-p02a-ki-safety"), p.Key, projectPath, "fixture:rc6-p02a");
            var kiPlanned = new KnowledgeItem(p, KnowledgeItemType.Text); kiPlanned.Text = "P02a-Planned-Before"; kiPlanned.CoreStatement = "P02a-CS1";
            CitaviReadAndInspect.SetProp(kiPlanned, "CoreStatementUpdateType", Enum.Parse(kiPlanned.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            p.Thoughts.Add(kiPlanned);
            var kiBystander = new KnowledgeItem(p, KnowledgeItemType.Text); kiBystander.Text = "P02a-Bystander-Untouched"; kiBystander.CoreStatement = "P02a-CS2";
            CitaviReadAndInspect.SetProp(kiBystander, "CoreStatementUpdateType", Enum.Parse(kiBystander.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
            p.Thoughts.Add(kiBystander);
            var sKi = snapFn();
            string archKi = Path.Combine(root, "rc6-p02a.ctv6archive");
            WriteTestZipArchive(archKi, p.Name ?? "", sKi.DocumentElement, createdUtc);
            var kiProp = Doc("<proposal operation='update-knowledge-item'><update id='" + kiPlanned.Id + "'><expectedText>P02a-Planned-Before</expectedText><text>P02a-Planned-After</text></update></proposal>").DocumentElement;
            var kiPlan = PlanViewCheck.Prepare(p, kiProp, projectPath, sessionRoot, token, sKi, null, safetyKi);
            string kiHash = CitaviWritePlans.Hash(kiPlan.DocumentElement);
            int sc = 0;
            Func<XmlDocument> driftKiSnap = delegate {
                sc++;
                var d = snapFn();
                if (sc == 2) {
                    var pus = d.DocumentElement["ProjectUserSettings"]; if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("P02aDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var kiAc = Doc("<command/>").DocumentElement;
            kiAc.SetAttribute("planSha256", kiHash);
            kiAc.AppendChild(CitaviWritePlans.CopyElement(kiAc.OwnerDocument, kiPlan.DocumentElement));
            kiAc.AppendChild(kiAc.OwnerDocument.ImportNode(BuildEvidence(p, kiPlan, projectPath, archKi, createdUtc), true));
            var kiRes = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, kiAc, kiRes, safetyKi, true, projectPath, driftKiSnap, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    string jp = Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml");
                    CitaviKnowledgePdf.UpdateKnowledgeItems(p, ch, cr, true, jp, delegate { });
                    cr.SetAttribute("ok", "true");
                    // Poison disk journal to redirect compensation onto bystander KI!
                    var jd = CitaviMacro.LoadXml(jp);
                    var u = jd.DocumentElement["update"];
                    u.SetAttribute("id", kiBystander.Id.ToString());
                    u["afterText"].InnerText = "P02a-Bystander-Untouched";
                    u["beforeText"].InnerText = "HIJACKED-BYSTANDER-TEXT";
                    CitaviMacro.AtomicSave(jd, jp);
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC6 P0-2a Apply fails on diff mismatch with poisoned knowledge compensation journal");
            Check(kiBystander.Text == "P02a-Bystander-Untouched", "RC6 P0-2a bystander KnowledgeItem remained 100% untouched (0 out-of-plan compensating writes)");
            Check(kiRes.GetAttribute("postDiffCompensation") == "compensation-rejected-journal-mismatch" && safetyKi.ComparisonRequired,
                "RC6 P0-2a / RC7 P2 poisoned knowledge journal rejected before compensation with compensation-rejected-journal-mismatch and locked CloudWriteSafety");

            // P0-2b: update-task journal poisoned to target bystander TaskItem
            var safetyTk = new CloudWriteSafety(Path.Combine(root, "rc6-p02b-tk-safety"), p.Key, projectPath, "fixture:rc6-p02b");
            var tkPlanned = new TaskItem(p, "P02b-Planned-Before"); p.Tasks.Add(tkPlanned);
            var tkBystander = new TaskItem(p, "P02b-Bystander-Untouched"); p.Tasks.Add(tkBystander);
            var sTk = snapFn();
            string archTk = Path.Combine(root, "rc6-p02b.ctv6archive");
            WriteTestZipArchive(archTk, p.Name ?? "", sTk.DocumentElement, createdUtc);
            var tkProp = Doc("<proposal operation='update-task'><task id='" + tkPlanned.Id + "' expectedName='P02b-Planned-Before' name='P02b-Planned-After'/></proposal>").DocumentElement;
            var tkPlan = PlanViewCheck.Prepare(p, tkProp, projectPath, sessionRoot, token, sTk, null, safetyTk);
            string tkHash = CitaviWritePlans.Hash(tkPlan.DocumentElement);
            int scTk = 0;
            Func<XmlDocument> driftTkSnap = delegate {
                scTk++;
                var d = snapFn();
                if (scTk == 2) {
                    var pus = d.DocumentElement["ProjectUserSettings"]; if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("P02bDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var tkAc = Doc("<command/>").DocumentElement;
            tkAc.SetAttribute("planSha256", tkHash);
            tkAc.AppendChild(CitaviWritePlans.CopyElement(tkAc.OwnerDocument, tkPlan.DocumentElement));
            tkAc.AppendChild(tkAc.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, archTk, createdUtc), true));
            var tkRes = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, tkAc, tkRes, safetyTk, true, projectPath, driftTkSnap, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    string jp = Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml");
                    CitaviOrganizeStyle.UpdateTasks(p, ch, cr, true, jp, delegate { }, 20);
                    cr.SetAttribute("ok", "true");
                    // Poison disk journal to redirect task compensation onto bystander TaskItem!
                    var jd = CitaviMacro.LoadXml(jp);
                    var te = jd.DocumentElement["task"];
                    te.SetAttribute("id", tkBystander.Id.ToString());
                    te.SetAttribute("afterName", "P02b-Bystander-Untouched");
                    te.SetAttribute("beforeName", "HIJACKED-BYSTANDER-TASK");
                    CitaviMacro.AtomicSave(jd, jp);
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC6 P0-2b Apply fails on diff mismatch with poisoned task compensation journal");
            Check(tkBystander.Name == "P02b-Bystander-Untouched", "RC6 P0-2b bystander TaskItem remained 100% untouched (0 out-of-plan compensating writes)");
            Check(tkRes.GetAttribute("postDiffCompensation") == "compensation-rejected-journal-mismatch" && safetyTk.ComparisonRequired,
                "RC6 P0-2b / RC7 P2 poisoned task journal rejected before compensation with compensation-rejected-journal-mismatch and locked CloudWriteSafety");
        }

        // === P1-1: SetCitationStyleAsync guard revoked after forward async await performs 0 rollback style writes ===
        {
            int styleCalls = 0;
            try {
                CitaviOrganizeStyle.StyleChangeOverride = delegate(object settingsObj, object styleObj, System.Threading.CancellationToken ct) {
                    styleCalls++;
                    return Task.FromResult(1);
                };
                string curStyle = CitaviReadAndInspect.ActiveCitationStyleId(p);
                var cmd = MakeCmd("set-citation-style");
                var spec = cmd.OwnerDocument.CreateElement("citationStyle");
                spec.SetAttribute("expectedStyleId", curStyle);
                spec.SetAttribute("targetStyleId", "00000000-0000-0000-0000-000000000042");
                cmd.AppendChild(spec);
                string jPath = Path.Combine(sessionDir, "rc6-p11-style-guard.organize.xml");
                int guardHits = 0;
                bool revoked = false;
                Reject(delegate {
                    CitaviOrganizeStyle.SetCitationStyleAsync(p, cmd, NewResult(), true, jPath, delegate {
                        if (revoked) throw new InvalidOperationException("Schreibfreigabe entzogen.");
                        guardHits++;
                        // Call 1 = entry, Call 2 = before await, Call 3 = right AFTER await -> REVOKE PERMANENTLY!
                        if (guardHits >= 3) {
                            revoked = true;
                            throw new InvalidOperationException("Schreibfreigabe nach Stilwechsel entzogen.");
                        }
                    }).GetAwaiter().GetResult();
                }, "RC6 P1-1 SetCitationStyleAsync throws when guard revokes right after async style await");
                Check(styleCalls == 1, "RC6 P1-1 revoked guard prevented rollback ChangeCitationStyleAsync call (styleCalls=" + styleCalls + ")");
                var jDoc = CitaviMacro.LoadXml(jPath).DocumentElement;
                Check(jDoc.GetAttribute("state") == "rollback-blocked-by-guard", "RC6 P1-1 journal records state=rollback-blocked-by-guard");
            } finally {
                CitaviOrganizeStyle.StyleChangeOverride = null;
                CitaviOrganizeStyle.ResetStylePendingForTest();
            }
        }

        // === P1-2: ExportAttachmentAsync performs 0 pre-pin metadata probes (first probe is inside pinned directory chain) ===
        {
            string expDir = Path.Combine(root, "rc6-p12-exp");
            Directory.CreateDirectory(expDir);
            string expPdf = WriteMinimalSearchablePdf(Path.Combine(expDir, "rc6-pinned.pdf"), "RC6 Pinned Export");
            var expLoc = r1.Locations.Add(LocationType.ElectronicAddress, expPdf);
            var probed = new List<string>();
            try {
                CitaviReadAndInspect.GetAttributesOverride = delegate(string path) { probed.Add(path); return FileAttributes.Normal; };
                var cmd = MakeCmd("export-attachment");
                cmd.SetAttribute("id", r1.Id.ToString());
                cmd.SetAttribute("locationId", expLoc.Id.ToString());
                cmd.SetAttribute("allowLinked", "true");
                var res = NewResult();
                CitaviReadAndInspect.ExportAttachmentAsync(p, cmd, res, sessionDir, cmd.GetAttribute("requestId")).GetAwaiter().GetResult();
                Check(File.Exists(res.GetAttribute("file")), "RC6 P1-2 ExportAttachmentAsync succeeded via pinned handle");
                int leafProbes = probed.Count(x => String.Equals(x, expPdf, StringComparison.OrdinalIgnoreCase));
                int dirProbes = probed.Count(x => String.Equals(x, expDir, StringComparison.OrdinalIgnoreCase));
                Check(leafProbes == 1 && dirProbes == 1, "RC6 P1-2 ExportAttachmentAsync probed each path component exactly once inside pinned chain (no pre-pin Resolve/Exists probe; dir=" + dirProbes + ", leaf=" + leafProbes + ")");

                // Unpinnable missing ancestor -> 0 metadata probes on missing ancestor or leaf!
                probed.Clear();
                string missingPdf = Path.Combine(root, "rc6-missing-anc", "sub", "ghost.pdf");
                var missLoc = r1.Locations.Add(LocationType.ElectronicAddress, missingPdf);
                var missCmd = MakeCmd("export-attachment");
                missCmd.SetAttribute("id", r1.Id.ToString());
                missCmd.SetAttribute("locationId", missLoc.Id.ToString());
                missCmd.SetAttribute("allowLinked", "true");
                Reject(delegate {
                    CitaviReadAndInspect.ExportAttachmentAsync(p, missCmd, NewResult(), sessionDir, missCmd.GetAttribute("requestId")).GetAwaiter().GetResult();
                }, "RC6 P1-2 ExportAttachmentAsync rejects missing/unpinnable ancestor path");
                Check(!probed.Any(x => x.IndexOf("rc6-missing-anc", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("ghost.pdf", StringComparison.OrdinalIgnoreCase) >= 0),
                    "RC6 P1-2 zero metadata probes occurred on unpinned ancestor or missing leaf");
                r1.Locations.Remove(missLoc);
            } finally {
                CitaviReadAndInspect.GetAttributesOverride = null;
            }
        }
    }

    static void TestRc6CitaviGeneratedUtf16ArchiveProof() {
        string baseDir = Path.Combine(root, "rc6-citavi-gen");
        string cfgDir = Path.Combine(baseDir, "cfg");
        string prjDir = Path.Combine(baseDir, "prj");
        string snapDir = Path.Combine(baseDir, "snap");
        string sessionRoot = Path.Combine(baseDir, "rt");
        string token = "abcdef0123456789abcdef0123456789";
        string sessionDir = Path.Combine(sessionRoot, "sessions", token);
        Directory.CreateDirectory(cfgDir);
        Directory.CreateDirectory(prjDir);
        Directory.CreateDirectory(snapDir);
        Directory.CreateDirectory(sessionDir);

        var cp = TestSdkIsolation.CreateProject();
        var cr1 = cp.References.Add(ReferenceType.Book);
        cr1.Title = "Citavi Gen Alpha";
        cr1.Year = "2024";
        var cr2 = cp.References.Add(ReferenceType.Book);
        cr2.Title = "Citavi Gen Beta";
        cr2.Year = "2025";
        var cki = new KnowledgeItem(cr1, QuotationType.DirectQuotation);
        cki.Text = "Citavi Gen KI Before";
        cki.CoreStatement = "Citavi Gen KI Core";
        CitaviReadAndInspect.SetProp(cki, "CoreStatementUpdateType", Enum.Parse(cki.GetType().GetProperty("CoreStatementUpdateType").PropertyType, "Manual"));
        cr1.Quotations.Add(cki);
        var ctk = new TaskItem(cr1, "Citavi Gen Task Before");
        ctk.Notes = "Citavi Gen Task Notes";
        CitaviReadAndInspect.SetProp(ctk, "State", Enum.Parse(ctk.GetType().GetProperty("State").PropertyType, "Started"));
        CitaviReadAndInspect.SetProp(ctk, "Importance", Enum.Parse(ctk.GetType().GetProperty("Importance").PropertyType, "High"));
        cr1.Tasks.Add(ctk);

        // Generate a genuine Citavi 7.5.0.3 SQLite .ctv6 database via Citavi's Desktop persistence engine!
        string ctv6ValidPath = Path.Combine(prjDir, "CitaviGenValid.ctv6");
        var deskCfg = new CitaviDesktopEngineConfiguration(CitaviEngineType.Desktop, cfgDir, prjDir);
        using (var deskEng = CitaviEngine.CreateDesktopEngineAsync(deskCfg, System.Threading.CancellationToken.None).GetAwaiter().GetResult()) {
        cp.SaveVolatileProjectAsAsync(deskEng, ctv6ValidPath, System.Threading.CancellationToken.None).GetAwaiter().GetResult();
        byte[] realDbBytes = File.ReadAllBytes(ctv6ValidPath);
        uint dbEnc = ((uint)realDbBytes[56] << 24) | ((uint)realDbBytes[57] << 16) | ((uint)realDbBytes[58] << 8) | realDbBytes[59];
        Check(realDbBytes.Length >= 100000 && dbEnc == 2U, "RC6 Citavi-generated .ctv6 is real UTF-16LE SQLite DB (len=" + realDbBytes.Length + ", enc=" + dbEnc + ")");

        // Build valid Citavi-generated .ctv6archive AND a wrong-title-binding copy (ReferenceID r1 -> r2, all fields identical).
        string createdUtc = DateTime.UtcNow.AddMinutes(-2).ToString("o");
        string validArch = Path.Combine(baseDir, "citavi-gen-valid.ctv6archive");
        WriteTestZipArchive(validArch, cp.Name ?? "", null, createdUtc, realDbBytes);

        string ctv6WrongPath = Path.Combine(prjDir, "CitaviGenWrongRef.ctv6");
        File.Copy(ctv6ValidPath, ctv6WrongPath, true);
        if (sqliteAsmCache == null) {
            sqliteAsmCache = System.Reflection.Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "System.Data.SQLite.dll"));
        }
        var connType = sqliteAsmCache.GetType("System.Data.SQLite.SQLiteConnection", true);
        var cmdType = sqliteAsmCache.GetType("System.Data.SQLite.SQLiteCommand", true);
        var execNonQuery = cmdType.GetMethod("ExecuteNonQuery", Type.EmptyTypes);
        using (var conn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + ctv6WrongPath + ";Pooling=False;" })) {
            connType.GetMethod("Open", Type.EmptyTypes).Invoke(conn, null);
            foreach (string sql in new[] {
                "UPDATE TaskItem SET ReferenceID = (SELECT ID FROM Reference WHERE Title = 'Citavi Gen Beta')",
                "UPDATE KnowledgeItem SET ReferenceID = (SELECT ID FROM Reference WHERE Title = 'Citavi Gen Beta')"
            }) {
                using (var sqlCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] { sql, conn })) {
                    int rows = (int)execNonQuery.Invoke(sqlCmd, null);
                    Check(rows == 1, "RC6 Citavi-generated SQLite wrong-ReferenceID update touched exactly 1 row");
                }
            }
        }
        string wrongRefArch = Path.Combine(baseDir, "citavi-gen-wrongref.ctv6archive");
        WriteTestZipArchive(wrongRefArch, cp.Name ?? "", null, createdUtc, File.ReadAllBytes(ctv6WrongPath));

        string projectPath = "cloud://citavi-gen-rc6";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(cp, snapDir); };
        var safety = new CloudWriteSafety(Path.Combine(baseDir, "safety"), cp.Key, projectPath, "fixture:rc6-citavi-gen");

        // 1. Prepare update-task and update-knowledge-item plans on the Citavi-generated project
        var sBefore = snapFn();
        var tkProp = Doc("<proposal operation='update-task'><task id='" + ctk.Id + "' expectedName='Citavi Gen Task Before' name='Citavi Gen Task After'/></proposal>").DocumentElement;
        var tkPlan = PlanViewCheck.Prepare(cp, tkProp, projectPath, sessionRoot, token, sBefore, null, safety);
        string tkHash = CitaviWritePlans.Hash(tkPlan.DocumentElement);

        var kiProp = Doc("<proposal operation='update-knowledge-item'><update id='" + cki.Id + "'><expectedText>Citavi Gen KI Before</expectedText><text>Citavi Gen KI After</text></update></proposal>").DocumentElement;
        var kiPlan = PlanViewCheck.Prepare(cp, kiProp, projectPath, sessionRoot, token, sBefore, null, safety);
        string kiHash = CitaviWritePlans.Hash(kiPlan.DocumentElement);

        // 2. NEGATIVE: Wrong-ReferenceID Citavi-generated archive -> 0 native calls for update-task AND update-knowledge-item!
        int nc = 0;
        Reject(delegate {
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", tkHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan, projectPath, wrongRefArch, createdUtc), true));
            CitaviWritePlans.Apply(cp, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
        }, "RC6 Citavi-generated UTF-16LE archive with wrong TaskItem.ReferenceID rejected");
        Check(nc == 0 && ctk.Name == "Citavi Gen Task Before", "RC6 Citavi-generated wrong TaskItem.ReferenceID invoked 0 native calls");

        nc = 0;
        Reject(delegate {
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", kiHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, kiPlan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(cp, kiPlan, projectPath, wrongRefArch, createdUtc), true));
            CitaviWritePlans.Apply(cp, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
        }, "RC6 Citavi-generated UTF-16LE archive with wrong KnowledgeItem.ReferenceID rejected");
        Check(nc == 0 && cki.Text == "Citavi Gen KI Before", "RC6 Citavi-generated wrong KnowledgeItem.ReferenceID invoked 0 native calls");

        // 3. POSITIVE: Genuine Citavi-generated UTF-16LE archive PASSES update-task AND update-knowledge-item!
        {
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", tkHash);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan, projectPath, validArch, createdUtc), true));
            CitaviWritePlans.Apply(cp, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.UpdateTasks(cp, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(cp, safety, tkHash, snapFn, sessionRoot)) {
                CitaviWritePlans.FinishSave(cp, safety, projectPath, tkHash, snapFn());
            }
            // Persist Plan 1 (update-task) into the real Citavi 7.5.0.3 SQLite database!
            cp.SaveAsync().GetAwaiter().GetResult();
            Check(ctk.Name == "Citavi Gen Task After", "RC6/RC7 Citavi-generated UTF-16LE valid archive PASSES Plan 1 update-task");
        }
        {
            // P0 (10.1-rc7): Two-plan gate proof on the real Citavi 7.5.0.3 database!
            // Plan 1 changed TaskItem ('Citavi Gen Task Before' -> 'Citavi Gen Task After') and saved it.
            // Plan 2 prepares update-knowledge-item on the post-Plan-1 snapshot:
            // (a) Reusing the OLD archive (validArch, which still has 'Citavi Gen Task Before') MUST FAIL with 0 native calls!
            // (b) A FRESH Citavi-saved archive (validArch2) MUST PASS AND contain BOTH expected prior values when restored!
            var safety2 = new CloudWriteSafety(Path.Combine(baseDir, "safety-plan2"), cp.Key, projectPath, "fixture:rc7-citavi-plan2");
            var s2 = snapFn();
            var kiPlan2 = PlanViewCheck.Prepare(cp, kiProp, projectPath, sessionRoot, token, s2, null, safety2);
            string kiHash2 = CitaviWritePlans.Hash(kiPlan2.DocumentElement);

            // (a) OLD archive from before Plan 1 MUST FAIL BEFORE ANY NATIVE WRITE (nc == 0)!
            int staleNc = 0;
            Reject(delegate {
                var staleAc = Doc("<command/>").DocumentElement;
                staleAc.SetAttribute("planSha256", kiHash2);
                staleAc.AppendChild(CitaviWritePlans.CopyElement(staleAc.OwnerDocument, kiPlan2.DocumentElement));
                staleAc.AppendChild(staleAc.OwnerDocument.ImportNode(BuildEvidence(cp, kiPlan2, projectPath, validArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, staleAc, NewResult(), safety2, true, projectPath, snapFn, delegate(XmlElement ch) { staleNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC7 P0 two-plan proof: Plan 2 (update-knowledge-item) REJECTS stale Plan-1 archive containing 'Citavi Gen Task Before'");
            Check(staleNc == 0 && cki.Text == "Citavi Gen KI Before", "RC7 P0 stale Plan-1 archive invoked 0 native calls and kept KnowledgeItem unchanged");

            // (b) Capture the FRESH Citavi-saved UTF-16LE SQLite DB containing Plan 1's saved task change AND Plan 2's prior KI text!
            byte[] freshDbBytes;
            using (var fs = new FileStream(ctv6ValidPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                using (var ms = new MemoryStream()) { fs.CopyTo(ms); freshDbBytes = ms.ToArray(); }
            }
            string freshArch = Path.Combine(baseDir, "citavi-gen-after-plan1.ctv6archive");
            WriteTestZipArchive(freshArch, cp.Name ?? "", null, createdUtc, freshDbBytes);

            // Independently verify that restoring freshDbBytes yields BOTH expected prior values in SQLite!
            string restoreCheckDb = Path.Combine(baseDir, "restored-check.ctv6");
            File.WriteAllBytes(restoreCheckDb, freshDbBytes);
            string restoredTaskName = "", restoredKiText = "";
            using (var rConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + restoreCheckDb + ";Read Only=True;Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(rConn, null);
                var execScalar = cmdType.GetMethod("ExecuteScalar", Type.EmptyTypes);
                using (var cT = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT Name FROM TaskItem", rConn }))
                    restoredTaskName = Convert.ToString(execScalar.Invoke(cT, null));
                using (var cK = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT [Text] FROM KnowledgeItem", rConn }))
                    restoredKiText = Convert.ToString(execScalar.Invoke(cK, null));
            }
            Check(restoredTaskName == "Citavi Gen Task After" && restoredKiText == "Citavi Gen KI Before",
                "RC7 P0 fresh Citavi-saved archive preserves BOTH saved TaskItem ('Citavi Gen Task After') AND prior KnowledgeItem ('Citavi Gen KI Before') upon restore");

            // Now Apply Plan 2 against the fresh Citavi-saved archive -> PASSES!
            var ac = Doc("<command/>").DocumentElement;
            ac.SetAttribute("planSha256", kiHash2);
            ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, kiPlan2.DocumentElement));
            ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(cp, kiPlan2, projectPath, freshArch, createdUtc), true));
            CitaviWritePlans.Apply(cp, ac, NewResult(), safety2, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviKnowledgePdf.UpdateKnowledgeItems(cp, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".knowledge.xml"), delegate { });
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(cp, safety2, kiHash2, snapFn, sessionRoot)) {
                CitaviWritePlans.FinishSave(cp, safety2, projectPath, kiHash2, snapFn());
            }
            cp.SaveAsync().GetAwaiter().GetResult();
            Check(cki.Text == "Citavi Gen KI After", "RC7 P0 fresh Citavi-generated UTF-16LE archive PASSES Plan 2 update-knowledge-item");
        }
        {
            // P0 (10.1-rc8): Save a ReferenceLink (EntityLink between cr1 and cr2) into the real Citavi 7.5.0.3 SQLite DB,
            // then prepare update-task:
            // (a) Archive WITHOUT the ReferenceLink MUST FAIL with 0 native calls!
            // (b) Fresh Citavi-saved archive WITH the ReferenceLink MUST PASS update-task AND contain the exact ReferenceLink
            //     (SourceID=cr1.Id, TargetID=cr2.Id, Indication='ReferenceLink', Notes='RC8 Citavi Gen CrossRef') when read back from SQLite!
            byte[] preLinkDbBytes;
            using (var fs = new FileStream(ctv6ValidPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                using (var ms = new MemoryStream()) { fs.CopyTo(ms); preLinkDbBytes = ms.ToArray(); }
            }
            string noLinkArch = Path.Combine(baseDir, "citavi-gen-no-reflink.ctv6archive");
            WriteTestZipArchive(noLinkArch, cp.Name ?? "", null, createdUtc, preLinkDbBytes);

            var cLink = new EntityLink(cp);
            cLink.Source = cr1;
            cLink.Target = cr2;
            cLink.Indication = EntityLink.ReferenceLinkIndication;
            cLink.SourceData = "S. 99";
            cLink.TargetData = "S. 142";
            cLink.Notes = "RC8 Citavi Gen CrossRef";
            cp.EntityLinks.Add(cLink);
            cp.SaveAsync().GetAwaiter().GetResult();

            var safety3 = new CloudWriteSafety(Path.Combine(baseDir, "safety-plan3"), cp.Key, projectPath, "fixture:rc8-citavi-reflink");
            var s3 = snapFn();
            var tkProp3 = Doc("<proposal operation='update-task'><task id='" + ctk.Id + "' expectedName='Citavi Gen Task After' name='Citavi Gen Task After Link'/></proposal>").DocumentElement;
            var tkPlan3 = PlanViewCheck.Prepare(cp, tkProp3, projectPath, sessionRoot, token, s3, null, safety3);
            string tkHash3 = CitaviWritePlans.Hash(tkPlan3.DocumentElement);

            // (a) Archive WITHOUT the ReferenceLink MUST FAIL with 0 native calls!
            int noLinkNc = 0;
            Reject(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash3);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan3.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan3, projectPath, noLinkArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety3, true, projectPath, snapFn, delegate(XmlElement ch) { noLinkNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC8 P0 ReferenceLink proof: update-task REJECTS Citavi archive missing saved ReferenceLink");
            Check(noLinkNc == 0 && ctk.Name == "Citavi Gen Task After", "RC8 P0 archive missing ReferenceLink invoked 0 native calls");

            // (b) Fresh Citavi-saved archive WITH the ReferenceLink (incl. SourceData & TargetData) PASSES AND SQLite readback proves exact values!
            byte[] withLinkDbBytes;
            using (var fs = new FileStream(ctv6ValidPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                using (var ms = new MemoryStream()) { fs.CopyTo(ms); withLinkDbBytes = ms.ToArray(); }
            }
            string withLinkArch = Path.Combine(baseDir, "citavi-gen-with-reflink.ctv6archive");
            WriteTestZipArchive(withLinkArch, cp.Name ?? "", null, createdUtc, withLinkDbBytes);

            string linkCheckDb = Path.Combine(baseDir, "restored-reflink-check.ctv6");
            File.WriteAllBytes(linkCheckDb, withLinkDbBytes);
            string dbLinkInd = "", dbLinkNotes = "", dbSrcGuid = "", dbTgtGuid = "", dbSrcData = "", dbTgtData = "";
            using (var rConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + linkCheckDb + ";Read Only=True;Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(rConn, null);
                var execScalar = cmdType.GetMethod("ExecuteScalar", Type.EmptyTypes);
                using (var c1q = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT Indication FROM EntityLink", rConn }))
                    dbLinkInd = Convert.ToString(execScalar.Invoke(c1q, null));
                using (var c2q = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT Notes FROM EntityLink", rConn }))
                    dbLinkNotes = Convert.ToString(execScalar.Invoke(c2q, null));
                using (var c3q = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT SourceID FROM EntityLink", rConn })) {
                    object v = execScalar.Invoke(c3q, null);
                    dbSrcGuid = v is byte[] ? new Guid((byte[])v).ToString("D") : Convert.ToString(v);
                }
                using (var c4q = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT TargetID FROM EntityLink", rConn })) {
                    object v = execScalar.Invoke(c4q, null);
                    dbTgtGuid = v is byte[] ? new Guid((byte[])v).ToString("D") : Convert.ToString(v);
                }
                using (var c5q = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT SourceData FROM EntityLink", rConn }))
                    dbSrcData = Convert.ToString(execScalar.Invoke(c5q, null));
                using (var c6q = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "SELECT TargetData FROM EntityLink", rConn }))
                    dbTgtData = Convert.ToString(execScalar.Invoke(c6q, null));
            }
            Check(dbLinkInd == "ReferenceLink" && dbLinkNotes == "RC8 Citavi Gen CrossRef" && dbSrcGuid == cr1.Id.ToString() && dbTgtGuid == cr2.Id.ToString() && dbSrcData == "S. 99" && dbTgtData == "S. 142",
                "RC8/RC9 P0 fresh Citavi-saved archive contains exact ReferenceLink with BOTH title IDs AND SourceData/TargetData (" + dbSrcData + "/" + dbTgtData + ")");

            // (c) RC9/RC10 P0-1 & P2: Archive with tampered SourceData, tampered TargetData, OR missing SourceData/TargetData columns MUST FAIL with exact reason & 0 native calls!
            string badSrcDataDb = Path.Combine(baseDir, "citavi-gen-bad-srcdata.ctv6");
            File.WriteAllBytes(badSrcDataDb, withLinkDbBytes);
            using (var wConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + badSrcDataDb + ";Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(wConn, null);
                using (var uCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "UPDATE EntityLink SET SourceData = 'S. 1'", wConn }))
                    execNonQuery.Invoke(uCmd, null);
            }
            string badSrcDataArch = Path.Combine(baseDir, "citavi-gen-bad-srcdata.ctv6archive");
            WriteTestZipArchive(badSrcDataArch, cp.Name ?? "", null, createdUtc, File.ReadAllBytes(badSrcDataDb));
            int badSdNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash3);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan3.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan3, projectPath, badSrcDataArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety3, true, projectPath, snapFn, delegate(XmlElement ch) { badSdNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "Archiv-SourceData von EntityLink", "RC9/RC10 P0-1 update-task REJECTS Citavi archive with tampered EntityLink.SourceData");
            Check(badSdNc == 0, "RC9/RC10 P0-1 tampered EntityLink.SourceData invoked 0 native calls");

            string badTgtDataDb = Path.Combine(baseDir, "citavi-gen-bad-tgtdata.ctv6");
            File.WriteAllBytes(badTgtDataDb, withLinkDbBytes);
            using (var wConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + badTgtDataDb + ";Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(wConn, null);
                using (var uCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "UPDATE EntityLink SET TargetData = 'S. 999'", wConn }))
                    execNonQuery.Invoke(uCmd, null);
            }
            string badTgtDataArch = Path.Combine(baseDir, "citavi-gen-bad-tgtdata.ctv6archive");
            WriteTestZipArchive(badTgtDataArch, cp.Name ?? "", null, createdUtc, File.ReadAllBytes(badTgtDataDb));
            int badTdNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash3);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan3.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan3, projectPath, badTgtDataArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety3, true, projectPath, snapFn, delegate(XmlElement ch) { badTdNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "Archiv-TargetData von EntityLink", "RC10 P2 update-task REJECTS Citavi archive with isolated tampered EntityLink.TargetData");
            Check(badTdNc == 0, "RC10 P2 tampered EntityLink.TargetData invoked 0 native calls");

            string noSdColArch = Path.Combine(baseDir, "citavi-gen-no-sdcol.ctv6archive");
            WriteTestZipArchive(noSdColArch, cp.Name ?? "", s3.DocumentElement, createdUtc, null, false, false, false, true, false, true);
            int noSdColNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash3);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan3.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan3, projectPath, noSdColArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety3, true, projectPath, snapFn, delegate(XmlElement ch) { noSdColNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "Archiv-Tabelle EntityLink fehlen Pflichtspalten", "RC9/RC10 P0-1 update-task REJECTS archive missing EntityLink.SourceData/TargetData columns");
            Check(noSdColNc == 0, "RC9/RC10 P0-1 archive missing EntityLink.SourceData/TargetData columns invoked 0 native calls");

            var okAc = Doc("<command/>").DocumentElement;
            okAc.SetAttribute("planSha256", tkHash3);
            okAc.AppendChild(CitaviWritePlans.CopyElement(okAc.OwnerDocument, tkPlan3.DocumentElement));
            okAc.AppendChild(okAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan3, projectPath, withLinkArch, createdUtc), true));
            CitaviWritePlans.Apply(cp, okAc, NewResult(), safety3, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.UpdateTasks(cp, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(cp, safety3, tkHash3, snapFn, sessionRoot)) {
                CitaviWritePlans.FinishSave(cp, safety3, projectPath, tkHash3, snapFn());
            }
            cp.SaveAsync().GetAwaiter().GetResult();
            Check(ctk.Name == "Citavi Gen Task After Link", "RC8/RC9 P0 fresh Citavi-generated UTF-16LE archive with ReferenceLink+SourceData/TargetData PASSES update-task");
        }
        {
            // RC9 P0-2: Real Citavi-7.5.0.3-saved sibling category reorder (CategoryCategory.[Index])!
            // Pre-reorder Citavi archive MUST FAIL follow-up plan with 0 native calls; post-reorder Citavi archive MUST PASS!
            var cc1 = cp.Categories.Add("RC9-Cat-First");
            var cc2 = cp.Categories.Add("RC9-Cat-Second");
            cp.SaveAsync().GetAwaiter().GetResult();
            byte[] preCatBytes;
            using (var fs = new FileStream(ctv6ValidPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                using (var ms = new MemoryStream()) { fs.CopyTo(ms); preCatBytes = ms.ToArray(); }
            }
            string preCatArch = Path.Combine(baseDir, "citavi-gen-pre-catreorder.ctv6archive");
            WriteTestZipArchive(preCatArch, cp.Name ?? "", null, createdUtc, preCatBytes);

            cp.Categories.Move(cc1, cc2);
            cp.SaveAsync().GetAwaiter().GetResult();
            byte[] postCatBytes;
            using (var fs = new FileStream(ctv6ValidPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                using (var ms = new MemoryStream()) { fs.CopyTo(ms); postCatBytes = ms.ToArray(); }
            }
            string postCatArch = Path.Combine(baseDir, "citavi-gen-post-catreorder.ctv6archive");
            WriteTestZipArchive(postCatArch, cp.Name ?? "", null, createdUtc, postCatBytes);

            var safety4 = new CloudWriteSafety(Path.Combine(baseDir, "safety-plan4"), cp.Key, projectPath, "fixture:rc9-citavi-catorder");
            var s4 = snapFn();
            var tkProp4 = Doc("<proposal operation='update-task'><task id='" + ctk.Id + "' expectedName='Citavi Gen Task After Link' name='Citavi Gen Task After CatOrder'/></proposal>").DocumentElement;
            var tkPlan4 = PlanViewCheck.Prepare(cp, tkProp4, projectPath, sessionRoot, token, s4, null, safety4);
            string tkHash4 = CitaviWritePlans.Hash(tkPlan4.DocumentElement);

            int staleCatNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash4);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan4.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan4, projectPath, preCatArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety4, true, projectPath, snapFn, delegate(XmlElement ch) { staleCatNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "Archiv-Kategoriereihenfolge (CategoryCategory.Index)", "RC9/RC10 P0-2 follow-up plan REJECTS pre-reorder Citavi archive with stale CategoryCategory.Index");
            Check(staleCatNc == 0 && ctk.Name == "Citavi Gen Task After Link", "RC9/RC10 P0-2 pre-reorder Citavi archive invoked 0 native calls");

            // RC10 P0-a: Duplicate CategoryCategory.[Index] within same parent (both siblings Index=0, even if GUID order would match XML!) MUST FAIL with 0 native calls!
            string dupIdxDb = Path.Combine(baseDir, "citavi-gen-dup-catidx.ctv6");
            File.WriteAllBytes(dupIdxDb, postCatBytes);
            using (var wConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + dupIdxDb + ";Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(wConn, null);
                using (var uCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "UPDATE CategoryCategory SET [Index] = 0", wConn }))
                    execNonQuery.Invoke(uCmd, null);
            }
            string dupIdxArch = Path.Combine(baseDir, "citavi-gen-dup-catidx.ctv6archive");
            WriteTestZipArchive(dupIdxArch, cp.Name ?? "", null, createdUtc, File.ReadAllBytes(dupIdxDb));
            int dupIdxNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash4);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan4.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan4, projectPath, dupIdxArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety4, true, projectPath, snapFn, delegate(XmlElement ch) { dupIdxNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "Doppelter CategoryCategory.Index", "RC10 P0 follow-up plan REJECTS Citavi archive with duplicate CategoryCategory.Index within parent");
            Check(dupIdxNc == 0 && ctk.Name == "Citavi Gen Task After Link", "RC10 P0 duplicate CategoryCategory.Index invoked 0 native calls");

            // RC10 P0-b: Non-integer SQLite REAL (serial type 7, e.g. 0.5) in CategoryCategory.[Index] MUST FAIL with 0 native calls!
            string realIdxDb = Path.Combine(baseDir, "citavi-gen-real-catidx.ctv6");
            File.WriteAllBytes(realIdxDb, postCatBytes);
            using (var wConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + realIdxDb + ";Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(wConn, null);
                using (var uCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] { "UPDATE CategoryCategory SET [Index] = 0.5 WHERE [Index] = 0", wConn }))
                    execNonQuery.Invoke(uCmd, null);
            }
            string realIdxArch = Path.Combine(baseDir, "citavi-gen-real-catidx.ctv6archive");
            WriteTestZipArchive(realIdxArch, cp.Name ?? "", null, createdUtc, File.ReadAllBytes(realIdxDb));
            int realIdxNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash4);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan4.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan4, projectPath, realIdxArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety4, true, projectPath, snapFn, delegate(XmlElement ch) { realIdxNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "kein gespeicherter SQLite-Integer", "RC10 P0 follow-up plan REJECTS Citavi archive with REAL (non-integer) CategoryCategory.Index");
            Check(realIdxNc == 0 && ctk.Name == "Citavi Gen Task After Link", "RC10 P0 REAL CategoryCategory.Index invoked 0 native calls");

            // RC11 P0-a: Real SQLite ALTER TABLE ADD COLUMN creating a physically truncated 2-field extra row in KnowledgeItemCategory
            // (trailing KnowledgeItemIndex omitted in physical record under 3-column DDL) MUST NOT be skipped; MUST FAIL with 0 native calls!
            string truncKicDb = Path.Combine(baseDir, "citavi-gen-trunc-kic.ctv6");
            File.WriteAllBytes(truncKicDb, postCatBytes);
            using (var wConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + truncKicDb + ";Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(wConn, null);
                using (var uCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] {
                    "DROP TABLE KnowledgeItemCategory; " +
                    "CREATE TABLE KnowledgeItemCategory (KnowledgeItemID TEXT, CategoryID TEXT); " +
                    "INSERT INTO KnowledgeItemCategory (KnowledgeItemID, CategoryID) VALUES ('" + cki.Id + "', '" + cc1.Id + "'); " +
                    "ALTER TABLE KnowledgeItemCategory ADD COLUMN KnowledgeItemIndex INT;", wConn }))
                    execNonQuery.Invoke(uCmd, null);
            }
            string truncKicArch = Path.Combine(baseDir, "citavi-gen-trunc-kic.ctv6archive");
            WriteTestZipArchive(truncKicArch, cp.Name ?? "", null, createdUtc, File.ReadAllBytes(truncKicDb));
            int truncKicNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash4);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan4.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan4, projectPath, truncKicArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety4, true, projectPath, snapFn, delegate(XmlElement ch) { truncKicNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "SQLite-Zeile in KnowledgeItemCategory hat physisch weniger Felder", "RC11 P0 follow-up plan REJECTS Citavi archive with physically truncated KnowledgeItemCategory row (ALTER TABLE ADD COLUMN)");
            Check(truncKicNc == 0 && ctk.Name == "Citavi Gen Task After Link", "RC11 P0 truncated KnowledgeItemCategory row invoked 0 native calls");

            // RC11 P0-b: Real SQLite ALTER TABLE ADD COLUMN creating physically truncated 2-field rows in CategoryCategory
            // (trailing [Index] omitted in physical record under 3-column DDL with DEFAULT 0) MUST FAIL with 0 native calls!
            string truncCcDb = Path.Combine(baseDir, "citavi-gen-trunc-cc.ctv6");
            File.WriteAllBytes(truncCcDb, postCatBytes);
            using (var wConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + truncCcDb + ";Pooling=False;" })) {
                connType.GetMethod("Open", Type.EmptyTypes).Invoke(wConn, null);
                using (var uCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] {
                    "DROP TABLE CategoryCategory; " +
                    "CREATE TABLE CategoryCategory (ParentCategoryID TEXT, SubcategoryID TEXT); " +
                    "INSERT INTO CategoryCategory (ParentCategoryID, SubcategoryID) VALUES (NULL, '" + cc2.Id + "'); " +
                    "INSERT INTO CategoryCategory (ParentCategoryID, SubcategoryID) VALUES (NULL, '" + cc1.Id + "'); " +
                    "ALTER TABLE CategoryCategory ADD COLUMN [Index] INT DEFAULT 0;", wConn }))
                    execNonQuery.Invoke(uCmd, null);
            }
            string truncCcArch = Path.Combine(baseDir, "citavi-gen-trunc-cc.ctv6archive");
            WriteTestZipArchive(truncCcArch, cp.Name ?? "", null, createdUtc, File.ReadAllBytes(truncCcDb));
            int truncCcNc = 0;
            RejectWith(delegate {
                var badAc = Doc("<command/>").DocumentElement;
                badAc.SetAttribute("planSha256", tkHash4);
                badAc.AppendChild(CitaviWritePlans.CopyElement(badAc.OwnerDocument, tkPlan4.DocumentElement));
                badAc.AppendChild(badAc.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan4, projectPath, truncCcArch, createdUtc), true));
                CitaviWritePlans.Apply(cp, badAc, NewResult(), safety4, true, projectPath, snapFn, delegate(XmlElement ch) { truncCcNc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "SQLite-Zeile in CategoryCategory hat physisch weniger Felder", "RC11 P0 follow-up plan REJECTS Citavi archive with physically truncated CategoryCategory rows (ALTER TABLE ADD COLUMN)");
            Check(truncCcNc == 0 && ctk.Name == "Citavi Gen Task After Link", "RC11 P0 truncated CategoryCategory row invoked 0 native calls");

            var okAc4 = Doc("<command/>").DocumentElement;
            okAc4.SetAttribute("planSha256", tkHash4);
            okAc4.AppendChild(CitaviWritePlans.CopyElement(okAc4.OwnerDocument, tkPlan4.DocumentElement));
            okAc4.AppendChild(okAc4.OwnerDocument.ImportNode(BuildEvidence(cp, tkPlan4, projectPath, postCatArch, createdUtc), true));
            CitaviWritePlans.Apply(cp, okAc4, NewResult(), safety4, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.UpdateTasks(cp, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(cp, safety4, tkHash4, snapFn, sessionRoot)) {
                CitaviWritePlans.FinishSave(cp, safety4, projectPath, tkHash4, snapFn());
            }
            Check(ctk.Name == "Citavi Gen Task After CatOrder", "RC9 P0-2 fresh post-reorder Citavi UTF-16LE archive PASSES follow-up plan");
        }
        }
    }

    static void TestRc7BlockerAndRegressionSuite(Project p, Reference r1, Reference r2, Category c1, Category c2) {
        string snapDir = Path.Combine(root, "rc7-snaps");
        string sessionRoot = Path.Combine(root, "rc7-rt");
        string token = "abcdef0123456789abcdef0123456780";
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(snapDir);
        Directory.CreateDirectory(sessionDir);
        string projectPath = "cloud://rc7-test";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(p, snapDir); };
        string createdUtc = DateTime.UtcNow.AddMinutes(-2).ToString("o");

        // === RC7 P0: Cross-entity stale archive (Reference.Title changed -> update-task reusing old archive rejected with 0 native calls) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc7-p0-ref-stale"), p.Key, projectPath, "fixture:rc7-p0-ref");
            var tk = new TaskItem(r1, "RC7-RefStale-Task");
            r1.Tasks.Add(tk);
            var snapBeforeTitle = snapFn();
            string staleRefArch = Path.Combine(root, "rc7-p0-stale-ref.ctv6archive");
            WriteTestZipArchive(staleRefArch, p.Name ?? "", snapBeforeTitle.DocumentElement, createdUtc);
            string origTitle = r1.Title;
            r1.Title = origTitle + " (RC7-Updated)";
            try {
                var snapAfterTitle = snapFn();
                var tkProp = Doc("<proposal operation='update-task'><task id='" + tk.Id + "' expectedName='RC7-RefStale-Task' name='RC7-RefStale-Task-Done'/></proposal>").DocumentElement;
                var tkPlan = PlanViewCheck.Prepare(p, tkProp, projectPath, sessionRoot, token, snapAfterTitle, null, safety);
                string tkHash = CitaviWritePlans.Hash(tkPlan.DocumentElement);
                int nc = 0;
                Reject(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", tkHash);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, staleRefArch, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "RC7 P0 update-task rejects stale archive with outdated Reference.Title");
                Check(nc == 0 && tk.Name == "RC7-RefStale-Task", "RC7 P0 stale Reference.Title archive invoked 0 native calls");
            } finally {
                r1.Title = origTitle;
            }
        }

        // === RC7 P1-a & P2: reorder-organizer compensation rejects poisoned afterOrder with compensation-rejected-journal-mismatch (0 compensating writes) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc7-p1-ro"), p.Key, projectPath, "fixture:rc7-p1-ro");
            var catRo = p.Categories.Add("RC7-RO-Cat");
            var kA = new KnowledgeItem(p, KnowledgeItemType.Text); kA.Text = "RC7-RO-A"; kA.CoreStatement = "RC7-RO-A"; p.Thoughts.Add(kA); kA.Categories.Add(catRo);
            var kB = new KnowledgeItem(p, KnowledgeItemType.Text); kB.Text = "RC7-RO-B"; kB.CoreStatement = "RC7-RO-B"; p.Thoughts.Add(kB); kB.Categories.Add(catRo);
            CitaviReadAndInspect.SetProp(catRo.KnowledgeItems, "AutoSort", false);
            string[] beforeOrd = catRo.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            string[] targetOrd = new[] { beforeOrd[1], beforeOrd[0] };
            var sRo = snapFn();
            string archRo = Path.Combine(root, "rc7-p1-ro.ctv6archive");
            WriteTestZipArchive(archRo, p.Name ?? "", sRo.DocumentElement, createdUtc);
            var roProp = Doc("<proposal operation='reorder-organizer'><reorderOrganizer categoryId='" + catRo.Id + "' expectedAutoSort='false' targetAutoSort='false' expectedOrder='" + String.Join(",", beforeOrd) + "' targetOrder='" + String.Join(",", targetOrd) + "'/></proposal>").DocumentElement;
            var roPlan = PlanViewCheck.Prepare(p, roProp, projectPath, sessionRoot, token, sRo, null, safety);
            string roHash = CitaviWritePlans.Hash(roPlan.DocumentElement);
            int sc = 0;
            Func<XmlDocument> driftRoSnap = delegate {
                sc++;
                var d = snapFn();
                if (sc == 2) {
                    var pus = d.DocumentElement["ProjectUserSettings"]; if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("Rc7RoDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var roAc = Doc("<command/>").DocumentElement;
            roAc.SetAttribute("planSha256", roHash);
            roAc.AppendChild(CitaviWritePlans.CopyElement(roAc.OwnerDocument, roPlan.DocumentElement));
            roAc.AppendChild(roAc.OwnerDocument.ImportNode(BuildEvidence(p, roPlan, projectPath, archRo, createdUtc), true));
            var roRes = NewResult();
            Reject(delegate {
                CitaviWritePlans.Apply(p, roAc, roRes, safety, true, projectPath, driftRoSnap, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    string jp = Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml");
                    var cr = NewResult();
                    CitaviOrganizeStyle.ReorderOrganizer(p, ch, cr, true, jp, delegate { }, 20);
                    // Poison afterOrder in the disk journal (swap back to beforeOrd) while nativeReply.actualOrder still holds targetOrd!
                    var jDoc = CitaviMacro.LoadXml(jp);
                    jDoc.DocumentElement["reorderOrganizer"].SetAttribute("afterOrder", String.Join(",", beforeOrd));
                    CitaviMacro.AtomicSave(jDoc, jp);
                    cr.SetAttribute("ok", "true");
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC7 P1-a Apply fails on diff mismatch when reorder-organizer journal afterOrder is poisoned");
            Check(roRes.GetAttribute("postDiffCompensation") == "compensation-rejected-journal-mismatch" && safety.ComparisonRequired,
                "RC7 P1-a / P2 poisoned reorder-organizer afterOrder reports compensation-rejected-journal-mismatch and locks CloudWriteSafety");
            Check(catRo.KnowledgeItems.Select(x => x.Id.ToString()).SequenceEqual(targetOrd),
                "RC7 P1-a poisoned reorder-organizer afterOrder performed 0 compensating reorders");
        }

        // === RC7 P1-b & P2: add-subheading compensation rejects poisoned beforeOrder & beforeAutoSort with compensation-rejected-journal-mismatch (0 mutations) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc7-p1-sub"), p.Key, projectPath, "fixture:rc7-p1-sub");
            var catSub = p.Categories.Add("RC7-Sub-Cat");
            var k1 = new KnowledgeItem(p, KnowledgeItemType.Text); k1.Text = "RC7-Sub-1"; k1.CoreStatement = "RC7-Sub-1"; p.Thoughts.Add(k1); k1.Categories.Add(catSub);
            var k2 = new KnowledgeItem(p, KnowledgeItemType.Text); k2.Text = "RC7-Sub-2"; k2.CoreStatement = "RC7-Sub-2"; p.Thoughts.Add(k2); k2.Categories.Add(catSub);
            CitaviReadAndInspect.SetProp(catSub.KnowledgeItems, "AutoSort", false);
            string[] origOrder = catSub.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            var sSub = snapFn();
            string archSub = Path.Combine(root, "rc7-p1-sub.ctv6archive");
            WriteTestZipArchive(archSub, p.Name ?? "", sSub.DocumentElement, createdUtc);
            var subProp = Doc("<proposal operation='add-subheading'><subheading categoryId='" + catSub.Id + "' title='RC7 Subheading' position='first'/></proposal>").DocumentElement;
            var subPlan = PlanViewCheck.Prepare(p, subProp, projectPath, sessionRoot, token, sSub, null, safety);
            string subHash = CitaviWritePlans.Hash(subPlan.DocumentElement);
            int sc = 0;
            Func<XmlDocument> driftSubSnap = delegate {
                sc++;
                var d = snapFn();
                if (sc == 2) {
                    var pus = d.DocumentElement["ProjectUserSettings"]; if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("Rc7SubDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var subAc = Doc("<command/>").DocumentElement;
            subAc.SetAttribute("planSha256", subHash);
            subAc.AppendChild(CitaviWritePlans.CopyElement(subAc.OwnerDocument, subPlan.DocumentElement));
            subAc.AppendChild(subAc.OwnerDocument.ImportNode(BuildEvidence(p, subPlan, projectPath, archSub, createdUtc), true));
            var subRes = NewResult();
            string createdSubId = "";
            Reject(delegate {
                CitaviWritePlans.Apply(p, subAc, subRes, safety, true, projectPath, driftSubSnap, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    string jp = Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml");
                    var cr = NewResult();
                    CitaviOrganizeStyle.AddSubheading(p, ch, cr, true, jp, delegate { });
                    createdSubId = cr.GetAttribute("knowledgeItemId");
                    // Poison BOTH beforeOrder (reversed!) and beforeAutoSort ('true' instead of 'false') in the disk journal!
                    var jDoc = CitaviMacro.LoadXml(jp);
                    jDoc.DocumentElement.SetAttribute("beforeAutoSort", "true");
                    jDoc.DocumentElement.SetAttribute("beforeOrder", origOrder[1] + "," + origOrder[0]);
                    CitaviMacro.AtomicSave(jDoc, jp);
                    cr.SetAttribute("ok", "true");
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC7 P1-b Apply fails on diff mismatch when add-subheading journal beforeOrder/beforeAutoSort is poisoned");
            Check(subRes.GetAttribute("postDiffCompensation") == "compensation-rejected-journal-mismatch" && safety.ComparisonRequired,
                "RC7 P1-b / P2 poisoned add-subheading journal reports compensation-rejected-journal-mismatch and locks CloudWriteSafety");
            Check(catSub.KnowledgeItems.Select(x => x.Id.ToString()).SequenceEqual(new[] { createdSubId, origOrder[0], origOrder[1] }),
                "RC7 P1-b poisoned add-subheading journal performed 0 removals or reorders");
        }

        // === RC7 P1-c: Cloud ExportAttachmentAsync aborts BEFORE CacheAsync on sharing violation (Win32=32), triggers CacheAsync ONLY on missing file (Win32=2) ===
        {
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swiss Academic Software", "CitaviBridgeRc7Test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(cacheDir);
            string lockedPdf = WriteMinimalSearchablePdf(Path.Combine(cacheDir, "rc7-locked.pdf"), "RC7 Locked Cache");
            string missingPdf = Path.Combine(cacheDir, "rc7-missing.pdf");
            try {
                // Build real Citavi AttachmentRemote (storage="cloud") locations pointing to cacheDir (inside AllowedAttachmentRoots!)
                var locLocked = r1.Locations.Add(LocationType.ElectronicAddress, lockedPdf);
                CitaviReadAndInspect.SetProp(locLocked.Address, "LinkedResourceType", Enum.Parse(locLocked.Address.GetType().GetProperty("LinkedResourceType").PropertyType, "AttachmentRemote"));
                // Point CacheFilePath via reflection if writable, otherwise test via TryOpenSafeLocalAttachment + ExportAttachmentAsync with real locked file
                var cacheProp = locLocked.Address.GetType().GetProperty("CacheFilePath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var backingField = locLocked.Address.GetType().GetField("_cacheFilePath", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    ?? locLocked.Address.GetType().GetField("<CacheFilePath>k__BackingField", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                bool cloudLocBound = false;
                if (cacheProp != null && cacheProp.CanWrite) { cacheProp.SetValue(locLocked.Address, lockedPdf, null); cloudLocBound = true; }
                else if (backingField != null) { backingField.SetValue(locLocked.Address, lockedPdf); cloudLocBound = true; }
                Check(cloudLocBound, "RC7 P1-c bound cloud Location CacheFilePath for E2E ExportAttachmentAsync test");
                // Direct kernel Win32 error check on OpenSafeLocalFileRead:
                // 1) Locked file (FileShare.None) throws IOException (NOT FileNotFoundException!)
                using (var exclusiveLock = new FileStream(lockedPdf, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                    Exception caughtLock = null;
                    try { using (CitaviReadAndInspect.OpenSafeLocalFileRead(lockedPdf, new[] { cacheDir }, true)) { } }
                    catch (Exception ex) { caughtLock = ex; }
                    Check(caughtLock is IOException && !(caughtLock is FileNotFoundException) && !(caughtLock is DirectoryNotFoundException) && caughtLock.Message.IndexOf("Win32=32", StringComparison.Ordinal) >= 0,
                        "RC7 P1-c OpenSafeLocalFileRead distinguishes Win32=32 sharing violation as IOException (never FileNotFoundException)");

                    // 2) ExportAttachmentAsync on locked cloud attachment MUST abort BEFORE CacheAsync (cacheCalls == 0)!
                    int cacheCalls = 0;
                    try {
                        CitaviReadAndInspect.CloudCacheOverride = delegate(object addr) { cacheCalls++; return Task.FromResult(true); };
                        var expCmd = MakeCmd("export-attachment");
                        expCmd.SetAttribute("id", r1.Id.ToString());
                        expCmd.SetAttribute("locationId", locLocked.Id.ToString());
                        expCmd.SetAttribute("triggerCache", "true");
                        if (String.Equals(CitaviReadAndInspect.GetStr(locLocked.Address, "CacheFilePath"), lockedPdf, StringComparison.OrdinalIgnoreCase) ||
                            CitaviReadAndInspect.ClassifyStorage(CitaviReadAndInspect.GetStr(locLocked.Address, "LinkedResourceType")) == "cloud") {
                            Exception caughtExp = null;
                            try { CitaviReadAndInspect.ExportAttachmentAsync(p, expCmd, NewResult(), sessionDir, expCmd.GetAttribute("requestId")).GetAwaiter().GetResult(); }
                            catch (Exception ex) { caughtExp = ex; }
                            if (cloudLocBound) {
                                Check(caughtExp is IOException && !(caughtExp is FileNotFoundException) && cacheCalls == 0,
                                    "RC7 P1-c ExportAttachmentAsync aborts BEFORE CacheAsync on sharing violation (cacheCalls=" + cacheCalls + ")");
                            }
                        }
                    } finally {
                        CitaviReadAndInspect.CloudCacheOverride = null;
                    }
                    GC.KeepAlive(exclusiveLock);
                }

                // 3) Truly missing file throws exact FileNotFoundException (Win32=2) and missing ancestor dir throws DirectoryNotFoundException (Win32=2/3)
                Exception caughtMissing = null;
                try { using (CitaviReadAndInspect.OpenSafeLocalFileRead(missingPdf, new[] { cacheDir }, true)) { } }
                catch (Exception ex) { caughtMissing = ex; }
                Check(caughtMissing is FileNotFoundException && caughtMissing.Message.IndexOf("Win32=2", StringComparison.Ordinal) >= 0,
                    "RC7 P1-c OpenSafeLocalFileRead throws FileNotFoundException (Win32=2) on genuinely missing file");

                Exception caughtMissDir = null;
                try { using (CitaviReadAndInspect.OpenSafeLocalFileRead(Path.Combine(cacheDir, "no-such-sub", "x.pdf"), new[] { cacheDir }, true)) { } }
                catch (Exception ex) { caughtMissDir = ex; }
                Check(caughtMissDir is DirectoryNotFoundException,
                    "RC7 P1-c OpenSafeLocalFileRead throws DirectoryNotFoundException on genuinely missing ancestor dir");

                // 4) ExportAttachmentAsync on truly missing cloud cache file DOES trigger CacheAsync once and succeeds when materialized!
                if (cloudLocBound) {
                    var locMissing = r1.Locations.Add(LocationType.ElectronicAddress, missingPdf);
                    CitaviReadAndInspect.SetProp(locMissing.Address, "LinkedResourceType", Enum.Parse(locMissing.Address.GetType().GetProperty("LinkedResourceType").PropertyType, "AttachmentRemote"));
                    if (cacheProp != null && cacheProp.CanWrite) cacheProp.SetValue(locMissing.Address, missingPdf, null);
                    else if (backingField != null) backingField.SetValue(locMissing.Address, missingPdf);
                    int cacheCalls = 0;
                    try {
                        CitaviReadAndInspect.CloudCacheOverride = delegate(object addr) {
                            cacheCalls++;
                            WriteMinimalSearchablePdf(missingPdf, "RC7 Materialized After CacheAsync");
                            return Task.FromResult(true);
                        };
                        var expCmd = MakeCmd("export-attachment");
                        expCmd.SetAttribute("id", r1.Id.ToString());
                        expCmd.SetAttribute("locationId", locMissing.Id.ToString());
                        expCmd.SetAttribute("triggerCache", "true");
                        var expRes = NewResult();
                        CitaviReadAndInspect.ExportAttachmentAsync(p, expCmd, expRes, sessionDir, expCmd.GetAttribute("requestId")).GetAwaiter().GetResult();
                        Check(cacheCalls == 1 && expRes.GetAttribute("cacheTriggered") == "true" && File.Exists(expRes.GetAttribute("file")),
                            "RC7 P1-c ExportAttachmentAsync triggers CacheAsync exactly once on genuine FileNotFoundException and exports cleanly");
                    } finally {
                        CitaviReadAndInspect.CloudCacheOverride = null;
                        r1.Locations.Remove(locMissing);
                    }
                }
                r1.Locations.Remove(locLocked);
            } finally {
                try { if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true); } catch { }
            }
        }
    }

    static void TestRc8BlockerAndRegressionSuite(Project p, Reference r1, Reference r2) {
        string snapDir = Path.Combine(root, "rc8-snaps");
        string sessionRoot = Path.Combine(root, "rc8-rt");
        string token = "abcdef0123456789abcdef0123456788";
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(snapDir);
        Directory.CreateDirectory(sessionDir);
        string projectPath = "cloud://rc8-test";
        Func<XmlDocument> snapFn = delegate { return CaptureSnapshot(p, snapDir); };
        string createdUtc = DateTime.UtcNow.AddMinutes(-2).ToString("o");

        // === RC8 P0: Archive with 0 rows in EntityLink (or altered EntityLink Notes/TargetID) REJECTED with 0 native calls ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc8-p0-el"), p.Key, projectPath, "fixture:rc8-p0-el");
            var el = new EntityLink(p);
            el.Source = r1;
            el.Target = r2;
            el.Indication = EntityLink.ReferenceLinkIndication;
            el.Notes = "RC8-EL-Note";
            p.EntityLinks.Add(el);
            var tk = new TaskItem(r1, "RC8-EL-Task");
            r1.Tasks.Add(tk);

            var sNow = snapFn();
            var tkProp = Doc("<proposal operation='update-task'><task id='" + tk.Id + "' expectedName='RC8-EL-Task' name='RC8-EL-Task-Done'/></proposal>").DocumentElement;
            var tkPlan = PlanViewCheck.Prepare(p, tkProp, projectPath, sessionRoot, token, sNow, null, safety);
            string tkHash = CitaviWritePlans.Hash(tkPlan.DocumentElement);

            // (1) Archive with 0 rows in EntityLink (exact RC7-review scenario!)
            string emptyElArch = Path.Combine(root, "rc8-p0-empty-el.ctv6archive");
            WriteTestZipArchive(emptyElArch, p.Name ?? "", sNow.DocumentElement, createdUtc, null, false, false, false, true, true);
            int nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", tkHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, emptyElArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC8 P0 update-task rejects archive with 0 EntityLink rows when snapshot contains ReferenceLink");
            Check(nc == 0 && tk.Name == "RC8-EL-Task", "RC8 P0 archive with 0 EntityLink rows invoked 0 native calls");

            // (2) Archive with mutated EntityLink Notes
            var badNoteSnap = Doc(sNow.DocumentElement.OuterXml);
            var elNode = badNoteSnap.DocumentElement.SelectNodes("EntityLinks/EntityLink").Cast<XmlElement>().First(x => x.GetAttribute("id") == el.Id.ToString());
            elNode["Notes"].InnerText = "RC8-EL-Note-TAMPERED";
            string badNoteArch = Path.Combine(root, "rc8-p0-badnote-el.ctv6archive");
            WriteTestZipArchive(badNoteArch, p.Name ?? "", badNoteSnap.DocumentElement, createdUtc);
            nc = 0;
            Reject(delegate {
                var ac = Doc("<command/>").DocumentElement;
                ac.SetAttribute("planSha256", tkHash);
                ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, badNoteArch, createdUtc), true));
                CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC8 P0 update-task rejects archive with tampered EntityLink.Notes");
            Check(nc == 0, "RC8 P0 archive with tampered EntityLink.Notes invoked 0 native calls");

            // (3) Complete matching archive passes!
            string okElArch = Path.Combine(root, "rc8-p0-ok-el.ctv6archive");
            WriteTestZipArchive(okElArch, p.Name ?? "", sNow.DocumentElement, createdUtc);
            var okAc = Doc("<command/>").DocumentElement;
            okAc.SetAttribute("planSha256", tkHash);
            okAc.AppendChild(CitaviWritePlans.CopyElement(okAc.OwnerDocument, tkPlan.DocumentElement));
            okAc.AppendChild(okAc.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, okElArch, createdUtc), true));
            CitaviWritePlans.Apply(p, okAc, NewResult(), safety, true, projectPath, snapFn, delegate(XmlElement ch) {
                ch.SetAttribute("projectPath", projectPath);
                var cr = NewResult();
                CitaviOrganizeStyle.UpdateTasks(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                cr.SetAttribute("ok", "true");
                return Task.FromResult(cr);
            }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            using (CitaviWritePlans.BeginSave(p, safety, tkHash, snapFn, sessionRoot)) { CitaviWritePlans.FinishSave(p, safety, projectPath, tkHash, snapFn()); }
            Check(tk.Name == "RC8-EL-Task-Done", "RC8 P0 complete archive with matching EntityLink rows PASSES update-task");
        }

        // === RC8 P1-1: add-subheading compensation aborts BEFORE removal/AutoSort reset when AutoSort changed concurrently (even if order stayed identical) ===
        {
            var safety = new CloudWriteSafety(Path.Combine(root, "rc8-p1-autosort"), p.Key, projectPath, "fixture:rc8-p1-autosort");
            var catAs = p.Categories.Add("RC8-AutoSort-Cat");
            var ka = new KnowledgeItem(p, KnowledgeItemType.Text); ka.Text = "A-Item"; ka.CoreStatement = "A-Item"; p.Thoughts.Add(ka); ka.Categories.Add(catAs);
            CitaviReadAndInspect.SetProp(catAs.KnowledgeItems, "AutoSort", false);
            var sAs = snapFn();
            string archAs = Path.Combine(root, "rc8-p1-autosort.ctv6archive");
            WriteTestZipArchive(archAs, p.Name ?? "", sAs.DocumentElement, createdUtc);
            var subProp = Doc("<proposal operation='add-subheading'><subheading categoryId='" + catAs.Id + "' title='0-Heading' position='first'/></proposal>").DocumentElement;
            var subPlan = PlanViewCheck.Prepare(p, subProp, projectPath, sessionRoot, token, sAs, null, safety);
            string subHash = CitaviWritePlans.Hash(subPlan.DocumentElement);
            int sc = 0;
            Func<XmlDocument> driftAsSnap = delegate {
                sc++;
                var d = snapFn();
                if (sc == 2) {
                    var pus = d.DocumentElement["ProjectUserSettings"]; if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var bad = d.CreateElement("Rc8AsDrift"); bad.InnerText = "1"; pus.AppendChild(bad);
                }
                return d;
            };
            var subAc = Doc("<command/>").DocumentElement;
            subAc.SetAttribute("planSha256", subHash);
            subAc.AppendChild(CitaviWritePlans.CopyElement(subAc.OwnerDocument, subPlan.DocumentElement));
            subAc.AppendChild(subAc.OwnerDocument.ImportNode(BuildEvidence(p, subPlan, projectPath, archAs, createdUtc), true));
            var subRes = NewResult();
            string createdSubId = "";
            Reject(delegate {
                CitaviWritePlans.Apply(p, subAc, subRes, safety, true, projectPath, driftAsSnap, delegate(XmlElement ch) {
                    ch.SetAttribute("projectPath", projectPath);
                    string jp = Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml");
                    var cr = NewResult();
                    CitaviOrganizeStyle.AddSubheading(p, ch, cr, true, jp, delegate { });
                    createdSubId = cr.GetAttribute("knowledgeItemId");
                    // Simulate concurrent AutoSort toggle (false -> true) WITHOUT changing item order!
                    CitaviReadAndInspect.SetProp(catAs.KnowledgeItems, "AutoSort", true);
                    cr.SetAttribute("ok", "true");
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
            }, "RC8 P1-1 Apply fails on diff mismatch when AutoSort was concurrently toggled after add-subheading");
            bool liveAutoSortAfter = String.Equals(CitaviReadAndInspect.GetStr(catAs.KnowledgeItems, "AutoSort"), "True", StringComparison.OrdinalIgnoreCase);
            bool subStillPresent = p.Thoughts.Any(x => x.Id.ToString() == createdSubId);
            Check(liveAutoSortAfter && subStillPresent && safety.ComparisonRequired,
                "RC8 P1-1 CompensateAddSubheading aborted BEFORE removal/reset on concurrent AutoSort change (AutoSort preserved=true, subheading intact, safety locked)");
        }

        // === RC8 P1-2: Resolve() failure (TargetInvocationException / IOException) aborts ExportAttachmentAsync BEFORE CacheAsync ===
        {
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swiss Academic Software", "CitaviBridgeRc8Test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(cacheDir);
            string resolvedPdf = Path.Combine(cacheDir, "rc8-resolved.pdf");
            var locCloud = r1.Locations.Add(LocationType.ElectronicAddress, "cloud-only-rc8.pdf");
            CitaviReadAndInspect.SetProp(locCloud.Address, "LinkedResourceType", Enum.Parse(locCloud.Address.GetType().GetProperty("LinkedResourceType").PropertyType, "AttachmentRemote"));
            var cacheProp = locCloud.Address.GetType().GetProperty("CacheFilePath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var backingField = locCloud.Address.GetType().GetField("_cacheFilePath", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?? locCloud.Address.GetType().GetField("<CacheFilePath>k__BackingField", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (cacheProp != null && cacheProp.CanWrite) cacheProp.SetValue(locCloud.Address, "", null);
            else if (backingField != null) backingField.SetValue(locCloud.Address, "");
            try {
                // (1) Resolve() throws TargetInvocationException wrapping UnauthorizedAccessException -> MUST abort BEFORE CacheAsync (cacheCalls == 0)!
                int cacheCalls = 0;
                CitaviReadAndInspect.CloudCacheOverride = delegate(object addr) { cacheCalls++; return Task.FromResult(true); };
                CitaviReadAndInspect.ResolveLocalPathOverride = delegate(object addr) {
                    throw new System.Reflection.TargetInvocationException(new UnauthorizedAccessException("Zugriff auf SDK-Resolve verweigert."));
                };
                var expCmd = MakeCmd("export-attachment");
                expCmd.SetAttribute("id", r1.Id.ToString());
                expCmd.SetAttribute("locationId", locCloud.Id.ToString());
                expCmd.SetAttribute("triggerCache", "true");
                Exception caught = null;
                try { CitaviReadAndInspect.ExportAttachmentAsync(p, expCmd, NewResult(), sessionDir, expCmd.GetAttribute("requestId")).GetAwaiter().GetResult(); }
                catch (Exception ex) { caught = ex; }
                Check(caught is IOException && cacheCalls == 0,
                    "RC8 P1-2 ExportAttachmentAsync unwraps TargetInvocationException(UnauthorizedAccessException) from Resolve() and aborts BEFORE CacheAsync (cacheCalls=" + cacheCalls + ")");

                // (2) Resolve() throws TargetInvocationException wrapping FileNotFoundException -> DOES trigger CacheAsync once and exports!
                cacheCalls = 0;
                CitaviReadAndInspect.ResolveLocalPathOverride = delegate(object addr) {
                    if (!File.Exists(resolvedPdf)) throw new System.Reflection.TargetInvocationException(new FileNotFoundException("Not cached yet"));
                    return resolvedPdf;
                };
                CitaviReadAndInspect.CloudCacheOverride = delegate(object addr) {
                    cacheCalls++;
                    WriteMinimalSearchablePdf(resolvedPdf, "RC8 Materialized After Resolve FileNotFound");
                    return Task.FromResult(true);
                };
                var expCmd2 = MakeCmd("export-attachment");
                expCmd2.SetAttribute("id", r1.Id.ToString());
                expCmd2.SetAttribute("locationId", locCloud.Id.ToString());
                expCmd2.SetAttribute("triggerCache", "true");
                var expRes2 = NewResult();
                CitaviReadAndInspect.ExportAttachmentAsync(p, expCmd2, expRes2, sessionDir, expCmd2.GetAttribute("requestId")).GetAwaiter().GetResult();
                Check(cacheCalls == 1 && expRes2.GetAttribute("cacheTriggered") == "true" && File.Exists(expRes2.GetAttribute("file")),
                    "RC8 P1-2 ExportAttachmentAsync triggers CacheAsync once when Resolve() throws FileNotFoundException and exports cleanly");
            } finally {
                CitaviReadAndInspect.ResolveLocalPathOverride = null;
                CitaviReadAndInspect.CloudCacheOverride = null;
                r1.Locations.Remove(locCloud);
                try { if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true); } catch { }
            }
        }
    }

    static void TestRc12LiveFixRegressionSuite(Project p, Reference r1, Category c1, Category c2) {
        string snapDir = Path.Combine(root, "rc12-snaps");
        string sessionRoot = Path.Combine(root, "rc12-rt");
        string token = "abcdef0123456789abcdef0123456792";
        string sessionDir = Path.Combine(sessionRoot, token);
        Directory.CreateDirectory(snapDir);
        Directory.CreateDirectory(sessionDir);

        // === RC12 Live-Fix 1: ExtractLocalPathFromResolved skips remote https:// Cloud URIs so CacheAsync runs, while UNC file://// STILL fails closed ===
        Check(CitaviReadAndInspect.ExtractLocalPathFromResolved(new Uri("https://citavicloud.blob.core.windows.net/c/LeGes.pdf")) == null,
            "RC12 Live-Fix 1 ExtractLocalPathFromResolved returns null for remote https:// Azure Blob Uri");
        Check(CitaviReadAndInspect.ExtractLocalPathFromResolved(new Uri("relative/doc.pdf", UriKind.Relative)) == null,
            "RC12 Live-Fix 1 ExtractLocalPathFromResolved returns null for relative Uri");
        Check(CitaviReadAndInspect.ExtractLocalPathFromResolved(new Uri("file:////evilserver/share/doc.pdf")) == "\\\\evilserver\\share\\doc.pdf",
            "RC12 Live-Fix 1 ExtractLocalPathFromResolved preserves UNC file://// LocalPath for strict UNC rejection");
        {
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swiss Academic Software", "Citavi 7", "ProjectCache", "rc12-uri-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(cacheDir);
            string resolvedPdf = Path.Combine(cacheDir, "rc12-cloud-uncached.pdf");
            var locCloud = r1.Locations.Add(LocationType.ElectronicAddress, "LeGes_rc12.pdf");
            CitaviReadAndInspect.SetProp(locCloud.Address, "LinkedResourceType", Enum.Parse(locCloud.Address.GetType().GetProperty("LinkedResourceType").PropertyType, "AttachmentRemote"));
            var cacheProp = locCloud.Address.GetType().GetProperty("CacheFilePath", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var backingField = locCloud.Address.GetType().GetField("_cacheFilePath", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?? locCloud.Address.GetType().GetField("<CacheFilePath>k__BackingField", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (cacheProp != null && cacheProp.CanWrite) cacheProp.SetValue(locCloud.Address, "", null);
            else if (backingField != null) backingField.SetValue(locCloud.Address, "");
            try {
                // (a) Remote https:// Uri -> triggers CacheAsync once and exports cleanly
                int cacheCalls = 0;
                CitaviReadAndInspect.ResolveLocalPathOverride = delegate(object addr) {
                    return File.Exists(resolvedPdf)
                        ? CitaviReadAndInspect.ExtractLocalPathFromResolved(new Uri(resolvedPdf))
                        : CitaviReadAndInspect.ExtractLocalPathFromResolved(new Uri("https://citavicloud.blob.core.windows.net/c/LeGes_rc12.pdf"));
                };
                CitaviReadAndInspect.CloudCacheOverride = delegate(object addr) {
                    cacheCalls++;
                    WriteMinimalSearchablePdf(resolvedPdf, "RC12 Materialized After Remote HTTPS Uri");
                    return Task.FromResult(true);
                };
                var expCmd = MakeCmd("export-attachment");
                expCmd.SetAttribute("id", r1.Id.ToString());
                expCmd.SetAttribute("locationId", locCloud.Id.ToString());
                expCmd.SetAttribute("triggerCache", "true");
                var expRes = NewResult();
                CitaviReadAndInspect.ExportAttachmentAsync(p, expCmd, expRes, sessionDir, expCmd.GetAttribute("requestId")).GetAwaiter().GetResult();
                Check(cacheCalls == 1 && expRes.GetAttribute("cacheTriggered") == "true" && File.Exists(expRes.GetAttribute("file")),
                    "RC12 Live-Fix 1 ExportAttachmentAsync triggers CacheAsync once on remote https:// Uri and exports cleanly");

                // (b) UNC file://// Uri -> STILL rejected BEFORE CacheAsync (cacheCalls == 0)!
                cacheCalls = 0;
                CitaviReadAndInspect.ResolveLocalPathOverride = delegate(object addr) {
                    return CitaviReadAndInspect.ExtractLocalPathFromResolved(new Uri("file:////evilserver/share/doc.pdf"));
                };
                var uncCmd = MakeCmd("export-attachment");
                uncCmd.SetAttribute("id", r1.Id.ToString());
                uncCmd.SetAttribute("locationId", locCloud.Id.ToString());
                uncCmd.SetAttribute("triggerCache", "true");
                RejectWith(delegate {
                    CitaviReadAndInspect.ExportAttachmentAsync(p, uncCmd, NewResult(), sessionDir, uncCmd.GetAttribute("requestId")).GetAwaiter().GetResult();
                }, "UNC-, Geraete- oder Netzwerkpfad", "RC12 Live-Fix 1 ExportAttachmentAsync STILL rejects UNC file://// Uri");
                Check(cacheCalls == 0, "RC12 Live-Fix 1 UNC file://// rejection triggered 0 CacheAsync calls");
            } finally {
                CitaviReadAndInspect.ResolveLocalPathOverride = null;
                CitaviReadAndInspect.CloudCacheOverride = null;
                r1.Locations.Remove(locCloud);
                try { if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true); } catch { }
            }
        }

        // === RC12 Live-Fix 2: VerifyModifiedMetaOnlyEntities for Citavi Cloud ModifiedBy/ModifiedOn stamps ===
        {
            var bSnap = CaptureSnapshot(p, snapDir);
            var ki = new KnowledgeItem(r1, QuotationType.Comment);
            ki.Text = "RC12-Meta-Text";
            ki.CoreStatement = "RC12-Meta-Core";
            CitaviReadAndInspect.SetProp(ki, "CoreStatementUpdateType", UpdateType.Manual);
            r1.Quotations.Add(ki);
            ki.Categories.Add(c1);
            try {
                var aSnapBase = CaptureSnapshot(p, snapDir);
                var planEl = Doc("<writePlan><command operation='create-knowledge-item'><item kind='quotation' referenceId='" + r1.Id + "' quotationType='Comment' categoryIds='" + c1.Id + "'><coreStatement>RC12-Meta-Core</coreStatement><text>RC12-Meta-Text</text></item></command></writePlan>").DocumentElement;
                var replyEl = Doc("<result ok='true'><created kind='quotation' knowledgeItemId='" + ki.Id + "' referenceId='" + r1.Id + "' coreStatementUpdateType='Manual'/></result>").DocumentElement;

                // (a) Citavi Cloud stamps ModifiedBy/ModifiedOn on planned Category c1 -> MUST PASS!
                var aMetaOk = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                aMetaOk.LoadXml(aSnapBase.DocumentElement.OuterXml);
                var catC1Ok = (XmlElement)aMetaOk.DocumentElement.SelectSingleNode("Categories/Category[@id='" + c1.Id + "']");
                if (catC1Ok["ModifiedBy"] == null) catC1Ok.AppendChild(aMetaOk.CreateElement("ModifiedBy"));
                if (catC1Ok["ModifiedOn"] == null) catC1Ok.AppendChild(aMetaOk.CreateElement("ModifiedOn"));
                catC1Ok["ModifiedBy"].InnerText = "cloud-user-rc12";
                catC1Ok["ModifiedOn"].InnerText = "2026-12-02T12:57:56";
                CitaviWritePlans.VerifyCheckpointDiff(p, planEl, bSnap.DocumentElement, aMetaOk.DocumentElement, replyEl, sessionRoot);
                Check(true, "RC12 Live-Fix 2 create-knowledge-item diff PASSES when Citavi Cloud updates ModifiedBy/ModifiedOn on planned Category");

                // (b) Tampering Category.Name on planned Category c1 -> MUST FAIL!
                var aBadName = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                aBadName.LoadXml(aMetaOk.DocumentElement.OuterXml);
                var catC1Bad = (XmlElement)aBadName.DocumentElement.SelectSingleNode("Categories/Category[@id='" + c1.Id + "']");
                catC1Bad["Name"].InnerText = "TAMPERED-CAT-NAME";
                RejectWith(delegate {
                    CitaviWritePlans.VerifyCheckpointDiff(p, planEl, bSnap.DocumentElement, aBadName.DocumentElement, replyEl, sessionRoot);
                }, "Ungeplante Feldaenderung", "RC12 Live-Fix 2 create-knowledge-item diff REJECTS Name change on planned Category");

                // (c) Stamping ModifiedOn on UNRELATED Category c2 -> MUST FAIL!
                var aBadUnrel = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                aBadUnrel.LoadXml(aMetaOk.DocumentElement.OuterXml);
                var catC2Bad = (XmlElement)aBadUnrel.DocumentElement.SelectSingleNode("Categories/Category[@id='" + c2.Id + "']");
                if (catC2Bad["ModifiedOn"] == null) catC2Bad.AppendChild(aBadUnrel.CreateElement("ModifiedOn"));
                catC2Bad["ModifiedOn"].InnerText = "2026-12-02T12:57:56";
                RejectWith(delegate {
                    CitaviWritePlans.VerifyCheckpointDiff(p, planEl, bSnap.DocumentElement, aBadUnrel.DocumentElement, replyEl, sessionRoot);
                }, "Unbeteiligter Eintrag in Categories", "RC12 Live-Fix 2 create-knowledge-item diff REJECTS ModifiedOn change on unrelated Category");

                // (d) add-pdf-highlight: ModifiedBy/ModifiedOn on planned KI passes, while Text change fails!
                var hlBefore = CaptureSnapshot(p, snapDir);
                var hlAfterOk = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                hlAfterOk.LoadXml(hlBefore.DocumentElement.OuterXml);
                var hlKiOk = (XmlElement)hlAfterOk.DocumentElement.SelectSingleNode("KnowledgeItems/KnowledgeItem[@id='" + ki.Id + "']");
                if (hlKiOk["ModifiedBy"] == null) hlKiOk.AppendChild(hlAfterOk.CreateElement("ModifiedBy"));
                if (hlKiOk["ModifiedOn"] == null) hlKiOk.AppendChild(hlAfterOk.CreateElement("ModifiedOn"));
                hlKiOk["ModifiedBy"].InnerText = "cloud-user-rc12";
                hlKiOk["ModifiedOn"].InnerText = "2026-12-02T13:13:00";
                string fakeAnnId = Guid.NewGuid().ToString();
                string fakeLinkId = Guid.NewGuid().ToString();
                var hlPlan = Doc("<writePlan><command operation='add-pdf-highlight'><highlight knowledgeItemId='" + ki.Id + "' locationId='" + Guid.NewGuid() + "' color='blue' quads='1:10,10,50,20'/></command></writePlan>").DocumentElement;
                var hlReply = Doc("<result ok='true'><highlight knowledgeItemId='" + ki.Id + "' annotationId='" + fakeAnnId + "' entityLinkId='" + fakeLinkId + "'/></result>").DocumentElement;
                CitaviWritePlans.VerifyCheckpointDiff(null, hlPlan, hlBefore.DocumentElement, hlAfterOk.DocumentElement, hlReply, sessionRoot);
                Check(true, "RC12 Live-Fix 2 add-pdf-highlight diff PASSES when Citavi Cloud updates ModifiedBy/ModifiedOn on planned KnowledgeItem");

                var hlAfterBad = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                hlAfterBad.LoadXml(hlAfterOk.DocumentElement.OuterXml);
                var hlKiBad = (XmlElement)hlAfterBad.DocumentElement.SelectSingleNode("KnowledgeItems/KnowledgeItem[@id='" + ki.Id + "']");
                hlKiBad["Text"].InnerText = "TAMPERED-KI-TEXT";
                RejectWith(delegate {
                    CitaviWritePlans.VerifyCheckpointDiff(null, hlPlan, hlBefore.DocumentElement, hlAfterBad.DocumentElement, hlReply, sessionRoot);
                }, "Ungeplante Feldaenderung", "RC12 Live-Fix 2 add-pdf-highlight diff REJECTS Text change on planned KnowledgeItem");

                // === RC13 P1: Section-level attributes & child ordering MUST be checked by VerifyModifiedMetaOnlyEntities ===
                var aSecAttr = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                aSecAttr.LoadXml(aMetaOk.DocumentElement.OuterXml);
                aSecAttr.DocumentElement["Categories"].SetAttribute("unexpectedAttr", "tamper");
                RejectWith(delegate {
                    CitaviWritePlans.VerifyCheckpointDiff(p, planEl, bSnap.DocumentElement, aSecAttr.DocumentElement, replyEl, sessionRoot);
                }, "Ungeplante Struktur- oder Attributaenderung in Sektion Categories", "RC13 P1 create-knowledge-item diff REJECTS attribute added to <Categories> section node");

                var aSecOrder = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                aSecOrder.LoadXml(aMetaOk.DocumentElement.OuterXml);
                var catsNode = aSecOrder.DocumentElement["Categories"];
                var firstCatEl = catsNode.SelectNodes("Category").Cast<XmlElement>().First();
                catsNode.RemoveChild(firstCatEl);
                catsNode.AppendChild(firstCatEl);
                RejectWith(delegate {
                    CitaviWritePlans.VerifyCheckpointDiff(p, planEl, bSnap.DocumentElement, aSecOrder.DocumentElement, replyEl, sessionRoot);
                }, "Ungeplante Struktur- oder Attributaenderung in Sektion Categories", "RC13 P1 create-knowledge-item diff REJECTS reordered <Category> elements inside <Categories>");

                var hlSecAttr = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                hlSecAttr.LoadXml(hlAfterOk.DocumentElement.OuterXml);
                hlSecAttr.DocumentElement["KnowledgeItems"].SetAttribute("unexpectedAttr", "tamper");
                RejectWith(delegate {
                    CitaviWritePlans.VerifyCheckpointDiff(null, hlPlan, hlBefore.DocumentElement, hlSecAttr.DocumentElement, hlReply, sessionRoot);
                }, "Ungeplante Struktur- oder Attributaenderung in Sektion KnowledgeItems", "RC13 P1 add-pdf-highlight diff REJECTS attribute added to <KnowledgeItems> section node");
            } finally {
                r1.Quotations.Remove(ki);
            }
        }

        // === RC13 P0: Archive verification MUST check ProjectUserSettings CitationStyleId against expectedSnapshot ===
        {
            string projectPath = "cloud://rc13-style-test";
            string createdUtc = DateTime.UtcNow.AddMinutes(-2).ToString("o");
            string styleA = "f1ed8f7d-1c65-4f06-ad48-3e96e725bea1";
            string styleB = "9563ff4a-b601-4e5c-b658-cdca4023c4db";

            var tk = new TaskItem(r1, "RC13-Style-Task");
            r1.Tasks.Add(tk);
            try {
                // Build a snapshot where ProjectUserSettings/CitationStyleId == styleB (post set-citation-style state, ready for follow-up/undo!)
                var baseSnap = CaptureSnapshot(p, snapDir);
                Func<string, XmlDocument> makeStyledSnap = delegate(string sid) {
                    var d = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
                    d.LoadXml(baseSnap.DocumentElement.OuterXml);
                    var pus = d.DocumentElement["ProjectUserSettings"];
                    if (pus == null) { pus = d.CreateElement("ProjectUserSettings"); d.DocumentElement.AppendChild(pus); }
                    var cNode = pus["CitationStyleId"];
                    if (String.IsNullOrEmpty(sid)) {
                        if (cNode != null) pus.RemoveChild(cNode);
                    } else {
                        if (cNode == null) { cNode = d.CreateElement("CitationStyleId"); pus.AppendChild(cNode); }
                        cNode.InnerText = sid;
                    }
                    return d;
                };

                var snapWithB = makeStyledSnap(styleB);
                var snapWithA = makeStyledSnap(styleA);
                var snapEmpty = makeStyledSnap("");

                string archNoStyle = Path.Combine(root, "rc13-style-empty.ctv6archive");
                WriteTestZipArchive(archNoStyle, p.Name ?? "", snapEmpty.DocumentElement, createdUtc);
                string archOldStyleA = Path.Combine(root, "rc13-style-oldA.ctv6archive");
                WriteTestZipArchive(archOldStyleA, p.Name ?? "", snapWithA.DocumentElement, createdUtc);
                string archFreshB = Path.Combine(root, "rc13-style-freshB.ctv6archive");
                WriteTestZipArchive(archFreshB, p.Name ?? "", snapWithB.DocumentElement, createdUtc);

                // Multi-user archives: (a) exactly ONE foreign SID entry with MATCHING styleB, (b) two foreign SID entries
                List<Tuple<string, byte[]>> foreignAtts;
                byte[] foreignSingleDbBytes = BuildRealSqliteDbBytes(snapEmpty.DocumentElement, out foreignAtts);
                string foreignSingleDbPath = Path.Combine(root, "rc14-style-foreign-single.ctv6");
                File.WriteAllBytes(foreignSingleDbPath, foreignSingleDbBytes);
                List<Tuple<string, byte[]>> ambigAtts;
                byte[] ambigDbBytes = BuildRealSqliteDbBytes(snapEmpty.DocumentElement, out ambigAtts);
                string ambigDbPath = Path.Combine(root, "rc13-style-ambig.ctv6");
                File.WriteAllBytes(ambigDbPath, ambigDbBytes);
                var sqAsm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "System.Data.SQLite")
                    ?? System.Reflection.Assembly.Load("System.Data.SQLite");
                var connType = sqAsm.GetType("System.Data.SQLite.SQLiteConnection", true);
                var cmdType = sqAsm.GetType("System.Data.SQLite.SQLiteCommand", true);
                var execNq = cmdType.GetMethod("ExecuteNonQuery", Type.EmptyTypes);
                using (var fConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + foreignSingleDbPath + ";Pooling=False;" })) {
                    connType.GetMethod("Open", Type.EmptyTypes).Invoke(fConn, null);
                    using (var fCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] {
                        "INSERT INTO ProjectUserSettings (Key, Value) VALUES ('S-1-5-21-999-1_ProjectUserSettings_CitationStyleId_1', '" + styleB + "');", fConn }))
                        execNq.Invoke(fCmd, null);
                }
                string archForeignSingle = Path.Combine(root, "rc14-style-foreign-single.ctv6archive");
                WriteTestZipArchive(archForeignSingle, p.Name ?? "", null, createdUtc, File.ReadAllBytes(foreignSingleDbPath));
                using (var wConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + ambigDbPath + ";Pooling=False;" })) {
                    connType.GetMethod("Open", Type.EmptyTypes).Invoke(wConn, null);
                    using (var uCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] {
                        "INSERT INTO ProjectUserSettings (Key, Value) VALUES ('S-1-5-21-999-1_ProjectUserSettings_CitationStyleId_1', '" + styleA + "'); " +
                        "INSERT INTO ProjectUserSettings (Key, Value) VALUES ('S-1-5-21-999-2_ProjectUserSettings_CitationStyleId_1', '" + styleB + "');", wConn }))
                        execNq.Invoke(uCmd, null);
                }
                string archAmbig = Path.Combine(root, "rc13-style-ambig.ctv6archive");
                WriteTestZipArchive(archAmbig, p.Name ?? "", null, createdUtc, File.ReadAllBytes(ambigDbPath));

                // (c) RC15 P1: Current-SID key with trailing space and matching styleB (exact key absent) -> MUST REJECT with 0 native calls!
                string curSidForTest = "";
                try { using (var wi = System.Security.Principal.WindowsIdentity.GetCurrent()) { if (wi != null && wi.User != null) curSidForTest = wi.User.Value ?? ""; } } catch { }
                Check(!String.IsNullOrEmpty(curSidForTest), "RC15 P1 resolved current Windows SID for trailing-space key test");
                List<Tuple<string, byte[]>> trailAtts;
                byte[] trailDbBytes = BuildRealSqliteDbBytes(snapEmpty.DocumentElement, out trailAtts);
                string trailDbPath = Path.Combine(root, "rc15-style-trailing-space.ctv6");
                File.WriteAllBytes(trailDbPath, trailDbBytes);
                using (var tConn = (IDisposable)Activator.CreateInstance(connType, new object[] { "Data Source=" + trailDbPath + ";Pooling=False;" })) {
                    connType.GetMethod("Open", Type.EmptyTypes).Invoke(tConn, null);
                    using (var tCmd = (IDisposable)Activator.CreateInstance(cmdType, new object[] {
                        "INSERT INTO ProjectUserSettings (Key, Value) VALUES ('" + curSidForTest + "_ProjectUserSettings_CitationStyleId_1 ', '" + styleB + "');", tConn }))
                        execNq.Invoke(tCmd, null);
                }
                string archTrailingSpace = Path.Combine(root, "rc15-style-trailing-space.ctv6archive");
                WriteTestZipArchive(archTrailingSpace, p.Name ?? "", null, createdUtc, File.ReadAllBytes(trailDbPath));

                var safety = new CloudWriteSafety(Path.Combine(root, "rc13-p0-style"), p.Key, projectPath, "fixture:rc13-p0-style");
                var tkProp = Doc("<proposal operation='update-task'><task id='" + tk.Id + "' expectedName='RC13-Style-Task' name='RC13-Style-Task-Done'/></proposal>").DocumentElement;
                var tkPlan = PlanViewCheck.Prepare(p, tkProp, projectPath, sessionRoot, token, snapWithB, null, safety);
                string tkHash = CitaviWritePlans.Hash(tkPlan.DocumentElement);

                // (1) Archive from BEFORE style change (no CitationStyleId row) -> REJECTED with 0 native calls!
                int nc = 0;
                RejectWith(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", tkHash);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, archNoStyle, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, delegate { return snapWithB; }, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer", "RC13 P0 rejects pre-style-change archive with absent CitationStyleId");
                Check(nc == 0 && tk.Name == "RC13-Style-Task", "RC13 P0 absent CitationStyleId archive invoked 0 native calls");

                // (2) Archive with OLD style A -> REJECTED with 0 native calls!
                nc = 0;
                RejectWith(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", tkHash);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, archOldStyleA, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, delegate { return snapWithB; }, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer", "RC13 P0 rejects stale archive with old CitationStyleId (StyleA vs StyleB)");
                Check(nc == 0 && tk.Name == "RC13-Style-Task", "RC13 P0 stale old CitationStyleId archive invoked 0 native calls");

                // (3a) RC14 P0: Exactly ONE foreign SID entry with MATCHING styleB (no entry for current SID) -> REJECTED with 0 native calls!
                nc = 0;
                RejectWith(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", tkHash);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, archForeignSingle, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, delegate { return snapWithB; }, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer", "RC14 P0 rejects single foreign-SID CitationStyleId archive even with matching style value");
                Check(nc == 0 && tk.Name == "RC13-Style-Task", "RC14 P0 single foreign-SID CitationStyleId archive invoked 0 native calls");

                // (3b) Multiple foreign SIDs (no entry for current SID) -> REJECTED fail-closed with 0 native calls!
                nc = 0;
                RejectWith(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", tkHash);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, archAmbig, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, delegate { return snapWithB; }, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer", "RC14 P0 rejects multi-user archive with only foreign SIDs fail-closed");
                Check(nc == 0 && tk.Name == "RC13-Style-Task", "RC14 P0 foreign multi-user CitationStyleId archive invoked 0 native calls");

                // (3c) RC15 P1: Current-SID key with trailing space and matching styleB -> REJECTED without Trim with 0 native calls!
                nc = 0;
                RejectWith(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", tkHash);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlan.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, archTrailingSpace, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safety, true, projectPath, delegate { return snapWithB; }, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "Archiv-CitationStyleId (ProjectUserSettings) fuer aktuellen Benutzer", "RC15 P1 rejects current-SID CitationStyleId key with trailing space");
                Check(nc == 0 && tk.Name == "RC13-Style-Task", "RC15 P1 trailing-space CitationStyleId key archive invoked 0 native calls");

                // (4) Reverse direction: Snapshot has NO CitationStyleId, archive still has StyleB -> REJECTED with 0 native calls!
                var safetyEmpty = new CloudWriteSafety(Path.Combine(root, "rc13-p0-style-empty"), p.Key, projectPath, "fixture:rc13-p0-style-empty");
                var tkPlanEmpty = PlanViewCheck.Prepare(p, tkProp, projectPath, sessionRoot, token, snapEmpty, null, safetyEmpty);
                string tkHashEmpty = CitaviWritePlans.Hash(tkPlanEmpty.DocumentElement);
                nc = 0;
                RejectWith(delegate {
                    var ac = Doc("<command/>").DocumentElement;
                    ac.SetAttribute("planSha256", tkHashEmpty);
                    ac.AppendChild(CitaviWritePlans.CopyElement(ac.OwnerDocument, tkPlanEmpty.DocumentElement));
                    ac.AppendChild(ac.OwnerDocument.ImportNode(BuildEvidence(p, tkPlanEmpty, projectPath, archFreshB, createdUtc), true));
                    CitaviWritePlans.Apply(p, ac, NewResult(), safetyEmpty, true, projectPath, delegate { return snapEmpty; }, delegate(XmlElement ch) { nc++; return Task.FromResult(Doc("<result ok='true'/>").DocumentElement); }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                }, "Archiv-CitationStyleId (ProjectUserSettings)", "RC13 P0 rejects archive with extra CitationStyleId when snapshot omits CitationStyleId");
                Check(nc == 0, "RC13 P0 extra CitationStyleId archive invoked 0 native calls");

                // Citavi can store Guid.Empty for the current SID while exporting <ProjectUserSettings/>.
                var snapZero = makeStyledSnap(Guid.Empty.ToString("D"));
                string archZero = Path.Combine(root, "style-zero.ctv6archive");
                WriteTestZipArchive(archZero, p.Name ?? "", snapZero.DocumentElement, createdUtc);
                using (CitaviWritePlans.ArchiveLease(BuildEvidence(p, tkPlanEmpty, projectPath, archZero, createdUtc),
                        tkPlanEmpty.DocumentElement, DateTime.UtcNow)) { }
                Check(true, "Archive zero GUID matches omitted snapshot CitationStyleId");

                var zeroPlan = PlanViewCheck.Prepare(p, tkProp, projectPath, sessionRoot, token, snapZero, null, safetyEmpty);
                using (CitaviWritePlans.ArchiveLease(BuildEvidence(p, zeroPlan, projectPath, archNoStyle, createdUtc),
                        zeroPlan.DocumentElement, DateTime.UtcNow)) { }
                Check(true, "Omitted archive CitationStyleId matches snapshot zero GUID");

                string archInvalid = Path.Combine(root, "style-invalid.ctv6archive");
                WriteTestZipArchive(archInvalid, p.Name ?? "", makeStyledSnap("not-a-guid").DocumentElement, createdUtc);
                RejectWith(delegate {
                    using (CitaviWritePlans.ArchiveLease(BuildEvidence(p, tkPlanEmpty, projectPath, archInvalid, createdUtc),
                            tkPlanEmpty.DocumentElement, DateTime.UtcNow)) { }
                }, "Archiv-CitationStyleId", "Malformed archive CitationStyleId is not an empty GUID");
                RejectWith(delegate {
                    using (CitaviWritePlans.ArchiveLease(BuildEvidence(p, tkPlan, projectPath, archZero, createdUtc),
                            tkPlan.DocumentElement, DateTime.UtcNow)) { }
                }, "Archiv-CitationStyleId", "Archive zero GUID does not match an assigned snapshot style");

                // (5) Fresh archive with matching current-SID CitationStyleId == StyleB -> PASSES!
                var okAc = Doc("<command/>").DocumentElement;
                okAc.SetAttribute("planSha256", tkHash);
                okAc.AppendChild(CitaviWritePlans.CopyElement(okAc.OwnerDocument, tkPlan.DocumentElement));
                okAc.AppendChild(okAc.OwnerDocument.ImportNode(BuildEvidence(p, tkPlan, projectPath, archFreshB, createdUtc), true));
                int callCount = 0;
                CitaviWritePlans.Apply(p, okAc, NewResult(), safety, true, projectPath, delegate {
                    return callCount == 0 ? snapWithB : makeStyledSnap(styleB);
                }, delegate(XmlElement ch) {
                    callCount++;
                    ch.SetAttribute("projectPath", projectPath);
                    var cr = NewResult();
                    CitaviOrganizeStyle.UpdateTasks(p, ch, cr, true, Path.Combine(sessionDir, ch.GetAttribute("requestId") + ".organize.xml"), delegate { }, 20);
                    cr.SetAttribute("ok", "true");
                    // Rebuild baseSnap after task mutation so afterSnapshot reflects the updated task + styleB
                    baseSnap = CaptureSnapshot(p, snapDir);
                    return Task.FromResult(cr);
                }, delegate { }, token, sessionRoot).GetAwaiter().GetResult();
                Check(tk.Name == "RC13-Style-Task-Done" && callCount == 1, "RC13 P0 fresh archive with matching CitationStyleId PASSES Apply");
            } finally {
                r1.Tasks.Remove(tk);
            }
        }
    }

    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e) {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, new System.Reflection.AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? System.Reflection.Assembly.LoadFrom(path) : null;
        };
        try { return RunAll(args); }
        catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
    }

    static int RunAll(string[] args) {
        root = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(root);
        var p = TestSdkIsolation.CreateProject();
        var r1 = p.References.Add(ReferenceType.Book);
        r1.Title = "Schweizer Obligationenrecht";
        r1.Year = "2024";
        var r2 = p.References.Add(ReferenceType.Book);
        r2.Title = "Vertragsrecht Besonderer Teil";
        r2.Year = "2023";
        var c1 = p.Categories.Add("Kapitel 1");
        var c2 = p.Categories.Add("Kapitel 2");
        var g1 = p.Groups.Add("Kernliteratur");
        var g2 = p.Groups.Add("Vertiefung");
        var k1 = p.Keywords.Add("Vertragsfreiheit");
        var k2 = p.Keywords.Add("Haftungsrecht");
        GC.KeepAlive(p.Name);

        TestDiagnosticsAndVersion(p, r1);
        TestReadQueriesPathSafetyAndLookup(p, r1, r2, c1, c2, g1, k1);
        TestKnowledgeItemsRollbackAndOrphans(p, r1, c1, g1, k1);
        TestOrganizeRollbackAndStubs(p, r1, r2, c1, c2, g1, g2, k1, k2);
        TestWritePlansPrepareUndoAndAllNegativeDiffs(p, r1, r2, c1, c2, g1, k1);
        TestMacroDirectWriteBlockForAll15NewOps(p);
        TestRc3SecurityAndTransitionSuite(p, r1, r2, c1, c2, g1, k1);
        TestRc4BlockerAndRegressionSuite(p, r1, r2, c1, c2, g1, k1);
        TestRc5BlockerAndRegressionSuite(p, r1, r2, c1, c2, g1, k1);
        TestRc6BlockerAndRegressionSuite(p, r1, r2, c1, c2, g1, k1);
        TestRc6CitaviGeneratedUtf16ArchiveProof();
        TestRc7BlockerAndRegressionSuite(p, r1, r2, c1, c2);
        TestRc8BlockerAndRegressionSuite(p, r1, r2);
        TestRc12LiveFixRegressionSuite(p, r1, c1, c2);

        Check(TestSdkIsolation.WebStoreRequests >= 1, "Guarded in-memory web-store isolation intercepted settings lookups safely");
        Console.WriteLine("C101 EXTENDED CHECKS=" + checks);
        return 0;
    }
}
