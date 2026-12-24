// PDFTron text extraction/search and planned KnowledgeItem + PDF Highlight edits.
// Portions of PDFTron reflection and Citavi Annotation/EntityLink wiring adapted from
// ClaudeCitavi v0.4.1 (MIT License, Copyright (c) 2026 Dennis Hertell; see NOTICE.md).
// No post-save delete commands; full fail-closed validation and honest in-run rollback.
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Collections.Generic;
using SwissAcademic.Citavi;

public static class CitaviKnowledgePdf {
    public const string ModuleVersion = "10.1-rc15";
    const int MaxExtractPages = 25;
    const int MaxExtractChars = 500000;
    const int MaxSearchMatches = 50;
    const int MaxSearchIterations = 10000;
    const int MaxKnowledgeItemsPerPlan = 20;
    const int MaxTagListPerItem = 50;

    static readonly System.Reflection.BindingFlags InstPublic =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;

    static readonly string[] AllowedItemAttributes = { "kind", "referenceId", "quotationType", "pageRange", "categoryIds", "keywordIds", "groupIds", "allowDuplicate", "allowLinked" };
    static readonly string[] AllowedItemChildren = { "coreStatement", "text", "highlight" };
    static readonly string[] AllowedUpdateAttributes = { "id", "expectedCoreStatementUpdateType", "restoreCoreStatementUpdateType" };
    static readonly string[] AllowedUpdateChildren = { "expectedText", "text", "expectedCoreStatement", "coreStatement", "expectedPageRange", "pageRange" };
    static readonly string[] AllowedHighlightAttributes = { "knowledgeItemId", "locationId", "page", "color", "quads", "searchText", "matchIndex", "allowMultiple", "allowLinked", "expectedPdfSha256" };

    internal sealed class QuadBox {
        public int Page;
        public double X1, Y1, X2, Y2;
    }

    internal sealed class PdfMatch {
        public int Page;
        public string MatchText;
        public string Ambient;
        public List<QuadBox> Quads = new List<QuadBox>();
    }

    static void CheckElementSchema(XmlElement el, string[] allowedAttrs, string[] allowedChildren, string label) {
        foreach (XmlAttribute a in el.Attributes) {
            if (!allowedAttrs.Contains(a.Name))
                throw new InvalidOperationException("Unbekanntes Attribut in " + label + ": " + a.Name);
        }
        foreach (XmlNode n in el.ChildNodes) {
            if (n.NodeType == XmlNodeType.Whitespace || (n.NodeType == XmlNodeType.Text && String.IsNullOrWhiteSpace(n.Value))) continue;
            var child = n as XmlElement;
            if (child == null || !allowedChildren.Contains(child.Name))
                throw new InvalidOperationException("Unbekanntes Kindelement oder Freitext in " + label + ".");
            // The window shows one value for each name. A second one could be written without being shown.
            if (el.HasAttribute(child.Name) || (child.Name != "segment" && el.SelectNodes(child.Name).Count > 1))
                throw new InvalidOperationException("Angabe steht mehrfach in " + label + ": " + child.Name);
        }
    }

    static Type RequirePdfNetType(string fullName) {
        var t = CitaviReadAndInspect.FindPdfNetType(fullName);
        if (t == null)
            throw new InvalidOperationException("PDFNet.dll-Typ nicht verfuegbar (" + fullName + "). In Citavi ggf. einmal eine PDF-Vorschau oeffnen, damit PDFNet geladen ist.");
        return t;
    }

    static object OpenPdfDoc(string filePath) {
        if (String.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new FileNotFoundException("Lokale oder gecachte PDF-Datei nicht gefunden.");
        var docType = RequirePdfNetType("pdftron.PDF.PDFDoc");
        object doc = Activator.CreateInstance(docType, new object[] { filePath });
        var initSec = docType.GetMethod("InitSecurityHandler", Type.EmptyTypes);
        if (initSec != null) initSec.Invoke(doc, null);
        return doc;
    }

    static void SafeDispose(object obj) {
        var d = obj as IDisposable;
        if (d != null) { try { d.Dispose(); } catch { } }
    }

    static int GetPdfPageCount(object doc) {
        var m = doc.GetType().GetMethod("GetPageCount", Type.EmptyTypes);
        if (m == null) throw new InvalidOperationException("PDFDoc.GetPageCount nicht gefunden.");
        return Convert.ToInt32(m.Invoke(doc, null), System.Globalization.CultureInfo.InvariantCulture);
    }

    static string GetPdfPageLabel(object doc, int pageNum) {
        try {
            var m = doc.GetType().GetMethod("GetPageLabel", new[] { typeof(int) });
            if (m == null) return "";
            object pl = m.Invoke(doc, new object[] { pageNum });
            if (pl == null) return "";
            var isValid = pl.GetType().GetMethod("IsValid", Type.EmptyTypes);
            if (isValid != null && !(bool)isValid.Invoke(pl, null)) return "";
            var getTitle = pl.GetType().GetMethod("GetLabelTitle", new[] { typeof(int) });
            if (getTitle == null) return "";
            return Convert.ToString(getTitle.Invoke(pl, new object[] { pageNum }), System.Globalization.CultureInfo.InvariantCulture) ?? "";
        } catch {
            return "";
        }
    }

    static int TryReadPdfPageCount(string localPath) {
        if (String.IsNullOrEmpty(localPath) || !File.Exists(localPath)) return 0;
        object doc = null;
        try {
            doc = OpenPdfDoc(localPath);
            return GetPdfPageCount(doc);
        } catch (Exception ex) {
            string msg = ex.GetBaseException().Message ?? "";
            if (msg.IndexOf("PDFNet", StringComparison.OrdinalIgnoreCase) >= 0 || msg.IndexOf("Initialize", StringComparison.OrdinalIgnoreCase) >= 0)
                return 0; // Headless test AppDomain without Citavi PDFNet license bootstrap.
            throw;
        } finally {
            SafeDispose(doc);
        }
    }

    // --- 1. Read-Only PDF Text Extraction & Search ---

    // A page behind the end must never be answered with the text of the last page.
    internal static int FirstPage(int requested, int totalPages) {
        if (requested > totalPages) throw new InvalidOperationException("Die Startseite " + requested + " gibt es nicht. Das PDF hat " + totalPages + " Seiten.");
        return requested;
    }

