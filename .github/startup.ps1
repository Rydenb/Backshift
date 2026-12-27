# Checks on real Windows that startup apps are switched off and back, and that they're closed without force.
$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:RUNNER_TEMP 'startup'
[void](New-Item -ItemType Directory -Force "$folder\Polite", "$folder\Stubborn")
Add-Type -OutputType WindowsApplication -OutputAssembly "$folder\Polite\app.exe" -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System; using System.IO; using System.Windows.Forms;
public class App : Form {
  static bool stubborn = Application.ExecutablePath.Contains("Stubborn");
  static string log = Application.ExecutablePath + ".txt";
  [STAThread] static void Main() { Application.Run(new App()); File.AppendAllText(log, "quit normally"); }
  protected override void WndProc(ref Message m) {
    if (m.Msg == 0x11 && stubborn) { File.AppendAllText(log, "refused "); m.Result = IntPtr.Zero; return; }
    base.WndProc(ref m);
  }
}
'@
Copy-Item "$folder\Polite\app.exe" "$folder\Stubborn\app.exe"

$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$switches = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
foreach ($key in $run, $switches) { if (!(Test-Path $key)) { [void](New-Item -Force $key) } }
Set-ItemProperty $run Polite "`"$folder\Polite\app.exe`" --hidden"
Set-ItemProperty $run Stubborn "$folder\Stubborn\app.exe"
Set-ItemProperty $run Exception 'C:\Exception\app.exe'
Set-ItemProperty $switches Stubborn ([byte[]](2,0,0,0,0,0,0,0,0,0,0,0)) -Type Binary

$app = [Reflection.Assembly]::LoadFrom("$PWD\out\Backshift.exe")
$any = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$settings = [Activator]::CreateInstance($app.GetType('Backshift.Core.Settings'), $true)
[void]$settings.GetType().GetField('StartupExceptions', $any).GetValue($settings).Add('Exception')
$startup = $app.GetType('Backshift.Windows.StartupApps')
function Read-Switch($name) { $value = (Get-ItemProperty $switches).$name; if ($null -eq $value) { 'none' } else { $value[0] } }
function Check($what, $is, $should) { if ("$is" -ne "$should") { throw "$what is '$is' and should be '$should'" }; Write-Host "ok    $what" }

Write-Host "Found: $(($startup.GetMethod('List', $any).Invoke($null, @()) | ForEach-Object { $_.GetType().GetField('Name', $any).GetValue($_) }) -join ', ')"
[void]$startup.GetMethod('Hold', $any).Invoke($null, @($settings))
Check 'Switched off while opening' "$(Read-Switch Polite) $(Read-Switch Stubborn) $(Read-Switch Exception)" '3 3 none'
[void]$startup.GetMethod('Release', $any).Invoke($null, @())
Check 'Back to how it was' "$(Read-Switch Polite) $(Read-Switch Stubborn) $(Read-Switch Exception)" 'none 2 none'

function Wait-Closer($closer, $process, $now) {
  for ($i = 1; $i -le 45 -and !$process.HasExited; $i++) {
    Start-Sleep 1
    [void]$closer.GetType().GetMethod('Tick', $any).Invoke($closer, @($now.AddSeconds($i)))
  }
  Write-Host "Closed: $($process.HasExited), after $i seconds"
}
$now = [DateTime]::UtcNow
$polite = Start-Process "$folder\Polite\app.exe" -PassThru
Wait-Closer ([Activator]::CreateInstance($app.GetType('Backshift.Windows.StartupCloser'), $any, $null, @($settings, $now), $null)) $polite $now
Remove-Item "$folder\Polite\app.exe.txt"

$polite = Start-Process "$folder\Polite\app.exe" -PassThru
$stubborn = Start-Process "$folder\Stubborn\app.exe" -PassThru
$now = [DateTime]::UtcNow
$closer = [Activator]::CreateInstance($app.GetType('Backshift.Windows.StartupCloser'), $any, $null, @($settings, $now), $null)
Wait-Closer $closer $polite $now
Start-Sleep 2
Get-Content "$env:LOCALAPPDATA\Backshift\*.log" | Select-Object -Last 15 | ForEach-Object { Write-Host "log   $_" }
Get-ChildItem $folder -Recurse -Filter *.txt | ForEach-Object { Write-Host "said  $($_.Directory.Name): $(Get-Content $_.FullName)" }
Write-Host "Session $((Get-Process -Id $PID).SessionId)"
Check 'The polite app closed' $polite.HasExited 'True'
Check 'It quit normally' (Get-Content "$folder\Polite\app.exe.txt") 'quit normally'
Check 'The stubborn app was asked' ((Get-Content "$folder\Stubborn\app.exe.txt") -like 'refused*') 'True'
Check 'It was never forced' $stubborn.HasExited 'False'
$stubborn.Kill()
