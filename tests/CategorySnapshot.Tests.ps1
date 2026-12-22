$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot '..\examples\Kategorientest.ps1'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($source,[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Kategorientest syntax invalid.'}
$function=$ast.FindAll({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq 'CategoryIds'},$false)
if(@($function).Count -ne 1){throw 'Expected exactly one CategoryIds function.'}
. ([scriptblock]::Create($function[0].Extent.Text))
$id='11111111-1111-1111-1111-111111111111'
$a='22222222-2222-2222-2222-222222222222'
$b='33333333-3333-3333-3333-333333333333'
$cases=@(
 @{Name='two snapshot links become comma separated expectedCategories';Body="<OnetoN>$id;$a;$b</OnetoN>";Expected="$a,$b"},
 @{Name='single snapshot link';Body="<OnetoN>$id;$a</OnetoN>";Expected=$a},
 @{Name='no category links';Body='';Expected=''},
 @{Name='empty category list';Body="<OnetoN>$id;</OnetoN>";Expected=''},
 @{Name='trailing delimiter';Body="<OnetoN>$id;$a;$b;</OnetoN>";Expected="$a,$b"},
 @{Name='other reference excluded';Body="<OnetoN>$a;$b</OnetoN><OnetoN>$id;$a</OnetoN>";Expected=$a}
)
foreach($case in $cases){
 [xml]$d='<CitaviExchangeData><ReferenceCategories>'+$case.Body+'</ReferenceCategories></CitaviExchangeData>'
 $actual=CategoryIds $d $id
 if($actual -cne $case.Expected){throw ('Wrong category serialization: '+$case.Name+' = '+$actual)}
 'PASS category snapshot '+$case.Name
}
[xml]$d="<CitaviExchangeData><ReferenceCategories><OnetoN>$id;$a</OnetoN><OnetoN>$id;$b</OnetoN></ReferenceCategories></CitaviExchangeData>"
$rejected=$false
try{$null=CategoryIds $d $id}catch{if($_.Exception.Message -like '*Mehrdeutige*'){$rejected=$true}else{throw}}
if(!$rejected){throw 'Ambiguous snapshot rows accepted.'}
'PASS category snapshot ambiguous rows rejected'
'RESULT 7 category snapshot checks passed; no clients executed'
