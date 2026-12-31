// Relation edits and guarded catalogue changes. No save or cloud call.
// Composed into the macro by the initializers; planning reads SDK state only.
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Collections.Generic;
using SwissAcademic.Citavi;

public static class CitaviRelations {
    public const string ModuleVersion = "10.1-rc15";
    static readonly string[] CompatibleModuleVersions = { "10.0-rc2", "10.0-rc3", "10.0-rc4", "10.0-rc5", "10.0-rc6", "10.0-rc7", "10.0-rc8", "10.0-rc9", "10.0-rc10", "10.0-rc11", "10.0-rc12", "10.0-rc13", "10.0-rc14", "10.0-rc15", "10.0-rc16", "10.0-rc17", "10.0-rc18", "10.0-rc19", "10.0-rc20", "10.0-rc21", "10.0-rc22", "10.0-rc23", "10.0-rc24", "10.0-rc25", "10.0-rc26", "10.1-rc1", "10.1-rc2", "10.1-rc3", "10.1-rc4", "10.1-rc5", "10.1-rc6", "10.1-rc7", "10.1-rc8", "10.1-rc9", "10.1-rc10", "10.1-rc11", "10.1-rc12", "10.1-rc13", "10.1-rc14", "10.1-rc15" };
    const long MaxJournalChars = 7L * 1024 * 1024;
    static readonly string[] Operations = { "merge-periodicals", "set-reference-periodical", "set-reference-series", "set-parent-reference", "convert-commentary", ChangeType };

    const string ChangeType = "change-reference-type";
    static readonly string[] TypeRoles = { "Authors", "Editors", "Collaborators" };
    static readonly string[] AllowedPairs = {
        "Book>Thesis", "JournalArticle>NewspaperArticle", "UnpublishedWork>ContributionInLegalCommentary",
        "LegalCommentary>Book", "Contribution>JournalArticle", "BookEdited>ContributionInLegalCommentary",
        "Book>LegalCommentary", "Book>BookEdited", "Book>Contribution",
        "NewspaperArticle>InternetDocument", "Unknown>InternetDocument",
        "JournalArticle>UnpublishedWork", "UnpublishedWork>JournalArticle"
    };

    internal static ReferenceType SdkType(string name) {
        if (name != "None" && Enum.GetNames(typeof(ReferenceTypeId)).Contains(name)) {
            var prop = typeof(ReferenceType).GetProperty(name);
            if (prop != null && prop.PropertyType == typeof(ReferenceType) && prop.GetGetMethod().IsStatic)
                return (ReferenceType)prop.GetValue(null, null);
        }
        throw new InvalidOperationException("Unbekannter Dokumenttyp: " + name);
    }

    static ReferencePersonCollection TypeRole(Reference r, string role) {
        if (role == "Authors") return r.Authors;
        if (role == "Editors") return r.Editors;
        if (role == "Collaborators") return r.Collaborators;
        throw new InvalidOperationException("Unzulaessige Rolle.");
    }

    static Person[] TypePersons(Project p, string csv) {
        var ids = new HashSet<Guid>();
        var persons = new List<Person>();
        if (csv != "") foreach (string id in csv.Split(',')) {
            Guid parsed;
            if (!Guid.TryParseExact(id, "D", out parsed) || !ids.Add(parsed))
                throw new InvalidOperationException("Ungueltige oder doppelte Personen-ID: " + id);
            var person = p.Persons.SingleOrDefault(x => x.Id == parsed);
            if (person == null) throw new InvalidOperationException("Person nicht im Projekt: " + id);
            persons.Add(person);
        }
        return persons.ToArray();
    }

    static string RoleIds(IEnumerable<Person> persons) {
        return String.Join(",", persons.Select(x => x.Id.ToString()));
    }

    // The SDK exposes core fields by document type. User-specific UI layouts are not part of a project.
    static string HiddenFields(Reference r, ReferenceType target) {
        var visible = new HashSet<string>(target.CoreFields.Select(x => x.CoreFieldId.ToString()));
        var hidden = new List<string>();
        foreach (string name in Enum.GetNames(typeof(ReferenceTypeCoreFieldId))) {
            if (name == "None" || visible.Contains(name)) continue;
            var prop = typeof(Reference).GetProperty(name);
            if (prop == null) throw new InvalidOperationException("SDK-Feld nicht lesbar: " + name);
            object value = prop.GetValue(r, null);
            if (value == null) continue;
            if (name == "PageRange") value = r.PageRange.OriginalString ?? "";
            if (value is string ? !String.IsNullOrWhiteSpace((string)value) :
                value is System.Collections.IEnumerable ? ((System.Collections.IEnumerable)value).Cast<object>().Any() :
                !String.IsNullOrWhiteSpace(value.ToString())) hidden.Add(name);
        }
        if(r.Periodical!=null && target==ReferenceType.UnpublishedWork && !hidden.Contains("Periodical"))hidden.Add("Periodical");
        return String.Join(",", hidden);
    }

    // The preview of a type change names the hidden fields that hold a value. An earlier step of the same plan must not change that list.
    internal static void RejectHiddenFieldSteps(Project p, XmlElement[] steps) {
        for (int i = 0; i < steps.Length; i++) {
            if (steps[i].GetAttribute("operation") != ChangeType) continue;
            foreach (XmlElement item in steps[i].SelectNodes("relations/typeChange")) {
                var r = ReferenceById(p, item.GetAttribute("referenceId"));
                string id = r.Id.ToString();
                var target = SdkType(item.GetAttribute("targetType"));
                var visible = new HashSet<string>(target.CoreFields.Select(x => x.CoreFieldId.ToString()));
                if (target == ReferenceType.UnpublishedWork) visible.Remove("Periodical");
                var filled = new Dictionary<string, bool>();
                foreach (var step in steps.Take(i)) {
                    string op = step.GetAttribute("operation");
                    var spec = step["relations"] ?? step["people"];
                    foreach (XmlElement change in step.SelectNodes("change"))
                        if (change.GetAttribute("id") == id) filled[change.GetAttribute("field")] = !String.IsNullOrWhiteSpace(change["value"].InnerText);
                    if (op == "set-publishers")
                        foreach (XmlElement row in spec.SelectNodes("item")) if (row.GetAttribute("id") == id) filled["Publishers"] = row.GetAttribute("value") != "";
                    if (spec == null || spec.GetAttribute("referenceId") != id) continue;
                    if (op == "set-reference-periodical") filled["Periodical"] = spec.GetAttribute("periodicalFromStep") + spec.GetAttribute("periodicalId") != "";
                    if (op == "set-reference-series") filled["SeriesTitle"] = spec.GetAttribute("seriesTitleId") + spec.GetAttribute("seriesTitleName") != "";
                    if (op == "replace-reference-persons") filled[spec.GetAttribute("role")] = spec.SelectNodes("person").Count > 0;
                }
                var hidden = HiddenFields(r, target).Split(',');
                foreach (var field in filled)
                    if (!visible.Contains(field.Key) && Enum.GetNames(typeof(ReferenceTypeCoreFieldId)).Contains(field.Key) && field.Value != hidden.Contains(field.Key))
                        throw new InvalidOperationException("Schritt " + (i + 1) + " wechselt den Dokumenttyp von " + id + ". Ein früherer Schritt ändert dort " + field.Key
                            + ", und der neue Typ zeigt dieses Feld nicht an. Plane die Änderung und den Typwechsel getrennt.");
            }
        }
    }

    static void ValidateTypeLinks(Project p, Reference r, ReferenceType target, string parentId, bool requireParent) {
        var incompatible = CommentaryChildren(p, r)
            .Where(x => target.AllowedChildren == null || !target.AllowedChildren.Contains(x.ReferenceType))
            .Select(x => x.Id.ToString()).ToArray();
        if (incompatible.Length != 0)
            throw new InvalidOperationException("Zieltyp erlaubt folgende Beitraege nicht: " + String.Join(", ", incompatible));
        if (parentId == "") {
            if (requireParent && (target == ReferenceType.Contribution || target == ReferenceType.ContributionInLegalCommentary))
                throw new InvalidOperationException("Fuer diesen Zieltyp ist ein Elternwerk erforderlich.");
            return;
        }
        var parent = ReferenceById(p, parentId);
        if (parent.Id == r.Id || parent.ParentReference != null || parent.ReferenceType.AllowedChildren == null ||
            !parent.ReferenceType.AllowedChildren.Contains(target))
            throw new InvalidOperationException("Elternwerk " + parent.Id + " erlaubt den Zieltyp " + target.ReferenceTypeId + " nicht.");
    }

    static void PrepareTypeChanges(Project p, XmlElement spec, XmlElement plan, HashSet<string> participants) {
        var changes = spec.SelectNodes("*").Cast<XmlElement>().ToArray();
        if (changes.Length < 1 || changes.Length > 25 || !String.IsNullOrWhiteSpace(spec.InnerText))
            throw new InvalidOperationException("Typwechsel erfordert 1 bis 25 Titel.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var parents = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in changes) {
            if (item.Name != "typeChange" || item.HasChildNodes) throw new InvalidOperationException("Nur leere typeChange-Elemente erlaubt.");
            Attributes(item, new[] { "referenceId", "expectedType", "targetType", "parentReferenceId" }.Concat(TypeRoles));
            var r = ReferenceById(p, item.GetAttribute("referenceId"));
            string id = r.Id.ToString(), from = item.GetAttribute("expectedType"), to = item.GetAttribute("targetType");
            if (!ids.Add(id)) throw new InvalidOperationException("Doppelter Titel im Typwechsel: " + id);
            if (r.ReferenceType.ReferenceTypeId.ToString() != from)
                throw new InvalidOperationException("expected_type stimmt nicht fuer " + id + ". Ist: " + r.ReferenceType.ReferenceTypeId);
            if (!AllowedPairs.Contains(from + ">" + to)) throw new InvalidOperationException("Typpaar nicht freigegeben: " + from + " -> " + to);
            var target = SdkType(to);
            var change = (XmlElement)plan.OwnerDocument.ImportNode(item, true);
            change.SetAttribute("referenceId", id);
            string oldParent = r.ParentReference == null ? "" : r.ParentReference.Id.ToString();
            string next = item.HasAttribute("parentReferenceId") ? item.GetAttribute("parentReferenceId") : oldParent;
            if (next != "") next = ReferenceById(p, next).Id.ToString();
            ValidateTypeLinks(p, r, target, next, true);
            change.SetAttribute("parentReferenceId", next);
            if (oldParent != "") parents.Add(oldParent);
            if (next != "") parents.Add(next);
            foreach (string role in TypeRoles) {
                if (!item.HasAttribute(role)) continue;
                var people = TypePersons(p, item.GetAttribute(role));
                if (people.Length > 100 || TypeRole(r, role).Count > 100)
                    throw new InvalidOperationException("Typwechsel mit mehr als 100 Personen je geaenderter Rolle nicht unterstuetzt.");
                change.SetAttribute(role, RoleIds(people));
            }
            if(r.Periodical!=null&&r.Periodical.Protected)throw new InvalidOperationException("Geschützte Zeitschrift am Titel "+r.Id);
            change.SetAttribute("hiddenFields", HiddenFields(r, target));
            plan.AppendChild(change);
        }
        if (ids.Overlaps(parents)) throw new InvalidOperationException("Elternwerk und abhaengigen Typwechsel getrennt planen.");
        participants.UnionWith(ids);
        participants.UnionWith(parents);
    }

    static void TypeStep(List<Step> steps, XmlElement state, string attr, string value, Action<string> set) {
        string old = state.GetAttribute(attr);
        if (old == value) return;
        var prev = (XmlElement)state.CloneNode(true);
        state.SetAttribute(attr, value);
        steps.Add(new Step {
            ReferenceId = state.GetAttribute("id"), Phase = attr == "parentReferenceId" ? (value == "" ? "detach" : "attach") : attr,
            BeforeReference = prev, AfterReference = (XmlElement)state.CloneNode(true),
            Write = delegate { set(value); }, Restore = delegate { set(old); }
        });
    }

    static List<Step> TypeSteps(Project p, XmlElement model, XmlElement after, Action guard) {
        var steps = new List<Step>();
        foreach (XmlElement target in after.SelectNodes("references/reference")) {
            string id = target.GetAttribute("id");
            var r = ReferenceById(p, id);
            var state = (XmlElement)model.SelectSingleNode("references/reference[@id='" + id + "']");
            Action<string> parent = delegate(string pid) {
                var next = pid == "" ? null : ReferenceById(p, pid);
                ValidateParentAssignment(p, r, next);
                r.ParentReference = next;
            };
            TypeStep(steps, state, "parentReferenceId", "", parent);
            // Citavi 7.5 clears Periodical on the switch to UnpublishedWork.
            // Retain the exact original link (also on reverse steps), never replace a foreign value.
            var periodical = r.Periodical;
            TypeStep(steps, state, "referenceType", target.GetAttribute("referenceType"), delegate(string value) {
                r.ReferenceType = SdkType(value);
                if (periodical != null && r.Periodical == null) {
                    guard();
                    if (periodical.Protected) throw new InvalidOperationException("Geschützte Zeitschrift.");
                    r.Periodical = periodical;
                }
            });
            foreach (string role in TypeRoles) {
                var list = TypeRole(r, role);
                if (state.GetAttribute(role) == target.GetAttribute(role)) continue;
                // Mutate one edge at a time. Every intermediate order has its own inverse.
                var current = TypePersons(p, state.GetAttribute(role)).ToList();
                var desired = TypePersons(p, target.GetAttribute(role));
                int prefix = 0;
                while (prefix < current.Count && prefix < desired.Length && current[prefix].Id == desired[prefix].Id) prefix++;
                Action<string> set = delegate(string csv) {
                    var planned = TypePersons(p, csv);
                    if (planned.Length == list.Count + 1) list.Add(planned[planned.Length - 1]);
                    else if (planned.Length == list.Count - 1) list.Remove(list.Last());
                    else throw new InvalidOperationException("Unerwartete Rollenlaenge.");
                };
                while (current.Count > prefix) {
                    current.RemoveAt(current.Count - 1);
                    TypeStep(steps, state, role, RoleIds(current), set);
                }
                foreach (var person in desired.Skip(prefix)) {
                    current.Add(person);
                    TypeStep(steps, state, role, RoleIds(current), set);
                }
            }
            TypeStep(steps, state, "parentReferenceId", target.GetAttribute("parentReferenceId"), parent);
        }
        if (!Same(model, after) || steps.Count == 0) throw new InvalidOperationException("Unzulaessige Aenderungen im Typwechsel.");
        return steps;
    }

    sealed class CommentaryTarget {
        public string ParentId;
        public string[] AttachChildIds;
    }

