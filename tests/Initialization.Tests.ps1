param([Parameter(Mandatory)][string]$TestDirectory)
$ErrorActionPreference='Stop'
$initializer=Join-Path $PSScriptRoot '..\scripts\Initialize-Bridge.ps1'
[void][IO.Directory]::CreateDirectory($TestDirectory)
$location=Get-Location
try{
 Set-Location -LiteralPath $TestDirectory
 [IO.File]::WriteAllText((Join-Path $TestDirectory 'relative.ctv6'),'synthetic fixture')
 $result=& $initializer -ProjectPath '.\relative.ctv6' -RuntimeDirectory '.\relative-runtime' -ConfirmLocalTestCopy
 if($result.Project -ine (Join-Path $TestDirectory 'relative.ctv6')){throw 'Relative project path ignored PowerShell location.'}
 if($result.Macro -ine (Join-Path $TestDirectory 'relative-runtime\CitaviBridge.cs')){throw 'Relative runtime ignored PowerShell location.'}
 'PASS setup resolves PowerShell relative paths'
 $conflict=Join-Path $TestDirectory 'conflict';[void][IO.Directory]::CreateDirectory($conflict)
 [IO.File]::WriteAllText((Join-Path $conflict 'Invoke-CitaviBridge.ps1'),'do not overwrite')
 $rejected=$false;try{& $initializer -ProjectPath '.\relative.ctv6' -RuntimeDirectory $conflict -ConfirmLocalTestCopy}catch{$rejected=$true}
 if(!$rejected -or (Test-Path -LiteralPath (Join-Path $conflict 'CitaviBridge.cs'))){throw 'Conflicting setup left a partial macro.'}
 if([IO.File]::ReadAllText((Join-Path $conflict 'Invoke-CitaviBridge.ps1')) -cne 'do not overwrite'){throw 'Existing file changed.'}
 'PASS setup preflights all generated files'
 $literal=& $initializer -ProjectPath '.\relative.ctv6' -ProjectName '{{PROJECT_PATH_LITERAL}}' -RuntimeDirectory '.\literal-runtime' -ConfirmLocalTestCopy
 if(![IO.File]::ReadAllText($literal.Macro).Contains('AllowedName = @"{{PROJECT_PATH_LITERAL}}"')){throw 'Configuration text expanded as template token.'}
 'PASS setup preserves literal placeholder-like text'
 # CR-03: all quote characters PowerShell treats as string delimiters remain data.
 foreach($code in @(0x27,0x2018,0x2019,0x201A,0x201B)){
  $quote=[char]$code
  $odd=Join-Path $TestDirectory ('Name'+$quote+'s')
  [void][IO.Directory]::CreateDirectory($odd)
  $project=Join-Path $odd 'Test.ctv6';[IO.File]::WriteAllText($project,'synthetic')
  $name='Demo'+$quote+'+$(Write-Output INJECTED)+'+$quote
  $generated=& $initializer -ProjectPath $project -ProjectName $name -RuntimeDirectory (Join-Path $TestDirectory ('q'+$code.ToString('X4'))) -ConfirmLocalTestCopy
  foreach($script in @($generated.Client,(Join-Path (Split-Path $generated.Client -Parent) 'Restore-CitaviBridge.ps1'))){
   $tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($script,[ref]$tokens,[ref]$errors)
   if($errors.Count){throw 'Quote made generated script unparsable'}
   $embedded=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Write-Output'},$true))
   if($embedded.Count){throw 'Configuration became executable command'}
  }
  'PASS setup treats quote U+'+$code.ToString('X4')+' as data and parses both scripts'
 }
 $long=Join-Path $TestDirectory ('x'*135)
 $rejected=$false;try{& $initializer -ProjectPath '.\relative.ctv6' -RuntimeDirectory $long -ConfirmLocalTestCopy}catch{$rejected=$_.Exception.Message -match 'Laufzeitpfad zu lang'}
 if(!$rejected -or (Test-Path -LiteralPath $long)){throw 'Long runtime path not rejected before writing'}
 'PASS setup rejects excessive runtime length before writes'
}finally{Set-Location -LiteralPath $location.Path}
