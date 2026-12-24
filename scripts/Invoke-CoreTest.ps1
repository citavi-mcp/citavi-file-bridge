param([Parameter(Mandatory)][string]$Main,[Parameter(Mandatory)][string]$Macro,[Parameter(Mandatory)][string]$OutputDirectory,[string]$CitaviBin,[string]$CompiledExe,[switch]$CompileOnly,[string[]]$ExtraArgs)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -eq 'Core'){throw 'Diesen Test mit Windows PowerShell 5.1 ausfuehren (powershell.exe).'}
if(!$CitaviBin){$CitaviBin=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Citavi 7\bin'}
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$exePath=$CompiledExe
if(!$exePath){
 $refs=@('System.dll','System.Core.dll','System.Xml.dll','System.Windows.Forms.dll','System.Drawing.dll')
 $refs+=Join-Path $CitaviBin 'Citavi.exe'
 $refs+=@('SwissAcademic.Citavi.dll','SwissAcademic.dll','SwissAcademic.Desktop.dll','SwissAcademic.Controls.dll')|ForEach-Object {Join-Path $CitaviBin $_}
 $refs+=[Reflection.Assembly]::Load('netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51').Location
 $provider=New-Object Microsoft.CSharp.CSharpCodeProvider
 $options=New-Object System.CodeDom.Compiler.CompilerParameters
 $options.GenerateInMemory=$false;$options.GenerateExecutable=$true;$options.MainClass=$Main
 $options.OutputAssembly=Join-Path $OutputDirectory ($Main+'.exe')
 foreach($ref in $refs){[void]$options.ReferencedAssemblies.Add($ref)}
 [string[]]$sources=@([IO.Path]::GetFullPath($Macro),[IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('..\tests\'+$Main+'.cs'))),[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\tests\TestSdkIsolation.cs')))
 $fixtureSource=[IO.File]::ReadAllText($sources[1])
 if($fixtureSource -match '\bPlanViewCheck\.'){$sources+=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\tests\PlanViewCheck.cs'))}
 if($fixtureSource -match 'new\s+(?:SwissAcademic\.Citavi\.)?Project\s*\(' -or $fixtureSource -match 'CitaviEngine\.CreateVolatileEngine\s*\('){throw 'SDK project fixtures must use TestSdkIsolation.CreateProject before entity creation.'}
 $result=$provider.CompileAssemblyFromFile($options,$sources)
 if($result.Errors.HasErrors){$result.Errors|ForEach-Object {$_.ToString()};exit 1}
 $exePath=$options.OutputAssembly
}
if($CompileOnly){exit 0}
$setup=New-Object System.AppDomainSetup
$setup.ApplicationBase=$CitaviBin;$setup.ConfigurationFile=Join-Path $CitaviBin 'Citavi.exe.config'
$domain=[AppDomain]::CreateDomain($Main,$null,$setup)
$execArgs=@($OutputDirectory)
if($ExtraArgs){$execArgs+=@($ExtraArgs|Where-Object {$_ -ne $null -and $_ -ne ''})}
try{$code=$domain.ExecuteAssembly($exePath,[string[]]$execArgs);exit $code}finally{[AppDomain]::Unload($domain)}
