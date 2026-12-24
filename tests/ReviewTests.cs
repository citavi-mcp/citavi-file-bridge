using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using SwissAcademic.Citavi;

// Regressions for the 1.0.0 review. Synthetic volatile projects only; no Citavi window, no cloud call.
class ReviewTests {
    static int n;
    static string root;

    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        n++;
        Console.WriteLine("PASS " + label);
    }

    static bool Throws(Action action, string text = "") {
        try { action(); }
        catch (Exception ex) { return ex.GetBaseException().Message.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0; }
        return false;
    }

    static XmlDocument Doc(string xml) { var d = new XmlDocument(); d.LoadXml(xml); return d; }

    static CloudWriteSafety ReadySafety(string folder) {
        Directory.CreateDirectory(folder);
        const string snapshot = "<CitaviExchangeData Version='7.5.0.3'><References><Reference id='r'><Title>T</Title></Reference></References></CitaviExchangeData>";
        var plan = Doc("<comparisonPlan id='11111111111111111111111111111111' projectKey='test' projectPath='cloud:test'>" + snapshot + "</comparisonPlan>");
        var safety = new CloudWriteSafety(folder, "test", "cloud:test", "p:1");
        safety.BindPlan(plan, CitaviWritePlans.Hash(plan.DocumentElement));
        safety.Compare(Doc(snapshot));
        safety.RequireMutation();
        return safety;
    }

    static string State(string folder) {
        var e = CitaviMacro.LoadXml(Path.Combine(folder, "cloud-write-safety.xml")).DocumentElement;
        return String.Join("|", e.Attributes.Cast<XmlAttribute>().Where(a => a.Name != "updatedUtc").OrderBy(a => a.Name, StringComparer.Ordinal).Select(a => a.Name + "=" + a.Value));
    }

    // Older sources have no adjustable limit; the test then waits for the real 30 seconds.
    static void ShortenLookup() {
        var limit = typeof(CitaviReadAndInspect).GetField("LookupTimeout", BindingFlags.Static | BindingFlags.NonPublic);
        if (limit != null) limit.SetValue(null, TimeSpan.FromMilliseconds(60));
    }

    static TaskCompletionSource<Reference> ExpireLookup(Project project, CloudWriteSafety safety) {
        var search = new TaskCompletionSource<Reference>();
        CitaviReadAndInspect.LookupRunnerOverride = delegate { return search.Task; };
        var command = Doc("<command identifier='10.1234/synthetic' identifierType='Doi'/>").DocumentElement;
        Check(Throws(delegate { CitaviReadAndInspect.LookupIdentifierAsync(project, command, Doc("<result/>").DocumentElement, safety).GetAwaiter().GetResult(); }, "Zeitlimit"),
            "R5 hanging lookup reports the time limit");
        return search;
    }

    static bool Settles(Func<bool> done) {
        for (int i = 0; i < 100 && !done(); i++) Thread.Sleep(10);
        return done();
    }

    static void R5PendingLookup() {
        var project = TestSdkIsolation.CreateProject();
        ShortenLookup();
        foreach (string end in new[] { "result", "cancel", "error" }) {
            string folder = Path.Combine(root, "r5-" + end);
            var safety = ReadySafety(folder);
            string before = State(folder);
            var search = ExpireLookup(project, safety);
            Check(Pending(project) && Throws(delegate { CitaviMacro.GuardCloudMutation(project, true); }, "Lookup"),
                "R5 writing is locked while the lookup still runs (" + end + ")");
            string copy = Path.Combine(root, "r5-restart-" + end);
            Directory.CreateDirectory(copy);
            foreach (string file in Directory.GetFiles(folder)) File.Copy(file, Path.Combine(copy, Path.GetFileName(file)));
            Check(safety.ComparisonRequired && new CloudWriteSafety(copy, "test", "cloud:test", "p:2").ComparisonRequired,
                "R5 the lock survives a restart during the lookup (" + end + ")");
            if (end == "result") search.SetResult(null);
            else if (end == "cancel") search.SetCanceled();
            else search.SetException(new InvalidOperationException("synthetic"));
            Check(Settles(delegate { return !Pending(project); }), "R5 an ended lookup without project change releases the lock (" + end + ")");
            Check(!Throws(delegate { CitaviMacro.GuardCloudMutation(project, true); }, "Lookup"), "R5 no lookup lock remains (" + end + ")");
            safety.RequireMutation();
            Check(State(folder) == before, "R5 comparison state is restored exactly (" + end + ")");
        }

        string changedFolder = Path.Combine(root, "r5-changed");
        var changedSafety = ReadySafety(changedFolder);
        var changing = ExpireLookup(project, changedSafety);
        project.References.Add(ReferenceType.Book);
        changing.SetResult(null);
        Thread.Sleep(200);
        Check(Pending(project) && changedSafety.ComparisonRequired, "R5 a late project change keeps the lock");
        project = TestSdkIsolation.CreateProject();

        string blockedFolder = Path.Combine(root, "r5-blocked");
        var blockedSafety = ReadySafety(blockedFolder);
        var blocked = ExpireLookup(project, blockedSafety);
        blockedSafety.BlockUpload("synthetic-other-reason");
        blocked.SetResult(null);
        Check(Settles(delegate { return !Pending(project); }) && blockedSafety.PermanentSaveBlocked && blockedSafety.ComparisonRequired,
            "R5 a lock with another reason is never taken back");
        R5PendingLookupOfOneProject();
        CitaviReadAndInspect.LookupRunnerOverride = null;
    }

    static bool Pending(Project project) { return Throws(delegate { CitaviMacro.GuardCloudMutation(project, true); }, "Identifier-Lookup"); }

    static string ResetReason(string value) {
        var field = typeof(CitaviMacro).GetField("lastCheckboxResetReason", BindingFlags.Static | BindingFlags.NonPublic);
        if (value != null) field.SetValue(null, value);
        return (string)field.GetValue(null);
    }

    // Objections from the counter-review: overlapping lookups, a closed project, a plan prepared meanwhile, stale status.
    static void R5PendingLookupOfOneProject() {
        System.Windows.Forms.WindowsFormsSynchronizationContext.AutoInstall = false; // Nobody pumps messages here.
        var project = TestSdkIsolation.CreateProject();
        string folder = Path.Combine(root, "r5-overlap");
        var safety = ReadySafety(folder);
        string before = State(folder), hash = safety.StateHash;
        var first = ExpireLookup(project, safety);
        int started = 0;
        CitaviReadAndInspect.LookupRunnerOverride = delegate { started++; return new TaskCompletionSource<Reference>().Task; };
        var command = Doc("<command identifier='10.1234/second' identifierType='Doi'/>").DocumentElement;
        Check(Throws(delegate { CitaviReadAndInspect.LookupIdentifierAsync(project, command, Doc("<result/>").DocumentElement, safety).GetAwaiter().GetResult(); }, "Identifikatorsuche")
            && started == 0 && Pending(project), "R5 a second lookup is refused while the first one runs");
        var other = TestSdkIsolation.CreateProject();
        Check(!Pending(other), "R5 another project is not locked");
        safety.RecordPreparation(new string('a', 32), new string('b', 32), new string('c', 64));
        CitaviMacro.ResetWritePermission(new System.Windows.Forms.CheckBox(), "lookup-identifier", false);
        first.SetResult(null);
        Check(Settles(delegate { return !Pending(project) && !safety.ComparisonRequired; }) && State(folder) == before,
            "R5 a plan prepared during the lookup does not keep the lock");
        safety.RequirePreparedPlan(new string('a', 32), new string('b', 32), new string('c', 64));
        safety.RequireMutation();
        Check(ResetReason(null) == "lookup-ended-unchanged", "R5 the status no longer names a failed change");

        hash = safety.StateHash;
        CitaviReadAndInspect.LookupRunnerOverride = (p, id, type, token) => { var search = new TaskCompletionSource<Reference>(); token.Register(delegate { search.TrySetCanceled(); }); return search.Task; };
        Check(Throws(delegate { CitaviReadAndInspect.LookupIdentifierAsync(project, command, Doc("<result/>").DocumentElement, safety).GetAwaiter().GetResult(); }, "Zeitlimit")
            && Settles(delegate { return !Pending(project); }) && safety.StateHash == hash, "R5 a lookup that stops at the time limit leaves the state file as it was");

        var late = ExpireLookup(project, safety);
        string reason = CitaviMacro.LoadXml(Path.Combine(folder, "cloud-write-safety.xml")).DocumentElement.GetAttribute("reason");
        safety.RelationOperationFailed();
        late.SetResult(null);
        Check(Settles(delegate { return !Pending(project); }) && safety.ComparisonRequired && reason.StartsWith("identifier-lookup-pending", StringComparison.Ordinal),
            "R5 a failed change meanwhile keeps its own lock");

        var reconnected = ReadySafety(Path.Combine(root, "r5-reconnect"));
        late = ExpireLookup(project, reconnected);
        typeof(CloudWriteSafety).GetMethod("Retire", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(reconnected, null);
        hash = reconnected.StateHash;
        late.SetResult(null);
        Check(Settles(delegate { return !Pending(project); }) && reconnected.StateHash == hash && reconnected.ComparisonRequired,
            "R5 a replaced connection no longer writes the state");

        // A connection that was replaced or closed must never write the state again, also after a late project change.
        foreach (bool replaced in new[] { true, false }) {
            var shared = TestSdkIsolation.CreateProject();
            string sharedFolder = Path.Combine(root, "r5-shared-" + replaced);
            var old = ReadySafety(sharedFolder);
            late = ExpireLookup(shared, old);
            if (replaced) typeof(CloudWriteSafety).GetMethod("Retire", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(old, null);
            else old.Close();
            var current = new CloudWriteSafety(sharedFolder, "test", "cloud:test", "p:2");
            current.BlockUpload("synthetic-later-block");
            hash = current.StateHash;
            shared.References.Add(ReferenceType.Book);
            late.SetResult(null);
            Thread.Sleep(200);
            Check(CitaviPdfImport.Hash(Path.Combine(sharedFolder, "cloud-write-safety.xml")) == hash && Pending(shared)
                && new CloudWriteSafety(sharedFolder, "test", "cloud:test", "p:3").PermanentSaveBlocked,
                "R5 a late project change does not overwrite the state of the next connection (" + (replaced ? "replaced" : "closed") + ")");
        }
        var ended = ReadySafety(Path.Combine(root, "r5-ended"));
        project = TestSdkIsolation.CreateProject();
        late = ExpireLookup(project, ended);
        ended.Close();
        hash = ended.StateHash;
        late.SetResult(null);
        Check(Settles(delegate { return !Pending(project); }) && CitaviPdfImport.Hash(Path.Combine(root, "r5-ended", "cloud-write-safety.xml")) == hash,
            "R5 a closed connection does not take the durable lock back");

        // The status belongs to the lookup that failed. A real failed change and another connection keep theirs.
        var view = typeof(CitaviMacro).GetField("afterLookup", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (string end in new[] { "own", "change", "connection" }) {
            project = TestSdkIsolation.CreateProject();
            int shown = 0;
            view.SetValue(null, (Action)delegate { shown++; });
            late = ExpireLookup(project, null);
            if (end == "connection") view.SetValue(null, (Action)delegate { shown++; });
            CitaviMacro.ResetWritePermission(new System.Windows.Forms.CheckBox(), end == "change" ? "apply-write-plan" : "lookup-identifier", false);
            late.SetResult(null);
            Settles(delegate { return !Pending(project); });
            Check(shown == (end == "own" ? 1 : 0) && ResetReason(null) == (end == "own" ? "lookup-ended-unchanged" : "mutation-failure"),
                "R5 only the status of the ended lookup is updated (" + end + ")");
        }
        view.SetValue(null, null);
        project = TestSdkIsolation.CreateProject();

        string closedFolder = Path.Combine(root, "r5-closed");
        var closed = ReadySafety(closedFolder);
        late = ExpireLookup(project, closed);
        ((IDisposable)project).Dispose();
        late.SetResult(null);
        Thread.Sleep(200);
        Check(!Pending(TestSdkIsolation.CreateProject()), "R5 a closed project does not lock the next one");
    }

    static object Version(string name, object value) {
        var field = typeof(CitaviMacro).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
        if (field == null) throw new Exception("R23 the bridge does not check the Citavi version");
        field.SetValue(null, value);
        return field.GetValue(null);
    }

    static void R23UntestedVersion() {
        var project = TestSdkIsolation.CreateProject();
        const string locked = "Best\u00e4tige es im Br\u00fcckenfenster";
        var confirm = typeof(CitaviMacro).GetMethod("ConfirmUntestedVersion", BindingFlags.Static | BindingFlags.NonPublic);
        string question = null;
        Func<bool, bool> ask = delegate(bool answer) {
            question = null;
            return (bool)confirm.Invoke(null, new object[] { new Func<string, bool>(delegate(string text) { question = text; return answer; }) });
        };
        try {
            Version("CitaviVersionOverride", "7.5.0.3");
            Check(!Throws(delegate { CitaviMacro.GuardCloudMutation(project, true); }, locked) && ask(false) && question == null, "R23 the tested version needs no confirmation");
            foreach (string version in new[] { "7.5.0.4", "8.0.0.0", "" }) {
                Version("CitaviVersionOverride", version);
                Version("UntestedVersionConfirmed", false);
                Check(Throws(delegate { CitaviMacro.GuardCloudMutation(project, true); }, locked), "R23 writing is locked with version '" + version + "'");
                Check(!ask(false) && question.Contains("7.5.0.3") && Throws(delegate { CitaviMacro.GuardCloudMutation(project, true); }, locked), "R23 a refusal keeps the lock '" + version + "'");
                Check(ask(true) && !Throws(delegate { CitaviMacro.GuardCloudMutation(project, true); }, locked), "R23 a confirmation permits writing '" + version + "'");
                Check(ask(false) && question == null, "R23 the question appears once per connection '" + version + "'");
            }
        } finally {
            Version("CitaviVersionOverride", null);
            Version("UntestedVersionConfirmed", false);
        }
    }

    static int Test(string[] args) {
        root = Path.Combine(args[0], "cases");
        Directory.CreateDirectory(root);
        var tests = new Action[] { R5PendingLookup, R23UntestedVersion };
        int failed = 0;
        foreach (var test in tests) {
            if (args.Length > 1 && !test.Method.Name.StartsWith(args[1], StringComparison.Ordinal)) continue;
            try { test(); }
            catch (Exception ex) { failed++; Console.WriteLine("FAIL " + test.Method.Name + ": " + ex.GetBaseException().Message); }
        }
        Console.WriteLine("REVIEW CHECKS=" + n + ", failed groups=" + failed);
        return failed == 0 ? 0 : 1;
    }

    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        try { return Test(args); } catch (Exception ex) { Console.WriteLine(ex); return 1; }
    }
}
