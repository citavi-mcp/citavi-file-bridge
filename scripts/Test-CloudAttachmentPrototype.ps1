[CmdletBinding()]
param([string]$CitaviBin,[string]$TestDirectory)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Run with Windows PowerShell 5.1 (powershell.exe).'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if(!$CitaviBin){$CitaviBin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'}
if(!$TestDirectory){$TestDirectory=Join-Path $repo 'build'}
$testRoot=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($TestDirectory)
$output=Join-Path $testRoot ('cloud-attachment-'+[guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($output)
$refs=@('System.dll','System.Core.dll','System.Xml.dll','System.Windows.Forms.dll','System.Drawing.dll')
$refs+=@('SwissAcademic.Citavi.dll','SwissAcademic.dll','SwissAcademic.Desktop.dll','SwissAcademic.Controls.dll')|ForEach-Object {Join-Path $CitaviBin $_}
$refs+=[Reflection.Assembly]::Load('netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51').Location
$provider=New-Object Microsoft.CSharp.CSharpCodeProvider
$parameters=New-Object System.CodeDom.Compiler.CompilerParameters
$parameters.GenerateExecutable=$true;$parameters.MainClass='CloudAttachmentPrototypeTests'
$parameters.OutputAssembly=Join-Path $output 'CloudAttachmentPrototypeTests.exe'
foreach($ref in $refs){[void]$parameters.ReferencedAssemblies.Add($ref)}
$sources=[string[]]@((Join-Path $repo 'src\CloudAttachmentUpload.cs'),(Join-Path $repo 'tests\CloudAttachmentPrototypeTests.cs'),(Join-Path $repo 'tests\TestSdkIsolation.cs'))
if([IO.File]::ReadAllText($sources[1]) -match 'new\s+(?:SwissAcademic\.Citavi\.)?Project\s*\('){throw 'SDK attachment fixtures must use TestSdkIsolation.CreateProject.'}
$compiled=$provider.CompileAssemblyFromFile($parameters,$sources)
if($compiled.Errors.HasErrors){$compiled.Errors|ForEach-Object {$_.ToString()};exit 1}
$setup=New-Object System.AppDomainSetup
$setup.ApplicationBase=$CitaviBin;$setup.ConfigurationFile=Join-Path $CitaviBin 'Citavi.exe.config'
$domain=[AppDomain]::CreateDomain('CloudAttachmentPrototypeTests',$null,$setup)
try{$code=$domain.ExecuteAssembly($parameters.OutputAssembly,[string[]]@($output))}finally{[AppDomain]::Unload($domain)}
'Test artifacts (volatile project, explicit in-memory settings; no cloud-project API calls): '+$output
exit $code
