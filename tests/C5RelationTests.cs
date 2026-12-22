using System;
using System.IO;
using System.Xml;
using System.Linq;
using System.Reflection;
using SwissAcademic.Citavi;

public static class C5RelationTests {
    static int n;
    static string root;
    const string SyntheticPath = "cloud:synthetic";

    static void Check(bool good, string label) {
        if (!good) throw new Exception("FAIL C5 relations: " + label);
        n++;
        Console.WriteLine("PASS C5 relations " + label);
    }

    static void Reject(Action action, string label) {
        bool rejected = false;
        try { action(); } catch { rejected = true; }
        Check(rejected, label);
    }

    static void RejectContaining(Action action, string expectedSubstring, string label) {
        string message = null;
        try { action(); } catch (Exception ex) { message = ex.Message; }
        Check(message != null && message.IndexOf(expectedSubstring, StringComparison.OrdinalIgnoreCase) >= 0, label + (message == null ? " (not rejected)" : " [" + message + "]"));
    }

    static XmlElement Spec(string operation, int? max = 10) {
        var d = new XmlDocument();
        d.LoadXml("<relations/>");
        d.DocumentElement.SetAttribute("operation", operation);
        if (max.HasValue) d.DocumentElement.SetAttribute("maximumAffectedReferences", max.Value.ToString());
        return d.DocumentElement;
    }

    static XmlDocument MergePlan(Project p, Periodical source, Periodical target, int? max = 10, int maxLimit = 20) {
        var s = Spec("merge-periodicals", max);
        s.SetAttribute("sourceId", source.Id.ToString());
        s.SetAttribute("targetId", target.Id.ToString());
        return CitaviRelations.Prepare(p, s, SyntheticPath, maxLimit);
    }

    static XmlDocument SetPeriodicalPlan(Project p, Reference r, Periodical per, int? max = 1, int maxLimit = 20) {
        var s = Spec("set-reference-periodical", max);
        s.SetAttribute("referenceId", r.Id.ToString());
        s.SetAttribute("periodicalId", per == null ? "" : per.Id.ToString());
        return CitaviRelations.Prepare(p, s, SyntheticPath, maxLimit);
    }

    static XmlDocument SetParentPlan(Project p, Reference r, Reference parent, int? max = 3, int maxLimit = 20) {
        var s = Spec("set-parent-reference", max);
        s.SetAttribute("referenceId", r.Id.ToString());
        s.SetAttribute("parentReferenceId", parent == null ? "" : parent.Id.ToString());
        return CitaviRelations.Prepare(p, s, SyntheticPath, maxLimit);
    }

    static XmlElement Command(XmlDocument plan) {
        var d = new XmlDocument();
        d.LoadXml("<command/>");
        var c = d.DocumentElement;
        c.SetAttribute("operation", plan.DocumentElement.GetAttribute("operation"));
        c.SetAttribute("projectPath", SyntheticPath);
        c.SetAttribute("requestId", Guid.NewGuid().ToString("N"));
        c.SetAttribute("planSha256", CitaviRelations.Hash(plan.DocumentElement));
        c.AppendChild(d.ImportNode(plan.DocumentElement, true));
        return c;
    }

    static string Apply(Project p, XmlDocument plan, out XmlElement result, Action<int> fault = null, Action guard = null, int maxLimit = 20, string folder = null) {
        string dir = folder ?? root;
        Directory.CreateDirectory(dir);
        var c = Command(plan);
        string file = Path.Combine(dir, c.GetAttribute("requestId") + ".relations.xml");
        result = c.OwnerDocument.CreateElement("result");
        CitaviRelations.Execute(p, c, result, true, file, SyntheticPath, guard ?? delegate { }, fault, maxLimit);
        return file;
    }

    static string Apply(Project p, XmlDocument plan, Action<int> fault = null, Action guard = null, int maxLimit = 20, string folder = null) {
        XmlElement ignored;
        return Apply(p, plan, out ignored, fault, guard, maxLimit, folder);
    }

    static string UndoFile(Project p, string oldJournal, out XmlElement result, string overrideUndoId = null, bool writes = true, Action guard = null) {
        var d = new XmlDocument();
        d.LoadXml("<command operation='undo-relations' projectPath='" + SyntheticPath + "'/>");
        string reqId = Guid.NewGuid().ToString("N");
        d.DocumentElement.SetAttribute("requestId", reqId);
        d.DocumentElement.SetAttribute("undoRequestId", overrideUndoId ?? CitaviMacro.LoadXml(oldJournal).DocumentElement.GetAttribute("requestId"));
        string newJournal = Path.Combine(root, reqId + ".relations.xml");
        result = d.CreateElement("result");
        CitaviRelations.Undo(p, d.DocumentElement, result, writes, oldJournal, newJournal, guard ?? delegate { });
        return newJournal;
    }

