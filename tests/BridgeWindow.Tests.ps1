param([string]$ScreenshotPath)
# Compile just the real WinForms view. No Citavi process, project or visible window.
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\CitaviBridge.cs.in'))
$start = $source.IndexOf('internal sealed class BridgeRequestPump ', [StringComparison]::Ordinal)
$end = $source.IndexOf('// Safe scalar state only:', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'BridgeWindow source not found' }
$body = 'using System; using System.Text; using System.Linq; using System.Xml; using System.Windows.Forms; using System.IO; using System.Collections.Generic;' + $source.Substring($start,$end-$start)

# Real WinForms message loop with synthetic, transparent, taskbar-free windows.
$probe = @'
public static class ModelessProbe {
    static Form HiddenForm(){return new Form{Opacity=0,ShowInTaskbar=false};}
    public static int Run(){
        int checks=0;
        Exception failure=null;
        using(var host=HiddenForm())using(var sibling=HiddenForm())using(var locked=HiddenForm())
        using(var form=HiddenForm()){
            var view=new BridgeWindow(form,"Test","synthetic","key","session",1,true,true,true,"test");
            host.Shown+=async delegate {
                try {
                    sibling.Show(); locked.Show(); locked.Enabled=false;
                    var done=view.ShowBeside(host);
                    if(done.IsCompleted||!form.Visible||!host.Enabled||!sibling.Enabled||form.Modal)throw new Exception("not modeless");
                    checks++;
                    if(view.Writes.Checked||view.Pdf.Checked||view.OfflinePdf.Checked)throw new Exception("grant leaked");
                    checks++;
                    view.Busy(true);
                    view.BeginAction("status","");
                    if(!host.Enabled)throw new Exception("reading blocked user input");
                    checks++;
                    var showDetails=view.GetType().GetMethod("ShowDetails",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                    showDetails.Invoke(view,null);
                    view.PauseEditing();
                    try {
                        await System.Threading.Tasks.Task.Yield();
                        view.CheckHost();
                        if(host.Enabled||sibling.Enabled||locked.Enabled||!form.Enabled)throw new Exception("write not exclusive");
                        checks++;
                        // N17: the read-only details may be open before and during a write without stopping it or unlocking Citavi.
                        Func<Form> details=delegate{foreach(Form f in Application.OpenForms)if(f.Text=="Sitzungsdetails")return f;return null;};
                        if(details()==null||details().Modal||!details().Enabled)throw new Exception("details missing");
                        showDetails.Invoke(view,null);view.CheckHost();details().Close();view.CheckHost();
                        if(details()!=null||host.Enabled)throw new Exception("details changed the lock");
                        checks++;
                        host.Close();
                        if(host.IsDisposed||done.IsCompleted)throw new Exception("close during write");
                        checks++;
                        using(var unexpected=HiddenForm()){
                            unexpected.Show();
                            bool denied=false;
                            try{view.CheckHost();}catch(InvalidOperationException){denied=true;}
                            if(!denied)throw new Exception("additional editor ignored");
                            checks++;
                        }
                        throw new ApplicationException("synthetic");
                    } catch(ApplicationException) {
                    } finally {view.ResumeEditing();view.Busy(false);}
                    if(!host.Enabled||!sibling.Enabled||locked.Enabled)throw new Exception("incorrect restoration");
                    checks++;
                    form.Close();
                    if(await done)throw new Exception("implicit offline grant");
                    checks++;
                }catch(Exception e){failure=e;}
                finally{if(!host.IsDisposed)host.Close();}
            };
            Application.Run(host);
        }
        if(failure!=null)throw failure;
        return checks;
    }
}
'@
# R1: the question before every change. The cases run side by side, each in its own window.
$probe += @'
public static class QuestionProbe {
    sealed class Case {
        internal Form Form;internal BridgeWindow View;internal PlanView Plan=new PlanView{Id="4b04df61",Subject="Felder"};
        internal System.Threading.Tasks.Task<bool> Answer;
        internal Case(params string[] body){
            Form=new Form{Opacity=0,ShowInTaskbar=false};View=new BridgeWindow(Form,"Test","synthetic","key","session",1,true,true,true,"test");
            foreach(string x in body)Plan.Body.Add(x);Form.Show();View.Each.Checked=true;View.Writes.Checked=true;View.Busy(true);
        }
        internal void Ask(int seconds){Answer=View.Ask(Plan,seconds);}
        static IEnumerable<Control> All(Control c){return c.Controls.Cast<Control>().SelectMany(x=>new[]{x}.Concat(All(x)));}
        internal Button Yes{get{return All(Form).OfType<Button>().Single(x=>x.Text==Plan.Accept);}}
        internal Button No{get{return All(Form).OfType<Button>().Single(x=>x.Text=="Abbrechen");}}
        internal Button End{get{return All(Form).OfType<Button>().Single(x=>x.Text=="Verbindung &beenden");}}
        internal RichTextBox List{get{return All(Form).OfType<RichTextBox>().Single();}}
        internal bool Shows(string s){return All(Form).OfType<Label>().Any(x=>x.Visible&&x.Text.Contains(s));}
    }
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception("question: "+what);checks++;}
    static object Call(object target,string name,params object[] values){
        return target.GetType().GetMethod(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(target,values);
    }
    static string[] Many(){return Enumerable.Range(0,200).Select(i=>"    line "+i).ToArray();}
    static async System.Threading.Tasks.Task<bool> Done(Case c){
        if(await System.Threading.Tasks.Task.WhenAny(c.Answer,System.Threading.Tasks.Task.Delay(8000))!=c.Answer)throw new Exception("question: no end");
        return await c.Answer;
    }
    public static int Run(){
        Exception failure=null;
        using(var main=new Form{Opacity=0,ShowInTaskbar=false}){
            main.Shown+=async delegate{
                var open=new List<Case>();
                Func<string[],Case> start=delegate(string[] body){var c=new Case(body);open.Add(c);return c;};
                try{
                    string[] brief={"Felder","    \u00abBefore\u00bb","        Titel: \u00abA\u00bb \u2192 \u00ab{\\rtf1\\b x} https://example.org\u00bb"};
                    Case yes=start(brief),no=start(brief),escape=start(brief),late=start(brief),closing=start(brief),many=start(Many()),small=start(brief);
                    small.Form.WindowState=FormWindowState.Minimized;late.Plan.Warnings.Add("Leert etwas");
                    var before=yes.Form.Controls.Cast<Control>().ToArray();yes.Form.ActiveControl=before.OfType<Button>().First();var focus=yes.Form.ActiveControl;
                    foreach(var c in open)c.Ask(c==late?2:60);
                    Check(small.Form.WindowState==FormWindowState.Normal,"a minimised window opens");
                    Check(before.All(x=>!x.Visible)&&yes.Form.TopMost&&yes.Form.ActiveControl==yes.No&&yes.Form.AcceptButton==null,"only the question is reachable and no is preselected");
                    Check(yes.Shows("Plan 4b04df61")&&yes.Shows("Test")&&yes.Shows("Min. nichts ge\u00e4ndert"),"plan, project and remaining time are named");
                    Check(yes.List.ReadOnly&&!yes.List.DetectUrls&&yes.List.Text==yes.Plan.Text(),"values are shown literally");
                    foreach(var c in open){Check(!c.Yes.Enabled,"yes needs a moment");c.Yes.PerformClick();}
                    bool twice=false;try{await yes.View.Ask(new PlanView(),60);}catch(InvalidOperationException){twice=true;}
                    Check(twice,"one question at a time");
                    await System.Threading.Tasks.Task.Delay(1600);
                    Check(open.Where(x=>x!=late).All(x=>!x.Answer.IsCompleted),"an early click counts for nothing");
                    Check(yes.Yes.Enabled&&!many.Yes.Enabled&&many.Shows("Bis zum Ende"),"a long plan has to be read to its end");
                    // Enter must never confirm, whatever has the focus.
                    Check((bool)Call(yes.Yes,"IsInputKey",Keys.Enter)&&!(bool)Call(yes.Yes,"IsInputKey",Keys.A),"Enter stays with the button");
                    yes.Yes.Select();Call(yes.Yes,"OnKeyDown",new KeyEventArgs(Keys.Enter));Call(yes.Yes,"OnKeyUp",new KeyEventArgs(Keys.Enter));
                    await System.Threading.Tasks.Task.Delay(50);Check(!yes.Answer.IsCompleted,"Enter does not confirm");
                    many.List.Select(many.List.TextLength,0);many.List.ScrollToCaret();
                    no.No.PerformClick();no.Yes.PerformClick();
                    Call(escape.Form,"OnKeyDown",new KeyEventArgs(Keys.Escape));
                    closing.View.CloseWhenDone();
                    yes.Yes.PerformClick();yes.No.PerformClick();
                    Check(await Done(yes),"yes");yes.End.PerformClick();Check(!yes.Form.IsDisposed&&yes.Form.Visible,"a double click on yes does not end the connection");Check(!await Done(no),"no wins over a later yes");Check(!await Done(escape),"Escape means no");
                    Check(!await Done(closing)&&closing.View.CloseRequested,"closing means no and ends afterwards");
                    Check(!await Done(late),"no answer means no");
                    await System.Threading.Tasks.Task.Delay(400);Check(many.Yes.Enabled&&!many.Shows("Bis zum Ende"),"the end was reached");
                    many.Yes.PerformClick();Check(await Done(many),"yes after reading");
                    Check(before.All(x=>x.Visible)&&yes.Form.Controls.Count==before.Length&&!yes.Form.TopMost&&yes.Form.ActiveControl==focus,"the window looks as before");
                    // The next question starts from the beginning.
                    yes.Ask(60);Check(!yes.Yes.Enabled,"every question starts anew");yes.View.CloseWhenDone();Check(!await Done(yes),"second question");
                    no.View.Busy(false);no.View.Declined();
                    Check(!no.View.Writes.Checked&&!no.View.KeepWrites.Checked&&no.Shows("nicht best\u00e4tigt"),"a no takes the permission back and says so");
                    no.View.BeginAction("apply-write-plan","private");no.View.EndAction(false,"user-declined",false,false);
                    Check(no.Shows("nichts ge\u00e4ndert")&&!no.Shows("fehlgeschlagen")&&no.View.SafeReport().Contains("user-declined")&&!no.View.SafeReport().Contains("private"),"a no is not called a failure");
                    small.No.PerformClick();await Done(small);await System.Threading.Tasks.Task.Delay(1100);small.View.Busy(false);small.End.PerformClick();
                    Check(small.Form.IsDisposed||!small.Form.Visible,"afterwards the button ends the connection");
                }catch(Exception e){failure=e;}
                finally{foreach(var c in open){c.View.Busy(false);c.Form.Dispose();}main.Close();}
            };
            Application.Run(main);
        }
        if(failure!=null)throw failure;
        return checks;
    }
}
'@
Add-Type -TypeDefinition ($body + $probe) -ReferencedAssemblies 'System.Drawing.dll','System.Windows.Forms.dll','System.dll','System.Core.dll','System.Xml.dll'

$checks = 0
foreach ($mode in 'readonly','CloudTestWrites','CloudOriginalWrites','LocalTest','LocalReadOnly','LocalWrites') {
    $form = New-Object System.Windows.Forms.Form
    try {
        $cloud = $mode -in 'readonly','CloudTestWrites','CloudOriginalWrites'
        $writable = $mode -notin 'readonly','LocalReadOnly'
        $original = $mode -in 'CloudOriginalWrites','LocalWrites'
        $view = [BridgeWindow]::new($form,'Demo & Test','example','key','session',1,
            $cloud,$writable,$original,'test')
        if (!$view.Pdf.Enabled -or $view.Pdf.Checked -or $view.Writes.Checked -or
            $view.Writes.Enabled -ne $writable -or $view.KeepWrites.Enabled -or $view.KeepWrites.Checked) {
            throw "Incorrect initial permissions: $mode"
        }
        $checks++
        if ($mode -in 'LocalReadOnly','LocalWrites') {
            $label = if ($writable) { 'Lesen und *ndern' } else { 'Nur lesen' }
            if (!($form.Controls | Where-Object { $_.Text -like "Lokal * $label */*" })) {
                throw "Incorrect local mode label: $mode"
            }
            $checks++
        }
        if ($view.Each.Checked -or $view.Each.Enabled -ne $writable) { throw "The question before every change is an option" }
        $approval=$view.Approval.GetType().GetField('Each',[Reflection.BindingFlags]'Instance,NonPublic')
        $remember=$view.GetType().GetMethod('RememberEach',[Reflection.BindingFlags]'Instance,NonPublic')
        $choice=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N')+'\choice')
        $remember.Invoke($view,@([string]$choice))
        if ($view.Each.Checked -or $approval.GetValue($view.Approval)) { throw "No choice means no question" }
        $view.Each.Checked=$true
        if (!$approval.GetValue($view.Approval) -or !(Test-Path -LiteralPath $choice)) { throw "The choice must apply and stay" }
        $next=New-Object System.Windows.Forms.Form
        try {
            $later=[BridgeWindow]::new($next,'x','example','key','session',1,$cloud,$writable,$original,'test')
            $remember.Invoke($later,@([string]$choice))
            if ($later.Each.Checked -ne $writable -or $approval.GetValue($later.Approval) -ne $writable) { throw "The next session must know the choice" }
        } finally { $next.Dispose() }
        $view.Each.Checked=$false
        if ($approval.GetValue($view.Approval) -or (Test-Path -LiteralPath $choice)) { throw "The choice can be taken back" }
        # Where the file should be is a folder: the choice still applies to this session, and the window says so.
        [void](New-Item -ItemType Directory -Path $choice)
        $view.Each.Checked=$true
        if (!$approval.GetValue($view.Approval) -or !($form.Controls | Where-Object { $_.Text -like 'Die Einstellung gilt nur*' })) { throw "A choice that cannot be kept must be said" }
        $view.Each.Checked=$false
        Remove-Item -LiteralPath (Split-Path $choice) -Recurse
        $checks+=5
        if ($view.OfflinePdf.Enabled -or $view.OfflinePdf.Checked) { throw "Offline default" }
        # A disabled check box still shows its whole box: something is drawn on the left, the middle and the right of it.
        foreach ($box in @($view.OfflinePdf, $view.Each)) {
            if ($box.Enabled) { continue }
            $drawn = [Drawing.Bitmap]::new($box.Width,$box.Height)
            try {
                $box.DrawToBitmap($drawn,[Drawing.Rectangle]::new(0,0,$box.Width,$box.Height))
                $back = $box.BackColor.ToArgb(); $columns = 0
                for ($x = 0; $x -lt 13; $x++) { for ($y = 0; $y -lt $box.Height; $y++) { if ($drawn.GetPixel($x,$y).ToArgb() -ne $back) { $columns++; break } } }
                if ($columns -lt 10) { throw "Disabled check box loses its box: $($box.Text) ($columns)" }
            } finally { $drawn.Dispose() }
        }
        $view.Pdf.Checked=$true
        if (!$view.OfflinePdf.Enabled) { throw "Offline grant" }
        $view.OfflinePdf.Checked=$true
        $view.Pdf.Checked=$false
        if ($view.OfflinePdf.Enabled -or $view.OfflinePdf.Checked) { throw "Offline revoke" }
        $checks++
        $view.Connection('Verbunden','Test')
        $levels = @($form.Controls | Where-Object { $_ -is [Windows.Forms.Button] -and $_.Tag })
        if ($levels.Count -ne 3 -or $view.Pdf.Text -ne 'Freigeben') {throw "missing controls"}
        $view.Pdf.Checked=$true
        if ($view.Pdf.Text -ne 'Ausschalten') {throw "PDF off action missing"}
        $view.Pdf.Checked=$false
        $choose=$view.GetType().GetMethod("Choose",[Reflection.BindingFlags]'Instance,NonPublic')
        $view.ConfirmWrites=[Func[bool]]{$false}
        foreach ($level in 1,2) {
            $choose.Invoke($view,@([int]$level))
            if ($view.Writes.Checked -or $view.KeepWrites.Checked) {throw "write level without confirmation"}
        }
        $view.ConfirmWrites=[Func[bool]]{$true}
        $choose.Invoke($view,@([int]2))
        if ($view.Writes.Checked -ne $writable -or $view.KeepWrites.Checked -ne $writable) {throw "session mode"}
        $choose.Invoke($view,@([int]1))
        if ($view.Writes.Checked -ne $writable -or $view.KeepWrites.Checked) {throw "once mode"}
        $view.Writes.Checked=$false
        $view.PermissionReset("save")
        $view.Safety($false,$false,$true)
        $view.BeginAction("apply-write-plan","private title")
        $view.EndAction($false,"private-payload",$false,$false,$true,"private reason")
        if (!($form.Controls | Where-Object { $_.Text -like '*Ausgang unklar*Citavi*' })) { throw "Unclear outcome must ask for a look into Citavi" }
        if ($view.SafeReport() -notmatch 'nach Beginn') { throw "Phase missing in the diagnosis" }
        $report=$view.SafeReport()
        if ($report -match 'private|Demo|example|session|key' -or $report -notmatch 'request-failed' -or $report -notmatch 'Neuabgleich') {throw "diagnostic disclosure"}
        $view.BeginAction("apply-write-plan","x")
        $view.EndAction($false,"",$false,$false,$false,"private reason")
        if (!($form.Controls | Where-Object { $_.Text -like '*abgelehnt, nichts*' }) -or $view.SafeReport() -match 'private' -or $view.SafeReport() -notmatch 'vor der') { throw "Refused order must say that nothing changed" }
        $view.BeginAction("list","")
        $view.EndAction($false,"",$false,$false,$false,"private reason")
        if (!($form.Controls | Where-Object { $_.Text -like '*fehlgeschlagen*' })) { throw "Failed reading" }
        $spoken = @($form.Controls | Where-Object { $_ -is [Windows.Forms.Button] -and $_.Tag } | ForEach-Object AccessibleName)
        if (@($spoken -like '*gew?hlt').Count -ne 1 -or @($spoken -like 'Schreibfreigabe*').Count -ne 3) { throw "The chosen level must be announced" }
        $checks+=4
        $view.Safety($false,$true,$false)
        if ($view.SafeReport() -notmatch 'Gesperrt') {throw "missing blocked state"}
        $last=1.0
        foreach ($factor in 1,1.25,1.5,1.75,2) {
            $form.Scale([Drawing.SizeF]::new($factor/$last,$factor/$last))
            $last=$factor
            foreach ($a in $form.Controls) {
                foreach ($b in $form.Controls) {
                    if ($a -eq $b) {continue}
                    if ($a.Bounds.IntersectsWith($b.Bounds)) {throw "overlapping $($a.Text) and $($b.Text)"}
                }
            }
            $checks++
        }
        $checks+=6
        $view.HostProbe($true)
        if (!($form.Controls | Where-Object { $_.Text -like '*Lesetest bestanden*' })) { throw 'Missing first read' }
        $checks++
        $view.Connection('Error','Test',$true,'synthetic diagnostic')
        $method = $view.GetType().GetMethod('CreateDetailsBox', [Reflection.BindingFlags]'Instance,NonPublic')
        $details = $method.Invoke($view, @($form.Font))
        try {
            if ($details.ForeColor -ne [Drawing.SystemColors]::WindowText -or
                $details.BackColor -ne [Drawing.SystemColors]::Window -or
                !$details.ReadOnly -or !$details.Text.Contains('synthetic diagnostic')) {
                throw "Details must preserve the Windows text/window color pair and diagnostic: $mode"
            }
            $checks++
        } finally { $details.Dispose() }
    } finally { $form.Dispose() }
}
$checks += [ModelessProbe]::Run()
$checks += [QuestionProbe]::Run()
# Outside the tests nobody may run an order without a question: the wrapper always hands one over, and without a window it is a no.
if ([regex]::Matches($source,'approval==null').Count -ne 1 -or
    !$source.Contains('if(approval==null)approval=view==null?WriteApproval.Refuse:view.Approval;') -or
    !$source.Contains('finalizeCheckboxReset,null,pdfPermission,view,approval);')) { throw 'The production wrapper must always supply the question' }
$checks++
"RESULT $checks BridgeWindow checks passed"

# Optional GitHub preview. Use the actual form in its default read-only mode.
if ($ScreenshotPath) {
    if ($source -notmatch 'public const string BridgeVersion = "([^"]+)"') { throw 'BridgeVersion not found' }
    $version = $Matches[1]
    $form = [Windows.Forms.Form]::new()
    try {
        $form.ShowInTaskbar = $false
        $form.Opacity = 0
        $view = [BridgeWindow]::new($form,'Literatur und Recht','test','test','test',128,$true,$false,$false,$version)
        $view.RuntimeLabel = 'Python-Umgebung'
        $view.HostProbe($true)
        if ($view.Pdf.Checked -or $view.Writes.Checked -or $view.OfflinePdf.Checked) { throw 'Unexpected grant' }
        $form.Show()
        $form.Refresh()
        $bitmap = [Drawing.Bitmap]::new($form.Width,$form.Height)
        try {
            $form.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,$bitmap.Width,$bitmap.Height))
            $target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ScreenshotPath)
            $bitmap.Save($target,[Drawing.Imaging.ImageFormat]::Png)
        } finally { $bitmap.Dispose() }
    } finally { $form.Dispose() }
}
