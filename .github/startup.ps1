# Checks on real Windows that startup apps are switched off and back, and that they're closed without force.
$ErrorActionPreference = 'Stop'
$folder = Join-Path $env:RUNNER_TEMP 'startup'
[void](New-Item -ItemType Directory -Force "$folder\Polite", "$folder\Stubborn", "$folder\Message", "$folder\Listed")
Add-Type -OutputType WindowsApplication -OutputAssembly "$folder\Polite\app.exe" -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System; using System.IO; using System.Windows.Forms;
public class App : Form {
  // Polite hides when its window closes, like most apps with a tray icon. Stubborn refuses everything.
  static bool stubborn = Application.ExecutablePath.Contains("Stubborn");
  static string log = Application.ExecutablePath + ".txt";
  [STAThread] static void Main() {
    if (Application.ExecutablePath.Contains("Message")) { MessageBox.Show("No display", "Some tool"); return; }
    Application.Run(new App()); File.AppendAllText(log, "quit normally"); }
  protected override void WndProc(ref Message m) {
    if (m.Msg == 0x11 && stubborn) { File.AppendAllText(log, "refused "); m.Result = IntPtr.Zero; return; }
    if (m.Msg == 0x10 && stubborn) return;
    if (m.Msg == 0x10 && Visible) { Hide(); return; }
    if (m.Msg == 0x100) File.AppendAllText(log, "key" + (int)m.WParam + " ");
    base.WndProc(ref m);
  }
}
'@
Copy-Item "$folder\Polite\app.exe" "$folder\Stubborn\app.exe"
Copy-Item "$folder\Polite\app.exe" "$folder\Listed\app.exe"
Copy-Item "$folder\Polite\app.exe" "$folder\Message\message.exe"
$action = New-ScheduledTaskAction -Execute "$folder\Task\tool.exe"
[void](Register-ScheduledTask -TaskName 'Laptop tool' -Action $action -Trigger (New-ScheduledTaskTrigger -AtLogOn))

$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$switches = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
foreach ($key in $run, $switches) { if (!(Test-Path $key)) { [void](New-Item -Force $key) } }
Set-ItemProperty $run Polite "`"$folder\Polite\app.exe`" --hidden"
Set-ItemProperty $run Stubborn "$folder\Stubborn\app.exe"
Set-ItemProperty $run Listed "$folder\Listed\app.exe"
Set-ItemProperty $run Exception 'C:\Exception\app.exe'
Set-ItemProperty $run Unwanted 'C:\Unwanted\app.exe'
Set-ItemProperty $switches Unwanted ([byte[]](3,0,0,0,0,0,0,0,0,0,0,0)) -Type Binary
Set-ItemProperty $switches Stubborn ([byte[]](2,0,0,0,0,0,0,0,0,0,0,0)) -Type Binary

$app = [Reflection.Assembly]::LoadFrom("$PWD\out\Backshift.exe")
$any = [Reflection.BindingFlags]'Static,Instance,Public,NonPublic'
$settings = [Activator]::CreateInstance($app.GetType('Backshift.Core.Settings'), $true)
[void]$settings.GetType().GetField('StartupExceptions', $any).GetValue($settings).Add('Exception')
$startup = $app.GetType('Backshift.Windows.StartupApps')
[void]$app.GetType('Backshift.Windows.Log').GetMethod('Open', $any).Invoke($null, @('check'))
function Read-Switch($name) { $value = (Get-ItemProperty $switches).$name; if ($null -eq $value) { 'none' } else { $value[0] } }
function Check($what, $is, $should) { if ("$is" -ne "$should") { throw "$what is '$is' and should be '$should'" }; Write-Host "ok    $what" }

$settings.GetType().GetField('StartupExtras', $any).SetValue($settings, [System.Collections.Generic.List[string]]@('message'))
function Read-Names { ($startup.GetMethod('List', $any).Invoke($null, @()) | ForEach-Object { $_.GetType().GetField('Name', $any).GetValue($_) }) -join ', ' }
$names = Read-Names
Write-Host "Found: $names"
Check 'Scheduled tasks are found' ($names -like '*Laptop tool*') 'True'
Check 'One that was off already is left out' ($names -like '*Unwanted*') 'False'
[void]$startup.GetMethod('Hold', $any).Invoke($null, @($settings))
Check 'Switched off while opening' "$(Read-Switch Polite) $(Read-Switch Stubborn) $(Read-Switch Exception)" '3 3 none'
Check 'The list stays the same meanwhile' (Read-Names) $names
$journal = "$env:LOCALAPPDATA\Backshift\startup-apps.json"
Check 'What they were is on the disk' (Test-Path $journal) 'True'
[void]$startup.GetMethod('Release', $any).Invoke($null, @())
Check 'Back to how it was' "$(Read-Switch Polite) $(Read-Switch Stubborn) $(Read-Switch Exception)" 'none 2 none'
Check 'Nothing is left to put back' (Test-Path $journal) 'False'
Set-Content $journal 'half a fi'
[void]$startup.GetMethod('Release', $any).Invoke($null, @())
Check 'An unreadable list is kept' "$(Test-Path $journal) $(Test-Path "$journal.unreadable")" 'False True'

# In the Start menu, in the list of installed apps, and gone again.
$installer = $app.GetType('Backshift.Windows.Installer')
$home2 = "$env:LOCALAPPDATA\Programs\Backshift"
$shortcut = "$([Environment]::GetFolderPath('Programs'))\Backshift.lnk"
$listing = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Backshift'
Set-Content "$PWD\out\Backshift.exe" -Stream Zone.Identifier "[ZoneTransfer]`r`nZoneId=3"
foreach ($i in 1, 2) { Check "Installs, time $i" "$($installer.GetMethod('Install', $any).Invoke($null, @("$PWD\out\Backshift.exe")))" '' }
Check 'The shortcut opens it' (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath "$home2\Backshift.exe"
Check 'It is the same file' (Get-FileHash "$home2\Backshift.exe").Hash (Get-FileHash "$PWD\out\Backshift.exe").Hash
Check 'Windows will not warn about it again' @(Get-Item "$home2\Backshift.exe" -Stream Zone.Identifier -ErrorAction SilentlyContinue).Count '0'
Check 'It is listed' (Get-ItemProperty $listing).UninstallString "`"$home2\Backshift.exe`" --uninstall"
Check 'Installing again is not useful' $installer.GetProperty('IsUseful', $any).GetValue($null) 'False'
[void]$installer.GetMethod('Remove', $any).Invoke($null, @())
for ($i = 0; $i -lt 15 -and (Test-Path $home2); $i++) { Start-Sleep 1 }
Check 'Nothing is left' "$(Test-Path $home2) $(Test-Path $shortcut) $(Test-Path $listing)" 'False False False'

