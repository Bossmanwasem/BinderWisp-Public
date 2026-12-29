param([ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Name='BinderWispPublic')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('System.Runtime.WindowsRuntime','System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.Extensions','System.Threading.Tasks','System.IO','System.Collections','System.ObjectModel','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','System.Xaml') | ForEach-Object {"/r:$fx\$_.dll"}
$refs+=@("/r:$fx\System.Net.Http.dll","/r:$fx\System.Security.dll")
$refs+=@("/r:$fx\WPF\UIAutomationProvider.dll","/r:$fx\WPF\UIAutomationTypes.dll","/resource:Source\Scryfall\Pauper.json,Pauper.json")
$refs+="/r:$fx\WPF\WindowsFormsIntegration.dll"
$refs+="/resource:Source\WebView2Loader.dll,music.loader"
$refs+="/resource:Source\FooterGlyphs.txt,FooterGlyphs.txt"
$refs+="/resource:Source\SetSymbols.gz,SetSymbols.gz"
$refs+="/resource:Source\Scryfall\EdhrecRanks.json,EdhrecRanks.json"
$refs+=Get-ChildItem "$env:windir\System32\WinMetadata\*.winmd" | ForEach-Object {"/r:$($_.FullName)"}
$output=if($Name -eq 'BinderWispPublic'){'BinderWispPublic.exe'}else{
    $buildDirectory=New-Item -ItemType Directory -Path Work\Builds -Force
    Join-Path $buildDirectory.FullName "$Name.exe"
}
& "$fx\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:Source\BinderWisp.ico "/out:$output" /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /resource:Source\Shell.xaml,Shell.xaml /resource:Source\Scryfall\Sets.tsv,Sets.tsv /resource:Source\Scryfall\Commander.json,Commander.json @refs Source\*.cs
if($LASTEXITCODE){throw 'Build failed'}




$recognition = Join-Path (Split-Path -Parent (Resolve-Path $output)) 'Recognition'
New-Item -Path $recognition -ItemType Directory -Force | Out-Null
Copy-Item Source\Recognition\* $recognition -Force
