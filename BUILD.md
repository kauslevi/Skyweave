# Build Skyweave for Windows x64

Use an independent, empty local working directory containing a verified copy of `source` only. Keep your original source intact. Work on an x64 Windows desktop with PowerShell 7, an existing .NET Framework 4.8 developer environment, desktop speech and UI Automation assemblies, and a trusted x64 MSVC environment with a Windows SDK. Use fixed, unsynced storage without links. Review the source, commands, compiler identity and inherited tool roots first. Stop on any missing prerequisite or policy restriction.

The command block below is an independent rebuild recipe for a fresh folder with the source tree. The local review compiled the managed program with explicit Microsoft tool paths and references. The unchanged native build and both native source files were verified against the earlier /MD evaluation build. Compiler outputs and intermediates were staged separately. This combined recipe and automatic discovery from a Native Tools environment have not been executed as a script.

The local toolchain used the Framework64 C# compiler 4.8.9363.0, x64 MSVC 14.51.36231 and Windows SDK 10.0.26100.0. The native build uses /MD and requires an installed x64 v14 runtime at least as recent as the 14.51 toolset. No custom icon or external speech runtime is included. The managed app contains the installer and project pipe adapter. Only the 35 named managed sources and two native inputs are needed.

Keep the intermediate folder private. Expect four files in Windows-x64/app. The three managed names must match byte for byte within a single build. Binary hashes can differ between builds. Retain any failed attempt separately. Do not launch either program as a build step.

## Commands for an independent build

