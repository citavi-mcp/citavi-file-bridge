param([string]$ScreenshotPath)
# Compile just the real WinForms view. No Citavi process, project or visible window.
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\CitaviBridge.cs.in'))
$start = $source.IndexOf('public sealed class BridgeWindow ', [StringComparison]::Ordinal)
$end = $source.IndexOf('// Safe scalar state only:', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'BridgeWindow source not found' }
$body = 'using System; using System.Windows.Forms; using System.Collections.Generic;' + $source.Substring($start,$end-$start)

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
                    view.PauseEditing();
                    try {
                        await System.Threading.Tasks.Task.Yield();
                        view.CheckHost();
                        if(host.Enabled||sibling.Enabled||locked.Enabled||!form.Enabled)throw new Exception("write not exclusive");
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
Add-Type -TypeDefinition ($body + $probe) -ReferencedAssemblies 'System.Drawing.dll','System.Windows.Forms.dll','System.dll','System.Core.dll'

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
            $label = if ($writable) { 'Original' } else { 'Nur lesen' }
            if (!($form.Controls | Where-Object { $_.Text -like "Lokal * $label */*" })) {
                throw "Incorrect local mode label: $mode"
            }
            $checks++
        }
        if ($view.OfflinePdf.Enabled -or $view.OfflinePdf.Checked) { throw "Offline default" }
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
        $choose.Invoke($view,@([int]2))
        if ($view.Writes.Checked -ne $writable -or $view.KeepWrites.Checked -ne $writable) {throw "session mode"}
        $choose.Invoke($view,@([int]1))
        if ($view.Writes.Checked -ne $writable -or $view.KeepWrites.Checked) {throw "once mode"}
        $view.Writes.Checked=$false
        $view.PermissionReset("save")
        $view.Safety($false,$false,$true)
        $view.BeginAction("apply-write-plan","private title")
        $view.EndAction($false,"private-payload",$false,$false)
        $report=$view.SafeReport()
        if ($report -match 'private|Demo|example|session|key' -or $report -notmatch 'request-failed' -or $report -notmatch 'Neuabgleich') {throw "diagnostic disclosure"}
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