    static string[] ParseAttachChildIds(string raw) {
        if (String.IsNullOrEmpty(raw)) return new string[0];
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string part in raw.Split(',')) {
            Guid g;
            if (!Guid.TryParseExact(part, "D", out g))
                throw new InvalidOperationException("Ungueltige attachChildIds-Titel-ID: " + part);
            string id = g.ToString();
            if (!seen.Add(id))
                throw new InvalidOperationException("Doppelte attachChildIds-Titel-ID: " + id);
            list.Add(id);
        }
        list.Sort(StringComparer.Ordinal);
        return list.ToArray();
    }

    static CommentaryTarget[] ParseCommentaryTargetsFromSpec(XmlElement spec) {
        bool hasSingleParent = spec.HasAttribute("parentReferenceId");
        var childNodes = spec.SelectNodes("*").Cast<XmlElement>().ToArray();
        if (hasSingleParent) {
            if (childNodes.Length != 0 || !String.IsNullOrWhiteSpace(spec.InnerText))
                throw new InvalidOperationException("Kommentar-Einzelauftrag erlaubt keine Kindelemente oder Freitext.");
            Guid pg;
            if (!Guid.TryParseExact(spec.GetAttribute("parentReferenceId"), "D", out pg))
                throw new InvalidOperationException("Titel-ID ungueltig.");
            string[] attach = ParseAttachChildIds(spec.GetAttribute("attachChildIds"));
            return new[] { new CommentaryTarget { ParentId = pg.ToString(), AttachChildIds = attach } };
        }
        if (spec.HasAttribute("attachChildIds"))
            throw new InvalidOperationException("attachChildIds ohne parentReferenceId ist nur auf <commentary>-Elementen erlaubt.");
        if (childNodes.Length == 0)
            throw new InvalidOperationException("Mindestens ein <commentary>-Element oder parentReferenceId erforderlich.");
        foreach (XmlNode n in spec.ChildNodes) {
            if (n.NodeType == XmlNodeType.Whitespace || (n.NodeType == XmlNodeType.Text && String.IsNullOrWhiteSpace(n.Value))) continue;
            var el = n as XmlElement;
            if (el == null || el.Name != "commentary")
                throw new InvalidOperationException("Kommentar-Sammelauftrag erlaubt ausschliesslich <commentary>-Elemente.");
        }
        var targets = new List<CommentaryTarget>();
        var seenParents = new HashSet<string>(StringComparer.Ordinal);
        var seenAttach = new HashSet<string>(StringComparer.Ordinal);
        foreach (var el in childNodes) {
            Attributes(el, new[] { "parentReferenceId", "attachChildIds" });
            if (el.SelectNodes("*").Count != 0 || !String.IsNullOrWhiteSpace(el.InnerText))
                throw new InvalidOperationException("Unbekannte Kindelemente oder Freitext in <commentary>.");
            Guid pg;
            if (!Guid.TryParseExact(el.GetAttribute("parentReferenceId"), "D", out pg))
                throw new InvalidOperationException("Ungueltige parentReferenceId in <commentary>.");
            string pid = pg.ToString();
            if (!seenParents.Add(pid))
                throw new InvalidOperationException("Doppelte parentReferenceId im Kommentar-Sammelauftrag: " + pid);
            string[] attach = ParseAttachChildIds(el.GetAttribute("attachChildIds"));
            foreach (string cid in attach) {
                if (!seenAttach.Add(cid))
                    throw new InvalidOperationException("Doppelte attachChildIds-Zuordnung im Kommentar-Sammelauftrag: " + cid);
            }
            targets.Add(new CommentaryTarget { ParentId = pid, AttachChildIds = attach });
        }
        foreach (var t in targets) {
            foreach (string cid in t.AttachChildIds) {
                if (seenParents.Contains(cid))
                    throw new InvalidOperationException("Titel darf nicht gleichzeitig Elternwerk und attachChild sein: " + cid);
            }
        }
        targets.Sort((a, b) => StringComparer.Ordinal.Compare(a.ParentId, b.ParentId));
        return targets.ToArray();
    }

    static CommentaryTarget[] ParseCommentaryTargetsFromPlan(XmlElement plan) {
        var listNode = plan["commentaries"];
        if (listNode != null) {
            if (plan.HasAttribute("parentReferenceId"))
                throw new InvalidOperationException("Mehrdeutige Elternwerk-Angabe im Kommentarplan.");
            var targets = new List<CommentaryTarget>();
            var seenParents = new HashSet<string>(StringComparer.Ordinal);
            var seenAttach = new HashSet<string>(StringComparer.Ordinal);
            foreach (XmlNode n in listNode.ChildNodes) {
                if (n.NodeType == XmlNodeType.Whitespace || (n.NodeType == XmlNodeType.Text && String.IsNullOrWhiteSpace(n.Value))) continue;
                var el = n as XmlElement;
                if (el == null || el.Name != "commentary")
                    throw new InvalidOperationException("Ungueltiger Eintrag in <commentaries>.");
                Attributes(el, new[] { "parentReferenceId", "attachChildIds" });
                Guid pg;
                if (!Guid.TryParseExact(el.GetAttribute("parentReferenceId"), "D", out pg))
                    throw new InvalidOperationException("Ungueltige parentReferenceId in <commentaries>.");
                string pid = pg.ToString();
                if (!seenParents.Add(pid))
                    throw new InvalidOperationException("Doppelte parentReferenceId in <commentaries>: " + pid);
                string[] attach = ParseAttachChildIds(el.GetAttribute("attachChildIds"));
                foreach (string cid in attach) {
                    if (!seenAttach.Add(cid))
                        throw new InvalidOperationException("Doppelte attachChildIds in <commentaries>: " + cid);
                }
                targets.Add(new CommentaryTarget { ParentId = pid, AttachChildIds = attach });
            }
            if (targets.Count == 0) throw new InvalidOperationException("<commentaries> darf nicht leer sein.");
            foreach (var t in targets)
                foreach (string cid in t.AttachChildIds)
                    if (seenParents.Contains(cid)) throw new InvalidOperationException("Titel darf nicht gleichzeitig Elternwerk und attachChild sein: " + cid);
            targets.Sort((a, b) => StringComparer.Ordinal.Compare(a.ParentId, b.ParentId));
            return targets.ToArray();
        }
        Guid singlePg;
        if (!Guid.TryParseExact(plan.GetAttribute("parentReferenceId"), "D", out singlePg))
            throw new InvalidOperationException("Elternwerk-ID im Kommentarplan fehlt oder ist ungueltig.");
        return new[] { new CommentaryTarget { ParentId = singlePg.ToString(), AttachChildIds = ParseAttachChildIds(plan.GetAttribute("attachChildIds")) } };
    }

    static ReferenceType ResolveCommentaryType(string name) {
        if (name == "BookEdited") return ReferenceType.BookEdited;
        if (name == "CollectedWorks") return ReferenceType.CollectedWorks;
        if (name == "LegalCommentary") return ReferenceType.LegalCommentary;
        if (name == "Contribution") return ReferenceType.Contribution;
        if (name == "ContributionInLegalCommentary") return ReferenceType.ContributionInLegalCommentary;
        throw new InvalidOperationException("Dokumenttyp fuer Kommentar-Umstellung nicht freigegeben: " + name);
    }

    static bool IsAllowedCommentarySourceParentType(ReferenceType type) {
        return type == ReferenceType.BookEdited || type == ReferenceType.CollectedWorks;
    }

    static Reference[] CommentaryChildren(Project p, Reference parent) {
        return p.References
            .Where(x => x.ParentReference != null && x.ParentReference.Id == parent.Id)
            .OrderBy(x => x.Id.ToString(), StringComparer.Ordinal)
            .ToArray();
    }

    static Reference[] ValidateCommentaryConversion(Project p, Reference parent, ReferenceType targetParent, ReferenceType targetChild, string[] attachChildIds = null) {
        if (parent == null) throw new InvalidOperationException("Elternwerk fehlt.");
        if (parent.ParentReference != null) throw new InvalidOperationException("Elternwerk darf selbst kein uebergeordnetes Werk haben.");
        if (targetParent != ReferenceType.LegalCommentary || targetChild != ReferenceType.ContributionInLegalCommentary)
            throw new InvalidOperationException("Kommentar-Umstellung unterstuetzt nur Zieltypen LegalCommentary und ContributionInLegalCommentary.");
        if (!IsAllowedCommentarySourceParentType(parent.ReferenceType))
            throw new InvalidOperationException("Elternwerk muss BookEdited oder CollectedWorks sein (gefunden: " + (parent.ReferenceType == null ? "" : parent.ReferenceType.ReferenceTypeId.ToString()) + ").");
        if (targetParent.AllowedChildren == null || !targetParent.AllowedChildren.Contains(targetChild))
            throw new InvalidOperationException("Ziel-Elternwerk laesst Ziel-Kindtyp im Citavi-SDK nicht zu.");
        var kids = CommentaryChildren(p, parent);
        var existingIds = new HashSet<string>(kids.Select(k => k.Id.ToString()), StringComparer.Ordinal);
        foreach (var k in kids) {
            if (k.ReferenceType != ReferenceType.Contribution)
                throw new InvalidOperationException("Alle untergeordneten Beitraege muessen vom Typ Contribution sein (abweichend bei " + k.Id + ").");
            if (p.References.Any(g => g.ParentReference != null && g.ParentReference.Id == k.Id))
                throw new InvalidOperationException("Untergeordneter Beitrag hat selbst Kinder; Umstellung gestoppt: " + k.Id);
        }
        if (attachChildIds != null) {
            foreach (string cid in attachChildIds) {
                if (cid == parent.Id.ToString() || existingIds.Contains(cid))
                    throw new InvalidOperationException("Anzuhaengender Beitrag ist bereits Elternwerk oder bestehendes Kind: " + cid);
                var orphan = ReferenceById(p, cid);
                if (orphan.ReferenceType != ReferenceType.Contribution)
                    throw new InvalidOperationException("Anzuhaengender Beitrag muss vom Typ Contribution sein: " + cid);
                if (orphan.ParentReference != null)
                    throw new InvalidOperationException("Anzuhaengender Beitrag hat bereits ein Elternwerk (keine Waise): " + cid);
                if (p.References.Any(g => g.ParentReference != null && g.ParentReference.Id == orphan.Id))
                    throw new InvalidOperationException("Anzuhaengender Beitrag hat selbst Kinder; Umstellung gestoppt: " + cid);
            }
        }
        return kids;
    }

    internal static int ParticipatingReferenceCount(XmlElement state) {
        if (state == null) return 0;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (XmlElement r in state.SelectNodes("references/reference")) ids.Add(r.GetAttribute("id"));
        foreach (XmlElement parent in state.SelectNodes("parents/parent")) ids.Add(parent.GetAttribute("id"));
        return ids.Count;
    }

    static XmlDocument Doc(string xml) {
        var d = new XmlDocument { XmlResolver = null };
        d.LoadXml(xml);
        return d;
    }

    static bool Same(XmlElement a, XmlElement b) {
        return a != null && b != null && a.OuterXml == b.OuterXml;
    }

    static bool SamePath(string a, string b) {
        if (String.IsNullOrWhiteSpace(a) || String.IsNullOrWhiteSpace(b)) return false;
        bool cloud = a.StartsWith("cloud:", StringComparison.Ordinal) || b.StartsWith("cloud:", StringComparison.Ordinal);
        return String.Equals(a, b, cloud ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
    }

    public static string Hash(XmlElement element) {
        if (element == null) throw new ArgumentNullException("element");
        using (var hash = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(new UTF8Encoding(false, true).GetBytes(element.OuterXml))).Replace("-", "").ToLowerInvariant();
    }

    static void Attributes(XmlElement element, IEnumerable<string> allowed) {
        foreach (XmlAttribute a in element.Attributes)
            if (!allowed.Contains(a.Name)) throw new InvalidOperationException("Unbekannte Relationsangabe: " + a.Name);
    }

    internal static bool IsCatalogue(string op) {
        return op=="set-publishers" || op=="edit-periodicals" || op=="create-periodical" || op=="set-person-sex";
    }
    internal static readonly string[] PeriodicalFields = {
        "Name","StandardAbbreviation","UserAbbreviation1","UserAbbreviation2","Issn","Eissn","Pagination"
    };
    static string NameKey(string name) {
        return (name??"").Trim().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }
    static void UniquePeriodical(Project p,string name,string self) {
        if(String.IsNullOrWhiteSpace(name))throw new InvalidOperationException("Zeitschriftenname fehlt.");
        var hit=p.Periodicals.FirstOrDefault(x=>x.Id.ToString()!=self && NameKey(x.Name)==NameKey(name));
        if(hit!=null)throw new InvalidOperationException("Zeitschrift bereits vorhanden: "+hit.Id+". Zuordnung prüfen oder merge-periodicals verwenden.");
    }
    static object CatalogueEntity(Project p,string id,bool sex) {
        if(sex) {
            var person=p.Persons.Single(x=>x.Id.ToString()==id);
            if(person.Protected)throw new InvalidOperationException("Geschützte Person: "+id);
            return person;
        }
        var journal=PeriodicalById(p,id);
        if(journal.Protected)throw new InvalidOperationException("Geschützte Zeitschrift: "+id);
        return journal;
    }
    static string CatalogueValue(object item,string field) {
        return Convert.ToString(item.GetType().GetProperty(field).GetValue(item,null),System.Globalization.CultureInfo.InvariantCulture)??"";
    }
    static void SetCatalogueValue(object item,string field,string value) {
        var prop=item.GetType().GetProperty(field);
        prop.SetValue(item,prop.PropertyType.IsEnum?Enum.Parse(prop.PropertyType,value):(object)value,null);
    }
    // Undoing an edit restores every field but leaves a new modification date. Journals up to 1.4.2 still hold the dated stamp.
    static string PeriodicalStamp(Periodical j,bool dated=false) {
        var row=Doc("<entry/>").DocumentElement;
        foreach(string field in PeriodicalFields.Concat(dated?new[]{"Notes","CreatedBy","ModifiedBy","Protected"}:new[]{"Notes","CreatedBy","Protected"}))
            row.SetAttribute(field,CatalogueValue(j,field));
        row.SetAttribute("created",j.CreatedOn.Ticks.ToString());
        if(dated)row.SetAttribute("modified",j.ModifiedOn.Ticks.ToString());
        row.SetAttribute("id",j.Id.ToString());
        return Hash(row);
    }
    // Publishers form an ordered collection. A single requested value replaces the whole list.
    static string PublisherIds(Reference r) {
        return String.Join(",",r.Publishers.Select(x=>x.Id.ToString()).ToArray());
    }
    static Publisher[] FindPublishers(Project p,string name) {
        return p.Publishers.Where(x=>NameKey(x.Name)==NameKey(name)).ToArray();
    }
    static XmlDocument PublisherPlan(Project p,XmlElement spec,string path,int max) {
        Attributes(spec,new[]{"operation"});
        var items=spec.SelectNodes("item").Cast<XmlElement>().ToArray();
        if(items.Length!=spec.ChildNodes.Count||items.Length<1||items.Length>Math.Min(max,50))
            throw new InvalidOperationException("Verlagsänderungen: "+items.Length+", Grenze: "+Math.Min(max,50));
        var doc=Doc("<relationPlan schema='1' operation='set-publishers'><before><state><references/></state></before><after><state/></after></relationPlan>");
        var root=doc.DocumentElement;
        root.SetAttribute("moduleVersion",ModuleVersion);root.SetAttribute("projectKey",p.Key);root.SetAttribute("projectPath",path);
        root.SetAttribute("affectedReferences",items.Length.ToString());
        root.AppendChild(doc.ImportNode(spec,true));
        var seen=new HashSet<Guid>();
        var requested=new Dictionary<string,string>();
        foreach(var row in items){
            Attributes(row,new[]{"id","value"});
            var r=ReferenceById(p,row.GetAttribute("id"));
            if(!seen.Add(r.Id)||row.HasChildNodes||!row.HasAttribute("value"))throw new InvalidOperationException("Uneindeutiger Verlagseintrag.");
            string name=row.GetAttribute("value");
            CitaviMacro.ValidateValue(name,"Publisher");
            if(name.Length>512||name!=name.Trim()||name.Any(Char.IsControl))throw new InvalidOperationException("Ungültiger Verlagsname.");
            var hits=name==""?new Publisher[0]:FindPublishers(p,name);
            if(hits.Length>1)throw new InvalidOperationException("Mehrere gleichnamige Verlage: "+String.Join(",",hits.Select(x=>x.Id.ToString()).ToArray()));
            if(hits.Any(x=>x.Protected)||r.Publishers.Any(x=>x.Protected))throw new InvalidOperationException("Geschützter Verlag.");
            string next=hits.Length==1?hits[0].Id.ToString():"",prev=PublisherIds(r);
            bool create=name!=""&&hits.Length==0;
            if(!create&&prev==next)throw new InvalidOperationException("Verlagszuordnung unverändert: "+r.Id);
            if(create){
                string key=NameKey(name);
                if(requested.ContainsKey(key)&&requested[key]!=name)throw new InvalidOperationException("Uneinheitliche Schreibweise für neuen Verlag.");
                requested[key]=name;
            }
            var participant=doc.CreateElement("reference");participant.SetAttribute("id",r.Id.ToString());
            root["before"]["state"]["references"].AppendChild(participant);
            var old=doc.CreateElement("entry");old.SetAttribute("id",r.Id.ToString());old.SetAttribute("publisherIds",prev);
            old.SetAttribute("names",String.Join(" | ",r.Publishers.Select(x=>x.Name).ToArray()));
            root["before"]["state"].AppendChild(old);
            var target=doc.CreateElement("entry");target.SetAttribute("id",r.Id.ToString());target.SetAttribute("publisherIds",next);
            target.SetAttribute("name",hits.Length==1?hits[0].Name:name);
            if(create)target.SetAttribute("create","true");
            root["after"]["state"].AppendChild(target);
        }
        return doc;
    }
    static string PublisherStamp(Publisher x) {
        var row=Doc("<publisher/>").DocumentElement;
        foreach(string k in new[]{"Id","Name","Notes","Protected","CreatedBy","ModifiedBy"})row.SetAttribute(k,CatalogueValue(x,k));
        row.SetAttribute("created",x.CreatedOn.Ticks.ToString());row.SetAttribute("modified",x.ModifiedOn.Ticks.ToString());
        return Hash(row);
    }
    static Publisher[] ResolvePublishers(Project p,string ids){
        return ids.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(id=>p.Publishers.Single(x=>x.Id.ToString()==id&&!x.Protected)).ToArray();
    }
    static void PlanPublisherActions(Project p,XmlElement plan,XmlElement prior,XmlElement log,string path,
            List<Action> changes,Stack<Action> restore,Action guard,out Action checkSource){
        bool undo=prior!=null;
        var initial=plan["before"]["state"].SelectNodes("entry").Cast<XmlElement>().ToArray();
        var targets=plan["after"]["state"].SelectNodes("entry").Cast<XmlElement>().ToArray();
        var created=new Dictionary<string,Publisher>();
        foreach(string name in targets.Where(x=>x.HasAttribute("create")).Select(x=>x.GetAttribute("name")).Distinct()){
            if(undo){
                var receipt=prior.SelectNodes("createdPublisher").Cast<XmlElement>().Single(x=>x.GetAttribute("name")==name);
                var entity=ResolvePublishers(p,receipt.GetAttribute("id")).Single();
                if(entity.Name!=name||PublisherStamp(entity)!=receipt.GetAttribute("stamp")||entity.EntityLinks.Any()||
                   entity.References.Any(r=>!targets.Any(x=>x.GetAttribute("id")==r.Id.ToString()&&x.GetAttribute("name")==name)))
                    throw new InvalidOperationException("Angelegter Verlag geändert oder anderweitig verknüpft.");
                created.Add(name,entity);
            }else{
                var entity=new Publisher(p,name);
                if(entity.Name!=name||entity.Protected)throw new InvalidOperationException("SDK ändert den Verlagsnamen.");
                created.Add(name,entity);
                var receipt=log.OwnerDocument.CreateElement("createdPublisher");
                receipt.SetAttribute("id",entity.Id.ToString());receipt.SetAttribute("name",name);log.AppendChild(receipt);
                changes.Add(delegate{
                    if(FindPublishers(p,entity.Name).Length!=0)throw new InvalidOperationException("Verlag inzwischen angelegt.");
                    p.Publishers.Add(entity);
                    restore.Push(delegate{
                        if(entity.References.Any()||entity.EntityLinks.Any()||entity.Protected||PublisherStamp(entity)!=receipt.GetAttribute("stamp"))throw new InvalidOperationException("Verlag seit Anlage verändert.");
                        p.Publishers.Remove(entity);
                    });
                    receipt.SetAttribute("stamp",PublisherStamp(entity));
                    CitaviMacro.AtomicSave(log.OwnerDocument,path);
                });
            }
        }
        Func<XmlElement,string> ids=row=>row.HasAttribute("create")?created[row.GetAttribute("name")].Id.ToString():row.GetAttribute("publisherIds");
        checkSource=delegate{
            foreach(var row in undo?targets:initial){
                var r=ReferenceById(p,row.GetAttribute("id"));
                if(PublisherIds(r)!=ids(row)||r.Publishers.Any(x=>x.Protected))throw new InvalidOperationException("Verlagszuordnung geändert: "+r.Id);
            }
        };
        for(int n=0;n<targets.Length;n++){
            var r=ReferenceById(p,initial[n].GetAttribute("id"));
            var from=ids(undo?targets[n]:initial[n]);var to=ids(undo?initial[n]:targets[n]);
            if(undo)ResolvePublishers(p,to);
            changes.Add(delegate{
                var wanted=ResolvePublishers(p,to);
                var old=r.Publishers.ToArray();
                if(PublisherIds(r)!=from||old.Any(x=>x.Protected))throw new InvalidOperationException("Verlagskonflikt: "+r.Id);
                string observed=from;
                restore.Push(delegate{
                    if(PublisherIds(r)!=observed||old.Any(x=>x.Protected))throw new InvalidOperationException("Verlagskonflikt während Rücknahme.");
                    r.Publishers.Clear();foreach(var item in old){guard();r.Publishers.Add(item);}
                    if(PublisherIds(r)!=from)throw new InvalidOperationException("Reihenfolge nicht wiederhergestellt.");
                });
                r.Publishers.Clear();observed=PublisherIds(r);
                foreach(var item in wanted){guard();r.Publishers.Add(item);observed=PublisherIds(r);}
                if(observed!=to)throw new InvalidOperationException("Verlagsziel verfehlt: "+r.Id);
            });
        }
        if(undo)foreach(var pair in created){
            var item=pair.Value;
            string expected=PublisherStamp(item);
            changes.Add(delegate{
                if(item.Protected||item.References.Any()||item.EntityLinks.Any()||PublisherStamp(item)!=expected||
                   p.References.Any(r=>r.Publishers.Any(x=>x.Id==item.Id)))throw new InvalidOperationException("Verlag geschützt, verändert oder weiter in Gebrauch.");
                p.Publishers.Remove(item);restore.Push(delegate{p.Publishers.Add(item);});
                if(p.Publishers.Any(x=>x.Id==item.Id))throw new InvalidOperationException("Verlag nicht entfernt.");
            });
        }
    }
    static XmlDocument CataloguePlan(Project p,XmlElement spec,string projectPath,int maxLimit) {
        string op=spec.GetAttribute("operation");
        if(op=="set-publishers")return PublisherPlan(p,spec,projectPath,maxLimit);
        bool create=op=="create-periodical", sex=op=="set-person-sex";
        Attributes(spec,new[]{"operation","maximumAffectedReferences"});
        int limit;
        if(!Int32.TryParse(spec.GetAttribute("maximumAffectedReferences"),out limit)||limit<1||limit>100)
            throw new InvalidOperationException("Titelgrenze muss 1 bis 100 sein.");
        var rows=spec.SelectNodes("item").Cast<XmlElement>().ToArray();
        if(rows.Length<1||rows.Length>(create?1:25)||spec.ChildNodes.Count!=rows.Length)
            throw new InvalidOperationException("Genau eine Anlage oder 1 bis 25 Änderungen erwartet.");
        var d=Doc("<relationPlan schema='1'><before><state><references/></state></before><after><state/></after></relationPlan>");
        var plan=d.DocumentElement;
        plan.SetAttribute("moduleVersion",ModuleVersion);
        plan.SetAttribute("operation",op);plan.SetAttribute("projectKey",p.Key);plan.SetAttribute("projectPath",projectPath);
        plan.SetAttribute("maximumAffectedReferences",limit.ToString());
        plan.AppendChild(d.ImportNode(spec,true));
        var seen=new HashSet<string>();var refs=new HashSet<string>();var names=new HashSet<string>();
        var fields=sex?new[]{"Sex"}:PeriodicalFields;
        foreach(var item in rows) {
            Attributes(item,create?fields:fields.Concat(new[]{"id","expectedName"}));
            if(item.HasChildNodes)throw new InvalidOperationException("Nur skalare Angaben erlaubt.");
            string id=item.GetAttribute("id");
            Guid guid;
            if(!create&&(!Guid.TryParseExact(id,"D",out guid)||guid.ToString()!=id||!seen.Add(id)))
                throw new InvalidOperationException("Ungültige oder doppelte ID: "+id);
            object entity=create?null:CatalogueEntity(p,id,sex);
            var before=d.CreateElement("entry");before.SetAttribute("id",id);
            if(!create) {
                string name=sex?((Person)entity).FullName:((Periodical)entity).Name;
                if(!item.HasAttribute("expectedName")||String.IsNullOrWhiteSpace(name)||item.GetAttribute("expectedName")!=name)
                    throw new InvalidOperationException("Erwarteter Name stimmt nicht: "+id);
                if(sex)refs.UnionWith(CitaviPeople.ReferencesForPerson(p,id));
                else refs.UnionWith(p.References.Where(r=>r.Periodical!=null&&r.Periodical.Id.ToString()==id).Select(r=>r.Id.ToString()));
                foreach(var field in fields)before.SetAttribute(field,CatalogueValue(entity,field));
                plan["before"]["state"].AppendChild(before);
            }
            var after=(XmlElement)before.CloneNode(true);
            foreach(var field in fields) {
                if(!item.HasAttribute(field)) {
                    if(create)after.SetAttribute(field,field=="Pagination"?"Unknown":"");
                    continue;
                }
                var value=item.GetAttribute(field);
                CitaviMacro.ValidateValue(value,field);
                if(value.Length>512||value!=value.Trim()||value.Any(Char.IsControl))
                    throw new InvalidOperationException("Ungültiger Feldwert: "+field);
                if(field=="Pagination"&&value=="")value="Unknown";
                if((sex||field=="Pagination")&&!Enum.GetNames(sex?typeof(SwissAcademic.Sex):typeof(Pagination)).Contains(value))
                    throw new InvalidOperationException("Unbekannter Wert: "+field);
                after.SetAttribute(field,value);
            }
            if(!sex) {
                var name=after.GetAttribute("Name");
                UniquePeriodical(p,name,id);
                if(!names.Add(NameKey(name)))throw new InvalidOperationException("Doppelter Zielname im Plan: "+id);
            }
            if(Hash(before)==Hash(after))throw new InvalidOperationException("Keine Änderung für "+id);
            plan["after"]["state"].AppendChild(after);
        }
        if(refs.Count>Math.Min(limit,maxLimit))
            throw new InvalidOperationException("Betroffene Titel: "+refs.Count+", Grenze: "+Math.Min(limit,maxLimit));
        foreach(string rid in refs.OrderBy(x=>x,StringComparer.Ordinal)) {
            var r=d.CreateElement("reference");r.SetAttribute("id",rid);
            plan["before"]["state"]["references"].AppendChild(r);
        }
        plan.SetAttribute("affectedReferences",refs.Count.ToString());
        return d;
    }
    internal static Periodical VerifyCreatedPeriodical(Project p,XmlElement journal) {
        var j=PeriodicalById(p,journal.GetAttribute("createdPeriodicalId"));
        if(j.Protected||j.References.Any()||j.EntityLinks.Any()||p.References.Any(r=>r.Periodical!=null&&r.Periodical.Id==j.Id)
           ||!new[]{PeriodicalStamp(j),PeriodicalStamp(j,true)}.Contains(journal.GetAttribute("createdStamp")))
            throw new InvalidOperationException("Angelegte Zeitschrift wurde verändert oder verknüpft.");
        return j;
    }
    static void ApplyCatalogue(Project p,XmlElement command,XmlElement result,XmlElement plan,string path,string projectPath,
                               Action guard,Action<int> inject,int max,XmlElement old=null) {
        bool undo=old!=null;
        string op=plan.GetAttribute("operation");
        bool sex=op=="set-person-sex",create=op=="create-periodical";
        if(!undo) {
            if(command.GetAttribute("operation")!=op||Hash(plan)!=command.GetAttribute("planSha256")||
               Hash(CataloguePlan(p,plan["relations"],projectPath,max).DocumentElement)!=Hash(plan))
                throw new InvalidOperationException("Stammdatenplan weicht ab.");
        } else if(old.GetAttribute("operation")!=op||command.GetAttribute("operation")!="undo-relations"||
                  ParticipatingReferenceCount(plan["before"]["state"])>max)
            throw new InvalidOperationException("Unzulässige Rücknahme.");
        var fields=sex?new[]{"Sex"}:PeriodicalFields;
        var source=plan[undo?"after":"before"]["state"];
        var target=plan[undo?"before":"after"]["state"];
        var d=Doc("<relationJournal schema='1' state='prepared'><steps/></relationJournal>");
        var root=d.DocumentElement;
        foreach(string k in new[]{"operation","requestId","writePlanSha256"})root.SetAttribute(k,command.GetAttribute(k));
        root.SetAttribute("planSha256",Hash(plan));root.SetAttribute("projectKey",p.Key);root.SetAttribute("projectPath",projectPath);
        root.AppendChild(d.ImportNode(plan,true));
        foreach(string k in new[]{"before","after"})root.AppendChild(d.ImportNode(plan[k],true));
        var changes=new List<Action>();var restore=new Stack<Action>();
        Action checkSource=delegate{
            if(create){if(undo)VerifyCreatedPeriodical(p,old);else UniquePeriodical(p,target["entry"].GetAttribute("Name"),"");return;}
            var affected=new HashSet<string>();
            foreach(XmlElement row in source.SelectNodes("entry")){
                var id=row.GetAttribute("id");var obj=CatalogueEntity(p,id,sex);
                if(fields.Any(k=>row.GetAttribute(k)!=CatalogueValue(obj,k)))throw new InvalidOperationException("Stammdaten geändert: "+id);
                if(sex)affected.UnionWith(CitaviPeople.ReferencesForPerson(p,id));
                else affected.UnionWith(p.References.Where(r=>r.Periodical!=null&&r.Periodical.Id.ToString()==id).Select(r=>r.Id.ToString()));
            }
            if(!affected.SetEquals(plan.SelectNodes("before/state/references/reference").Cast<XmlElement>().Select(r=>r.GetAttribute("id"))))
                throw new InvalidOperationException("Verknüpfte Titel haben sich geändert.");
        };
        if(op=="set-publishers"){
            PlanPublisherActions(p,plan,old,root,path,changes,restore,guard,out checkSource);
            checkSource();
        }else{
        checkSource();
        if(create&&undo){
            var remove=VerifyCreatedPeriodical(p,old);
            result.SetAttribute("removedPeriodicalId",remove.Id.ToString());
            changes.Add(delegate{
                VerifyCreatedPeriodical(p,old);p.Periodicals.Remove(remove);
                restore.Push(delegate{p.Periodicals.Add(remove);});
                if(p.Periodicals.Any(x=>x.Id==remove.Id))throw new InvalidOperationException("Zeitschrift noch vorhanden.");
            });
        }else if(create){
            var row=target["entry"];
            changes.Add(delegate{
                var j=new Periodical(p,row.GetAttribute("Name"));
                foreach(string k in fields)if(CatalogueValue(j,k)!=row.GetAttribute(k))SetCatalogueValue(j,k,row.GetAttribute(k));
                if(fields.Any(k=>CatalogueValue(j,k)!=row.GetAttribute(k)))throw new InvalidOperationException("SDK normalisiert Zeitschrift.");
                guard();UniquePeriodical(p,j.Name,"");
                root.SetAttribute("createdPeriodicalId",j.Id.ToString());CitaviMacro.AtomicSave(d,path);
                p.Periodicals.Add(j);
                restore.Push(delegate{if(j.References.Any()||j.EntityLinks.Any()||j.Protected)throw new InvalidOperationException();p.Periodicals.Remove(j);});
                if(!p.Periodicals.Any(x=>x.Id==j.Id)||fields.Any(k=>CatalogueValue(j,k)!=row.GetAttribute(k)))throw new InvalidOperationException("Anlage nicht bestätigt.");
                root.SetAttribute("createdStamp",PeriodicalStamp(j));
                result.SetAttribute("createdPeriodicalId",j.Id.ToString());
            });
        }else foreach(XmlElement row in target.SelectNodes("entry")){
            string id=row.GetAttribute("id");
            object obj=CatalogueEntity(p,id,sex);
            if(!sex)UniquePeriodical(p,row.GetAttribute("Name"),id);
            foreach(string field in fields) {
                string k=field,from=CatalogueValue(obj,k),to=row.GetAttribute(k);
                if(from==to)continue;
                changes.Add(delegate{
                    if(CatalogueEntity(p,id,sex)!=obj||CatalogueValue(obj,k)!=from)throw new InvalidOperationException("Stammdaten abweichend: "+id);
                    SetCatalogueValue(obj,k,to);
                    var observed=CatalogueValue(obj,k);
                    restore.Push(delegate{
                        if(CatalogueValue(obj,k)!=observed)throw new InvalidOperationException("Fremdänderung.");
                        SetCatalogueValue(obj,k,from);
                    });
                    if(observed!=to)throw new InvalidOperationException("SDK-Sollwert abweichend: "+id+" "+k);
                });
            }
        }
        }
        if(changes.Count==0)throw new InvalidOperationException("Keine Änderungen.");
        CitaviMacro.EnsureNewJournal(path);CitaviMacro.AtomicSave(d,path);
        result.SetAttribute("journal",path);
        try {
            for(int i=0;i<changes.Count;i++){
                guard();if(inject!=null)inject(i);
                var step=d.CreateElement("step");step.SetAttribute("index",i.ToString());step.SetAttribute("state","attempted");
                root["steps"].AppendChild(step);CitaviMacro.AtomicSave(d,path);
                changes[i]();step.SetAttribute("state","verified");CitaviMacro.AtomicSave(d,path);
            }
            guard();root.SetAttribute("state","applied");CitaviMacro.AtomicSave(d,path);
            result.SetAttribute("affectedReferences",plan.GetAttribute("affectedReferences"));
        }catch{
            bool clean=true;
            while(restore.Count!=0){var reverse=restore.Pop();try{guard();reverse();}catch{clean=false;}}
            try{checkSource();}catch{clean=false;}
            root.SetAttribute("state",clean?"rolled-back":"rollback-failed");CitaviMacro.AtomicSave(d,path);throw;
        }
    }

    static Periodical PeriodicalById(Project p, string id) {
        Guid g;
        if (!Guid.TryParseExact(id, "D", out g)) throw new InvalidOperationException("Zeitschriften-ID ungueltig.");
        var x = p.Periodicals.FirstOrDefault(y => y.Id == g);
        if (x == null) throw new InvalidOperationException("Zeitschrift nicht im gebundenen Projekt.");
        return x;
    }

    static SeriesTitle SeriesTitleById(Project p, string id) {
        Guid g;
        if (!Guid.TryParseExact(id, "D", out g)) throw new InvalidOperationException("Schriftenreihen-ID ungueltig.");
        var x = p.SeriesTitles.FirstOrDefault(y => y.Id == g);
        if (x == null) throw new InvalidOperationException("Schriftenreihe nicht im gebundenen Projekt.");
        return x;
    }

    static string NormSeriesName(string s) {
        return (s ?? "").Normalize().Trim();
    }

    static Reference ReferenceById(Project p, string id) {
        Guid g;
        if (!Guid.TryParseExact(id, "D", out g)) throw new InvalidOperationException("Titel-ID ungueltig.");
        var x = p.References.FirstOrDefault(y => y.Id == g);
        if (x == null) throw new InvalidOperationException("Titel nicht im gebundenen Projekt.");
        return x;
    }

    static bool IsAllowedParentType(ReferenceType type) {
        if (type == null) return false;
        return type == ReferenceType.BookEdited
            || type == ReferenceType.LegalCommentary
            || type == ReferenceType.CollectedWorks
            || type == ReferenceType.ConferenceProceedings
            || type == ReferenceType.Book
            || type == ReferenceType.SpecialIssue;
    }

    static void ValidateParentAssignment(Project p, Reference child, Reference parent) {
        if (parent == null) return;
        if (parent.Id == child.Id) throw new InvalidOperationException("Selbst-Elternwerk ist nicht erlaubt.");
        var visited = new HashSet<Guid>();
        var cursor = parent;
        while (cursor != null) {
            if (cursor.Id == child.Id) throw new InvalidOperationException("Zyklus im Elternwerk-Verweis nicht erlaubt.");
            if (!visited.Add(cursor.Id)) throw new InvalidOperationException("Bestehender Zyklus in der Elternwerk-Kette erkannt.");
            cursor = cursor.ParentReference;
        }
        if (p.References.Any(x => x.ParentReference != null && x.ParentReference.Id == child.Id))
            throw new InvalidOperationException("Titel besitzt bereits untergeordnete Kind-Beitraege und kann kein Elternwerk erhalten.");
        if (!IsAllowedParentType(parent.ReferenceType))
            throw new InvalidOperationException("Ziel-Elternwerk hat keinen zulaessigen Elternwerk-Typ.");
        if (parent.ReferenceType.AllowedChildren == null || !parent.ReferenceType.AllowedChildren.Contains(child.ReferenceType))
            throw new InvalidOperationException("Elternwerk-Typ laesst diesen Kind-Dokumenttyp im Citavi-SDK nicht zu.");
    }

    static int ResolveLimit(XmlElement spec, int maxAffectedLimit) {
        if (maxAffectedLimit < 1 || maxAffectedLimit > 100)
            throw new InvalidOperationException("Konfigurierte Obergrenze betroffener Titel ungueltig (1 bis 100).");
        if (!spec.HasAttribute("maximumAffectedReferences")) return maxAffectedLimit;
        int requested;
        if (!Int32.TryParse(spec.GetAttribute("maximumAffectedReferences"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out requested) || requested < 1 || requested > 100)
            throw new InvalidOperationException("Explizite Obergrenze betroffener Titel (1 bis 100) erforderlich.");
        return Math.Min(requested, maxAffectedLimit);
    }

    static int PlanMaxLimit(XmlElement plan, int maxAffectedLimit, bool isUndo = false) {
        if (maxAffectedLimit < 1 || maxAffectedLimit > 100)
            throw new InvalidOperationException("Konfigurierte Obergrenze betroffener Titel ungueltig (1 bis 100).");
        int max;
        if (!Int32.TryParse(plan.GetAttribute("maximumAffectedReferences"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out max) || max < 1 || max > 100 || (!isUndo && max > maxAffectedLimit))
            throw new InvalidOperationException("Obergrenze betroffener Titel fehlt oder ueberschritten. Angefordert "+max+", konfiguriert "+maxAffectedLimit+".");
        return isUndo ? Math.Min(max, maxAffectedLimit) : max;
    }

    static string[] ParticipantPeriodicals(XmlElement plan) {
        return plan.SelectNodes("participants/periodical").Cast<XmlElement>().Select(x => x.GetAttribute("id")).ToArray();
    }

    static string[] ParticipantSeriesTitles(XmlElement plan) {
        return plan.SelectNodes("participants/seriesTitle").Cast<XmlElement>().Select(x => x.GetAttribute("id")).ToArray();
    }

    static string[] ParticipantReferences(XmlElement plan) {
        return plan.SelectNodes("participants/reference").Cast<XmlElement>().Select(x => x.GetAttribute("id")).ToArray();
    }

    static HashSet<string> AffectedReferences(Project p, XmlElement plan) {
        string op = plan.GetAttribute("operation");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (op == "merge-periodicals") {
            var source = PeriodicalById(p, plan.GetAttribute("sourceId"));
            foreach (var r in p.References)
                if (r.Periodical != null && r.Periodical.Id == source.Id) ids.Add(r.Id.ToString());
        } else if (op == "set-reference-periodical" || op == "set-reference-series" || op == "set-parent-reference") {
            ids.Add(ReferenceById(p, plan.GetAttribute("referenceId")).Id.ToString());
        } else if (op == ChangeType) {
            foreach (XmlElement change in plan.SelectNodes("typeChange")) ids.Add(change.GetAttribute("referenceId"));
        } else if (op == "convert-commentary") {
            foreach (var target in ParseCommentaryTargetsFromPlan(plan)) {
                var parent = ReferenceById(p, target.ParentId);
                ids.Add(parent.Id.ToString());
                foreach (var k in CommentaryChildren(p, parent)) ids.Add(k.Id.ToString());
                foreach (string cid in target.AttachChildIds) ids.Add(ReferenceById(p, cid).Id.ToString());
            }
        } else {
            throw new InvalidOperationException("Relationsoperation nicht freigegeben.");
        }
        return ids;
    }

    static string ReferenceContentSha256(Reference r, bool excludeDerivedAutoKeys = false, bool changingType = false) {
        var sb = new StringBuilder();
        Action<string, string> add = delegate(string k, string v) {
            sb.Append(k).Append('=').Append(v == null ? "" : v.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(v ?? "").Append('\n');
        };
        add("Title", r.Title);
        add("Subtitle", r.Subtitle);
        add("TitleSupplement", r.TitleSupplement);
        if (r.ShortTitleUpdateType == UpdateType.Automatic) {
            if (!excludeDerivedAutoKeys && !changingType) add("ShortTitle", r.BuildAutoShortTitle() ?? "");
        } else {
            add("ShortTitle", r.ShortTitle);
        }
        add("ShortTitleUpdateType", r.ShortTitleUpdateType.ToString());
        if (!excludeDerivedAutoKeys || r.CitationKeyUpdateType != UpdateType.Automatic) add("CitationKey", r.CitationKey);
        add("CitationKeyUpdateType", r.CitationKeyUpdateType.ToString());
        add("Edition", r.Edition);
        add("Year", r.Year);
        add("PlaceOfPublication", r.PlaceOfPublication);
        add("Isbn", r.Isbn.ToString());
        add("Doi", r.Doi);
        add("Volume", r.Volume);
        add("Number", r.Number);
        add("NumberOfVolumes", r.NumberOfVolumes);
        add("PageRange", r.PageRange.OriginalString);
        add("PageCount", r.PageCount.ToString());
        add("OnlineAddress", r.OnlineAddress);
        add("AccessDate", r.AccessDate);
        add("Abstract", r.Abstract == null ? "" : r.Abstract.Text);
        add("TableOfContents", r.TableOfContents == null ? "" : r.TableOfContents.Text);
        add("Notes", r.Notes);
        add("Language", r.Language);
        add("CustomField1", r.CustomField1);
        add("CustomField2", r.CustomField2);
        add("CustomField3", r.CustomField3);
        add("CustomField4", r.CustomField4);
        add("CustomField5", r.CustomField5);
        add("CustomField6", r.CustomField6);
        add("CustomField7", r.CustomField7);
        add("CustomField8", r.CustomField8);
        add("CustomField9", r.CustomField9);
        add("SpecificField1", r.SpecificField1);
        add("SpecificField2", r.SpecificField2);
        add("SpecificField3", r.SpecificField3);
        add("SpecificField4", r.SpecificField4);
        add("SpecificField5", r.SpecificField5);
        add("SpecificField6", r.SpecificField6);
        add("SpecificField7", r.SpecificField7);
        add("HasLabel1", r.HasLabel1 ? "1" : "0");
        add("HasLabel2", r.HasLabel2 ? "1" : "0");
        add("Rating", r.Rating.ToString(System.Globalization.CultureInfo.InvariantCulture));
        add("StaticIds", r.StaticIds == null ? "" : String.Join(",", r.StaticIds));
        add("SeriesTitle", r.SeriesTitle == null ? "" : r.SeriesTitle.Id.ToString());
        add("Periodical", r.Periodical == null ? "" : r.Periodical.Id.ToString());
        if (changingType) { add("Date", r.Date); add("Date2", r.Date2); } else {
            add("Authors", String.Join(",", r.Authors.Select(x => x.Id.ToString())));
            add("Editors", String.Join(",", r.Editors.Select(x => x.Id.ToString())));
            add("Collaborators", String.Join(",", r.Collaborators.Select(x => x.Id.ToString())));
        }
        add("Organizations", String.Join(",", r.Organizations.Select(x => x.Id.ToString())));
        add("Translators", String.Join(",", r.Translators.Select(x => x.Id.ToString())));
        add("OthersInvolved", String.Join(",", r.OthersInvolved.Select(x => x.Id.ToString())));
        add("Publishers", String.Join(",", r.Publishers.Select(x => x.Id.ToString())));
        add("Categories", String.Join(",", r.Categories.Select(x => x.Id.ToString())));
        add("Keywords", String.Join(",", r.Keywords.Select(x => x.Id.ToString())));
        add("Groups", String.Join(",", r.Groups.Select(x => x.Id.ToString())));
        add("Quotations", String.Join("|", r.Quotations.OrderBy(q => q.Id.ToString(), StringComparer.Ordinal).Select(q => q.Id.ToString() + ":" + (q.CoreStatement ?? "") + ":" + (q.Text ?? ""))));
        add("Locations", String.Join("|", r.Locations.OrderBy(l => l.Id.ToString(), StringComparer.Ordinal).Select(l => l.Id.ToString() + ":" + (l.Address == null ? "" : l.Address.ToString()) + ":" + (l.Notes ?? ""))));
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(new UTF8Encoding(false, true).GetBytes(sb.ToString()))).Replace("-", "").ToLowerInvariant();
    }

    static XmlElement Capture(Project p, XmlElement plan, int maxAffectedLimit, bool isUndo = false) {
        string op = plan.GetAttribute("operation");
        int max = PlanMaxLimit(plan, maxAffectedLimit, isUndo);
        var perIds = ParticipantPeriodicals(plan);
        var serIds = ParticipantSeriesTitles(plan);
        var refPartIds = ParticipantReferences(plan);
        if (perIds.Distinct(StringComparer.Ordinal).Count() != perIds.Length || serIds.Distinct(StringComparer.Ordinal).Count() != serIds.Length || refPartIds.Distinct(StringComparer.Ordinal).Count() != refPartIds.Length)
            throw new InvalidOperationException("Mehrdeutige Planteilnehmer.");
        if (perIds.Length == 0 && serIds.Length == 0 && refPartIds.Length == 0)
            throw new InvalidOperationException("Planteilnehmer fehlen.");

        var d = Doc(op == "set-reference-series" ? "<state><periodicals/><seriesTitles/><references/><parents/></state>" : "<state><periodicals/><references/><parents/></state>");
        var root = d.DocumentElement;

        foreach (string id in perIds.OrderBy(x => x, StringComparer.Ordinal)) {
            var per = PeriodicalById(p, id);
            var e = d.CreateElement("periodical");
            e.SetAttribute("id", per.Id.ToString());
            e.SetAttribute("name", per.Name ?? "");
            e.SetAttribute("issn", Convert.ToString(per.Issn, System.Globalization.CultureInfo.InvariantCulture) ?? "");
            root["periodicals"].AppendChild(e);
        }

        if (op == "set-reference-series") {
            foreach (string id in serIds.OrderBy(x => x, StringComparer.Ordinal)) {
                var ser = SeriesTitleById(p, id);
                var e = d.CreateElement("seriesTitle");
                e.SetAttribute("id", ser.Id.ToString());
                e.SetAttribute("name", ser.Name ?? "");
                root["seriesTitles"].AppendChild(e);
            }
        }

        var actualAffected = AffectedReferences(p, plan);
        bool hasBefore = plan.SelectNodes("before/state").Count > 0;
        var affected = hasBefore
            ? new HashSet<string>(plan.SelectNodes("before/state/references/reference").Cast<XmlElement>().Select(x => x.GetAttribute("id")), StringComparer.Ordinal)
            : actualAffected;
        if (!actualAffected.IsSubsetOf(affected))
            throw new InvalidOperationException("Weitere betroffene Titel ausserhalb des Plans.");
        var participating = new HashSet<string>(affected, StringComparer.Ordinal);
        string[] parentIds = new string[0];
        if (op == ChangeType) {
            parentIds = refPartIds.Where(x => !affected.Contains(x)).ToArray();
            participating.UnionWith(parentIds);
        } else if (op == "set-parent-reference") {
            string targetRefId = plan.GetAttribute("referenceId");
            parentIds = hasBefore
                ? plan.SelectNodes("before/state/parents/parent").Cast<XmlElement>().Select(x => x.GetAttribute("id")).ToArray()
                : refPartIds.Where(x => x != targetRefId).ToArray();
            foreach (string pid in parentIds) participating.Add(pid);
        }
        if (affected.Count < 1 || participating.Count < 1)
            throw new InvalidOperationException("Keine betroffenen Titel fuer die Relationsaenderung vorhanden.");
        if (participating.Count > max)
            throw new InvalidOperationException("Obergrenze betroffener Titel fehlt oder ueberschritten. Anzahl "+participating.Count+", Grenze "+max+".");

        foreach (string id in affected.OrderBy(x => x, StringComparer.Ordinal)) {
            var r = ReferenceById(p, id);
            int childCount = p.References.Count(x => x.ParentReference != null && x.ParentReference.Id == r.Id);
            var e = d.CreateElement("reference");
            e.SetAttribute("id", r.Id.ToString());
            e.SetAttribute("title", r.Title ?? "");
            e.SetAttribute("referenceType", r.ReferenceType == null ? "" : r.ReferenceType.ReferenceTypeId.ToString());
            e.SetAttribute("periodicalId", r.Periodical == null ? "" : r.Periodical.Id.ToString());
            if (op == "set-reference-series") {
                bool isCreatedTarget = plan.HasAttribute("createSeriesTitleName") && r.SeriesTitle != null && NormSeriesName(r.SeriesTitle.Name) == NormSeriesName(plan.GetAttribute("createSeriesTitleName"));
                e.SetAttribute("seriesTitleId", (r.SeriesTitle == null || isCreatedTarget) ? "" : r.SeriesTitle.Id.ToString());
                e.SetAttribute("seriesTitleName", r.SeriesTitle == null ? "" : (r.SeriesTitle.Name ?? ""));
            }
            e.SetAttribute("parentReferenceId", r.ParentReference == null ? "" : r.ParentReference.Id.ToString());
            e.SetAttribute("childCount", childCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (op == ChangeType) {
                foreach (string role in TypeRoles) e.SetAttribute(role, RoleIds(TypeRole(r, role)));
                e.SetAttribute("protectedSha256", ReferenceContentSha256(r, false, true));
            }
            root["references"].AppendChild(e);
        }

        if (op == ChangeType || op == "set-parent-reference") {
            foreach (string pid in parentIds.OrderBy(x => x, StringComparer.Ordinal)) {
                var parent = ReferenceById(p, pid);
                var e = d.CreateElement("parent");
                e.SetAttribute("id", parent.Id.ToString());
                e.SetAttribute("title", parent.Title ?? "");
                e.SetAttribute("referenceType", parent.ReferenceType == null ? "" : parent.ReferenceType.ReferenceTypeId.ToString());
                e.SetAttribute("parentReferenceId", parent.ParentReference == null ? "" : parent.ParentReference.Id.ToString());
                root["parents"].AppendChild(e);
            }
        }

        foreach (string rid in refPartIds) ReferenceById(p, rid);
        return root;
    }

    public static XmlDocument Prepare(Project p, XmlElement spec, string projectPath, int maxAffectedLimit = 20) {
        if (p == null) throw new ArgumentNullException("p");
        if (String.IsNullOrEmpty(p.Key)) throw new InvalidOperationException("Projekt-Key fehlt.");
        if (String.IsNullOrWhiteSpace(projectPath)) throw new InvalidOperationException("Projektpfad fehlt.");
        if (spec == null || spec.Name != "relations") throw new InvalidOperationException("relations erwartet.");
        string op = spec.GetAttribute("operation");
        if (IsCatalogue(op)) return CataloguePlan(p,spec,projectPath,maxAffectedLimit);
        if (!Operations.Contains(op)) throw new InvalidOperationException("Relationsoperation nicht freigegeben.");

        var allowed = new List<string> { "operation", "maximumAffectedReferences" };
        if (op == "merge-periodicals") allowed.AddRange(new[] { "sourceId", "targetId" });
        else if (op == "set-reference-periodical") allowed.AddRange(new[] { "referenceId", "periodicalId" });
        else if (op == "set-reference-series") allowed.AddRange(new[] { "referenceId", "seriesTitleId", "seriesTitleName" });
        else if (op == "set-parent-reference") allowed.AddRange(new[] { "referenceId", "parentReferenceId" });
        else if (op != ChangeType) allowed.AddRange(new[] { "parentReferenceId", "attachChildIds", "targetParentType", "targetChildType" });
        Attributes(spec, allowed);
        if (op != ChangeType && op != "convert-commentary" && (spec.SelectNodes("*").Count != 0 || !String.IsNullOrWhiteSpace(spec.InnerText)))
            throw new InvalidOperationException("Unbekannte Relationselemente oder Freitext.");

        int max = ResolveLimit(spec, maxAffectedLimit);
        var d = Doc("<relationPlan schema='1' moduleVersion='" + ModuleVersion + "'><participants/></relationPlan>");
        var root = d.DocumentElement;
        foreach (var pair in new[] {
            new[] { "operation", op },
            new[] { "projectKey", p.Key },
            new[] { "projectPath", projectPath },
            new[] { "id", Guid.NewGuid().ToString("N") },
            new[] { "maximumAffectedReferences", max.ToString(System.Globalization.CultureInfo.InvariantCulture) }
        }) root.SetAttribute(pair[0], pair[1]);

        var perIds = new HashSet<string>(StringComparer.Ordinal);
        var serIds = new HashSet<string>(StringComparer.Ordinal);
        var refIds = new HashSet<string>(StringComparer.Ordinal);

        if (op == "merge-periodicals") {
            var source = PeriodicalById(p, spec.GetAttribute("sourceId"));
            var target = PeriodicalById(p, spec.GetAttribute("targetId"));
            if (source.Id == target.Id) throw new InvalidOperationException("Verschiedene Zeitschriften erforderlich.");
            if (source.Protected || target.Protected) throw new InvalidOperationException("Geschützte Zeitschrift.");
            root.SetAttribute("sourceId", source.Id.ToString());
            root.SetAttribute("targetId", target.Id.ToString());
            perIds.Add(source.Id.ToString());
            perIds.Add(target.Id.ToString());
        } else if (op == "set-reference-periodical") {
            var r = ReferenceById(p, spec.GetAttribute("referenceId"));
            if (!spec.HasAttribute("periodicalId")) throw new InvalidOperationException("periodicalId-Attribut fehlt.");
            string wantedId = spec.GetAttribute("periodicalId");
            var target = wantedId == "" ? null : PeriodicalById(p, wantedId);
            if((target!=null&&target.Protected)||(r.Periodical!=null&&r.Periodical.Protected))
                throw new InvalidOperationException("Geschützte Zeitschrift.");
            string beforeId = r.Periodical == null ? "" : r.Periodical.Id.ToString();
            string afterId = target == null ? "" : target.Id.ToString();
            if (beforeId == afterId) throw new InvalidOperationException("Keine Aenderung geplant.");
            root.SetAttribute("referenceId", r.Id.ToString());
            root.SetAttribute("periodicalId", afterId);
            refIds.Add(r.Id.ToString());
            if (beforeId != "") perIds.Add(beforeId);
            if (afterId != "") perIds.Add(afterId);
        } else if (op == "set-reference-series") {
            var r = ReferenceById(p, spec.GetAttribute("referenceId"));
            bool hasId = spec.HasAttribute("seriesTitleId"), hasName = spec.HasAttribute("seriesTitleName");
            if (hasId == hasName) throw new InvalidOperationException("Genau eines der Attribute seriesTitleId oder seriesTitleName erforderlich.");
            string beforeId = r.SeriesTitle == null ? "" : r.SeriesTitle.Id.ToString();
            string beforeName = r.SeriesTitle == null ? "" : (r.SeriesTitle.Name ?? "");
            string afterId = "";
            string afterName = "";
            string createName = null;
            if (hasId) {
                string wantedId = spec.GetAttribute("seriesTitleId");
                var target = wantedId == "" ? null : SeriesTitleById(p, wantedId);
                afterId = target == null ? "" : target.Id.ToString();
                afterName = target == null ? "" : (target.Name ?? "");
                if (beforeId == afterId) throw new InvalidOperationException("Keine Aenderung geplant.");
            } else {
                string wantedName = spec.GetAttribute("seriesTitleName");
                CitaviMacro.ValidateValue(wantedName, "seriesTitleName");
                if (String.IsNullOrWhiteSpace(wantedName)) throw new InvalidOperationException("seriesTitleName darf nicht leer sein; zum Entfernen seriesTitleId='' verwenden.");
                var exactMatches = p.SeriesTitles.Where(x => NormSeriesName(x.Name) == NormSeriesName(wantedName)).ToArray();
                if (exactMatches.Length > 1) throw new InvalidOperationException("Schriftenreihe mehrfach vorhanden; seriesTitleId angeben: " + wantedName);
                if (exactMatches.Length == 1) {
                    afterId = exactMatches[0].Id.ToString();
                    afterName = exactMatches[0].Name ?? "";
                    if (beforeId == afterId) throw new InvalidOperationException("Keine Aenderung geplant.");
                } else {
                    var ciMatches = p.SeriesTitles.Where(x => String.Equals(NormSeriesName(x.Name), NormSeriesName(wantedName), StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (ciMatches.Length > 0) throw new InvalidOperationException("Schriftenreihe existiert bereits in abweichender Schreibweise im Projekt; erst klaeren: " + wantedName);
                    createName = wantedName;
                    afterId = "";
                    afterName = wantedName;
                    if (NormSeriesName(beforeName) == NormSeriesName(wantedName)) throw new InvalidOperationException("Keine Aenderung geplant.");
                }
            }
            root.SetAttribute("referenceId", r.Id.ToString());
            root.SetAttribute("seriesTitleId", afterId);
            if (createName != null) root.SetAttribute("createSeriesTitleName", createName);
            refIds.Add(r.Id.ToString());
            if (beforeId != "") serIds.Add(beforeId);
            if (afterId != "") serIds.Add(afterId);
        } else if (op == "set-parent-reference") {
            var r = ReferenceById(p, spec.GetAttribute("referenceId"));
            if (!spec.HasAttribute("parentReferenceId")) throw new InvalidOperationException("parentReferenceId-Attribut fehlt.");
            string wantedId = spec.GetAttribute("parentReferenceId");
            var target = wantedId == "" ? null : ReferenceById(p, wantedId);
            ValidateParentAssignment(p, r, target);
            string beforeId = r.ParentReference == null ? "" : r.ParentReference.Id.ToString();
            string afterId = target == null ? "" : target.Id.ToString();
            if (beforeId == afterId) throw new InvalidOperationException("Keine Aenderung geplant.");
            root.SetAttribute("referenceId", r.Id.ToString());
            root.SetAttribute("parentReferenceId", afterId);
            refIds.Add(r.Id.ToString());
            if (beforeId != "") refIds.Add(beforeId);
            if (afterId != "") refIds.Add(afterId);
        } else if (op == ChangeType) {
            PrepareTypeChanges(p, spec, root, refIds);
        } else {
            var targets = ParseCommentaryTargetsFromSpec(spec);
            string targetParentName = spec.HasAttribute("targetParentType") ? spec.GetAttribute("targetParentType") : "LegalCommentary";
            string targetChildName = spec.HasAttribute("targetChildType") ? spec.GetAttribute("targetChildType") : "ContributionInLegalCommentary";
            var targetParentType = ResolveCommentaryType(targetParentName);
            var targetChildType = ResolveCommentaryType(targetChildName);
            root.SetAttribute("targetParentType", targetParentType.ReferenceTypeId.ToString());
            root.SetAttribute("targetChildType", targetChildType.ReferenceTypeId.ToString());
            bool useSingleAttr = targets.Length == 1 && targets[0].AttachChildIds.Length == 0 && spec.HasAttribute("parentReferenceId");
            XmlElement commentariesEl = null;
            if (useSingleAttr) {
                root.SetAttribute("parentReferenceId", targets[0].ParentId);
            } else {
                commentariesEl = d.CreateElement("commentaries");
                root.AppendChild(commentariesEl);
            }
            var allPlannedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var target in targets) {
                var parent = ReferenceById(p, target.ParentId);
                var kids = ValidateCommentaryConversion(p, parent, targetParentType, targetChildType, target.AttachChildIds);
                if (!allPlannedIds.Add(parent.Id.ToString()))
                    throw new InvalidOperationException("Titel mehrfach im Kommentar-Umstellungsplan: " + parent.Id);
                refIds.Add(parent.Id.ToString());
                foreach (var k in kids) {
                    if (!allPlannedIds.Add(k.Id.ToString()))
                        throw new InvalidOperationException("Titel mehrfach im Kommentar-Umstellungsplan: " + k.Id);
                    refIds.Add(k.Id.ToString());
                }
                foreach (string cid in target.AttachChildIds) {
                    if (!allPlannedIds.Add(cid))
                        throw new InvalidOperationException("Titel mehrfach im Kommentar-Umstellungsplan: " + cid);
                    refIds.Add(cid);
                }
                if (commentariesEl != null) {
                    var ce = d.CreateElement("commentary");
                    ce.SetAttribute("parentReferenceId", parent.Id.ToString());
                    if (target.AttachChildIds.Length > 0) ce.SetAttribute("attachChildIds", String.Join(",", target.AttachChildIds));
                    commentariesEl.AppendChild(ce);
                }
            }
        }

        foreach (string id in perIds.OrderBy(x => x, StringComparer.Ordinal)) {
            var e = d.CreateElement("periodical");
            e.SetAttribute("id", id);
            root["participants"].AppendChild(e);
        }
        foreach (string id in serIds.OrderBy(x => x, StringComparer.Ordinal)) {
            var e = d.CreateElement("seriesTitle");
            e.SetAttribute("id", id);
            root["participants"].AppendChild(e);
        }
        foreach (string id in refIds.OrderBy(x => x, StringComparer.Ordinal)) {
            var e = d.CreateElement("reference");
            e.SetAttribute("id", id);
            root["participants"].AppendChild(e);
        }

        var before = Capture(p, root, max);
        var after = (XmlElement)before.CloneNode(true);
        if (op == "merge-periodicals") {
            string targetId = root.GetAttribute("targetId");
            foreach (XmlElement item in after.SelectNodes("references/reference"))
                item.SetAttribute("periodicalId", targetId);
        } else if (op == "set-reference-periodical") {
            ((XmlElement)after.SelectSingleNode("references/reference[@id='" + root.GetAttribute("referenceId") + "']"))
                .SetAttribute("periodicalId", root.GetAttribute("periodicalId"));
        } else if (op == "set-reference-series") {
            var targetNode = (XmlElement)after.SelectSingleNode("references/reference[@id='" + root.GetAttribute("referenceId") + "']");
            string afterSerId = root.GetAttribute("seriesTitleId");
            targetNode.SetAttribute("seriesTitleId", afterSerId);
            string afterSerName = root.HasAttribute("createSeriesTitleName")
                ? root.GetAttribute("createSeriesTitleName")
                : (afterSerId == "" ? "" : (SeriesTitleById(p, afterSerId).Name ?? ""));
            targetNode.SetAttribute("seriesTitleName", afterSerName);
        } else if (op == "set-parent-reference") {
            ((XmlElement)after.SelectSingleNode("references/reference[@id='" + root.GetAttribute("referenceId") + "']"))
                .SetAttribute("parentReferenceId", root.GetAttribute("parentReferenceId"));
        } else if (op == ChangeType) {
            foreach (XmlElement change in root.SelectNodes("typeChange")) {
                var item = (XmlElement)after.SelectSingleNode("references/reference[@id='" + change.GetAttribute("referenceId") + "']");
                item.SetAttribute("referenceType", change.GetAttribute("targetType"));
                item.SetAttribute("parentReferenceId", change.GetAttribute("parentReferenceId"));
                foreach (string role in TypeRoles)
                    if (change.HasAttribute(role)) item.SetAttribute(role, change.GetAttribute(role));
            }
        } else {
            var targets = ParseCommentaryTargetsFromPlan(root);
            var parentSet = new HashSet<string>(targets.Select(t => t.ParentId), StringComparer.Ordinal);
            var attachToParent = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var t in targets)
                foreach (string cid in t.AttachChildIds) attachToParent[cid] = t.ParentId;
            string targetParentName = root.GetAttribute("targetParentType");
            string targetChildName = root.GetAttribute("targetChildType");
            foreach (XmlElement item in after.SelectNodes("references/reference")) {
                string rid = item.GetAttribute("id");
                if (parentSet.Contains(rid)) {
                    item.SetAttribute("referenceType", targetParentName);
                } else {
                    item.SetAttribute("referenceType", targetChildName);
                    string attachPar;
                    if (attachToParent.TryGetValue(rid, out attachPar)) item.SetAttribute("parentReferenceId", attachPar);
                }
            }
            RefreshChildCounts(after, op);
        }

        if (Same(before, after)) throw new InvalidOperationException("Keine Aenderung geplant.");
        root.SetAttribute("affectedReferences", ParticipatingReferenceCount(before).ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var item in new[] { new { Tag = "before", State = before }, new { Tag = "after", State = after } }) {
            var e = d.CreateElement(item.Tag);
            e.AppendChild(d.ImportNode(item.State, true));
            root.AppendChild(e);
        }
        return d;
    }

    sealed class Step {
        public string ReferenceId;
        public string Phase;
        public XmlElement BeforeReference, AfterReference;
        public Action Write, Restore;
        public XmlElement Receipt;
    }

    static void RefreshChildCounts(XmlElement state, string op) {
        if (op != "convert-commentary") return;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (XmlElement r in state.SelectNodes("references/reference")) {
            string pid = r.GetAttribute("parentReferenceId");
            if (!String.IsNullOrEmpty(pid)) {
                int c;
                counts.TryGetValue(pid, out c);
                counts[pid] = c + 1;
            }
        }
        foreach (XmlElement r in state.SelectNodes("references/reference")) {
            int c;
            counts.TryGetValue(r.GetAttribute("id"), out c);
            r.SetAttribute("childCount", c.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    static void ReplaceReferenceInState(XmlElement state, XmlElement replacement, string op) {
        string id = replacement.GetAttribute("id");
        var existing = (XmlElement)state.SelectSingleNode("references/reference[@id='" + id + "']");
        if (existing == null) throw new InvalidOperationException("Titel im erwarteten Relationszustand fehlt: " + id);
        var imported = state.OwnerDocument.ImportNode(replacement, true);
        existing.ParentNode.ReplaceChild(imported, existing);
        RefreshChildCounts(state, op);
    }

    static void ReplaceStepReferencesInState(XmlElement state, Step step, bool useAfter, string op) {
        ReplaceReferenceInState(state, useAfter ? step.AfterReference : step.BeforeReference, op);
    }

    static void RequirePlan(Project p, XmlElement plan, string operation, string path, string hash, int maxAffectedLimit) {
        Guid id;
        if (plan == null || plan.Name != "relationPlan" || plan.GetAttribute("schema") != "1" || plan.GetAttribute("moduleVersion") != ModuleVersion
            || plan.GetAttribute("projectKey") != p.Key || !SamePath(plan.GetAttribute("projectPath"), path) || plan.GetAttribute("operation") != operation
            || !Guid.TryParseExact(plan.GetAttribute("id"), "N", out id) || Hash(plan) != hash
            || plan.SelectNodes("before/state").Count != 1 || plan.SelectNodes("after/state").Count != 1)
            throw new InvalidOperationException("Relationsplan, Hash oder Projektbindung stimmt nicht.");
        int planMax = PlanMaxLimit(plan, maxAffectedLimit);
        var spec = Doc("<relations/>").DocumentElement;
        spec.SetAttribute("operation", operation);
        spec.SetAttribute("maximumAffectedReferences", planMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (string field in new[] { "sourceId", "targetId", "referenceId", "periodicalId", "parentReferenceId", "attachChildIds", "targetParentType", "targetChildType" })
            if (plan.HasAttribute(field)) spec.SetAttribute(field, plan.GetAttribute(field));
        if (operation == "set-reference-series") {
            if (plan.HasAttribute("createSeriesTitleName")) spec.SetAttribute("seriesTitleName", plan.GetAttribute("createSeriesTitleName"));
            else if (plan.HasAttribute("seriesTitleId")) spec.SetAttribute("seriesTitleId", plan.GetAttribute("seriesTitleId"));
        }
        if (operation == "convert-commentary" && plan["commentaries"] != null) {
            foreach (var target in ParseCommentaryTargetsFromPlan(plan)) {
                var ce = spec.OwnerDocument.CreateElement("commentary");
                ce.SetAttribute("parentReferenceId", target.ParentId);
                if (target.AttachChildIds.Length > 0) ce.SetAttribute("attachChildIds", String.Join(",", target.AttachChildIds));
                spec.AppendChild(ce);
            }
        }
        if (operation == ChangeType) {
            foreach (XmlElement change in plan.SelectNodes("typeChange")) {
                var item = (XmlElement)spec.OwnerDocument.ImportNode(change, true);
                item.RemoveAttribute("hiddenFields");
                spec.AppendChild(item);
            }
        }
        var derived = Prepare(p, spec, path, maxAffectedLimit).DocumentElement;
        if (plan.GetAttribute("affectedReferences") != derived.GetAttribute("affectedReferences")
            || !Same(derived["participants"], plan["participants"])
            || (operation == ChangeType && !derived.SelectNodes("typeChange").Cast<XmlElement>().Select(x => x.OuterXml).SequenceEqual(plan.SelectNodes("typeChange").Cast<XmlElement>().Select(x => x.OuterXml)))
            || ((plan["commentaries"] != null || derived["commentaries"] != null) && !Same(derived["commentaries"], plan["commentaries"]))
            || !Same((XmlElement)derived.SelectSingleNode("before/state"), (XmlElement)plan.SelectSingleNode("before/state"))
            || !Same((XmlElement)derived.SelectSingleNode("after/state"), (XmlElement)plan.SelectSingleNode("after/state")))
            throw new InvalidOperationException("ALTWERTKONFLIKT oder manipulierte Relationsplanung.");
    }

    static List<Step> Steps(Project p, XmlElement plan, XmlElement before, XmlElement after, long maxStepBytes, Action<int> injectFailure = null, Action guard = null) {
        string op = plan.GetAttribute("operation");
        if (!Same(before["periodicals"], after["periodicals"]) || !Same(before["parents"], after["parents"])
            || ((before["seriesTitles"] != null || after["seriesTitles"] != null) && !Same(before["seriesTitles"], after["seriesTitles"])))
            throw new InvalidOperationException("Relationsplan enthaelt nicht unterstuetzte Entitaetsaenderungen.");
        var steps = new List<Step>();
        var model = (XmlElement)before.CloneNode(true);
        long cumulativeBytes = 0;
        if (op == ChangeType) return TypeSteps(p, model, after, guard);
        if (op == "convert-commentary") {
            var targets = ParseCommentaryTargetsFromPlan(plan);
            var parentSet = new HashSet<string>(targets.Select(t => t.ParentId), StringComparer.Ordinal);
            var handledRefs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var target in targets) {
                string parentId = target.ParentId;
                handledRefs.Add(parentId);
                var oldParent = (XmlElement)model.SelectSingleNode("references/reference[@id='" + parentId + "']");
                var targetParent = (XmlElement)after.SelectSingleNode("references/reference[@id='" + parentId + "']");
                if (oldParent == null || targetParent == null) throw new InvalidOperationException("Elternwerk fehlt im Kommentar-Umstellungsplan.");
                var fromParentType = ResolveCommentaryType(oldParent.GetAttribute("referenceType"));
                var toParentType = ResolveCommentaryType(targetParent.GetAttribute("referenceType"));
                var childEntries = new List<Tuple<string, ReferenceType, ReferenceType, string, bool, bool>>();

                foreach (XmlElement targetRef in after.SelectNodes("references/reference")) {
                    string cid = targetRef.GetAttribute("id");
                    if (parentSet.Contains(cid)) continue;
                    var oldRef = (XmlElement)model.SelectSingleNode("references/reference[@id='" + cid + "']");
                    if (oldRef == null) throw new InvalidOperationException("Unvollstaendiger Kind-Titelstand im Kommentar-Umstellungsplan.");
                    string oldPar = oldRef.GetAttribute("parentReferenceId");
                    string newPar = targetRef.GetAttribute("parentReferenceId");
                    if (oldPar != parentId && newPar != parentId) continue;
                    if (oldPar != "" && oldPar != parentId)
                        throw new InvalidOperationException("Kind-Zuordnung im Kommentar-Umstellungsplan abweichend.");
                    if (newPar != "" && newPar != parentId)
                        throw new InvalidOperationException("Kind-Zuordnung im Kommentar-Umstellungsplan abweichend.");
                    if (!handledRefs.Add(cid))
                        throw new InvalidOperationException("Kind-Titel mehrfach im Kommentar-Umstellungsplan: " + cid);
                    childEntries.Add(Tuple.Create(
                        cid,
                        ResolveCommentaryType(oldRef.GetAttribute("referenceType")),
                        ResolveCommentaryType(targetRef.GetAttribute("referenceType")),
                        targetRef.GetAttribute("referenceType"),
                        oldPar == parentId,
                        newPar == parentId));
                }
                childEntries.Sort((a, b) => StringComparer.Ordinal.Compare(a.Item1, b.Item1));

                // Phase 1: Detach each currently-attached child individually (persisted step per child).
                foreach (var entry in childEntries) {
                    if (!entry.Item5) continue;
                    string cid = entry.Item1;
                    var oldRef = (XmlElement)model.SelectSingleNode("references/reference[@id='" + cid + "']");
                    var prevRef = (XmlElement)oldRef.CloneNode(true);
                    oldRef.SetAttribute("parentReferenceId", "");
                    RefreshChildCounts(model, op);
                    var nextRef = (XmlElement)oldRef.CloneNode(true);
                    cumulativeBytes += (long)prevRef.OuterXml.Length + (long)nextRef.OuterXml.Length + 384L;
                    if (cumulativeBytes > maxStepBytes)
                        throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
                    string capturedCid = cid;
                    string capturedPar = parentId;
                    steps.Add(new Step {
                        ReferenceId = capturedCid,
                        Phase = "detach-child",
                        BeforeReference = prevRef,
                        AfterReference = nextRef,
                        Write = delegate { ReferenceById(p, capturedCid).ParentReference = null; },
                        Restore = delegate { ReferenceById(p, capturedCid).ParentReference = ReferenceById(p, capturedPar); }
                    });
                }

                // Phase 2: Switch parent ReferenceType while detached (persisted step).
                {
                    var prevPar = (XmlElement)oldParent.CloneNode(true);
                    oldParent.SetAttribute("referenceType", targetParent.GetAttribute("referenceType"));
                    var nextPar = (XmlElement)oldParent.CloneNode(true);
                    cumulativeBytes += (long)prevPar.OuterXml.Length + (long)nextPar.OuterXml.Length + 384L;
                    if (cumulativeBytes > maxStepBytes)
                        throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
                    string capturedPar = parentId;
                    ReferenceType capturedFromPar = fromParentType, capturedToPar = toParentType;
                    steps.Add(new Step {
                        ReferenceId = capturedPar,
                        Phase = "set-parent-type",
                        BeforeReference = prevPar,
                        AfterReference = nextPar,
                        Write = delegate { ReferenceById(p, capturedPar).ReferenceType = capturedToPar; },
                        Restore = delegate { ReferenceById(p, capturedPar).ReferenceType = capturedFromPar; }
                    });
                }

                // Phase 3: Convert each child ReferenceType while detached (independent persisted step per child).
                foreach (var entry in childEntries) {
                    string cid = entry.Item1;
                    ReferenceType fromChildType = entry.Item2;
                    ReferenceType toChildType = entry.Item3;
                    string toChildName = entry.Item4;
                    var oldRef = (XmlElement)model.SelectSingleNode("references/reference[@id='" + cid + "']");
                    var prevRef = (XmlElement)oldRef.CloneNode(true);
                    oldRef.SetAttribute("referenceType", toChildName);
                    var nextRef = (XmlElement)oldRef.CloneNode(true);
                    cumulativeBytes += (long)prevRef.OuterXml.Length + (long)nextRef.OuterXml.Length + 384L;
                    if (cumulativeBytes > maxStepBytes)
                        throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
                    string capturedCid = cid;
                    ReferenceType capturedFromChild = fromChildType, capturedToChild = toChildType;
                    steps.Add(new Step {
                        ReferenceId = capturedCid,
                        Phase = "convert-child-type",
                        BeforeReference = prevRef,
                        AfterReference = nextRef,
                        Write = delegate { ReferenceById(p, capturedCid).ReferenceType = capturedToChild; },
                        Restore = delegate { ReferenceById(p, capturedCid).ReferenceType = capturedFromChild; }
                    });
                }

                // Phase 4: Reattach (or attach) each target child to the converted parent (independent persisted step per child).
                foreach (var entry in childEntries) {
                    if (!entry.Item6) continue;
                    string cid = entry.Item1;
                    var oldRef = (XmlElement)model.SelectSingleNode("references/reference[@id='" + cid + "']");
                    var prevRef = (XmlElement)oldRef.CloneNode(true);
                    oldRef.SetAttribute("parentReferenceId", parentId);
                    RefreshChildCounts(model, op);
                    var nextRef = (XmlElement)oldRef.CloneNode(true);
                    cumulativeBytes += (long)prevRef.OuterXml.Length + (long)nextRef.OuterXml.Length + 384L;
                    if (cumulativeBytes > maxStepBytes)
                        throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
                    string capturedCid = cid;
                    string capturedPar = parentId;
                    steps.Add(new Step {
                        ReferenceId = capturedCid,
                        Phase = "reattach-child",
                        BeforeReference = prevRef,
                        AfterReference = nextRef,
                        Write = delegate { ReferenceById(p, capturedCid).ParentReference = ReferenceById(p, capturedPar); },
                        Restore = delegate { ReferenceById(p, capturedCid).ParentReference = null; }
                    });
                }
            }

            if (!Same(model, after))
                throw new InvalidOperationException("Kommentar-Umstellungsplan enthaelt nicht unterstuetzte Aenderungen.");
            return steps;
        }
        foreach (XmlElement targetRef in after.SelectNodes("references/reference")) {
            string id = targetRef.GetAttribute("id");
            var oldRef = (XmlElement)model.SelectSingleNode("references/reference[@id='" + id + "']");
            if (oldRef == null) throw new InvalidOperationException("Unvollstaendiger Titelstand im Relationsplan.");
            var r = ReferenceById(p, id);

            string fromPer = oldRef.GetAttribute("periodicalId"), toPer = targetRef.GetAttribute("periodicalId");
            if (fromPer != toPer) {
                if (op != "merge-periodicals" && op != "set-reference-periodical")
                    throw new InvalidOperationException("Unzulaessige Zeitschriftenaenderung fuer Operation " + op + ".");
                var prevRef = (XmlElement)oldRef.CloneNode(true);
                oldRef.SetAttribute("periodicalId", toPer);
                var nextRef = (XmlElement)oldRef.CloneNode(true);
                cumulativeBytes += (long)prevRef.OuterXml.Length + (long)nextRef.OuterXml.Length + 384L;
                if (cumulativeBytes > maxStepBytes)
                    throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
                string capturedFrom = fromPer, capturedTo = toPer;
                Reference capturedRef = r;
                steps.Add(new Step {
                    ReferenceId = id,
                    BeforeReference = prevRef,
                    AfterReference = nextRef,
                    Write = delegate { capturedRef.Periodical = capturedTo == "" ? null : PeriodicalById(p, capturedTo); },
                    Restore = delegate { capturedRef.Periodical = capturedFrom == "" ? null : PeriodicalById(p, capturedFrom); }
                });
            }

            if (op == "set-reference-series") {
                string fromSerId = oldRef.GetAttribute("seriesTitleId"), toSerId = targetRef.GetAttribute("seriesTitleId");
                string fromSerName = oldRef.GetAttribute("seriesTitleName"), toSerName = targetRef.GetAttribute("seriesTitleName");
                if (fromSerId != toSerId || fromSerName != toSerName) {
                    var prevRef = (XmlElement)oldRef.CloneNode(true);
                    oldRef.SetAttribute("seriesTitleId", toSerId);
                    oldRef.SetAttribute("seriesTitleName", toSerName);
                    var nextRef = (XmlElement)oldRef.CloneNode(true);
                    cumulativeBytes += (long)prevRef.OuterXml.Length + (long)nextRef.OuterXml.Length + 384L;
                    if (cumulativeBytes > maxStepBytes)
                        throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
                    string capturedFromId = fromSerId, capturedFromName = fromSerName, capturedToId = toSerId, capturedToName = toSerName;
                    Reference capturedRef = r;
                    SeriesTitle createdSeries = null;
                    steps.Add(new Step {
                        ReferenceId = id,
                        BeforeReference = prevRef,
                        AfterReference = nextRef,
                        Write = delegate {
                            if (capturedToId != "") {
                                capturedRef.SeriesTitle = SeriesTitleById(p, capturedToId);
                            } else if (capturedToName != "") {
                                var existing = p.SeriesTitles.Where(x => NormSeriesName(x.Name) == NormSeriesName(capturedToName)).ToArray();
                                if (existing.Length > 1) throw new InvalidOperationException("Schriftenreihe mehrfach vorhanden: " + capturedToName);
                                if (existing.Length == 1) {
                                    capturedRef.SeriesTitle = existing[0];
                                } else {
                                    createdSeries = p.SeriesTitles.Add(capturedToName);
                                    capturedRef.SeriesTitle = createdSeries;
                                }
                            } else {
                                capturedRef.SeriesTitle = null;
                            }
                        },
                        Restore = delegate {
                            if (capturedFromId != "") {
                                capturedRef.SeriesTitle = SeriesTitleById(p, capturedFromId);
                            } else if (capturedFromName != "") {
                                var prevMatches = p.SeriesTitles.Where(x => NormSeriesName(x.Name) == NormSeriesName(capturedFromName)).ToArray();
                                if (prevMatches.Length != 1) throw new InvalidOperationException("Vorherige Schriftenreihe fuer Ruecknahme nicht eindeutig: " + capturedFromName);
                                capturedRef.SeriesTitle = prevMatches[0];
                            } else {
                                capturedRef.SeriesTitle = null;
                            }
                            if (createdSeries != null && !p.References.Any(x => x.SeriesTitle == createdSeries)) {
                                try { p.SeriesTitles.Remove(createdSeries); } catch { }
                            }
                        }
                    });
                }
            }

            string fromParent = oldRef.GetAttribute("parentReferenceId"), toParent = targetRef.GetAttribute("parentReferenceId");
            if (fromParent != toParent) {
                if (op != "set-parent-reference")
                    throw new InvalidOperationException("Unzulaessige Elternwerkaenderung fuer Operation " + op + ".");
                var prevRef = (XmlElement)oldRef.CloneNode(true);
                oldRef.SetAttribute("parentReferenceId", toParent);
                var nextRef = (XmlElement)oldRef.CloneNode(true);
                cumulativeBytes += (long)prevRef.OuterXml.Length + (long)nextRef.OuterXml.Length + 384L;
                if (cumulativeBytes > maxStepBytes)
                    throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
                string capturedFrom = fromParent, capturedTo = toParent;
                Reference capturedRef = r;
                steps.Add(new Step {
                    ReferenceId = id,
                    BeforeReference = prevRef,
                    AfterReference = nextRef,
                    Write = delegate {
                        var nextParent = capturedTo == "" ? null : ReferenceById(p, capturedTo);
                        ValidateParentAssignment(p, capturedRef, nextParent);
                        capturedRef.ParentReference = nextParent;
                    },
                    Restore = delegate {
                        var prevParent = capturedFrom == "" ? null : ReferenceById(p, capturedFrom);
                        ValidateParentAssignment(p, capturedRef, prevParent);
                        capturedRef.ParentReference = prevParent;
                    }
                });
            }
        }
        if (!Same(model, after) || steps.Count == 0)
            throw new InvalidOperationException("Relationsplan enthaelt nicht unterstuetzte oder leere Aenderungen.");
        return steps;
    }

    public static void Execute(Project p, XmlElement command, XmlElement result, bool writes, string journalPath, Action guard, Action<int> injectFailure = null, int maxAffectedLimit = 20) {
        if (command == null) throw new ArgumentNullException("command");
        Execute(p, command, result, writes, journalPath, command.GetAttribute("projectPath"), guard, injectFailure, maxAffectedLimit);
    }

    public static void Execute(Project p, XmlElement command, XmlElement result, bool writes, string journalPath, string projectPath, Action guard, Action<int> injectFailure = null, int maxAffectedLimit = 20) {
        if (p == null) throw new ArgumentNullException("p");
        if (command == null) throw new ArgumentNullException("command");
        if (result == null) throw new ArgumentNullException("result");
        if (!writes || guard == null) throw new InvalidOperationException("Schreibfreigabe/Pflicht-Guard fehlt.");
        if (String.IsNullOrWhiteSpace(projectPath)) throw new InvalidOperationException("Projektpfad fehlt.");
        if (command.HasAttribute("projectPath") && !SamePath(command.GetAttribute("projectPath"), projectPath))
            throw new InvalidOperationException("Projektpfad im Auftrag weicht ab.");
        guard();
        CitaviMacro.EnsureNewJournal(journalPath);
        if (command.SelectNodes("relationPlan").Count != 1) throw new InvalidOperationException("Genau ein Relationsplan erforderlich.");
        var plan = command["relationPlan"];
        if (IsCatalogue(command.GetAttribute("operation"))) {
            ApplyCatalogue(p,command,result,plan,journalPath,projectPath,guard,injectFailure,maxAffectedLimit);return;
        }
        RequirePlan(p, plan, command.GetAttribute("operation"), projectPath, command.GetAttribute("planSha256"), maxAffectedLimit);
        Apply(p, command, result, plan, (XmlElement)plan.SelectSingleNode("before/state"), (XmlElement)plan.SelectSingleNode("after/state"), journalPath, projectPath, guard, injectFailure, maxAffectedLimit);
    }

    static void Apply(Project p, XmlElement command, XmlElement result, XmlElement plan, XmlElement before, XmlElement after, string journalPath, string projectPath, Action guard, Action<int> injectFailure, int maxAffectedLimit, bool isUndo = false, Action<XmlDocument> finish = null) {
        string op = plan.GetAttribute("operation");
        long baseSize = (long)plan.OuterXml.Length + (long)before.OuterXml.Length * 2L + (long)after.OuterXml.Length + 4096L;
        if (baseSize > MaxJournalChars)
            throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
        var steps = Steps(p, plan, before, after, MaxJournalChars - baseSize, injectFailure, guard);
        var beforeContentHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var excludeDerivedAutoKeysByRef = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (op == "convert-commentary") {
            foreach (XmlElement rNode in before.SelectNodes("references/reference")) {
                string rid = rNode.GetAttribute("id");
                var afterNode = (XmlElement)after.SelectSingleNode("references/reference[@id='" + rid + "']");
                bool parentChanged = afterNode != null && rNode.GetAttribute("parentReferenceId") != afterNode.GetAttribute("parentReferenceId");
                excludeDerivedAutoKeysByRef[rid] = parentChanged;
                beforeContentHashes[rid] = ReferenceContentSha256(ReferenceById(p, rid), parentChanged);
            }
        }
        var d = Doc("<relationJournal><steps/></relationJournal>");
        var root = d.DocumentElement;
        foreach (var pair in new[] {
            new[] { "schema", "1" },
            new[] { "state", "prepared" },
            new[] { "projectKey", p.Key },
            new[] { "projectPath", projectPath },
            new[] { "requestId", command.GetAttribute("requestId") },
            new[] { "operation", command.GetAttribute("operation") },
            new[] { "planSha256", Hash(plan) }
        }) root.SetAttribute(pair[0], pair[1]);
        if (command.HasAttribute("writePlanSha256")) root.SetAttribute("writePlanSha256", command.GetAttribute("writePlanSha256"));
        root.AppendChild(d.ImportNode(plan, true));
        var from = d.CreateElement("before");
        from.AppendChild(d.ImportNode(before, true));
        if (beforeContentHashes.Count > 0) {
            foreach (XmlElement rNode in from.SelectNodes("state/references/reference")) {
                string h;
                if (beforeContentHashes.TryGetValue(rNode.GetAttribute("id"), out h)) rNode.SetAttribute("contentSha256", h);
            }
        }
        root.AppendChild(from);
        var to = d.CreateElement("after");
        to.AppendChild(d.ImportNode(after, true));
        if (beforeContentHashes.Count > 0) {
            foreach (XmlElement rNode in to.SelectNodes("state/references/reference")) {
                string h;
                if (beforeContentHashes.TryGetValue(rNode.GetAttribute("id"), out h)) rNode.SetAttribute("contentSha256", h);
            }
        }
        root.AppendChild(to);
        long stepEstimate = 0;
        foreach (var step in steps) stepEstimate += (long)step.BeforeReference.OuterXml.Length + (long)step.AfterReference.OuterXml.Length + 384L;
        if ((long)root.OuterXml.Length + stepEstimate + (long)before.OuterXml.Length + 2048L > MaxJournalChars)
            throw new InvalidOperationException("Relationsjournal zu gross; kleineren Umfang planen. Keine Mutation erfolgt.");
        CitaviMacro.AtomicSave(d, journalPath);
        result.SetAttribute("journal", journalPath);
        var touched = new List<Step>();
        var expectedState = (XmlElement)before.CloneNode(true);
        int index = 0;
        try {
            foreach (var step in steps) {
                guard();
                if (!Same(Capture(p, plan, maxAffectedLimit, isUndo), expectedState))
                    throw new InvalidOperationException("Relationsbezug hat sich waehrend des Auftrags geaendert.");
                if (injectFailure != null) injectFailure(index);
                var e = d.CreateElement("step");
                e.SetAttribute("index", (index++).ToString(System.Globalization.CultureInfo.InvariantCulture));
                e.SetAttribute("referenceId", step.ReferenceId);
                if (!String.IsNullOrEmpty(step.Phase)) e.SetAttribute("phase", step.Phase);
                e.SetAttribute("state", "attempted");
                e.SetAttribute("beforeSha256", Hash(step.BeforeReference));
                e.SetAttribute("afterSha256", Hash(step.AfterReference));
                var beforeRefNode = d.CreateElement("beforeReference");
                beforeRefNode.AppendChild(d.ImportNode(step.BeforeReference, true));
                e.AppendChild(beforeRefNode);
                var afterRefNode = d.CreateElement("afterReference");
                afterRefNode.AppendChild(d.ImportNode(step.AfterReference, true));
                e.AppendChild(afterRefNode);
                root["steps"].AppendChild(e);
                step.Receipt = e;
                touched.Add(step);
                CitaviMacro.AtomicSave(d, journalPath);
                step.Write();
                ReplaceStepReferencesInState(expectedState, step, true, op);
                if (!Same(Capture(p, plan, maxAffectedLimit, isUndo), expectedState))
                    throw new InvalidOperationException("Relations-Sollwertabweichung; SDK-Aenderung nicht exakt bestaetigt.");
                e.SetAttribute("state", "verified");
                CitaviMacro.AtomicSave(d, journalPath);
            }
            if (!Same(Capture(p, plan, maxAffectedLimit, isUndo), after))
                throw new InvalidOperationException("Relations-Endzustand abweichend.");
            if (beforeContentHashes.Count > 0) {
                foreach (var kv in beforeContentHashes) {
                    bool exAuto; excludeDerivedAutoKeysByRef.TryGetValue(kv.Key, out exAuto);
                    if (ReferenceContentSha256(ReferenceById(p, kv.Key), exAuto) != kv.Value)
                        throw new InvalidOperationException("Fachlicher Feldverlust waehrend Kommentar-Umstellung erkannt fuer Titel " + kv.Key);
                }
            }
            if (op == "set-reference-series" && !isUndo && plan.HasAttribute("createSeriesTitleName")) {
                var targetRefObj = ReferenceById(p, plan.GetAttribute("referenceId"));
                if (targetRefObj.SeriesTitle != null) {
                    string cSid = targetRefObj.SeriesTitle.Id.ToString();
                    root.SetAttribute("createdSeriesTitleId", cSid);
                    result.SetAttribute("createdSeriesTitleId", cSid);
                }
            }
            if (finish != null) finish(d);
            root.SetAttribute("state", "applied");
            CitaviMacro.AtomicSave(d, journalPath);
        } catch {
            bool restored = true;
            var rollbackState = (XmlElement)before.CloneNode(true);
            foreach (var t in touched) ReplaceStepReferencesInState(rollbackState, t, true, op);
            foreach (var step in touched.AsEnumerable().Reverse()) {
                bool movedBack = false;
                try {
                    var actual = Capture(p, plan, maxAffectedLimit, isUndo);
                    bool matchesAfter = Same(actual, rollbackState);
                    ReplaceStepReferencesInState(rollbackState, step, false, op);
                    movedBack = true;
                    if (Same(actual, rollbackState)) {
                        step.Receipt.SetAttribute("rollback", "not-mutated");
                        continue;
                    }
                    if (!matchesAfter)
                        throw new InvalidOperationException("Unklare oder fremde Teilmutation; nicht ueberschreiben.");
                    guard();
                    step.Restore();
                    if (!Same(Capture(p, plan, maxAffectedLimit, isUndo), rollbackState))
                        throw new InvalidOperationException("Ruecklesen nach Ruecknahme abweichend.");
                    step.Receipt.SetAttribute("rollback", "verified");
                } catch {
                    if (!movedBack) ReplaceStepReferencesInState(rollbackState, step, false, op);
                    restored = false;
                    step.Receipt.SetAttribute("rollback", "failed");
                }
            }
            try {
                var actual = Capture(p, plan, maxAffectedLimit, isUndo);
                if (!Same(actual, before)) restored = false;
                if (beforeContentHashes.Count > 0) {
                    foreach (var kv in beforeContentHashes) {
                        bool exAuto; excludeDerivedAutoKeysByRef.TryGetValue(kv.Key, out exAuto);
                        string actualHash = ReferenceContentSha256(ReferenceById(p, kv.Key), exAuto);
                        var aNode = (XmlElement)actual.SelectSingleNode("references/reference[@id='" + kv.Key + "']");
                        if (aNode != null) aNode.SetAttribute("contentSha256", actualHash);
                        if (actualHash != kv.Value) restored = false;
                    }
                }
                var actualNode = d.CreateElement("actualAfterFailure");
                actualNode.AppendChild(d.ImportNode(actual, true));
                root.AppendChild(actualNode);
            } catch {
                restored = false;
                root.SetAttribute("actualStateReadable", "false");
            }
            root.SetAttribute("state", restored ? "rolled-back" : "rollback-failed");
            CitaviMacro.AtomicSave(d, journalPath);
            result.SetAttribute("relationOutcome", root.GetAttribute("state"));
            if (op == ChangeType && restored) result.SetAttribute("rollbackJournalSha256", Hash(root));
            throw;
        }
        result.SetAttribute("relationOutcome", "applied");
        result.SetAttribute("journal", journalPath);
        result.SetAttribute("affectedReferences", ParticipatingReferenceCount(after).ToString(System.Globalization.CultureInfo.InvariantCulture));
        result.SetAttribute("periodicalsDeleted", "0");
    }

    static string ResolveOldJournalPath(string sessionOrFile, XmlElement command) {
        if (String.IsNullOrWhiteSpace(sessionOrFile)) throw new InvalidOperationException("Ursprungsjournal oder Sitzungsordner fehlt.");
        if (sessionOrFile.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) return sessionOrFile;
        string undoId = command.GetAttribute("undoRequestId");
        Guid parsedUndo;
        if (!Guid.TryParseExact(undoId, "N", out parsedUndo)) throw new InvalidOperationException("Ungueltige Relationsjournal-ID.");
        string trimmed = sessionOrFile.TrimEnd('\\', '/');
        string originalToken = command.GetAttribute("originalSessionToken");
        if (originalToken == "") return Path.Combine(trimmed, undoId + ".relations.xml");
        Guid parsedToken;
        if (!Guid.TryParseExact(originalToken, "N", out parsedToken)) throw new InvalidOperationException("Originalsitzung ungueltig.");
        if (String.Equals(Path.GetFileName(trimmed), originalToken, StringComparison.OrdinalIgnoreCase))
            return Path.Combine(trimmed, undoId + ".relations.xml");
        string parentDir = Path.GetDirectoryName(Path.GetFullPath(trimmed));
        if (String.IsNullOrEmpty(parentDir)) throw new InvalidOperationException("Laufzeitordner fuer Originalsitzung ungueltig.");
        return Path.Combine(parentDir, originalToken, undoId + ".relations.xml");
    }

    public static void Undo(Project p, XmlElement command, XmlElement result, bool writes, string oldJournal, string newJournal, Action guard, Action<int> injectFailure = null, int maxAffectedReferences = 20) {
        if (command == null) throw new ArgumentNullException("command");
        UndoAtPath(p, command, result, writes, oldJournal, newJournal, command.GetAttribute("projectPath"), guard, injectFailure, maxAffectedReferences);
    }

    public static void Undo(Project p, XmlElement command, XmlElement result, bool writes, string session, string newJournal, string projectPath, Action guard, Action<int> injectFailure = null, int maxAffectedReferences = 20) {
        if (command == null) throw new ArgumentNullException("command");
        string oldJournal = ResolveOldJournalPath(session, command);
        UndoAtPath(p, command, result, writes, oldJournal, newJournal, projectPath, guard, injectFailure, maxAffectedReferences);
    }

    public static void UndoAtPath(Project p, XmlElement command, XmlElement result, bool writes, string oldJournal, string newJournal, string projectPath, Action guard, Action<int> injectFailure = null, int maxAffectedReferences = 20) {
        if (p == null) throw new ArgumentNullException("p");
        if (command == null) throw new ArgumentNullException("command");
        if (result == null) throw new ArgumentNullException("result");
        if (!writes || guard == null) throw new InvalidOperationException("Schreibfreigabe/Pflicht-Guard fehlt.");
        if (String.IsNullOrWhiteSpace(projectPath)) throw new InvalidOperationException("Projektpfad fehlt.");
        if (command.HasAttribute("projectPath") && !SamePath(command.GetAttribute("projectPath"), projectPath))
            throw new InvalidOperationException("Projektpfad im Auftrag weicht ab.");
        guard();
        CitaviMacro.EnsureNewJournal(newJournal);
        if (command.GetAttribute("operation") != "undo-relations")
            throw new InvalidOperationException("Expliziter Relations-Undo erforderlich.");
        string undoId = command.GetAttribute("undoRequestId");
        Guid parsedUndo;
        if (!Guid.TryParseExact(undoId, "N", out parsedUndo))
            throw new InvalidOperationException("Ungueltige Relationsjournal-ID.");

        var old = CitaviMacro.LoadXml(oldJournal).DocumentElement;
        if (old.Name != "relationJournal" || old.GetAttribute("state") != "applied" || old.GetAttribute("schema") != "1"
            || old.GetAttribute("projectKey") != p.Key || !SamePath(old.GetAttribute("projectPath"), projectPath)
            || old.GetAttribute("requestId") != undoId || old.SelectNodes("relationPlan").Count != 1)
            throw new InvalidOperationException("Relationsjournal passt nicht zum Projekt oder ist nicht angewendet.");

        var plan = old["relationPlan"];
        if (plan.Name != "relationPlan" || plan.GetAttribute("schema") != "1" || !CompatibleModuleVersions.Contains(plan.GetAttribute("moduleVersion"))
            || plan.GetAttribute("projectKey") != p.Key || !SamePath(plan.GetAttribute("projectPath"), projectPath)
            || Hash(plan) != old.GetAttribute("planSha256"))
            throw new InvalidOperationException("Relationsjournal/Planhash abweichend.");

        string op = plan.GetAttribute("operation");
        if(IsCatalogue(op)){
            ApplyCatalogue(p,command,result,plan,newJournal,projectPath,guard,injectFailure,maxAffectedReferences,old);return;
        }
        if (!Operations.Contains(op))
            throw new InvalidOperationException("Relationsoperation nicht freigegeben.");

        var after = (XmlElement)old.SelectSingleNode("after/state");
        var before = (XmlElement)old.SelectSingleNode("before/state");
        var planBefore = (XmlElement)plan.SelectSingleNode("before/state");
        var planAfter = (XmlElement)plan.SelectSingleNode("after/state");
        Action<XmlElement> stripContentHash = delegate(XmlElement st) {
            if (st == null) return;
            foreach (XmlElement rn in st.SelectNodes("references/reference")) rn.RemoveAttribute("contentSha256");
        };
        var beforeNorm = before == null ? null : (XmlElement)before.CloneNode(true);
        var afterNorm = after == null ? null : (XmlElement)after.CloneNode(true);
        stripContentHash(beforeNorm);
        stripContentHash(afterNorm);
        if (old.GetAttribute("operation") != op || after == null || before == null || planBefore == null || planAfter == null
            || !Same(beforeNorm, planBefore) || !Same(afterNorm, planAfter)
            || old.SelectNodes("steps/step").Count == 0 || old.SelectNodes("steps/step[@state!='verified']").Count > 0)
            throw new InvalidOperationException("Unvollstaendiges oder veraendertes Ursprungsjournal; Undo von Undo nicht freigegeben.");
        before = beforeNorm;
        after = afterNorm;

        if (!Same(before["periodicals"], after["periodicals"]) || !Same(before["parents"], after["parents"]))
            throw new InvalidOperationException("Unzulaessige Entitaetsaenderung im Relations-Undo-Journal.");

        // Validate operation-specific invariants and target existence/cycles before restoring.
        if (op == "merge-periodicals") {
            var source = PeriodicalById(p, plan.GetAttribute("sourceId"));
            var target = PeriodicalById(p, plan.GetAttribute("targetId"));
            if (source.Id == target.Id) throw new InvalidOperationException("Verschiedene Zeitschriften im Undo-Journal erforderlich.");
            foreach (XmlElement refAfter in after.SelectNodes("references/reference")) {
                var refBefore = (XmlElement)before.SelectSingleNode("references/reference[@id='" + refAfter.GetAttribute("id") + "']");
                if (refBefore == null || refBefore.GetAttribute("periodicalId") != source.Id.ToString() || refAfter.GetAttribute("periodicalId") != target.Id.ToString()
                    || refBefore.GetAttribute("parentReferenceId") != refAfter.GetAttribute("parentReferenceId"))
                    throw new InvalidOperationException("Unzulaessige Aenderung im Zeitschriften-Merge-Undo-Journal.");
            }
        } else if (op == "set-reference-periodical") {
            string refId = plan.GetAttribute("referenceId");
            if (before["references"].ChildNodes.Count != 1 || after["references"].ChildNodes.Count != 1)
                throw new InvalidOperationException("Unzulaessige Titelanzahl im Zeitschriften-Undo-Journal.");
            var refBefore = (XmlElement)before.SelectSingleNode("references/reference[@id='" + refId + "']");
            var refAfter = (XmlElement)after.SelectSingleNode("references/reference[@id='" + refId + "']");
            if (refBefore == null || refAfter == null || refAfter.GetAttribute("periodicalId") != plan.GetAttribute("periodicalId")
                || refBefore.GetAttribute("parentReferenceId") != refAfter.GetAttribute("parentReferenceId"))
                throw new InvalidOperationException("Unzulaessige Aenderung im Zeitschriften-Undo-Journal.");
            string restorePerId = refBefore.GetAttribute("periodicalId");
            if (restorePerId != "") PeriodicalById(p, restorePerId);
        } else if (op == "set-reference-series") {
            string refId = plan.GetAttribute("referenceId");
            if (before["references"].ChildNodes.Count != 1 || after["references"].ChildNodes.Count != 1)
                throw new InvalidOperationException("Unzulaessige Titelanzahl im Schriftenreihen-Undo-Journal.");
            var refBefore = (XmlElement)before.SelectSingleNode("references/reference[@id='" + refId + "']");
            var refAfter = (XmlElement)after.SelectSingleNode("references/reference[@id='" + refId + "']");
            if (refBefore == null || refAfter == null || refAfter.GetAttribute("seriesTitleId") != plan.GetAttribute("seriesTitleId")
                || refBefore.GetAttribute("periodicalId") != refAfter.GetAttribute("periodicalId")
                || refBefore.GetAttribute("parentReferenceId") != refAfter.GetAttribute("parentReferenceId"))
                throw new InvalidOperationException("Unzulaessige Aenderung im Schriftenreihen-Undo-Journal.");
            string restoreSerId = refBefore.GetAttribute("seriesTitleId");
            if (restoreSerId != "") SeriesTitleById(p, restoreSerId);
        } else if (op == "set-parent-reference") {
            string refId = plan.GetAttribute("referenceId");
            if (before["references"].ChildNodes.Count != 1 || after["references"].ChildNodes.Count != 1)
                throw new InvalidOperationException("Unzulaessige Titelanzahl im Elternwerk-Undo-Journal.");
            var refBefore = (XmlElement)before.SelectSingleNode("references/reference[@id='" + refId + "']");
            var refAfter = (XmlElement)after.SelectSingleNode("references/reference[@id='" + refId + "']");
            if (refBefore == null || refAfter == null || refAfter.GetAttribute("parentReferenceId") != plan.GetAttribute("parentReferenceId")
                || refBefore.GetAttribute("periodicalId") != refAfter.GetAttribute("periodicalId"))
                throw new InvalidOperationException("Unzulaessige Aenderung im Elternwerk-Undo-Journal.");
            string restoreParentId = refBefore.GetAttribute("parentReferenceId");
            var childRef = ReferenceById(p, refId);
            var restoreParent = restoreParentId == "" ? null : ReferenceById(p, restoreParentId);
            ValidateParentAssignment(p, childRef, restoreParent);
        } else if (op == ChangeType) {
            foreach (XmlElement prev in before.SelectNodes("references/reference")) {
                string id = prev.GetAttribute("id");
                var next = (XmlElement)after.SelectSingleNode("references/reference[@id='" + id + "']");
                if (next == null || !AllowedPairs.Contains(prev.GetAttribute("referenceType") + ">" + next.GetAttribute("referenceType")))
                    throw new InvalidOperationException("Typpaar nicht freigegeben.");
                ValidateTypeLinks(p, ReferenceById(p, id), SdkType(prev.GetAttribute("referenceType")), prev.GetAttribute("parentReferenceId"), false);
                foreach (string role in TypeRoles) TypePersons(p, prev.GetAttribute(role));
            }
        } else if (op == "convert-commentary") {
            string modVer = plan.GetAttribute("moduleVersion");
            if (modVer == "10.0-rc21" || modVer == "10.0-rc22")
                throw new InvalidOperationException("Legacy-Kommentarjournal (" + modVer + ") ist fuer automatisches Undo gesperrt; Rueckweg nur ueber verifiziertes Vorher-Archiv oder manuelle Pruefung.");
            var targets = ParseCommentaryTargetsFromPlan(plan);
            var parentSet = new HashSet<string>(targets.Select(t => t.ParentId), StringComparer.Ordinal);
            var attachToParent = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var t in targets) {
                var parBefore = (XmlElement)before.SelectSingleNode("references/reference[@id='" + t.ParentId + "']");
                var parAfter = (XmlElement)after.SelectSingleNode("references/reference[@id='" + t.ParentId + "']");
                if (parBefore == null || parAfter == null || parAfter.GetAttribute("referenceType") != "LegalCommentary"
                    || !IsAllowedCommentarySourceParentType(ResolveCommentaryType(parBefore.GetAttribute("referenceType"))))
                    throw new InvalidOperationException("Unzulaessige Elternwerk-Typaenderung im Kommentar-Undo-Journal.");
                ReferenceById(p, t.ParentId);
                foreach (string cid in t.AttachChildIds) attachToParent[cid] = t.ParentId;
            }
            foreach (XmlElement refAfter in after.SelectNodes("references/reference")) {
                string cid = refAfter.GetAttribute("id");
                if (parentSet.Contains(cid)) continue;
                var refBefore = (XmlElement)before.SelectSingleNode("references/reference[@id='" + cid + "']");
                string beforePar = refBefore == null ? "" : refBefore.GetAttribute("parentReferenceId");
                string afterPar = refAfter.GetAttribute("parentReferenceId");
                string expectedAttachPar;
                bool isAttach = attachToParent.TryGetValue(cid, out expectedAttachPar);
                bool parentLinkValid = isAttach
                    ? (beforePar == "" && afterPar == expectedAttachPar)
                    : (beforePar != "" && parentSet.Contains(beforePar) && afterPar == beforePar);
                if (refBefore == null || refBefore.GetAttribute("referenceType") != "Contribution"
                    || refAfter.GetAttribute("referenceType") != "ContributionInLegalCommentary"
                    || !parentLinkValid)
                    throw new InvalidOperationException("Unzulaessige Kind-Typaenderung im Kommentar-Undo-Journal.");
                ReferenceById(p, cid);
            }
        }

        if (maxAffectedReferences < 1 || maxAffectedReferences > 100)
            throw new InvalidOperationException("Konfigurierte Obergrenze betroffener Titel ungueltig (1 bis 100).");
        int undoAffectedCount = ParticipatingReferenceCount(before);
        if (undoAffectedCount < 1 || undoAffectedCount > maxAffectedReferences)
            throw new InvalidOperationException("Relations-Ruecknahme ueberschreitet die konfigurierte Obergrenze betroffener Titel (1 bis " + maxAffectedReferences + ").");

        var expectedSteps = Steps(p, plan, before, after, MaxJournalChars);
        var loggedSteps = old.SelectNodes("steps/step").Cast<XmlElement>().ToArray();
        if (loggedSteps.Length != expectedSteps.Count)
            throw new InvalidOperationException("Schrittanzahl im Relations-Ursprungsjournal stimmt nicht mit den erwarteten Mutationen ueberein.");
        for (int si = 0; si < expectedSteps.Count; si++) {
            var ls = loggedSteps[si];
            var es = expectedSteps[si];
            string expectedIndex = si.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (ls.GetAttribute("index") != expectedIndex || ls.GetAttribute("state") != "verified"
                || ls.GetAttribute("referenceId") != es.ReferenceId
                || (!String.IsNullOrEmpty(es.Phase) && ls.GetAttribute("phase") != es.Phase)
                || ls.GetAttribute("beforeSha256") != Hash(es.BeforeReference)
                || ls.GetAttribute("afterSha256") != Hash(es.AfterReference)
                || !Same((XmlElement)ls.SelectSingleNode("beforeReference/reference"), es.BeforeReference)
                || !Same((XmlElement)ls.SelectSingleNode("afterReference/reference"), es.AfterReference))
                throw new InvalidOperationException("Schrittbeleg im Relations-Ursprungsjournal unvollstaendig oder manipuliert (Schritt " + expectedIndex + ").");
        }

        var current = Capture(p, plan, maxAffectedReferences, true);
        if (!Same(current, after))
            throw new InvalidOperationException("ALTWERTKONFLIKT vor Relations-Undo.");
        if (op == "convert-commentary") {
            foreach (XmlElement origAfterRef in old.SelectNodes("after/state/references/reference")) {
                string rid = origAfterRef.GetAttribute("id");
                var origBeforeRef = (XmlElement)before.SelectSingleNode("references/reference[@id='" + rid + "']");
                bool parentChanged = origBeforeRef != null && origBeforeRef.GetAttribute("parentReferenceId") != origAfterRef.GetAttribute("parentReferenceId");
                string expectedHash = origAfterRef.GetAttribute("contentSha256");
                if (String.IsNullOrEmpty(expectedHash) || ReferenceContentSha256(ReferenceById(p, rid), parentChanged) != expectedHash)
                    throw new InvalidOperationException("ALTWERTKONFLIKT: Fachfelder haben sich seit der Kommentar-Umstellung veraendert.");
            }
        }

        Action<XmlDocument> finish = null;
        if (op == "set-reference-series") finish = delegate(XmlDocument journal) { RemoveCreatedSeries(p, old, plan, result, journal, newJournal, guard); };
        Apply(p, command, result, plan, after, before, newJournal, projectPath, guard, injectFailure, maxAffectedReferences, true, finish);
    }

    // The reversed step may have created the series. It goes too, unless somebody used or edited it since. Then the reply names it.
    // Runs before the journal says applied, so a failure still takes the title back to its series.
    static void RemoveCreatedSeries(Project p, XmlElement old, XmlElement plan, XmlElement result, XmlDocument journal, string journalPath, Action guard) {
        string id = plan.HasAttribute("createSeriesTitleName") ? old.GetAttribute("createdSeriesTitleId") : "";
        var series = id == "" ? null : p.SeriesTitles.FirstOrDefault(x => x.Id.ToString() == id);
        if (series == null) return;
        bool unused = !series.References.Any() && !series.Editors.Any() && !series.EntityLinks.Any() && !p.References.Any(x => x.SeriesTitle == series);
        bool unedited = !series.Protected && NormSeriesName(series.Name) == NormSeriesName(plan.GetAttribute("createSeriesTitleName"))
            && new[] { series.Notes, series.StandardAbbreviation, series.UserAbbreviation1, series.UserAbbreviation2 }.All(String.IsNullOrEmpty);
        if (!unused || !unedited) { result.SetAttribute("remainingSeriesTitleId", id); return; }
        guard();
        journal.DocumentElement.SetAttribute("removedSeriesTitleId", id);
        CitaviMacro.AtomicSave(journal, journalPath);
        p.SeriesTitles.Remove(series);
        if (p.SeriesTitles.Any(x => x.Id.ToString() == id)) throw new InvalidOperationException("Neu angelegte Schriftenreihe wurde nicht entfernt: " + id);
        result.SetAttribute("removedSeriesTitleId", id);
    }
}