```powershell
$candidate=(Get-Item -LiteralPath '.').FullName
$scratch=Join-Path $candidate 'intermediate'
$vc=$env:VCToolsInstallDir
$sdk=$env:WindowsSdkDir
$ver=([string]$env:WindowsSDKVersion).TrimEnd('\')
$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7 -or !$IsWindows -or [IntPtr]::Size -ne 8){throw 'Use x64 PowerShell 7 on Windows.'}
if($env:CL -or $env:_CL_ -or $env:LINK -or $env:_LINK_){throw 'Start with a clean compiler environment.'}
if(!$vc -or !$sdk -or !$ver){throw 'Missing x64 MSVC or Windows SDK paths.'}
$framework=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compilerbin=Join-Path $vc 'bin\Hostx64\x64'
$kitbin=Join-Path $sdk "bin\$ver\x64"
$kitinc=Join-Path $sdk "Include\$ver"
$kitlib=Join-Path $sdk "Lib\$ver"
$source=Join-Path $candidate 'source'
$windows=Join-Path $candidate 'Windows-x64'
if(!(Test-Path -LiteralPath $windows)){New-Item -ItemType Directory -Path $windows -ErrorAction Stop | Out-Null}
$bin=Join-Path $windows 'app'
$tools=@("$framework\csc.exe","$compilerbin\cl.exe","$compilerbin\link.exe")
$names=@(
    'Avoidance','Captions','ChatStyle','DesktopData','DesktopLink',
    'DesktopTools','Dock','Ducking','IdleWatch','JobMonitor','KokoroAdapter','KokoroFiles','KokoroInstaller','KokoroProgress',
    'LocalCommands','LocalVoice','MicGuard','Narration','Panel',
    'PortableSettings','Program','ProtectedFiles','QuickActions','RenderDelivery','ReplyLayout',
    'RendererWave','Rim','SelectArea','SkydiveProcess','SkydiveState',
    'Speaker','StatusNote','TaskGuard','VoiceOutput','VolumeSlider'
)
$managed=@(foreach($name in $names){Join-Path $source "Voice\$name.cs"})
$native=Join-Path $source 'Shortcut\SkydiveShortcut.cpp'
$inputs=$managed+@($native,(Join-Path $source 'Shortcut\Gesture.h'))
$refNames=@('mscorlib.dll','Accessibility.dll','System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll',
    'System.Security.dll','System.IO.Compression.dll','System.Web.Extensions.dll','System.Xml.dll','WPF\UIAutomationClient.dll',
    'WPF\UIAutomationTypes.dll','WPF\WindowsBase.dll')
$refs=@(foreach($ref in $refNames){Join-Path $framework $ref})
$refs+=Join-Path $env:windir 'Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll'
foreach($path in @($candidate,$windows,$source,"$source\Voice","$source\Shortcut",(Split-Path -Parent $scratch))+$inputs+$tools+$refs){
    if($path -notmatch '^[A-Za-z]:\\' -or [IO.DriveInfo]::new([IO.Path]::GetPathRoot($path)).DriveType -ne 'Fixed'){
        throw 'Use ordinary local fixed-drive paths.'
    }
    $item=Get-Item -LiteralPath $path -Force
    if([long]$item.Attributes -band 0x441400){throw 'Offline, placeholder or linked input.'}
    if($path -in $inputs -and ($item.PSIsContainer -or $item.LinkType)){throw 'Unexpected source type.'}
    if($path -in ($tools+$refs) -and $item.VersionInfo.CompanyName -ne 'Microsoft Corporation'){throw 'Check Microsoft inputs.'}
}
if((Test-Path -LiteralPath $bin) -or (Test-Path -LiteralPath $scratch)){throw 'Use fresh output and intermediate folders.'}
foreach($folder in @($scratch,$bin)){
    New-Item -ItemType Directory -Path $folder -ErrorAction Stop | Out-Null
    if(@(Get-ChildItem -LiteralPath $folder -Force).Count -ne 0){throw 'Expected an empty folder.'}
}
function Invoke-ReviewCompiler([int]$index,[string[]]$options,[string]$output){
    if($index -notin @(0,1,2) -or (Test-Path -LiteralPath $output)){throw 'Unexpected tool or existing output.'}
    $info=[Diagnostics.ProcessStartInfo]::new()
    $info.FileName=$tools[$index]
    $info.WorkingDirectory=$scratch
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$true
    $info.RedirectStandardOutput=$true
    $info.RedirectStandardError=$true
    $info.Environment.Clear()
    $info.Environment['SystemRoot']=$env:windir
    $info.Environment['windir']=$env:windir
    $info.Environment['PATH']="$compilerbin;$kitbin;$framework;$env:windir\System32;$env:windir"
    $info.Environment['TEMP']=$scratch
    $info.Environment['TMP']=$scratch
    $info.Environment['INCLUDE']="$vc\include;$kitinc\ucrt;$kitinc\shared;$kitinc\um;$kitinc\winrt"
    $info.Environment['LIB']="$vc\lib\x64;$kitlib\um\x64;$kitlib\ucrt\x64"
    foreach($arg in $options){$info.ArgumentList.Add($arg)}
    $p=[Diagnostics.Process]::Start($info)
    try{
        $p.StandardInput.Close()
        $outTask=$p.StandardOutput.ReadToEndAsync()
        $errTask=$p.StandardError.ReadToEndAsync()
        $p.WaitForExit()
        $stdout=$outTask.GetAwaiter().GetResult()
        $stderr=$errTask.GetAwaiter().GetResult()
        "$([IO.Path]::GetFileName($info.FileName)) exit $($p.ExitCode)"
        if($stdout){$stdout}
        if($stderr){$stderr}
        if($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $output -PathType Leaf)){throw 'Build stopped.'}
    }finally{$p.Dispose()}
}
$main=Join-Path $bin 'Skydive Voice.exe'
$obj=Join-Path $scratch 'SkydiveShortcut.obj'
$listener=Join-Path $bin 'Skydive Shortcut.exe'
$cs=@('/nologo','/noconfig','/nostdlib+','/target:winexe','/platform:x64','/optimize+','/debug-',
      '/codepage:65001',"/out:$main")
foreach($ref in $refs){$cs+="/r:$ref"}
Invoke-ReviewCompiler 0 ($cs+$managed) $main
Invoke-ReviewCompiler 1 @('/nologo','/c','/std:c++17','/W4','/EHsc','/MD','/utf-8','/O2','/DUNICODE',
    '/D_UNICODE','/D_WIN32_WINNT=0x0A00',"/Fo$obj",$native) $obj
Invoke-ReviewCompiler 2 @('/NOLOGO',"/OUT:$listener",'/MACHINE:X64','/SUBSYSTEM:WINDOWS','/DYNAMICBASE',
    '/NXCOMPAT','/INCREMENTAL:NO','/MANIFEST:EMBED',$obj,'user32.lib','kernel32.lib','ole32.lib',
    'gdi32.lib','shell32.lib','uuid.lib') $listener
foreach($aliasName in @('Skydive Tools.exe','Skydive Watches.exe')){
    [IO.File]::Copy($main,(Join-Path $bin $aliasName),$false)
}
Get-ChildItem -LiteralPath $bin -File | Get-FileHash -Algorithm SHA256 | Select-Object Hash,@{n='File';e={Split-Path $_.Path -Leaf}}
```