    public static void PdfExtractText(Project project, XmlElement command, XmlElement result) {
        var r = CitaviReadAndInspect.FindRef(project, command.GetAttribute("id"));
        var loc = CitaviReadAndInspect.FindLocation(r, command.GetAttribute("locationId"));
        bool allowLinked = String.Equals(command.GetAttribute("allowLinked"), "true", StringComparison.Ordinal);
        string localPath = CitaviReadAndInspect.ResolveLocalAttachmentPath(project, loc, allowLinked, true);
        if (String.IsNullOrEmpty(localPath))
            throw new FileNotFoundException("PDF ist lokal/im Cache nicht vorhanden; fuer Cloud-PDFs zuerst export-attachment ausloesen.");
        int reqStart = ParsePositiveInt(command.GetAttribute("startPage"), 1, "startPage");
        int reqEnd = ParsePositiveInt(command.GetAttribute("endPage"), reqStart + MaxExtractPages - 1, "endPage");
        if (reqEnd < reqStart) throw new InvalidOperationException("endPage darf nicht kleiner als startPage sein.");
        if (reqEnd - reqStart + 1 > MaxExtractPages)
            throw new InvalidOperationException("Hoechstens " + MaxExtractPages + " Seiten pro pdf-extract-text-Aufruf erlaubt.");
        object doc = null;
        try {
            doc = OpenPdfDoc(localPath);
            int totalPages = GetPdfPageCount(doc);
            int start = FirstPage(reqStart, totalPages);
            int end = Math.Min(reqEnd, totalPages);
            var teType = RequirePdfNetType("pdftron.PDF.TextExtractor");
            var getPage = doc.GetType().GetMethod("GetPage", new[] { typeof(int) });
            var beginMethod = teType.GetMethods(InstPublic).FirstOrDefault(m => m.Name == "Begin" && m.GetParameters().Length >= 1);
            var getAsText = teType.GetMethod("GetAsText", Type.EmptyTypes);
            var getFirstLine = teType.GetMethod("GetFirstLine", Type.EmptyTypes);
            bool includeLines = String.Equals(command.GetAttribute("includeLines"), "true", StringComparison.Ordinal);
            if (getPage == null || beginMethod == null || getAsText == null)
                throw new InvalidOperationException("PDFTron TextExtractor-Methoden nicht gefunden.");
            result.SetAttribute("referenceId", r.Id.ToString());
            result.SetAttribute("locationId", loc.Id.ToString());
            result.SetAttribute("totalPages", totalPages.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("startPage", start.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("endPage", end.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (includeLines) result.SetAttribute("includeLines", "true");
            var xmlDoc = result.OwnerDocument;
            int totalChars = 0;
            int totalLineChars = 0;
            bool truncated = false;
            for (int p = start; p <= end; p++) {
                object page = null;
                try {
                    page = getPage.Invoke(doc, new object[] { p });
                    if (page == null) continue;
                    object te = Activator.CreateInstance(teType);
                    string text = "";
                    var pageLines = includeLines ? new List<Tuple<double, double, double, double, string>>() : null;
                    try {
                        var bps = beginMethod.GetParameters();
                        var bargs = new object[bps.Length];
                        bargs[0] = page;
                        for (int i = 1; i < bps.Length; i++) bargs[i] = bps[i].HasDefaultValue ? bps[i].DefaultValue : null;
                        beginMethod.Invoke(te, bargs);
                        text = Convert.ToString(getAsText.Invoke(te, null), System.Globalization.CultureInfo.InvariantCulture) ?? "";
                        if (includeLines && getFirstLine != null) {
                            object line = getFirstLine.Invoke(te, null);
                            int lineCount = 0;
                            while (line != null) {
                                var lt = line.GetType();
                                var isValidM = lt.GetMethod("IsValid", Type.EmptyTypes);
                                if (isValidM == null || !(bool)isValidM.Invoke(line, null)) break;
                                if (lineCount >= 500 || totalLineChars >= MaxExtractChars) { truncated = true; break; }
                                var getBBoxM = lt.GetMethod("GetBBox", Type.EmptyTypes);
                                var getFirstWordM = lt.GetMethod("GetFirstWord", Type.EmptyTypes);
                                var getNextLineM = lt.GetMethod("GetNextLine", Type.EmptyTypes);
                                double lx1 = 0, ly1 = 0, lx2 = 0, ly2 = 0;
                                if (getBBoxM != null) {
                                    object bbox = getBBoxM.Invoke(line, null);
                                    try {
                                        if (bbox != null) {
                                            var bt = bbox.GetType();
                                            object ox1 = bt.GetProperty("x1") != null ? bt.GetProperty("x1").GetValue(bbox, null) : (bt.GetField("x1") != null ? bt.GetField("x1").GetValue(bbox) : null);
                                            object oy1 = bt.GetProperty("y1") != null ? bt.GetProperty("y1").GetValue(bbox, null) : (bt.GetField("y1") != null ? bt.GetField("y1").GetValue(bbox) : null);
                                            object ox2 = bt.GetProperty("x2") != null ? bt.GetProperty("x2").GetValue(bbox, null) : (bt.GetField("x2") != null ? bt.GetField("x2").GetValue(bbox) : null);
                                            object oy2 = bt.GetProperty("y2") != null ? bt.GetProperty("y2").GetValue(bbox, null) : (bt.GetField("y2") != null ? bt.GetField("y2").GetValue(bbox) : null);
                                            if (ox1 != null) lx1 = Convert.ToDouble(ox1, System.Globalization.CultureInfo.InvariantCulture);
                                            if (oy1 != null) ly1 = Convert.ToDouble(oy1, System.Globalization.CultureInfo.InvariantCulture);
                                            if (ox2 != null) lx2 = Convert.ToDouble(ox2, System.Globalization.CultureInfo.InvariantCulture);
                                            if (oy2 != null) ly2 = Convert.ToDouble(oy2, System.Globalization.CultureInfo.InvariantCulture);
                                        }
                                    } finally {
                                        SafeDispose(bbox);
                                    }
                                }
                                var sb = new System.Text.StringBuilder();
                                if (getFirstWordM != null) {
                                    object word = getFirstWordM.Invoke(line, null);
                                    int wCount = 0;
                                    while (word != null) {
                                        var wt = word.GetType();
                                        var wValid = wt.GetMethod("IsValid", Type.EmptyTypes);
                                        if (wValid == null || !(bool)wValid.Invoke(word, null)) break;
                                        if (wCount >= 400) { truncated = true; break; }
                                        var wStrM = wt.GetMethod("GetString", Type.EmptyTypes);
                                        string ws = wStrM == null ? "" : (Convert.ToString(wStrM.Invoke(word, null), System.Globalization.CultureInfo.InvariantCulture) ?? "");
                                        if (ws.Length > 0) {
                                            if (sb.Length > 0) sb.Append(' ');
                                            sb.Append(ws);
                                        }
                                        var wNext = wt.GetMethod("GetNextWord", Type.EmptyTypes);
                                        word = wNext == null ? null : wNext.Invoke(word, null);
                                        wCount++;
                                    }
                                }
                                string lineText = sb.ToString();
                                if (lineText.Length > 0) {
                                    int remLine = MaxExtractChars - totalLineChars;
                                    if (remLine <= 0) { truncated = true; break; }
                                    if (lineText.Length > remLine) { lineText = lineText.Substring(0, remLine); truncated = true; }
                                    totalLineChars += lineText.Length;
                                    pageLines.Add(Tuple.Create(lx1, ly1, lx2, ly2, lineText));
                                    lineCount++;
                                }
                                line = getNextLineM == null ? null : getNextLineM.Invoke(line, null);
                            }
                        }
                    } finally {
                        SafeDispose(te);
                    }
                    int pageRotation = 0;
                    try {
                        var getRot = page.GetType().GetMethod("GetRotation", Type.EmptyTypes);
                        if (getRot != null) {
                            object rotObj = getRot.Invoke(page, null);
                            if (rotObj != null) pageRotation = Convert.ToInt32(rotObj, System.Globalization.CultureInfo.InvariantCulture);
                        }
                    } catch { }
                    if (totalChars + text.Length > MaxExtractChars) {
                        int remaining = Math.Max(0, MaxExtractChars - totalChars);
                        text = text.Substring(0, remaining);
                        truncated = true;
                    }
                    totalChars += text.Length;
                    var pe = xmlDoc.CreateElement("page");
                    pe.SetAttribute("number", p.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    if (pageRotation != 0) pe.SetAttribute("rotation", pageRotation.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    string label = GetPdfPageLabel(doc, p);
                    if (!String.IsNullOrEmpty(label)) pe.SetAttribute("label", CitaviReadAndInspect.SafeAttr(label));
                    if (includeLines) {
                        var textEl = xmlDoc.CreateElement("text");
                        CitaviMacro.WriteScalar(textEl, text);
                        pe.AppendChild(textEl);
                        if (pageLines != null) {
                            foreach (var pl in pageLines) {
                                var le = xmlDoc.CreateElement("line");
                                le.SetAttribute("x1", pl.Item1.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                                le.SetAttribute("y1", pl.Item2.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                                le.SetAttribute("x2", pl.Item3.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                                le.SetAttribute("y2", pl.Item4.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                                CitaviMacro.WriteScalar(le, pl.Item5);
                                pe.AppendChild(le);
                            }
                        }
                    } else {
                        CitaviMacro.WriteScalar(pe, text);
                    }
                    result.AppendChild(pe);
                } finally {
                    SafeDispose(page);
                }
                if (truncated) break;
            }
            result.SetAttribute("truncated", truncated ? "true" : "false");
        } finally {
            SafeDispose(doc);
        }
    }

    internal static List<PdfMatch> RunPdfTextSearch(string localPath, string query, int startPage, int endPage, int maxMatches) {
        if (String.IsNullOrWhiteSpace(query)) throw new InvalidOperationException("Suchbegriff (query) fehlt.");
        var matches = new List<PdfMatch>();
        object doc = null;
        try {
            doc = OpenPdfDoc(localPath);
            int totalPages = GetPdfPageCount(doc);
            int start = startPage > 0 ? FirstPage(startPage, totalPages) : 1;
            int end = endPage > 0 ? Math.Min(endPage, totalPages) : totalPages;
            var tsType = RequirePdfNetType("pdftron.PDF.TextSearch");
            var hlType = RequirePdfNetType("pdftron.PDF.Highlights");
            object ts = null;
            object hl = null;
            try {
                ts = Activator.CreateInstance(tsType);
                hl = Activator.CreateInstance(hlType);
                var beginMethod = tsType.GetMethods(InstPublic).FirstOrDefault(m => m.Name == "Begin" && m.GetParameters().Length == 5);
                var runMethod = tsType.GetMethods(InstPublic).FirstOrDefault(m => m.Name == "Run" && m.GetParameters().Length == 4);
                var hlBegin = hlType.GetMethod("Begin", new[] { doc.GetType() });
                var hlHasNext = hlType.GetMethod("HasNext", Type.EmptyTypes);
                var hlNext = hlType.GetMethod("Next", Type.EmptyTypes);
                var hlGetQuads = hlType.GetMethod("GetCurrentQuads", Type.EmptyTypes);
                var hlGetPage = hlType.GetMethod("GetCurrentPageNumber", Type.EmptyTypes);
                if (beginMethod == null || runMethod == null || hlBegin == null || hlHasNext == null || hlNext == null || hlGetQuads == null)
                    throw new InvalidOperationException("PDFTron TextSearch/Highlights-Methoden nicht gefunden.");
                object modeArg = beginMethod.GetParameters()[2].ParameterType.IsEnum
                    ? Enum.ToObject(beginMethod.GetParameters()[2].ParameterType, 96)
                    : (object)96u;
                if (beginMethod.GetParameters()[2].ParameterType == typeof(int)) modeArg = 96;
                beginMethod.Invoke(ts, new object[] { doc, query, modeArg, start, end });
                int iterations = 0;
                while (matches.Count < maxMatches && iterations < MaxSearchIterations) {
                    iterations++;
                    var runArgs = new object[] { 0, "", "", hl };
                    object codeObj = runMethod.Invoke(ts, runArgs);
                    string codeName = codeObj == null ? "" : codeObj.ToString();
                    if (codeName.IndexOf("e_done", StringComparison.OrdinalIgnoreCase) >= 0) break;
                    if (codeName.IndexOf("e_found", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int pageNum = Convert.ToInt32(runArgs[0], System.Globalization.CultureInfo.InvariantCulture);
                    var m = new PdfMatch {
                        Page = pageNum,
                        MatchText = Convert.ToString(runArgs[1], System.Globalization.CultureInfo.InvariantCulture) ?? "",
                        Ambient = Convert.ToString(runArgs[2], System.Globalization.CultureInfo.InvariantCulture) ?? ""
                    };
                    hlBegin.Invoke(hl, new object[] { doc });
                    while ((bool)hlHasNext.Invoke(hl, null)) {
                        int qPage = hlGetPage != null
                            ? Convert.ToInt32(hlGetPage.Invoke(hl, null), System.Globalization.CultureInfo.InvariantCulture)
                            : pageNum;
                        var raw = hlGetQuads.Invoke(hl, null) as double[];
                        if (raw != null) {
                            for (int i = 0; i + 7 < raw.Length; i += 8) {
                                double minX = Math.Min(Math.Min(raw[i], raw[i + 2]), Math.Min(raw[i + 4], raw[i + 6]));
                                double maxX = Math.Max(Math.Max(raw[i], raw[i + 2]), Math.Max(raw[i + 4], raw[i + 6]));
                                double minY = Math.Min(Math.Min(raw[i + 1], raw[i + 3]), Math.Min(raw[i + 5], raw[i + 7]));
                                double maxY = Math.Max(Math.Max(raw[i + 1], raw[i + 3]), Math.Max(raw[i + 5], raw[i + 7]));
                                m.Quads.Add(new QuadBox { Page = qPage, X1 = minX, Y1 = minY, X2 = maxX, Y2 = maxY });
                            }
                        }
                        hlNext.Invoke(hl, null);
                    }
                    matches.Add(m);
                }
            } finally {
                SafeDispose(hl);
                SafeDispose(ts);
            }
        } finally {
            SafeDispose(doc);
        }
        return matches;
    }

    public static void PdfSearchText(Project project, XmlElement command, XmlElement result) {
        var r = CitaviReadAndInspect.FindRef(project, command.GetAttribute("id"));
        var loc = CitaviReadAndInspect.FindLocation(r, command.GetAttribute("locationId"));
        bool allowLinked = String.Equals(command.GetAttribute("allowLinked"), "true", StringComparison.Ordinal);
        string localPath = CitaviReadAndInspect.ResolveLocalAttachmentPath(project, loc, allowLinked, true);
        if (String.IsNullOrEmpty(localPath))
            throw new FileNotFoundException("PDF ist lokal/im Cache nicht vorhanden.");
        string query = command.GetAttribute("query") ?? "";
        int start = ParsePositiveInt(command.GetAttribute("startPage"), 0, "startPage", true);
        int end = ParsePositiveInt(command.GetAttribute("endPage"), 0, "endPage", true);
        int limit = CitaviReadAndInspect.ParseLimit(command.GetAttribute("limit"), 20, MaxSearchMatches);
        var matches = RunPdfTextSearch(localPath, query, start, end, limit);
        result.SetAttribute("referenceId", r.Id.ToString());
        result.SetAttribute("locationId", loc.Id.ToString());
        result.SetAttribute("matchCount", matches.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var doc = result.OwnerDocument;
        for (int idx = 0; idx < matches.Count; idx++) {
            var m = matches[idx];
            var el = doc.CreateElement("match");
            el.SetAttribute("index", idx.ToString(System.Globalization.CultureInfo.InvariantCulture));
            el.SetAttribute("page", m.Page.ToString(System.Globalization.CultureInfo.InvariantCulture));
            el.SetAttribute("quads", FormatQuads(m.Quads));
            CitaviReadAndInspect.AppendScalarChild(el, "text", m.MatchText);
            CitaviReadAndInspect.AppendScalarChild(el, "ambient", m.Ambient);
            result.AppendChild(el);
        }
    }

    // --- 2. Annotation / Quad Helpers (P1-4, P1-5, P2-8) ---

    internal static string FormatQuads(List<QuadBox> quads) {
        return String.Join(";", quads.Select(q =>
            String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0}:{1:0.###},{2:0.###},{3:0.###},{4:0.###}", q.Page, q.X1, q.Y1, q.X2, q.Y2)).ToArray());
    }

    internal static List<QuadBox> ParseQuads(string raw, int defaultPage) {
        var list = new List<QuadBox>();
        if (String.IsNullOrWhiteSpace(raw)) return list;
        string[] parts = raw.Split(';');
        if (parts.Length > 200) throw new InvalidOperationException("Hoechstens 200 Quads pro Markierung erlaubt.");
        foreach (string part in parts) {
            string p = part.Trim();
            if (p.Length == 0) continue;
            int page = defaultPage;
            string coords = p;
            int colon = p.IndexOf(':');
            if (colon > 0) {
                if (!Int32.TryParse(p.Substring(0, colon), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out page) || page < 1)
                    throw new InvalidOperationException("Ungueltige Quad-Seite: " + p);
                coords = p.Substring(colon + 1);
            }
            if (page < 1) throw new InvalidOperationException("Quad-Seite muss >= 1 sein.");
            var nums = coords.Split(',');
            if (nums.Length != 4) throw new InvalidOperationException("Quad benoetigt 4 Koordinaten (x1,y1,x2,y2): " + p);
            double x1, y1, x2, y2;
            if (!Double.TryParse(nums[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x1) ||
                !Double.TryParse(nums[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y1) ||
                !Double.TryParse(nums[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x2) ||
                !Double.TryParse(nums[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y2))
                throw new InvalidOperationException("Ungueltige Quad-Koordinaten: " + p);
            // P2-8: Reject NaN, Infinity, inverted or degenerate boxes.
            if (Double.IsNaN(x1) || Double.IsInfinity(x1) || Double.IsNaN(y1) || Double.IsInfinity(y1) ||
                Double.IsNaN(x2) || Double.IsInfinity(x2) || Double.IsNaN(y2) || Double.IsInfinity(y2))
                throw new InvalidOperationException("Quad-Koordinaten muessen endliche Zahlen sein (kein NaN/Infinity): " + p);
            if (x1 >= x2 || y1 >= y2 || x1 < -10000 || y1 < -10000 || x2 > 100000 || y2 > 100000)
                throw new InvalidOperationException("Ungueltige Quad-Box (x1<x2 und y1<y2 erforderlich): " + p);
            list.Add(new QuadBox { Page = page, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2 });
        }
        return list;
    }

    internal static System.Drawing.Color ParseHighlightColor(string name) {
        string n = (name ?? "").Trim().ToLowerInvariant();
        if (n == "" || n == "yellow" || n == "gelb") return System.Drawing.Color.FromArgb(255, 255, 224, 102);
        if (n == "red" || n == "rot") return System.Drawing.Color.FromArgb(255, 255, 138, 128);
        if (n == "blue" || n == "blau") return System.Drawing.Color.FromArgb(255, 130, 177, 255);
        if (n == "green" || n == "gruen") return System.Drawing.Color.FromArgb(255, 165, 214, 167);
        if (n == "orange") return System.Drawing.Color.FromArgb(255, 255, 204, 128);
        if (n.StartsWith("#", StringComparison.Ordinal) && n.Length == 7 &&
            System.Text.RegularExpressions.Regex.IsMatch(n.Substring(1), @"\A[0-9a-f]{6}\z")) {
            int rgb = Convert.ToInt32(n.Substring(1), 16);
            return System.Drawing.Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }
        throw new InvalidOperationException("Unbekannte Markierungsfarbe: " + name);
    }

    static bool RemoveAnnotationChecked(Location location, object ann, string annId = null) {
        if (location == null) return true;
        object annsCol = CitaviReadAndInspect.GetProp(location, "Annotations");
        if (annsCol == null) return ann == null && String.IsNullOrEmpty(annId);
        object target = ann;
        if (target == null && !String.IsNullOrEmpty(annId)) {
            var enumerable = annsCol as System.Collections.IEnumerable;
            if (enumerable != null) {
                foreach (object item in enumerable) {
                    if (String.Equals(CitaviReadAndInspect.GetGuidStr(item), annId, StringComparison.OrdinalIgnoreCase)) {
                        target = item;
                        break;
                    }
                }
            }
        }
        if (target == null) return true;
        var contains = annsCol.GetType().GetMethod("Contains", new[] { target.GetType() });
        if (contains != null && !(bool)contains.Invoke(annsCol, new object[] { target })) return true;
        var rem = annsCol.GetType().GetMethod("Remove", new[] { target.GetType() });
        if (rem == null) return false;
        object ret = rem.Invoke(annsCol, new object[] { target });
        if (ret is bool && !(bool)ret) return false;
        if (contains != null && (bool)contains.Invoke(annsCol, new object[] { target })) return false;
        if (!String.IsNullOrEmpty(annId)) {
            var enumerable = annsCol as System.Collections.IEnumerable;
            if (enumerable != null) {
                foreach (object item in enumerable) {
                    if (String.Equals(CitaviReadAndInspect.GetGuidStr(item), annId, StringComparison.OrdinalIgnoreCase)) return false;
                }
            }
        }
        return true;
    }

    static bool RemoveEntityLinkChecked(Project project, EntityLink link, string linkId) {
        if (project == null) return true;
        EntityLink target = link;
        if (target == null && !String.IsNullOrEmpty(linkId)) {
            target = project.EntityLinks.FirstOrDefault(l => String.Equals(l.Id.ToString(), linkId, StringComparison.OrdinalIgnoreCase));
        }
        if (target != null && project.EntityLinks.Contains(target)) {
            project.EntityLinks.Remove(target);
            if (project.EntityLinks.Contains(target)) return false;
        }
        if (!String.IsNullOrEmpty(linkId)) {
            var leftover = project.EntityLinks.FirstOrDefault(l => String.Equals(l.Id.ToString(), linkId, StringComparison.OrdinalIgnoreCase));
            if (leftover != null) {
                project.EntityLinks.Remove(leftover);
                if (project.EntityLinks.Contains(leftover)) return false;
            }
        }
        return true;
    }

    // P1-4: Honest rollback returning bool; never silently swallows exceptions.
    static bool RollbackAnnotationAndLink(Project project, Location location, object ann, EntityLink link, string annId = null, string linkId = null) {
        bool ok = true;
        if (link != null || !String.IsNullOrEmpty(linkId)) {
            try {
                if (!RemoveEntityLinkChecked(project, link, linkId)) ok = false;
            } catch {
                ok = false;
            }
        }
        if ((ann != null || !String.IsNullOrEmpty(annId)) && location != null) {
            try {
                if (!RemoveAnnotationChecked(location, ann, annId)) ok = false;
            } catch {
                ok = false;
            }
        }
        return ok;
    }

    // P1-4 & P1-5: Pre-capture ann & link IDs BEFORE Add and wrap BOTH Adds inside try/catch
    // so even collection-notification exceptions during Add leave zero orphan annotations or links!
    static object CreateAnnotationAndLink(Project project, Location location, KnowledgeItem ki, List<QuadBox> quads, System.Drawing.Color color, Action guard, out string annotationId, out string linkId, out object createdAnnotation, out EntityLink createdLink, out bool localRollbackFailed) {
        localRollbackFailed = false;
        createdAnnotation = null;
        createdLink = null;
        annotationId = "";
        linkId = "";
        if (quads == null || quads.Count == 0) throw new InvalidOperationException("Mindestens ein Quad fuer PDF-Markierung erforderlich.");
        var annType = CitaviReadAndInspect.FindLoadedType("SwissAcademic.Citavi.Annotation");
        if (annType == null) throw new InvalidOperationException("Citavi Annotation-Typ nicht im SDK gefunden.");
        var quadsProp = annType.GetProperty("Quads", InstPublic);
        var quadType = quadsProp == null ? null : quadsProp.PropertyType.GetGenericArguments().FirstOrDefault();
        if (quadType == null) throw new InvalidOperationException("Elementtyp von Annotation.Quads nicht im SDK gefunden.");
        var quadListType = typeof(List<>).MakeGenericType(quadType);
        object quadList = Activator.CreateInstance(quadListType);
        var addQuad = quadListType.GetMethod("Add", new[] { quadType });
        var ctor6 = quadType.GetConstructor(new[] { typeof(int), typeof(bool), typeof(double), typeof(double), typeof(double), typeof(double) });
        var ctor5 = quadType.GetConstructor(new[] { typeof(int), typeof(double), typeof(double), typeof(double), typeof(double) });
        if (ctor6 == null && ctor5 == null) throw new InvalidOperationException("Citavi Quad-Konstruktor nicht gefunden.");
        foreach (var q in quads) {
            object qObj = ctor6 != null
                ? ctor6.Invoke(new object[] { q.Page, false, q.X1, q.Y1, q.X2, q.Y2 })
                : ctor5.Invoke(new object[] { q.Page, q.X1, q.Y1, q.X2, q.Y2 });
            addQuad.Invoke(quadList, new object[] { qObj });
        }
        guard();
        object ann = Activator.CreateInstance(annType, new object[] { location });
        quadsProp.SetValue(ann, quadList, null);
        CitaviReadAndInspect.SetProp(ann, "OriginalColor", color);
        CitaviReadAndInspect.SetProp(ann, "Visible", true);
        object annsCol = CitaviReadAndInspect.GetProp(location, "Annotations");
        if (annsCol == null) throw new InvalidOperationException("Location.Annotations nicht gefunden.");
        var addAnn = annsCol.GetType().GetMethod("Add", new[] { annType });
        if (addAnn == null) throw new InvalidOperationException("Location.Annotations.Add nicht gefunden.");
        string preAnnId = CitaviReadAndInspect.GetGuidStr(ann);
        EntityLink link = null;
        string preLinkId = "";
        try {
            guard();
            object addedAnn = addAnn.Invoke(annsCol, new object[] { ann });
            if (addedAnn != null) ann = addedAnn;
            string postAnnId = CitaviReadAndInspect.GetGuidStr(ann);
            if (!String.IsNullOrEmpty(postAnnId)) preAnnId = postAnnId;
            createdAnnotation = ann;
            annotationId = preAnnId;
            guard();
            link = new EntityLink(project);
            link.Source = ki;
            CitaviReadAndInspect.RequireSetProp(link, "Target", ann, "EntityLink");
            link.Indication = EntityLink.PdfKnowledgeItemIndication;
            preLinkId = link.Id.ToString();
            project.EntityLinks.Add(link);
            createdLink = link;
            linkId = preLinkId;
            return ann;
        } catch {
            // Clean up BOTH link (by ref & ID) and annotation (by ref & ID) even if Add threw after inserting!
            bool linkRemoved = true;
            try { linkRemoved = RemoveEntityLinkChecked(project, link, preLinkId); } catch { linkRemoved = false; }
            bool annRemoved = true;
            try { annRemoved = RemoveAnnotationChecked(location, ann, preAnnId); } catch { annRemoved = false; }
            if (!linkRemoved || !annRemoved) localRollbackFailed = true;
            createdLink = null;
            linkId = "";
            createdAnnotation = null;
            annotationId = "";
            throw;
        }
    }

    // --- 3. Pure Dry-Run Validators (P2-1: callable from WritePlans.Prepare AND Execute) ---

    static string NormalizeForDup(string s) {
        return String.Join(" ", (s ?? "").Normalize(NormalizationForm.FormKC).Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
    }

    static QuotationType ParseQuotationType(string raw) {
        if (String.IsNullOrWhiteSpace(raw)) return QuotationType.DirectQuotation;
        string s = raw.Trim();
        if (Char.IsDigit(s[0]) || !Enum.GetNames(typeof(QuotationType)).Any(n => String.Equals(n, s, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Unbekannter quotationType: " + raw);
        QuotationType qt = (QuotationType)Enum.Parse(typeof(QuotationType), s, true);
        if (!Enum.IsDefined(typeof(QuotationType), qt))
            throw new InvalidOperationException("Undefinierter quotationType: " + raw);
        return qt;
    }

    // P2-3: Require SetProp==true AND exact "Manual" readback.
    static void SetCoreStatementManual(KnowledgeItem ki, string coreStatement) {
        CitaviReadAndInspect.RequireSetProp(ki, "CoreStatementUpdateType", UpdateType.Manual, "KnowledgeItem");
        ki.CoreStatement = coreStatement;
        CitaviReadAndInspect.RequireSetProp(ki, "CoreStatementUpdateType", UpdateType.Manual, "KnowledgeItem");
        string mode = CitaviReadAndInspect.GetStr(ki, "CoreStatementUpdateType");
        if (!String.Equals(mode, "Manual", StringComparison.Ordinal))
            throw new InvalidOperationException("CoreStatementUpdateType konnte nicht auf Manual gesetzt werden (gelesen: '" + mode + "').");
    }

    static void SetPageRange(KnowledgeItem ki, string pageRange) {
        ki.PageRange = ki.PageRange.Update(pageRange ?? ""); // keeps the numbering type (page, margin number, column)
    }

    // P1-10 & P1-3 (10.1-rc5): Require readable PDF & SHA-256 for planned highlights already in Prepare,
    // hash directly from a kernel-pinned read-only handle (FileShare.Read, NO write/delete), and keep that
    // handle held in heldPdfHandles until AFTER the last Annotation + EntityLink is created!
    static List<QuadBox> ResolveHighlightQuads(Project project, Location loc, XmlElement hlEl, bool allowLinked, bool freezeIntoPlan = false, bool requirePdfHash = false, List<IDisposable> heldPdfHandles = null) {
        if (loc.Address == null) throw new InvalidOperationException("Location fuer PDF-Markierung hat keine Adresse.");
        string storage = CitaviReadAndInspect.ClassifyStorage(CitaviReadAndInspect.GetStr(loc.Address, "LinkedResourceType"));
        if (storage == "url") throw new InvalidOperationException("PDF-Markierung auf Web-URL (RemoteUri) nicht erlaubt.");
        string localPath = CitaviReadAndInspect.ResolveLocalAttachmentPath(project, loc, allowLinked, true);
        string expectedPdfSha = (hlEl.GetAttribute("expectedPdfSha256") ?? "").Trim();
        if (!String.IsNullOrEmpty(expectedPdfSha) && !System.Text.RegularExpressions.Regex.IsMatch(expectedPdfSha, @"\A[a-f0-9]{64}\z"))
            throw new InvalidOperationException("Ungueltiges expectedPdfSha256-Format fuer Highlight.");
        if (requirePdfHash && String.IsNullOrEmpty(localPath))
            throw new FileNotFoundException("PDF fuer geplanten Highlight-Auftrag ist lokal/im Cache nicht lesbar (expectedPdfSha256 erforderlich).");
        string actualPdfSha = "";
        CitaviReadAndInspect.PinnedSafeFileStream pinnedPdf = null;
        try {
            if (!String.IsNullOrEmpty(localPath) && (requirePdfHash || !String.IsNullOrEmpty(expectedPdfSha) || File.Exists(localPath))) {
                pinnedPdf = CitaviReadAndInspect.OpenSafeLocalFileRead(localPath, null, false);
                using (var sha = System.Security.Cryptography.SHA256.Create()) {
                    actualPdfSha = BitConverter.ToString(sha.ComputeHash(pinnedPdf.Stream)).Replace("-", "").ToLowerInvariant();
                }
            }
            if (requirePdfHash && String.IsNullOrEmpty(actualPdfSha))
                throw new InvalidOperationException("SHA-256 der Highlight-PDF konnte nicht berechnet werden.");
            if (!freezeIntoPlan && requirePdfHash && String.IsNullOrEmpty(expectedPdfSha))
                throw new InvalidOperationException("Geplanter Highlight-Auftrag enthaelt kein gebundenes expectedPdfSha256.");
            if (!String.IsNullOrEmpty(expectedPdfSha)) {
                if (String.IsNullOrEmpty(actualPdfSha) || !String.Equals(actualPdfSha, expectedPdfSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("PDF-Datei fuer Highlight weicht vom im Plan gebundenen SHA-256 ab (expectedPdfSha256).");
            }
            int page = ParsePositiveInt(hlEl.GetAttribute("page"), 0, "page", true);
            string quadsAttr = hlEl.GetAttribute("quads") ?? "";
            List<QuadBox> resolved;
            if (!String.IsNullOrWhiteSpace(quadsAttr)) {
                resolved = ParseQuads(quadsAttr, page);
                if (!String.IsNullOrEmpty(localPath)) {
                    int pageCount = TryReadPdfPageCount(localPath);
                    if (pageCount > 0) {
                        foreach (var q in resolved) {
                            if (q.Page > pageCount)
                                throw new InvalidOperationException("Quad-Seite " + q.Page + " ueberschreitet PDF-Seitenzahl (" + pageCount + ").");
                        }
                    }
                }
            } else {
                string searchText = hlEl.GetAttribute("searchText") ?? "";
                if (String.IsNullOrWhiteSpace(searchText))
                    throw new InvalidOperationException("Highlight benoetigt entweder quads oder searchText.");
                if (String.IsNullOrEmpty(localPath))
                    throw new FileNotFoundException("PDF fuer Highlight-Suche lokal/im Cache nicht vorhanden.");
                int matchIndex = ParsePositiveInt(hlEl.GetAttribute("matchIndex"), 0, "matchIndex", true);
                var matches = RunPdfTextSearch(localPath, searchText, page, page, Math.Max(matchIndex + 2, 10));
                if (matches.Count == 0) throw new InvalidOperationException("Highlight-Suchtext im PDF nicht gefunden.");
                if (!hlEl.HasAttribute("matchIndex") && matches.Count > 1)
                    throw new InvalidOperationException("Highlight-Suchtext im PDF mehrdeutig (" + matches.Count + " Treffer); explizite quads oder matchIndex angeben.");
                if (matchIndex >= matches.Count) throw new InvalidOperationException("matchIndex ausserhalb der PDF-Trefferanzahl.");
                resolved = matches[matchIndex].Quads;
            }
            if (resolved.Count == 0) throw new InvalidOperationException("Keine Quads fuer PDF-Markierung aufgeloest.");
            // P1-10 & P1-3: Freeze resolved quads and PDF SHA-256 into the plan element during Prepare so Apply never drifts!
            if (freezeIntoPlan) {
                hlEl.SetAttribute("quads", FormatQuads(resolved));
                if (hlEl.HasAttribute("searchText")) hlEl.RemoveAttribute("searchText");
                if (hlEl.HasAttribute("matchIndex")) hlEl.RemoveAttribute("matchIndex");
                if (!String.IsNullOrEmpty(actualPdfSha)) hlEl.SetAttribute("expectedPdfSha256", actualPdfSha);
            }
            if (pinnedPdf != null && heldPdfHandles != null) {
                heldPdfHandles.Add(pinnedPdf);
                pinnedPdf = null; // ownership transferred to caller until AFTER last annotation!
            }
            return resolved;
        } finally {
            if (pinnedPdf != null) { try { pinnedPdf.Dispose(); } catch { } }
        }
    }

    internal static List<CreateItemSpec> ValidateCreateSpecs(Project project, XmlElement command, int maxAffected, bool freezePlan = false, bool requirePdfHash = false, List<IDisposable> heldPdfHandles = null) {
        var itemNodes = command.SelectNodes("item").Cast<XmlElement>().ToArray();
        int cap = Math.Min(MaxKnowledgeItemsPerPlan, Math.Max(1, maxAffected));
        if (itemNodes.Length < 1 || itemNodes.Length > cap)
            throw new InvalidOperationException("create-knowledge-item erfordert 1 bis " + cap + " Elemente.");
        var specs = new List<CreateItemSpec>();
        var distinctRefs = new HashSet<string>(StringComparer.Ordinal);
        var intraPlanKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var el in itemNodes) {
            CheckElementSchema(el, AllowedItemAttributes, AllowedItemChildren, "item");
            string kind = (el.GetAttribute("kind") ?? "quotation").Trim();
            if (kind != "quotation" && kind != "thought") throw new InvalidOperationException("Unbekannter Wissenselement-Typ: " + kind);
            var spec = new CreateItemSpec { Kind = kind };
            if (kind == "quotation") {
                spec.Reference = CitaviReadAndInspect.FindRef(project, el.GetAttribute("referenceId"));
                distinctRefs.Add(spec.Reference.Id.ToString());
                spec.QuotationType = ParseQuotationType(el.GetAttribute("quotationType"));
            }
            if (kind == "thought" && (el.GetAttribute("referenceId") != "" || el.GetAttribute("quotationType") != ""))
                throw new InvalidOperationException("Gedanken gehoeren zu keinem Titel (referenceId, quotationType).");
            if (el.SelectNodes("coreStatement").Count > 1 || el.SelectNodes("text").Count > 1 || el.SelectNodes("highlight").Count > 1)
                throw new InvalidOperationException("Mehrdeutige Kindelemente in item.");
            var csNode = el["coreStatement"];
            var txNode = el["text"];
            spec.CoreStatement = csNode == null ? "" : CitaviMacro.ReadScalar(csNode);
            spec.Text = txNode == null ? "" : CitaviMacro.ReadScalar(txNode);
            if (!String.IsNullOrEmpty(spec.CoreStatement)) CitaviMacro.ValidateValue(spec.CoreStatement, "coreStatement");
            if (!String.IsNullOrEmpty(spec.Text)) CitaviMacro.ValidateValue(spec.Text, "text");
            if (String.IsNullOrEmpty(spec.CoreStatement) && String.IsNullOrEmpty(spec.Text))
                throw new InvalidOperationException("Mindestens coreStatement oder text erforderlich.");
            spec.PageRange = el.GetAttribute("pageRange") ?? "";
            if (!String.IsNullOrEmpty(spec.PageRange)) CitaviMacro.ValidateValue(spec.PageRange, "pageRange");
            if (kind == "thought" && !String.IsNullOrEmpty(spec.PageRange)) throw new InvalidOperationException("Gedanken gehoeren zu keinem Titel und haben keine Seitenangabe (pageRange).");
            spec.AllowDuplicate = String.Equals(el.GetAttribute("allowDuplicate"), "true", StringComparison.Ordinal);
            if (kind == "quotation" && !spec.AllowDuplicate && !String.IsNullOrEmpty(spec.Text)) {
                string normNew = NormalizeForDup(spec.Text);
                string dupKey = spec.Reference.Id + "|" + spec.PageRange + "|" + normNew;
                if (!intraPlanKeys.Add(dupKey))
                    throw new InvalidOperationException("Doppeltes Wissenselement innerhalb desselben Plans.");
                foreach (var ex in spec.Reference.Quotations) {
                    if (NormalizeForDup(ex.Text) == normNew &&
                        String.Equals(CitaviReadAndInspect.GetStr(ex, "PageRange"), spec.PageRange, StringComparison.Ordinal))
                        throw new InvalidOperationException("Identisches Wissenselement existiert bereits am Titel (allowDuplicate=true fuer bewusste Ausnahme).");
                }
            }
            string[] cids = SplitCsv(el.GetAttribute("categoryIds"));
            string[] kids = SplitCsv(el.GetAttribute("keywordIds"));
            string[] gids = SplitCsv(el.GetAttribute("groupIds"));
            if (cids.Length > MaxTagListPerItem || kids.Length > MaxTagListPerItem || gids.Length > MaxTagListPerItem)
                throw new InvalidOperationException("Kategorie-/Schlagwort-/Gruppenliste ueberschreitet Obergrenze (" + MaxTagListPerItem + ").");
            foreach (string cid in cids) spec.Categories.Add(CitaviReadAndInspect.FindCategory(project, cid));
            foreach (string kid in kids) {
                Guid g;
                if (!Guid.TryParseExact(kid, "D", out g)) throw new InvalidOperationException("Ungueltige keywordId: " + kid);
                var kw = project.Keywords.FirstOrDefault(x => x.Id == g);
                if (kw == null) throw new InvalidOperationException("Schlagwort nicht im Projekt: " + kid);
                spec.Keywords.Add(kw);
            }
            foreach (string gid in gids) {
                Guid g;
                if (!Guid.TryParseExact(gid, "D", out g)) throw new InvalidOperationException("Ungueltige groupId: " + gid);
                var grp = project.Groups.FirstOrDefault(x => x.Id == g);
                if (grp == null) throw new InvalidOperationException("Gruppe nicht im Projekt: " + gid);
                spec.Groups.Add(grp);
            }
            var hlEl = el["highlight"];
            if (hlEl != null) {
                CheckElementSchema(hlEl, AllowedHighlightAttributes, new string[0], "highlight");
                if (kind != "quotation") throw new InvalidOperationException("PDF-Markierung ist nur fuer Titel-Wissenselemente erlaubt.");
                bool allowLinked = String.Equals(hlEl.GetAttribute("allowLinked"), "true", StringComparison.Ordinal) ||
                    String.Equals(el.GetAttribute("allowLinked"), "true", StringComparison.Ordinal);
                spec.HighlightLocation = CitaviReadAndInspect.FindLocation(spec.Reference, hlEl.GetAttribute("locationId"));
                spec.HighlightColor = ParseHighlightColor(hlEl.GetAttribute("color"));
                spec.HighlightQuads = ResolveHighlightQuads(project, spec.HighlightLocation, hlEl, allowLinked, freezePlan, requirePdfHash, heldPdfHandles);
            }
            specs.Add(spec);
        }
        if (distinctRefs.Count > maxAffected)
            throw new InvalidOperationException("create-knowledge-item ueberschreitet Obergrenze betroffener Titel (" + maxAffected + ").");
        return specs;
    }

    // P0-3: KnowledgeItem.Text setter in Citavi 7 clears RTF/HTML formatting.
    // Check TextSourceTextFormat and TextComplexity directly (never invoking converting TextRtf/TextHtml getters)
    // and reject fail-closed unless the item is genuinely plain Text with PureText complexity.
    static void RequirePlainTextKnowledgeItem(KnowledgeItem ki, string id) {
        string fmt = CitaviReadAndInspect.GetStr(ki, "TextSourceTextFormat");
        string comp = CitaviReadAndInspect.GetStr(ki, "TextComplexity");
        bool isPlainFmt = String.Equals(fmt, "Text", StringComparison.OrdinalIgnoreCase) ||
            String.Equals(fmt, "0", StringComparison.Ordinal);
        bool isPureComp = String.Equals(comp, "PureText", StringComparison.OrdinalIgnoreCase) ||
            String.Equals(comp, "0", StringComparison.Ordinal);
        if (!isPlainFmt || !isPureComp)
            throw new InvalidOperationException("Textaenderung an formatiertem Wissenselement (RTF/HTML, Format=" + fmt + ", Complexity=" + comp + ") abgelehnt, um Formatierungsverlust bei Update/Rollback/Undo zu verhindern (" + id + ").");
    }

    internal static List<UpdateItemSpec> ValidateUpdateSpecs(Project project, XmlElement command, int maxAffected, bool restoringMode) {
        var nodes = command.SelectNodes("update").Cast<XmlElement>().ToArray();
        int cap = Math.Min(MaxKnowledgeItemsPerPlan, Math.Max(1, maxAffected));
        if (nodes.Length < 1 || nodes.Length > cap)
            throw new InvalidOperationException("update-knowledge-item erfordert 1 bis " + cap + " Aenderungen.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var distinctRefs = new HashSet<string>(StringComparer.Ordinal);
        var ops = new List<UpdateItemSpec>();
        foreach (var el in nodes) {
            CheckElementSchema(el, AllowedUpdateAttributes, AllowedUpdateChildren, "update");
            if (!restoringMode && el.HasAttribute("restoreCoreStatementUpdateType"))
                throw new InvalidOperationException("restoreCoreStatementUpdateType ist nur fuer undo-knowledge erlaubt.");
            string id = el.GetAttribute("id");
            if (!seen.Add(id)) throw new InvalidOperationException("Doppelte Wissenselement-ID im Auftrag: " + id);
            var ki = CitaviReadAndInspect.FindKnowledgeItem(project, id);
            if (ki.Reference != null) distinctRefs.Add(ki.Reference.Id.ToString());
            var op = new UpdateItemSpec {
                Item = ki,
                BeforeText = ki.Text ?? "",
                BeforeCore = ki.CoreStatement ?? "",
                BeforePageRange = CitaviReadAndInspect.GetStr(ki, "PageRange"),
                BeforeUpdateType = CitaviReadAndInspect.GetStr(ki, "CoreStatementUpdateType")
            };
            op.AfterText = op.BeforeText;
            op.AfterCore = op.BeforeCore;
            op.AfterPageRange = op.BeforePageRange;
            op.AfterUpdateType = op.BeforeUpdateType;
            var expText = el["expectedText"];
            var newText = el["text"];
            if (newText != null) {
                RequirePlainTextKnowledgeItem(ki, id);
                if (expText == null) throw new InvalidOperationException("expectedText fehlt fuer text-Aenderung.");
                if (CitaviMacro.ReadScalar(expText) != op.BeforeText) throw new InvalidOperationException("ALTWERTKONFLIKT: KnowledgeItem.Text (" + id + ").");
                op.ChangeText = true;
                op.AfterText = CitaviMacro.ReadScalar(newText);
                CitaviMacro.ValidateValue(op.AfterText, "text");
            }
            var expCore = el["expectedCoreStatement"];
            var newCore = el["coreStatement"];
            if (newCore != null) {
                if (expCore == null) throw new InvalidOperationException("expectedCoreStatement fehlt fuer coreStatement-Aenderung.");
                if (CitaviMacro.ReadScalar(expCore) != op.BeforeCore) throw new InvalidOperationException("ALTWERTKONFLIKT: KnowledgeItem.CoreStatement (" + id + ").");
                string expMode = el.GetAttribute("expectedCoreStatementUpdateType");
                if (restoringMode && String.IsNullOrEmpty(expMode))
                    throw new InvalidOperationException("expectedCoreStatementUpdateType fehlt fuer undo-knowledge (" + id + ").");
                if (!String.IsNullOrEmpty(expMode) && expMode != op.BeforeUpdateType)
                    throw new InvalidOperationException("ALTWERTKONFLIKT: CoreStatementUpdateType (" + id + ").");
                op.ChangeCore = true;
                op.AfterCore = CitaviMacro.ReadScalar(newCore);
                CitaviMacro.ValidateValue(op.AfterCore, "coreStatement");
                if (restoringMode && el.HasAttribute("restoreCoreStatementUpdateType")) {
                    string rm = el.GetAttribute("restoreCoreStatementUpdateType");
                    if (rm != "Automatic" && rm != "Manual") throw new InvalidOperationException("Ungueltiger restoreCoreStatementUpdateType.");
                    op.AfterUpdateType = rm;
                } else {
                    op.AfterUpdateType = "Manual";
                }
            }
            var expPage = el["expectedPageRange"];
            var newPage = el["pageRange"];
            if (newPage != null) {
                if (expPage == null) throw new InvalidOperationException("expectedPageRange fehlt fuer pageRange-Aenderung.");
                if (CitaviMacro.ReadScalar(expPage) != op.BeforePageRange) throw new InvalidOperationException("ALTWERTKONFLIKT: KnowledgeItem.PageRange (" + id + ").");
                op.ChangePageRange = true;
                op.AfterPageRange = CitaviMacro.ReadScalar(newPage);
                if (!String.IsNullOrEmpty(op.AfterPageRange)) CitaviMacro.ValidateValue(op.AfterPageRange, "pageRange");
            }
            if (!op.ChangeText && !op.ChangeCore && !op.ChangePageRange)
                throw new InvalidOperationException("Mindestens ein Zielfeld (text, coreStatement, pageRange) erforderlich.");
            ops.Add(op);
        }
        if (distinctRefs.Count > maxAffected)
            throw new InvalidOperationException("update-knowledge-item ueberschreitet Obergrenze betroffener Titel (" + maxAffected + ").");
        return ops;
    }

    internal static List<AddHighlightSpec> ValidateHighlightSpecs(Project project, XmlElement command, int maxAffected, bool freezePlan = false, bool requirePdfHash = false, List<IDisposable> heldPdfHandles = null) {
        var nodes = command.SelectNodes("highlight").Cast<XmlElement>().ToArray();
        int cap = Math.Min(MaxKnowledgeItemsPerPlan, Math.Max(1, maxAffected));
        if (nodes.Length < 1 || nodes.Length > cap)
            throw new InvalidOperationException("add-pdf-highlight erfordert 1 bis " + cap + " Markierungen.");
        var specs = new List<AddHighlightSpec>();
        var distinctRefs = new HashSet<string>(StringComparer.Ordinal);
        var seenKi = new HashSet<string>(StringComparer.Ordinal);
        foreach (var el in nodes) {
            CheckElementSchema(el, AllowedHighlightAttributes, new string[0], "highlight");
            var ki = CitaviReadAndInspect.FindKnowledgeItem(project, el.GetAttribute("knowledgeItemId"));
            if (ki.Reference == null) throw new InvalidOperationException("Wissenselement hat keinen verknuepften Titel fuer PDF-Markierung.");
            distinctRefs.Add(ki.Reference.Id.ToString());
            var loc = CitaviReadAndInspect.FindLocation(ki.Reference, el.GetAttribute("locationId"));
            bool allowMultiple = String.Equals(el.GetAttribute("allowMultiple"), "true", StringComparison.Ordinal);
            if (!allowMultiple) {
                if (!seenKi.Add(ki.Id.ToString()))
                    throw new InvalidOperationException("Doppelte PDF-Markierung fuer dasselbe Wissenselement im selben Plan.");
                bool exists = project.EntityLinks.Any(l => l.Indication == EntityLink.PdfKnowledgeItemIndication && l.Source == ki);
                if (exists) throw new InvalidOperationException("Wissenselement besitzt bereits eine PDF-Markierung (allowMultiple=true fuer weitere).");
            }
            bool allowLinked = String.Equals(el.GetAttribute("allowLinked"), "true", StringComparison.Ordinal);
            var color = ParseHighlightColor(el.GetAttribute("color"));
            var quads = ResolveHighlightQuads(project, loc, el, allowLinked, freezePlan, requirePdfHash, heldPdfHandles);
            specs.Add(new AddHighlightSpec { Item = ki, Location = loc, Color = color, Quads = quads });
        }
        if (distinctRefs.Count > maxAffected)
            throw new InvalidOperationException("add-pdf-highlight ueberschreitet Obergrenze betroffener Titel (" + maxAffected + ").");
        return specs;
    }

    public static void ValidatePlanCommand(Project project, XmlElement command, int maxAffected, bool freezePlan = false) {
        string op = command.GetAttribute("operation");
        if (op == "create-knowledge-item") {
            // Canonicalize CSV tag lists on plan elements so Prepare & VerifyCheckpointDiff match byte-for-byte (P1-2)
            foreach (XmlElement it in command.SelectNodes("item")) {
                foreach (string attr in new[] { "categoryIds", "keywordIds", "groupIds" }) {
                    if (it.HasAttribute(attr)) it.SetAttribute(attr, String.Join(",", SplitCsv(it.GetAttribute(attr))));
                }
            }
            ValidateCreateSpecs(project, command, maxAffected, freezePlan, true);
        }
        else if (op == "update-knowledge-item") ValidateUpdateSpecs(project, command, maxAffected, false);
        else if (op == "add-pdf-highlight") ValidateHighlightSpecs(project, command, maxAffected, freezePlan, true);
        else throw new InvalidOperationException("Unbekannte Wissens-Planoperation: " + op);
    }

    internal static XmlElement BuildUndoKnowledgeCommand(Project project, XmlElement oldDoc, string projectPath, string requestId, string writePlanSha256) {
        if (oldDoc == null || oldDoc.Name != "knowledgeJournal" || oldDoc.GetAttribute("operation") != "update-knowledge-item" || oldDoc.GetAttribute("state") != "applied")
            throw new InvalidOperationException("Nur erfolgreich angewendete update-knowledge-item-Journale sind ueber undo-knowledge ruecknehmbar (kein Undo von Undo).");
        if (oldDoc.GetAttribute("projectKey") != (project.Key ?? ""))
            throw new InvalidOperationException("Wissensjournal gehoert zu einem anderen Projekt.");
        var undoCmd = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
        undoCmd.LoadXml("<command/>");
        var root = undoCmd.DocumentElement;
        root.SetAttribute("projectPath", projectPath ?? "");
        root.SetAttribute("requestId", requestId ?? "");
        if (!String.IsNullOrEmpty(writePlanSha256)) root.SetAttribute("writePlanSha256", writePlanSha256);
        foreach (XmlElement u in oldDoc.SelectNodes("update")) {
            var rev = undoCmd.CreateElement("update");
            rev.SetAttribute("id", u.GetAttribute("id"));
            if (u["beforeText"] != null && u["afterText"] != null) {
                CitaviReadAndInspect.AppendScalarChild(rev, "expectedText", CitaviMacro.ReadScalar(u["afterText"]));
                CitaviReadAndInspect.AppendScalarChild(rev, "text", CitaviMacro.ReadScalar(u["beforeText"]));
            }
            if (u["beforeCoreStatement"] != null && u["afterCoreStatement"] != null) {
                string jAfterMode = u.GetAttribute("afterCoreStatementUpdateType");
                string jBeforeMode = u.GetAttribute("beforeCoreStatementUpdateType");
                if (jAfterMode != "Manual" && jAfterMode != "Automatic")
                    throw new InvalidOperationException("Wissensjournal hat fehlenden oder ungueltigen afterCoreStatementUpdateType fuer undo-knowledge.");
                if (jBeforeMode != "Manual" && jBeforeMode != "Automatic")
                    throw new InvalidOperationException("Wissensjournal hat fehlenden oder ungueltigen beforeCoreStatementUpdateType fuer undo-knowledge.");
                rev.SetAttribute("expectedCoreStatementUpdateType", jAfterMode);
                rev.SetAttribute("restoreCoreStatementUpdateType", jBeforeMode);
                CitaviReadAndInspect.AppendScalarChild(rev, "expectedCoreStatement", CitaviMacro.ReadScalar(u["afterCoreStatement"]));
                CitaviReadAndInspect.AppendScalarChild(rev, "coreStatement", CitaviMacro.ReadScalar(u["beforeCoreStatement"]));
            }
            if (u["beforePageRange"] != null && u["afterPageRange"] != null) {
                CitaviReadAndInspect.AppendScalarChild(rev, "expectedPageRange", CitaviMacro.ReadScalar(u["afterPageRange"]));
                CitaviReadAndInspect.AppendScalarChild(rev, "pageRange", CitaviMacro.ReadScalar(u["beforePageRange"]));
            }
            root.AppendChild(rev);
        }
        return root;
    }

    // P2-2: Validate stale undo-knowledge already in WritePlans.Prepare before storing any attempt!
    public static void ValidateUndoKnowledge(Project project, string oldJournalPath, int maxAffected) {
        if (!File.Exists(oldJournalPath)) throw new FileNotFoundException("Ursprungs-Wissensjournal fehlt: " + oldJournalPath);
        var oldDoc = CitaviMacro.LoadXml(oldJournalPath).DocumentElement;
        var rev = BuildUndoKnowledgeCommand(project, oldDoc, "", "", "");
        ValidateUpdateSpecs(project, rev, maxAffected, true);
    }

    // --- 4. Planned Write Executors (with Honest In-Run Rollback) ---

    public static void CreateKnowledgeItems(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected = MaxKnowledgeItemsPerPlan) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        CitaviMacro.EnsureNewJournal(journalPath);
        var heldPdfHandles = new List<IDisposable>();
        try {
            var specs = ValidateCreateSpecs(project, command, maxAffected, false, command.HasAttribute("writePlanSha256"), heldPdfHandles);

            var journal = new XmlDocument { XmlResolver = null };
            journal.LoadXml("<knowledgeJournal/>");
            var jRoot = journal.DocumentElement;
            jRoot.SetAttribute("moduleVersion", ModuleVersion);
            jRoot.SetAttribute("operation", "create-knowledge-item");
            jRoot.SetAttribute("projectKey", project.Key ?? "");
            jRoot.SetAttribute("projectPath", command.GetAttribute("projectPath"));
            jRoot.SetAttribute("requestId", command.GetAttribute("requestId"));
            if (command.HasAttribute("writePlanSha256")) jRoot.SetAttribute("writePlanSha256", command.GetAttribute("writePlanSha256"));
            jRoot.SetAttribute("state", "prepared");
            jRoot.SetAttribute("utc", DateTime.UtcNow.ToString("o"));
            CitaviMacro.AtomicSave(journal, journalPath);

            var created = new List<CreatedKnowledgeRecord>();
            bool anyLocalRollbackFailed = false;
            try {
                jRoot.SetAttribute("state", "applying");
                CitaviMacro.AtomicSave(journal, journalPath);
                var replyDoc = result.OwnerDocument;
                foreach (var spec in specs) {
                    guard();
                    KnowledgeItem ki;
                    CreatedKnowledgeRecord rec;
                    if (spec.Kind == "thought") {
                        ki = project.Thoughts.Add(String.IsNullOrEmpty(spec.CoreStatement) ? spec.Text : spec.CoreStatement);
                        rec = new CreatedKnowledgeRecord { Kind = spec.Kind, Reference = null, Item = ki, Location = null };
                        created.Add(rec);
                        if (!String.IsNullOrEmpty(spec.CoreStatement)) SetCoreStatementManual(ki, spec.CoreStatement);
                        if (!String.IsNullOrEmpty(spec.Text)) ki.Text = spec.Text;
                    } else {
                        ki = new KnowledgeItem(spec.Reference, spec.QuotationType);
                        spec.Reference.Quotations.Add(ki);
                        rec = new CreatedKnowledgeRecord { Kind = spec.Kind, Reference = spec.Reference, Item = ki, Location = spec.HighlightLocation };
                        created.Add(rec);
                        if (!String.IsNullOrEmpty(spec.Text)) ki.Text = spec.Text;
                        if (!String.IsNullOrEmpty(spec.CoreStatement)) SetCoreStatementManual(ki, spec.CoreStatement);
                        if (!String.IsNullOrEmpty(spec.PageRange)) SetPageRange(ki, spec.PageRange);
                    }
                    foreach (var c in spec.Categories) ki.Categories.Add(c);
                    foreach (var kw in spec.Keywords) ki.Keywords.Add(kw);
                    foreach (var grp in spec.Groups) ki.Groups.Add(grp);
                    if (spec.HighlightLocation != null) {
                        string annId, linkId;
                        object annObj;
                        EntityLink linkObj;
                        bool localFail = false;
                        try {
                            CreateAnnotationAndLink(project, spec.HighlightLocation, ki, spec.HighlightQuads, spec.HighlightColor, guard, out annId, out linkId, out annObj, out linkObj, out localFail);
                            rec.Annotation = annObj;
                            rec.AnnotationId = annId;
                            rec.Link = linkObj;
                            rec.LinkId = linkId;
                            if (localFail) anyLocalRollbackFailed = true;
                        } catch {
                            if (localFail) anyLocalRollbackFailed = true;
                            throw;
                        }
                    }
                    var je = journal.CreateElement("created");
                    je.SetAttribute("kind", spec.Kind);
                    je.SetAttribute("knowledgeItemId", ki.Id.ToString());
                    if (spec.Reference != null) je.SetAttribute("referenceId", spec.Reference.Id.ToString());
                    je.SetAttribute("coreStatementUpdateType", CitaviReadAndInspect.GetStr(ki, "CoreStatementUpdateType"));
                    je.SetAttribute("applied", "true");
                    if (!String.IsNullOrEmpty(rec.AnnotationId)) {
                        je.SetAttribute("locationId", spec.HighlightLocation.Id.ToString());
                        je.SetAttribute("annotationId", rec.AnnotationId);
                        je.SetAttribute("entityLinkId", rec.LinkId);
                    }
                    jRoot.AppendChild(je);
                    CitaviMacro.AtomicSave(journal, journalPath);

                    var re = replyDoc.CreateElement("created");
                    re.SetAttribute("kind", spec.Kind);
                    re.SetAttribute("knowledgeItemId", ki.Id.ToString());
                    if (spec.Reference != null) re.SetAttribute("referenceId", spec.Reference.Id.ToString());
                    re.SetAttribute("coreStatementUpdateType", CitaviReadAndInspect.GetStr(ki, "CoreStatementUpdateType"));
                    if (!String.IsNullOrEmpty(rec.AnnotationId)) {
                        re.SetAttribute("annotationId", rec.AnnotationId);
                        re.SetAttribute("entityLinkId", rec.LinkId);
                    }
                    result.AppendChild(re);
                }
                jRoot.SetAttribute("state", "applied");
                CitaviMacro.AtomicSave(journal, journalPath);
                result.SetAttribute("createdCount", created.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                result.SetAttribute("journal", journalPath);
            } catch (Exception ex) {
                bool rolledBackAll = !anyLocalRollbackFailed;
                for (int i = created.Count - 1; i >= 0; i--) {
                    var rec = created[i];
                    if (!RollbackAnnotationAndLink(project, rec.Location, rec.Annotation, rec.Link)) rolledBackAll = false;
                    try {
                        if (rec.Kind == "thought") {
                            project.Thoughts.Remove(rec.Item);
                            if (project.Thoughts.Contains(rec.Item)) rolledBackAll = false;
                        } else if (rec.Reference != null) {
                            rec.Reference.Quotations.Remove(rec.Item);
                            if (rec.Reference.Quotations.Contains(rec.Item)) rolledBackAll = false;
                        }
                    } catch {
                        rolledBackAll = false;
                    }
                }
                jRoot.SetAttribute("state", rolledBackAll ? "rolled-back" : "rollback-incomplete");
                jRoot.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
                CitaviMacro.AtomicSave(journal, journalPath);
                throw;
            }
        } finally {
            for (int h = heldPdfHandles.Count - 1; h >= 0; h--) { try { heldPdfHandles[h].Dispose(); } catch { } }
        }
    }

    public static void UpdateKnowledgeItems(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, bool restoringMode = false, int maxAffected = MaxKnowledgeItemsPerPlan, string reversesRequestId = null) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        CitaviMacro.EnsureNewJournal(journalPath);
        var ops = ValidateUpdateSpecs(project, command, maxAffected, restoringMode);

        var journal = new XmlDocument { XmlResolver = null };
        journal.LoadXml("<knowledgeJournal/>");
        var jRoot = journal.DocumentElement;
        jRoot.SetAttribute("moduleVersion", ModuleVersion);
        jRoot.SetAttribute("operation", restoringMode ? "undo-knowledge" : "update-knowledge-item");
        if (!String.IsNullOrEmpty(reversesRequestId)) jRoot.SetAttribute("reversesRequestId", reversesRequestId);
        jRoot.SetAttribute("projectKey", project.Key ?? "");
        jRoot.SetAttribute("projectPath", command.GetAttribute("projectPath"));
        jRoot.SetAttribute("requestId", command.GetAttribute("requestId"));
        if (command.HasAttribute("writePlanSha256")) jRoot.SetAttribute("writePlanSha256", command.GetAttribute("writePlanSha256"));
        jRoot.SetAttribute("state", "prepared");
        jRoot.SetAttribute("utc", DateTime.UtcNow.ToString("o"));
        foreach (var op in ops) {
            var je = journal.CreateElement("update");
            je.SetAttribute("id", op.Item.Id.ToString());
            if (op.Item.Reference != null) je.SetAttribute("referenceId", op.Item.Reference.Id.ToString());
            je.SetAttribute("applied", "false");
            je.SetAttribute("beforeCoreStatementUpdateType", op.BeforeUpdateType);
            je.SetAttribute("afterCoreStatementUpdateType", op.AfterUpdateType);
            CitaviReadAndInspect.AppendScalarChild(je, "beforeCoreStatementSnapshot", op.BeforeCore);
            if (op.ChangeText) {
                CitaviReadAndInspect.AppendScalarChild(je, "beforeText", op.BeforeText);
                CitaviReadAndInspect.AppendScalarChild(je, "afterText", op.AfterText);
            }
            if (op.ChangeCore) {
                CitaviReadAndInspect.AppendScalarChild(je, "beforeCoreStatement", op.BeforeCore);
                CitaviReadAndInspect.AppendScalarChild(je, "afterCoreStatement", op.AfterCore);
            }
            if (op.ChangePageRange) {
                CitaviReadAndInspect.AppendScalarChild(je, "beforePageRange", op.BeforePageRange);
                CitaviReadAndInspect.AppendScalarChild(je, "afterPageRange", op.AfterPageRange);
            }
            jRoot.AppendChild(je);
            op.JournalEntry = je;
        }
        CitaviMacro.AtomicSave(journal, journalPath);

        var applied = new List<UpdateItemSpec>();
        try {
            jRoot.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            foreach (var op in ops) {
                guard();
                applied.Add(op);
                if (op.ChangeText) op.Item.Text = op.AfterText;
                if (op.ChangeCore) {
                    CitaviReadAndInspect.RequireSetProp(op.Item, "CoreStatementUpdateType", UpdateType.Manual, "KnowledgeItem");
                    op.Item.CoreStatement = op.AfterCore;
                    var targetMode = (UpdateType)Enum.Parse(typeof(UpdateType), op.AfterUpdateType);
                    CitaviReadAndInspect.RequireSetProp(op.Item, "CoreStatementUpdateType", targetMode, "KnowledgeItem");
                }
                if (op.ChangePageRange) SetPageRange(op.Item, op.AfterPageRange);
                // P2-3: Readback verification & record observed CoreStatement (including derived if Automatic).
                if (op.ChangeText && (op.Item.Text ?? "") != op.AfterText)
                    throw new InvalidOperationException("Rueckleseabweichung bei KnowledgeItem.Text (" + op.Item.Id + ").");
                if (op.ChangeCore && ((op.Item.CoreStatement ?? "") != op.AfterCore || CitaviReadAndInspect.GetStr(op.Item, "CoreStatementUpdateType") != op.AfterUpdateType))
                    throw new InvalidOperationException("Rueckleseabweichung bei KnowledgeItem.CoreStatement/Mode (" + op.Item.Id + ").");
                if (op.ChangePageRange && CitaviReadAndInspect.GetStr(op.Item, "PageRange") != op.AfterPageRange)
                    throw new InvalidOperationException("Rueckleseabweichung bei KnowledgeItem.PageRange (" + op.Item.Id + ").");
                CitaviReadAndInspect.AppendScalarChild(op.JournalEntry, "observedCoreStatement", op.Item.CoreStatement ?? "");
                op.JournalEntry.SetAttribute("applied", "true");
                CitaviMacro.AtomicSave(journal, journalPath);
            }
            jRoot.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("updatedCount", ops.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            // P1-3 & P1-1 (10.1-rc5): Full reverse-order in-run rollback checking guard BEFORE every write step!
            bool rolledBackAll = true;
            bool guardBlocked = false;
            for (int i = applied.Count - 1; i >= 0; i--) {
                var op = applied[i];
                try { guard(); } catch {
                    guardBlocked = true;
                    rolledBackAll = false;
                    op.JournalEntry.SetAttribute("rollback", "blocked-by-guard");
                    break;
                }
                try {
                    if (op.ChangeText) op.Item.Text = op.BeforeText;
                    if (op.ChangeCore) {
                        CitaviReadAndInspect.RequireSetProp(op.Item, "CoreStatementUpdateType", UpdateType.Manual, "KnowledgeItem");
                        op.Item.CoreStatement = op.BeforeCore;
                        if (!String.IsNullOrEmpty(op.BeforeUpdateType)) {
                            var origMode = (UpdateType)Enum.Parse(typeof(UpdateType), op.BeforeUpdateType);
                            CitaviReadAndInspect.RequireSetProp(op.Item, "CoreStatementUpdateType", origMode, "KnowledgeItem");
                        }
                    }
                    if (op.ChangePageRange) SetPageRange(op.Item, op.BeforePageRange);
                    bool verified = (!op.ChangeText || (op.Item.Text ?? "") == op.BeforeText) &&
                        (!op.ChangeCore || (op.Item.CoreStatement ?? "") == op.BeforeCore) &&
                        (!op.ChangePageRange || CitaviReadAndInspect.GetStr(op.Item, "PageRange") == op.BeforePageRange);
                    if (!verified) rolledBackAll = false;
                    op.JournalEntry.SetAttribute("rollback", verified ? "restored" : "mismatch");
                } catch {
                    rolledBackAll = false;
                    op.JournalEntry.SetAttribute("rollback", "failed");
                }
            }
            jRoot.SetAttribute("state", guardBlocked ? "rollback-blocked-by-guard" : (rolledBackAll ? "rolled-back" : "rollback-incomplete"));
            jRoot.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    public static void UndoKnowledgeAtPath(Project project, XmlElement command, XmlElement result, bool writes, string oldJournalPath, string newJournalPath, Action guard, int maxAffected = MaxKnowledgeItemsPerPlan) {
        if (!File.Exists(oldJournalPath)) throw new FileNotFoundException("Ursprungs-Wissensjournal fehlt: " + oldJournalPath);
        var oldDoc = CitaviMacro.LoadXml(oldJournalPath).DocumentElement;
        var root = BuildUndoKnowledgeCommand(project, oldDoc, command.GetAttribute("projectPath"), command.GetAttribute("requestId"), command.HasAttribute("writePlanSha256") ? command.GetAttribute("writePlanSha256") : null);
        UpdateKnowledgeItems(project, root, result, writes, newJournalPath, guard, true, maxAffected, oldDoc.GetAttribute("requestId"));
    }

    public static void AddPdfHighlights(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected = MaxKnowledgeItemsPerPlan) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        CitaviMacro.EnsureNewJournal(journalPath);
        var heldPdfHandles = new List<IDisposable>();
        try {
            var specs = ValidateHighlightSpecs(project, command, maxAffected, false, command.HasAttribute("writePlanSha256"), heldPdfHandles);

            var journal = new XmlDocument { XmlResolver = null };
            journal.LoadXml("<knowledgeJournal/>");
            var jRoot = journal.DocumentElement;
            jRoot.SetAttribute("moduleVersion", ModuleVersion);
            jRoot.SetAttribute("operation", "add-pdf-highlight");
            jRoot.SetAttribute("projectKey", project.Key ?? "");
            jRoot.SetAttribute("projectPath", command.GetAttribute("projectPath"));
            jRoot.SetAttribute("requestId", command.GetAttribute("requestId"));
            if (command.HasAttribute("writePlanSha256")) jRoot.SetAttribute("writePlanSha256", command.GetAttribute("writePlanSha256"));
            jRoot.SetAttribute("state", "prepared");
            jRoot.SetAttribute("utc", DateTime.UtcNow.ToString("o"));
            CitaviMacro.AtomicSave(journal, journalPath);

            var created = new List<CreatedKnowledgeRecord>();
            bool anyLocalRollbackFailed = false;
            try {
                jRoot.SetAttribute("state", "applying");
                CitaviMacro.AtomicSave(journal, journalPath);
                var replyDoc = result.OwnerDocument;
                foreach (var spec in specs) {
                    string annId, linkId;
                    object annObj;
                    EntityLink linkObj;
                    bool localFail = false;
                    try {
                        CreateAnnotationAndLink(project, spec.Location, spec.Item, spec.Quads, spec.Color, guard, out annId, out linkId, out annObj, out linkObj, out localFail);
                    } catch {
                        if (localFail) anyLocalRollbackFailed = true;
                        throw;
                    }
                    if (localFail) anyLocalRollbackFailed = true;
                    var rec = new CreatedKnowledgeRecord { Location = spec.Location, Annotation = annObj, AnnotationId = annId, Link = linkObj, LinkId = linkId };
                    created.Add(rec);
                    var je = journal.CreateElement("highlight");
                    je.SetAttribute("knowledgeItemId", spec.Item.Id.ToString());
                    je.SetAttribute("locationId", spec.Location.Id.ToString());
                    je.SetAttribute("annotationId", annId);
                    je.SetAttribute("entityLinkId", linkId);
                    je.SetAttribute("applied", "true");
                    jRoot.AppendChild(je);
                    CitaviMacro.AtomicSave(journal, journalPath);
                    var re = replyDoc.CreateElement("highlight");
                    re.SetAttribute("knowledgeItemId", spec.Item.Id.ToString());
                    re.SetAttribute("locationId", spec.Location.Id.ToString());
                    re.SetAttribute("annotationId", annId);
                    re.SetAttribute("entityLinkId", linkId);
                    result.AppendChild(re);
                }
                jRoot.SetAttribute("state", "applied");
                CitaviMacro.AtomicSave(journal, journalPath);
                result.SetAttribute("createdCount", created.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                result.SetAttribute("journal", journalPath);
            } catch (Exception ex) {
                bool rolledBackAll = !anyLocalRollbackFailed;
                for (int i = created.Count - 1; i >= 0; i--) {
                    if (!RollbackAnnotationAndLink(project, created[i].Location, created[i].Annotation, created[i].Link)) rolledBackAll = false;
                }
                jRoot.SetAttribute("state", rolledBackAll ? "rolled-back" : "rollback-incomplete");
                jRoot.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
                CitaviMacro.AtomicSave(journal, journalPath);
                throw;
            }
        } finally {
            for (int h = heldPdfHandles.Count - 1; h >= 0; h--) { try { heldPdfHandles[h].Dispose(); } catch { } }
        }
    }

    static int ParsePositiveInt(string raw, int defaultValue, string label, bool allowZero = false) {
        if (String.IsNullOrWhiteSpace(raw)) return defaultValue;
        int v;
        if (!Int32.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v) || (allowZero ? v < 0 : v < 1))
            throw new InvalidOperationException("Ungueltiger Zahlenwert fuer " + label + ": " + raw);
        return v;
    }

    static string[] SplitCsv(string raw) {
        if (String.IsNullOrWhiteSpace(raw)) return new string[0];
        return raw.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
    }

    internal sealed class CreateItemSpec {
        public string Kind, CoreStatement, Text, PageRange;
        public Reference Reference;
        public QuotationType QuotationType;
        public bool AllowDuplicate;
        public List<Category> Categories = new List<Category>();
        public List<Keyword> Keywords = new List<Keyword>();
        public List<Group> Groups = new List<Group>();
        public Location HighlightLocation;
        public System.Drawing.Color HighlightColor;
        public List<QuadBox> HighlightQuads;
    }

    internal sealed class UpdateItemSpec {
        public KnowledgeItem Item;
        public bool ChangeText, ChangeCore, ChangePageRange;
        public string BeforeText, AfterText, BeforeCore, AfterCore, BeforePageRange, AfterPageRange, BeforeUpdateType, AfterUpdateType;
        public XmlElement JournalEntry;
    }

    internal sealed class AddHighlightSpec {
        public KnowledgeItem Item;
        public Location Location;
        public System.Drawing.Color Color;
        public List<QuadBox> Quads;
    }

    sealed class CreatedKnowledgeRecord {
        public string Kind, AnnotationId, LinkId;
        public Reference Reference;
        public KnowledgeItem Item;
        public Location Location;
        public object Annotation;
        public EntityLink Link;
    }
}
