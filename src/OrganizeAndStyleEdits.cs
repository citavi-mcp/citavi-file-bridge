// Non-destructive planned edits for within-parent category ordering, knowledge organizer,
// citation style, reference links, tasks, saved searches, groups, and keywords.
// Portions of Citavi SDK call patterns adapted from ClaudeCitavi v0.4.1
// (MIT License, Copyright (c) 2026 Dennis Hertell; see NOTICE.md).
// Strictly no delete operations, no destructive merges, full pre-validation, and honest in-run rollback.
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Collections.Generic;
using SwissAcademic.Citavi;

public static class CitaviOrganizeStyle {
    public const string ModuleVersion = "10.1-rc15";
    const int MaxTagIdsPerReference = 50;
    internal static volatile bool IsStyleChangePending;
    static System.Threading.Tasks.Task PendingStyleTask;
    internal static Func<object, object, System.Threading.CancellationToken, System.Threading.Tasks.Task> StyleChangeOverride;
    internal static TimeSpan StyleChangeTimeout = TimeSpan.FromSeconds(30);
    internal static void ResetStylePendingForTest() { IsStyleChangePending = false; PendingStyleTask = null; StyleChangeOverride = null; StyleChangeTimeout = TimeSpan.FromSeconds(30); }
    static readonly System.Reflection.BindingFlags InstPublic =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;

    static string[] SplitCsv(string raw) {
        if (String.IsNullOrWhiteSpace(raw)) return new string[0];
        return raw.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
    }

    static bool IsExactPermutation(string[] expected, string[] target) {
        if (expected.Length != target.Length) return false;
        var a = new HashSet<string>(expected, StringComparer.Ordinal);
        var b = new HashSet<string>(target, StringComparer.Ordinal);
        return a.Count == expected.Length && b.Count == target.Length && a.SetEquals(b);
    }