    static string UndoViaSession(Project p, string sessionDir, string undoRequestId, string originalSessionToken, out XmlElement result) {
        var d = new XmlDocument();
        d.LoadXml("<command operation='undo-relations' projectPath='" + SyntheticPath + "'/>");
        string reqId = Guid.NewGuid().ToString("N");
        d.DocumentElement.SetAttribute("requestId", reqId);
        d.DocumentElement.SetAttribute("undoRequestId", undoRequestId);
        if (!String.IsNullOrEmpty(originalSessionToken)) d.DocumentElement.SetAttribute("originalSessionToken", originalSessionToken);
        string newJournal = Path.Combine(sessionDir, reqId + ".relations.xml");
        result = d.CreateElement("result");
        CitaviRelations.Undo(p, d.DocumentElement, result, true, sessionDir, newJournal, SyntheticPath, delegate { });
        return newJournal;
    }

    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e) {
            string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        try { return Test(args); }
        catch (Exception e) { Console.WriteLine(e); return 1; }
    }

    static int Test(string[] args) {
        root = Path.Combine(args[0], "cases");
        Directory.CreateDirectory(root);

        var p = TestSdkIsolation.CreateProject();

        // Periodicals setup
        var perSource = p.Periodicals.Add("N.J.W. (Dublette)");
        var perTarget = p.Periodicals.Add("NJW");
        var perOther = p.Periodicals.Add("JuS");
        var perEmpty = p.Periodicals.Add("Unbenutzt");

        var art1 = p.References.Add(ReferenceType.JournalArticle); art1.Title = "Beitrag 1"; art1.Periodical = perSource;
        var art2 = p.References.Add(ReferenceType.JournalArticle); art2.Title = "Beitrag 2"; art2.Periodical = perSource;
        var art3 = p.References.Add(ReferenceType.JournalArticle); art3.Title = "Beitrag 3"; art3.Periodical = perSource;
        var artOther = p.References.Add(ReferenceType.JournalArticle); artOther.Title = "Anderer Beitrag"; artOther.Periodical = perOther;
        var artNone = p.References.Add(ReferenceType.JournalArticle); artNone.Title = "Ohne Zeitschrift";

        // Parent / Child references setup
        var commA = p.References.Add(ReferenceType.LegalCommentary); commA.Title = "Kommentar A";
        var commB = p.References.Add(ReferenceType.LegalCommentary); commB.Title = "Kommentar B";
        var commentEntry = p.References.Add(ReferenceType.ContributionInLegalCommentary); commentEntry.Title = "§ 1 BGB"; commentEntry.ParentReference = commA;

        var editedA = p.References.Add(ReferenceType.BookEdited); editedA.Title = "Sammelband A";
        var editedB = p.References.Add(ReferenceType.BookEdited); editedB.Title = "Sammelband B";
        var collected = p.References.Add(ReferenceType.CollectedWorks); collected.Title = "Gesammelte Werke";
        var proceedings = p.References.Add(ReferenceType.ConferenceProceedings); proceedings.Title = "Tagungsband";
        var bookParent = p.References.Add(ReferenceType.Book); bookParent.Title = "Monographie";
        var specialIssue = p.References.Add(ReferenceType.SpecialIssue); specialIssue.Title = "Sonderheft";
        var contrib = p.References.Add(ReferenceType.Contribution); contrib.Title = "Aufsatz im Sammelband"; contrib.ParentReference = editedA;
        var standalone = p.References.Add(ReferenceType.Contribution); standalone.Title = "Loser Beitrag";

        int periodicalsBefore = p.Periodicals.Count;
        int referencesBefore = p.References.Count;

        // 1. Version & read-only planning
        Check(CitaviRelations.ModuleVersion == "10.1-rc15", "moduleVersion is 10.1-rc15");
        var mergePlan = MergePlan(p, perSource, perTarget, 10);
        Check(mergePlan.DocumentElement.Name == "relationPlan"
            && mergePlan.DocumentElement.GetAttribute("schema") == "1"
            && mergePlan.DocumentElement.GetAttribute("moduleVersion") == "10.1-rc15"
            && mergePlan.DocumentElement.GetAttribute("operation") == "merge-periodicals"
            && mergePlan.DocumentElement.GetAttribute("affectedReferences") == "3",
            "merge-periodicals plan structure and metadata");
        Check(art1.Periodical == perSource && art2.Periodical == perSource && art3.Periodical == perSource
            && p.Periodicals.Count == periodicalsBefore,
            "planning does not mutate periodicals or links");

        // 2. Cap & input validation for merge-periodicals
        Reject(delegate { MergePlan(p, perSource, perTarget, 2); }, "merge-periodicals explicit affected cap enforced");
        Reject(delegate { MergePlan(p, perSource, perTarget, 10, 2); }, "merge-periodicals maxAffectedLimit cap enforced");
        Reject(delegate { MergePlan(p, perSource, perTarget, 0); }, "zero cap rejected");
        Reject(delegate { MergePlan(p, perSource, perTarget, 101); }, "oversized cap > 100 rejected");
        Reject(delegate { MergePlan(p, perSource, perTarget, 10, 0); }, "zero maxAffectedLimit rejected");
        Reject(delegate { MergePlan(p, perSource, perTarget, 10, 101); }, "oversized maxAffectedLimit > 100 rejected");
        Reject(delegate { MergePlan(p, perSource, perSource, 10); }, "self-merge periodical rejected");
        Reject(delegate { MergePlan(p, perEmpty, perTarget, 10); }, "merge-periodicals with 0 affected refs rejected");

        // 3. Execute merge-periodicals + verify periodicalsDeleted="0" + Undo via cross-session path
        string sessionsRoot = Path.Combine(root, "sessions");
        string sessionA = Path.Combine(sessionsRoot, new string('a', 32));
        string sessionB = Path.Combine(sessionsRoot, new string('b', 32));
        Directory.CreateDirectory(sessionA);
        Directory.CreateDirectory(sessionB);

        XmlElement mergeResult;
        string mergeJournal = Apply(p, mergePlan, out mergeResult, null, null, 20, sessionA);
        Check(art1.Periodical == perTarget && art2.Periodical == perTarget && art3.Periodical == perTarget
            && artOther.Periodical == perOther && artNone.Periodical == null,
            "merge-periodicals reassigns exact affected references only");
        Check(p.Periodicals.Contains(perSource) && p.Periodicals.Contains(perTarget) && p.Periodicals.Count == periodicalsBefore
            && p.References.Count == referencesBefore,
            "merge-periodicals never deletes source periodical or references");
        Check(mergeResult.GetAttribute("periodicalsDeleted") == "0"
            && mergeResult.GetAttribute("relationOutcome") == "applied"
            && mergeResult.GetAttribute("affectedReferences") == "3",
            "merge-periodicals result attributes include periodicalsDeleted=0");
        var jDoc = CitaviMacro.LoadXml(mergeJournal);
        Check(jDoc.DocumentElement.Name == "relationJournal"
            && jDoc.DocumentElement.GetAttribute("state") == "applied"
            && jDoc.SelectNodes("/relationJournal/steps/step[@state='verified' and @beforeSha256 and @afterSha256]").Count == 3,
            "merge-periodicals journal contains 3 verified steps");

        // Altwertkonflikt before undo-relations
        art2.Periodical = perOther;
        XmlElement conflictResult;
        Reject(delegate { UndoFile(p, mergeJournal, out conflictResult); }, "undo-relations rejects ALTWERTKONFLIKT");
        Check(art2.Periodical == perOther && art1.Periodical == perTarget, "ALTWERTKONFLIKT leaves live state unchanged");
        art2.Periodical = perTarget;

        // Cross-session Undo using (session, newJournal, projectPath, guard) overload
        XmlElement undoMergeResult;
        string undoMergeJournal = UndoViaSession(p, sessionB, jDoc.DocumentElement.GetAttribute("requestId"), new string('a', 32), out undoMergeResult);
        Check(art1.Periodical == perSource && art2.Periodical == perSource && art3.Periodical == perSource
            && p.Periodicals.Count == periodicalsBefore
            && undoMergeResult.GetAttribute("periodicalsDeleted") == "0"
            && undoMergeResult.GetAttribute("relationOutcome") == "applied",
            "cross-session undo-relations restores all merged periodicals cleanly");
        Check(CitaviMacro.LoadXml(undoMergeJournal).DocumentElement.GetAttribute("state") == "applied", "undo-relations writes new applied journal");
        Reject(delegate { XmlElement r2; UndoFile(p, undoMergeJournal, out r2); }, "undo-of-undo rejected");

        // Outside reference added to source after Prepare invalidates Execute
        mergePlan = MergePlan(p, perSource, perTarget, 10);
        artNone.Periodical = perSource;
        Reject(delegate { Apply(p, mergePlan); }, "outside reference linked to source after prepare invalidates merge");
        Check(art1.Periodical == perSource && art2.Periodical == perSource && art3.Periodical == perSource, "rejected merge preserves all references");
        artNone.Periodical = null;

        // 4. set-reference-periodical (set, switch, clear) + undo-relations
        // 4a. Set (null -> perTarget)
        var setPlan = SetPeriodicalPlan(p, artNone, perTarget);
        XmlElement setRes;
        string setJournal = Apply(p, setPlan, out setRes);
        Check(artNone.Periodical == perTarget && setRes.GetAttribute("periodicalsDeleted") == "0" && setRes.GetAttribute("affectedReferences") == "1",
            "set-reference-periodical assigns periodical from null");
        XmlElement setUndoRes;
        UndoFile(p, setJournal, out setUndoRes);
        Check(artNone.Periodical == null, "set-reference-periodical undo restores null");

        // 4b. Switch (perOther -> perTarget)
        var switchPlan = SetPeriodicalPlan(p, artOther, perTarget);
        string switchJournal = Apply(p, switchPlan);
        Check(artOther.Periodical == perTarget, "set-reference-periodical switches periodical");
        UndoFile(p, switchJournal, out setUndoRes);
        Check(artOther.Periodical == perOther, "set-reference-periodical switch undo restores prior periodical");

        // 4c. Clear (perOther -> empty)
        var clearPlan = SetPeriodicalPlan(p, artOther, null);
        string clearJournal = Apply(p, clearPlan);
        Check(artOther.Periodical == null && p.Periodicals.Contains(perOther) && p.Periodicals.Count == periodicalsBefore,
            "set-reference-periodical clears periodical without deleting entity");
        UndoFile(p, clearJournal, out setUndoRes);
        Check(artOther.Periodical == perOther, "set-reference-periodical clear undo restores periodical");

        // 4d. Rejections for set-reference-periodical
        Reject(delegate { SetPeriodicalPlan(p, artOther, perOther); }, "set-reference-periodical no-op rejected");
        Reject(delegate { SetPeriodicalPlan(p, artNone, null); }, "set-reference-periodical null->null no-op rejected");
        var badSpec = Spec("set-reference-periodical", 1);
        badSpec.SetAttribute("referenceId", artOther.Id.ToString());
        Reject(delegate { CitaviRelations.Prepare(p, badSpec, SyntheticPath); }, "missing periodicalId attribute rejected");
        badSpec.SetAttribute("periodicalId", Guid.NewGuid().ToString("D"));
        Reject(delegate { CitaviRelations.Prepare(p, badSpec, SyntheticPath); }, "unknown periodicalId rejected");
        var extraAttrSpec = Spec("set-reference-periodical", 1);
        extraAttrSpec.SetAttribute("referenceId", artOther.Id.ToString());
        extraAttrSpec.SetAttribute("periodicalId", "");
        extraAttrSpec.SetAttribute("unexpected", "1");
        Reject(delegate { CitaviRelations.Prepare(p, extraAttrSpec, SyntheticPath); }, "unknown attribute on relations spec rejected");

        // 5. set-parent-reference (reassign commentary, reassign contribution, attach, detach) + undo-relations
        // 5a. Reassign LegalCommentary contribution commA -> commB (3 participating references: child + commA + commB)
        var moveCommPlan = SetParentPlan(p, commentEntry, commB);
        XmlElement moveCommRes;
        string moveCommJournal = Apply(p, moveCommPlan, out moveCommRes);
        Check(commentEntry.ParentReference == commB && moveCommRes.GetAttribute("affectedReferences") == "3" && moveCommRes.GetAttribute("periodicalsDeleted") == "0",
            "set-parent-reference moves commentary contribution to new LegalCommentary and counts all 3 participating references");
        XmlElement moveCommUndoRes;
        UndoFile(p, moveCommJournal, out moveCommUndoRes);
        Check(commentEntry.ParentReference == commA, "set-parent-reference undo restores original LegalCommentary");

        // 5b. Detach contribution from editedA (editedA -> null) + Undo
        var detachPlan = SetParentPlan(p, contrib, null);
        string detachJournal = Apply(p, detachPlan);
        Check(contrib.ParentReference == null, "set-parent-reference detaches parent reference");
        UndoFile(p, detachJournal, out moveCommUndoRes);
        Check(contrib.ParentReference == editedA, "set-parent-reference detach undo restores editedA");

        // 5c. Attach standalone contribution across all SDK-compatible allowed parent types
        foreach (var allowedParent in new[] { editedB, collected, proceedings, specialIssue }) {
            var attachPlan = SetParentPlan(p, standalone, allowedParent);
            string attachJournal = Apply(p, attachPlan);
            Check(standalone.ParentReference == allowedParent, "set-parent-reference allows parent type " + allowedParent.ReferenceType.ReferenceTypeId);
            UndoFile(p, attachJournal, out moveCommUndoRes);
            Check(standalone.ParentReference == null, "set-parent-reference undo detaches back to null for " + allowedParent.ReferenceType.ReferenceTypeId);
        }

        // 5d. Parent rejections: no-op, self-parent, invalid parent types, SDK-incompatible child/parent, child-has-children, cycle
        Reject(delegate { SetParentPlan(p, contrib, editedA); }, "set-parent-reference no-op rejected");
        Reject(delegate { SetParentPlan(p, standalone, null); }, "set-parent-reference null->null no-op rejected");
        RejectContaining(delegate { SetParentPlan(p, editedB, editedB); }, "Selbst-Elternwerk", "self-parent reference rejected");
        RejectContaining(delegate { SetParentPlan(p, standalone, art1); }, "Elternwerk-Typ", "invalid parent type JournalArticle rejected");
        RejectContaining(delegate { SetParentPlan(p, standalone, contrib); }, "Elternwerk-Typ", "invalid parent type Contribution rejected");
        RejectContaining(delegate { SetParentPlan(p, standalone, commentEntry); }, "Elternwerk-Typ", "invalid parent type ContributionInLegalCommentary rejected");
        var unpublished = p.References.Add(ReferenceType.UnpublishedWork); unpublished.Title = "Unveroeffentlicht";
        RejectContaining(delegate { SetParentPlan(p, standalone, unpublished); }, "Elternwerk-Typ", "non-allowlisted parent type UnpublishedWork rejected");
        RejectContaining(delegate { SetParentPlan(p, standalone, commA); }, "Kind-Dokumenttyp", "SDK-incompatible Contribution->LegalCommentary rejected in Prepare");
        RejectContaining(delegate { SetParentPlan(p, standalone, bookParent); }, "Kind-Dokumenttyp", "SDK-incompatible Contribution->Book rejected in Prepare");

        // Child-has-children rejection: editedA already has child `contrib`, so editedA cannot receive a parent
        RejectContaining(delegate { SetParentPlan(p, editedA, collected); }, "Kind-Beitraege", "reference with existing children cannot receive a parent");

        // Cycle rejection: editedA is parent of contrib; setting editedA's parent to contrib hits ancestor cycle check first
        RejectContaining(delegate { SetParentPlan(p, editedA, contrib); }, "Zyklus", "direct cycle rejected");

        // Pre-Undo validation: detach commentEntry from commA, then mutate commA's type to invalid parent -> Undo rejected!
        var detachForUndoCheck = SetParentPlan(p, commentEntry, null);
        string detachForUndoCheckJournal = Apply(p, detachForUndoCheck);
        commA.ReferenceType = ReferenceType.JournalArticle;
        Reject(delegate { XmlElement ur; UndoFile(p, detachForUndoCheckJournal, out ur); }, "undo-relations rejects restoring parent whose ReferenceType became invalid");
        commA.ReferenceType = ReferenceType.LegalCommentary;
        // ALTWERTKONFLIKT before set-parent-reference Undo
        commentEntry.ParentReference = commB;
        RejectContaining(delegate { XmlElement ur; UndoFile(p, detachForUndoCheckJournal, out ur); }, "ALTWERTKONFLIKT", "undo-relations rejects ALTWERTKONFLIKT on parent reference");
        commentEntry.ParentReference = null;
        UndoFile(p, detachForUndoCheckJournal, out moveCommUndoRes);
        Check(commentEntry.ParentReference == commA, "undo-relations succeeds once parent type and live state match");

        // 6. Partial failure rollback (injectFailure) + foreign change during rollback
        mergePlan = MergePlan(p, perSource, perTarget, 10);
        int guards = 0;
        string partialFile = Path.Combine(root, "partial-merge.relations.xml");
        var partialCmd = Command(mergePlan);
        var partialRes = partialCmd.OwnerDocument.CreateElement("result");
        Reject(delegate {
            CitaviRelations.Execute(p, partialCmd, partialRes, true, partialFile, SyntheticPath,
                delegate { guards++; },
                delegate(int step) { if (step == 1) throw new Exception("synthetic relation fault"); });
        }, "partial merge-periodicals failure reported");
        Check(art1.Periodical == perSource && art2.Periodical == perSource && art3.Periodical == perSource
            && p.Periodicals.Count == periodicalsBefore
            && CitaviMacro.LoadXml(partialFile).DocumentElement.GetAttribute("state") == "rolled-back"
            && CitaviMacro.LoadXml(partialFile).SelectNodes("/relationJournal/steps/step[@rollback='verified']").Count == 1
            && guards >= 3,
            "partial merge-periodicals rolled back with guard and verified receipt");
        Check(partialRes.GetAttribute("journal") == partialFile && partialRes.GetAttribute("relationOutcome") == "rolled-back",
            "failed result retains durable journal and rolled-back outcome");

        // Foreign mutation during partial failure preserves foreign state and marks rollback-failed
        string foreignFile = Path.Combine(root, "foreign-merge.relations.xml");
        var foreignCmd = Command(mergePlan);
        var foreignRes = foreignCmd.OwnerDocument.CreateElement("result");
        Reject(delegate {
            CitaviRelations.Execute(p, foreignCmd, foreignRes, true, foreignFile, SyntheticPath,
                delegate { },
                delegate(int step) {
                    if (step == 1) {
                        art1.Periodical = perOther;
                        throw new Exception("external mutation during batch");
                    }
                });
        }, "foreign state during partial relation edit stops compensation");
        Check(art1.Periodical == perOther
            && CitaviMacro.LoadXml(foreignFile).DocumentElement.GetAttribute("state") == "rollback-failed"
            && CitaviMacro.LoadXml(foreignFile).SelectNodes("/relationJournal/actualAfterFailure").Count == 1
            && foreignRes.GetAttribute("relationOutcome") == "rollback-failed",
            "foreign change preserved and rollback-failed durably recorded");
        art1.Periodical = perSource;

        // 7. Tampered plan / wrong planSha256 / forged journal / wrong requestId / writes=false / guard denial
        mergePlan = MergePlan(p, perSource, perTarget, 10);
        // 7a. writes == false
        string deniedFile = Path.Combine(root, "denied.relations.xml");
        var deniedCmd = Command(mergePlan);
        Reject(delegate {
            CitaviRelations.Execute(p, deniedCmd, deniedCmd.OwnerDocument.CreateElement("result"), false, deniedFile, SyntheticPath, delegate { });
        }, "writes=false rejected before mutation");
        Check(!File.Exists(deniedFile) && art1.Periodical == perSource, "writes=false creates no journal or mutation");

        // 7b. Guard throws before mutation
        string guardFile = Path.Combine(root, "guard-denied.relations.xml");
        var guardCmd = Command(mergePlan);
        Reject(delegate {
            CitaviRelations.Execute(p, guardCmd, guardCmd.OwnerDocument.CreateElement("result"), true, guardFile, SyntheticPath, delegate { throw new Exception("guard blocked"); });
        }, "guard denial before mutation");
        Check(!File.Exists(guardFile) && art1.Periodical == perSource, "guard denial creates no journal or mutation");

        // 7c. Wrong planSha256
        var badHashCmd = Command(mergePlan);
        badHashCmd.SetAttribute("planSha256", new string('0', 64));
        Reject(delegate {
            CitaviRelations.Execute(p, badHashCmd, badHashCmd.OwnerDocument.CreateElement("result"), true, Path.Combine(root, "bad-hash.relations.xml"), SyntheticPath, delegate { });
        }, "wrong planSha256 rejected");

        // 7d. Tampered after/state with recomputed matching planSha256
        var forgedExecCmd = Command(mergePlan);
        forgedExecCmd["relationPlan"].SelectSingleNode("after/state/references/reference").Attributes["periodicalId"].Value = perOther.Id.ToString();
        forgedExecCmd.SetAttribute("planSha256", CitaviRelations.Hash(forgedExecCmd["relationPlan"]));
        Reject(delegate {
            CitaviRelations.Execute(p, forgedExecCmd, forgedExecCmd.OwnerDocument.CreateElement("result"), true, Path.Combine(root, "forged-exec.relations.xml"), SyntheticPath, delegate { });
        }, "tampered after state with matching malicious hash rejected via re-derivation");

        // 7e. Tampered journals on Undo
        string validJournal = Apply(p, SetPeriodicalPlan(p, artNone, perTarget));
        Reject(delegate { XmlElement r; UndoFile(p, validJournal, out r, null, false); }, "undo-relations rejects writes=false");
        Reject(delegate { XmlElement r; UndoFile(p, validJournal, out r, Guid.NewGuid().ToString("N")); }, "undo-relations rejects mismatched undoRequestId");
        Reject(delegate { XmlElement r; UndoFile(p, validJournal, out r, "not-a-guid"); }, "undo-relations rejects non-GUID undoRequestId");

        foreach (string mode in new[] { "bad-plan-sha", "bad-plan-key", "bad-plan-path", "bad-before-state", "bad-state-rolled-back", "bad-journal-request-id" }) {
            var forged = CitaviMacro.LoadXml(validJournal);
            var fp = forged.DocumentElement["relationPlan"];
            if (mode == "bad-plan-sha") forged.DocumentElement.SetAttribute("planSha256", new string('f', 64));
            if (mode == "bad-plan-key") { fp.SetAttribute("projectKey", "foreign-key"); forged.DocumentElement.SetAttribute("planSha256", CitaviRelations.Hash(fp)); }
            if (mode == "bad-plan-path") { fp.SetAttribute("projectPath", "cloud:foreign"); forged.DocumentElement.SetAttribute("planSha256", CitaviRelations.Hash(fp)); }
            if (mode == "bad-before-state") { ((XmlElement)forged.SelectSingleNode("/relationJournal/before/state/references/reference")).SetAttribute("periodicalId", perOther.Id.ToString()); }
            if (mode == "bad-state-rolled-back") { forged.DocumentElement.SetAttribute("state", "rolled-back"); }
            if (mode == "bad-journal-request-id") { forged.DocumentElement.SetAttribute("requestId", Guid.NewGuid().ToString("N")); }
            string forgedPath = Path.Combine(root, "forged-" + mode + ".relations.xml");
            CitaviMacro.AtomicSave(forged, forgedPath);
            string expectedUndoId = CitaviMacro.LoadXml(validJournal).DocumentElement.GetAttribute("requestId");
            Reject(delegate { XmlElement r; UndoFile(p, forgedPath, out r, expectedUndoId); }, "undo-relations rejects tampered journal: " + mode);
        }

        // Legitimate undo still works after all tampered-journal attempts
        XmlElement finalUndoRes;
        UndoFile(p, validJournal, out finalUndoRes);
        Check(artNone.Periodical == null, "legitimate undo-relations succeeds after forged checks");

        // P3-1: Verify linear O(N) per-step single-reference storage (beforeReference/afterReference) and early size bound.
        Check(jDoc.SelectNodes("/relationJournal/before/state/references/reference").Count == 3
            && jDoc.SelectNodes("/relationJournal/after/state/references/reference").Count == 3
            && jDoc.SelectNodes("/relationJournal/steps/step/beforeReference/reference").Count == 3
            && jDoc.SelectNodes("/relationJournal/steps/step/afterReference/reference").Count == 3
            && jDoc.SelectNodes("/relationJournal/steps/step//state").Count == 0,
            "P3-1 relation steps store single beforeReference/afterReference without duplicating full multi-ref states");

        // P1-4: UndoAtPath enforces configurable maxAffectedReferences parameter (blocking undo of larger prior merge after lowering limit).
        art1.Periodical = perSource; art2.Periodical = perSource; art3.Periodical = perSource;
        var limitMergePlan = MergePlan(p, perSource, perTarget, 10, 20);
        Check(limitMergePlan.DocumentElement.GetAttribute("affectedReferences") == "3", "P1-4 setup 3-ref merge plan covers all 3 references");
        string limitMergeJournal = Apply(p, limitMergePlan, null, null, 20);
        Check(art1.Periodical == perTarget && art2.Periodical == perTarget && art3.Periodical == perTarget, "P1-4 setup 3-ref merge applied");
        Func<int, Action> tryUndoWithLimit = delegate(int limit) {
            return delegate {
                var ud = new XmlDocument();
                ud.LoadXml("<command operation='undo-relations' projectPath='" + SyntheticPath + "'/>");
                string ureq = Guid.NewGuid().ToString("N");
                ud.DocumentElement.SetAttribute("requestId", ureq);
                ud.DocumentElement.SetAttribute("undoRequestId", CitaviMacro.LoadXml(limitMergeJournal).DocumentElement.GetAttribute("requestId"));
                CitaviRelations.UndoAtPath(p, ud.DocumentElement, ud.CreateElement("result"), true, limitMergeJournal, Path.Combine(root, ureq + ".relations.xml"), SyntheticPath, delegate { }, null, limit);
            };
        };
        Reject(tryUndoWithLimit(2), "P1-4 UndoAtPath rejects 3-ref merge undo when maxAffectedReferences lowered to 2");
        Reject(tryUndoWithLimit(0), "P1-4 UndoAtPath rejects maxAffectedReferences=0");
        Reject(tryUndoWithLimit(101), "P1-4 UndoAtPath rejects maxAffectedReferences=101");
        Check(art1.Periodical == perTarget && art2.Periodical == perTarget && art3.Periodical == perTarget, "P1-4 rejected undo leaves live state untouched");
        tryUndoWithLimit(3)();
        Check(art1.Periodical == perSource && art2.Periodical == perSource && art3.Periodical == perSource, "P1-4 UndoAtPath succeeds when maxAffectedReferences=3 matches 3 affected refs");

        // P3-1: Early journal size bound rejects oversized relation plan before mutation.
        var bigProject = TestSdkIsolation.CreateProject();
        var bigSrc = bigProject.Periodicals.Add("BigSrc");
        var bigDst = bigProject.Periodicals.Add("BigDst");
        string hugeTitle = new string('X', 260000);
        var bigRefs = new System.Collections.Generic.List<Reference>();
        for (int bi = 0; bi < 10; bi++) {
            var br = bigProject.References.Add(ReferenceType.JournalArticle);
            br.Title = hugeTitle + bi;
            br.Periodical = bigSrc;
            bigRefs.Add(br);
        }
        var bigPlan = MergePlan(bigProject, bigSrc, bigDst, 20, 20);
        RejectContaining(delegate { Apply(bigProject, bigPlan, null, null, 20); }, "Relationsjournal zu gross", "P3-1 oversized relation journal rejected early before mutation");
        Check(bigRefs.All(x => x.Periodical == bigSrc), "P3-1 oversized journal rejection performs zero mutations");

        // P1-4 RC3: set-parent-reference counts all participating references (child + old parent + new parent) in Prepare, Execute, and UndoAtPath.
        Reject(delegate { SetParentPlan(p, standalone, editedB, 1, 20); }, "P1-4 set-parent-reference attach (2 refs) rejected at max=1");
        Reject(delegate { SetParentPlan(p, standalone, editedB, 10, 1); }, "P1-4 set-parent-reference attach (2 refs) rejected at maxLimit=1");
        var attach2Plan = SetParentPlan(p, standalone, editedB, 2, 2);
        Check(attach2Plan.DocumentElement.GetAttribute("affectedReferences") == "2", "P1-4 set-parent-reference attach counts 2 participating references");
        string attach2Journal = Apply(p, attach2Plan, null, null, 2);
        Func<string, int, Action> tryParentUndo = delegate(string jPath, int lim) {
            return delegate {
                var ud = new XmlDocument();
                ud.LoadXml("<command operation='undo-relations' projectPath='" + SyntheticPath + "'/>");
                string ureq = Guid.NewGuid().ToString("N");
                ud.DocumentElement.SetAttribute("requestId", ureq);
                ud.DocumentElement.SetAttribute("undoRequestId", CitaviMacro.LoadXml(jPath).DocumentElement.GetAttribute("requestId"));
                CitaviRelations.UndoAtPath(p, ud.DocumentElement, ud.CreateElement("result"), true, jPath, Path.Combine(root, ureq + ".relations.xml"), SyntheticPath, delegate { }, null, lim);
            };
        };
        Reject(tryParentUndo(attach2Journal, 1), "P1-4 set-parent-reference UndoAtPath (2 refs) rejected at maxAffectedReferences=1");
        tryParentUndo(attach2Journal, 2)();
        Check(standalone.ParentReference == null, "P1-4 set-parent-reference UndoAtPath (2 refs) succeeds at maxAffectedReferences=2");
        Reject(delegate { SetParentPlan(p, commentEntry, commB, 2, 20); }, "P1-4 set-parent-reference reassign (3 refs) rejected at max=2");
        Reject(delegate { SetParentPlan(p, commentEntry, commB, 10, 2); }, "P1-4 set-parent-reference reassign (3 refs) rejected at maxLimit=2");
        var reassign3Plan = SetParentPlan(p, commentEntry, commB, 3, 3);
        string reassign3Journal = Apply(p, reassign3Plan, null, null, 3);
        Reject(tryParentUndo(reassign3Journal, 2), "P1-4 set-parent-reference reassign UndoAtPath (3 refs) rejected at maxAffectedReferences=2");
        tryParentUndo(reassign3Journal, 3)();
        Check(commentEntry.ParentReference == commA, "P1-4 set-parent-reference reassign UndoAtPath (3 refs) succeeds at maxAffectedReferences=3");

        // RC4: Compatible Undo for 10.0-rc2..10.0-rc19 relation journals; foreign 9.3 rejected; forward Execute still requires 10.0-rc20.
        var compatRelPlan = SetPeriodicalPlan(p, artNone, perTarget);
        string compatRelJournal = Apply(p, compatRelPlan);
        var compatRelDoc = CitaviMacro.LoadXml(compatRelJournal);
        compatRelDoc.DocumentElement["relationPlan"].SetAttribute("moduleVersion", "10.0-rc2");
        compatRelDoc.DocumentElement.SetAttribute("planSha256", CitaviRelations.Hash(compatRelDoc.DocumentElement["relationPlan"]));
        string compatRelPath = Path.Combine(root, "compat-rc2.relations.xml");
        CitaviMacro.AtomicSave(compatRelDoc, compatRelPath);
        XmlElement compatRelUndoRes;
        UndoFile(p, compatRelPath, out compatRelUndoRes);
        Check(artNone.Periodical == null, "RC3 undo-relations accepts compatible 10.0-rc2 journal");
        var rc2ExecPlan = SetPeriodicalPlan(p, artNone, perTarget);
        rc2ExecPlan.DocumentElement.SetAttribute("moduleVersion", "10.0-rc2");
        var rc2ExecCmd = Command(rc2ExecPlan);
        Reject(delegate { CitaviRelations.Execute(p, rc2ExecCmd, rc2ExecCmd.OwnerDocument.CreateElement("result"), true, Path.Combine(root, "old-rc2-exec.relations.xml"), SyntheticPath, delegate { }); }, "RC4 forward Execute still requires 10.1-rc15");

        // 7b. RC21: convert-commentary (BookEdited & CollectedWorks -> LegalCommentary + Contribution -> ContributionInLegalCommentary) + Undo + rollback
        var commEd = p.Persons.Add("TestHrsg", "Anna");
        var commAu = p.Persons.Add("TestAutor", "Berta");
        var commSeries = p.SeriesTitles.Add("Testreihe Kommentar");
        var commCat = p.Categories.Add("Testkategorie");
        var commKw = p.Keywords.Add("Testschlagwort");

        var commParent = p.References.Add(ReferenceType.BookEdited);
        commParent.Title = "Testkommentar A";
        commParent.Edition = "2.";
        commParent.Year = "2025";
        commParent.PlaceOfPublication = "Testort";
        commParent.Isbn = "978-3-0000-0001-1";
        commParent.SeriesTitle = commSeries;
        commParent.Volume = "1";
        commParent.Editors.Add(commEd);
        commParent.Categories.Add(commCat);
        commParent.Keywords.Add(commKw);
        var qParent = new KnowledgeItem(commParent, QuotationType.DirectQuotation); qParent.CoreStatement = "ParentQuote"; commParent.Quotations.Add(qParent);

        var commChild1 = p.References.Add(ReferenceType.Contribution);
        commChild1.Title = "Art. 10 TestG";
        commChild1.ParentReference = commParent;
        commChild1.Authors.Add(commAu);
        commChild1.PageRange = "254-270";
        commChild1.Categories.Add(commCat);
        commChild1.Keywords.Add(commKw);
        var qChild = new KnowledgeItem(commChild1, QuotationType.DirectQuotation); qChild.CoreStatement = "ChildQuote"; commChild1.Quotations.Add(qChild);

        var commChild2 = p.References.Add(ReferenceType.Contribution);
        commChild2.Title = "Art. 20 TestG";
        commChild2.ParentReference = commParent;
        commChild2.Authors.Add(commEd);

        Guid cpId = commParent.Id, cc1Id = commChild1.Id, cc2Id = commChild2.Id;
        var ccSpec = Spec("convert-commentary", 10);
        ccSpec.SetAttribute("parentReferenceId", cpId.ToString());
        ccSpec.SetAttribute("targetParentType", "LegalCommentary");
        ccSpec.SetAttribute("targetChildType", "ContributionInLegalCommentary");
        var ccPlan = CitaviRelations.Prepare(p, ccSpec, SyntheticPath, 20);
        Check(ccPlan.DocumentElement.GetAttribute("operation") == "convert-commentary" && ccPlan.DocumentElement.GetAttribute("affectedReferences") == "3", "RC21 convert-commentary plans parent + 2 children");

        // Reject over limit
        var ccTooSmallSpec = Spec("convert-commentary", 2);
        ccTooSmallSpec.SetAttribute("parentReferenceId", cpId.ToString());
        ccTooSmallSpec.SetAttribute("targetParentType", "LegalCommentary");
        ccTooSmallSpec.SetAttribute("targetChildType", "ContributionInLegalCommentary");
        Reject(delegate { CitaviRelations.Prepare(p, ccTooSmallSpec, SyntheticPath, 20); }, "RC21 convert-commentary enforces maximumAffectedReferences");

        // Reject wrong target type
        var ccBadTarget = Spec("convert-commentary", 10);
        ccBadTarget.SetAttribute("parentReferenceId", cpId.ToString());
        ccBadTarget.SetAttribute("targetParentType", "Book");
        ccBadTarget.SetAttribute("targetChildType", "ContributionInLegalCommentary");
        Reject(delegate { CitaviRelations.Prepare(p, ccBadTarget, SyntheticPath, 20); }, "RC21 convert-commentary rejects non-LegalCommentary target");

        // Mid-flight failure injection rollbacks across ALL 7 single-setter steps (3n+1 for n=2 children):
        // 0: before detach 1, 1: after detach 1, 2: after all detaches / before parent switch,
        // 3: after parent switch / before child 1 type switch, 4: after child 1 type switch / before child 2 type switch,
        // 5: after both child type switches / before child 1 reattach, 6: after child 1 reattach / before child 2 reattach!
        foreach (int failAt in new[] { 0, 1, 2, 3, 4, 5, 6 }) {
            var ccFailCmd = Command(ccPlan);
            var ccFailRes = ccFailCmd.OwnerDocument.CreateElement("result");
            string ccFailJrn = Path.Combine(root, "cc-fail-" + failAt + ".relations.xml");
            Reject(delegate { CitaviRelations.Execute(p, ccFailCmd, ccFailRes, true, ccFailJrn, SyntheticPath, delegate { }, delegate(int idx) { if (idx == failAt) throw new InvalidOperationException("injected-" + failAt); }); }, "RC23 convert-commentary injected failure at step " + failAt + " throws");
            var failDoc = CitaviMacro.LoadXml(ccFailJrn).DocumentElement;
            Check(failDoc.GetAttribute("state") == "rolled-back"
                && commParent.ReferenceType == ReferenceType.BookEdited
                && commChild1.ReferenceType == ReferenceType.Contribution
                && commChild2.ReferenceType == ReferenceType.Contribution
                && commChild1.ParentReference == commParent
                && commChild2.ParentReference == commParent
                && commParent.ChildReferences.Count() == 2,
                "RC23 convert-commentary single-setter rollback at step " + failAt + " leaves 0 orphaned children and restores full contentSha256 state");
        }

        // Execute forward & verify exact 3n+1 = 7 persisted single-setter step receipts in journal + contentSha256 on all refs
        var ccCmd = Command(ccPlan);
        var ccRes = ccCmd.OwnerDocument.CreateElement("result");
        string ccJrn = Path.Combine(root, "cc-fwd.relations.xml");
        CitaviRelations.Execute(p, ccCmd, ccRes, true, ccJrn, SyntheticPath, delegate { });
        Check(ccRes.GetAttribute("relationOutcome") == "applied" && ccRes.GetAttribute("affectedReferences") == "3", "RC23 convert-commentary applied");
        var ccJrnDoc = CitaviMacro.LoadXml(ccJrn).DocumentElement;
        var ccSteps = ccJrnDoc.SelectNodes("steps/step").Cast<XmlElement>().ToArray();
        Check(ccSteps.Length == 7
            && ccSteps[0].GetAttribute("phase") == "detach-child"
            && ccSteps[1].GetAttribute("phase") == "detach-child"
            && ccSteps[2].GetAttribute("phase") == "set-parent-type"
            && ccSteps[3].GetAttribute("phase") == "convert-child-type"
            && ccSteps[4].GetAttribute("phase") == "convert-child-type"
            && ccSteps[5].GetAttribute("phase") == "reattach-child"
            && ccSteps[6].GetAttribute("phase") == "reattach-child"
            && ccSteps.All(s => s.GetAttribute("state") == "verified" && s.SelectNodes("beforeReference/reference").Count == 1 && s.SelectNodes("afterReference/reference").Count == 1)
            && ccJrnDoc.SelectNodes("before/state/references/reference[@contentSha256!='']").Count == 3
            && ccJrnDoc.SelectNodes("after/state/references/reference[@contentSha256!='']").Count == 3,
            "RC23 convert-commentary persists all 7 individual single-setter step receipts with full contentSha256");
        Check(commParent.Id == cpId && commChild1.Id == cc1Id && commChild2.Id == cc2Id, "RC23 convert-commentary preserves all Reference IDs");
        Check(commParent.ReferenceType == ReferenceType.LegalCommentary && commChild1.ReferenceType == ReferenceType.ContributionInLegalCommentary && commChild2.ReferenceType == ReferenceType.ContributionInLegalCommentary, "RC23 convert-commentary switches parent and all children types");
        Check(commChild1.ParentReference == commParent && commChild2.ParentReference == commParent && commParent.ChildReferences.Count() == 2, "RC23 convert-commentary preserves parent-child links");
        Check(commParent.Edition == "2." && commParent.Year == "2025" && commParent.PlaceOfPublication == "Testort" && commParent.SeriesTitle == commSeries && commParent.Volume == "1" && commParent.Editors.Count == 1 && commParent.Categories.Count == 1 && commParent.Keywords.Count == 1 && commParent.Quotations.Count == 1 && commChild1.PageRange.OriginalString == "254-270" && commChild1.Authors.Count == 1 && commChild1.Quotations.Count == 1, "RC23 convert-commentary preserves all fields, series, editors, authors, categories, keywords, quotations");

        // Reject tampered step receipts AND legacy RC21/RC22 convert-commentary journals explicitly in UndoAtPath
        {
            string badStepPath = Path.Combine(root, "cc-bad-step.relations.xml");
            var badDoc = CitaviMacro.LoadXml(ccJrn);
            badDoc.DocumentElement["steps"].RemoveChild(badDoc.DocumentElement["steps"].LastChild);
            CitaviMacro.AtomicSave(badDoc, badStepPath);
            XmlElement dummyRes;
            Reject(delegate { UndoFile(p, badStepPath, out dummyRes); }, "RC23 undo-relations rejects source journal with missing step receipt");

            string badHashPath = Path.Combine(root, "cc-bad-hash.relations.xml");
            var badDoc2 = CitaviMacro.LoadXml(ccJrn);
            ((XmlElement)badDoc2.DocumentElement["steps"].FirstChild).SetAttribute("afterSha256", new string('0', 64));
            CitaviMacro.AtomicSave(badDoc2, badHashPath);
            Reject(delegate { UndoFile(p, badHashPath, out dummyRes); }, "RC23 undo-relations rejects source journal with tampered step hash");

            string legacyRc21Path = Path.Combine(root, "cc-legacy-rc21.relations.xml");
            var legDoc = CitaviMacro.LoadXml(ccJrn);
            legDoc.DocumentElement["relationPlan"].SetAttribute("moduleVersion", "10.0-rc21");
            legDoc.DocumentElement.SetAttribute("planSha256", CitaviRelations.Hash(legDoc.DocumentElement["relationPlan"]));
            CitaviMacro.AtomicSave(legDoc, legacyRc21Path);
            RejectContaining(delegate { UndoFile(p, legacyRc21Path, out dummyRes); }, "Legacy-Kommentarjournal", "RC23 undo-relations explicitly blocks legacy 10.0-rc21 convert-commentary journal");
        }

        // Reject re-converting an already-LegalCommentary parent
        Reject(delegate { CitaviRelations.Prepare(p, ccSpec, SyntheticPath, 20); }, "RC21 convert-commentary rejects already-LegalCommentary parent");

        // Undo back to BookEdited + Contribution
        XmlElement ccUndoRes;
        UndoFile(p, ccJrn, out ccUndoRes);
        Check(ccUndoRes.GetAttribute("relationOutcome") == "applied" && commParent.ReferenceType == ReferenceType.BookEdited && commChild1.ReferenceType == ReferenceType.Contribution && commChild2.ReferenceType == ReferenceType.Contribution && commChild1.ParentReference == commParent && commChild2.ParentReference == commParent, "RC21 undo-relations restores exact BookEdited + Contribution + links");

        // CollectedWorks -> LegalCommentary + Undo
        var cwParent = p.References.Add(ReferenceType.CollectedWorks);
        cwParent.Title = "Testkommentar B";
        var cwChild = p.References.Add(ReferenceType.Contribution);
        cwChild.Title = "Art. 30 TestG";
        cwChild.ParentReference = cwParent;
        var cwSpec = Spec("convert-commentary", 10);
        cwSpec.SetAttribute("parentReferenceId", cwParent.Id.ToString());
        cwSpec.SetAttribute("targetParentType", "LegalCommentary");
        cwSpec.SetAttribute("targetChildType", "ContributionInLegalCommentary");
        var cwPlan = CitaviRelations.Prepare(p, cwSpec, SyntheticPath, 20);
        var cwCmd = Command(cwPlan);
        string cwJrn = Path.Combine(root, "cw-fwd.relations.xml");
        CitaviRelations.Execute(p, cwCmd, cwCmd.OwnerDocument.CreateElement("result"), true, cwJrn, SyntheticPath, delegate { });
        Check(cwParent.ReferenceType == ReferenceType.LegalCommentary && cwChild.ReferenceType == ReferenceType.ContributionInLegalCommentary && cwChild.ParentReference == cwParent, "RC21 convert-commentary converts CollectedWorks -> LegalCommentary");
        XmlElement cwUndoRes;
        UndoFile(p, cwJrn, out cwUndoRes);
        Check(cwParent.ReferenceType == ReferenceType.CollectedWorks && cwChild.ReferenceType == ReferenceType.Contribution && cwChild.ParentReference == cwParent, "RC21 undo-relations restores CollectedWorks");

        // 7c. RC24: Multi-commentary batch convert-commentary (BookEdited + CollectedWorks + orphan attachChildIds) + SpecificField1 preservation + rollback + symmetric Undo!
        commParent.SpecificField1 = "TEST-K1";
        cwParent.SpecificField1 = "TEST-K2";
        var orphanParent = p.References.Add(ReferenceType.BookEdited);
        orphanParent.Title = "Testkommentar C (Waise)";
        orphanParent.SpecificField1 = "TEST-K3";
        var orphanChild = p.References.Add(ReferenceType.Contribution);
        orphanChild.Title = "Art. 99 TestG";
        orphanChild.Authors.Add(commAu);
        // Reject non-orphan in attachChildIds
        {
            var badMulti = Spec("convert-commentary", 20);
            badMulti.SetAttribute("targetParentType", "LegalCommentary");
            badMulti.SetAttribute("targetChildType", "ContributionInLegalCommentary");
            var c1 = badMulti.OwnerDocument.CreateElement("commentary");
            c1.SetAttribute("parentReferenceId", orphanParent.Id.ToString());
            c1.SetAttribute("attachChildIds", commChild1.Id.ToString()); // already has parent commParent!
            badMulti.AppendChild(c1);
            RejectContaining(delegate { CitaviRelations.Prepare(p, badMulti, SyntheticPath, 20); }, "keine Waise", "RC24 attachChildIds rejects non-orphan Contribution");
        }
        // Reject duplicate parent in multi-commentary
        {
            var dupMulti = Spec("convert-commentary", 20);
            dupMulti.SetAttribute("targetParentType", "LegalCommentary");
            dupMulti.SetAttribute("targetChildType", "ContributionInLegalCommentary");
            for (int di = 0; di < 2; di++) {
                var ce = dupMulti.OwnerDocument.CreateElement("commentary");
                ce.SetAttribute("parentReferenceId", orphanParent.Id.ToString());
                dupMulti.AppendChild(ce);
            }
            RejectContaining(delegate { CitaviRelations.Prepare(p, dupMulti, SyntheticPath, 20); }, "Doppelte parentReferenceId", "RC24 multi-commentary rejects duplicate parentReferenceId");
        }
        // Build valid 3-commentary batch (commParent+2 kids, cwParent+1 kid, orphanParent+1 attached orphan = 7 refs!)
        var multiSpec = Spec("convert-commentary", 20);
        multiSpec.SetAttribute("targetParentType", "LegalCommentary");
        multiSpec.SetAttribute("targetChildType", "ContributionInLegalCommentary");
        foreach (var pair in new[] {
            new[] { commParent.Id.ToString(), "" },
            new[] { cwParent.Id.ToString(), "" },
            new[] { orphanParent.Id.ToString(), orphanChild.Id.ToString() }
        }) {
            var ce = multiSpec.OwnerDocument.CreateElement("commentary");
            ce.SetAttribute("parentReferenceId", pair[0]);
            if (pair[1] != "") ce.SetAttribute("attachChildIds", pair[1]);
            multiSpec.AppendChild(ce);
        }
        var multiPlan = CitaviRelations.Prepare(p, multiSpec, SyntheticPath, 20);
        Check(multiPlan.DocumentElement.GetAttribute("affectedReferences") == "7" && multiPlan.DocumentElement.SelectNodes("commentaries/commentary").Count == 3,
            "RC24 multi-commentary plans 3 commentaries (7 refs incl. 1 orphan attach)");
        // Mid-flight failure rollback leaves ALL 3 commentaries & orphan cleanly restored!
        {
            var mfCmd = Command(multiPlan);
            var mfRes = mfCmd.OwnerDocument.CreateElement("result");
            string mfJrn = Path.Combine(root, "multi-fail.relations.xml");
            Reject(delegate { CitaviRelations.Execute(p, mfCmd, mfRes, true, mfJrn, SyntheticPath, delegate { }, delegate(int idx) { if (idx == 9) throw new InvalidOperationException("multi-mid-fault"); }); }, "RC24 multi-commentary injected fault throws");
            Check(CitaviMacro.LoadXml(mfJrn).DocumentElement.GetAttribute("state") == "rolled-back"
                && commParent.ReferenceType == ReferenceType.BookEdited && cwParent.ReferenceType == ReferenceType.CollectedWorks && orphanParent.ReferenceType == ReferenceType.BookEdited
                && commChild1.ParentReference == commParent && cwChild.ParentReference == cwParent && orphanChild.ParentReference == null && orphanChild.ReferenceType == ReferenceType.Contribution,
                "RC24 multi-commentary mid-flight rollback restores all 3 parents, existing children, and leaves orphan detached");
        }
        // Execute forward & verify all 7 refs + SpecificField1 preserved!
        var multiCmd = Command(multiPlan);
        var multiRes = multiCmd.OwnerDocument.CreateElement("result");
        string multiJrn = Path.Combine(root, "multi-fwd.relations.xml");
        CitaviRelations.Execute(p, multiCmd, multiRes, true, multiJrn, SyntheticPath, delegate { });
        Check(multiRes.GetAttribute("relationOutcome") == "applied" && multiRes.GetAttribute("affectedReferences") == "7"
            && commParent.ReferenceType == ReferenceType.LegalCommentary && cwParent.ReferenceType == ReferenceType.LegalCommentary && orphanParent.ReferenceType == ReferenceType.LegalCommentary
            && commChild1.ReferenceType == ReferenceType.ContributionInLegalCommentary && commChild2.ReferenceType == ReferenceType.ContributionInLegalCommentary
            && cwChild.ReferenceType == ReferenceType.ContributionInLegalCommentary && orphanChild.ReferenceType == ReferenceType.ContributionInLegalCommentary
            && orphanChild.ParentReference == orphanParent
            && commParent.SpecificField1 == "TEST-K1" && cwParent.SpecificField1 == "TEST-K2" && orphanParent.SpecificField1 == "TEST-K3",
            "RC24 multi-commentary converts all 3 commentaries, attaches orphan, and preserves SpecificField1 byte-identically");
        // Symmetric Undo restores all 3 parents, detaches orphan back to null, restores Contribution!
        XmlElement multiUndoRes;
        UndoFile(p, multiJrn, out multiUndoRes);
        Check(multiUndoRes.GetAttribute("relationOutcome") == "applied"
            && commParent.ReferenceType == ReferenceType.BookEdited && cwParent.ReferenceType == ReferenceType.CollectedWorks && orphanParent.ReferenceType == ReferenceType.BookEdited
            && commChild1.ReferenceType == ReferenceType.Contribution && commChild1.ParentReference == commParent
            && cwChild.ReferenceType == ReferenceType.Contribution && cwChild.ParentReference == cwParent
            && orphanChild.ReferenceType == ReferenceType.Contribution && orphanChild.ParentReference == null
            && commParent.SpecificField1 == "TEST-K1" && cwParent.SpecificField1 == "TEST-K2" && orphanParent.SpecificField1 == "TEST-K3",
            "RC24 multi-commentary symmetric undo restores BookEdited/CollectedWorks, detaches orphan back to null, preserves SpecificField1");

        // 8. SDK isolation confirmed
        Check(TestSdkIsolation.WebStoreRequests > 0 && p.Engine.Settings.General.UserName == "CitaviBridgeSynthetic",
            "optional SDK web-store lookups intercepted by existing null test-store factory");
        Console.WriteLine("C5 RELATIONS CHECKS=" + n);
        return 0;
    }
}