# The helper only talks to a link that this person opened.
$link = $app.GetType('Backshift.Windows.Link')
$server = $link.GetMethod('CreateServer', $any).Invoke($null, @())
[void]$server.BeginWaitForConnection($null, $null)
$name = $link.GetField('Name', $any).GetValue($null)
$client = New-Object System.IO.Pipes.NamedPipeClientStream '.', $name, 'InOut', 'Asynchronous'
$client.Connect(5000)
Check 'The link is recognized as ours' ($link.GetMethod('IsOurs', $any).Invoke($null, [object[]]@($client.PSObject.BaseObject))) 'True'
$client.Dispose(); $server.Dispose()

function Wait-Closer($closer, $process, $now) {
  for ($i = 1; $i -le 45 -and !$process.HasExited; $i++) {
    Start-Sleep 1
    [void]$closer.GetType().GetMethod('Tick', $any).Invoke($closer, @($now.AddSeconds($i)))
  }
  Write-Host "Closed: $($process.HasExited), after $i seconds"
}
# The macro's window: paused, large and in front, then back to how it was.
$macro = Start-Process "$folder\Polite\app.exe" -PassThru
Start-Sleep 2
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr w); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); }'
$macro.Refresh(); $window = $macro.MainWindowHandle
$starter = [Activator]::CreateInstance($app.GetType('Backshift.Windows.ProgramStarter'), $true)
$type = $app.GetType('Backshift.Windows.MacroWindow')
$view = [Activator]::CreateInstance($type, $any, $null, @($starter), $null)
[void]$type.GetMethod('Open', $any).Invoke($view, @('app', 'F2')); Start-Sleep 1
Check 'Macro window is large' ([W]::IsZoomed($window)) 'True'
Check 'Macro window is in front' ([W]::GetForegroundWindow() -eq $window) 'True'
[void]$type.GetMethod('Close', $any).Invoke($view, @('F1')); Start-Sleep 1
Check 'Macro window is back' ([W]::IsZoomed($window)) 'False'
Check 'The start key arrived' ((Get-Content "$folder\Polite\app.exe.txt") -like '*key112*') 'True'
$macro.Kill(); $macro.WaitForExit()
Remove-Item "$folder\Polite\app.exe.txt"

$message = Start-Process "$folder\Message\message.exe" -PassThru
$polite = Start-Process "$folder\Polite\app.exe" -PassThru
$stubborn = Start-Process "$folder\Stubborn\app.exe" -PassThru
$now = [DateTime]::UtcNow
# On the list of programs, so it stays although it opens with Windows.
$listed = Start-Process "$folder\Listed\app.exe" -PassThru
$entry = [Activator]::CreateInstance($app.GetType('Backshift.Core.ProgramEntry'), $true)
$entry.GetType().GetField('Target', $any).SetValue($entry, "$folder\Listed\START.bat")
[void]$settings.GetType().GetField('Programs', $any).GetValue($settings).Add($entry)
$closer = [Activator]::CreateInstance($app.GetType('Backshift.Windows.StartupCloser'), $any, $null, @($settings, $now), $null)
Wait-Closer $closer $polite $now
Start-Sleep 2
Get-Content "$env:LOCALAPPDATA\Backshift\*.log" | Select-Object -Last 15 | ForEach-Object { Write-Host "log   $_" }
Get-ChildItem $folder -Recurse -Filter *.txt | ForEach-Object { Write-Host "said  $($_.Directory.Name): $(Get-Content $_.FullName)" }
Write-Host "Session $((Get-Process -Id $PID).SessionId)"
Check 'The error message closed' $message.HasExited 'True'
Check 'The polite app closed' $polite.HasExited 'True'
Check 'It quit normally' (Get-Content "$folder\Polite\app.exe.txt") 'quit normally'
Check 'The stubborn app was asked' ((Get-Content "$folder\Stubborn\app.exe.txt") -like 'refused*') 'True'
Check 'The one beside a listed program stayed' $listed.HasExited 'False'
$listed.Kill()
Check 'It was never forced' $stubborn.HasExited 'False'
$stubborn.Kill()