    static void CheckSchema(XmlElement el, string[] allowedAttrs, string[] allowedChildren, string label) {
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

    static bool ParseStrictBool(string raw, string label) {
        if (String.Equals(raw, "true", StringComparison.Ordinal)) return true;
        if (String.Equals(raw, "false", StringComparison.Ordinal)) return false;
        throw new InvalidOperationException(label + " muss exakt 'true' oder 'false' sein.");
    }

    // P1-8: Strict enum parsing BEFORE mutation; rejects numeric strings and undefined values.
    static object ParseStrictEnumForProperty(Type targetType, string propName, string rawValue, string label) {
        var p = targetType.GetProperty(propName, InstPublic);
        if (p == null || !p.CanWrite)
            throw new InvalidOperationException("SDK-Eigenschaft fehlt oder ist schreibgeschuetzt: " + label + "." + propName);
        string s = (rawValue ?? "").Trim();
        if (String.IsNullOrEmpty(s)) throw new InvalidOperationException("Leerer Enum-Wert fuer " + label + "." + propName);
        if (p.PropertyType == typeof(string)) return s;
        if (!p.PropertyType.IsEnum)
            throw new InvalidOperationException("SDK-Eigenschaft ist kein Enum: " + label + "." + propName);
        if (Char.IsDigit(s[0]) || s[0] == '-' || s[0] == '+')
            throw new InvalidOperationException("Numerischer Enum-Wert nicht erlaubt fuer " + label + "." + propName + ": " + s);
        string exactName = Enum.GetNames(p.PropertyType).FirstOrDefault(n => String.Equals(n, s, StringComparison.OrdinalIgnoreCase));
        if (exactName == null)
            throw new InvalidOperationException("Ungueltiger Enum-Wert fuer " + label + "." + propName + ": " + s);
        object parsed = Enum.Parse(p.PropertyType, exactName, false);
        if (!Enum.IsDefined(p.PropertyType, parsed))
            throw new InvalidOperationException("Undefinierter Enum-Wert fuer " + label + "." + propName + ": " + s);
        return parsed;
    }

    internal static DateTime ParseStrictDueDate(string raw) {
        // Other notations are ambiguous: 03.04.2026 would silently become the 4th of March.
        DateTime dt;
        if (!DateTime.TryParseExact(raw, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt))
            throw new InvalidOperationException("Ungueltiges dueDate-Format, erwartet JJJJ-MM-TT: " + raw);
        return dt;
    }

    static XmlDocument BeginJournal(Project project, XmlElement command, string op, string journalPath, bool isUndo, string reversesOp, string reversesReqId) {
        CitaviMacro.EnsureNewJournal(journalPath);
        var j = new XmlDocument { XmlResolver = null };
        j.LoadXml("<organizeJournal/>");
        var root = j.DocumentElement;
        root.SetAttribute("moduleVersion", ModuleVersion);
        // P1-6: Undo journals are tagged operation="undo-organize" so Undo-of-Undo is structurally impossible!
        root.SetAttribute("operation", isUndo ? "undo-organize" : op);
        if (isUndo) {
            root.SetAttribute("reversesOperation", reversesOp ?? "");
            if (!String.IsNullOrEmpty(reversesReqId)) root.SetAttribute("reversesRequestId", reversesReqId);
        }
        root.SetAttribute("projectKey", project.Key ?? "");
        root.SetAttribute("projectPath", command.GetAttribute("projectPath"));
        root.SetAttribute("requestId", command.GetAttribute("requestId"));
        if (command.HasAttribute("writePlanSha256")) root.SetAttribute("writePlanSha256", command.GetAttribute("writePlanSha256"));
        root.SetAttribute("state", "prepared");
        root.SetAttribute("utc", DateTime.UtcNow.ToString("o"));
        return j;
    }

    // --- 1. Reorder Categories (within same parent ONLY; never cross-parent merge!) ---

    internal static ReorderCatSpec ValidateReorderCategories(Project project, XmlElement command, int maxCategoryActions) {
        if (command.SelectNodes("reorderCategories").Count != 1)
            throw new InvalidOperationException("Genau ein reorderCategories-Element erforderlich.");
        var spec = command["reorderCategories"];
        CheckSchema(spec, new[] { "parentCategoryId", "expectedOrder", "targetOrder" }, new string[0], "reorderCategories");
        string parentId = (spec.GetAttribute("parentCategoryId") ?? "").Trim();
        CategoryHierarchyCollection col = String.IsNullOrEmpty(parentId)
            ? (CategoryHierarchyCollection)project.Categories
            : (CategoryHierarchyCollection)CitaviReadAndInspect.FindCategory(project, parentId).Categories;
        string[] actual = col.Select(c => c.Id.ToString()).ToArray();
        string[] expected = SplitCsv(spec.GetAttribute("expectedOrder"));
        string[] target = SplitCsv(spec.GetAttribute("targetOrder"));
        if (actual.Length < 2) throw new InvalidOperationException("Mindestens 2 Geschwisterkategorien fuer Neusortierung erforderlich.");
        if (target.Length > maxCategoryActions)
            throw new InvalidOperationException("reorder-categories ueberschreitet Obergrenze (" + maxCategoryActions + ").");
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException("ALTWERTKONFLIKT: Aktuelle Kategoriereihenfolge weicht von expectedOrder ab.");
        if (!IsExactPermutation(expected, target))
            throw new InvalidOperationException("targetOrder muss eine exakte Permutation derselben Kategorie-IDs sein (kein Erstellen/Loeschen/Elternwechsel).");
        return new ReorderCatSpec { ParentId = parentId, Collection = col, BeforeOrder = actual, TargetOrder = target };
    }

    public static void ReorderCategories(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxCategoryActions = 100) {
        ReorderCategoriesCore(project, command, result, writes, journalPath, guard, maxCategoryActions, false, null);
    }

    static void ReorderCategoriesCore(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxCategoryActions, bool isUndo, string reversesReqId) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var s = ValidateReorderCategories(project, command, maxCategoryActions);
        var journal = BeginJournal(project, command, "reorder-categories", journalPath, isUndo, "reorder-categories", reversesReqId);
        var jSpec = journal.CreateElement("reorderCategories");
        jSpec.SetAttribute("parentCategoryId", s.ParentId);
        jSpec.SetAttribute("beforeOrder", String.Join(",", s.BeforeOrder));
        jSpec.SetAttribute("afterOrder", String.Join(",", s.TargetOrder));
        jSpec.SetAttribute("applied", "false");
        journal.DocumentElement.AppendChild(jSpec);
        CitaviMacro.AtomicSave(journal, journalPath);

        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            ApplyCategoryOrder(s.Collection, s.TargetOrder, guard);
            string[] post = s.Collection.Select(c => c.Id.ToString()).ToArray();
            if (!post.SequenceEqual(s.TargetOrder))
                throw new InvalidOperationException("Kategoriereihenfolge nach Move weicht vom Ziel ab.");
            jSpec.SetAttribute("applied", "true");
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("parentCategoryId", s.ParentId);
            result.SetAttribute("reorderedCount", s.TargetOrder.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            bool restored = false;
            bool guardBlocked = false;
            try {
                guard();
                ApplyCategoryOrder(s.Collection, s.BeforeOrder, guard);
                restored = s.Collection.Select(c => c.Id.ToString()).SequenceEqual(s.BeforeOrder);
            } catch {
                try { guard(); } catch { guardBlocked = true; }
                restored = false;
            }
            journal.DocumentElement.SetAttribute("state", guardBlocked ? "rollback-blocked-by-guard" : (restored ? "rolled-back" : "rollback-incomplete"));
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    static void ApplyCategoryOrder(CategoryHierarchyCollection col, string[] targetIds, Action guard) {
        Category prev = null;
        foreach (string id in targetIds) {
            var cat = col.FirstOrDefault(x => x.Id.ToString() == id);
            if (cat == null) throw new InvalidOperationException("Kategorie-ID nicht in Ziel-Collection: " + id);
            guard();
            col.Move(cat, prev);
            prev = cat;
        }
    }

    // --- 2. Reorder Knowledge Organizer (P2-2 mandatory AutoSort + actual post-order, P1-3 rollback) ---

    static bool GetOrganizerAutoSort(object kiCollection) {
        var p = kiCollection == null ? null : kiCollection.GetType().GetProperty("AutoSort", InstPublic);
        if (p == null || !p.CanRead || p.PropertyType != typeof(bool))
            throw new InvalidOperationException("KnowledgeItemCollection.AutoSort (bool) im SDK nicht verfuegbar.");
        return (bool)p.GetValue(kiCollection, null);
    }

    static void SetOrganizerAutoSort(object kiCollection, bool value) {
        CitaviReadAndInspect.RequireSetProp(kiCollection, "AutoSort", value, "KnowledgeItemCollection");
        if (GetOrganizerAutoSort(kiCollection) != value)
            throw new InvalidOperationException("KnowledgeItemCollection.AutoSort konnte nicht auf " + value + " gesetzt werden.");
    }

    internal static void MoveKnowledgeItemInOrganizer(object kiCollection, KnowledgeItem item, KnowledgeItem afterItem, Action guard) {
        var moveMethod = kiCollection.GetType().GetMethod("Move", new[] { typeof(KnowledgeItem), typeof(KnowledgeItem) });
        if (moveMethod == null) throw new InvalidOperationException("KnowledgeItemCollection.Move nicht gefunden.");
        guard();
        if (afterItem != null) {
            // Verified Citavi quirk: Move(item, target) places item AFTER target.
            moveMethod.Invoke(kiCollection, new object[] { item, afterItem });
            return;
        }
        var items = ((System.Collections.IEnumerable)kiCollection).Cast<KnowledgeItem>().ToList();
        if (items.Count <= 1 || items[0].Id == item.Id) return;
        var first = items[0];
        moveMethod.Invoke(kiCollection, new object[] { item, first });
        guard();
        moveMethod.Invoke(kiCollection, new object[] { first, item });
    }

    internal static void ApplyOrganizerOrder(object kiCollection, string[] targetIds, Action guard) {
        KnowledgeItem prev = null;
        foreach (string id in targetIds) {
            var ki = ((System.Collections.IEnumerable)kiCollection).Cast<KnowledgeItem>().FirstOrDefault(x => x.Id.ToString() == id);
            if (ki == null) throw new InvalidOperationException("Organizer-Element fehlt: " + id);
            MoveKnowledgeItemInOrganizer(kiCollection, ki, prev, guard);
            prev = ki;
        }
    }

    internal static ReorderOrgSpec ValidateReorderOrganizer(Project project, XmlElement command, int maxCategoryActions) {
        if (command.SelectNodes("reorderOrganizer").Count != 1)
            throw new InvalidOperationException("Genau ein reorderOrganizer-Element erforderlich.");
        var spec = command["reorderOrganizer"];
        CheckSchema(spec, new[] { "categoryId", "expectedAutoSort", "targetAutoSort", "expectedOrder", "targetOrder" }, new string[0], "reorderOrganizer");
        var cat = CitaviReadAndInspect.FindCategory(project, spec.GetAttribute("categoryId"));
        bool actualAutoSort = GetOrganizerAutoSort(cat.KnowledgeItems);
        // P2-2: expectedAutoSort and targetAutoSort are mandatory!
        bool expAuto = ParseStrictBool(spec.GetAttribute("expectedAutoSort"), "expectedAutoSort");
        bool targetAuto = ParseStrictBool(spec.GetAttribute("targetAutoSort"), "targetAutoSort");
        if (expAuto != actualAutoSort)
            throw new InvalidOperationException("ALTWERTKONFLIKT: Organizer AutoSort weicht von expectedAutoSort ab.");
        string[] actual = cat.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
        string[] expected = SplitCsv(spec.GetAttribute("expectedOrder"));
        string[] target = SplitCsv(spec.GetAttribute("targetOrder"));
        if (actual.Length < 1) throw new InvalidOperationException("Kategorie hat keine Wissenselemente zum Umsortieren.");
        if (target.Length > maxCategoryActions)
            throw new InvalidOperationException("reorder-organizer ueberschreitet Obergrenze (" + maxCategoryActions + ").");
        if (!actual.SequenceEqual(expected))
            throw new InvalidOperationException("ALTWERTKONFLIKT: Organizer-Reihenfolge weicht von expectedOrder ab.");
        if (!IsExactPermutation(expected, target))
            throw new InvalidOperationException("targetOrder muss eine exakte Permutation der Organizer-IDs sein.");
        return new ReorderOrgSpec { Category = cat, BeforeAutoSort = actualAutoSort, TargetAutoSort = targetAuto, BeforeOrder = actual, TargetOrder = target };
    }

    public static void ReorderOrganizer(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxCategoryActions = 100) {
        ReorderOrganizerCore(project, command, result, writes, journalPath, guard, maxCategoryActions, false, null);
    }

    static void ReorderOrganizerCore(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxCategoryActions, bool isUndo, string reversesReqId) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var s = ValidateReorderOrganizer(project, command, maxCategoryActions);

        var journal = BeginJournal(project, command, "reorder-organizer", journalPath, isUndo, "reorder-organizer", reversesReqId);
        var jSpec = journal.CreateElement("reorderOrganizer");
        jSpec.SetAttribute("categoryId", s.Category.Id.ToString());
        jSpec.SetAttribute("beforeAutoSort", s.BeforeAutoSort ? "true" : "false");
        jSpec.SetAttribute("afterAutoSort", s.TargetAutoSort ? "true" : "false");
        jSpec.SetAttribute("beforeOrder", String.Join(",", s.BeforeOrder));
        jSpec.SetAttribute("afterOrder", String.Join(",", s.TargetOrder));
        jSpec.SetAttribute("applied", "false");
        journal.DocumentElement.AppendChild(jSpec);
        CitaviMacro.AtomicSave(journal, journalPath);

        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            SetOrganizerAutoSort(s.Category.KnowledgeItems, false);
            ApplyOrganizerOrder(s.Category.KnowledgeItems, s.TargetOrder, guard);
            if (s.TargetAutoSort) {
                SetOrganizerAutoSort(s.Category.KnowledgeItems, true);
            } else {
                string[] post = s.Category.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
                if (!post.SequenceEqual(s.TargetOrder))
                    throw new InvalidOperationException("Organizer-Reihenfolge nach Move weicht vom Ziel ab.");
            }
            // P2-2: Record ACTUAL post-mutation order (important when targetAutoSort=true re-sorts!).
            string[] actualAfter = s.Category.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            jSpec.SetAttribute("afterOrder", String.Join(",", actualAfter));
            jSpec.SetAttribute("applied", "true");
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("categoryId", s.Category.Id.ToString());
            result.SetAttribute("reorderedCount", actualAfter.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("actualOrder", String.Join(",", actualAfter));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            bool restored = false;
            bool guardBlocked = false;
            try {
                guard();
                SetOrganizerAutoSort(s.Category.KnowledgeItems, false);
                ApplyOrganizerOrder(s.Category.KnowledgeItems, s.BeforeOrder, guard);
                if (s.BeforeAutoSort) { guard(); SetOrganizerAutoSort(s.Category.KnowledgeItems, true); }
                restored = GetOrganizerAutoSort(s.Category.KnowledgeItems) == s.BeforeAutoSort &&
                    (s.BeforeAutoSort || s.Category.KnowledgeItems.Select(x => x.Id.ToString()).SequenceEqual(s.BeforeOrder));
            } catch {
                try { guard(); } catch { guardBlocked = true; }
                restored = false;
            }
            journal.DocumentElement.SetAttribute("state", guardBlocked ? "rollback-blocked-by-guard" : (restored ? "rolled-back" : "rollback-incomplete"));
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    // --- 3. Add Subheading in Knowledge Organizer (P1-4, P2-2, P3) ---

    internal static SubheadingSpec ValidateAddSubheading(Project project, XmlElement command) {
        if (command.SelectNodes("subheading").Count != 1)
            throw new InvalidOperationException("Genau ein subheading-Element erforderlich.");
        var spec = command["subheading"];
        CheckSchema(spec, new[] { "categoryId", "title", "position", "afterId" }, new[] { "title" }, "subheading");
        if (spec.SelectNodes("title").Count > 1) throw new InvalidOperationException("Mehrdeutiges title-Element in subheading.");
        var cat = CitaviReadAndInspect.FindCategory(project, spec.GetAttribute("categoryId"));
        var titleNode = spec["title"];
        string title = titleNode != null ? CitaviMacro.ReadScalar(titleNode) : (spec.GetAttribute("title") ?? "");
        CitaviMacro.ValidateValue(title, "subheading.title");
        if (String.IsNullOrWhiteSpace(title)) throw new InvalidOperationException("Zwischenueberschrift darf nicht leer sein.");
        string position = (spec.GetAttribute("position") ?? "end").Trim();
        // P3: Reject unknown position values instead of silently defaulting to "end".
        if (position != "first" && position != "end")
            throw new InvalidOperationException("Ungueltige subheading position (nur 'first' oder 'end' erlaubt): " + position);
        string afterId = (spec.GetAttribute("afterId") ?? "").Trim();
        if (position == "first" && !String.IsNullOrEmpty(afterId))
            throw new InvalidOperationException("position=first darf nicht mit afterId kombiniert werden.");
        KnowledgeItem afterItem = null;
        if (!String.IsNullOrEmpty(afterId)) {
            afterItem = cat.KnowledgeItems.FirstOrDefault(x => x.Id.ToString() == afterId);
            if (afterItem == null) throw new InvalidOperationException("afterId nicht im Organizer dieser Kategorie: " + afterId);
        }
        bool beforeAutoSort = GetOrganizerAutoSort(cat.KnowledgeItems);
        return new SubheadingSpec { Category = cat, Title = title, Position = position, AfterItem = afterItem, BeforeAutoSort = beforeAutoSort };
    }

    // P1-2 (10.1-rc4): Single source of truth for expected organizer order after add-subheading (including afterId!).
    internal static string[] ComputeExpectedSubheadingOrder(string[] beforeOrder, string newKiId, string position, string afterId) {
        var list = new List<string>();
        if (beforeOrder != null) {
            foreach (string id in beforeOrder) {
                if (!String.IsNullOrEmpty(id) && id != newKiId) list.Add(id);
            }
        }
        string pos = (position ?? "end").Trim().ToLowerInvariant();
        if (pos == "") pos = "end";
        string after = (afterId ?? "").Trim();
        if (pos == "first") {
            list.Insert(0, newKiId);
        } else if (!String.IsNullOrEmpty(after)) {
            int idx = list.IndexOf(after);
            if (idx < 0) throw new InvalidOperationException("afterId nicht in der Vorher-Reihenfolge gefunden: " + after);
            list.Insert(idx + 1, newKiId);
        } else {
            list.Add(newKiId);
        }
        return list.ToArray();
    }

    // P0-3 (10.1-rc5), P1 (10.1-rc7) & P1 (10.1-rc8): Never trust the disk journal to choose which KnowledgeItem to delete OR what
    // beforeOrder / beforeAutoSort to restore! Derive beforeOrder from trusted beforeSnapshot, beforeAutoSort/afterAutoSort/actualOrder
    // from trusted in-memory nativeReply/snapshot, verify the locked disk journal against ALL trusted values, and verify BOTH
    // live organizer order AND live AutoSort mode against afterAutoSort before removing/reordering anything so concurrent changes are never overwritten!
    internal static void CompensateAddSubheading(Project project, string journalPath, string expectedCreatedKiId, string expectedCategoryId, XmlElement beforeSnapshot, bool trustedBeforeAutoSort, bool trustedAfterAutoSort, string[] trustedBeforeOrder, string[] trustedActualOrder, Action guard) {
        if (guard == null) throw new InvalidOperationException("Guard fuer Subheading-Kompensation fehlt.");
        guard();
        if (beforeSnapshot == null) throw new InvalidOperationException("Vorher-Snapshot fuer Subheading-Kompensation fehlt.");
        Guid expectedKiGuid, expectedCatGuid;
        if (!Guid.TryParseExact(expectedCreatedKiId ?? "", "D", out expectedKiGuid))
            throw new CitaviWritePlans.CompensationJournalMismatchException("Vertrauenswuerdige native Erstellungs-ID fuer Subheading-Kompensation fehlt oder ungueltig.");
        if (!Guid.TryParseExact(expectedCategoryId ?? "", "D", out expectedCatGuid))
            throw new CitaviWritePlans.CompensationJournalMismatchException("Geplante Zielkategorie-ID fuer Subheading-Kompensation fehlt oder ungueltig.");
        // Verify the candidate ID did NOT exist in beforeSnapshot!
        foreach (XmlElement bKi in beforeSnapshot.SelectNodes("KnowledgeItems/KnowledgeItem")) {
            if (String.Equals(bKi.GetAttribute("id"), expectedCreatedKiId, StringComparison.OrdinalIgnoreCase))
                throw new CitaviWritePlans.CompensationJournalMismatchException("Kompensation abgebrochen: ID existierte bereits im Vorher-Snapshot (" + expectedCreatedKiId + ").");
        }
        if (String.IsNullOrEmpty(journalPath) || !File.Exists(journalPath))
            throw new CitaviWritePlans.CompensationJournalMismatchException("Subheading-Journal fuer Kompensation fehlt.");
        using (var jLease = new FileStream(journalPath, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            var jDoc = CitaviMacro.LoadXml(journalPath).DocumentElement;
            if (jDoc == null || jDoc.Name != "organizeJournal" || jDoc.GetAttribute("operation") != "add-subheading")
                throw new CitaviWritePlans.CompensationJournalMismatchException("Ungueltiges add-subheading-Journal fuer Kompensation.");
            var cs = jDoc["createdSubheading"];
            if (cs == null) throw new CitaviWritePlans.CompensationJournalMismatchException("createdSubheading fehlt im Journal.");
            string kiId = cs.GetAttribute("knowledgeItemId");
            string catId = cs.GetAttribute("categoryId");
            if (!String.Equals(kiId, expectedCreatedKiId, StringComparison.OrdinalIgnoreCase))
                throw new CitaviWritePlans.CompensationJournalMismatchException("Subheading-Journal-ID (" + kiId + ") widerspricht nativer Erstellungs-ID (" + expectedCreatedKiId + "); Objekt wird nicht entfernt.");
            if (!String.Equals(catId, expectedCategoryId, StringComparison.OrdinalIgnoreCase))
                throw new CitaviWritePlans.CompensationJournalMismatchException("Subheading-Journal-Kategorie (" + catId + ") widerspricht geplanter Zielkategorie (" + expectedCategoryId + "); Objekt wird nicht entfernt.");
            string jAutoRaw = jDoc.GetAttribute("beforeAutoSort");
            if (!String.Equals(jAutoRaw, trustedBeforeAutoSort ? "true" : "false", StringComparison.Ordinal))
                throw new CitaviWritePlans.CompensationJournalMismatchException("Subheading-Journal beforeAutoSort (" + jAutoRaw + ") widerspricht vertrauenswuerdigem Vorherstand (" + (trustedBeforeAutoSort ? "true" : "false") + ").");
            string[] jBeforeOrder = SplitCsv(jDoc.GetAttribute("beforeOrder"));
            if (trustedBeforeOrder != null && !jBeforeOrder.SequenceEqual(trustedBeforeOrder))
                throw new CitaviWritePlans.CompensationJournalMismatchException("Subheading-Journal beforeOrder widerspricht dem vertrauenswuerdigen Vorher-Snapshot.");
            GC.KeepAlive(jLease);
        }
        var cat = CitaviReadAndInspect.FindCategory(project, expectedCategoryId);
        var ki = project.Thoughts.FirstOrDefault(x => x.Id == expectedKiGuid);
        if (ki == null)
            throw new InvalidOperationException("Zu kompensierende Zwischenueberschrift nicht in Project.Thoughts gefunden: " + expectedCreatedKiId);
        if (ki.KnowledgeItemType != KnowledgeItemType.Subheading)
            throw new CitaviWritePlans.CompensationJournalMismatchException("Kompensation abgebrochen: Zielobjekt ist keine Zwischenueberschrift (Typ=" + ki.KnowledgeItemType + ").");
        if (!ki.Categories.Contains(cat) && !cat.KnowledgeItems.Contains(ki))
            throw new InvalidOperationException("Kompensation abgebrochen: Zwischenueberschrift gehoert nicht zur Zielkategorie " + expectedCategoryId + ".");
        // P1 (10.1-rc7 & 10.1-rc8): Verify BOTH live organizer order AND live AutoSort mode still match trusted actualOrder/afterAutoSort
        // BEFORE removing/reordering anything so concurrent order OR AutoSort changes are never clobbered!
        if (GetOrganizerAutoSort(cat.KnowledgeItems) != trustedAfterAutoSort)
            throw new InvalidOperationException("Kompensation abgebrochen: Aktueller AutoSort-Modus weicht von afterAutoSort ab (zwischenzeitliche Aenderung).");
        if (trustedActualOrder != null) {
            string[] liveOrder = cat.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
            if (!liveOrder.SequenceEqual(trustedActualOrder))
                throw new InvalidOperationException("Kompensation abgebrochen: Aktuelle Organizer-Reihenfolge weicht von actualOrder ab (zwischenzeitliche Aenderung).");
        }
        guard();
        if (ki.Categories.Contains(cat)) ki.Categories.Remove(cat);
        if (cat.KnowledgeItems.Contains(ki)) {
            cat.KnowledgeItems.Remove(ki);
            if (cat.KnowledgeItems.Contains(ki)) throw new InvalidOperationException("Subheading konnte nicht aus Category.KnowledgeItems entfernt werden.");
        }
        guard();
        project.Thoughts.Remove(ki);
        if (project.Thoughts.Contains(ki)) throw new InvalidOperationException("Subheading konnte nicht aus Project.Thoughts entfernt werden.");
        guard();
        // Restore order & AutoSort EXCLUSIVELY from trusted snapshot/in-memory values (NEVER from disk journal!).
        if (!trustedBeforeAutoSort && trustedBeforeOrder != null && trustedBeforeOrder.Length > 0) {
            SetOrganizerAutoSort(cat.KnowledgeItems, false);
            ApplyOrganizerOrder(cat.KnowledgeItems, trustedBeforeOrder, guard);
        }
        if (GetOrganizerAutoSort(cat.KnowledgeItems) != trustedBeforeAutoSort) {
            guard();
            SetOrganizerAutoSort(cat.KnowledgeItems, trustedBeforeAutoSort);
        }
    }

    public static void AddSubheading(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var s = ValidateAddSubheading(project, command);
        string[] beforeOrder = s.Category.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();

        var journal = BeginJournal(project, command, "add-subheading", journalPath, false, null, null);
        journal.DocumentElement.SetAttribute("beforeAutoSort", s.BeforeAutoSort ? "true" : "false");
        journal.DocumentElement.SetAttribute("beforeOrder", String.Join(",", beforeOrder));
        CitaviMacro.AtomicSave(journal, journalPath);
        KnowledgeItem created = null;
        bool autoSortChanged = false;
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            guard();
            created = new KnowledgeItem(project, KnowledgeItemType.Subheading);
            project.Thoughts.Add(created);
            CitaviReadAndInspect.RequireSetProp(created, "CoreStatementUpdateType", UpdateType.Manual, "KnowledgeItem");
            created.CoreStatement = s.Title;
            CitaviReadAndInspect.RequireSetProp(created, "CoreStatementUpdateType", UpdateType.Manual, "KnowledgeItem");
            if (CitaviReadAndInspect.GetStr(created, "CoreStatementUpdateType") != "Manual")
                throw new InvalidOperationException("CoreStatementUpdateType fuer Subheading nicht auf Manual.");
            created.Categories.Add(s.Category);
            if (!s.Category.KnowledgeItems.Contains(created)) s.Category.KnowledgeItems.Add(created);
            if (s.Position == "first" || s.AfterItem != null) {
                if (s.BeforeAutoSort) { SetOrganizerAutoSort(s.Category.KnowledgeItems, false); autoSortChanged = true; }
                MoveKnowledgeItemInOrganizer(s.Category.KnowledgeItems, created, s.Position == "first" ? null : s.AfterItem, guard);
            }
            if (!s.BeforeAutoSort || s.Position == "first" || s.AfterItem != null) {
                string[] expectedOrder = ComputeExpectedSubheadingOrder(beforeOrder, created.Id.ToString(), s.Position, s.AfterItem == null ? "" : s.AfterItem.Id.ToString());
                string[] actualOrder = s.Category.KnowledgeItems.Select(x => x.Id.ToString()).ToArray();
                if (!actualOrder.SequenceEqual(expectedOrder))
                    throw new InvalidOperationException("Organizer-Reihenfolge nach add-subheading weicht von der erwarteten Zielreihenfolge ab.");
            }
            var je = journal.CreateElement("createdSubheading");
            je.SetAttribute("knowledgeItemId", created.Id.ToString());
            je.SetAttribute("categoryId", s.Category.Id.ToString());
            je.SetAttribute("applied", "true");
            CitaviReadAndInspect.AppendScalarChild(je, "title", s.Title);
            journal.DocumentElement.AppendChild(je);
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("knowledgeItemId", created.Id.ToString());
            result.SetAttribute("categoryId", s.Category.Id.ToString());
            result.SetAttribute("beforeAutoSort", s.BeforeAutoSort ? "true" : "false");
            result.SetAttribute("afterAutoSort", GetOrganizerAutoSort(s.Category.KnowledgeItems) ? "true" : "false");
            result.SetAttribute("actualOrder", String.Join(",", s.Category.KnowledgeItems.Select(x => x.Id.ToString()).ToArray()));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            bool rolledBack = true;
            if (created != null) {
                try {
                    if (created.Categories.Contains(s.Category)) created.Categories.Remove(s.Category);
                    if (s.Category.KnowledgeItems.Contains(created)) {
                        s.Category.KnowledgeItems.Remove(created);
                        if (s.Category.KnowledgeItems.Contains(created)) rolledBack = false;
                    }
                    project.Thoughts.Remove(created);
                    if (project.Thoughts.Contains(created)) rolledBack = false;
                } catch {
                    rolledBack = false;
                }
            }
            if (autoSortChanged) {
                try { SetOrganizerAutoSort(s.Category.KnowledgeItems, s.BeforeAutoSort); }
                catch { rolledBack = false; }
            }
            journal.DocumentElement.SetAttribute("state", rolledBack ? "rolled-back" : "rollback-incomplete");
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    // --- 4. Set Citation Style (P1-2, P1-3, P2-5 CTS + post-await guard) ---

    internal static CitationStyleSpec ValidateSetCitationStyle(Project project, XmlElement command) {
        if (command.SelectNodes("citationStyle").Count != 1)
            throw new InvalidOperationException("Genau ein citationStyle-Element erforderlich.");
        var spec = command["citationStyle"];
        CheckSchema(spec, new[] { "expectedStyleId", "targetStyleId" }, new string[0], "citationStyle");
        string expectedStyleId = (spec.GetAttribute("expectedStyleId") ?? "").Trim();
        string targetStyleId = (spec.GetAttribute("targetStyleId") ?? "").Trim();
        if (String.IsNullOrEmpty(targetStyleId)) throw new InvalidOperationException("targetStyleId fehlt.");
        object settings = CitaviReadAndInspect.ResolveProjectUserSettings(project);
        if (settings == null && StyleChangeOverride == null) throw new InvalidOperationException("ProjectUserSettings im SDK nicht verfuegbar.");
        string actualId = CitaviReadAndInspect.ActiveCitationStyleId(project);
        if (!String.Equals(actualId, expectedStyleId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("ALTWERTKONFLIKT: Aktueller Zitationsstil (" + actualId + ") weicht von expectedStyleId (" + expectedStyleId + ") ab.");
        object manager = project.Engine == null ? null : CitaviReadAndInspect.GetProp(project.Engine, "CitationStyleManager");
        var known = manager == null ? null : CitaviReadAndInspect.GetProp(manager, "KnownCitationStyles") as System.Collections.IEnumerable;
        if (known == null && StyleChangeOverride == null) throw new InvalidOperationException("CitationStyleManager.KnownCitationStyles nicht verfuegbar.");
        object targetObj = null;
        object beforeObj = null;
        if (known != null) {
            foreach (object st in known) {
                string sid = CitaviReadAndInspect.GetGuidStr(st);
                if (String.Equals(sid, targetStyleId, StringComparison.OrdinalIgnoreCase)) targetObj = st;
                if (!String.IsNullOrEmpty(actualId) && String.Equals(sid, actualId, StringComparison.OrdinalIgnoreCase)) beforeObj = st;
            }
        }
        if (targetObj == null && StyleChangeOverride == null) throw new InvalidOperationException("Ziel-Zitationsstil nicht in KnownCitationStyles gefunden: " + targetStyleId);
        var changeMethod = settings == null ? null : settings.GetType().GetMethods(InstPublic).FirstOrDefault(m => m.Name == "ChangeCitationStyleAsync" && m.GetParameters().Length >= 1);
        if (changeMethod == null && StyleChangeOverride == null) throw new InvalidOperationException("ChangeCitationStyleAsync-Methode nicht gefunden.");
        return new CitationStyleSpec { Settings = settings, ChangeMethod = changeMethod, BeforeStyleId = actualId, BeforeStyleObj = beforeObj, TargetStyleId = targetStyleId, TargetStyleObj = targetObj ?? (object)targetStyleId };
    }

    static async System.Threading.Tasks.Task InvokeChangeStyleBoundedAsync(object settings, System.Reflection.MethodInfo changeMethod, object styleObj) {
        if (IsStyleChangePending && PendingStyleTask != null && !PendingStyleTask.IsCompleted)
            throw new InvalidOperationException("Ein Wechsel des Zitationsstils laeuft noch. Starte Citavi neu, bevor du den Stil wieder aenderst.");
        using (var cts = new System.Threading.CancellationTokenSource(StyleChangeTimeout)) {
            System.Threading.Tasks.Task task;
            if (StyleChangeOverride != null) {
                task = StyleChangeOverride(settings, styleObj, cts.Token);
            } else {
                var ps = changeMethod.GetParameters();
                var args = new object[ps.Length];
                args[0] = styleObj;
                for (int i = 1; i < ps.Length; i++) {
                    if (ps[i].ParameterType == typeof(System.Threading.CancellationToken)) args[i] = cts.Token;
                    else args[i] = ps[i].HasDefaultValue ? ps[i].DefaultValue : null;
                }
                task = changeMethod.Invoke(settings, args) as System.Threading.Tasks.Task;
            }
            if (task != null) {
                var done = await System.Threading.Tasks.Task.WhenAny(task, System.Threading.Tasks.Task.Delay(StyleChangeTimeout));
                if (done != task) {
                    // P1-3: Never start a racing rollback while the first task is still running!
                    // Keep session mutation-locked until the background task finishes.
                    IsStyleChangePending = true;
                    PendingStyleTask = task;
                    cts.Cancel();
                    throw new TimeoutException("STYLE_CHANGE_TIMEOUT_PENDING: ChangeCitationStyleAsync Zeitlimit ueberschritten; Ergebnis unklar, Schreiben bis zum Neustart von Citavi gesperrt.");
                }
                await task;
            }
        }
    }

    public static System.Threading.Tasks.Task SetCitationStyleAsync(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard) {
        return SetCitationStyleCoreAsync(project, command, result, writes, journalPath, guard, false, null);
    }

    static async System.Threading.Tasks.Task SetCitationStyleCoreAsync(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, bool isUndo, string reversesReqId) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var s = ValidateSetCitationStyle(project, command);

        var journal = BeginJournal(project, command, "set-citation-style", journalPath, isUndo, "set-citation-style", reversesReqId);
        var jSpec = journal.CreateElement("citationStyle");
        jSpec.SetAttribute("beforeStyleId", s.BeforeStyleId);
        jSpec.SetAttribute("afterStyleId", s.TargetStyleId);
        jSpec.SetAttribute("applied", "false");
        journal.DocumentElement.AppendChild(jSpec);
        CitaviMacro.AtomicSave(journal, journalPath);

        Exception caught = null;
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            guard();
            await InvokeChangeStyleBoundedAsync(s.Settings, s.ChangeMethod, s.TargetStyleObj);
            // P2-5: Re-invoke guard after async await!
            guard();
            string afterId = CitaviReadAndInspect.ActiveCitationStyleId(project);
            if (!String.Equals(afterId, s.TargetStyleId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Zitationsstil nach Wechsel stimmt nicht mit targetStyleId ueberein: " + afterId);
            jSpec.SetAttribute("applied", "true");
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("beforeStyleId", s.BeforeStyleId);
            result.SetAttribute("afterStyleId", afterId);
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            caught = ex;
        }
        if (caught != null) {
            // P1-3: If the style change task timed out and is STILL running, DO NOT roll back prematurely!
            // Record honest failed-or-unknown + pendingBackgroundTask=true and keep session write-locked.
            if (IsStyleChangePending) {
                journal.DocumentElement.SetAttribute("state", "failed-or-unknown");
                journal.DocumentElement.SetAttribute("pendingBackgroundTask", "true");
                journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(caught.GetBaseException().Message));
                CitaviMacro.AtomicSave(journal, journalPath);
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(caught).Throw();
            }
            bool restored = false;
            bool guardBlocked = false;
            // P1-1 (10.1-rc6): Re-check live guard immediately BEFORE any rollback style change!
            try { guard(); } catch { guardBlocked = true; }
            if (!guardBlocked && s.BeforeStyleObj != null) {
                try {
                    await InvokeChangeStyleBoundedAsync(s.Settings, s.ChangeMethod, s.BeforeStyleObj);
                    restored = String.Equals(CitaviReadAndInspect.ActiveCitationStyleId(project), s.BeforeStyleId, StringComparison.OrdinalIgnoreCase);
                } catch {
                    restored = false;
                }
            }
            string failState = IsStyleChangePending ? "failed-or-unknown" : (guardBlocked ? "rollback-blocked-by-guard" : (restored ? "rolled-back" : "rollback-incomplete"));
            journal.DocumentElement.SetAttribute("state", failState);
            if (IsStyleChangePending) journal.DocumentElement.SetAttribute("pendingBackgroundTask", "true");
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(caught.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(caught).Throw();
        }
    }

    // --- 5. Assign Groups / Keywords (P0-2 mandatory targetIds/expectedIds, P1-3 rollback, P2-4 order-preserving!) ---

    static Category FindCategoryRecursive(IEnumerable<Category> nodes, Guid id) {
        if (nodes == null) return null;
        foreach (var c in nodes) {
            if (c.Id == id) return c;
            var sub = FindCategoryRecursive(c.Categories, id);
            if (sub != null) return sub;
        }
        return null;
    }

    internal static List<TagAssignSpec> ValidateAssignTag(Project project, XmlElement command, int maxAffected, bool isGroups, bool isUndo = false, bool isCategories = false) {
        string op = isCategories ? "assign-categories-batch" : (isGroups ? "assign-groups" : "assign-keywords");
        var rows = command.SelectNodes("assignment").Cast<XmlElement>().ToArray();
        if (rows.Length < 1 || rows.Length > maxAffected)
            throw new InvalidOperationException(op + " erfordert 1 bis " + maxAffected + " Titelzuordnungen.");
        var seenRefs = new HashSet<string>(StringComparer.Ordinal);
        var specs = new List<TagAssignSpec>();
        foreach (var row in rows) {
            CheckSchema(row, new[] { "referenceId", "expectedIds", "targetIds", "allowClear" }, new string[0], "assignment");
            // P0-2: Missing expectedIds or targetIds MUST fail closed and NEVER be interpreted as empty!
            if (!row.HasAttribute("expectedIds"))
                throw new InvalidOperationException("Pflichtattribut expectedIds fehlt in " + op + ".");
            if (!row.HasAttribute("targetIds"))
                throw new InvalidOperationException("Pflichtattribut targetIds fehlt in " + op + " (fehlende targetIds duerfen keine Zuordnungen loeschen).");
            var r = CitaviReadAndInspect.FindRef(project, row.GetAttribute("referenceId"));
            if (!seenRefs.Add(r.Id.ToString())) throw new InvalidOperationException("Doppelte referenceId in " + op + ": " + r.Id);
            // P2-4: Preserve exact order!
            var beforeCategories = isCategories ? r.Categories.ToList() : null;
            var beforeGroups = (!isCategories && isGroups) ? r.Groups.ToList() : null;
            var beforeKeywords = (!isCategories && !isGroups) ? r.Keywords.ToList() : null;
            string[] actualIds = isCategories
                ? beforeCategories.Select(x => x.Id.ToString()).ToArray()
                : (isGroups
                    ? beforeGroups.Select(x => x.Id.ToString()).ToArray()
                    : beforeKeywords.Select(x => x.Id.ToString()).ToArray());
            string[] expectedIds = SplitCsv(row.GetAttribute("expectedIds"));
            if (!actualIds.SequenceEqual(expectedIds))
                throw new InvalidOperationException("ALTWERTKONFLIKT bei " + op + " fuer Titel " + r.Id);
            string[] rawTargets = SplitCsv(row.GetAttribute("targetIds"));
            if (rawTargets.Length == 0 && actualIds.Length > 0 && !isUndo && !String.Equals(row.GetAttribute("allowClear"), "true", StringComparison.Ordinal))
                throw new InvalidOperationException("Leere targetIds zum Entfernen bestehender Zuordnungen in " + op + " erfordern explizites allowClear=\"true\".");
            if (rawTargets.Length > MaxTagIdsPerReference)
                throw new InvalidOperationException("targetIds ueberschreitet Obergrenze (" + MaxTagIdsPerReference + ").");
            var seenTarget = new HashSet<string>(StringComparer.Ordinal);
            var targetIds = new List<string>();
            var spec = new TagAssignSpec { Reference = r, BeforeIds = actualIds, BeforeCategories = beforeCategories, BeforeGroups = beforeGroups, BeforeKeywords = beforeKeywords };
            foreach (string tid in rawTargets) {
                if (!seenTarget.Add(tid)) throw new InvalidOperationException("Doppelte targetId in " + op + ": " + tid);
                Guid g;
                if (!Guid.TryParseExact(tid, "D", out g)) throw new InvalidOperationException("Ungueltige Tag-ID: " + tid);
                if (isCategories) {
                    var cat = FindCategoryRecursive(project.Categories, g);
                    if (cat == null) throw new InvalidOperationException("Kategorie nicht im Projekt: " + tid);
                    spec.TargetCategories.Add(cat);
                } else if (isGroups) {
                    var grp = project.Groups.FirstOrDefault(x => x.Id == g);
                    if (grp == null) throw new InvalidOperationException("Gruppe nicht im Projekt: " + tid);
                    spec.TargetGroups.Add(grp);
                } else {
                    var kw = project.Keywords.FirstOrDefault(x => x.Id == g);
                    if (kw == null) throw new InvalidOperationException("Schlagwort nicht im Projekt: " + tid);
                    spec.TargetKeywords.Add(kw);
                }
                targetIds.Add(tid);
            }
            spec.AfterIds = targetIds.ToArray();
            specs.Add(spec);
        }
        return specs;
    }

    public static void AssignGroups(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected) {
        AssignTagCollectionCore(project, command, result, writes, journalPath, guard, maxAffected, true, false, null, false);
    }

    public static void AssignKeywords(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected) {
        AssignTagCollectionCore(project, command, result, writes, journalPath, guard, maxAffected, false, false, null, false);
    }

    public static void AssignCategoriesBatch(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected) {
        AssignTagCollectionCore(project, command, result, writes, journalPath, guard, maxAffected, false, false, null, true);
    }

    static void AssignTagCollectionCore(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected, bool isGroups, bool isUndo, string reversesReqId, bool isCategories = false) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        string op = isCategories ? "assign-categories-batch" : (isGroups ? "assign-groups" : "assign-keywords");
        var specs = ValidateAssignTag(project, command, maxAffected, isGroups, isUndo, isCategories);

        var journal = BeginJournal(project, command, op, journalPath, isUndo, op, reversesReqId);
        foreach (var s in specs) {
            var je = journal.CreateElement("assignment");
            je.SetAttribute("referenceId", s.Reference.Id.ToString());
            je.SetAttribute("beforeIds", String.Join(",", s.BeforeIds));
            je.SetAttribute("afterIds", String.Join(",", s.AfterIds));
            je.SetAttribute("applied", "false");
            journal.DocumentElement.AppendChild(je);
            s.JournalEntry = je;
        }
        CitaviMacro.AtomicSave(journal, journalPath);

        var touched = new List<TagAssignSpec>();
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            foreach (var s in specs) {
                guard();
                touched.Add(s);
                if (isCategories) {
                    s.Reference.Categories.Clear();
                    foreach (var c in s.TargetCategories) { guard(); s.Reference.Categories.Add(c); }
                    if (!s.Reference.Categories.Select(x => x.Id.ToString()).SequenceEqual(s.AfterIds))
                        throw new InvalidOperationException("Rueckleseabweichung bei assign-categories-batch fuer Titel " + s.Reference.Id);
                } else if (isGroups) {
                    s.Reference.Groups.Clear();
                    foreach (var g in s.TargetGroups) { guard(); s.Reference.Groups.Add(g); }
                    if (!s.Reference.Groups.Select(x => x.Id.ToString()).SequenceEqual(s.AfterIds))
                        throw new InvalidOperationException("Rueckleseabweichung bei assign-groups fuer Titel " + s.Reference.Id);
                } else {
                    s.Reference.Keywords.Clear();
                    foreach (var k in s.TargetKeywords) { guard(); s.Reference.Keywords.Add(k); }
                    if (!s.Reference.Keywords.Select(x => x.Id.ToString()).SequenceEqual(s.AfterIds))
                        throw new InvalidOperationException("Rueckleseabweichung bei assign-keywords fuer Titel " + s.Reference.Id);
                }
                s.JournalEntry.SetAttribute("applied", "true");
                CitaviMacro.AtomicSave(journal, journalPath);
            }
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("updatedCount", specs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            // P1-3 & P1-1 (10.1-rc5): Rollback exact prior tags in reverse order, checking guard BEFORE every write!
            bool rolledBackAll = true;
            bool guardBlocked = false;
            for (int i = touched.Count - 1; i >= 0; i--) {
                var s = touched[i];
                try { guard(); } catch { guardBlocked = true; rolledBackAll = false; break; }
                try {
                    if (isCategories) {
                        s.Reference.Categories.Clear();
                        foreach (var c in s.BeforeCategories) { guard(); s.Reference.Categories.Add(c); }
                        if (!s.Reference.Categories.Select(x => x.Id.ToString()).SequenceEqual(s.BeforeIds)) rolledBackAll = false;
                    } else if (isGroups) {
                        s.Reference.Groups.Clear();
                        foreach (var g in s.BeforeGroups) { guard(); s.Reference.Groups.Add(g); }
                        if (!s.Reference.Groups.Select(x => x.Id.ToString()).SequenceEqual(s.BeforeIds)) rolledBackAll = false;
                    } else {
                        s.Reference.Keywords.Clear();
                        foreach (var k in s.BeforeKeywords) { guard(); s.Reference.Keywords.Add(k); }
                        if (!s.Reference.Keywords.Select(x => x.Id.ToString()).SequenceEqual(s.BeforeIds)) rolledBackAll = false;
                    }
                } catch {
                    try { guard(); } catch { guardBlocked = true; }
                    rolledBackAll = false;
                    if (guardBlocked) break;
                }
            }
            journal.DocumentElement.SetAttribute("state", guardBlocked ? "rollback-blocked-by-guard" : (rolledBackAll ? "rolled-back" : "rollback-incomplete"));
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("organizeOutcome", journal.DocumentElement.GetAttribute("state"));
            throw;
        }
    }

    // --- 5b. Create Categories Tree (v0.6.0: arbitrary outline hierarchy, reuse existing by Name, full undo-organize) ---

    // One count everywhere: the categories a plan newly creates. Existing ones are free.
    internal const int MaxNewCategoriesPerPlan = 100;
    internal const int MaxCategoryPathsPerPlan = 500;

    internal static int CountNewCategories(Project project, IEnumerable<string[]> paths) {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var segs in paths) {
            IEnumerable<Category> siblings = project.Categories;
            string key = "";
            foreach (string seg in segs) {
                key += "\u0001" + seg; // Not a legal XML character, so no name can contain it.
                var existing = siblings == null ? null : siblings.FirstOrDefault(x => String.Equals(x.Name, seg, StringComparison.Ordinal));
                if (existing != null) siblings = existing.Categories;
                else { siblings = null; seen.Add(key); }
            }
        }
        return seen.Count;
    }

    internal static string[] CategoryPathSegments(XmlElement path) {
        return path.SelectNodes("segment").Cast<XmlElement>().Select(x => (x.InnerText ?? "").Trim()).ToArray();
    }

    internal static void RequireNewCategoryLimit(Project project, IEnumerable<string[]> paths) {
        int added = CountNewCategories(project, paths);
        if (added > MaxNewCategoriesPerPlan)
            throw new InvalidOperationException("Der Plan wuerde " + added + " neue Kategorien anlegen; erlaubt sind " + MaxNewCategoriesPerPlan + " je Plan.");
    }

    internal static List<Tuple<string, string[]>> ValidateCreateCategories(Project project, XmlElement command, int maxCategoryActions) {
        var paths = command.SelectNodes("path").Cast<XmlElement>().ToArray();
        if (paths.Length < 1 || paths.Length > MaxCategoryPathsPerPlan)
            throw new InvalidOperationException("create-categories erfordert 1 bis " + MaxCategoryPathsPerPlan + " Pfade (erhalten: " + paths.Length + ").");
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var specs = new List<Tuple<string, string[]>>();
        foreach (var path in paths) {
            CheckSchema(path, new[] { "key" }, new[] { "segment" }, "path");
            var segs = CategoryPathSegments(path);
            if (segs.Length < 1 || segs.Length > 6)
                throw new InvalidOperationException("Kategoriepfad muss 1 bis 6 Ebenen umfassen.");
            foreach (string s in segs) {
                if (String.IsNullOrWhiteSpace(s) || s.Length > 250)
                    throw new InvalidOperationException("Ungueltiger Kategoriename in create-categories.");
                CitaviMacro.ValidateValue(s, "Kategoriename");
            }
            string key = (path.GetAttribute("key") ?? "").Trim();
            if (String.IsNullOrEmpty(key)) key = String.Join(" / ", segs);
            if (!seenKeys.Add(key))
                throw new InvalidOperationException("Doppelter Pfadschluessel in create-categories: " + key);
            specs.Add(Tuple.Create(key, segs));
        }
        RequireNewCategoryLimit(project, specs.Select(x => x.Item2));
        return specs;
    }

    public static void CreateCategories(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxCategoryActions) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var specs = ValidateCreateCategories(project, command, maxCategoryActions);
        var journal = BeginJournal(project, command, "create-categories", journalPath, false, null, null);
        CitaviMacro.AtomicSave(journal, journalPath);

        var created = new List<Tuple<Category, Category>>();
        int reused = 0;
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            foreach (var spec in specs) {
                Category parent = null;
                Category leaf = null;
                bool leafCreated = false;
                foreach (string seg in spec.Item2) {
                    var siblings = parent == null ? (IEnumerable<Category>)project.Categories : parent.Categories;
                    var existing = siblings.FirstOrDefault(x => String.Equals(x.Name, seg, StringComparison.Ordinal));
                    if (existing != null) {
                        parent = existing;
                        leaf = existing;
                        leafCreated = false;
                        reused++;
                    } else {
                        guard();
                        Category added = parent == null ? project.Categories.Add(seg) : parent.Categories.Add(seg);
                        created.Add(Tuple.Create(added, parent));
                        if (added.Name != seg) throw new InvalidOperationException("Kategoriename wurde vom SDK normalisiert: " + seg);
                        var ce = journal.CreateElement("created");
                        ce.SetAttribute("id", added.Id.ToString());
                        ce.SetAttribute("parentId", parent == null ? "" : parent.Id.ToString());
                        ce.SetAttribute("name", added.Name);
                        journal.DocumentElement.AppendChild(ce);
                        CitaviMacro.AtomicSave(journal, journalPath);
                        parent = added;
                        leaf = added;
                        leafCreated = true;
                    }
                }
                if (leaf != null) {
                    var rc = result.OwnerDocument.CreateElement("category");
                    rc.SetAttribute("key", spec.Item1);
                    rc.SetAttribute("id", leaf.Id.ToString());
                    rc.SetAttribute("name", leaf.Name);
                    rc.SetAttribute("created", leafCreated ? "true" : "false");
                    result.AppendChild(rc);
                }
            }
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            foreach (var crItem in created) {
                var crEl = result.OwnerDocument.CreateElement("created");
                crEl.SetAttribute("id", crItem.Item1.Id.ToString());
                crEl.SetAttribute("name", crItem.Item1.Name);
                crEl.SetAttribute("parentId", crItem.Item2 == null ? "" : crItem.Item2.Id.ToString());
                result.AppendChild(crEl);
            }
            result.SetAttribute("createdCount", created.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("reusedCount", reused.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            bool rolledBackAll = true;
            for (int i = created.Count - 1; i >= 0; i--) {
                try {
                    guard();
                    var cat = created[i].Item1;
                    var par = created[i].Item2;
                    if (par == null) project.Categories.Remove(cat);
                    else par.Categories.Remove(cat);
                    if (FindCategoryRecursive(project.Categories, cat.Id) != null) rolledBackAll = false;
                } catch { rolledBackAll = false; }
            }
            journal.DocumentElement.SetAttribute("state", rolledBackAll ? "rolled-back" : "rollback-incomplete");
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("organizeOutcome", journal.DocumentElement.GetAttribute("state"));
            throw;
        }
    }

    static void ValidateUndoCreateCategories(Project project, XmlElement oldDoc) {
        var createdNodes = oldDoc.SelectNodes("created").Cast<XmlElement>().ToArray();
        if (createdNodes.Length == 0) return;
        var toDelete = new HashSet<string>(createdNodes.Select(x => x.GetAttribute("id")), StringComparer.Ordinal);
        for (int i = createdNodes.Length - 1; i >= 0; i--) {
            Guid g;
            string cid = createdNodes[i].GetAttribute("id");
            if (!Guid.TryParseExact(cid, "D", out g)) throw new InvalidOperationException("Ungueltige Kategorie-ID im Journal: " + cid);
            var cat = FindCategoryRecursive(project.Categories, g);
            if (cat == null) throw new InvalidOperationException("ALTWERTKONFLIKT: Erstellte Kategorie fehlt bereits: " + cid);
            string expectedName = createdNodes[i].GetAttribute("name");
            string expectedParentId = createdNodes[i].GetAttribute("parentId");
            string actualParentId = cat.ParentCategory == null ? "" : cat.ParentCategory.Id.ToString();
            if (!String.Equals(cat.Name ?? "", expectedName, StringComparison.Ordinal))
                throw new InvalidOperationException("ALTWERTKONFLIKT: Kategorie wurde inzwischen umbenannt: " + cid);
            if (!String.Equals(actualParentId, expectedParentId, StringComparison.Ordinal))
                throw new InvalidOperationException("ALTWERTKONFLIKT: Kategorie wurde inzwischen verschoben: " + cid);
            if (cat.References.Count > 0 || cat.KnowledgeItems.Count > 0)
                throw new InvalidOperationException("ALTWERTKONFLIKT: Kategorie hat noch Titel oder Wissenselemente und kann nicht rueckgaengig gemacht werden: " + cid);
            if (cat.Categories.Any(sub => !toDelete.Contains(sub.Id.ToString())))
                throw new InvalidOperationException("ALTWERTKONFLIKT: Kategorie hat fremde Unterkategorien: " + cid);
        }
    }

    static void UndoCreateCategoriesCore(Project project, XmlElement command, XmlElement result, bool writes, XmlElement oldDoc, string newJournalPath, Action guard, string reversesReqId) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        ValidateUndoCreateCategories(project, oldDoc);
        var journal = BeginJournal(project, command, "create-categories", newJournalPath, true, "create-categories", reversesReqId);
        CitaviMacro.AtomicSave(journal, newJournalPath);
        var createdNodes = oldDoc.SelectNodes("created").Cast<XmlElement>().ToArray();
        int removed = 0;
        try {
            for (int i = createdNodes.Length - 1; i >= 0; i--) {
                guard();
                string cid = createdNodes[i].GetAttribute("id");
                Guid g = Guid.ParseExact(cid, "D");
                var cat = FindCategoryRecursive(project.Categories, g);
                if (cat == null) continue;
                var par = cat.ParentCategory;
                // P1.8: Persist pending removal intent BEFORE calling SDK Remove so interruption/exception never loses category identity!
                var remEl = journal.CreateElement("removed");
                remEl.SetAttribute("id", cid);
                remEl.SetAttribute("parentId", par == null ? "" : par.Id.ToString());
                remEl.SetAttribute("name", createdNodes[i].GetAttribute("name"));
                remEl.SetAttribute("state", "pending");
                journal.DocumentElement.AppendChild(remEl);
                CitaviMacro.AtomicSave(journal, newJournalPath);
                if (par == null) project.Categories.Remove(cat);
                else par.Categories.Remove(cat);
                if (FindCategoryRecursive(project.Categories, g) != null)
                    throw new InvalidOperationException("Kategorie wurde vom SDK nicht entfernt: " + cid);
                removed++;
                remEl.SetAttribute("state", "removed");
                journal.DocumentElement.SetAttribute("removedCount", removed.ToString(System.Globalization.CultureInfo.InvariantCulture));
                CitaviMacro.AtomicSave(journal, newJournalPath);
            }
            journal.DocumentElement.SetAttribute("state", "applied");
            journal.DocumentElement.SetAttribute("removedCount", removed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            CitaviMacro.AtomicSave(journal, newJournalPath);
            result.SetAttribute("removedCount", removed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", newJournalPath);
        } catch (Exception ex) {
            journal.DocumentElement.SetAttribute("state", "partial-failure");
            journal.DocumentElement.SetAttribute("removedCount", removed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, newJournalPath);
            result.SetAttribute("organizeOutcome", "partial-failure");
            throw;
        }
    }

    // --- 6. Add Reference Link (P1-4, P1-8, P3 intra-plan dup check) ---

    internal static List<RefLinkSpec> ValidateAddReferenceLinks(Project project, XmlElement command, int maxAffected) {
        var nodes = command.SelectNodes("link").Cast<XmlElement>().ToArray();
        if (nodes.Length < 1 || nodes.Length > maxAffected)
            throw new InvalidOperationException("add-reference-link erfordert 1 bis " + maxAffected + " Querverweise.");
        var specs = new List<RefLinkSpec>();
        var distinctRefs = new HashSet<string>(StringComparer.Ordinal);
        var intraPlanPairs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var el in nodes) {
            CheckSchema(el, new[] { "sourceReferenceId", "targetReferenceId", "notes", "sourceData", "relationType", "allowDuplicate" }, new[] { "notes" }, "link");
            if (el.SelectNodes("notes").Count > 1) throw new InvalidOperationException("Mehrdeutiges notes-Element in link.");
            var src = CitaviReadAndInspect.FindRef(project, el.GetAttribute("sourceReferenceId"));
            var dst = CitaviReadAndInspect.FindRef(project, el.GetAttribute("targetReferenceId"));
            if (src.Id == dst.Id) throw new InvalidOperationException("Querverweis darf nicht auf denselben Titel zeigen.");
            distinctRefs.Add(src.Id.ToString());
            distinctRefs.Add(dst.Id.ToString());
            bool allowDup = String.Equals(el.GetAttribute("allowDuplicate"), "true", StringComparison.Ordinal);
            string pairKey = src.Id + "->" + dst.Id;
            if (!allowDup) {
                if (!intraPlanPairs.Add(pairKey))
                    throw new InvalidOperationException("Doppelter Querverweis innerhalb desselben Plans: " + pairKey);
                bool dup = project.EntityLinks.Any(l => l.Indication == EntityLink.ReferenceLinkIndication && l.Source == src && l.Target == dst);
                if (dup) throw new InvalidOperationException("Identischer Querverweis existiert bereits zwischen " + src.Id + " und " + dst.Id);
            }
            string notes = el["notes"] != null ? CitaviMacro.ReadScalar(el["notes"]) : (el.GetAttribute("notes") ?? "");
            string sourceData = el.GetAttribute("sourceData") ?? "";
            string relTypeStr = el.GetAttribute("relationType") ?? "";
            if (!String.IsNullOrEmpty(notes)) CitaviMacro.ValidateValue(notes, "notes");
            if (!String.IsNullOrEmpty(sourceData)) CitaviMacro.ValidateValue(sourceData, "sourceData");
            object parsedRelType = null;
            if (!String.IsNullOrEmpty(relTypeStr))
                parsedRelType = ParseStrictEnumForProperty(typeof(EntityLink), "RelationType", relTypeStr, "EntityLink");
            specs.Add(new RefLinkSpec { Source = src, Target = dst, Notes = notes, SourceData = sourceData, ParsedRelationType = parsedRelType });
        }
        if (distinctRefs.Count > maxAffected)
            throw new InvalidOperationException("add-reference-link ueberschreitet Obergrenze betroffener Titel (" + maxAffected + ").");
        return specs;
    }

    public static void AddReferenceLinks(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var specs = ValidateAddReferenceLinks(project, command, maxAffected);

        var journal = BeginJournal(project, command, "add-reference-link", journalPath, false, null, null);
        CitaviMacro.AtomicSave(journal, journalPath);
        var created = new List<EntityLink>();
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            var replyDoc = result.OwnerDocument;
            foreach (var s in specs) {
                guard();
                var link = new EntityLink(project);
                link.Source = s.Source;
                link.Target = s.Target;
                link.Indication = EntityLink.ReferenceLinkIndication;
                if (!String.IsNullOrEmpty(s.Notes)) CitaviReadAndInspect.RequireSetProp(link, "Notes", s.Notes, "EntityLink");
                if (!String.IsNullOrEmpty(s.SourceData)) CitaviReadAndInspect.RequireSetProp(link, "SourceData", s.SourceData, "EntityLink");
                if (s.ParsedRelationType != null) CitaviReadAndInspect.RequireSetProp(link, "RelationType", s.ParsedRelationType, "EntityLink");
                project.EntityLinks.Add(link);
                created.Add(link);
                var je = journal.CreateElement("createdLink");
                je.SetAttribute("id", link.Id.ToString());
                je.SetAttribute("sourceReferenceId", s.Source.Id.ToString());
                je.SetAttribute("targetReferenceId", s.Target.Id.ToString());
                je.SetAttribute("applied", "true");
                journal.DocumentElement.AppendChild(je);
                CitaviMacro.AtomicSave(journal, journalPath);
                var re = replyDoc.CreateElement("createdLink");
                re.SetAttribute("id", link.Id.ToString());
                re.SetAttribute("sourceReferenceId", s.Source.Id.ToString());
                re.SetAttribute("targetReferenceId", s.Target.Id.ToString());
                result.AppendChild(re);
            }
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("createdCount", created.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            bool rolledBackAll = true;
            for (int i = created.Count - 1; i >= 0; i--) {
                try {
                    project.EntityLinks.Remove(created[i]);
                    if (project.EntityLinks.Contains(created[i])) rolledBackAll = false;
                } catch {
                    rolledBackAll = false;
                }
            }
            journal.DocumentElement.SetAttribute("state", rolledBackAll ? "rolled-back" : "rollback-incomplete");
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    // --- 7. Add & Update Tasks (P1-3 rollback, P1-4, P1-8 strict pre-parsing, P3 AssignedTo validation) ---

    internal static List<AddTaskSpec> ValidateAddTasks(Project project, XmlElement command, int maxAffected) {
        var nodes = command.SelectNodes("task").Cast<XmlElement>().ToArray();
        if (nodes.Length < 1 || nodes.Length > maxAffected)
            throw new InvalidOperationException("add-task erfordert 1 bis " + maxAffected + " Aufgaben.");
        var specs = new List<AddTaskSpec>();
        var distinctRefs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var el in nodes) {
            CheckSchema(el, new[] { "referenceId", "name", "notes", "dueDate", "importance", "state", "assignedTo" }, new[] { "notes" }, "task");
            if (el.SelectNodes("notes").Count > 1) throw new InvalidOperationException("Mehrdeutiges notes-Element in task.");
            string name = (el.GetAttribute("name") ?? "").Trim();
            CitaviMacro.ValidateValue(name, "task.name");
            if (String.IsNullOrEmpty(name)) throw new InvalidOperationException("Aufgabenname fehlt.");
            string refId = (el.GetAttribute("referenceId") ?? "").Trim();
            var r = String.IsNullOrEmpty(refId) ? null : CitaviReadAndInspect.FindRef(project, refId);
            if (r != null) distinctRefs.Add(r.Id.ToString());
            string notes = el["notes"] != null ? CitaviMacro.ReadScalar(el["notes"]) : (el.GetAttribute("notes") ?? "");
            if (!String.IsNullOrEmpty(notes)) CitaviMacro.ValidateValue(notes, "task.notes");
            string assignedTo = el.GetAttribute("assignedTo") ?? "";
            if (!String.IsNullOrEmpty(assignedTo)) CitaviMacro.ValidateValue(assignedTo, "task.assignedTo");
            DateTime? parsedDue = null;
            string dueRaw = el.GetAttribute("dueDate") ?? "";
            if (!String.IsNullOrWhiteSpace(dueRaw)) parsedDue = ParseStrictDueDate(dueRaw);
            object parsedImp = null;
            string impRaw = el.GetAttribute("importance") ?? "";
            if (!String.IsNullOrWhiteSpace(impRaw)) parsedImp = ParseStrictEnumForProperty(typeof(TaskItem), "Importance", impRaw, "TaskItem");
            object parsedState = null;
            string stateRaw = el.GetAttribute("state") ?? "";
            if (!String.IsNullOrWhiteSpace(stateRaw)) parsedState = ParseStrictEnumForProperty(typeof(TaskItem), "State", stateRaw, "TaskItem");
            specs.Add(new AddTaskSpec {
                Reference = r, Name = name, Notes = notes,
                ParsedDueDate = parsedDue, ParsedImportance = parsedImp, ParsedState = parsedState,
                AssignedTo = assignedTo
            });
        }
        if (distinctRefs.Count > maxAffected)
            throw new InvalidOperationException("add-task ueberschreitet Obergrenze betroffener Titel (" + maxAffected + ").");
        return specs;
    }

    public static void AddTasks(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var specs = ValidateAddTasks(project, command, maxAffected);

        var journal = BeginJournal(project, command, "add-task", journalPath, false, null, null);
        CitaviMacro.AtomicSave(journal, journalPath);
        var created = new List<Tuple<Reference, TaskItem>>();
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            var replyDoc = result.OwnerDocument;
            foreach (var s in specs) {
                guard();
                TaskItem task;
                if (s.Reference != null) {
                    task = s.Reference.Tasks.Add(s.Name);
                } else {
                    task = new TaskItem(project, s.Name);
                    project.Tasks.Add(task);
                }
                created.Add(Tuple.Create(s.Reference, task));
                if (!String.IsNullOrEmpty(s.Notes)) CitaviReadAndInspect.RequireSetProp(task, "Notes", s.Notes, "TaskItem");
                if (s.ParsedDueDate.HasValue) CitaviReadAndInspect.RequireSetProp(task, "DueDate", s.ParsedDueDate.Value, "TaskItem");
                if (s.ParsedImportance != null) CitaviReadAndInspect.RequireSetProp(task, "Importance", s.ParsedImportance, "TaskItem");
                if (s.ParsedState != null) CitaviReadAndInspect.RequireSetProp(task, "State", s.ParsedState, "TaskItem");
                if (!String.IsNullOrEmpty(s.AssignedTo)) CitaviReadAndInspect.RequireSetProp(task, "AssignedTo", s.AssignedTo, "TaskItem");
                var je = journal.CreateElement("createdTask");
                je.SetAttribute("id", task.Id.ToString());
                if (s.Reference != null) je.SetAttribute("referenceId", s.Reference.Id.ToString());
                je.SetAttribute("applied", "true");
                journal.DocumentElement.AppendChild(je);
                CitaviMacro.AtomicSave(journal, journalPath);
                var re = replyDoc.CreateElement("createdTask");
                re.SetAttribute("id", task.Id.ToString());
                if (s.Reference != null) re.SetAttribute("referenceId", s.Reference.Id.ToString());
                result.AppendChild(re);
            }
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("createdCount", created.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            bool rolledBackAll = true;
            for (int i = created.Count - 1; i >= 0; i--) {
                try {
                    if (created[i].Item1 != null) {
                        created[i].Item1.Tasks.Remove(created[i].Item2);
                        if (created[i].Item1.Tasks.Contains(created[i].Item2)) rolledBackAll = false;
                    } else {
                        project.Tasks.Remove(created[i].Item2);
                        if (project.Tasks.Contains(created[i].Item2)) rolledBackAll = false;
                    }
                } catch {
                    rolledBackAll = false;
                }
            }
            journal.DocumentElement.SetAttribute("state", rolledBackAll ? "rolled-back" : "rollback-incomplete");
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    internal static List<UpdateTaskSpec> ValidateUpdateTasks(Project project, XmlElement command, int maxAffected) {
        var nodes = command.SelectNodes("task").Cast<XmlElement>().ToArray();
        if (nodes.Length < 1 || nodes.Length > maxAffected)
            throw new InvalidOperationException("update-task erfordert 1 bis " + maxAffected + " Aufgaben.");
        var specs = new List<UpdateTaskSpec>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var distinctRefs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var el in nodes) {
            CheckSchema(el, new[] { "id", "expectedName", "name", "expectedState", "state", "expectedImportance", "importance" }, new[] { "expectedNotes", "notes" }, "task");
            if (el.SelectNodes("notes").Count > 1 || el.SelectNodes("expectedNotes").Count > 1)
                throw new InvalidOperationException("Mehrdeutige notes-Elemente in update-task.");
            string id = el.GetAttribute("id");
            Guid g;
            if (!Guid.TryParseExact(id, "D", out g) || !seen.Add(id)) throw new InvalidOperationException("Ungueltige oder doppelte Task-ID: " + id);
            var task = project.AllTaskItems.FirstOrDefault(x => x.Id == g);
            if (task == null) throw new InvalidOperationException("Aufgabe nicht im Projekt: " + id);
            if (task.Reference != null) distinctRefs.Add(task.Reference.Id.ToString());
            var s = new UpdateTaskSpec {
                Task = task,
                BeforeName = task.Name ?? "",
                BeforeState = CitaviReadAndInspect.GetStr(task, "State"),
                BeforeStateObj = CitaviReadAndInspect.GetProp(task, "State"),
                BeforeImportance = CitaviReadAndInspect.GetStr(task, "Importance"),
                BeforeImportanceObj = CitaviReadAndInspect.GetProp(task, "Importance"),
                BeforeNotes = CitaviReadAndInspect.GetStr(task, "Notes")
            };
            s.AfterName = s.BeforeName; s.AfterState = s.BeforeState; s.AfterImportance = s.BeforeImportance; s.AfterNotes = s.BeforeNotes;
            if (el.HasAttribute("name")) {
                if (!el.HasAttribute("expectedName") || el.GetAttribute("expectedName") != s.BeforeName) throw new InvalidOperationException("ALTWERTKONFLIKT: Task.Name (" + id + ").");
                s.AfterName = el.GetAttribute("name"); CitaviMacro.ValidateValue(s.AfterName, "task.name"); s.ChangeName = true;
            }
            if (el.HasAttribute("state")) {
                if (!el.HasAttribute("expectedState") || !String.Equals(el.GetAttribute("expectedState"), s.BeforeState, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Task.State (" + id + ").");
                // P1-8: Parse strictly BEFORE mutation!
                s.AfterStateObj = ParseStrictEnumForProperty(typeof(TaskItem), "State", el.GetAttribute("state"), "TaskItem");
                s.AfterState = s.AfterStateObj.ToString();
                s.ChangeState = true;
            }
            if (el.HasAttribute("importance")) {
                if (!el.HasAttribute("expectedImportance") || !String.Equals(el.GetAttribute("expectedImportance"), s.BeforeImportance, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Task.Importance (" + id + ").");
                s.AfterImportanceObj = ParseStrictEnumForProperty(typeof(TaskItem), "Importance", el.GetAttribute("importance"), "TaskItem");
                s.AfterImportance = s.AfterImportanceObj.ToString();
                s.ChangeImportance = true;
            }
            if (el["notes"] != null) {
                if (el["expectedNotes"] == null || CitaviMacro.ReadScalar(el["expectedNotes"]) != s.BeforeNotes)
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Task.Notes (" + id + ").");
                s.AfterNotes = CitaviMacro.ReadScalar(el["notes"]); CitaviMacro.ValidateValue(s.AfterNotes, "task.notes"); s.ChangeNotes = true;
            }
            if (!s.ChangeName && !s.ChangeState && !s.ChangeImportance && !s.ChangeNotes)
                throw new InvalidOperationException("Keine zu aendernden Aufgabenfelder angegeben.");
            specs.Add(s);
        }
        if (distinctRefs.Count > maxAffected)
            throw new InvalidOperationException("update-task ueberschreitet Obergrenze betroffener Titel (" + maxAffected + ").");
        return specs;
    }

    public static void UpdateTasks(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected) {
        UpdateTasksCore(project, command, result, writes, journalPath, guard, maxAffected, false, null);
    }

    static void UpdateTasksCore(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, int maxAffected, bool isUndo, string reversesReqId) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var specs = ValidateUpdateTasks(project, command, maxAffected);

        var journal = BeginJournal(project, command, "update-task", journalPath, isUndo, "update-task", reversesReqId);
        foreach (var s in specs) {
            var je = journal.CreateElement("task");
            je.SetAttribute("id", s.Task.Id.ToString());
            if (s.Task.Reference != null) je.SetAttribute("referenceId", s.Task.Reference.Id.ToString());
            je.SetAttribute("applied", "false");
            if (s.ChangeName) { je.SetAttribute("beforeName", s.BeforeName); je.SetAttribute("afterName", s.AfterName); }
            if (s.ChangeState) { je.SetAttribute("beforeState", s.BeforeState); je.SetAttribute("afterState", s.AfterState); }
            if (s.ChangeImportance) { je.SetAttribute("beforeImportance", s.BeforeImportance); je.SetAttribute("afterImportance", s.AfterImportance); }
            if (s.ChangeNotes) { CitaviReadAndInspect.AppendScalarChild(je, "beforeNotes", s.BeforeNotes); CitaviReadAndInspect.AppendScalarChild(je, "afterNotes", s.AfterNotes); }
            journal.DocumentElement.AppendChild(je);
            s.JournalEntry = je;
        }
        CitaviMacro.AtomicSave(journal, journalPath);

        var applied = new List<UpdateTaskSpec>();
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            foreach (var s in specs) {
                guard();
                applied.Add(s);
                if (s.ChangeName) s.Task.Name = s.AfterName;
                if (s.ChangeState) CitaviReadAndInspect.RequireSetProp(s.Task, "State", s.AfterStateObj, "TaskItem");
                if (s.ChangeImportance) CitaviReadAndInspect.RequireSetProp(s.Task, "Importance", s.AfterImportanceObj, "TaskItem");
                if (s.ChangeNotes) CitaviReadAndInspect.RequireSetProp(s.Task, "Notes", s.AfterNotes, "TaskItem");
                s.JournalEntry.SetAttribute("applied", "true");
                CitaviMacro.AtomicSave(journal, journalPath);
            }
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("updatedCount", specs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            // P1-3 & P1-1 (10.1-rc5): Full reverse-order in-run rollback checking guard BEFORE every write!
            bool rolledBackAll = true;
            bool guardBlocked = false;
            for (int i = applied.Count - 1; i >= 0; i--) {
                var s = applied[i];
                try { guard(); } catch { guardBlocked = true; rolledBackAll = false; break; }
                try {
                    if (s.ChangeName) s.Task.Name = s.BeforeName;
                    if (s.ChangeState && s.BeforeStateObj != null) CitaviReadAndInspect.RequireSetProp(s.Task, "State", s.BeforeStateObj, "TaskItem");
                    if (s.ChangeImportance && s.BeforeImportanceObj != null) CitaviReadAndInspect.RequireSetProp(s.Task, "Importance", s.BeforeImportanceObj, "TaskItem");
                    if (s.ChangeNotes) CitaviReadAndInspect.RequireSetProp(s.Task, "Notes", s.BeforeNotes, "TaskItem");
                    bool ok = (!s.ChangeName || s.Task.Name == s.BeforeName) &&
                        (!s.ChangeState || CitaviReadAndInspect.GetStr(s.Task, "State") == s.BeforeState) &&
                        (!s.ChangeImportance || CitaviReadAndInspect.GetStr(s.Task, "Importance") == s.BeforeImportance) &&
                        (!s.ChangeNotes || CitaviReadAndInspect.GetStr(s.Task, "Notes") == s.BeforeNotes);
                    if (!ok) rolledBackAll = false;
                } catch {
                    rolledBackAll = false;
                }
            }
            journal.DocumentElement.SetAttribute("state", guardBlocked ? "rollback-blocked-by-guard" : (rolledBackAll ? "rolled-back" : "rollback-incomplete"));
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    // --- 8. Add Saved Search (P2-11: RequireSetProp + full in-run rollback) ---

    internal static SavedSearchSpec ValidateAddSavedSearch(Project project, XmlElement command) {
        if (command.SelectNodes("savedSearch").Count != 1)
            throw new InvalidOperationException("Genau ein savedSearch-Element erforderlich.");
        var spec = command["savedSearch"];
        CheckSchema(spec, new[] { "name", "query", "matchCase", "matchWholeWord" }, new[] { "query" }, "savedSearch");
        if (spec.SelectNodes("query").Count > 1) throw new InvalidOperationException("Mehrdeutiges query-Element in savedSearch.");
        string name = (spec.GetAttribute("name") ?? "").Trim();
        string query = spec["query"] != null ? CitaviMacro.ReadScalar(spec["query"]) : (spec.GetAttribute("query") ?? "");
        CitaviMacro.ValidateValue(name, "savedSearch.name");
        CitaviMacro.ValidateValue(query, "savedSearch.query");
        if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(query))
            throw new InvalidOperationException("Name und Query fuer gespeicherte Suche erforderlich.");
        bool? matchCase = spec.HasAttribute("matchCase") ? (bool?)ParseStrictBool(spec.GetAttribute("matchCase"), "matchCase") : null;
        bool? matchWholeWord = spec.HasAttribute("matchWholeWord") ? (bool?)ParseStrictBool(spec.GetAttribute("matchWholeWord"), "matchWholeWord") : null;
        object col = CitaviReadAndInspect.GetProp(project.ProjectSettings, "SavedSearches");
        if (col == null) throw new InvalidOperationException("ProjectSettings.SavedSearches nicht verfuegbar.");
        foreach (object existing in (System.Collections.IEnumerable)col) {
            if (String.Equals(CitaviReadAndInspect.GetStr(existing, "Name"), name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Gespeicherte Suche mit diesem Namen existiert bereits: " + name);
        }
        var ssType = CitaviReadAndInspect.FindLoadedType("SwissAcademic.Citavi.SavedSearch");
        if (ssType == null) throw new InvalidOperationException("SavedSearch-Typ im SDK nicht gefunden.");
        var addMethod = col.GetType().GetMethod("Add", new[] { ssType });
        if (addMethod == null) throw new InvalidOperationException("SavedSearches.Add nicht gefunden.");
        return new SavedSearchSpec { Collection = col, SavedSearchType = ssType, AddMethod = addMethod, Name = name, Query = query, MatchCase = matchCase, MatchWholeWord = matchWholeWord };
    }

    public static void AddSavedSearch(Project project, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard) {
        if (!writes) throw new InvalidOperationException("Schreibfreigabe fehlt.");
        if (guard == null) guard = delegate { };
        guard();
        var s = ValidateAddSavedSearch(project, command);

        var journal = BeginJournal(project, command, "add-saved-search", journalPath, false, null, null);
        CitaviMacro.AtomicSave(journal, journalPath);
        object created = null;
        try {
            journal.DocumentElement.SetAttribute("state", "applying");
            CitaviMacro.AtomicSave(journal, journalPath);
            guard();
            object ss = Activator.CreateInstance(s.SavedSearchType);
            CitaviReadAndInspect.RequireSetProp(ss, "Name", s.Name, "SavedSearch");
            CitaviReadAndInspect.RequireSetProp(ss, "Query", s.Query, "SavedSearch");
            if (s.MatchCase.HasValue) CitaviReadAndInspect.RequireSetProp(ss, "MatchCase", s.MatchCase.Value, "SavedSearch");
            if (s.MatchWholeWord.HasValue) CitaviReadAndInspect.RequireSetProp(ss, "MatchWholeWord", s.MatchWholeWord.Value, "SavedSearch");
            s.AddMethod.Invoke(s.Collection, new object[] { ss });
            created = ss;
            var je = journal.CreateElement("createdSavedSearch");
            je.SetAttribute("name", s.Name);
            je.SetAttribute("applied", "true");
            journal.DocumentElement.AppendChild(je);
            journal.DocumentElement.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(journal, journalPath);
            result.SetAttribute("name", s.Name);
            result.SetAttribute("journal", journalPath);
        } catch (Exception ex) {
            bool rolledBack = true;
            if (created != null) {
                try {
                    var rem = s.Collection.GetType().GetMethod("Remove", new[] { s.SavedSearchType });
                    if (rem == null) rolledBack = false;
                    else {
                        object rVal = rem.Invoke(s.Collection, new object[] { created });
                        if (rVal is bool && !(bool)rVal) rolledBack = false;
                    }
                } catch {
                    rolledBack = false;
                }
            }
            journal.DocumentElement.SetAttribute("state", rolledBack ? "rolled-back" : "rollback-incomplete");
            journal.DocumentElement.SetAttribute("error", CitaviReadAndInspect.SafeAttr(ex.GetBaseException().Message));
            CitaviMacro.AtomicSave(journal, journalPath);
            throw;
        }
    }

    // --- 9. Pure Dry-Run Entry Point for WritePlans.Prepare (P2-1) ---

    public static void ValidatePlanCommand(Project project, XmlElement command, int maxCategoryActions, int maxAffected, bool canonicalizePlan = false) {
        string op = command.GetAttribute("operation");
        if (canonicalizePlan) {
            if (op == "reorder-categories" && command["reorderCategories"] != null) {
                var rc = command["reorderCategories"];
                rc.SetAttribute("expectedOrder", String.Join(",", SplitCsv(rc.GetAttribute("expectedOrder"))));
                rc.SetAttribute("targetOrder", String.Join(",", SplitCsv(rc.GetAttribute("targetOrder"))));
            } else if (op == "reorder-organizer" && command["reorderOrganizer"] != null) {
                var ro = command["reorderOrganizer"];
                ro.SetAttribute("expectedOrder", String.Join(",", SplitCsv(ro.GetAttribute("expectedOrder"))));
                ro.SetAttribute("targetOrder", String.Join(",", SplitCsv(ro.GetAttribute("targetOrder"))));
            } else if (op == "assign-groups" || op == "assign-keywords" || op == "assign-categories-batch") {
                foreach (XmlElement a in command.SelectNodes("assignment")) {
                    if (a.HasAttribute("expectedIds")) a.SetAttribute("expectedIds", String.Join(",", SplitCsv(a.GetAttribute("expectedIds"))));
                    if (a.HasAttribute("targetIds")) a.SetAttribute("targetIds", String.Join(",", SplitCsv(a.GetAttribute("targetIds"))));
                }
            }
        }
        if (op == "reorder-categories") ValidateReorderCategories(project, command, maxCategoryActions);
        else if (op == "reorder-organizer") ValidateReorderOrganizer(project, command, maxCategoryActions);
        else if (op == "add-subheading") ValidateAddSubheading(project, command);
        else if (op == "set-citation-style") ValidateSetCitationStyle(project, command);
        else if (op == "assign-groups") ValidateAssignTag(project, command, maxAffected, true, false, false);
        else if (op == "assign-keywords") ValidateAssignTag(project, command, maxAffected, false, false, false);
        else if (op == "assign-categories-batch") ValidateAssignTag(project, command, maxAffected, false, false, true);
        else if (op == "create-categories") ValidateCreateCategories(project, command, maxCategoryActions);
        else if (op == "add-reference-link") ValidateAddReferenceLinks(project, command, maxAffected);
        else if (op == "add-task") ValidateAddTasks(project, command, maxAffected);
        else if (op == "update-task") ValidateUpdateTasks(project, command, maxAffected);
        else if (op == "add-saved-search") ValidateAddSavedSearch(project, command);
        else throw new InvalidOperationException("Unbekannte Organisations-Planoperation: " + op);
    }

    // --- 10. Undo Organize / Style (P1-6: writes operation="undo-organize", never allows Undo-of-Undo; P2-2 dry-run in Prepare) ---

    internal static XmlElement BuildUndoOrganizeCommand(Project project, XmlElement oldDoc, string projectPath, string requestId, string writePlanSha256, out string op, out string oldReqId) {
        if (oldDoc == null || oldDoc.Name != "organizeJournal" || oldDoc.GetAttribute("state") != "applied")
            throw new InvalidOperationException("Ursprungs-Organisationsjournal ist nicht im Zustand applied.");
        if (oldDoc.GetAttribute("projectKey") != (project.Key ?? ""))
            throw new InvalidOperationException("Organisationsjournal gehoert zu einem anderen Projekt.");
        op = oldDoc.GetAttribute("operation");
        oldReqId = oldDoc.GetAttribute("requestId");
        if (op == "undo-organize")
            throw new InvalidOperationException("Undo von Undo ist gesperrt.");
        var revDoc = new XmlDocument { XmlResolver = null, PreserveWhitespace = true };
        revDoc.LoadXml("<command/>");
        var root = revDoc.DocumentElement;
        root.SetAttribute("operation", op);
        root.SetAttribute("projectPath", projectPath ?? "");
        root.SetAttribute("requestId", requestId ?? "");
        if (!String.IsNullOrEmpty(writePlanSha256)) root.SetAttribute("writePlanSha256", writePlanSha256);
        if (op == "reorder-categories") {
            var s = oldDoc["reorderCategories"];
            if (s == null) throw new InvalidOperationException("reorderCategories-Knoten fehlt im Journal.");
            var n = revDoc.CreateElement("reorderCategories");
            n.SetAttribute("parentCategoryId", s.GetAttribute("parentCategoryId"));
            n.SetAttribute("expectedOrder", s.GetAttribute("afterOrder"));
            n.SetAttribute("targetOrder", s.GetAttribute("beforeOrder"));
            root.AppendChild(n);
        } else if (op == "reorder-organizer") {
            var s = oldDoc["reorderOrganizer"];
            if (s == null) throw new InvalidOperationException("reorderOrganizer-Knoten fehlt im Journal.");
            var n = revDoc.CreateElement("reorderOrganizer");
            n.SetAttribute("categoryId", s.GetAttribute("categoryId"));
            n.SetAttribute("expectedAutoSort", s.GetAttribute("afterAutoSort"));
            n.SetAttribute("targetAutoSort", s.GetAttribute("beforeAutoSort"));
            n.SetAttribute("expectedOrder", s.GetAttribute("afterOrder"));
            n.SetAttribute("targetOrder", s.GetAttribute("beforeOrder"));
            root.AppendChild(n);
        } else if (op == "set-citation-style") {
            var s = oldDoc["citationStyle"];
            if (s == null) throw new InvalidOperationException("citationStyle-Knoten fehlt im Journal.");
            var n = revDoc.CreateElement("citationStyle");
            n.SetAttribute("expectedStyleId", s.GetAttribute("afterStyleId"));
            n.SetAttribute("targetStyleId", s.GetAttribute("beforeStyleId"));
            root.AppendChild(n);
        } else if (op == "assign-groups" || op == "assign-keywords" || op == "assign-categories-batch") {
            foreach (XmlElement a in oldDoc.SelectNodes("assignment")) {
                var n = revDoc.CreateElement("assignment");
                n.SetAttribute("referenceId", a.GetAttribute("referenceId"));
                n.SetAttribute("expectedIds", a.GetAttribute("afterIds"));
                n.SetAttribute("targetIds", a.GetAttribute("beforeIds"));
                if (String.IsNullOrWhiteSpace(a.GetAttribute("beforeIds"))) n.SetAttribute("allowClear", "true");
                root.AppendChild(n);
            }
        } else if (op == "create-categories") {
            return root;
        } else if (op == "update-task") {
            foreach (XmlElement t in oldDoc.SelectNodes("task")) {
                var n = revDoc.CreateElement("task");
                n.SetAttribute("id", t.GetAttribute("id"));
                if (t.HasAttribute("beforeName")) { n.SetAttribute("expectedName", t.GetAttribute("afterName")); n.SetAttribute("name", t.GetAttribute("beforeName")); }
                if (t.HasAttribute("beforeState")) { n.SetAttribute("expectedState", t.GetAttribute("afterState")); n.SetAttribute("state", t.GetAttribute("beforeState")); }
                if (t.HasAttribute("beforeImportance")) { n.SetAttribute("expectedImportance", t.GetAttribute("afterImportance")); n.SetAttribute("importance", t.GetAttribute("beforeImportance")); }
                if (t["beforeNotes"] != null && t["afterNotes"] != null) {
                    CitaviReadAndInspect.AppendScalarChild(n, "expectedNotes", CitaviMacro.ReadScalar(t["afterNotes"]));
                    CitaviReadAndInspect.AppendScalarChild(n, "notes", CitaviMacro.ReadScalar(t["beforeNotes"]));
                }
                root.AppendChild(n);
            }
        } else {
            throw new InvalidOperationException("Operation ist additiv und nicht ueber undo-organize ruecknehmbar (Archiv-Rueckweg verwenden): " + op);
        }
        return root;
    }

    // P2-2: Validate stale undo-organize already in WritePlans.Prepare before storing any attempt!
    public static void ValidateUndoOrganize(Project project, string oldJournalPath, int maxCategoryActions, int maxAffected) {
        if (!File.Exists(oldJournalPath)) throw new FileNotFoundException("Ursprungs-Organisationsjournal fehlt: " + oldJournalPath);
        var oldDoc = CitaviMacro.LoadXml(oldJournalPath).DocumentElement;
        string op, oldReqId;
        var root = BuildUndoOrganizeCommand(project, oldDoc, "", "", "", out op, out oldReqId);
        if (op == "reorder-categories") ValidateReorderCategories(project, root, maxCategoryActions);
        else if (op == "reorder-organizer") ValidateReorderOrganizer(project, root, maxCategoryActions);
        else if (op == "set-citation-style") ValidateSetCitationStyle(project, root);
        else if (op == "assign-groups") ValidateAssignTag(project, root, maxAffected, true, true, false);
        else if (op == "assign-keywords") ValidateAssignTag(project, root, maxAffected, false, true, false);
        else if (op == "assign-categories-batch") ValidateAssignTag(project, root, maxAffected, false, true, true);
        else if (op == "create-categories") ValidateUndoCreateCategories(project, oldDoc);
        else if (op == "update-task") ValidateUpdateTasks(project, root, maxAffected);
        else throw new InvalidOperationException("Unbekannte Undo-Operation: " + op);
    }

    public static async System.Threading.Tasks.Task UndoOrganizeAtPathAsync(Project project, XmlElement command, XmlElement result, bool writes, string oldJournalPath, string newJournalPath, Action guard, int maxAffected, int maxCategoryActions = 100) {
        if (!File.Exists(oldJournalPath)) throw new FileNotFoundException("Ursprungs-Organisationsjournal fehlt: " + oldJournalPath);
        var oldDoc = CitaviMacro.LoadXml(oldJournalPath).DocumentElement;
        string op, oldReqId;
        var root = BuildUndoOrganizeCommand(project, oldDoc, command.GetAttribute("projectPath"), command.GetAttribute("requestId"), command.HasAttribute("writePlanSha256") ? command.GetAttribute("writePlanSha256") : null, out op, out oldReqId);
        if (op == "reorder-categories") {
            ReorderCategoriesCore(project, root, result, writes, newJournalPath, guard, maxCategoryActions, true, oldReqId);
        } else if (op == "reorder-organizer") {
            ReorderOrganizerCore(project, root, result, writes, newJournalPath, guard, maxCategoryActions, true, oldReqId);
        } else if (op == "set-citation-style") {
            await SetCitationStyleCoreAsync(project, root, result, writes, newJournalPath, guard, true, oldReqId);
        } else if (op == "assign-groups" || op == "assign-keywords" || op == "assign-categories-batch") {
            AssignTagCollectionCore(project, root, result, writes, newJournalPath, guard, maxAffected, op == "assign-groups", true, oldReqId, op == "assign-categories-batch");
        } else if (op == "create-categories") {
            UndoCreateCategoriesCore(project, root, result, writes, oldDoc, newJournalPath, guard, oldReqId);
        } else if (op == "update-task") {
            UpdateTasksCore(project, root, result, writes, newJournalPath, guard, maxAffected, true, oldReqId);
        } else {
            throw new InvalidOperationException("Operation ist additiv und nicht ueber undo-organize ruecknehmbar (Archiv-Rueckweg verwenden): " + op);
        }
    }

    internal sealed class ReorderCatSpec {
        public string ParentId;
        public CategoryHierarchyCollection Collection;
        public string[] BeforeOrder, TargetOrder;
    }

    internal sealed class ReorderOrgSpec {
        public Category Category;
        public bool BeforeAutoSort, TargetAutoSort;
        public string[] BeforeOrder, TargetOrder;
    }

    internal sealed class SubheadingSpec {
        public Category Category;
        public string Title, Position;
        public KnowledgeItem AfterItem;
        public bool BeforeAutoSort;
    }

    internal sealed class CitationStyleSpec {
        public object Settings, BeforeStyleObj, TargetStyleObj;
        public System.Reflection.MethodInfo ChangeMethod;
        public string BeforeStyleId, TargetStyleId;
    }

    internal sealed class TagAssignSpec {
        public Reference Reference;
        public string[] BeforeIds, AfterIds;
        public List<Category> BeforeCategories;
        public List<Group> BeforeGroups;
        public List<Keyword> BeforeKeywords;
        public List<Category> TargetCategories = new List<Category>();
        public List<Group> TargetGroups = new List<Group>();
        public List<Keyword> TargetKeywords = new List<Keyword>();
        public XmlElement JournalEntry;
    }

    internal sealed class RefLinkSpec {
        public Reference Source, Target;
        public string Notes, SourceData;
        public object ParsedRelationType;
    }

    internal sealed class AddTaskSpec {
        public Reference Reference;
        public string Name, Notes, AssignedTo;
        public DateTime? ParsedDueDate;
        public object ParsedImportance, ParsedState;
    }

    internal sealed class UpdateTaskSpec {
        public TaskItem Task;
        public bool ChangeName, ChangeState, ChangeImportance, ChangeNotes;
        public string BeforeName, AfterName, BeforeState, AfterState, BeforeImportance, AfterImportance, BeforeNotes, AfterNotes;
        public object BeforeStateObj, AfterStateObj, BeforeImportanceObj, AfterImportanceObj;
        public XmlElement JournalEntry;
    }

    internal sealed class SavedSearchSpec {
        public object Collection;
        public Type SavedSearchType;
        public System.Reflection.MethodInfo AddMethod;
        public string Name, Query;
        public bool? MatchCase, MatchWholeWord;
    }
}
